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
        /// <summary>Niche on the back face (and, for every kind, the side the opening faces).</summary>
        public bool back;
        public UnityEngine.Object source;
        /// <summary>Submesh of the reveals (and a niche's back); null = the wall's reveal slot.</summary>
        public int? jambSlot;
        public bool trim;
        public TrimSides trimSides;
        public float trimWidth, trimDepth;
        /// <summary>Submesh of the trim and sill; null = the reveal's slot.</summary>
        public int? trimSlot;
        /// <summary>The sill's slot (3.0, M6.5b); none: the trim's.</summary>
        public int? sillSlot;
        public bool sill;
        public float sillDepth, sillOverhang, sillThickness;
        /// <summary>A free outline (wall space, counter-clockwise, star-shaped around its centroid) instead of the shape: a boolean cutter woven in.</summary>
        public List<Vector2> polygon;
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
        /// <summary>Direction (plan) the wall's start / end is cut along, where it joins another wall; null = square.</summary>
        public Vector2? startCap, endCap;
        public readonly List<OpeningSpec> openings = new List<OpeningSpec>();
        /// <summary>Material zones on the faces: side (+1 front, -1 back), from and to along the wall, up to a height, slot. Later ones win.</summary>
        public readonly List<(int side, float s0, float s1, float top, int slot)> zones = new List<(int, float, float, float, int)>();
        /// <summary>Joint hubs this wall fills (where three or more walls meet): outlines in plan.</summary>
        public readonly List<List<Vector2>> hubs = new List<List<Vector2>>();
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
            /// <summary>Openings left out (or whose trim was left out) and why.</summary>
            public readonly List<(UnityEngine.Object source, string reason)> refused = new List<(UnityEngine.Object, string)>();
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
            /// <summary>A free outline (from a cutter); its ring of quads runs to the bounding box.</summary>
            public List<Vector2> poly;

            public bool Affects(int side) => (sideMask & (side > 0 ? 1 : 2)) != 0;
            public bool InRect(Vector2 c) => !circle && c.x > s0 && c.x < s1 && c.y > v0 && c.y < spring;
            public bool InRing(Vector2 c) => curved && c.x > s0 && c.x < s1 && c.y > (circle ? v0 : spring) && c.y < v1;

            public List<Vector2> Arc(bool box)
            {
                if (poly != null) return box ? PolyBox() : new List<Vector2>(poly);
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

            /// <summary>Position of a point on the bounding box, counter-clockwise from its bottom left corner (0 to 4).</summary>
            float Around(Vector2 p)
            {
                float w = Mathf.Max(1e-6f, s1 - s0), hh = Mathf.Max(1e-6f, v1 - v0);
                const float e = 1e-4f;
                if (Mathf.Abs(p.y - v0) < e) return Mathf.Clamp01((p.x - s0) / w) % 4f;
                if (Mathf.Abs(p.x - s1) < e) return 1f + Mathf.Clamp01((p.y - v0) / hh);
                if (Mathf.Abs(p.y - v1) < e) return 2f + Mathf.Clamp01((s1 - p.x) / w);
                return (3f + Mathf.Clamp01((v1 - p.y) / hh)) % 4f;
            }

            /// <summary>The box corners passed going counter-clockwise from a to b along the box.</summary>
            public List<Vector2> CornersBetween(Vector2 a, Vector2 b)
            {
                var r = new List<Vector2>();
                float ta = Around(a), tb = Around(b);
                if (tb < ta - 1e-5f) tb += 4f;
                var corners = new[] { new Vector2(s0, v0), new Vector2(s1, v0), new Vector2(s1, v1), new Vector2(s0, v1) };
                for (int c = 1; c <= 8; c++)
                {
                    float tc = c;
                    if (tc > ta + 1e-5f && tc < tb - 1e-5f) r.Add(corners[c % 4]);
                }
                return r;
            }

            /// <summary>Each outline point pushed out from the centroid to the bounding box.</summary>
            List<Vector2> PolyBox()
            {
                var r = new List<Vector2>(poly.Count);
                var c = new Vector2(cs, cv);
                foreach (var p in poly)
                {
                    Vector2 d = p - c;
                    float t = float.MaxValue;
                    if (d.x > 1e-7f) t = Mathf.Min(t, (s1 - c.x) / d.x); else if (d.x < -1e-7f) t = Mathf.Min(t, (s0 - c.x) / d.x);
                    if (d.y > 1e-7f) t = Mathf.Min(t, (v1 - c.y) / d.y); else if (d.y < -1e-7f) t = Mathf.Min(t, (v0 - c.y) / d.y);
                    r.Add(t < float.MaxValue ? c + d * t : p);
                }
                return r;
            }
        }

        // A6: a face's cells and what filling them needs, lent and given back (a drag remakes its walls on every move); per
        // thread (M9.5: walls are meshed on worker threads while a scene opens). What is made is the same as with new lists each time.
        [System.ThreadStatic] static List<List<Vector2>> cells;
        [System.ThreadStatic] static Stack<List<Vector2>> spare;
        [System.ThreadStatic] static List<Vector2> conformVerts, conformOut, clean;
        [System.ThreadStatic] static HashSet<(long, long)> conformSeen;
        [System.ThreadStatic] static List<(float, Vector2)> conformIns;
        [System.ThreadStatic] static List<int> ring, clipped, quadsOut, trisOut;
        [System.ThreadStatic] static List<D2> d2;

        static List<Vector2> Cell() { var l = spare.Count > 0 ? spare.Pop() : new List<Vector2>(8); l.Clear(); return l; }

        // M9.4d: the rest of what a wall's meshing needs, kept for the next one (per thread, as above)
        [System.ThreadStatic] static List<float> usBuf, vsBuf, uniqueA, uniqueB, sillStations;
        [System.ThreadStatic] static List<Dictionary<(long, long, int), int>> faceMaps;
        [System.ThreadStatic] static int faceMapsUsed;
        [System.ThreadStatic] static Dictionary<(long, int), int> topVertsBuf, botVertsBuf;
        [System.ThreadStatic] static List<int> capFront, capBack, jambOrder;
        [System.ThreadStatic] static List<Node2> trimLine;
        [System.ThreadStatic] static List<SweepFrame> sweepFrames;
        [System.ThreadStatic] static SweepProfile sweepProfile;
        [System.ThreadStatic] static List<Vector2> holeLoop, nicheLoop;
        [System.ThreadStatic] static Vector3[] bufA, bufB, bufC;
        [System.ThreadStatic] static Vector2[] bufSv;
        [System.ThreadStatic] static float[] bufL;
        [System.ThreadStatic] static int[] bufFi, bufBi;
        [System.ThreadStatic] static bool[] bufHard;

        // M9.5: a thread's buffers, made the first time it meshes a wall
        static void Pools()
        {
            if (cells != null) return;
            cells = new List<List<Vector2>>();
            spare = new Stack<List<Vector2>>();
            conformVerts = new List<Vector2>();
            conformOut = new List<Vector2>();
            clean = new List<Vector2>();
            conformSeen = new HashSet<(long, long)>();
            conformIns = new List<(float, Vector2)>();
            ring = new List<int>();
            clipped = new List<int>();
            quadsOut = new List<int>();
            trisOut = new List<int>();
            d2 = new List<D2>();
            usBuf = new List<float>();
            vsBuf = new List<float>();
            uniqueA = new List<float>();
            uniqueB = new List<float>();
            sillStations = new List<float>();
            faceMaps = new List<Dictionary<(long, long, int), int>>();
            topVertsBuf = new Dictionary<(long, int), int>();
            botVertsBuf = new Dictionary<(long, int), int>();
            capFront = new List<int>();
            capBack = new List<int>();
            jambOrder = new List<int>();
            trimLine = new List<Node2>();
            sweepFrames = new List<SweepFrame>();
            sweepProfile = new SweepProfile();
            holeLoop = new List<Vector2>();
            nicheLoop = new List<Vector2>();
            bufA = new Vector3[16];
            bufB = new Vector3[16];
            bufC = new Vector3[16];
            bufSv = new Vector2[16];
            bufL = new float[16];
            bufFi = new int[16];
            bufBi = new int[16];
            bufHard = new bool[16];
        }

        static T[] Buf<T>(ref T[] a, int n) { if (a.Length < n) a = new T[Mathf.Max(n, a.Length * 2)]; return a; }

        static Dictionary<(long, long, int), int> FaceMap()
        {
            if (faceMapsUsed == faceMaps.Count) faceMaps.Add(new Dictionary<(long, long, int), int>());
            var m = faceMaps[faceMapsUsed++];
            m.Clear();
            return m;
        }

        static SweepProfile Profile()
        {
            var p = sweepProfile;
            p.points.Clear(); p.edgeSubmesh.Clear(); p.edgeMidTrackU.Clear();
            p.closed = true;
            return p;
        }

        // M9.4d: its stages in the Profiler (time and GC.Alloc each)
        static readonly Unity.Profiling.ProfilerMarker mPath = new Unity.Profiling.ProfilerMarker("BB Wall: path"), mHoles = new Unity.Profiling.ProfilerMarker("BB Wall: holes"),
            mGrid = new Unity.Profiling.ProfilerMarker("BB Wall: grid"), mFaces = new Unity.Profiling.ProfilerMarker("BB Wall: faces"), mEdges = new Unity.Profiling.ProfilerMarker("BB Wall: top, bottom, caps"),
            mJambs = new Unity.Profiling.ProfilerMarker("BB Wall: jambs"), mTrim = new Unity.Profiling.ProfilerMarker("BB Wall: trim and sill");

        public static Result Build(MeshBuilder mb, WallSpec spec)
        {
            Pools();
            var res = new Result();
            faceMapsUsed = 0;
            mb.EnsureSubmeshes(SlotCount);
            if (spec.path.Count < 2) return res;
            WallPath path;
            using (mPath.Auto()) path = new WallPath(spec.path, spec.closed, spec.startCap, spec.endCap);
            res.path = path;
            float L = path.Length;
            float t = Mathf.Max(0.01f, spec.thickness);
            float bottom = spec.bottom, top = Mathf.Max(spec.bottom + 0.05f, spec.top);
            float xF = spec.offset + t * 0.5f, xB = spec.offset - t * 0.5f;
            if (L < 1e-4f) return res;

            List<Hole> holes;
            using (mHoles.Auto()) holes = MakeHoles(spec, path, bottom, top, t, res);

            // grid lines
            var grid = mGrid.Auto();
            var us = usBuf;
            us.Clear();
            us.AddRange(path.stations);
            foreach (var z in spec.zones) { us.Add(Mathf.Clamp(z.s0, 0f, L)); us.Add(Mathf.Clamp(z.s1, 0f, L)); }
            var vs = vsBuf;
            vs.Clear();
            vs.Add(bottom); vs.Add(top);
            foreach (var z in spec.zones) if (z.top > bottom + 0.01f && z.top < top - 0.01f) vs.Add(z.top);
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
            us = SortUnique(us, uniqueA);
            vs = SortUnique(vs, uniqueB);

            var ctx = new Ctx { mb = mb, path = path, t = t, top = top, bottom = bottom, xF = xF, xB = xB, offset = spec.offset, zones = spec.zones };
            grid.Dispose();

            // front and back faces
            var faces = mFaces.Auto();
            for (int side = 1; side >= -1; side -= 2)
            {
                var polys = cells;
                polys.Clear();
                for (int i = 0; i + 1 < us.Count; i++)
                    for (int j = 0; j + 1 < vs.Count; j++)
                    {
                        var c = new Vector2((us[i] + us[i + 1]) * 0.5f, (vs[j] + vs[j + 1]) * 0.5f);
                        bool skip = false;
                        foreach (var h in holes)
                            if (h.Affects(side) && (h.InRect(c) || h.InRing(c))) { skip = true; break; }
                        if (skip) continue;
                        var quad = Cell();
                        quad.Add(new Vector2(us[i], vs[j])); quad.Add(new Vector2(us[i + 1], vs[j])); quad.Add(new Vector2(us[i + 1], vs[j + 1])); quad.Add(new Vector2(us[i], vs[j + 1]));
                        polys.Add(quad);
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
                        var cell = Cell();
                        cell.Add(a[k]); cell.Add(b[k]);
                        // the box's corners between the two rays (a free outline does not always reach them)
                        if (h.poly != null) cell.AddRange(h.CornersBetween(b[k], b[k1]));
                        cell.Add(b[k1]);
                        cell.Add(a[k1]);
                        polys.Add(cell);
                    }
                }
                Conform(polys);
                var face = new SideFace(ctx, side);
                foreach (var poly in polys) face.Fill(poly);
                foreach (var poly in polys) spare.Push(poly);
                polys.Clear();
            }

            faces.Dispose();
            using (mEdges.Auto()) { TopAndBottom(ctx, us, holes); if (!path.closed) Caps(ctx, vs); }
            using (mJambs.Auto()) foreach (var h in holes) Jambs(ctx, h, us, vs);
            using (mTrim.Auto()) foreach (var h in holes) TrimAndSill(ctx, h, res);
            foreach (var h in holes) res.built.Add(h.spec);
            // the hub where three or more walls meet: its top and bottom (its sides are the walls' ends)
            foreach (var hub in spec.hubs)
            {
                if (hub.Count < 3) continue;
                PlanarFill.Add(mb, hub.ConvertAll(q => new Vector3(q.x, top, q.y)), Vector3.up, UvFrame.Planar(Vector3.up), SlotEdge);
                PlanarFill.Add(mb, hub.ConvertAll(q => new Vector3(q.x, bottom, q.y)), Vector3.down, UvFrame.Planar(Vector3.down), SlotEdge);
            }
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
                if (w < 0.05f || hgt < 0.05f) { Refuse(res, o.source, name, "too small."); continue; }
                var h = new Hole { spec = o, door = o.kind == OpeningKind.Door, niche = o.kind == OpeningKind.Niche };
                h.s0 = o.s0; h.s1 = o.s1;
                if (h.s0 < Margin || h.s1 > L - Margin)
                {
                    Refuse(res, o.source, name, "does not fit between the wall's ends.");
                    continue;
                }
                if (path.HasHardNodeInside(h.s0, h.s1))
                {
                    Refuse(res, o.source, name, "crosses a sharp corner of the wall.");
                    continue;
                }
                // the inside of a sharp corner is shorter than the centre line: keep the reveal square on both faces
                int p0 = path.Piece(h.s0 + 1e-5f), p1 = path.Piece(h.s1 - 1e-5f);
                float xF0 = spec.offset + t * 0.5f, xB0 = spec.offset - t * 0.5f;
                path.CornerClearance(p0, xF0, xB0, out float clearStart, out _);
                path.CornerClearance(p1, xF0, xB0, out _, out float clearEnd);
                if (h.s0 - path.stations[p0] < clearStart - 1e-4f || path.stations[p1 + 1] - h.s1 < clearEnd - 1e-4f)
                {
                    Refuse(res, o.source, name, "too close to a sharp corner of the wall.");
                    continue;
                }
                if (o.polygon != null)
                {
                    // a free outline: it must stay inside the wall's height
                    if (o.v0 < bottom + Margin - 1e-4f || o.v1 > top - Margin + 1e-4f) { Refuse(res, o.source, name, "reaches the wall's top or bottom (only rectangular cuts can make doors)."); continue; }
                    h.v0 = o.v0; h.v1 = o.v1;
                    // points a hair away from the bounding box sit on it (no sliver cells)
                    const float snap = 2e-3f;
                    h.poly = o.polygon.ConvertAll(p => new Vector2(
                        Mathf.Abs(p.x - h.s0) < snap ? h.s0 : Mathf.Abs(p.x - h.s1) < snap ? h.s1 : p.x,
                        Mathf.Abs(p.y - h.v0) < snap ? h.v0 : Mathf.Abs(p.y - h.v1) < snap ? h.v1 : p.y));
                    for (int i = h.poly.Count - 1; i >= 0 && h.poly.Count > 3; i--)
                        if ((h.poly[i] - h.poly[(i + 1) % h.poly.Count]).sqrMagnitude < 1e-8f) h.poly.RemoveAt(i);
                    h.curved = h.circle = true;
                    h.spring = h.v0;
                    Vector2 c = Vector2.zero;
                    foreach (var p in h.poly) c += p;
                    c /= h.poly.Count;
                    h.cs = c.x; h.cv = c.y;
                    h.rx = (h.s1 - h.s0) * 0.5f; h.ry = (h.v1 - h.v0) * 0.5f;
                    h.seg = h.poly.Count;
                    if (h.niche)
                    {
                        h.nicheSide = o.back ? -1 : 1;
                        h.sideMask = o.back ? 2 : 1;
                        h.depth = Mathf.Clamp(o.nicheDepth, 0.005f, t - 0.01f);
                    }
                    else h.sideMask = 3;
                    goto Overlap;
                }
                h.v0 = h.door ? bottom : Mathf.Max(o.v0, bottom + Margin);
                h.v1 = Mathf.Min(h.v0 + hgt, top - Margin);
                if (h.v1 - h.v0 < 0.05f) { Refuse(res, o.source, name, "does not fit under the wall's top."); continue; }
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

                Overlap:
                bool overlap = false;
                foreach (var other in holes)
                    if ((other.sideMask & h.sideMask) != 0 && h.s0 < other.s1 + 0.01f && other.s0 < h.s1 + 0.01f &&
                        h.v0 < other.v1 + 0.01f && other.v0 < h.v1 + 0.01f) { overlap = true; break; }
                if (overlap) { Refuse(res, o.source, name, "overlaps another opening."); continue; }
                holes.Add(h);
            }
            return holes;
        }

        static void Refuse(Result res, UnityEngine.Object source, string name, string reason)
        {
            res.warnings.Add($"{name}: {reason}");
            res.refused.Add((source, reason));
        }

        /// <summary>The grid line value within 1e-4 of x (so shared points are exactly equal), else x.</summary>
        static float OnLine(float x, List<float> lines)
        {
            foreach (float l in lines) if (Mathf.Abs(l - x) <= 1e-4f) return l;
            return x;
        }

        static List<float> SortUnique(List<float> l, List<float> r)
        {
            l.Sort();
            r.Clear();
            foreach (float x in l) if (r.Count == 0 || x - r[r.Count - 1] > 1e-4f) r.Add(x);
            return r;
        }

        /// <summary>Inserts every polygon vertex that lies on another polygon's edge into that edge (no T-junctions).</summary>
        static void Conform(List<List<Vector2>> polys)
        {
            var verts = conformVerts;
            var seen = conformSeen;
            verts.Clear();
            seen.Clear();
            foreach (var p in polys)
                foreach (var v in p)
                    if (seen.Add(Key(v))) verts.Add(v);
            for (int pi = 0; pi < polys.Count; pi++)
            {
                var p = polys[pi];
                var o = conformOut;
                o.Clear();
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 a = p[i], b = p[(i + 1) % p.Count];
                    o.Add(a);
                    Vector2 ab = b - a;
                    float len2 = ab.sqrMagnitude;
                    if (len2 < 1e-12f) continue;
                    Vector2 min = Vector2.Min(a, b) - Vector2.one * Eps, max = Vector2.Max(a, b) + Vector2.one * Eps;
                    var ins = conformIns;
                    ins.Clear();
                    foreach (var v in verts)
                    {
                        if (v.x < min.x || v.y < min.y || v.x > max.x || v.y > max.y) continue;
                        float tt = Vector2.Dot(v - a, ab) / len2;
                        if (tt <= 1e-5f || tt >= 1f - 1e-5f) continue;
                        float dist = Mathf.Abs(ab.x * (v.y - a.y) - ab.y * (v.x - a.x)) / Mathf.Sqrt(len2);
                        if (dist > Eps) continue;
                        ins.Add((tt, v));
                    }
                    if (ins.Count == 0) continue;
                    ins.Sort((x, y) => x.Item1.CompareTo(y.Item1));
                    foreach (var x in ins) o.Add(x.Item2);
                }
                p.Clear();
                p.AddRange(o); // into the same list (it is lent)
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
            public List<(int side, float s0, float s1, float top, int slot)> zones;

            /// <summary>The face's slot at this distance along the wall and height (a zone's, else the side's own).</summary>
            public int Slot(int side, float s = float.NaN, float v = float.NegativeInfinity)
            {
                if (zones != null && !float.IsNaN(s))
                    for (int i = zones.Count - 1; i >= 0; i--)
                        if (zones[i].side == side && s > zones[i].s0 && s < zones[i].s1 && v < zones[i].top) return zones[i].slot;
                return side > 0 ? SlotFront : SlotBack;
            }
        }

        /// <summary>Front or back face: polygons in (station, height) turned into quads on the wall.</summary>
        sealed class SideFace
        {
            readonly Ctx c;
            readonly int side;
            readonly float x;
            readonly Dictionary<(long, long, int), int> verts = FaceMap();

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
                var pts = Clean(poly);
                if (pts.Count < 3) return;
                Vector2 centroid = Vector2.zero;
                foreach (var p in pts) centroid += p;
                centroid /= pts.Count;
                if (slot < 0) slot = c.Slot(side, centroid.x, centroid.y);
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
            var r = clean; // used at once by the caller, before the next
            r.Clear();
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
            Pools();
            int n = pts.Count;
            double area = 0;
            for (int i = 0; i < n; i++) area += (double)pts[i].x * pts[(i + 1) % n].y - (double)pts[(i + 1) % n].x * pts[i].y;
            ring.Clear();
            for (int i = 0; i < n; i++) ring.Add(area >= 0 ? i : n - 1 - i);
            d2.Clear();
            foreach (var p in pts) d2.Add(new D2(p.x, p.y));

            double Cross(int a, int b, int c) =>
                (pts[b].x - pts[a].x) * (double)(pts[c].y - pts[a].y) - (pts[b].y - pts[a].y) * (double)(pts[c].x - pts[a].x);

            var result = clipped;
            result.Clear();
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
            PlanarFill.Pair(d2, result, quadsOut, trisOut);
            quads = quadsOut; // used at once by the caller, before the next
            tris = trisOut;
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
            var topVerts = topVertsBuf; topVerts.Clear();
            var botVerts = botVertsBuf; botVerts.Clear();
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
                var frame = path.Frame(end == 0 ? 0 : path.NodeCount - 1);
                Vector3 tangent = frame.tangent.normalized;
                // the cap lies in the end's cut (square, or mitred where the wall joins another one)
                Vector3 n = Vector3.Cross(frame.right, Vector3.up).normalized;
                if (Vector3.Dot(n, tangent) < 0f) n = -n;
                if (end == 0) n = -n;
                float uF = path.TrackLength(s, c.xF);
                int Vert(float x, float y)
                {
                    float u = end == 0 ? uF - (c.xF - x) : uF + (c.xF - x);
                    return c.mb.AddVertex(path.Position(s, x, y), n, new Vector2(u, y));
                }
                var front = capFront; front.Clear();
                var back = capBack; back.Clear();
                foreach (float v in vs) { front.Add(Vert(c.xF, v)); back.Add(Vert(c.xB, v)); }
                for (int j = 0; j + 1 < vs.Count; j++)
                    EmitQuad(c, front[j], front[j + 1], back[j + 1], back[j], SlotEdge);
            }
        }

        // ------------------------------------------------------------------ trim and sill

        /// <summary>
        /// The trim (a frame around the hole on the wall's face) and the sill (under a window). Both are closed quad
        /// solids swept along the wall, so they follow rounded walls; a frame's texture runs around it.
        /// </summary>
        static void TrimAndSill(Ctx c, Hole h, Result res)
        {
            var o = h.spec;
            if (!o.trim && !(o.sill && o.kind == OpeningKind.Window)) return;
            string name = o.source != null ? o.source.name : "Opening";
            int slot = o.trimSlot ?? JambSlot(h);
            int facing = o.back ? -1 : 1;
            var sides = new List<int>();
            if (h.niche) sides.Add(h.nicheSide);
            else
            {
                if (!o.trim || o.trimSides != TrimSides.Inside) sides.Add(facing);
                if (o.trim && o.trimSides != TrimSides.Outside) sides.Add(-facing);
            }
            float w = o.trim ? Mathf.Max(0.005f, o.trimWidth) : 0f;
            float depth = o.trim ? Mathf.Max(0.002f, o.trimDepth) : 0f;
            // a sill only on the side the window faces (a niche's only if it opens there), whichever sides have trim
            bool sill = o.sill && o.kind == OpeningKind.Window && (!h.niche || h.nicheSide == facing);
            float sillT = Mathf.Max(0.005f, o.sillThickness);
            float hi = h.v1 + w;
            bool Fits(float reach, float lo) =>
                !(h.s0 - reach < 0f && !c.path.closed || h.s1 + reach > c.path.Length && !c.path.closed ||
                  c.path.HasHardNodeInside(h.s0 - reach, h.s1 + reach) || hi > c.top + 1e-4f || lo < c.bottom - 1e-4f);
            // trim and sill are checked apart: a sill that does not fit leaves the trim
            if (o.trim && !Fits(w, h.door ? c.bottom : h.v0 - w))
            {
                Refuse(res, o.source, name, "no room for its trim (it would pass the wall's end, top, bottom or a sharp corner).");
                return;
            }
            float reach = w + (sill ? Mathf.Max(0f, o.sillOverhang) : 0f);
            if (sill && !Fits(reach, h.v0 - sillT))
            {
                Refuse(res, o.source, name, "no room for its sill (it would pass the wall's end, bottom or a sharp corner); the trim is kept.");
                sill = false;
            }
            if (o.trim) foreach (int side in sides) Frame(c, h, side, w, depth, sill && side == facing, slot);
            if (sill) Sill(c, h, facing, h.s0 - reach, h.s1 + reach, (o.trim && sides.Contains(facing) ? depth : 0f) + Mathf.Max(0f, o.sillDepth), sillT, o.sillSlot ?? slot);
        }

        /// <summary>The trim's centre line around the hole (in station / height), outside the hole by half its width.</summary>
        static List<Node2> TrimLine(Hole h, float w, bool openBottom)
        {
            var l = trimLine; // used at once by the caller, before the next
            l.Clear();
            if (h.circle)
            {
                for (int k = 0; k < h.seg; k++)
                {
                    float a = -Mathf.PI * 0.5f + 2f * Mathf.PI * k / h.seg;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var p = new Vector2(h.cs + (h.rx + w * 0.5f) * dir.x, h.cv + (h.ry + w * 0.5f) * dir.y);
                    var tan = new Vector2(-(h.rx + w * 0.5f) * dir.y, (h.ry + w * 0.5f) * dir.x).normalized;
                    l.Add(new Node2(p, tan, false));
                }
                return l;
            }
            float s0 = h.s0 - w * 0.5f, s1 = h.s1 + w * 0.5f;
            float bottom = openBottom ? h.v0 : h.v0 - w * 0.5f;
            if (openBottom) l.Add(Node2.Hard(s1, bottom));
            else { l.Add(Node2.Hard(s0, bottom)); l.Add(Node2.Hard(s1, bottom)); }
            if (h.curved)
            {
                // legs up to the spring line, then the arch (its rise grows with the trim)
                float rx = h.rx + w * 0.5f, ry = h.ry + w * 0.5f;
                l.Add(new Node2(new Vector2(s1, h.spring), Vector2.up, false));
                for (int k = 1; k < h.seg; k++)
                {
                    float a = Mathf.PI * k / h.seg;
                    var p = new Vector2(h.cs + rx * Mathf.Cos(a), h.spring + ry * Mathf.Sin(a));
                    var tan = new Vector2(-rx * Mathf.Sin(a), ry * Mathf.Cos(a)).normalized;
                    l.Add(new Node2(p, tan, false));
                }
                l.Add(new Node2(new Vector2(s0, h.spring), Vector2.down, false));
            }
            else
            {
                l.Add(Node2.Hard(s1, h.v1 + w * 0.5f));
                l.Add(Node2.Hard(s0, h.v1 + w * 0.5f));
            }
            if (openBottom) l.Add(Node2.Hard(s0, bottom));
            return l;
        }

        /// <summary>A frame of width w standing out <paramref name="depth"/> from the face, swept around the hole.</summary>
        static void Frame(Ctx c, Hole h, int side, float w, float depth, bool onSill, int slot)
        {
            bool open = h.door || onSill;
            var line = TrimLine(h, w, open);
            if (line.Count < 2) return;
            float xFace = h.niche ? (h.nicheSide > 0 ? c.xF : c.xB) : c.SideX(side);
            var path = c.path;
            int n = line.Count;
            // points on the face and their frames: right = outward in the face's plane, up = out of the wall
            var pos = Buf(ref bufA, n);
            var nrm = Buf(ref bufB, n);
            for (int i = 0; i < n; i++)
            {
                var p = line[i].p;
                pos[i] = path.Position(p.x, xFace, p.y);
                nrm[i] = path.Normal(p.x, path.Piece(p.x)) * side;
            }
            Vector3 Dir(int i, int j) => (pos[j] - pos[i]).normalized;
            Vector3 centre = path.Position(h.cs, xFace, (h.v0 + h.v1) * 0.5f);
            var frames = sweepFrames;
            frames.Clear();
            for (int i = 0; i < n; i++)
            {
                bool hasPrev = !open || i > 0, hasNext = !open || i < n - 1;
                Vector3 dIn = hasPrev ? Dir((i - 1 + n) % n, i) : Vector3.zero;
                Vector3 dOut = hasNext ? Dir(i, (i + 1) % n) : Vector3.zero;
                Vector3 Out(Vector3 d)
                {
                    Vector3 r = Vector3.Cross(nrm[i], d).normalized;
                    return Vector3.Dot(r, pos[i] - centre) >= 0f ? r : -r;
                }
                var f = new SweepFrame { origin = pos[i], up = nrm[i], scale = 1f };
                if (!hasPrev || !hasNext)
                {
                    Vector3 d = hasNext ? dOut : dIn;
                    f.right = Out(d); f.tangent = d; f.hard = true;
                }
                else if (!line[i].hard)
                {
                    Vector3 d = (dIn + dOut).normalized;
                    f.right = Out(d); f.tangent = d; f.hard = false;
                }
                else
                {
                    Vector3 rin = Out(dIn), rout = Out(dOut);
                    Vector3 m = (rin + rout).normalized;
                    f.right = m;
                    f.scale = 1f / Mathf.Max(0.2f, Vector3.Dot(m, rin));
                    f.tangent = (dIn + dOut).normalized;
                    f.hard = true;
                }
                frames.Add(f);
            }
            // the sweep runs along Cross(right, up); turn the loop around when it runs the other way
            if (Vector3.Dot(Vector3.Cross(frames[0].right, frames[0].up), open ? Dir(0, 1) : Dir(0, 1)) < 0f)
            {
                frames.Reverse();
                for (int i = 0; i < frames.Count; i++) { var f = frames[i]; f.tangent = -f.tangent; frames[i] = f; }
            }
            // section: x across the frame (centred on the line), y out of the wall; front face is edge 1
            var profile = Profile();
            float hw = w * 0.5f;
            profile.Add(Node2.Hard(hw, 0f), slot);
            profile.Add(Node2.Hard(hw, depth), slot);
            profile.Add(Node2.Hard(-hw, depth), slot);
            profile.Add(Node2.Hard(-hw, 0f), slot);
            var opt = SweepOptions.Default;
            opt.capStart = opt.capEnd = open;
            opt.capHingeEdge = 1;
            Sweep.Build(c.mb, frames, !open, profile, opt);
        }

        /// <summary>A sill: a slab under the hole from s0 to s1, standing out <paramref name="depth"/> from the face.</summary>
        static void Sill(Ctx c, Hole h, int side, float s0, float s1, float depth, float thickness, int slot)
        {
            var path = c.path;
            float xFace = c.SideX(side);
            var stations = sillStations;
            stations.Clear();
            stations.Add(s0);
            foreach (float st in path.stations) if (st > s0 + 1e-4f && st < s1 - 1e-4f) stations.Add(st);
            stations.Add(s1);
            if (side < 0) stations.Reverse(); // the sweep runs along Cross(right, up): left to right seen from that face
            var frames = sweepFrames;
            frames.Clear();
            for (int i = 0; i < stations.Count; i++)
            {
                float st = stations[i];
                Vector3 n = path.Normal(st, path.Piece(st)) * side;
                bool end = i == 0 || i == stations.Count - 1;
                frames.Add(new SweepFrame
                {
                    origin = path.Position(st, xFace, h.v0),
                    right = n,
                    up = Vector3.up,
                    scale = 1f,
                    tangent = Vector3.Cross(n, Vector3.up),
                    hard = end,
                });
            }
            var profile = Profile();
            profile.Add(Node2.Hard(depth, -thickness), slot);
            profile.Add(Node2.Hard(depth, 0f), slot);
            profile.Add(Node2.Hard(0f, 0f), slot);
            profile.Add(Node2.Hard(0f, -thickness), slot);
            var opt = SweepOptions.Default;
            opt.capStart = opt.capEnd = true;
            opt.capHingeEdge = 1;
            Sweep.Build(c.mb, frames, false, profile, opt);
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
            var hard = Buf(ref bufHard, n);
            for (int i = 0; i < n; i++)
            {
                if (!closedLoop && (i == 0 || i == n - 1)) { hard[i] = true; continue; }
                Vector2 e0 = (loop[i] - loop[(i - 1 + n) % n]).normalized, e1 = (loop[(i + 1) % n] - loop[i]).normalized;
                hard[i] = Vector2.Dot(e0, e1) < Mathf.Cos(25f * Mathf.Deg2Rad);
            }
            var order = jambOrder;
            order.Clear();
            int start = 0;
            if (closedLoop)
            {
                start = Array.IndexOf(hard, true, 0, n);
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

            if (h.niche) NicheBack(c, loop, xBk, sideA, h.spec.jambSlot ?? -1);
        }

        static int JambSlot(Hole h) => h.spec.jambSlot ?? SlotJamb;

        static void Strip(Ctx c, Hole h, List<Vector2> loop, List<int> order, int k0, int k1, float xA, float xB, int sideA, Vector3 centre)
        {
            var path = c.path;
            int m = k1 - k0 + 1;
            var F = Buf(ref bufA, m);
            var B = Buf(ref bufB, m);
            var sv = Buf(ref bufSv, m);
            for (int i = 0; i < m; i++)
            {
                sv[i] = loop[order[k0 + i]];
                F[i] = path.Position(sv[i].x, xA, sv[i].y);
                B[i] = path.Position(sv[i].x, xB, sv[i].y);
            }
            // edge normals, pointing into the hole
            var en = Buf(ref bufC, m - 1);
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
            var l = Buf(ref bufL, m);
            l[0] = 0f;
            for (int i = 1; i < m; i++) l[i] = l[i - 1] + (F[i] - F[i - 1]).magnitude;
            Vector3 e0 = F[1] - F[0], g0 = B[0] - F[0];
            float sgn = Vector3.Dot(Vector3.Cross(e0, g0), -en[0]) >= 0 ? 1f : -1f;
            Vector2 uv0 = FaceUv(0), duv = FaceUv(1) - uv0;
            float phi = duv.sqrMagnitude > 1e-12f ? Mathf.Atan2(duv.y, duv.x) : 0f;
            float cs = Mathf.Cos(phi), sn = Mathf.Sin(phi);
            Vector2 Uv(float along, float depth) => uv0 + new Vector2(cs * along - sn * depth * sgn, sn * along + cs * depth * sgn);

            var fi = Buf(ref bufFi, m);
            var bi = Buf(ref bufBi, m);
            for (int i = 0; i < m; i++)
            {
                Vector3 nrm = i == 0 ? en[0] : i == m - 1 ? en[m - 2] : (en[i - 1] + en[i]).normalized;
                float d = (B[i] - F[i]).magnitude;
                fi[i] = c.mb.AddVertex(F[i], nrm, Uv(l[i], 0f));
                bi[i] = c.mb.AddVertex(B[i], nrm, Uv(l[i], d));
            }
            for (int i = 0; i < m - 1; i++) EmitQuad(c, fi[i], fi[i + 1], bi[i + 1], bi[i], JambSlot(h));
        }

        static void NicheBack(Ctx c, List<Vector2> loop, float x, int side, int slot)
        {
            var face = new SideFace(c, side, x);
            nicheLoop.Clear();
            nicheLoop.AddRange(loop);
            face.Fill(nicheLoop, slot);
        }

        /// <summary>
        /// The hole's outline in (station, height), counter-clockwise, through every grid line it crosses
        /// (so it shares all vertices with the face). A door's outline is open at the bottom.
        /// </summary>
        static List<Vector2> HoleLoop(Hole h, List<float> us, List<float> vs, out bool closedLoop)
        {
            var r = holeLoop; // used by one hole's jambs at a time
            r.Clear();
            closedLoop = !h.door;
            if (h.poly != null)
            {
                // a free outline: where a side lies on the bounding box, the face's grid lines meet it there too
                int n = h.poly.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = h.poly[i], q = h.poly[(i + 1) % n];
                    r.Add(p);
                    bool vertical = Mathf.Abs(p.x - q.x) < 1e-4f && (Mathf.Abs(p.x - h.s0) < 1e-4f || Mathf.Abs(p.x - h.s1) < 1e-4f);
                    bool horizontal = Mathf.Abs(p.y - q.y) < 1e-4f && (Mathf.Abs(p.y - h.v0) < 1e-4f || Mathf.Abs(p.y - h.v1) < 1e-4f);
                    if (vertical)
                    {
                        var cuts = vs.FindAll(v => v > Mathf.Min(p.y, q.y) + 1e-4f && v < Mathf.Max(p.y, q.y) - 1e-4f);
                        if (q.y < p.y) cuts.Reverse();
                        foreach (float v in cuts) r.Add(new Vector2(p.x, v));
                    }
                    else if (horizontal)
                    {
                        var cuts = us.FindAll(u => u > Mathf.Min(p.x, q.x) + 1e-4f && u < Mathf.Max(p.x, q.x) - 1e-4f);
                        if (q.x < p.x) cuts.Reverse();
                        foreach (float u in cuts) r.Add(new Vector2(u, p.y));
                    }
                }
                return r;
            }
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
