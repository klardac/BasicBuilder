using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The slopes of a hip or gable roof over any outline with square corners (a rectangle, L, T, U...). The outline's
    /// sides move in as the roof rises, and what a side sweeps is its slope: hips, valleys and ridges come out where
    /// they meet. Points are (x, inset, z): the plan in the outline's own frame, and how far in from the outline it is;
    /// the inset times the slope is the height.
    /// </summary>
    internal sealed class RoofPlan
    {
        /// <summary>A side that ends in a gable wall instead of a slope: where it is and reaches, and how far it was pulled out.</summary>
        public struct End
        {
            public (int heading, float at) side;
            public float lo, hi, pulled;
        }

        const float Eps = 1e-4f;

        public Vector2 origin, u, v;
        public readonly List<End> ends = new List<End>();
        List<Vector2> outline; // counter-clockwise, in the frame, its gable ends pulled out
        readonly List<Vector3> points = new List<Vector3>();

        /// <summary>The plan of an outline, or null when its corners are not all square.</summary>
        public static RoofPlan Of(List<Node2> nodes)
        {
            var pts = Polyline.EnsureCounterClockwise(new List<Node2>(nodes)).ConvertAll(n => n.p);
            for (int i = pts.Count - 1; i >= 0 && pts.Count > 3; i--)
            {
                Vector2 a = pts[i] - pts[(i + pts.Count - 1) % pts.Count], b = pts[(i + 1) % pts.Count] - pts[i];
                if (a.magnitude < Eps || Mathf.Abs(Polyline.Cross(a.normalized, b.normalized)) < 1e-3f && Vector2.Dot(a, b) >= 0f) pts.RemoveAt(i);
            }
            int n = pts.Count;
            if (n < 4 || n % 2 != 0) return null;
            Vector2 Dir(int i) => pts[(i + 1) % n] - pts[i % n];
            int longest = 0;
            for (int i = 0; i < n; i++)
            {
                if (Mathf.Abs(Vector2.Dot(Dir(i).normalized, Dir(i + 1).normalized)) > 1e-3f) return null;
                if (Dir(i).magnitude > Dir(longest).magnitude + 1e-3f) longest = i;
            }
            var plan = new RoofPlan { origin = pts[0], u = Dir(longest).normalized };
            plan.v = new Vector2(-plan.u.y, plan.u.x);
            var q = pts.ConvertAll(p => new Vector2(Vector2.Dot(p - plan.origin, plan.u), Vector2.Dot(p - plan.origin, plan.v)));
            // exactly along the frame's axes
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n, k = j == 0 ? i : j, from = j == 0 ? j : i;
                Vector2 d = q[j] - q[i], p = q[k];
                if (Mathf.Abs(d.x) > Mathf.Abs(d.y)) p.y = q[from].y; else p.x = q[from].x;
                q[k] = p;
            }
            // sides on one line are exactly on one line
            float One(float c, System.Func<Vector2, float> of) => q.Select(of).First(x => Mathf.Abs(x - c) < 1e-3f);
            plan.outline = q.ConvertAll(p => new Vector2(One(p.x, o => o.x), One(p.y, o => o.y)));
            return plan;
        }

        // ------------------------------------------------------------------ the outline's sides

        // headings: 0 along +x, 1 along +z, 2 along -x, 3 along -z; the inside is on the left
        static int Inward(int heading) => heading == 0 || heading == 3 ? 1 : -1;

        /// <summary>Plan direction to the inside of a side.</summary>
        public static Vector2 InwardDir(int heading) => heading % 2 == 0 ? new Vector2(0f, Inward(heading)) : new Vector2(Inward(heading), 0f);

        (int heading, float at) Side(int i)
        {
            Vector2 p = outline[i], d = outline[(i + 1) % outline.Count] - p;
            return Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (d.x > 0f ? 0 : 2, p.y) : (d.y > 0f ? 1 : 3, p.x);
        }

        List<(int heading, float at)> Sides() => Enumerable.Range(0, outline.Count).Select(Side).Distinct().ToList();

        /// <summary>Where a side's line is once it moved in by t.</summary>
        static float Line((int heading, float at) s, float t) => s.at + Inward(s.heading) * t;

        /// <summary>Where two sides that follow each other meet once they moved in by t.</summary>
        static Vector3 Corner((int heading, float at) a, (int heading, float at) b, float t) =>
            a.heading % 2 == 0 ? new Vector3(Line(b, t), t, Line(a, t)) : new Vector3(Line(a, t), t, Line(b, t));

        /// <summary>How far in a point is (negative: outside), measured square: the outline moved in by t is where this is over t.</summary>
        float Inset(Vector2 p)
        {
            float d = float.MaxValue;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                Vector2 lo = Vector2.Min(a, b), hi = Vector2.Max(a, b);
                d = Mathf.Min(d, Mathf.Max(Mathf.Max(lo.x - p.x, p.x - hi.x), Mathf.Max(lo.y - p.y, p.y - hi.y)));
            }
            return Shapes.PointInPolygon(p, outline) ? d : -d;
        }

        /// <summary>The insets over <paramref name="from"/> at which two sides can meet: between them the moved outline keeps its shape.</summary>
        List<float> Meetings(float from)
        {
            var sides = Sides();
            var r = new List<float>();
            foreach (var a in sides)
                foreach (var b in sides)
                    if ((a.heading == 0 && b.heading == 2 || a.heading == 3 && b.heading == 1) && (b.at - a.at) * 0.5f > from + Eps) r.Add((b.at - a.at) * 0.5f);
            r.Sort();
            for (int i = r.Count - 1; i > 0; i--) if (r[i] - r[i - 1] < Eps) r.RemoveAt(i);
            return r;
        }

        /// <summary>The outline moved in by t (out, when negative), as the sides it still has; it may be in several pieces.</summary>
        List<List<(int heading, float at)>> Moved(float t)
        {
            var sides = Sides();
            List<float> Lines(int odd)
            {
                var l = new List<float>();
                foreach (float c in sides.Where(s => s.heading % 2 == odd).Select(s => Line(s, t)).OrderBy(c => c)) if (l.Count == 0 || c - l[l.Count - 1] > 1e-5f) l.Add(c);
                return l;
            }
            List<float> xs = Lines(1), zs = Lines(0);
            bool Solid(int i, int j) => i >= 0 && j >= 0 && i + 1 < xs.Count && j + 1 < zs.Count &&
                Inset(new Vector2((xs[i] + xs[i + 1]) * 0.5f, (zs[j] + zs[j + 1]) * 0.5f)) > t;
            var next = new Dictionary<(int, int), List<(int heading, (int x, int z) to)>>();
            void Edge(int heading, (int, int) from, (int, int) to)
            {
                if (!next.TryGetValue(from, out var l)) next[from] = l = new List<(int, (int, int))>();
                l.Add((heading, to));
            }
            for (int i = 0; i + 1 < xs.Count; i++)
                for (int j = 0; j + 1 < zs.Count; j++)
                {
                    if (!Solid(i, j)) continue;
                    if (!Solid(i, j - 1)) Edge(0, (i, j), (i + 1, j));
                    if (!Solid(i + 1, j)) Edge(1, (i + 1, j), (i + 1, j + 1));
                    if (!Solid(i, j + 1)) Edge(2, (i + 1, j + 1), (i, j + 1));
                    if (!Solid(i - 1, j)) Edge(3, (i, j + 1), (i, j));
                }
            var loops = new List<List<(int, float)>>();
            while (next.Count > 0)
            {
                var start = next.Keys.First();
                var at = start;
                int heading = -1;
                var loop = new List<(int heading, float at)>();
                do
                {
                    // two pieces that only touch at a corner stay two: turn left first
                    var l = next[at];
                    int h = heading;
                    var e = h < 0 ? l[0] : l.OrderBy(c => c.heading == (h + 1) % 4 ? 0 : c.heading == h ? 1 : 2).First();
                    l.Remove(e);
                    if (l.Count == 0) next.Remove(at);
                    float line = e.heading % 2 == 0 ? zs[at.Item2] : xs[at.Item1];
                    var side = sides.Where(s => s.heading == e.heading).OrderBy(s => Mathf.Abs(Line(s, t) - line)).First();
                    if (loop.Count == 0 || loop[loop.Count - 1] != side) loop.Add(side);
                    heading = e.heading;
                    at = e.to;
                } while (at != start);
                if (loop.Count > 1 && loop[0] == loop[loop.Count - 1]) loop.RemoveAt(loop.Count - 1);
                loops.Add(loop);
            }
            return loops;
        }

        // ------------------------------------------------------------------ gables

        /// <summary>
        /// Ends the roof's wings in gables: a rectangle's short sides (its long ones when turned), and on other outlines
        /// every side whose slope would be a triangle. Such a side is pulled out so far that the triangle is past the
        /// roof's end, where the slopes are cut off.
        /// </summary>
        public void Gable(bool turn, float overhang)
        {
            int n = outline.Count;
            var found = new List<int>();
            for (int i = 0; i < n; i++)
                if (n == 4 ? (Side(i).heading % 2 == 1) != turn : IsWing(i)) found.Add(i);
            // across the longest side first; next to a gable the roof stays hipped
            found = found.OrderBy(i => Side(i).heading % 2 == 1 ? 0 : 1).ThenBy(i => (outline[(i + 1) % n] - outline[i]).magnitude).ToList();
            var gabled = new HashSet<int>();
            foreach (int i in found)
            {
                int j = (i + 1) % n;
                if (gabled.Contains(j) || gabled.Contains((i + n - 1) % n)) continue;
                var side = Side(i);
                bool flat = side.heading % 2 == 0;
                float lo = Mathf.Min(flat ? outline[i].x : outline[i].y, flat ? outline[j].x : outline[j].y);
                float hi = Mathf.Max(flat ? outline[i].x : outline[i].y, flat ? outline[j].x : outline[j].y);
                float pull = (hi - lo) * 0.5f + overhang + 0.1f;
                if (!IsFree(side, lo - 2f * overhang, hi + 2f * overhang, pull + 2f * overhang)) continue; // another wing is in the way: it stays hipped
                gabled.Add(i);
                Vector2 move = -InwardDir(side.heading) * pull;
                outline[i] += move;
                outline[j] += move;
                ends.Add(new End { side = side, lo = lo, hi = hi, pulled = Side(i).at });
            }
        }

        /// <summary>The end of a wing: moved in, the side shrinks from both ends to a point.</summary>
        bool IsWing(int i)
        {
            int n = outline.Count;
            Vector2 a = outline[(i + n - 1) % n], b = outline[i], c = outline[(i + 1) % n], d = outline[(i + 2) % n];
            if (Polyline.Cross(b - a, c - b) <= 0f || Polyline.Cross(c - b, d - c) <= 0f) return false;
            float half = (c - b).magnitude * 0.5f;
            float before = Meetings(0f).Where(m => m < half - Eps).DefaultIfEmpty(0f).Last();
            float t = (before + half) * 0.5f;
            var side = Side(i);
            foreach (var loop in Moved(t))
                for (int k = 0; k < loop.Count; k++)
                {
                    if (loop[k] != side) continue;
                    Vector3 p = Corner(loop[(k + loop.Count - 1) % loop.Count], side, t), q = Corner(side, loop[(k + 1) % loop.Count], t);
                    Vector2 m = new Vector2(p.x + q.x, p.z + q.z) * 0.5f - (b + c) * 0.5f;
                    if (Mathf.Abs((q - p).magnitude - 2f * (half - t)) < 1e-3f && Mathf.Abs(Vector2.Dot(m, (c - b).normalized)) < 1e-3f) return true;
                }
            return false;
        }

        bool IsFree((int heading, float at) side, float lo, float hi, float reach)
        {
            float a = side.at - Inward(side.heading) * 0.01f, b = side.at - Inward(side.heading) * reach;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 p = Vector2.Min(outline[i], outline[(i + 1) % outline.Count]), q = Vector2.Max(outline[i], outline[(i + 1) % outline.Count]);
                if (side.heading % 2 == 1) { p = new Vector2(p.y, p.x); q = new Vector2(q.y, q.x); }
                if (q.x > lo && p.x < hi && q.y > Mathf.Min(a, b) && p.y < Mathf.Max(a, b)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ slopes

        /// <summary>
        /// Each side's slope from an inset (negative: the eaves) up to the ridges, as loops of points (counter-clockwise;
        /// a hole is clockwise), ending <paramref name="past"/> past the gables.
        /// </summary>
        public Dictionary<(int heading, float at), List<List<int>>> Slopes(float from, float past)
        {
            var parts = new Dictionary<(int, float), List<List<int>>>();
            var insets = new List<float> { from };
            insets.AddRange(Meetings(from));
            for (int k = 0; k + 1 < insets.Count; k++)
                foreach (var loop in Moved((insets[k] + insets[k + 1]) * 0.5f))
                    for (int i = 0; i < loop.Count; i++)
                    {
                        var prev = loop[(i + loop.Count - 1) % loop.Count];
                        var side = loop[i];
                        var next = loop[(i + 1) % loop.Count];
                        if (ends.Any(e => e.side.heading == side.heading && Mathf.Abs(e.pulled - side.at) < Eps)) continue;
                        var poly = new List<Vector3>
                        {
                            Corner(prev, side, insets[k]), Corner(side, next, insets[k]), Corner(side, next, insets[k + 1]), Corner(prev, side, insets[k + 1]),
                        };
                        foreach (var e in ends) poly = Cut(poly, e, past);
                        if (poly.Count < 3) continue;
                        if (!parts.TryGetValue(side, out var l)) parts[side] = l = new List<List<int>>();
                        l.Add(poly.ConvertAll(Id));
                    }
            return parts.ToDictionary(p => p.Key, p => Join(p.Value));
        }

        /// <summary>The part of a convex polygon up to <paramref name="past"/> past a gable.</summary>
        static List<Vector3> Cut(List<Vector3> poly, End e, float past)
        {
            bool flat = e.side.heading % 2 == 0;
            float beside = Mathf.Max(0f, past);
            if (poly.Count == 0 || poly.All(p => (flat ? p.x : p.z) < e.lo - beside + Eps) || poly.All(p => (flat ? p.x : p.z) > e.hi + beside - Eps)) return poly;
            float In(Vector3 p) => ((flat ? p.z : p.x) - e.side.at) * Inward(e.side.heading) + past;
            float reach = Mathf.Abs(e.pulled - e.side.at) + beside - past;
            if (poly.All(p => In(p) < -reach + Eps)) return poly; // another part of the building, further out
            var r = new List<Vector3>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 a = poly[i], b = poly[(i + 1) % poly.Count];
                float x = In(a), y = In(b);
                if (x >= -1e-6f) r.Add(a);
                if (x < -1e-6f && y > 1e-6f || x > 1e-6f && y < -1e-6f) r.Add(Vector3.Lerp(a, b, x / (x - y)));
            }
            return r;
        }

        /// <summary>Slopes without the parts other slopes cover.</summary>
        public Dictionary<(int heading, float at), List<List<int>>> Without(Dictionary<(int heading, float at), List<List<int>>> slopes,
            Dictionary<(int heading, float at), List<List<int>>> parts) =>
            slopes.ToDictionary(s => s.Key, s => Join(parts.TryGetValue(s.Key, out var l) ? s.Value.Concat(l.Select(x => Enumerable.Reverse(x).ToList())).ToList() : s.Value));

        /// <summary>The side whose inside lies most in a direction (of the frame): where a shed roof is low.</summary>
        public (int heading, float at) Low(Vector2 rise) => Sides().OrderByDescending(s => Vector2.Dot(InwardDir(s.heading), rise)).First();

        /// <summary>One slope over the whole of a rectangle, from a side of it, <paramref name="grow"/> larger all round.</summary>
        public Dictionary<(int heading, float at), List<List<int>>> Slope((int heading, float at) side, float grow)
        {
            float x0 = outline.Min(p => p.x) - grow, x1 = outline.Max(p => p.x) + grow, z0 = outline.Min(p => p.y) - grow, z1 = outline.Max(p => p.y) + grow;
            var loop = new List<int>();
            foreach (var p in new[] { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) }) loop.Add(Id(On(side, p)));
            return new Dictionary<(int, float), List<List<int>>> { [side] = new List<List<int>> { loop } };
        }

        /// <summary>The point of a side's slope over a point of the plan.</summary>
        public static Vector3 On((int heading, float at) side, Vector2 p) =>
            new Vector3(p.x, ((side.heading % 2 == 0 ? p.y : p.x) - side.at) * Inward(side.heading), p.y);

        public Vector2 ToFrame(Vector2 p) => new Vector2(Vector2.Dot(p - origin, u), Vector2.Dot(p - origin, v));

        public Vector2 FromFrame(Vector2 p) => origin + u * p.x + v * p.y;

        // ------------------------------------------------------------------ holes and outlines

        /// <summary>
        /// A hole in the roof, square to the slope it is on: in the whole roof and, when it is between the walls, in the
        /// lower underside there. <paramref name="run"/> is its length up the slope, in plan. False when it is not all on one slope.
        /// </summary>
        public bool Hole(Dictionary<(int heading, float at), List<List<int>>> top, Dictionary<(int heading, float at), List<List<int>>> inner, Vector2 middle, float width, float run)
        {
            foreach (var (side, loops) in top)
            {
                Vector2 size = side.heading % 2 == 0 ? new Vector2(width, run) : new Vector2(run, width);
                var r = new Rect(middle - size * 0.5f, size);
                if (!Holds(loops, r)) continue;
                inner.TryGetValue(side, out var low);
                bool inside = low != null && Holds(low, r);
                if (!inside && low != null && Touches(low, r)) return false;
                var hole = new List<int>(); // clockwise
                foreach (var p in new[] { r.min, new Vector2(r.xMin, r.yMax), r.max, new Vector2(r.xMax, r.yMin) }) hole.Add(Id(On(side, p)));
                loops.Add(hole);
                if (inside) low.Add(hole);
                return true;
            }
            return false;
        }

        /// <summary>The loops cover the rectangle whole, with a little round it.</summary>
        bool Holds(List<List<int>> loops, Rect r)
        {
            const float margin = 0.03f;
            var m = new Rect(r.x - margin, r.y - margin, r.width + 2f * margin, r.height + 2f * margin);
            return !loops.SelectMany(Edges).Any(e => Crosses(e, m)) && Covers(loops, r.center);
        }

        bool Touches(List<List<int>> loops, Rect r) => loops.SelectMany(Edges).Any(e => Crosses(e, r)) || Covers(loops, r.center);

        /// <summary>The point of the plan is in the loops (and in none of their holes).</summary>
        public bool Covers(List<List<int>> loops, Vector2 p) =>
            loops.Count(l => Shapes.PointInPolygon(p, l.ConvertAll(i => new Vector2(points[i].x, points[i].z)))) % 2 == 1;

        /// <summary>An edge runs through (or in) a rectangle of the plan.</summary>
        bool Crosses((int a, int b) e, Rect r)
        {
            Vector2 p = new Vector2(points[e.a].x, points[e.a].z), d = new Vector2(points[e.b].x, points[e.b].z) - p;
            float t0 = 0f, t1 = 1f;
            for (int k = 0; k < 2; k++)
            {
                if (Mathf.Abs(d[k]) < 1e-6f) { if (p[k] <= r.min[k] || p[k] >= r.max[k]) return false; continue; }
                float x = (r.min[k] - p[k]) / d[k], y = (r.max[k] - p[k]) / d[k];
                t0 = Mathf.Max(t0, Mathf.Min(x, y));
                t1 = Mathf.Min(t1, Mathf.Max(x, y));
            }
            return t0 < t1 - 1e-6f;
        }

        /// <summary>The outline of slopes in plan (their holes left out), counter-clockwise.</summary>
        public List<List<Vector2>> Around(Dictionary<(int heading, float at), List<List<int>>> slopes)
        {
            var left = Rim(slopes);
            var r = new List<List<Vector2>>();
            while (left.Count > 0)
            {
                var loop = new List<int>();
                for (int at = left[0].a; ;)
                {
                    int k = left.FindIndex(e => e.a == at);
                    if (k < 0) break;
                    loop.Add(at);
                    at = left[k].b;
                    left.RemoveAt(k);
                }
                if (Area(loop) <= 0f) continue;
                var pts = loop.ConvertAll(i => new Vector2(points[i].x, points[i].z));
                for (int i = pts.Count - 1; i >= 0; i--)
                {
                    Vector2 a = pts[i] - pts[(i + pts.Count - 1) % pts.Count], b = pts[(i + 1) % pts.Count] - pts[i];
                    if (Mathf.Abs(Polyline.Cross(a.normalized, b.normalized)) < 1e-3f) pts.RemoveAt(i);
                }
                r.Add(pts);
            }
            return r;
        }

        // ------------------------------------------------------------------ points and loops

        public Vector3 Point(int id) => points[id];

        int Id(Vector3 p)
        {
            int i = points.FindIndex(q => (q - p).sqrMagnitude < Eps * Eps);
            if (i < 0) { i = points.Count; points.Add(p); }
            return i;
        }

        /// <summary>Counter-clockwise in plan: positive.</summary>
        public float Area(List<int> loop)
        {
            float a = 0f;
            for (int i = 0; i < loop.Count; i++)
            {
                Vector3 p = points[loop[i]], q = points[loop[(i + 1) % loop.Count]];
                a += p.x * q.z - q.x * p.z;
            }
            return a * 0.5f;
        }

        /// <summary>The loops around what the loops (one slope's) cover together: where two run along each other in opposite directions they join.</summary>
        List<List<int>> Join(List<List<int>> loops)
        {
            var left = new List<(int a, int b)>();
            foreach (var e in Split(loops, loops.SelectMany(l => l)).SelectMany(Edges))
                if (!left.Remove((e.b, e.a))) left.Add(e);
            var r = new List<List<int>>();
            while (left.Count > 0)
            {
                var loop = new List<int>();
                var e = left[0];
                int start = e.a;
                while (true)
                {
                    left.Remove(e);
                    loop.Add(e.a);
                    if (e.b == start) break;
                    Vector3 d = points[e.b] - points[e.a];
                    var last = e;
                    var ways = left.Where(x => x.a == last.b).ToList();
                    if (ways.Count == 0) break;
                    // the leftmost way: loops that only touch stay apart
                    e = ways.OrderByDescending(x => { Vector3 f = points[x.b] - points[x.a]; return Mathf.Atan2(d.x * f.z - d.z * f.x, d.x * f.x + d.z * f.z); }).First();
                }
                for (int i = loop.Count - 1; i >= 0 && loop.Count > 2; i--)
                {
                    Vector3 p = points[loop[(i + loop.Count - 1) % loop.Count]], q = points[loop[i]], s = points[loop[(i + 1) % loop.Count]];
                    if (Vector3.Cross((q - p).normalized, (s - q).normalized).sqrMagnitude < 1e-8f) loop.RemoveAt(i);
                }
                if (loop.Count > 2) r.Add(loop);
            }
            return r;
        }

        public static IEnumerable<(int a, int b)> Edges(List<int> loop)
        {
            for (int i = 0; i < loop.Count; i++) if (loop[i] != loop[(i + 1) % loop.Count]) yield return (loop[i], loop[(i + 1) % loop.Count]);
        }

        /// <summary>The loops with the points that lie on their edges put into them.</summary>
        List<List<int>> Split(List<List<int>> loops, IEnumerable<int> with)
        {
            var ids = with.Distinct().ToList();
            return loops.ConvertAll(loop =>
            {
                var r = new List<int>();
                foreach (var (a, b) in Edges(loop))
                {
                    Vector3 p = points[a], d = points[b] - p;
                    float length = d.magnitude;
                    r.Add(a);
                    r.AddRange(ids.Where(i => i != a && i != b).Select(i => (i, s: Vector3.Dot(points[i] - p, d) / length))
                        .Where(x => x.s > 0f && x.s < length && (points[x.i] - p - d * (x.s / length)).sqrMagnitude < Eps * Eps).OrderBy(x => x.s).Select(x => x.i));
                }
                return r;
            });
        }

        /// <summary>Slopes whose edges share every point with the others' (so no cracks open between them).</summary>
        public Dictionary<(int heading, float at), List<List<int>>> Fit(Dictionary<(int heading, float at), List<List<int>>> slopes,
            params Dictionary<(int heading, float at), List<List<int>>>[] others)
        {
            var ids = others.Append(slopes).SelectMany(s => s.Values).SelectMany(l => l).SelectMany(l => l).Distinct().ToList();
            return slopes.ToDictionary(s => s.Key, s => Split(s.Value, ids));
        }

        /// <summary>The edges around the slopes as a whole, the slopes on their left.</summary>
        public static List<(int a, int b)> Rim(Dictionary<(int heading, float at), List<List<int>>> slopes)
        {
            var edges = new HashSet<(int a, int b)>(slopes.Values.SelectMany(l => l).SelectMany(Edges));
            return edges.Where(e => !edges.Contains((e.b, e.a))).ToList();
        }
    }
}
