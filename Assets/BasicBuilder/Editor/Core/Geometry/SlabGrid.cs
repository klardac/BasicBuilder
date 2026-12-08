using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Quad layout for a slab with holes (the way walls lay out their openings): the box around each hole is a ring of
    /// quads from the hole's outline out to the box, and lines through the box's sides and the ring's spokes run across
    /// the slab, so the rest is cut into rectangles (clipped by the outline). Works on convex outlines with star-shaped
    /// holes whose boxes are apart; anything else is left to the triangulating fill.
    /// </summary>
    internal static class SlabGrid
    {
        const float Eps = 1e-4f;

        sealed class Ring
        {
            public List<Vector2> hole;
            public Vector2 min, max, centre;
            public Vector2[] spoke;      // the point on the box straight out from each hole point
        }

        /// <param name="outline">Counter-clockwise, convex (collinear points allowed).</param>
        /// <param name="holes">Counter-clockwise, inside the outline.</param>
        /// <param name="loop">The outline with the points where the lines cross it (for the slab's sides).</param>
        /// <param name="faces">Counter-clockwise faces covering the outline minus the holes.</param>
        public static bool TryBuild(List<Node2> outline, List<List<Node2>> holes, out List<Node2> loop, out List<List<Vector2>> faces)
        {
            loop = null;
            faces = null;
            if (holes.Count == 0 || outline.Count < 3) return false;
            var outer = outline.ConvertAll(n => n.p);
            if (!Convex(outer)) return false;

            var rings = new List<Ring>();
            foreach (var h in holes)
            {
                var r = new Ring { hole = h.ConvertAll(n => n.p) };
                r.min = r.max = r.hole[0];
                foreach (var p in r.hole) { r.min = Vector2.Min(r.min, p); r.max = Vector2.Max(r.max, p); }
                if (r.max.x - r.min.x < 2f * Eps || r.max.y - r.min.y < 2f * Eps) return false;
                r.centre = (r.min + r.max) * 0.5f;
                // star-shaped from the box's centre: every spoke leaves the hole once
                for (int i = 0; i < r.hole.Count; i++)
                    if (Polyline.Cross(r.hole[i] - r.centre, r.hole[(i + 1) % r.hole.Count] - r.centre) <= 1e-9f) return false;
                // the box inside the outline, a little away from it
                foreach (var c in Corners(r.min, r.max))
                    if (!Inside(c, outer) || DistanceToLoop(c, outer) < Eps) return false;
                r.spoke = new Vector2[r.hole.Count];
                for (int i = 0; i < r.hole.Count; i++) r.spoke[i] = OnBox(r, r.hole[i]);
                rings.Add(r);
            }
            for (int i = 0; i < rings.Count; i++)
                for (int j = i + 1; j < rings.Count; j++)
                    if (rings[i].min.x < rings[j].max.x + Eps && rings[j].min.x < rings[i].max.x + Eps &&
                        rings[i].min.y < rings[j].max.y + Eps && rings[j].min.y < rings[i].max.y + Eps) return false;

            // the lines: the boxes' sides and the spokes' feet
            var xs = new List<float>();
            var zs = new List<float>();
            foreach (var r in rings)
            {
                xs.Add(r.min.x); xs.Add(r.max.x); zs.Add(r.min.y); zs.Add(r.max.y);
                foreach (var s in r.spoke)
                {
                    if (Near(s.y, r.min.y) || Near(s.y, r.max.y)) xs.Add(s.x);
                    if (Near(s.x, r.min.x) || Near(s.x, r.max.x)) zs.Add(s.y);
                }
            }
            xs = Merge(xs);
            zs = Merge(zs);
            // lines of other holes may cross a box: they end on its sides (the ring's faces take those points too)
            // the spokes' feet onto the merged lines
            foreach (var r in rings)
                for (int i = 0; i < r.spoke.Length; i++)
                {
                    var s = r.spoke[i];
                    if (Near(s.y, r.min.y) || Near(s.y, r.max.y)) s.x = Snap(s.x, xs);
                    if (Near(s.x, r.min.x) || Near(s.x, r.max.x)) s.y = Snap(s.y, zs);
                    r.spoke[i] = s;
                }

            // every point a face may have, so neighbouring faces share their corners exactly
            var points = new List<Vector2>();
            var looped = Augment(outer, xs, zs);
            points.AddRange(looped);
            foreach (float x in xs) foreach (float z in zs) points.Add(new Vector2(x, z));
            foreach (var r in rings) points.AddRange(r.hole);

            faces = new List<List<Vector2>>();
            // the cells between the lines
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in outer) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y); }
            var cx = new List<float> { minX - 1f }; cx.AddRange(xs); cx.Add(maxX + 1f);
            var cz = new List<float> { minZ - 1f }; cz.AddRange(zs); cz.Add(maxZ + 1f);
            for (int i = 0; i + 1 < cx.Count; i++)
                for (int j = 0; j + 1 < cz.Count; j++)
                {
                    var mid = new Vector2((cx[i] + cx[i + 1]) * 0.5f, (cz[j] + cz[j + 1]) * 0.5f);
                    if (rings.Exists(r => mid.x > r.min.x && mid.x < r.max.x && mid.y > r.min.y && mid.y < r.max.y)) continue;
                    var cell = Clip(outer, cx[i], cx[i + 1], cz[j], cz[j + 1]);
                    AddFace(faces, cell, points);
                }
            // the rings
            foreach (var r in rings)
            {
                var box = BoxPoints(r, xs, zs);
                int n = r.hole.Count;
                for (int k = 0; k < n; k++)
                {
                    int k1 = (k + 1) % n;
                    int a = Nearest(box, r.spoke[k]), b = Nearest(box, r.spoke[k1]);
                    var f = new List<Vector2>();
                    for (int m = a; ; m = (m + 1) % box.Count)
                    {
                        f.Add(box[m]);
                        if (m == b) break;
                    }
                    f.Add(r.hole[k1]);
                    f.Add(r.hole[k]);
                    AddFace(faces, f, points);
                }
            }
            // the faces must cover the slab exactly once
            float want = Area(outer), got = 0f;
            foreach (var r in rings) want -= Area(r.hole);
            foreach (var f in faces) got += Area(f);
            if (Mathf.Abs(want - got) > 1e-4f * Mathf.Max(1f, want)) { faces = null; return false; }

            loop = new List<Node2>();
            foreach (var p in looped)
            {
                int k = outer.FindIndex(q => (q - p).sqrMagnitude < 1e-12f);
                loop.Add(k >= 0 ? outline[k] : new Node2(p, false));
            }
            return true;
        }

        // ------------------------------------------------------------------ rings

        /// <summary>Where the ray from the box's centre through p leaves the box (snapped onto a corner close by).</summary>
        static Vector2 OnBox(Ring r, Vector2 p)
        {
            Vector2 d = p - r.centre;
            float t = float.MaxValue;
            if (d.x > 1e-9f) t = Mathf.Min(t, (r.max.x - r.centre.x) / d.x);
            if (d.x < -1e-9f) t = Mathf.Min(t, (r.min.x - r.centre.x) / d.x);
            if (d.y > 1e-9f) t = Mathf.Min(t, (r.max.y - r.centre.y) / d.y);
            if (d.y < -1e-9f) t = Mathf.Min(t, (r.min.y - r.centre.y) / d.y);
            var s = r.centre + d * t;
            s.x = Mathf.Clamp(s.x, r.min.x, r.max.x);
            s.y = Mathf.Clamp(s.y, r.min.y, r.max.y);
            foreach (var c in Corners(r.min, r.max)) if ((c - s).sqrMagnitude < Eps * Eps * 4f) return c;
            if (Near(s.x, r.min.x)) s.x = r.min.x; else if (Near(s.x, r.max.x)) s.x = r.max.x;
            if (Near(s.y, r.min.y)) s.y = r.min.y; else if (Near(s.y, r.max.y)) s.y = r.max.y;
            return s;
        }

        /// <summary>The box's boundary, counter-clockwise from its lower left corner, with every line crossing it.</summary>
        static List<Vector2> BoxPoints(Ring r, List<float> xs, List<float> zs)
        {
            var l = new List<Vector2>();
            var inX = xs.FindAll(x => x > r.min.x + Eps * 0.5f && x < r.max.x - Eps * 0.5f);
            var inZ = zs.FindAll(z => z > r.min.y + Eps * 0.5f && z < r.max.y - Eps * 0.5f);
            l.Add(new Vector2(r.min.x, r.min.y));
            foreach (float x in inX) l.Add(new Vector2(x, r.min.y));
            l.Add(new Vector2(r.max.x, r.min.y));
            foreach (float z in inZ) l.Add(new Vector2(r.max.x, z));
            l.Add(new Vector2(r.max.x, r.max.y));
            for (int i = inX.Count - 1; i >= 0; i--) l.Add(new Vector2(inX[i], r.max.y));
            l.Add(new Vector2(r.min.x, r.max.y));
            for (int i = inZ.Count - 1; i >= 0; i--) l.Add(new Vector2(r.min.x, inZ[i]));
            return l;
        }

        // ------------------------------------------------------------------ cells

        /// <summary>The outline with the points where the lines cross it.</summary>
        static List<Vector2> Augment(List<Vector2> outer, List<float> xs, List<float> zs)
        {
            var r = new List<Vector2>();
            for (int i = 0; i < outer.Count; i++)
            {
                Vector2 a = outer[i], b = outer[(i + 1) % outer.Count];
                r.Add(a);
                var cuts = new List<float>();
                foreach (float x in xs) if ((a.x - x) * (b.x - x) < 0f && Mathf.Abs(b.x - a.x) > 1e-9f) cuts.Add((x - a.x) / (b.x - a.x));
                foreach (float z in zs) if ((a.y - z) * (b.y - z) < 0f && Mathf.Abs(b.y - a.y) > 1e-9f) cuts.Add((z - a.y) / (b.y - a.y));
                cuts.Sort();
                float last = 0f;
                foreach (float t in cuts)
                {
                    if (t - last < 1e-6f || 1f - t < 1e-6f) continue;
                    var p = Vector2.Lerp(a, b, t);
                    // exactly on the line it crosses
                    foreach (float x in xs) if (Mathf.Abs(p.x - x) < Eps * 0.1f) p.x = x;
                    foreach (float z in zs) if (Mathf.Abs(p.y - z) < Eps * 0.1f) p.y = z;
                    if ((p - a).sqrMagnitude < 1e-12f || (p - b).sqrMagnitude < 1e-12f) continue;
                    r.Add(p);
                    last = t;
                }
            }
            return r;
        }

        /// <summary>Sutherland-Hodgman: the convex outline inside the rectangle.</summary>
        static List<Vector2> Clip(List<Vector2> poly, float x0, float x1, float z0, float z1)
        {
            var p = poly;
            p = ClipBy(p, q => q.x - x0, (a, b) => Cross(a, b, x0, true));
            p = ClipBy(p, q => x1 - q.x, (a, b) => Cross(a, b, x1, true));
            p = ClipBy(p, q => q.y - z0, (a, b) => Cross(a, b, z0, false));
            p = ClipBy(p, q => z1 - q.y, (a, b) => Cross(a, b, z1, false));
            return p;
        }

        static List<Vector2> ClipBy(List<Vector2> poly, System.Func<Vector2, float> side, System.Func<Vector2, Vector2, Vector2> cross)
        {
            var r = new List<Vector2>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                float sa = side(a), sb = side(b);
                if (sa >= 0f) r.Add(a);
                if (sa >= 0f != sb >= 0f && Mathf.Abs(sa - sb) > 1e-12f) r.Add(cross(a, b));
            }
            return r;
        }

        static Vector2 Cross(Vector2 a, Vector2 b, float v, bool x)
        {
            // in a fixed order, so both cells beside the line get the same point
            if (x ? a.x > b.x : a.y > b.y) (a, b) = (b, a);
            float t = x ? (v - a.x) / (b.x - a.x) : (v - a.y) / (b.y - a.y);
            var p = Vector2.Lerp(a, b, t);
            if (x) p.x = v; else p.y = v;
            return p;
        }

        // ------------------------------------------------------------------ faces

        static void AddFace(List<List<Vector2>> faces, List<Vector2> f, List<Vector2> points)
        {
            if (f.Count < 3) return;
            var r = new List<Vector2>();
            foreach (var p0 in f)
            {
                var p = SnapPoint(p0, points);
                if (r.Count > 0 && (r[r.Count - 1] - p).sqrMagnitude < 1e-12f) continue;
                r.Add(p);
            }
            while (r.Count > 1 && (r[0] - r[r.Count - 1]).sqrMagnitude < 1e-12f) r.RemoveAt(r.Count - 1);
            if (r.Count < 3 || Mathf.Abs(Area(r)) < 1e-8f) return;
            if (Area(r) < 0f) r.Reverse();
            faces.Add(r);
        }

        static Vector2 SnapPoint(Vector2 p, List<Vector2> points)
        {
            float best = Eps * Eps;
            var r = p;
            foreach (var q in points)
            {
                float d = (q - p).sqrMagnitude;
                if (d < best) { best = d; r = q; }
            }
            return r;
        }

        static int Nearest(List<Vector2> l, Vector2 p)
        {
            int best = 0;
            float d = float.MaxValue;
            for (int i = 0; i < l.Count; i++)
            {
                float e = (l[i] - p).sqrMagnitude;
                if (e < d) { d = e; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ small helpers

        static bool Near(float a, float b) => Mathf.Abs(a - b) < Eps;

        static List<float> Merge(List<float> v)
        {
            v.Sort();
            var r = new List<float>();
            foreach (float x in v) if (r.Count == 0 || x - r[r.Count - 1] > Eps) r.Add(x);
            return r;
        }

        static float Snap(float v, List<float> lines)
        {
            foreach (float l in lines) if (Mathf.Abs(l - v) <= Eps) return l;
            return v;
        }

        static IEnumerable<Vector2> Corners(Vector2 min, Vector2 max)
        {
            yield return min;
            yield return new Vector2(max.x, min.y);
            yield return max;
            yield return new Vector2(min.x, max.y);
        }

        static float Area(List<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++) a += Polyline.Cross(p[i], p[(i + 1) % p.Count]);
            return a * 0.5f;
        }

        static bool Convex(List<Vector2> p)
        {
            for (int i = 0; i < p.Count; i++)
                if (Polyline.Cross(p[(i + 1) % p.Count] - p[i], p[(i + 2) % p.Count] - p[(i + 1) % p.Count]) < -1e-7f) return false;
            return true;
        }

        static bool Inside(Vector2 p, List<Vector2> convex)
        {
            for (int i = 0; i < convex.Count; i++)
                if (Polyline.Cross(convex[(i + 1) % convex.Count] - convex[i], p - convex[i]) < 0f) return false;
            return true;
        }

        static float DistanceToLoop(Vector2 p, List<Vector2> loop)
        {
            float d = float.MaxValue;
            for (int i = 0; i < loop.Count; i++)
            {
                Vector2 a = loop[i], b = loop[(i + 1) % loop.Count], ab = b - a;
                float t = ab.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                d = Mathf.Min(d, (a + ab * t - p).magnitude);
            }
            return d;
        }
    }
}
