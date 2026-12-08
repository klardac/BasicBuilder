using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>An opening in wall space: station range along the centre line and height range.</summary>
    internal struct OpeningSpec
    {
        public float s0, s1, v0, v1;
        public OpeningKind kind;
        public OpeningShape shape;
        /// <summary>Arch: height of the round top (0 = half the width).</summary>
        public float rise;
        public int quarterSegments;
        public float nicheDepth;
        /// <summary>Niche on the back face.</summary>
        public bool back;
        public UnityEngine.Object source;
    }

    /// <summary>Everything the wall mesher needs, in the wall object's local space.</summary>
    internal sealed class WallSpec
    {
        public List<Node2> path = new List<Node2>();
        public bool closed;
        public float thickness = 0.2f;
        public float bottom;
        public float top = 2.8f;
        /// <summary>Lateral position of the wall's middle relative to the drawn line (+ = front side).</summary>
        public float offset;
        public readonly List<OpeningSpec> openings = new List<OpeningSpec>();
    }

    /// <summary>
    /// Builds a wall as a grid of quads in wall space (station along the line x height): grid lines run through
    /// every path node and every opening edge, so rectangular openings are left as whole cells and the wall stays
    /// all quads. Round openings get a ring of quads between the curve and their bounding box. Reveals (jambs)
    /// join the front and back holes; their UVs continue the face's UVs across the hole's edge.
    /// </summary>
    internal static class WallMesher
    {
        public const int SlotFront = 0, SlotBack = 1, SlotEdge = 2, SlotJamb = 3, SlotCount = 4;
        const float Margin = 0.02f;
        const float Eps = 1e-5f;

        public sealed class Result
        {
            public WallPath path;
            public readonly List<string> warnings = new List<string>();
            public readonly List<OpeningSpec> built = new List<OpeningSpec>();
        }

        sealed class Hole
        {
            public OpeningSpec spec;
            public float s0, s1, v0, v1, spring;
            public bool curved, circle, door, niche;
            public int sideMask; // 1 front, 2 back
            public int nicheSide; // +1 front, -1 back
            public float depth;
            public float cs, cv, rx, ry;
            public int seg;

            public bool Affects(int side) => (sideMask & (side > 0 ? 1 : 2)) != 0;
            public bool InRect(Vector2 c) => !circle && c.x > s0 && c.x < s1 && c.y > v0 && c.y < spring;
            public bool InRing(Vector2 c) => curved && c.x > s0 && c.x < s1 && c.y > (circle ? v0 : spring) && c.y < v1;

            public List<Vector2> Arc(bool box)
            {
                var r = new List<Vector2>();
                int n = circle ? seg : seg + 1;
                for (int k = 0; k < n; k++)
                {
                    float a = circle ? -Mathf.PI * 0.5f + 2f * Mathf.PI * k / seg : Mathf.PI * k / seg;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    if (Mathf.Abs(c) < 1e-6f) c = 0f;
                    if (Mathf.Abs(s) < 1e-6f) s = 0f;
                    float f = box ? 1f / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s)) : 1f;
                    r.Add(new Vector2(cs + rx * c * f, cv + ry * s * f));
                }
                return r;
            }
        }

        public static Result Build(MeshBuilder mb, WallSpec spec)
        {
            var res = new Result();
            mb.EnsureSubmeshes(SlotCount);
            if (spec.path.Count < 2) return res;
            var path = new WallPath(spec.path, spec.closed);
            res.path = path;
            float L = path.Length;
            float t = Mathf.Max(0.01f, spec.thickness);
            float bottom = spec.bottom, top = Mathf.Max(spec.bottom + 0.05f, spec.top);
            float xF = spec.offset + t * 0.5f, xB = spec.offset - t * 0.5f;
            if (L < 1e-4f) return res;

            var holes = MakeHoles(spec, path, bottom, top, t, res);

            // grid lines
            var us = new List<float>(path.stations);
            var vs = new List<float> { bottom, top };
            foreach (var h in holes)
            {
                us.Add(h.s0); us.Add(h.s1);
                vs.Add(h.v0); vs.Add(h.v1);
                if (!h.circle) vs.Add(h.spring);
                // grid lines through the ring's outer points: the cells around a round opening stay quads
                if (h.curved)
                    foreach (var b in h.Arc(true))
                    {
                        if (b.x > h.s0 + 1e-4f && b.x < h.s1 - 1e-4f) us.Add(b.x);
                        if (b.y > h.v0 + 1e-4f && b.y < h.v1 - 1e-4f && (h.circle || b.y > h.spring + 1e-4f)) vs.Add(b.y);
                    }
            }
            us = SortUnique(us);
            vs = SortUnique(vs);

            var ctx = new Ctx { mb = mb, path = path, t = t, top = top, bottom = bottom, xF = xF, xB = xB, offset = spec.offset };

            // front and back faces
            foreach (int side in new[] { 1, -1 })
            {
                var polys = new List<List<Vector2>>();
                for (int i = 0; i + 1 < us.Count; i++)
                    for (int j = 0; j + 1 < vs.Count; j++)
                    {
                        var c = new Vector2((us[i] + us[i + 1]) * 0.5f, (vs[j] + vs[j + 1]) * 0.5f);
                        bool skip = false;
                        foreach (var h in holes)
                            if (h.Affects(side) && (h.InRect(c) || h.InRing(c))) { skip = true; break; }
                        if (skip) continue;
                        polys.Add(new List<Vector2>
                        {
                            new Vector2(us[i], vs[j]), new Vector2(us[i + 1], vs[j]), new Vector2(us[i + 1], vs[j + 1]), new Vector2(us[i], vs[j + 1]),
                        });
                    }
                foreach (var h in holes)
                {
                    if (!h.curved || !h.Affects(side)) continue;
                    var a = h.Arc(false);
                    var b = h.Arc(true);
                    for (int k = 0; k < b.Count; k++) b[k] = new Vector2(OnLine(b[k].x, us), OnLine(b[k].y, vs));
                    int n = h.circle ? a.Count : a.Count - 1;
                    for (int k = 0; k < n; k++)
                    {
                        int k1 = (k + 1) % a.Count;
                        polys.Add(new List<Vector2> { a[k], b[k], b[k1], a[k1] });
                    }
                }
                Conform(polys);
                var face = new SideFace(ctx, side);
                foreach (var poly in polys) face.Fill(poly);
            }

            TopAndBottom(ctx, us, holes);
            if (!path.closed) Caps(ctx, vs);
            foreach (var h in holes) Jambs(ctx, h, us, vs);
            foreach (var h in holes) res.built.Add(h.spec);
            return res;
        }

        // ------------------------------------------------------------------ openings

        static List<Hole> MakeHoles(WallSpec spec, WallPath path, float bottom, float top, float t, Result res)
        {
            var holes = new List<Hole>();
            float L = path.Length;
            foreach (var o in spec.openings)
            {
                string name = o.source != null ? o.source.name : "Opening";
                float w = o.s1 - o.s0, hgt = o.v1 - o.v0;
                if (w < 0.05f || hgt < 0.05f) { res.warnings.Add($"{name}: too small."); continue; }
                var h = new Hole { spec = o, door = o.kind == OpeningKind.Door, niche = o.kind == OpeningKind.Niche };
                h.s0 = o.s0; h.s1 = o.s1;
                if (h.s0 < Margin || h.s1 > L - Margin)
                {
                    res.warnings.Add($"{name}: does not fit between the wall's ends.");
                    continue;
                }
                if (path.HasHardNodeInside(h.s0, h.s1))
                {
                    res.warnings.Add($"{name}: crosses a sharp corner of the wall.");
                    continue;
                }
                h.v0 = h.door ? bottom : Mathf.Max(o.v0, bottom + Margin);
                h.v1 = Mathf.Min(h.v0 + hgt, top - Margin);
                if (h.v1 - h.v0 < 0.05f) { res.warnings.Add($"{name}: does not fit under the wall's top."); continue; }
                var shape = o.shape;
                if (h.door && shape == OpeningShape.Circle) shape = OpeningShape.Arch;
                int q = Mathf.Clamp(o.quarterSegments, 1, 16);
                h.cs = (h.s0 + h.s1) * 0.5f;
                h.rx = (h.s1 - h.s0) * 0.5f;
                if (shape == OpeningShape.Circle)
                {
                    h.curved = h.circle = true;
                    h.cv = (h.v0 + h.v1) * 0.5f;
                    h.ry = (h.v1 - h.v0) * 0.5f;
                    h.spring = h.v0;
                    h.seg = 4 * q;
                }
                else if (shape == OpeningShape.Arch)
                {
                    float rise = o.rise > 0f ? o.rise : h.rx;
                    rise = Mathf.Min(rise, h.v1 - h.v0);
                    h.curved = rise > 0.01f;
                    h.ry = rise;
                    h.spring = h.v1 - rise;
                    h.cv = h.spring;
                    h.seg = 2 * q;
                    if (!h.curved) h.spring = h.v1;
                }
                else h.spring = h.v1;

                if (h.niche)
                {
                    h.nicheSide = o.back ? -1 : 1;
                    h.sideMask = o.back ? 2 : 1;
                    h.depth = Mathf.Clamp(o.nicheDepth, 0.005f, t - 0.01f);
                }
                else h.sideMask = 3;

                bool overlap = false;
                foreach (var other in holes)
                    if ((other.sideMask & h.sideMask) != 0 && h.s0 < other.s1 + 0.01f && other.s0 < h.s1 + 0.01f &&
                        h.v0 < other.v1 + 0.01f && other.v0 < h.v1 + 0.01f) { overlap = true; break; }
                if (overlap) { res.warnings.Add($"{name}: overlaps another opening."); continue; }
                holes.Add(h);
            }
            return holes;
        }

        /// <summary>The grid line value within 1e-4 of x (so shared points are exactly equal), else x.</summary>
        static float OnLine(float x, List<float> lines)
        {
            foreach (float l in lines) if (Mathf.Abs(l - x) <= 1e-4f) return l;
            return x;
        }

        static List<float> SortUnique(List<float> l)
        {
            l.Sort();
            var r = new List<float>();
            foreach (float x in l) if (r.Count == 0 || x - r[r.Count - 1] > 1e-4f) r.Add(x);
            return r;
        }

        /// <summary>Inserts every polygon vertex that lies on another polygon's edge into that edge (no T-junctions).</summary>
        static void Conform(List<List<Vector2>> polys)
        {
            var verts = new List<Vector2>();
            var seen = new HashSet<(long, long)>();
            foreach (var p in polys)
                foreach (var v in p)
                    if (seen.Add(Key(v))) verts.Add(v);
            for (int pi = 0; pi < polys.Count; pi++)
            {
                var p = polys[pi];
                var o = new List<Vector2>(p.Count);
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 a = p[i], b = p[(i + 1) % p.Count];
                    o.Add(a);
                    Vector2 ab = b - a;
                    float len2 = ab.sqrMagnitude;
                    if (len2 < 1e-12f) continue;
                    Vector2 min = Vector2.Min(a, b) - Vector2.one * Eps, max = Vector2.Max(a, b) + Vector2.one * Eps;
                    List<(float, Vector2)> ins = null;
                    foreach (var v in verts)
                    {
                        if (v.x < min.x || v.y < min.y || v.x > max.x || v.y > max.y) continue;
                        float tt = Vector2.Dot(v - a, ab) / len2;
                        if (tt <= 1e-5f || tt >= 1f - 1e-5f) continue;
                        float dist = Mathf.Abs(ab.x * (v.y - a.y) - ab.y * (v.x - a.x)) / Mathf.Sqrt(len2);
                        if (dist > Eps) continue;
                        (ins ??= new List<(float, Vector2)>()).Add((tt, v));
                    }
                    if (ins == null) continue;
                    ins.Sort((x, y) => x.Item1.CompareTo(y.Item1));
                    foreach (var x in ins) o.Add(x.Item2);
                }
                polys[pi] = o;
            }
        }

        static (long, long) Key(Vector2 v) => ((long)Math.Round(v.x * 1e5), (long)Math.Round(v.y * 1e5));

        // ------------------------------------------------------------------ faces

        sealed class Ctx
        {
            public MeshBuilder mb;
            public WallPath path;
            public float t, top, bottom, xF, xB, offset;

            public float SideX(int side) => side > 0 ? xF : xB;
            public float SideV(int side, float v) => side > 0 ? v : 2f * top + t - v;
            public int Slot(int side) => side > 0 ? SlotFront : SlotBack;
        }

        /// <summary>Front or back face: polygons in (station, height) turned into quads on the wall.</summary>
        sealed class SideFace
        {
            readonly Ctx c;
            readonly int side;
            readonly float x;
            readonly Dictionary<(long, long, int), int> verts = new Dictionary<(long, long, int), int>();

            public SideFace(Ctx c, int side, float x = float.NaN)
            {
                this.c = c;
                this.side = side;
                this.x = float.IsNaN(x) ? c.SideX(side) : x;
            }

            int Vertex(Vector2 sv, int piece)
            {
                bool hard = c.path.AtHardNode(sv.x);
                var key = (Key(sv).Item1, Key(sv).Item2, hard ? piece : -1);
                if (verts.TryGetValue(key, out int i)) return i;
                int p = hard ? piece : c.path.Piece(sv.x);
                Vector3 n = c.path.Normal(sv.x, p) * side;
                Vector3 pos = c.path.Position(sv.x, x, sv.y);
                var uv = new Vector2(c.path.TrackLength(sv.x, x), c.SideV(side, sv.y));
                i = c.mb.AddVertex(pos, n, uv);
                verts.Add(key, i);
                return i;
            }

            public void Fill(List<Vector2> poly, int slot = -1)
            {
                if (slot < 0) slot = c.Slot(side);
                var pts = Clean(poly);
                if (pts.Count < 3) return;
                Vector2 centroid = Vector2.zero;
                foreach (var p in pts) centroid += p;
                centroid /= pts.Count;
                int piece = c.path.Piece(centroid.x);
                FillConvex(pts, out var quads, out var tris);
                for (int i = 0; i < quads.Count; i += 4)
                    EmitQuad(c, Vertex(pts[quads[i]], piece), Vertex(pts[quads[i + 1]], piece), Vertex(pts[quads[i + 2]], piece), Vertex(pts[quads[i + 3]], piece), slot);
                for (int i = 0; i < tris.Count; i += 3)
                    EmitTri(c, Vertex(pts[tris[i]], piece), Vertex(pts[tris[i + 1]], piece), Vertex(pts[tris[i + 2]], piece), slot);
            }
        }

        static List<Vector2> Clean(List<Vector2> poly)
        {
            var r = new List<Vector2>(poly.Count);
            foreach (var p in poly)
                if (r.Count == 0 || (r[r.Count - 1] - p).sqrMagnitude > 1e-12f) r.Add(p);
            while (r.Count > 1 && (r[0] - r[r.Count - 1]).sqrMagnitude <= 1e-12f) r.RemoveAt(r.Count - 1);
            return r;
        }

        /// <summary>
        /// Triangulates a convex polygon whose edges may carry extra (collinear) points by clipping corners,
        /// so every boundary piece stays a triangle edge (no T-junctions), then pairs the triangles into quads.
        /// </summary>
        internal static void FillConvex(List<Vector2> pts, out List<int> quads, out List<int> tris)
        {
            int n = pts.Count;
            double area = 0;
            for (int i = 0; i < n; i++) area += (double)pts[i].x * pts[(i + 1) % n].y - (double)pts[(i + 1) % n].x * pts[i].y;
            var ring = new List<int>(n);
            for (int i = 0; i < n; i++) ring.Add(area >= 0 ? i : n - 1 - i);
            var d2 = new List<D2>(n);
            foreach (var p in pts) d2.Add(new D2(p.x, p.y));

            double Cross(int a, int b, int c) =>
                (pts[b].x - pts[a].x) * (double)(pts[c].y - pts[a].y) - (pts[b].y - pts[a].y) * (double)(pts[c].x - pts[a].x);

            var result = new List<int>();
            while (ring.Count > 3)
            {
                // clip the corner that makes the best-shaped triangle
                int best = -1;
                double bestQ = 0;
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[(i - 1 + ring.Count) % ring.Count], b = ring[i], c = ring[(i + 1) % ring.Count];
                    double cr = Cross(a, b, c);
                    if (cr <= 1e-12) continue;
                    // the new edge a-c must not run over another point (that would leave a T-junction)
                    bool blocked = false;
                    Vector2 ac = pts[c] - pts[a];
                    float acLen2 = ac.sqrMagnitude;
                    foreach (int p in ring)
                    {
                        if (p == a || p == b || p == c) continue;
                        float tt = Vector2.Dot(pts[p] - pts[a], ac) / Mathf.Max(acLen2, 1e-20f);
                        if (tt <= 1e-6f || tt >= 1f - 1e-6f) continue;
                        if (Mathf.Abs((float)Cross(a, c, p)) / Mathf.Sqrt(acLen2) < 1e-6f) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    double l =(pts[a] - pts[b]).sqrMagnitude + (pts[b] - pts[c]).sqrMagnitude + (pts[c] - pts[a]).sqrMagnitude;
                    double q = cr / l;
                    if (q > bestQ) { bestQ = q; best = i; }
                }
                if (best < 0) break; // only collinear points left: no area
                int ia = ring[(best - 1 + ring.Count) % ring.Count], ib = ring[best], ic = ring[(best + 1) % ring.Count];
                result.Add(ia); result.Add(ib); result.Add(ic);
                ring.RemoveAt(best);
            }
            if (ring.Count == 3 && Cross(ring[0], ring[1], ring[2]) > 1e-12)
            {
                result.Add(ring[0]); result.Add(ring[1]); result.Add(ring[2]);
            }
            PlanarFill.Pair(d2, result, out quads, out tris);
        }

        static void EmitQuad(Ctx c, int a, int b, int d, int e, int slot)
        {
            var mb = c.mb;
            Vector3 pa = mb.Position(a), pb = mb.Position(b), pc = mb.Position(d), pd = mb.Position(e);
            Vector3 geo = Vector3.Cross(pb - pa, pc - pa) + Vector3.Cross(pc - pa, pd - pa);
            Vector3 n = mb.Normal(a) + mb.Normal(b) + mb.Normal(d) + mb.Normal(e);
            if (Vector3.Dot(geo, n) >= 0) mb.AddQuad(a, b, d, e, slot);
            else mb.AddQuad(a, e, d, b, slot);
        }

        static void EmitTri(Ctx c, int a, int b, int d, int slot)
        {
            var mb = c.mb;
            Vector3 geo = Vector3.Cross(mb.Position(b) - mb.Position(a), mb.Position(d) - mb.Position(a));
            Vector3 n = mb.Normal(a) + mb.Normal(b) + mb.Normal(d);
            if (Vector3.Dot(geo, n) >= 0) mb.AddTriangle(a, b, d, slot);
            else mb.AddTriangle(a, d, b, slot);
        }

        static void TopAndBottom(Ctx c, List<float> us, List<Hole> holes)
        {
            var path = c.path;
            float vTop = c.top, vBottomBack = 2f * c.top + c.t - c.bottom;
            var topVerts = new Dictionary<(long, int), int>();
            var botVerts = new Dictionary<(long, int), int>();
            int V(Dictionary<(long, int), int> map, float s, int side, float y, Vector3 n, float v)
            {
                var key = ((long)Math.Round(s * 1e5), side);
                if (map.TryGetValue(key, out int i)) return i;
                i = c.mb.AddVertex(path.Position(s, c.SideX(side), y), n, new Vector2(path.TrackLength(s, c.offset), v));
                map.Add(key, i);
                return i;
            }
            for (int i = 0; i + 1 < us.Count; i++)
            {
                float s0 = us[i], s1 = us[i + 1];
                EmitQuad(c,
                    V(topVerts, s0, 1, c.top, Vector3.up, vTop), V(topVerts, s1, 1, c.top, Vector3.up, vTop),
                    V(topVerts, s1, -1, c.top, Vector3.up, vTop + c.t), V(topVerts, s0, -1, c.top, Vector3.up, vTop + c.t), SlotEdge);
                float mid = (s0 + s1) * 0.5f;
                bool door = false;
                foreach (var h in holes) if (h.door && mid > h.s0 && mid < h.s1) { door = true; break; }
                if (door) continue;
                EmitQuad(c,
                    V(botVerts, s0, -1, c.bottom, Vector3.down, vBottomBack), V(botVerts, s1, -1, c.bottom, Vector3.down, vBottomBack),
                    V(botVerts, s1, 1, c.bottom, Vector3.down, vBottomBack + c.t), V(botVerts, s0, 1, c.bottom, Vector3.down, vBottomBack + c.t), SlotEdge);
            }
        }

        static void Caps(Ctx c, List<float> vs)
        {
            var path = c.path;
            float L = path.Length;
            for (int end = 0; end < 2; end++)
            {
                float s = end == 0 ? 0f : L;
                Vector3 tangent = path.Frame(end == 0 ? 0 : path.NodeCount - 1).tangent.normalized;
                Vector3 n = end == 0 ? -tangent : tangent;
                float uF = path.TrackLength(s, c.xF);
                int Vert(float x, float y)
                {
                    float u = end == 0 ? uF - (c.xF - x) : uF + (c.xF - x);
                    return c.mb.AddVertex(path.Position(s, x, y), n, new Vector2(u, y));
                }
                var front = new List<int>();
                var back = new List<int>();
                foreach (float v in vs) { front.Add(Vert(c.xF, v)); back.Add(Vert(c.xB, v)); }
                for (int j = 0; j + 1 < vs.Count; j++)
                    EmitQuad(c, front[j], front[j + 1], back[j + 1], back[j], SlotEdge);
            }
        }

        // ------------------------------------------------------------------ reveals

        static void Jambs(Ctx c, Hole h, List<float> us, List<float> vs)
        {
            var loop = HoleLoop(h, us, vs, out bool closedLoop);
            if (loop.Count < 2) return;
            int sideA = h.niche ? h.nicheSide : 1;
            float xA = c.SideX(sideA);
            float xBk = h.niche ? xA - sideA * h.depth : c.SideX(-sideA);
            var path = c.path;

            // hard corners of the loop split the reveal into strips (each one unfolded from the face)
            int n = loop.Count;
            var hard = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if (!closedLoop && (i == 0 || i == n - 1)) { hard[i] = true; continue; }
                Vector2 e0 = (loop[i] - loop[(i - 1 + n) % n]).normalized, e1 = (loop[(i + 1) % n] - loop[i]).normalized;
                hard[i] = Vector2.Dot(e0, e1) < Mathf.Cos(25f * Mathf.Deg2Rad);
            }
            var order = new List<int>();
            int start = 0;
            if (closedLoop)
            {
                start = Array.IndexOf(hard, true);
                if (start < 0) start = 0;
                for (int i = 0; i <= n; i++) order.Add((start + i) % n);
            }
            else for (int i = 0; i < n; i++) order.Add(i);

            Vector3 centre = Vector3.zero;
            foreach (var p in loop) centre += path.Position(p.x, xA, p.y);
            centre /= n;

            int k0 = 0;
            while (k0 < order.Count - 1)
            {
                int k1 = k0 + 1;
                while (k1 < order.Count - 1 && !hard[order[k1]]) k1++;
                Strip(c, h, loop, order, k0, k1, xA, xBk, sideA, centre);
                k0 = k1;
            }

            if (h.niche) NicheBack(c, loop, xBk, sideA);
        }

        static void Strip(Ctx c, Hole h, List<Vector2> loop, List<int> order, int k0, int k1, float xA, float xB, int sideA, Vector3 centre)
        {
            var path = c.path;
            int m = k1 - k0 + 1;
            var F = new Vector3[m];
            var B = new Vector3[m];
            var sv = new Vector2[m];
            for (int i = 0; i < m; i++)
            {
                sv[i] = loop[order[k0 + i]];
                F[i] = path.Position(sv[i].x, xA, sv[i].y);
                B[i] = path.Position(sv[i].x, xB, sv[i].y);
            }
            // edge normals, pointing into the hole
            var en = new Vector3[m - 1];
            for (int i = 0; i < m - 1; i++)
            {
                Vector3 e = F[i + 1] - F[i], g = B[i] - F[i];
                Vector3 nn = Vector3.Cross(e, g).normalized;
                Vector3 mid = (F[i] + F[i + 1]) * 0.5f;
                Vector3 inward = centre - mid;
                inward -= g.normalized * Vector3.Dot(inward, g.normalized);
                if (Vector3.Dot(nn, inward) < 0) nn = -nn;
                en[i] = nn;
            }
            // UV: (length along the loop, depth), turned to continue the face's UVs across the first edge
            Vector2 FaceUv(int i) => new Vector2(path.TrackLength(sv[i].x, xA), c.SideV(sideA, sv[i].y));
            var l = new float[m];
            for (int i = 1; i < m; i++) l[i] = l[i - 1] + (F[i] - F[i - 1]).magnitude;
            Vector3 e0 = F[1] - F[0], g0 = B[0] - F[0];
            float sgn = Vector3.Dot(Vector3.Cross(e0, g0), -en[0]) >= 0 ? 1f : -1f;
            Vector2 uv0 = FaceUv(0), duv = FaceUv(1) - uv0;
            float phi = duv.sqrMagnitude > 1e-12f ? Mathf.Atan2(duv.y, duv.x) : 0f;
            float cs = Mathf.Cos(phi), sn = Mathf.Sin(phi);
            Vector2 Uv(float along, float depth) => uv0 + new Vector2(cs * along - sn * depth * sgn, sn * along + cs * depth * sgn);

            var fi = new int[m];
            var bi = new int[m];
            for (int i = 0; i < m; i++)
            {
                Vector3 nrm = i == 0 ? en[0] : i == m - 1 ? en[m - 2] : (en[i - 1] + en[i]).normalized;
                float d = (B[i] - F[i]).magnitude;
                fi[i] = c.mb.AddVertex(F[i], nrm, Uv(l[i], 0f));
                bi[i] = c.mb.AddVertex(B[i], nrm, Uv(l[i], d));
            }
            for (int i = 0; i < m - 1; i++) EmitQuad(c, fi[i], fi[i + 1], bi[i + 1], bi[i], SlotJamb);
        }

        static void NicheBack(Ctx c, List<Vector2> loop, float x, int side)
        {
            var face = new SideFace(c, side, x);
            face.Fill(new List<Vector2>(loop));
        }

        /// <summary>
        /// The hole's outline in (station, height), counter-clockwise, through every grid line it crosses
        /// (so it shares all vertices with the face). A door's outline is open at the bottom.
        /// </summary>
        static List<Vector2> HoleLoop(Hole h, List<float> us, List<float> vs, out bool closedLoop)
        {
            var r = new List<Vector2>();
            closedLoop = !h.door;
            if (h.circle)
            {
                r.AddRange(h.Arc(false));
                return r;
            }
            void Add(Vector2 p) { if (r.Count == 0 || (r[r.Count - 1] - p).sqrMagnitude > 1e-12f) r.Add(p); }
            // bottom, left to right
            if (!h.door)
                foreach (float u in us) if (u >= h.s0 - 1e-4f && u <= h.s1 + 1e-4f) Add(new Vector2(u, h.v0));
            // right side up to the spring line
            Add(new Vector2(h.s1, h.v0));
            foreach (float v in vs) if (v > h.v0 + 1e-4f && v <= h.spring + 1e-4f) Add(new Vector2(h.s1, v));
            if (h.curved)
            {
                var arc = h.Arc(false);
                for (int k = 1; k < arc.Count; k++) Add(arc[k]);
            }
            else
                for (int i = us.Count - 1; i >= 0; i--) if (us[i] >= h.s0 - 1e-4f && us[i] <= h.s1 + 1e-4f) Add(new Vector2(us[i], h.v1));
            // left side down
            for (int i = vs.Count - 1; i >= 0; i--) if (vs[i] > h.v0 + 1e-4f && vs[i] < h.spring - 1e-4f) Add(new Vector2(h.s0, vs[i]));
            if (h.door) Add(new Vector2(h.s0, h.v0));
            if (closedLoop && r.Count > 1 && (r[0] - r[r.Count - 1]).sqrMagnitude < 1e-12f) r.RemoveAt(r.Count - 1);
            return r;
        }
    }
}
