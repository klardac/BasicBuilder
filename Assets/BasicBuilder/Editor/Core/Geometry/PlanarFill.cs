using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Fills a flat polygon (a cap, a floor's top) with quads where it can: the polygon is triangulated
    /// (constrained Delaunay) and neighbouring triangles that form a convex, near-rectangular quad are paired.
    /// </summary>
    internal static class PlanarFill
    {
        /// <summary>Adds the polygon <paramref name="loop"/> (either winding) facing <paramref name="normal"/>.</summary>
        public static void Add(MeshBuilder mb, IReadOnlyList<Vector3> loop, Vector3 normal, UvFrame uv, int submesh,
            IReadOnlyList<IReadOnlyList<Vector3>> holes = null)
        {
            if (loop.Count < 3) return;
            normal = normal.normalized;
            Vector3 a = Mathf.Abs(normal.y) < 0.9f ? Vector3.Cross(Vector3.up, normal).normalized : Vector3.right;
            a = (a - normal * Vector3.Dot(a, normal)).normalized;
            Vector3 b = Vector3.Cross(normal, a); // (a, b) is counter-clockwise seen from the front

            // M9.4d: the outline's lists kept for the next call (a drag fills every cap, sill end and leaf on every move)
            var pts = addPts ??= new List<D2>();
            var verts = addVerts ??= new List<int>();
            pts.Clear(); verts.Clear();
            List<int> AddLoop(IReadOnlyList<Vector3> l, List<int> into)
            {
                var idx = into ?? new List<int>(l.Count);
                idx.Clear();
                foreach (var p in l)
                {
                    idx.Add(pts.Count);
                    pts.Add(new D2(Vector3.Dot(p, a), Vector3.Dot(p, b)));
                    verts.Add(mb.AddVertex(p, normal, uv.Map(p)));
                }
                return idx;
            }
            var outer = AddLoop(loop, addOuter ??= new List<int>());
            if (Poly2D.SignedArea(pts, outer) < 0) outer.Reverse();
            List<List<int>> holeIdx = null;
            if (holes != null)
            {
                holeIdx = addHoles ??= new List<List<int>>();
                holeIdx.Clear();
                int used = 0;
                addHoleLists ??= new List<List<int>>();
                foreach (var h in holes)
                    if (h != null && h.Count >= 3)
                    {
                        if (used == addHoleLists.Count) addHoleLists.Add(new List<int>());
                        holeIdx.Add(AddLoop(h, addHoleLists[used++]));
                    }
            }

            List<int> tris;
            List<int> quads, singles;
            if ((holeIdx == null || holeIdx.Count == 0) && Convex(pts, outer, true))
            {
                // convex (caps of columns, posts, rails): strips of quads across it, not a fan from one corner
                quads = ladderQuads ??= new List<int>();
                singles = ladderSingles ??= new List<int>();
                Ladder(pts, outer, quads, singles);
                for (int i = 0; i < quads.Count; i += 4)
                    mb.AddQuad(verts[quads[i]], verts[quads[i + 1]], verts[quads[i + 2]], verts[quads[i + 3]], submesh);
                for (int i = 0; i < singles.Count; i += 3)
                    mb.AddTriangle(verts[singles[i]], verts[singles[i + 1]], verts[singles[i + 2]], submesh);
                return;
            }
            tris = Poly2D.Triangulate(pts, outer, holeIdx, 1e-7);

            quads = ladderQuads ??= new List<int>();
            singles = ladderSingles ??= new List<int>();
            quads.Clear(); singles.Clear();
            Pair(pts, tris, quads, singles);
            for (int i = 0; i < quads.Count; i += 4)
                mb.AddQuad(verts[quads[i]], verts[quads[i + 1]], verts[quads[i + 2]], verts[quads[i + 3]], submesh);
            for (int i = 0; i < singles.Count; i += 3)
                mb.AddTriangle(verts[singles[i]], verts[singles[i + 1]], verts[singles[i + 2]], submesh);
        }

        [ThreadStatic] static List<D2> addPts;
        [ThreadStatic] static List<int> addVerts, addOuter, ladderQuads, ladderSingles;
        [ThreadStatic] static List<List<int>> addHoles, addHoleLists;

        static bool Convex(List<D2> pts, List<int> loop, bool allowStraight = false)
        {
            for (int i = 0; i < loop.Count; i++)
            {
                D2 p = pts[loop[i]], q = pts[loop[(i + 1) % loop.Count]], r = pts[loop[(i + 2) % loop.Count]];
                double c = D2.Cross(q - p, r - q);
                if (allowStraight ? c < -1e-12 : c <= 1e-12) return false;
            }
            return true;
        }

        /// <summary>
        /// Fills a convex counter-clockwise loop with a ladder of quads: rungs join the two sides walking from the
        /// loop's start (chosen so the rungs run across its longest extent); an odd count leaves one triangle.
        /// </summary>
        internal static void Ladder(List<D2> pts, List<int> loop, List<int> quads, List<int> singles)
        {
            int n = loop.Count;
            quads.Clear();
            singles.Clear();
            if (n == 3) { singles.AddRange(loop); return; }
            // start at one end of the longest diagonal, so the rungs are short
            int start = 0;
            double best = -1;
            for (int i = 0; i < n; i++)
            {
                double d = (pts[loop[i]] - pts[loop[(i + n / 2) % n]]).SqrMagnitude;
                if (d > best) { best = d; start = i; }
            }
            int L(int k) => loop[(start + k) % n];
            int a = 0, b = n - 1;
            while (b - a >= 3)
            {
                quads.Add(L(a)); quads.Add(L(a + 1)); quads.Add(L(b - 1)); quads.Add(L(b));
                a++; b--;
            }
            if (b - a == 2) { singles.Add(L(a)); singles.Add(L(a + 1)); singles.Add(L(b)); }
        }

        /// <summary>
        /// Greedily pairs counter-clockwise triangles that share an edge into convex quads, the most
        /// rectangular first. Quads come out counter-clockwise with their shared edge as the a-c diagonal.
        /// </summary>
        internal static void Pair(IReadOnlyList<D2> pts, List<int> tris, out List<int> quads, out List<int> singles)
        {
            quads = new List<int>();
            singles = new List<int>();
            Pair(pts, tris, quads, singles);
        }

        // A6: what one pairing needs, kept for the next (a drag fills many cells a move); main thread only
        [ThreadStatic] static Dictionary<(int, int), int> edgeOwner;
        [ThreadStatic] static List<(double score, int t1, int t2, int i, int l, int j, int k)> candidates;
        static bool[] used = new bool[16];

        /// <summary>As above, into <paramref name="quads"/> and <paramref name="singles"/> (cleared first).</summary>
        internal static void Pair(IReadOnlyList<D2> pts, List<int> tris, List<int> quads, List<int> singles)
        {
            int tc = tris.Count / 3;
            quads.Clear();
            singles.Clear();
            edgeOwner ??= new Dictionary<(int, int), int>();
            candidates ??= new List<(double, int, int, int, int, int, int)>();
            edgeOwner.Clear();
            for (int t = 0; t < tc; t++)
                for (int j = 0; j < 3; j++)
                    edgeOwner[(tris[t * 3 + j], tris[t * 3 + (j + 1) % 3])] = t;

            candidates.Clear();
            for (int t = 0; t < tc; t++)
                for (int e = 0; e < 3; e++)
                {
                    int i = tris[t * 3 + e], j = tris[t * 3 + (e + 1) % 3], k = tris[t * 3 + (e + 2) % 3];
                    if (!edgeOwner.TryGetValue((j, i), out int o) || o <= t) continue;
                    int l = -1;
                    for (int m = 0; m < 3; m++)
                    {
                        int x = tris[o * 3 + m];
                        if (x != i && x != j) { l = x; break; }
                    }
                    if (l < 0) continue;
                    // the quad i, l, j, k (counter-clockwise)
                    double score = Score(pts, i, l, j, k);
                    if (score < 0) continue;
                    candidates.Add((score, t, o, i, l, j, k));
                }
            candidates.Sort((x, y) => x.score.CompareTo(y.score));
            if (used.Length < tc) used = new bool[Math.Max(tc, used.Length * 2)];
            Array.Clear(used, 0, tc);
            foreach (var c in candidates)
            {
                if (used[c.t1] || used[c.t2]) continue;
                used[c.t1] = used[c.t2] = true;
                quads.Add(c.i); quads.Add(c.l); quads.Add(c.j); quads.Add(c.k);
            }
            for (int t = 0; t < tc; t++)
                if (!used[t]) { singles.Add(tris[t * 3]); singles.Add(tris[t * 3 + 1]); singles.Add(tris[t * 3 + 2]); }
        }

        /// <summary>Largest deviation of a corner from 90 degrees; -1 when the quad is not convex.</summary>
        static double Score(IReadOnlyList<D2> pts, int q0, int q1, int q2, int q3)
        {
            Span<int> q = stackalloc int[4] { q0, q1, q2, q3 };
            double worst = 0;
            for (int m = 0; m < 4; m++)
            {
                D2 p = pts[q[(m + 3) % 4]], c = pts[q[m]], n = pts[q[(m + 1) % 4]];
                D2 e0 = c - p, e1 = n - c;
                double cross = D2.Cross(e0, e1);
                if (cross <= 1e-12) return -1;
                double ang = Math.Atan2(cross, D2.Dot(e0, e1)); // turning angle, 90 deg for a rectangle
                worst = Math.Max(worst, Math.Abs(ang - Math.PI * 0.5));
            }
            return worst;
        }
    }
}
