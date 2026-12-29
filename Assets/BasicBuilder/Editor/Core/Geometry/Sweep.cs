using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// One station of a sweep path. A profile point (x, y) lands at
    /// origin + right * (x * scale) + up * y. The path must run along Cross(right, up) (Unity's forward).
    /// </summary>
    internal struct SweepFrame
    {
        public Vector3 origin;
        public Vector3 right;
        public Vector3 up;
        /// <summary>Miter scale for x (1 / cos of half the corner angle at sharp corners).</summary>
        public float scale;
        /// <summary>Direction of travel at a smooth station (used for exact normals).</summary>
        public Vector3 tangent;
        /// <summary>Sharp corner: faces before and after get their own normals.</summary>
        public bool hard;

        public Vector3 Point(Vector2 profile) => origin + right * (profile.x * scale) + up * profile.y;
    }

    /// <summary>A cross-section swept along a path.</summary>
    internal sealed class SweepProfile
    {
        public readonly List<Node2> points = new List<Node2>();
        public bool closed;
        /// <summary>Submesh of edge i (point i to i + 1). Missing entries use 0.</summary>
        public readonly List<int> edgeSubmesh = new List<int>();
        /// <summary>
        /// Edges that take U from their centre line instead of each edge's own length: use it for faces
        /// that span from an inner to an outer side (a wall's top), so they do not shear after a curve. Each such face
        /// is mapped flat along its own segment, so the texture keeps its shape up to a mitre (no diagonal crease).
        /// </summary>
        public readonly List<bool> edgeMidTrackU = new List<bool>();

        public int EdgeCount => closed ? points.Count : points.Count - 1;
        public int Submesh(int edge) => edge < edgeSubmesh.Count ? edgeSubmesh[edge] : 0;
        public bool MidTrack(int edge) => edge < edgeMidTrackU.Count && edgeMidTrackU[edge] || Spans(edge);

        /// <summary>
        /// An edge whose ends sit at different x: its two ends follow tracks of different lengths round every bend
        /// (a frame's face, a ring's top or underside), so it always takes U from its centre line.
        /// </summary>
        bool Spans(int edge)
        {
            if (edge >= EdgeCount) return false;
            return Mathf.Abs(points[(edge + 1) % points.Count].p.x - points[edge].p.x) > 1e-4f;
        }

        public SweepProfile Add(Node2 n, int submeshOfNextEdge = 0, bool midTrackU = false)
        {
            points.Add(n);
            edgeSubmesh.Add(submeshOfNextEdge);
            edgeMidTrackU.Add(midTrackU);
            return this;
        }

        /// <summary>Closed rectangle, counter-clockwise from the bottom right: right, top, left, bottom faces.</summary>
        public static SweepProfile Rectangle(float width, float bottom, float top, int submesh = 0, bool midTrackTopBottom = true)
        {
            float h = width * 0.5f;
            var p = new SweepProfile { closed = true };
            p.Add(Node2.Hard(h, bottom), submesh);
            p.Add(Node2.Hard(h, top), submesh, midTrackTopBottom);
            p.Add(Node2.Hard(-h, top), submesh);
            p.Add(Node2.Hard(-h, bottom), submesh, midTrackTopBottom);
            return p;
        }
    }

    /// <summary>Options of <see cref="Sweep.Build"/>.</summary>
    internal struct SweepOptions
    {
        /// <summary>The profile runs clockwise: flips the faces (and U, so textures are never mirrored).</summary>
        public bool flip;
        public float uStart;
        public float vStart;
        public bool capStart;
        public bool capEnd;
        /// <summary>Submesh of the caps; -1 uses the hinge edge's submesh.</summary>
        public int capSubmesh;
        /// <summary>Profile edge the caps unfold from: their UVs continue that face's UVs across the edge.</summary>
        public int capHingeEdge;

        public static SweepOptions Default => new SweepOptions { capSubmesh = -1 };
    }

    /// <summary>
    /// Sweeps a profile along a path into a grid of quads. UVs are metric and unfolded:
    /// V runs along the profile (continuous across its corners, so a texture wraps over a wall's top; measured on
    /// the profile, so it is exact on the faces next to a mitred corner),
    /// U runs along the path, measured on each profile point's own track (continuous around sharp and
    /// rounded path corners, exact length on every face). Normals come from the path and profile tangents,
    /// so flat faces stay flat next to curves.
    /// </summary>
    internal static class Sweep
    {
        public struct Result
        {
            public int pathNodes, profileNodes;
            /// <summary>
            /// Positions of the grid nodes [path node, profile node] (closed loops repeat the first node). M9.4d: a buffer lent
            /// till the next sweep on this thread (it may be bigger than pathNodes x profileNodes).
            /// </summary>
            public Vector3[,] positions;
        }

        // M9.4d: a sweep's grids and vertex map, kept for the next one (a drag sweeps every trim and sill on every move)
        [System.ThreadStatic] static Vector3[,] posBuf;
        [System.ThreadStatic] static float[,] vBuf, uBuf, umBuf;
        [System.ThreadStatic] static Dictionary<(int, int, int, int, int), int> vertexMap;
        [System.ThreadStatic] static List<Vector3> capLoop;

        static T[,] Grid<T>(ref T[,] a, int rows, int cols)
        {
            if (a == null || a.GetLength(0) < rows || a.GetLength(1) < cols)
                a = new T[Mathf.Max(rows, a?.GetLength(0) ?? 0), Mathf.Max(cols, a?.GetLength(1) ?? 0)];
            return a;
        }

        public static Result Build(MeshBuilder mb, IReadOnlyList<SweepFrame> path, bool pathClosed, SweepProfile profile, SweepOptions opt)
        {
            int pc = path.Count, kc = profile.points.Count;
            int np = pc + (pathClosed ? 1 : 0);
            int nk = kc + (profile.closed ? 1 : 0);
            var res = new Result { pathNodes = np, profileNodes = nk, positions = Grid(ref posBuf, np, Mathf.Max(nk, 1)) };
            if (pc < 2 || kc < 2) return res;

            var pos = res.positions;
            for (int i = 0; i < np; i++)
                for (int k = 0; k < nk; k++)
                    pos[i, k] = path[i % pc].Point(profile.points[k % kc].p);

            // V: along the profile, measured on the profile itself (the same at every station): at a mitred corner
            // both faces keep their true size and V never shears along the path
            var v = Grid(ref vBuf, np, nk);
            for (int i = 0; i < np; i++)
            {
                v[i, 0] = opt.vStart;
                for (int k = 1; k < nk; k++) v[i, k] = v[i, k - 1] + (profile.points[k % kc].p - profile.points[k - 1].p).magnitude;
            }
            // U: along each profile point's own track
            float uSign = opt.flip ? -1f : 1f;
            var u = Grid(ref uBuf, np, nk);
            for (int k = 0; k < nk; k++)
            {
                u[0, k] = opt.uStart;
                for (int i = 1; i < np; i++) u[i, k] = u[i - 1, k] + uSign * (pos[i, k] - pos[i - 1, k]).magnitude;
            }
            // U of mid-track edges
            int edges = profile.EdgeCount;
            var um = Grid(ref umBuf, np, Mathf.Max(edges, 1));
            for (int e = 0; e < edges; e++)
            {
                if (!profile.MidTrack(e)) continue;
                um[0, e] = opt.uStart;
                for (int i = 1; i < np; i++)
                {
                    Vector3 a = (pos[i, e] + pos[i, e + 1]) * 0.5f, b = (pos[i - 1, e] + pos[i - 1, e + 1]) * 0.5f;
                    um[i, e] = um[i - 1, e] + uSign * (a - b).magnitude;
                }
            }

            Vector3 Mid(int i, int e) => (pos[i, e] + pos[i, e + 1]) * 0.5f;
            Vector3 SegDir(int seg, int e) => (Mid(seg + 1, e) - Mid(seg, e)).normalized;
            var vertexOf = vertexMap ??= new Dictionary<(int, int, int, int, int), int>();
            vertexOf.Clear();
            int Vertex(int i, int k, int seg, int e)
            {
                // seg: the path segment the face lies on, e: its profile edge
                var frame = path[i % pc];
                bool pathEnd = !pathClosed && (i == 0 || i == np - 1);
                bool hardI = frame.hard || pathEnd;
                bool profEnd = !profile.closed && (k == 0 || k == nk - 1);
                var pn = profile.points[k % kc];
                bool hardK = pn.hard || profEnd;
                int sideI = hardI ? (i == seg ? 1 : -1) : 0;
                int sideK = hardK ? (k == e ? 1 : -1) : 0;
                bool mid = profile.MidTrack(e);
                // a mid-track face is mapped flat per segment: its vertices are its own on every segment
                var key = (i, k, mid ? seg + 1 : sideI, sideK, mid ? e : -1);
                if (vertexOf.TryGetValue(key, out int idx)) return idx;

                // path tangent
                Vector3 tp;
                if (hardI) tp = pos[seg + 1, k] - pos[seg, k];
                else
                {
                    tp = frame.tangent;
                    if (tp.sqrMagnitude < 1e-12f)
                    {
                        // average of the two path edges at this station (the closing edge on loops)
                        int prev = i > 0 ? i - 1 : np - 2, next = i < np - 1 ? i + 1 : 1;
                        int here = i < np - 1 ? i : 0;
                        tp = (pos[here, k] - pos[prev, k]).normalized + (pos[next, k] - pos[here, k]).normalized;
                    }
                }
                if (tp.sqrMagnitude < 1e-12f) tp = pos[seg + 1, e] - pos[seg, e] + pos[seg + 1, e + 1] - pos[seg, e + 1];
                // profile tangent
                Vector3 tk;
                if (hardK) tk = pos[i, e + 1] - pos[i, e];
                else
                {
                    Vector2 t2 = pn.tangent;
                    if (t2 == Vector2.zero)
                    {
                        Vector2 prev = profile.points[(k - 1 + kc) % kc].p, next = profile.points[(k + 1) % kc].p, cur = pn.p;
                        t2 = (cur - prev).normalized + (next - cur).normalized;
                    }
                    tk = frame.right * (t2.x * frame.scale) + frame.up * t2.y;
                }
                Vector3 n = Vector3.Cross(tk, tp);
                if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(pos[i, e + 1] - pos[i, e], pos[seg + 1, k] - pos[seg, k]);
                n = n.normalized * (opt.flip ? -1f : 1f);
                Vector2 uv = new Vector2(mid ? um[i, e] + uSign * Vector3.Dot(pos[i, k] - Mid(i, e), SegDir(seg, e)) : u[i, k], v[i, k]);
                idx = mb.AddVertex(pos[i, k], n, uv);
                vertexOf.Add(key, idx);
                return idx;
            }

            for (int s = 0; s < np - 1; s++)
                for (int e = 0; e < edges; e++)
                {
                    int a = Vertex(s, e, s, e), b = Vertex(s + 1, e, s, e), c = Vertex(s + 1, e + 1, s, e), d = Vertex(s, e + 1, s, e);
                    int sub = profile.Submesh(e);
                    if (opt.flip) mb.AddQuad(a, b, c, d, sub);
                    else mb.AddQuad(a, d, c, b, sub);
                }

            if (!pathClosed && profile.closed)
            {
                int hinge = Mathf.Clamp(opt.capHingeEdge, 0, edges - 1);
                int capSub = opt.capSubmesh >= 0 ? opt.capSubmesh : profile.Submesh(hinge);
                if (opt.capStart) Cap(mb, path[0], profile, pos, u, v, um, 0, hinge, capSub, -1f, opt.flip);
                if (opt.capEnd) Cap(mb, path[pc - 1], profile, pos, u, v, um, np - 1, hinge, capSub, 1f, opt.flip);
            }
            return res;
        }

        static void Cap(MeshBuilder mb, SweepFrame frame, SweepProfile profile, Vector3[,] pos, float[,] u, float[,] v, float[,] um,
            int i, int hinge, int submesh, float facing, bool flip)
        {
            int kc = profile.points.Count;
            // the caps face along the path whatever the profile's winding
            Vector3 normal = Vector3.Cross(frame.right, frame.up).normalized * facing;
            var loop = capLoop ??= new List<Vector3>();
            loop.Clear();
            for (int k = 0; k < kc; k++) loop.Add(pos[i, k]);
            bool mid = profile.MidTrack(hinge);
            Vector2 uv0 = new Vector2(mid ? um[i, hinge] : u[i, hinge], v[i, hinge]);
            Vector2 uv1 = new Vector2(mid ? um[i, hinge] : u[i, hinge + 1], v[i, hinge + 1]);
            var frameUv = UvFrame.Hinge(pos[i, hinge], pos[i, hinge + 1], uv0, uv1, normal);
            PlanarFill.Add(mb, loop, normal, frameUv, submesh);
        }
    }

    /// <summary>A planar UV mapping: uv = uvOrigin + (dot(p - origin, a), dot(p - origin, b)), in metres.</summary>
    internal struct UvFrame
    {
        public Vector3 origin, a, b;
        public Vector2 uvOrigin;

        public Vector2 Map(Vector3 p) { Vector3 d = p - origin; return uvOrigin + new Vector2(Vector3.Dot(d, a), Vector3.Dot(d, b)); }

        /// <summary>
        /// Axis-aligned planar mapping for a face with this normal (world / object axes, never mirrored):
        /// horizontal faces use X and Z, vertical faces their horizontal direction and up.
        /// </summary>
        public static UvFrame Planar(Vector3 normal, Vector3 origin = default)
        {
            normal = normal.normalized;
            Vector3 a = Mathf.Abs(normal.y) > 0.7071f ? Vector3.right : Vector3.Cross(normal, Vector3.up);
            a = (a - normal * Vector3.Dot(a, normal)).normalized;
            Vector3 b = Vector3.Cross(a, normal);
            return new UvFrame { origin = origin, a = a, b = b, uvOrigin = Vector2.zero };
        }

        /// <summary>
        /// Unfolds a face from a neighbour across the shared edge p0-p1, whose UVs on the neighbour are uv0, uv1:
        /// the texture continues over the edge without a jump or a mirror.
        /// </summary>
        public static UvFrame Hinge(Vector3 p0, Vector3 p1, Vector2 uv0, Vector2 uv1, Vector3 normal)
        {
            normal = normal.normalized;
            Vector3 e = p1 - p0;
            e -= normal * Vector3.Dot(e, normal);
            if (e.sqrMagnitude < 1e-12f) return Planar(normal, p0);
            e.Normalize();
            Vector3 f = Vector3.Cross(e, normal);
            Vector2 d = uv1 - uv0;
            float phi = d.sqrMagnitude > 1e-12f ? Mathf.Atan2(d.y, d.x) : 0f;
            float c = Mathf.Cos(phi), s = Mathf.Sin(phi);
            return new UvFrame { origin = p0, a = c * e - s * f, b = s * e + c * f, uvOrigin = uv0 };
        }
    }
}
