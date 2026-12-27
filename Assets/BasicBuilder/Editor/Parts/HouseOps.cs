using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Builds a <see cref="BuilderHouse"/>: a level per storey, each split into rooms (<see cref="BuilderRoom"/>) that share their
    /// walls, and one roof over the top. Its outline is any shape with square corners (a rectangle, an L, a T...): it is cut
    /// into rectangular wings, a hall runs back from the front door with corridors into the other wings, and the rooms open
    /// onto them, so few rooms are walked through. The stairs go up from the hall. The outer walls stay inside the outline.
    /// The doors and windows come from the library, chosen by the building's theme.
    /// </summary>
    internal static class HouseOps
    {
        /// <summary>Where the doors and windows come from (the tests use a library of their own).</summary>
        internal static string LibraryFolder = Library.Folder;

        const float Eps = 1e-3f;
        /// <summary>The narrowest room between wall centre lines (m).</summary>
        const float MinRoom = 2.6f;
        /// <summary>Space between the front wall and the bottom step of stairs in the hall (m).</summary>
        const float Entry = 1.6f;
        /// <summary>How high the treads over a door under the stairs are (m): a 2.1 m door, its frame and the flight's depth.</summary>
        const float UnderStairsHeadroom = 2.75f;

        static float Grid(float x) => Mathf.Round(x / 0.05f) * 0.05f;

        /// <summary>Plan of a house seen from its front: u along the front (left to right), v from the front back.</summary>
        sealed class Frame
        {
            public float w, d; // along the front, front to back
            public Vector2 c; // the middle of the outline in the building's plan
            public HouseSide front;
            public Transform level;

            /// <summary>The frame of an outline (the building's plan) seen from a side.</summary>
            public static Frame For(List<Vector2> outline, HouseSide front)
            {
                Vector2 min = outline[0], max = outline[0];
                foreach (var p in outline) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                bool sideways = front == HouseSide.MinusX || front == HouseSide.PlusX;
                return new Frame { c = (min + max) * 0.5f, w = sideways ? max.y - min.y : max.x - min.x, d = sideways ? max.x - min.x : max.y - min.y, front = front };
            }

            public Vector2 Plan(float u, float v) => c + front switch
            {
                HouseSide.MinusZ => new Vector2(u - w * 0.5f, v - d * 0.5f),
                HouseSide.PlusZ => new Vector2(w * 0.5f - u, d * 0.5f - v),
                HouseSide.MinusX => new Vector2(v - d * 0.5f, w * 0.5f - u),
                _ => new Vector2(d * 0.5f - v, u - w * 0.5f),
            };

            public Vector2 Front(Vector2 q)
            {
                var p = q - c;
                return front switch
                {
                    HouseSide.MinusZ => new Vector2(p.x + w * 0.5f, p.y + d * 0.5f),
                    HouseSide.PlusZ => new Vector2(w * 0.5f - p.x, d * 0.5f - p.y),
                    HouseSide.MinusX => new Vector2(w * 0.5f - p.y, p.x + d * 0.5f),
                    _ => new Vector2(p.y + w * 0.5f, d * 0.5f - p.x),
                };
            }

            public Vector3 World(float u, float v, float y = 0f)
            {
                var p = Plan(u, v);
                return level.TransformPoint(new Vector3(p.x, y, p.y));
            }

            public Vector2 FromWorld(Vector3 world)
            {
                var l = level.InverseTransformPoint(world);
                return Front(new Vector2(l.x, l.z));
            }
        }

        /// <summary>A rectangle in the front's plan (its walls' centre lines): a wing, a room or a piece of hall.</summary>
        internal sealed class Area
        {
            public string name;
            public float u0, u1, v0, v1;
            public bool hall;
            public float U => (u0 + u1) * 0.5f;
            public float V => (v0 + v1) * 0.5f;
            public float W => u1 - u0;
            public float H => v1 - v0;

            /// <summary>A rectangle whose range across is on u (else on v) and along on the other axis.</summary>
            public static Area Of(bool crossOnU, float c0, float c1, float a0, float a1) =>
                crossOnU ? new Area { u0 = c0, u1 = c1, v0 = a0, v1 = a1 } : new Area { v0 = c0, v1 = c1, u0 = a0, u1 = a1 };

            public (float lo, float hi) Range(bool onU) => onU ? (u0, u1) : (v0, v1);
        }

        /// <summary>The house's plan: its rooms and its hall (pieces of it, with the openings that join them).</summary>
        internal sealed class Layout
        {
            public List<Vector2> poly; // centre lines of the outer walls, counter-clockwise
            public readonly List<Area> rooms = new List<Area>(), halls = new List<Area>();
            public readonly List<(Area a, Area b)> links = new List<(Area, Area)>();
            public Area main, spine;
            public float doorU, frontV;
        }

        /// <summary>The doors and windows of a theme: front door, front windows, other windows, inside doors.</summary>
        static (string door, string front, string window, string inside) Styles(BuildingTheme theme) => (theme != null ? theme.name : "") switch
        {
            "Modern" => ("Glass Door", "Floor To Ceiling Window", "Modern Slim Window", "Interior Door"),
            "Rustic" => ("Arched Front Door", "Shuttered Window", "Cottage Window", "Interior Door"),
            _ => ("Oak Front Door", "Stone Surround Window", "Casement Window", "Interior Door"),
        };

        /// <summary>A rectangle's corners, counter-clockwise, round the origin.</summary>
        internal static List<Vector2> Rectangle(float width, float depth)
        {
            float x = width * 0.5f, z = depth * 0.5f;
            return new List<Vector2> { new Vector2(-x, -z), new Vector2(x, -z), new Vector2(x, z), new Vector2(-x, z) };
        }

        /// <summary>A new rectangular house: a building at the centre of its plan, built. One undo step.</summary>
        public static BuilderHouse Create(Vector3 centre, float width, float depth, int floors, float thickness, BuildingTheme theme, HouseSide front) =>
            Create(centre, Rectangle(Mathf.Max(3f, width), Mathf.Max(3f, depth)), floors, thickness, theme, front);

        /// <summary>A new house on an outline (its outside, square corners, round <paramref name="centre"/>), built. One undo step. Null when it could not be built (<see cref="LastProblem"/>).</summary>
        public static BuilderHouse Create(Vector3 centre, List<Vector2> outline, int floors, float thickness, BuildingTheme theme, HouseSide front)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var b = LevelOps.CreateBuilding("House", centre);
            b.theme = theme;
            var h = b.gameObject.AddComponent<BuilderHouse>();
            SetOutline(h, outline);
            h.floors = Mathf.Clamp(floors, 1, 3);
            h.thickness = Mathf.Max(0.05f, thickness);
            h.front = front;
            if (!Build(h))
            {
                Undo.RevertAllDownToGroup(group); // no house rather than one with rooms that cannot be reached
                return null;
            }
            Undo.SetCurrentGroupName("Create House");
            Undo.CollapseUndoOperations(group);
            return h;
        }

        /// <summary>Sets a house's outline (and its size, the outline's bounds). Not recorded.</summary>
        internal static void SetOutline(BuilderHouse h, List<Vector2> outline)
        {
            h.outline = Simplify(outline);
            Vector2 min = h.outline[0], max = h.outline[0];
            foreach (var p in h.outline) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            h.width = max.x - min.x;
            h.depth = max.y - min.y;
        }

        /// <summary>A house's outline in the building's plan: its own corners, or (an older house) a rectangle of its size.</summary>
        internal static List<Vector2> Outline(BuilderHouse h) =>
            h.outline != null && h.outline.Count >= 4 ? new List<Vector2>(h.outline) : Rectangle(h.width, h.depth);

        /// <summary>Why an outline cannot be a house (null when it can): square corners, sides of 1 m or more, not crossing itself, 3 m across.</summary>
        internal static string Problem(List<Vector2> outline)
        {
            var p = Simplify(outline);
            int n = p.Count;
            if (n < 4) return "A house needs at least four corners.";
            for (int i = 0; i < n; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % n];
                if (Mathf.Abs(a.x - b.x) > Eps && Mathf.Abs(a.y - b.y) > Eps) return "Every corner of a house is square: its sides run along X or Z.";
                if ((b - a).magnitude < 1f - Eps) return "Every side of a house is at least 1 m long.";
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    if (Cross(p[i], p[(i + 1) % n], p[j], p[(j + 1) % n])) return "The outline crosses itself.";
                }
            Vector2 min = p[0], max = p[0];
            foreach (var q in p) { min = Vector2.Min(min, q); max = Vector2.Max(max, q); }
            if (max.x - min.x < 3f || max.y - min.y < 3f) return "A house is at least 3 m across both ways.";
            return null;
        }

        /// <summary>Whether two sides along the axes touch or cross.</summary>
        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d) =>
            Mathf.Max(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)) <= Mathf.Min(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)) + Eps &&
            Mathf.Max(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)) <= Mathf.Min(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y)) + Eps;

        /// <summary>An outline without repeated corners or corners in a straight side.</summary>
        static List<Vector2> Simplify(List<Vector2> outline)
        {
            var p = new List<Vector2>();
            foreach (var q in outline) if (p.Count == 0 || (p[p.Count - 1] - q).magnitude > Eps) p.Add(q);
            if (p.Count > 1 && (p[0] - p[p.Count - 1]).magnitude <= Eps) p.RemoveAt(p.Count - 1);
            for (bool removed = true; removed && p.Count > 3;)
            {
                removed = false;
                for (int i = 0; i < p.Count && p.Count > 3; i++)
                {
                    Vector2 a = p[(i + p.Count - 1) % p.Count], b = p[i], c = p[(i + 1) % p.Count];
                    if (Mathf.Abs((b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x)) < Eps * Eps) { p.RemoveAt(i); removed = true; break; }
                }
            }
            return p;
        }

        internal static float SignedArea(List<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++) a += p[i].x * p[(i + 1) % p.Count].y - p[(i + 1) % p.Count].x * p[i].y;
            return a * 0.5f;
        }

        static bool Inside(List<Vector2> poly, Vector2 q)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].y > q.y) != (poly[j].y > q.y) && q.x < (poly[j].x - poly[i].x) * (q.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        /// <summary>The centre lines of the outer walls: the outline moved in by half the thickness, counter-clockwise.</summary>
        internal static List<Vector2> CentreLine(List<Vector2> outline, float t)
        {
            var p = Simplify(outline);
            if (SignedArea(p) < 0f) p.Reverse();
            int n = p.Count;
            var r = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 a = (p[i] - p[(i + n - 1) % n]).normalized, c = (p[(i + 1) % n] - p[i]).normalized;
                r.Add(p[i] + (new Vector2(-a.y, a.x) + new Vector2(-c.y, c.x)) * (t * 0.5f));
            }
            return r;
        }

        /// <summary>A polygon with square corners (less some rectangles) cut into as few rectangles as rows or columns give.</summary>
        static List<Area> Rectangles(List<Vector2> poly, List<Area> without)
        {
            var (rows, cols) = Cuts(poly, without);
            if (rows.Count != cols.Count) return rows.Count < cols.Count ? rows : cols;
            return rows.Max(a => a.W * a.H) >= cols.Max(a => a.W * a.H) ? rows : cols;
        }

        /// <summary>A polygon with square corners (less some rectangles) cut into rectangles by rows, and by columns.</summary>
        static (List<Area> rows, List<Area> cols) Cuts(List<Vector2> poly, List<Area> without)
        {
            var us = new List<float>();
            var vs = new List<float>();
            foreach (var p in poly) { us.Add(p.x); vs.Add(p.y); }
            foreach (var a in without) { us.Add(a.u0); us.Add(a.u1); vs.Add(a.v0); vs.Add(a.v1); }
            float[] Sorted(List<float> l)
            {
                l.Sort();
                var r = new List<float>();
                foreach (var x in l) if (r.Count == 0 || x - r[r.Count - 1] > Eps) r.Add(x);
                return r.ToArray();
            }
            var su = Sorted(us);
            var sv = Sorted(vs);
            var inside = new bool[Mathf.Max(0, su.Length - 1), Mathf.Max(0, sv.Length - 1)];
            for (int i = 0; i < su.Length - 1; i++)
                for (int j = 0; j < sv.Length - 1; j++)
                {
                    var q = new Vector2((su[i] + su[i + 1]) * 0.5f, (sv[j] + sv[j + 1]) * 0.5f);
                    inside[i, j] = Inside(poly, q) && !without.Any(a => q.x > a.u0 && q.x < a.u1 && q.y > a.v0 && q.y < a.v1);
                }
            return (Merge(su, sv, inside, true), Merge(su, sv, inside, false));
        }

        /// <summary>Cells merged into runs along rows (or columns), and runs stacked while they are the same.</summary>
        static List<Area> Merge(float[] us, float[] vs, bool[,] inside, bool rows)
        {
            var done = new List<Area>();
            var open = new List<Area>();
            int outer = rows ? vs.Length - 1 : us.Length - 1, inner = rows ? us.Length - 1 : vs.Length - 1;
            bool In(int o, int i) => rows ? inside[i, o] : inside[o, i];
            for (int o = 0; o < outer; o++)
            {
                var next = new List<Area>();
                for (int i = 0; i < inner;)
                {
                    if (!In(o, i)) { i++; continue; }
                    int s = i;
                    while (i < inner && In(o, i)) i++;
                    float a0 = rows ? us[s] : vs[s], a1 = rows ? us[i] : vs[i];
                    int k = open.FindIndex(r => Mathf.Abs(r.Range(rows).lo - a0) < Eps && Mathf.Abs(r.Range(rows).hi - a1) < Eps);
                    if (k >= 0)
                    {
                        var r = open[k];
                        if (rows) r.v1 = vs[o + 1]; else r.u1 = us[o + 1];
                        next.Add(r);
                        open.RemoveAt(k);
                    }
                    else next.Add(Area.Of(rows, a0, a1, rows ? vs[o] : us[o], rows ? vs[o + 1] : us[o + 1]));
                }
                done.AddRange(open);
                open = next;
            }
            done.AddRange(open);
            return done;
        }

        /// <summary>The side two rectangles share: along u (at a v) or along v (at a u), from lo to hi. False when they only meet at a corner.</summary>
        internal static bool Shared(Area a, Area b, out bool alongU, out float at, out float lo, out float hi)
        {
            alongU = true; at = lo = hi = 0f;
            if (Mathf.Abs(a.v1 - b.v0) < Eps || Mathf.Abs(a.v0 - b.v1) < Eps)
            {
                at = Mathf.Abs(a.v1 - b.v0) < Eps ? a.v1 : a.v0;
                lo = Mathf.Max(a.u0, b.u0); hi = Mathf.Min(a.u1, b.u1);
                if (hi - lo > Eps) return true;
            }
            if (Mathf.Abs(a.u1 - b.u0) < Eps || Mathf.Abs(a.u0 - b.u1) < Eps)
            {
                alongU = false;
                at = Mathf.Abs(a.u1 - b.u0) < Eps ? a.u1 : a.u0;
                lo = Mathf.Max(a.v0, b.v0); hi = Mathf.Min(a.v1, b.v1);
                if (hi - lo > Eps) return true;
            }
            return false;
        }

        /// <summary>
        /// Plans a house on the centre lines of its outer walls: the wings, a hall from the front door back through the main
        /// wing (when it is wide enough), a corridor into each other wing (joined to the hall), and rooms in what is left.
        /// </summary>
        internal static Layout Plan(List<Vector2> poly, float t, bool storeys)
        {
            var plan = new Layout { poly = poly };
            // the front door's side: the front-most side facing the front, the longest of them
            var fronts = new List<(Vector2 a, Vector2 b)>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                if (b.x - a.x > Eps && Mathf.Abs(a.y - b.y) < Eps) fronts.Add((a, b));
            }
            var fe = fronts.OrderBy(e => Grid(e.a.y)).ThenByDescending(e => e.b.x - e.a.x).First();
            plan.frontV = fe.a.y;
            // the wings, cut by rows or by columns: whichever makes the wing at the front door deeper (room for the hall and its stairs)
            Area Main(List<Area> ws) => ws.Where(r => Mathf.Abs(r.v0 - fe.a.y) < Eps && Mathf.Min(r.u1, fe.b.x) - Mathf.Max(r.u0, fe.a.x) > 1f)
                .OrderByDescending(r => r.W * r.H).FirstOrDefault() ?? ws.OrderByDescending(r => r.W * r.H).First();
            var (byRows, byCols) = Cuts(poly, new List<Area>());
            float dr = Main(byRows).H, dc = Main(byCols).H;
            var wings = Mathf.Abs(dr - dc) > Eps ? dr > dc ? byRows : byCols : byRows.Count <= byCols.Count ? byRows : byCols;
            var main = Main(wings);
            plan.main = main;
            plan.doorU = Grid(main.U);

            float hw = (storeys ? 2f : 1.3f) + t; // the hall between its walls' centre lines
            var corridor = new Dictionary<Area, (Area hall, bool alongV)>();
            if (main.W >= hw + MinRoom && main.H >= 3.5f)
            {
                float u0 = main.W >= hw + 2f * MinRoom ? Grid(Mathf.Clamp(main.U - hw * 0.5f, main.u0 + MinRoom, main.u1 - MinRoom - hw)) : main.u0;
                plan.spine = new Area { name = "Hall", hall = true, u0 = u0, u1 = u0 + hw, v0 = main.v0, v1 = main.v1 };
                plan.halls.Add(plan.spine);
                corridor[main] = (plan.spine, true);
                plan.doorU = Grid(plan.spine.U);
            }

            // the other wings, from the main one out: a corridor across each, joined to the hall of the wing it leads from
            var reached = new List<Area> { main };
            var queue = new Queue<Area>();
            queue.Enqueue(main);
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                foreach (var w in wings.Where(x => !reached.Contains(x)).ToList())
                {
                    if (!Shared(p, w, out bool alongU, out float at, out float lo, out float hi)) continue;
                    reached.Add(w);
                    queue.Enqueue(w);
                    if (!corridor.TryGetValue(p, out var from)) continue; // its rooms are reached by doors from the wing before
                    bool alongV = alongU; // it runs away from the side it shares
                    var (wc0, wc1) = w.Range(alongV);
                    var (wa0, wa1) = w.Range(!alongV);
                    if (hi - lo < hw + 0.2f || wa1 - wa0 < 3f) continue;
                    // centred on the shared side, or along one of the wing's sides: no strip too narrow for a room beside it
                    float best = float.NaN;
                    foreach (float c in new[] { Grid((lo + hi - hw) * 0.5f), wc1 - hw, wc0 })
                    {
                        float c0 = Mathf.Clamp(c, lo, hi - hw);
                        float b0 = c0 - wc0, b1 = wc1 - (c0 + hw);
                        if ((b0 < Eps || b0 >= MinRoom - Eps) && (b1 < Eps || b1 >= MinRoom - Eps)) { best = c0; break; }
                    }
                    if (float.IsNaN(best)) continue;
                    var hall = Area.Of(alongV, best, best + hw, wa0, wa1);
                    hall.name = "Corridor";
                    hall.hall = true;
                    plan.halls.Add(hall);
                    corridor[w] = (hall, alongV);
                    var (h0, h1) = from.hall.Range(alongV); // the hall it leads from, across this corridor
                    if (from.alongV == alongV)
                    {
                        // the hall before runs up to the shared side: straight on, or along that side to here
                        if (Mathf.Min(h1, best + hw) - Mathf.Max(h0, best) >= hw * 0.9f) { plan.links.Add((from.hall, hall)); continue; }
                        bool high = Mathf.Abs(at - p.Range(!alongV).hi) < Eps;
                        float a0 = high ? at - hw : at, a1 = high ? at : at + hw;
                        var join = best > h0 ? Area.Of(alongV, h1, best + hw, a0, a1) : Area.Of(alongV, best, h0, a0, a1);
                        join.name = "Corridor";
                        join.hall = true;
                        plan.halls.Add(join);
                        plan.links.Add((from.hall, join));
                        plan.links.Add((join, hall));
                    }
                    else
                    {
                        // the hall before runs beside the shared side: a short corridor across to it
                        var (s0, s1) = from.hall.Range(!alongV);
                        float a0 = at > s1 ? s1 : at, a1 = at > s1 ? at : s0;
                        if (a1 - a0 < Eps) { plan.links.Add((from.hall, hall)); continue; }
                        var join = Area.Of(alongV, best, best + hw, a0, a1);
                        join.name = "Corridor";
                        join.hall = true;
                        plan.halls.Add(join);
                        plan.links.Add((from.hall, join));
                        plan.links.Add((join, hall));
                    }
                }
            }

            // the rooms: what the halls leave of each wing, long strips cut into rooms that each reach a hall
            foreach (var w in wings)
            {
                var cut = plan.halls.Select(a => new Area { u0 = Mathf.Max(a.u0, w.u0), u1 = Mathf.Min(a.u1, w.u1), v0 = Mathf.Max(a.v0, w.v0), v1 = Mathf.Min(a.v1, w.v1) })
                    .Where(a => a.W > Eps && a.H > Eps).ToList();
                var box = new List<Vector2> { new Vector2(w.u0, w.v0), new Vector2(w.u1, w.v0), new Vector2(w.u1, w.v1), new Vector2(w.u0, w.v1) };
                foreach (var band in Rectangles(box, cut))
                {
                    if (Mathf.Min(band.W, band.H) < 1.5f && plan.halls.Count > 0)
                    {
                        // too narrow for a room: part of the hall
                        band.name = "Corridor";
                        band.hall = true;
                        var next = plan.halls.Where(a => Shared(a, band, out _, out _, out float l, out float r) && r - l > 0.9f).ToList();
                        plan.halls.Add(band);
                        if (next.Count > 0) plan.links.Add((next[0], band));
                        continue;
                    }
                    plan.rooms.AddRange(Split(band, plan.halls));
                }
            }
            return plan;
        }

        /// <summary>A strip cut into rooms of about 4 m along the side where it meets a hall, each still meeting it.</summary>
        static IEnumerable<Area> Split(Area band, List<Area> halls)
        {
            bool alongU = true;
            float lo = 0f, hi = 0f;
            foreach (var h in halls)
                if (Shared(band, h, out bool au, out _, out float l, out float r) && r - l > hi - lo) { alongU = au; lo = l; hi = r; }
            float len = alongU ? band.W : band.H, start = alongU ? band.u0 : band.v0;
            int n = hi - lo > Eps && len > 6f ? Mathf.Clamp(Mathf.RoundToInt(len / 4f), 1, 6) : 1;
            for (; n > 1; n--)
            {
                bool ok = true;
                for (int k = 0; k < n && ok; k++)
                {
                    float a = start + len * k / n, b = start + len * (k + 1) / n;
                    ok = Mathf.Min(b, hi) - Mathf.Max(a, lo) >= 1.3f;
                }
                if (ok) break;
            }
            for (int k = 0; k < n; k++)
            {
                float a = k == 0 ? start : Grid(start + len * k / n), b = k == n - 1 ? start + len : Grid(start + len * (k + 1) / n);
                yield return alongU ? new Area { u0 = a, u1 = b, v0 = band.v0, v1 = band.v1 } : new Area { u0 = band.u0, u1 = band.u1, v0 = a, v1 = b };
            }
        }

        /// <summary>The side of a plan nearest a point (the camera): the house's front.</summary>
        public static HouseSide Facing(Vector3 centre, Vector3 from)
        {
            Vector3 d = from - centre;
            return Mathf.Abs(d.x) > Mathf.Abs(d.z) ? d.x < 0f ? HouseSide.MinusX : HouseSide.PlusX : d.z < 0f ? HouseSide.MinusZ : HouseSide.PlusZ;
        }

        /// <summary>Whether the house was changed by hand since it was built (a rebuild would lose that).</summary>
        public static bool Edited(BuilderHouse h) => !string.IsNullOrEmpty(h.built) && h.built != Fingerprint(h);

        /// <summary>
        /// Builds the house again from its settings: its levels are emptied and filled. Recorded for undo. False (the house
        /// left as it was, <see cref="LastProblem"/> says why) when a room could not be reached from the front door.
        /// </summary>
        static readonly Unity.Profiling.ProfilerMarker buildMarker = new Unity.Profiling.ProfilerMarker("BasicBuilder.Build House");

        public static bool Build(BuilderHouse h)
        {
            using var _ = buildMarker.Auto();
            LastProblem = null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var b = h.GetComponent<Building>();
            // a level per storey, emptied
            foreach (var l in b.GetLevels())
                if (l.index < 0 || l.index >= h.floors) Undo.DestroyObjectImmediate(l.gameObject);
                else foreach (var c in l.transform.Cast<Transform>().ToList()) Undo.DestroyObjectImmediate(c.gameObject);
            while (b.GetLevels().Count < h.floors) LevelOps.AddLevel(b, true);
            var levels = b.GetLevels();
            Undo.RecordObject(b, "Build House");
            b.activeLevel = levels[0];

            bool sideways = h.front == HouseSide.MinusX || h.front == HouseSide.PlusX;
            float t = h.thickness;
            var outline = Outline(h);
            var f = Frame.For(outline, h.front);
            var styles = Styles(b.theme);
            var plan = Plan(CentreLine(outline.ConvertAll(f.Front), t), t, levels.Count > 1);
            var areas = plan.halls.Concat(plan.rooms).ToList();
            Name(plan, true);

            Rect foot = Rect.zero; // the stairs, in the front's plan
            BuilderStairs stairs = null;
            int stairArea = -1;
            // hall stairs: a door in the wall they lean on fits under them from this far back (front's plan), at this line
            float underFrom = float.NaN, underAt = float.NaN;
            // the ways from one area to another (level, from, to, opening), and the front door
            var joins = new List<(int level, Area a, Area b, BuilderOpening o)>();
            BuilderOpening entrance = null;
            Area entranceArea = null;
            for (int li = 0; li < levels.Count; li++)
            {
                var level = levels[li];
                f.level = level.transform;
                bool ground = li == 0, top = li == levels.Count - 1;
                if (li == 1) Name(plan, false);
                var rooms = new List<BuilderRoom>();
                foreach (var a in areas)
                {
                    var c = f.Plan(a.U, a.V);
                    float x = sideways ? a.H : a.W, z = sideways ? a.W : a.H;
                    rooms.Add(RoomLayout.Create(level.transform, new Vector3(c.x, 0f, c.y), Quaternion.identity, x - t, z - t, t, top, a.name));
                }

                // the stairs go up from the hall, along its left wall, climbing away from the front door; else from the largest room
                if (ground && levels.Count > 1)
                {
                    if (plan.spine != null)
                    {
                        stairArea = areas.IndexOf(plan.spine);
                        stairs = HallStairs(f, rooms[stairArea], Inside(plan.spine, t), out foot);
                        if (stairs != null)
                        {
                            // straight up the hall: under them a door's height and its frame, and the flight's own depth below its treads
                            float rise = BuilderSystem.Describe(stairs).rise;
                            underFrom = foot.yMin + (UnderStairsHeadroom / Mathf.Max(0.5f, rise)) * foot.height;
                            underAt = plan.spine.u0;
                        }
                    }
                    // else in the largest room they fit in whole (a room above it, not two, then takes the stairwell)
                    if (stairs == null)
                        foreach (var a in plan.rooms.OrderByDescending(a => a.W * a.H))
                        {
                            stairs = Stairs(f, rooms[areas.IndexOf(a)], Inside(a, t), false, out foot);
                            if (stairs != null) { stairArea = areas.IndexOf(a); break; }
                        }
                    if (stairs == null)
                    {
                        var big = plan.rooms.OrderByDescending(a => a.W * a.H).First();
                        stairArea = areas.IndexOf(big);
                        stairs = Stairs(f, rooms[stairArea], Inside(big, t), true, out foot);
                    }
                }
                // where no door may go: round the stairs downstairs (and before their bottom step), round the stairwell upstairs
                var keepOut = Rect.zero;
                if (ground && foot.width > 0f) keepOut = new Rect(foot.x - 0.4f, foot.y - 0.4f, foot.width + 0.8f, foot.height + 0.8f);
                else if (li == 1 && stairs != null)
                {
                    var well = WellRect(f, level);
                    keepOut = well.width > 0f ? new Rect(well.x - 0.1f, well.y - 0.1f, well.width + 0.2f, well.height + 0.2f)
                                              : new Rect(foot.x - 0.4f, foot.y - 0.4f, foot.width + 0.8f, foot.height + 0.8f);
                }
                bool Free(bool alongU, float along, float at, float half)
                {
                    if (keepOut.width <= 0f) return true;
                    bool blocked = alongU
                        ? along + half > keepOut.xMin && along - half < keepOut.xMax && at > keepOut.yMin - 0.2f && at < keepOut.yMax + 0.2f
                        : along + half > keepOut.yMin && along - half < keepOut.yMax && at > keepOut.xMin - 0.2f && at < keepOut.xMax + 0.2f;
                    // under the hall stairs' high end: a door in the wall they lean on, with headroom over it
                    return !blocked || ground && !alongU && !float.IsNaN(underFrom) && Mathf.Abs(at - underAt) < Eps && along - half >= underFrom;
                }

                // a door (or a doorway) on a shared side, as near its middle as the stairs let it be; null when none fits
                BuilderOpening Door(string style, bool alongU, float at, float lo, float hi, float half, float width = 0f)
                {
                    float min = lo + t * 0.5f + half + 0.08f, max = hi - t * 0.5f - half - 0.08f, mid = Grid((lo + hi) * 0.5f);
                    if (max < min - Eps) return null;
                    for (float d = 0f; d <= (hi - lo) * 0.5f + 0.05f; d += 0.1f)
                        foreach (float s in new[] { mid + d, mid - d })
                        {
                            float pos = Mathf.Clamp(s, min, max);
                            if (!Free(alongU, pos, at, half)) continue;
                            var o = Open(f, style, alongU ? pos : at, alongU ? at : pos, width);
                            if (o != null) return o;
                        }
                    return null;
                }

                // the front door (a window above it upstairs), clear of the stairs
                float door = plan.doorU;
                if (!Free(true, door, plan.frontV, 0.6f)) door = Mathf.Min(plan.main.u1 - 1f, keepOut.xMax + 0.6f);
                var frontDoor = Open(f, ground ? styles.door : styles.front, door, plan.frontV);
                if (ground) { entrance = frontDoor; entranceArea = AreaAt(areas, new Vector2(door, plan.frontV + t)); }

                // the hall's pieces open into one another
                foreach (var (a, c) in plan.links)
                    if (Shared(a, c, out bool au, out float at, out float lo, out float hi))
                    {
                        float clear = Mathf.Min(a.hall ? Mathf.Min(a.W, a.H) : 9f, Mathf.Min(c.W, c.H)) - t - 0.3f;
                        var o = Door("Open Doorway", au, at, lo, hi, Mathf.Clamp(clear, 0.8f, hi - lo - t - 0.4f) * 0.5f, Mathf.Clamp(clear, 0.8f, hi - lo - t - 0.4f));
                        if (o != null) joins.Add((li, a, c, o));
                    }

                // every room a way in, in this order: a door onto a hall, onto a room already reached, a narrower door,
                // an open doorway (not into a bedroom or the bathroom)
                var reached = new HashSet<Area>(plan.halls);
                if (plan.halls.Count == 0) reached.Add(plan.rooms.OrderBy(a => Mathf.Abs(a.v0 - plan.frontV) < Eps && plan.doorU > a.u0 && plan.doorU < a.u1 ? 0 : 1).First());
                var ways = new (string style, float half, float width, float need, bool open)[] { (styles.inside, 0.45f, 0f, 1.2f, false), (styles.inside, 0.4f, 0.8f, 1.1f, false), ("Open Doorway", 0.45f, 0.9f, 1.2f, true) };
                for (bool more = true; more;)
                {
                    more = false;
                    foreach (var r in plan.rooms.Where(x => !reached.Contains(x)).ToList())
                        foreach (var way in ways)
                        {
                            if (way.open && Private(r)) continue;
                            BuilderOpening o = null;
                            foreach (var to in reached.OrderBy(x => x.hall ? 0 : 1).ToList())
                            {
                                if (way.open && Private(to)) continue;
                                if (!Shared(r, to, out bool au, out float at, out float lo, out float hi) || hi - lo < way.need) continue;
                                o = Door(way.style, au, at, lo, hi, way.half, way.width);
                                if (o == null) continue;
                                joins.Add((li, r, to, o));
                                break;
                            }
                            if (o == null) continue;
                            reached.Add(r);
                            more = true;
                            break;
                        }
                }

                // windows on the outer walls: more at the front, one or two on the other sides
                foreach (var a in areas)
                    foreach (var (alongU, at, lo, hi, front) in Outside(a, plan.poly))
                    {
                        if (a.hall && front) continue; // the front door is there
                        float len = hi - lo - t;
                        if (len < 1.4f) continue;
                        int n = front ? Mathf.Max(1, Mathf.FloorToInt(len / 2.4f)) : len >= 4.5f && !a.hall ? 2 : 1;
                        for (int k = 0; k < n; k++)
                        {
                            float s = lo + t * 0.5f + len * (k + 0.5f) / n;
                            if (front && Mathf.Abs(s - door) < 1.3f) continue;
                            if (Free(alongU, s, at, 0.6f)) Open(f, front ? styles.front : styles.window, alongU ? s : at, alongU ? at : s);
                        }
                    }

                // the stairwell above: a railing on its open sides
                if (li == 1 && stairs != null) StairwellRailing(f, rooms[stairArea], stairs, level.slabThickness);
                if (top)
                    foreach (var r in rooms)
                        foreach (var roof in r.GetComponentsInChildren<BuilderRoof>())
                        {
                            roof.pitch = 35f;
                            roof.overhang = 0.4f;
                            roof.gutters = roof.ridgeTiles = true;
                        }
            }
            BuilderSystem.RefreshUnder(h.gameObject, true); // only this house: the others have not changed

            // every room can be walked to from the front door, through openings the walls really have
            // shortcut: only the ground floor and the one the stairs reach are checked: a third storey has no stairs yet
            int checkedLevels = Mathf.Min(levels.Count, stairs != null ? 2 : 1);
            bool Works(BuilderOpening o) => o != null && o.isActiveAndEnabled && !BuilderSystem.OpeningIssues.ContainsKey(o);
            var reach = new HashSet<(int, Area)>();
            var todo = new Queue<(int, Area)>();
            void Reach(int li, Area a) { if (a != null && li < checkedLevels && reach.Add((li, a))) todo.Enqueue((li, a)); }
            if (Works(entrance)) Reach(0, entranceArea);
            Area arrival = null;
            if (stairs != null)
            {
                f.level = levels[0].transform;
                foreach (var p in StairsOff(stairs))
                    if ((arrival = AreaAt(areas, f.FromWorld(p))) != null) break;
            }
            while (todo.Count > 0)
            {
                var (li, a) = todo.Dequeue();
                foreach (var j in joins)
                    if (j.level == li && Works(j.o)) { if (j.a == a) Reach(li, j.b); else if (j.b == a) Reach(li, j.a); }
                if (stairs != null && li == 0 && a == areas[stairArea]) Reach(1, arrival);
            }
            var missing = new List<string>();
            for (int li = 0; li < checkedLevels; li++)
                foreach (var a in areas)
                    if (!reach.Contains((li, a))) missing.Add($"{levels[li].name} / {RoomName(levels[li], a, f)}");
            if (missing.Count > 0)
            {
                LastProblem = $"{h.name}: the house was not built: no way in to {string.Join(", ", missing)}. Try a larger outline or fewer storeys.";
                Undo.RevertAllDownToGroup(group);
                Debug.LogError(LastProblem, h);
                return false;
            }
            Undo.RecordObject(h, "Build House");
            h.built = Fingerprint(h);
            EditorUtility.SetDirty(h);
            return true;
        }

        /// <summary>
        /// Where one steps off the stairs at the top (world): straight on, else to the left or the right of the top step (stairs
        /// that climb to a wall are left beside it).
        /// </summary>
        internal static IEnumerable<Vector3> StairsOff(BuilderStairs st)
        {
            var spec = BuilderSystem.Describe(st);
            var lay = StairMesher.Plan(spec);
            var side = Vector3.Cross(Vector3.up, lay.endDir).normalized * (spec.width * 0.5f + 0.45f);
            var back = -lay.endDir * 0.4f; // a person (0.3 m round) clear of the wall the stairs climb to
            foreach (var p in new[] { lay.end + lay.endDir * 0.45f, lay.end + back - side, lay.end + back + side })
                yield return st.transform.TransformPoint(p + Vector3.up * 0.02f);
        }

        /// <summary>Why the last <see cref="Build"/> gave up (the building was left as it was), or null.</summary>
        internal static string LastProblem;

        /// <summary>Tells the user in the Scene view why the house was not built.</summary>
        internal static void ShowProblem()
        {
            if (LastProblem != null) SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(LastProblem), 6.0);
        }

        static bool Private(Area a) => a.name != null && (a.name.StartsWith("Bedroom") || a.name.StartsWith("Bathroom"));

        /// <summary>The area a point of the front's plan lies in, or null.</summary>
        static Area AreaAt(List<Area> areas, Vector2 p) => areas.FirstOrDefault(a => p.x > a.u0 - Eps && p.x < a.u1 + Eps && p.y > a.v0 - Eps && p.y < a.v1 + Eps);

        /// <summary>The name of the room an area became on a level (rooms are named again upstairs).</summary>
        static string RoomName(BuildingLevel level, Area a, Frame f)
        {
            f.level = level.transform;
            var c = f.Plan(a.U, a.V);
            var at = level.transform.TransformPoint(new Vector3(c.x, 0f, c.y));
            var room = level.GetComponentsInChildren<BuilderRoom>().OrderBy(r => (r.transform.position - at).sqrMagnitude).FirstOrDefault();
            return room != null ? room.name : a.name;
        }

        /// <summary>The stairwells cut into a level's floors, as one rectangle in the front's plan (zero when there is none).</summary>
        static Rect WellRect(Frame f, BuildingLevel level)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var floor in level.GetComponentsInChildren<BuilderFloor>())
                foreach (var hole in FloorHoles.Collect(floor, level.slabThickness))
                {
                    if (!hole.name.StartsWith("Stairwell")) continue;
                    foreach (var n in hole.outline)
                    {
                        var q = f.FromWorld(floor.transform.TransformPoint(new Vector3(n.p.x, 0f, n.p.y)));
                        min = Vector2.Min(min, q);
                        max = Vector2.Max(max, q);
                    }
                }
            return min.x > max.x ? Rect.zero : Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>The inside of a rectangle (between its walls' faces).</summary>
        static Rect Inside(Area a, float t) => new Rect(a.u0 + t * 0.5f, a.v0 + t * 0.5f, a.W - t, a.H - t);

        /// <summary>
        /// The rooms' names: downstairs the living room at the front, the kitchen at the back, the hall; upstairs the
        /// bedrooms, a bathroom (the smallest of three or more rooms) and the landing.
        /// </summary>
        static void Name(Layout plan, bool ground)
        {
            int k = 0;
            foreach (var a in plan.halls) a.name = a == plan.spine ? ground ? "Hall" : "Landing" : "Corridor";
            var rooms = plan.rooms.OrderBy(a => a.v0).ThenBy(a => a.u0).ToList();
            foreach (var a in rooms) a.name = null;
            if (ground)
            {
                var living = rooms.OrderBy(a => Mathf.Abs(a.v0 - plan.frontV) < 0.05f ? 0 : 1).ThenByDescending(a => a.W * a.H).FirstOrDefault();
                if (living != null) living.name = "Living Room";
                var kitchen = rooms.Where(a => a.name == null).OrderByDescending(a => a.v1).ThenByDescending(a => a.W * a.H).FirstOrDefault();
                if (kitchen != null) kitchen.name = "Kitchen";
                foreach (var a in rooms) if (a.name == null) a.name = "Room " + ++k;
            }
            else
            {
                var bath = rooms.Count >= 3 ? rooms.OrderBy(a => a.W * a.H).First() : null;
                if (bath != null) bath.name = "Bathroom";
                foreach (var a in rooms) if (a.name == null) a.name = "Bedroom " + ++k;
            }
        }

        /// <summary>A rectangle's sides on the outer walls: where along, at what, and whether it faces the front.</summary>
        static IEnumerable<(bool alongU, float at, float lo, float hi, bool front)> Outside(Area a, List<Vector2> poly)
        {
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
                if (Mathf.Abs(p.y - q.y) < Eps)
                {
                    foreach (float side in new[] { a.v0, a.v1 })
                    {
                        if (Mathf.Abs(side - p.y) > Eps) continue;
                        float lo = Mathf.Max(a.u0, Mathf.Min(p.x, q.x)), hi = Mathf.Min(a.u1, Mathf.Max(p.x, q.x));
                        if (hi - lo > Eps) yield return (true, side, lo, hi, q.x > p.x);
                    }
                }
                else
                {
                    foreach (float side in new[] { a.u0, a.u1 })
                    {
                        if (Mathf.Abs(side - p.x) > Eps) continue;
                        float lo = Mathf.Max(a.v0, Mathf.Min(p.y, q.y)), hi = Mathf.Min(a.v1, Mathf.Max(p.y, q.y));
                        if (hi - lo > Eps) yield return (false, side, lo, hi, false);
                    }
                }
            }
        }

        /// <summary>A library door or window on the wall through a point of the front's plan (centre lines), of its own width or another.</summary>
        static BuilderOpening Open(Frame f, string style, float u, float v, float width = 0f)
        {
            var s = Library.Style(style, LibraryFolder);
            if (s == null) return null;
            Vector3 at = f.World(u, v);
            BuilderWall wall = null;
            foreach (var w in f.level.GetComponentsInChildren<BuilderWall>())
            {
                var l = w.transform.InverseTransformPoint(at);
                var q = new Vector2(l.x, l.z);
                int n = w.closed ? w.points.Count : w.points.Count - 1;
                for (int i = 0; i < n && wall == null; i++)
                {
                    Vector2 a = w.points[i].position, e = w.points[(i + 1) % w.points.Count].position;
                    float k = Mathf.Clamp01(Vector2.Dot(q - a, e - a) / Mathf.Max(1e-8f, (e - a).sqrMagnitude));
                    if ((a + (e - a) * k - q).magnitude < 0.03f) wall = w;
                }
                if (wall != null) break;
            }
            if (wall == null) return null;
            var go = new GameObject(style);
            Undo.RegisterCreatedObjectUndo(go, "Build House");
            go.transform.SetParent(wall.transform, false);
            go.transform.position = f.World(u, v, s.kind == OpeningKind.Door ? 0f : s.sillHeight);
            var o = go.AddComponent<BuilderOpening>();
            StyleOps.Apply(s, o, false); // the house is built once, at the end
            if (width > 0f) o.width = width;
            return o;
        }

        /// <summary>Where a staircase lies in the front's plan: its lowest and highest corners.</summary>
        static (Vector2 min, Vector2 max) Footprint(Frame f, BuilderStairs st)
        {
            var lay = StairMesher.Plan(BuilderSystem.Describe(st));
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var pl in lay.modules)
                foreach (float along in new[] { 0f, pl.length })
                    foreach (float across in new[] { pl.acrossMin, pl.acrossMax })
                    {
                        var q = f.FromWorld(st.transform.TransformPoint(pl.Point(along, across, 0f)));
                        min = Vector2.Min(min, q);
                        max = Vector2.Max(max, q);
                    }
            return (min, max);
        }

        /// <summary>Moves stairs so their lowest corner in the front's plan is at a point.</summary>
        static void MoveTo(Frame f, BuilderStairs st, Vector2 min, Vector2 to)
        {
            Vector2 shift = to - min;
            Vector2 move = f.Plan(shift.x, shift.y) - f.Plan(0f, 0f);
            st.transform.position += f.level.TransformVector(new Vector3(move.x, 0f, move.y));
        }

        /// <summary>
        /// Straight stairs in the hall (its inside in the front's plan): against its left wall, the bottom step a little
        /// in from the front door, climbing towards the back. Null when they do not fit (nothing is left behind).
        /// </summary>
        static BuilderStairs HallStairs(Frame f, BuilderRoom hall, Rect inside, out Rect foot)
        {
            foot = Rect.zero;
            var st = StairOps.Create(StairPreset.Straight, hall.transform, Vector3.zero);
            Vector2 dir = f.Plan(0f, 1f) - f.Plan(0f, 0f);
            st.transform.SetPositionAndRotation(f.level.position, f.level.rotation * Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)));
            var (min, max) = Footprint(f, st);
            Vector2 size = max - min;
            // room before the bottom step and to step off at the top: as much as the hall has, down to 0.9 m each
            float entry = -1f;
            foreach (var (e, off) in new[] { (Entry, 1f), (1.2f, 0.9f), (0.9f, 0.9f) })
                if (e + size.y + off <= inside.height) { entry = e; break; }
            if (size.x > inside.width - 0.9f || entry < 0f)
            {
                Undo.DestroyObjectImmediate(st.gameObject);
                return null;
            }
            var to = new Vector2(inside.xMin + 0.02f, inside.yMin + entry);
            MoveTo(f, st, min, to);
            foot = new Rect(to, size);
            Undo.RecordObject(st, "Build House");
            st.style = StairStyle.Slab;
            BuilderSystem.Refresh(st, true);
            RailingOps.ForStairs(st, RailingSide.Right); // the side away from the wall
            return st;
        }

        /// <summary>
        /// Stairs in a room (its inside in the front's plan): along its left end wall going back, or along its back wall going
        /// right, straight or turning back, whichever fits first. Their footprint comes out in the front's plan. When none fits:
        /// null (nothing left behind), or with <paramref name="force"/> the last one anyway.
        /// </summary>
        static BuilderStairs Stairs(Frame f, BuilderRoom room, Rect inside, bool force, out Rect foot)
        {
            var st = StairOps.Create(StairPreset.Straight, room.transform, Vector3.zero);
            var options = new[] { (StairPreset.Straight, true), (StairPreset.Straight, false), (StairPreset.UShape, true), (StairPreset.UShape, false) };
            foot = Rect.zero;
            for (int oi = 0; oi < options.Length; oi++)
            {
                var (preset, up) = options[oi];
                StairOps.ApplyPreset(st, preset);
                // they climb towards the corner: the bottom step is out in the room, where it can be reached
                Vector2 dir = up ? f.Plan(0f, -1f) - f.Plan(0f, 0f) : f.Plan(-1f, 0f) - f.Plan(0f, 0f);
                st.transform.SetPositionAndRotation(f.level.position, f.level.rotation * Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)));
                var (min, max) = Footprint(f, st);
                Vector2 size = max - min;
                // straight ones climb to the wall: room on the top step for a person (0.3 m round) before it
                float gap = preset == StairPreset.Straight ? 0.4f : 0.02f;
                // room to walk up to the bottom step
                bool fits = up ? size.x + 0.4f <= inside.width && size.y + 0.9f + gap <= inside.height
                               : size.x + 0.9f + gap <= inside.width && size.y + 0.6f <= inside.height;
                if (!fits && oi < options.Length - 1) continue;
                if (!fits && !force)
                {
                    Undo.DestroyObjectImmediate(st.gameObject);
                    return null;
                }
                // against the left end wall up to the front, or against the back wall up to the left end
                Vector2 to = up ? new Vector2(inside.xMin + 0.02f, inside.yMin + gap) : new Vector2(inside.xMin + gap, inside.yMax - 0.02f - size.y);
                MoveTo(f, st, min, to);
                foot = new Rect(to, size);
                if (fits) break;
            }
            Undo.RecordObject(st, "Build House");
            st.style = StairStyle.Slab;
            BuilderSystem.Refresh(st, true);
            RailingOps.ForStairs(st, RailingSide.Left); // the side away from the wall
            return st;
        }

        /// <summary>A railing round the stairwell the stairs cut into the floor above, on its sides away from the walls and the arrival.</summary>
        static void StairwellRailing(Frame f, BuilderRoom room, BuilderStairs st, float slab)
        {
            var floor = room.GetComponentsInChildren<BuilderFloor>().FirstOrDefault();
            if (floor == null) return;
            var well = FloorHoles.Collect(floor, slab).FirstOrDefault(hole => hole.name.StartsWith("Stairwell"));
            if (well == null) return;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var n in well.outline)
            {
                var q = f.FromWorld(floor.transform.TransformPoint(new Vector3(n.p.x, 0f, n.p.y)));
                min = Vector2.Min(min, q);
                max = Vector2.Max(max, q);
            }
            min -= Vector2.one * 0.05f;
            max += Vector2.one * 0.05f;
            var c = new[] { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) };
            // sides: 0 front, 1 right, 2 back, 3 left; leave out the one on a wall and the one the stairs arrive at
            Vector3 end = st.transform.TransformDirection(StairMesher.Plan(BuilderSystem.Describe(st)).endDir);
            Vector2 e = f.FromWorld(st.transform.position + end) - f.FromWorld(st.transform.position);
            int arrive = Mathf.Abs(e.x) > Mathf.Abs(e.y) ? e.x > 0f ? 1 : 3 : e.y > 0f ? 2 : 0;
            var inside = room.transform;
            var keep = Enumerable.Range(0, 4).Where(i => i != arrive && !OnWall(f, c[i], c[(i + 1) % 4], room)).ToList();
            var runs = new List<List<Vector2>>();
            foreach (int i in keep)
            {
                if (runs.Count > 0 && runs[runs.Count - 1].Last() == c[i]) runs[runs.Count - 1].Add(c[(i + 1) % 4]);
                else runs.Add(new List<Vector2> { c[i], c[(i + 1) % 4] });
            }
            if (runs.Count > 1 && runs[runs.Count - 1].Last() == runs[0][0]) { runs[runs.Count - 1].AddRange(runs[0].Skip(1)); runs.RemoveAt(0); }
            // the stairs arrive at a wall: leave a way off at the top, beside them
            foreach (var run in runs)
                foreach (int k in new[] { 0, run.Count - 1 })
                    if (run[k] == c[arrive] || run[k] == c[(arrive + 1) % 4])
                    {
                        Vector2 next = run[k == 0 ? 1 : run.Count - 2];
                        float len = (next - run[k]).magnitude;
                        run[k] = Vector2.MoveTowards(run[k], next, Mathf.Min(1f, len * 0.6f));
                    }
            foreach (var run in runs)
            {
                var pts = run.Select(q => { var l = inside.InverseTransformPoint(f.World(q.x, q.y)); return new PlanPoint(l.x, l.z); }).ToList();
                RailingOps.Create(pts, false, inside, Vector3.zero, "Stairwell Railing");
            }
        }

        /// <summary>Whether a side lies along the room's walls (within their thickness and a little).</summary>
        static bool OnWall(Frame f, Vector2 a, Vector2 b, BuilderRoom room)
        {
            Vector2 mid = (a + b) * 0.5f;
            var l = room.transform.InverseTransformPoint(f.World(mid.x, mid.y));
            var h = RoomLayout.Half(room);
            float reach = room.thickness + 0.1f;
            Vector3 dl = room.transform.InverseTransformDirection(f.World(b.x, b.y) - f.World(a.x, a.y));
            bool alongX = Mathf.Abs(dl.x) > Mathf.Abs(dl.z);
            return alongX ? Mathf.Abs(Mathf.Abs(l.z) - h.y) < reach : Mathf.Abs(Mathf.Abs(l.x) - h.x) < reach;
        }

        /// <summary>What the house's parts look like now (their settings and places, not their meshes).</summary>
        static string Fingerprint(BuilderHouse h) => Print(h.transform, false, c => c is BuilderHouse || c is Building);

        /// <summary>What a hierarchy looks like now (its settings and places, not its meshes), the root's own place left out or not.</summary>
        internal static string Print(Transform root, bool withRoot, System.Func<Component, bool> skip)
        {
            var sb = new StringBuilder();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root || withRoot)
                    sb.Append(t.name).Append(t.gameObject.activeSelf).Append(t.GetSiblingIndex())
                      .Append(F(t.localPosition)).Append(F(t.localEulerAngles)).Append(F(t.localScale)).Append('|');
                foreach (var c in t.GetComponents<MonoBehaviour>())
                {
                    if (c == null || skip(c)) continue;
                    var p = new SerializedObject(c).GetIterator();
                    for (bool more = p.NextVisible(true); more; more = p.NextVisible(true))
                    {
                        if (p.name == "signature" || p.name == "m_Script") continue;
                        switch (p.propertyType)
                        {
                            case SerializedPropertyType.Float: sb.Append(p.floatValue.ToString("0.###")); break;
                            case SerializedPropertyType.Integer: case SerializedPropertyType.Enum: sb.Append(p.intValue); break;
                            case SerializedPropertyType.Boolean: sb.Append(p.boolValue ? '1' : '0'); break;
                            case SerializedPropertyType.ObjectReference: sb.Append(p.objectReferenceValue != null ? p.objectReferenceValue.name : "-"); break;
                            case SerializedPropertyType.Vector2: sb.Append(F(p.vector2Value)); break;
                            case SerializedPropertyType.String: sb.Append(p.stringValue); break;
                        }
                        sb.Append(',');
                    }
                }
            }
            return Hash128.Compute(sb.ToString()).ToString();
        }

        static string F(Vector3 v) => $"{v.x:0.###};{v.y:0.###};{v.z:0.###}";
    }

    [CustomEditor(typeof(BuilderHouse))]
    internal sealed class BuilderHouseEditor : Editor
    {
        // the outline while a corner is dragged: the house is built again when it is let go
        static List<Vector2> dragged;

        public override void OnInspectorGUI()
        {
            var h = (BuilderHouse)target;
            var b = h.GetComponent<Building>();
            var outline = HouseOps.Outline(h);
            InspectorUI.Header("House", $"{Units.Length(h.width)} × {Units.Length(h.depth)}, {outline.Count} corners, {h.floors} storey(s)", null, "House");
            serializedObject.Update();
            var names = Library.Themes.Select(t => t.name).ToArray();
            int theme = b.theme != null ? System.Array.IndexOf(names, b.theme.name) : -1;
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("House", "Change anything and the house is built again: its levels are emptied and filled."))
            {
                EditorGUILayout.HelpBox("Drag the outline's corners in the Scene view to change its shape (its corners stay square).", MessageType.None);
                var p = serializedObject.FindProperty("thickness");
                EditorGUILayout.DelayedFloatField(p, InspectorUI.Tip(p, "Wall Thickness"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("floors"), new GUIContent("Storeys"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("front"), new GUIContent("Front", "The side with the front door: the hall, the stairs and the larger windows follow it."));
                theme = EditorGUILayout.Popup(new GUIContent("Theme", "The building's materials, and the doors and windows that go with them."), theme, names);
            }
            bool rebuild = GUILayout.Button(new GUIContent("Build Again", "Builds the house again from these settings."));
            if (!EditorGUI.EndChangeCheck() && !rebuild) return;
            if (!Confirm(h))
            {
                serializedObject.Update();
                GUIUtility.ExitGUI();
            }
            Rebuild(h, () =>
            {
                serializedObject.ApplyModifiedProperties();
                if (theme >= 0 && (b.theme == null || b.theme.name != names[theme]))
                {
                    Undo.RecordObject(b, "House Theme");
                    b.theme = Library.Theme(names[theme]);
                }
            });
            GUIUtility.ExitGUI();
        }

        /// <summary>Whether to build a house changed by hand again (the changes would go).</summary>
        static bool Confirm(BuilderHouse h) =>
            !HouseOps.Edited(h) || EditorUtility.DisplayDialog("Build the house again?",
                "The house was changed by hand since it was built: building it again loses those changes (Undo brings them back).", "Build Again", "Cancel");

        /// <summary>Changes the house and builds it again: one undo step, with a backup first.</summary>
        static void Rebuild(BuilderHouse h, System.Action change)
        {
            HistoryOps.Record("Build House", new[] { h.gameObject }, true);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            change();
            if (!HouseOps.Build(h))
            {
                // the settings go back with the building: they match what stands
                Undo.RevertAllDownToGroup(group);
                HouseOps.ShowProblem();
                return;
            }
            Undo.SetCurrentGroupName("Build House");
            Undo.CollapseUndoOperations(group);
        }

        void OnSceneGUI()
        {
            var h = (BuilderHouse)target;
            var tr = h.transform;
            var pts = dragged ?? HouseOps.Outline(h);
            int n = pts.Count;
            var e = Event.current;
            Vector3 World(Vector2 p) => tr.TransformPoint(new Vector3(p.x, 0f, p.y));
            Handles.color = new Color(1f, 0.6f, 0.15f, 1f);
            var loop = pts.Select(World).ToList();
            loop.Add(loop[0]);
            Handles.DrawAAPolyLine(3f, loop.ToArray());
            float g = BuilderSettings.instance.SafeGrid;
            for (int i = 0; i < n; i++)
            {
                Vector3 at = World(pts[i]);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider2D(at, tr.up, tr.right, tr.forward, HandleUtility.GetHandleSize(at) * 0.08f, Handles.DotHandleCap, Vector2.zero);
                if (!EditorGUI.EndChangeCheck()) continue;
                var l = tr.InverseTransformPoint(moved);
                var q = new Vector2(Mathf.Round(l.x / g) * g, Mathf.Round(l.z / g) * g);
                var next = new List<Vector2>(pts);
                // the sides at the corner move with it, so the corners stay square
                int a = (i + n - 1) % n, c = (i + 1) % n;
                if (Mathf.Abs(pts[a].y - pts[i].y) < 1e-3f) next[a] = new Vector2(pts[a].x, q.y); else next[a] = new Vector2(q.x, pts[a].y);
                if (Mathf.Abs(pts[c].y - pts[i].y) < 1e-3f) next[c] = new Vector2(pts[c].x, q.y); else next[c] = new Vector2(q.x, pts[c].y);
                next[i] = q;
                if (HouseOps.Problem(next) == null) dragged = next;
            }
            if (dragged != null && e.rawType == EventType.MouseUp && GUIUtility.hotControl == 0)
            {
                var outline = dragged;
                dragged = null;
                if (Confirm(h)) Rebuild(h, () => { Undo.RecordObject(h, "House Outline"); HouseOps.SetOutline(h, outline); });
            }
        }
    }
}
