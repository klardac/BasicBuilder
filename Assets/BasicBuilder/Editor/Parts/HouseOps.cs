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

        internal const float Eps = 1e-3f;
        /// <summary>The narrowest room between wall centre lines (m).</summary>
        internal const float MinRoom = 2.6f;
        /// <summary>Space between the front wall and the bottom step of stairs in the hall (m).</summary>
        internal const float Entry = 1.6f;
        /// <summary>How high the treads over a door under the stairs are (m): a 2.1 m door, its frame and the flight's depth.</summary>
        internal const float UnderStairsHeadroom = 2.75f;

        internal static float Grid(float x) => Mathf.Round(x / 0.05f) * 0.05f;

        /// <summary>Plan of a house seen from its front: u along the front (left to right), v from the front back.</summary>
        internal sealed class Frame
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
        /// <summary>What a room of the plan is for: private ones (bedrooms, bathrooms) are never passed through to reach another.</summary>
        internal enum RoomKind { Hall, Living, Room, Kitchen, Bedroom, Bathroom, Ensuite }

        internal sealed class Area
        {
            public string name;
            public RoomKind kind;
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
        internal static (string door, string front, string window, string inside) Styles(BuildingTheme theme) => (theme != null ? theme.name : "") switch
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
            var h = Undo.AddComponent<BuilderHouse>(b.gameObject);
            SetOutline(h, outline);
            h.floors = Mathf.Clamp(floors, 1, 3);
            h.thickness = Mathf.Max(0.05f, thickness);
            h.front = front;
            if (!Build(h))
            {
                Object.DestroyImmediate(b.gameObject); // whole, before the undo (see Build)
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
        internal static List<Vector2> Simplify(List<Vector2> outline)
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
        internal static Layout Plan(List<Vector2> poly, float t, bool storeys, System.Random vary = null)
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
                // a seed (3.0's House Generator) moves the hall a little either way, within the same limits
                float shift = vary != null ? Grid(((float)vary.NextDouble() * 2f - 1f) * 1.2f) : 0f;
                float u0 = main.W >= hw + 2f * MinRoom ? Grid(Mathf.Clamp(main.U - hw * 0.5f + shift, main.u0 + MinRoom, main.u1 - MinRoom - hw)) : main.u0;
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
                    plan.rooms.AddRange(Split(band, plan.halls, vary));
                }
            }
            return plan;
        }

        /// <summary>A strip cut into rooms of about 4 m along the side where it meets a hall, each still meeting it.</summary>
        static IEnumerable<Area> Split(Area band, List<Area> halls, System.Random vary = null)
        {
            bool alongU = true;
            float lo = 0f, hi = 0f;
            foreach (var h in halls)
                if (Shared(band, h, out bool au, out _, out float l, out float r) && r - l > hi - lo) { alongU = au; lo = l; hi = r; }
            float len = alongU ? band.W : band.H, start = alongU ? band.u0 : band.v0;
            // a seed may make the rooms a little longer or shorter (3.5 to 4.5 m)
            float each = vary != null ? 3.5f + (float)vary.NextDouble() : 4f;
            int n = hi - lo > Eps && len > 6f ? Mathf.Clamp(Mathf.RoundToInt(len / each), 1, 6) : 1;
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

        /// <summary>How the stairs up to a third storey are tried, in this order.</summary>
        internal enum UpperWay
        {
            /// <summary>Over the first ones, the same way.</summary>
            Stacked,
            /// <summary>Against the hall's other wall, climbing the other way.</summary>
            Opposite,
            /// <summary>In a room of the first upper storey, straight or turning back.</summary>
            InRoom,
        }

        public static bool Build(BuilderHouse h)
        {
            using var _ = buildMarker.Auto();
            LastProblem = null;
            var ways = h.floors >= 3 ? new[] { UpperWay.Stacked, UpperWay.Opposite, UpperWay.InRoom } : new[] { UpperWay.Stacked };
            string missing = null;
            foreach (var way in ways)
            {
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                var before = new HashSet<Transform>(h.transform.Cast<Transform>());
                var madeMeshes = new List<Mesh>();
                MeshBuilder.Ledger = madeMeshes;
                try { missing = TryBuild(h, way); }
                finally { MeshBuilder.Ledger = null; }
                if (missing == null)
                {
                    Undo.RecordObject(h, "Build House");
                    h.built = Fingerprint(h);
                    EditorUtility.SetDirty(h);
                    return true;
                }
                // what this try made goes first, whole: its parts made their own pieces (colliders, door leaves, lean-to roofs)
                // the undo does not know, and reverting round those crashes the editor
                foreach (var c in h.transform.Cast<Transform>().ToList())
                    if (!before.Contains(c)) Object.DestroyImmediate(c.gameObject);
                    else if (c.GetComponent<BuildingLevel>() != null)
                        foreach (var made in c.Cast<Transform>().ToList()) Object.DestroyImmediate(made.gameObject);
                Undo.RevertAllDownToGroup(group); // the house as it was: for the next way, or for good
                // and the meshes it made (it alone: kept in the ledger as they were made) that nothing holds now
                var shown = new HashSet<Mesh>(Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(x => x.sharedMesh)
                    .Concat(Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(x => x.sharedMesh)));
                foreach (var m in madeMeshes.Distinct())
                    if (m != null && !shown.Contains(m) && !EditorUtility.IsPersistent(m) && !MeshCache.Holds(m)) Object.DestroyImmediate(m);
            }
            LastProblem = h.floors >= 3
                ? $"{h.name}: A three-storey house cannot fit within this layout while maintaining accessible stairs and rooms. Try increasing the building dimensions or reducing the number of storeys. (No way in to {missing}.)"
                : $"{h.name}: the house was not built: no way in to {missing}. Try a larger outline or fewer storeys.";
            Debug.LogError(LastProblem, h);
            return false;
        }

        /// <summary>A flight of the house: the level it starts on, the area it stands in, its footprint and the part of it too low to walk under (front's plan).</summary>
        sealed class Flight
        {
            public int level, area;
            public BuilderStairs stairs;
            public Rect foot, low;
        }

        /// <summary>One build of the house; null when every room can be walked to, else the rooms that cannot.</summary>
        static string TryBuild(BuilderHouse h, UpperWay way)
        {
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

            var flights = new List<Flight>();
            // doors that fit under a flight's high end: on a level, in the wall at a line (along v), from lo to hi
            var under = new List<(int level, float at, float lo, float hi)>();
            // the ways from one area to another (level, from, to, opening), and the front door
            var joins = new List<(int level, Area a, Area b, BuilderOpening o)>();
            BuilderOpening entrance = null;
            // what each area is for on each storey (they are named again on each)
            var kinds = new Dictionary<(int, Area), RoomKind>();

            // straight up the hall: the part of it too low to walk under (2.0 m of head room under a flight 0.45 m deep), and where a door fits under it
            Flight HallFlight(int li, BuilderStairs st, Rect foot, bool reverse)
            {
                float rise = Mathf.Max(0.5f, BuilderSystem.Describe(st).rise);
                float low = Mathf.Min(foot.height, 2.45f / rise * foot.height), door = Mathf.Min(foot.height, UnderStairsHeadroom / rise * foot.height);
                var fl = new Flight { level = li, area = areas.IndexOf(plan.spine), stairs = st, foot = foot };
                fl.low = reverse ? new Rect(foot.x, foot.yMax - low, foot.width, low) : new Rect(foot.x, foot.y, foot.width, low);
                if (reverse) under.Add((li, plan.spine.u1, float.NegativeInfinity, foot.yMax - door));
                else under.Add((li, plan.spine.u0, foot.yMin + door, float.PositiveInfinity));
                return fl;
            }

            for (int li = 0; li < levels.Count; li++)
            {
                var level = levels[li];
                f.level = level.transform;
                bool ground = li == 0, top = li == levels.Count - 1;
                if (li >= 1)
                {
                    // each upper storey names its rooms afresh (a study made below stays below); a room the stairs come
                    // up into is walked through, so it is not the bathroom, and a study rather than a bedroom while
                    // another bedroom is left (else it stays one and this way up is refused)
                    Name(plan, false, flights.Where(fl => fl.level + 1 == li).Select(fl => areas[fl.area]).ToList());
                }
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
                    Flight fl = null;
                    if (plan.spine != null && HallStairs(f, rooms[areas.IndexOf(plan.spine)], Inside(plan.spine, t), false, out var foot) is BuilderStairs hs)
                        fl = HallFlight(li, hs, foot, false);
                    // else in the largest room they fit in whole (a room above it, not two, then takes the stairwell)
                    if (fl == null)
                        foreach (var a in plan.rooms.OrderByDescending(a => a.W * a.H))
                            if (Stairs(f, rooms[areas.IndexOf(a)], Inside(a, t), false, out var rf) is BuilderStairs rs)
                            {
                                fl = new Flight { level = li, area = areas.IndexOf(a), stairs = rs, foot = rf, low = rf };
                                break;
                            }
                    if (fl == null)
                    {
                        var big = plan.rooms.OrderByDescending(a => a.W * a.H).First();
                        var rs = Stairs(f, rooms[areas.IndexOf(big)], Inside(big, t), true, out var rf);
                        fl = new Flight { level = li, area = areas.IndexOf(big), stairs = rs, foot = rf, low = rf };
                    }
                    flights.Add(fl);
                }
                // a third storey: stairs from the first upper one, the given way
                if (li == 1 && levels.Count > 2)
                {
                    var lower = flights[0];
                    bool hallBelow = plan.spine != null && lower.area == areas.IndexOf(plan.spine);
                    Flight fl = null;
                    if (way == UpperWay.Stacked)
                    {
                        if (hallBelow) { if (HallStairs(f, rooms[lower.area], Inside(plan.spine, t), false, out var foot) is BuilderStairs hs) { fl = HallFlight(li, hs, foot, false); under.RemoveAt(under.Count - 1); } }
                        else if (Stairs(f, rooms[lower.area], Inside(areas[lower.area], t), false, out var rf) is BuilderStairs rs) fl = new Flight { level = li, area = lower.area, stairs = rs, foot = rf, low = rf };
                    }
                    else if (way == UpperWay.Opposite)
                    {
                        if (plan.spine != null && HallStairs(f, rooms[areas.IndexOf(plan.spine)], Inside(plan.spine, t), true, out var foot) is BuilderStairs hs) fl = HallFlight(li, hs, foot, true);
                    }
                    else
                        foreach (var a in plan.rooms.Where(a => areas.IndexOf(a) != lower.area).OrderByDescending(a => a.W * a.H))
                            if (Stairs(f, rooms[areas.IndexOf(a)], Inside(a, t), false, out var rf) is BuilderStairs rs)
                            {
                                fl = new Flight { level = li, area = areas.IndexOf(a), stairs = rs, foot = rf, low = rf };
                                break;
                            }
                    if (fl == null) return $"{levels[2].name} (no room for its stairs, {way})";
                    flights.Add(fl);
                }

                // where no door may go: round stairs starting here (and before their bottom step), round a stairwell arriving here
                // (a door in a wall beside a stairwell needs a person's width, 0.6 m, between the two: off its wall's line, 0.7 m)
                var keepOut = new List<(Rect r, float off)>();
                foreach (var fl in flights)
                {
                    if (fl.level == li) keepOut.Add((Grow(fl.foot, 0.4f), 0.2f));
                    if (fl.level + 1 == li)
                    {
                        var well = WellRect(f, level);
                        keepOut.Add(well.width > 0f ? (Grow(well, 0.1f), 0.6f + t * 0.5f) : (Grow(fl.foot, 0.4f), 0.2f));
                    }
                }
                bool Free(bool alongU, float along, float at, float half)
                {
                    // under a hall flight's high end: a door in the wall it leans on, with head room over it
                    if (!alongU && under.Exists(u => u.level == li && Mathf.Abs(at - u.at) < Eps && along - half >= u.lo && along + half <= u.hi))
                        return true;
                    foreach (var (r, off) in keepOut)
                        if (alongU ? along + half > r.xMin && along - half < r.xMax && at > r.yMin - off && at < r.yMax + off
                                   : along + half > r.yMin && along - half < r.yMax && at > r.xMin - off && at < r.xMax + off) return false;
                    return true;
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
                if (!Free(true, door, plan.frontV, 0.6f)) door = Mathf.Min(plan.main.u1 - 1f, keepOut.Max(k => k.r.xMax) + 0.6f);
                var frontDoor = Open(f, ground ? styles.door : styles.front, door, plan.frontV);
                if (ground) entrance = frontDoor;

                // the hall's pieces open into one another
                foreach (var (a, c) in plan.links)
                    if (Shared(a, c, out bool au, out float at, out float lo, out float hi))
                    {
                        float clear = Mathf.Min(a.hall ? Mathf.Min(a.W, a.H) : 9f, Mathf.Min(c.W, c.H)) - t - 0.3f;
                        var o = Door("Open Doorway", au, at, lo, hi, Mathf.Clamp(clear, 0.8f, hi - lo - t - 0.4f) * 0.5f, Mathf.Clamp(clear, 0.8f, hi - lo - t - 0.4f));
                        if (o != null) joins.Add((li, a, c, o));
                    }

                // every room a way in, in this order: a door onto a hall, onto a room already reached, a narrower door,
                // an open doorway (not into a bedroom or the bathroom); never through a bedroom or the bathroom
                var reached = new HashSet<Area>(plan.halls);
                if (plan.halls.Count == 0) reached.Add(plan.rooms.OrderBy(a => Mathf.Abs(a.v0 - plan.frontV) < Eps && plan.doorU > a.u0 && plan.doorU < a.u1 ? 0 : 1).First());
                var doorWays = new (string style, float half, float width, float need, bool open)[] { (styles.inside, 0.45f, 0f, 1.2f, false), (styles.inside, 0.4f, 0.8f, 1.1f, false), ("Open Doorway", 0.45f, 0.9f, 1.2f, true) };
                for (bool more = true; more;)
                {
                    more = false;
                    foreach (var r in plan.rooms.Where(x => !reached.Contains(x)).ToList())
                        foreach (var dw in doorWays)
                        {
                            if (dw.open && Private(r)) continue;
                            BuilderOpening o = null;
                            // (a bedroom's dressing room is a door off the bedroom)
                            foreach (var to in reached.Where(x => !Private(x) || x.kind == RoomKind.Ensuite && r.kind == RoomKind.Bedroom).OrderBy(PassOrder).ToList())
                            {
                                if (!Shared(r, to, out bool au, out float at, out float lo, out float hi) || hi - lo < dw.need) continue;
                                o = Door(dw.style, au, at, lo, hi, dw.half, dw.width);
                                if (o == null) continue;
                                joins.Add((li, r, to, o));
                                break;
                            }
                            if (o == null) continue;
                            reached.Add(r);
                            more = true;
                            break;
                        }
                    // a room left that only a bedroom reached could lead to: that one becomes a study, which may be walked
                    // through (the plan changes, privacy does not); never the bathroom, never the last bedroom
                    if (!more && plan.rooms.Count(x => x.kind == RoomKind.Bedroom) > 1)
                        foreach (var p in reached.Where(x => x.kind == RoomKind.Bedroom).OrderByDescending(x => x.W * x.H).ToList())
                            if (plan.rooms.Any(r => !reached.Contains(r) && Shared(r, p, out _, out _, out float lo, out float hi) && hi - lo >= 1.1f))
                            {
                                p.kind = RoomKind.Room;
                                p.name = "Study";
                                rooms[areas.IndexOf(p)].name = "Study";
                                more = true;
                                break;
                            }
                    // a bedroom only the bathroom leads to: that one becomes the bathroom, and the bathroom a study walked
                    // through to it (another bedroom is left)
                    if (!more && plan.rooms.Count(x => x.kind == RoomKind.Bedroom) > 1)
                        foreach (var p in reached.Where(x => x.kind == RoomKind.Bathroom).ToList())
                        {
                            var r = plan.rooms.FirstOrDefault(x => !reached.Contains(x) && x.kind == RoomKind.Bedroom && Shared(x, p, out _, out _, out float lo, out float hi) && hi - lo >= 1.1f);
                            if (r == null) continue;
                            r.kind = RoomKind.Bathroom;
                            r.name = "Bathroom";
                            rooms[areas.IndexOf(r)].name = "Bathroom";
                            p.kind = RoomKind.Room;
                            p.name = "Study";
                            rooms[areas.IndexOf(p)].name = "Study";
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

                foreach (var a in areas) kinds[(li, a)] = a.kind;

                // the stairwells arriving here: a railing on their open sides
                foreach (var fl in flights)
                    if (fl.level + 1 == li) StairwellRailing(f, rooms[fl.area], fl.stairs, level.slabThickness);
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

            // every room can be walked to from the front door, through openings the walls really have and up the stairs
            var blocked = new List<(int level, Rect r)>();
            foreach (var fl in flights)
            {
                blocked.Add((fl.level, fl.low));
                f.level = levels[fl.level + 1].transform;
                var well = WellRect(f, levels[fl.level + 1]);
                if (well.width > 0f) blocked.Add((fl.level + 1, well));
            }
            var missing = Unreached(f, areas, t, levels, blocked, joins, entrance, flights, kinds);
            return missing.Count == 0 ? null : string.Join(", ", missing.Select(m => $"{levels[m.level].name} / {RoomName(levels[m.level], m.a, f)}"));
        }

        internal static Rect Grow(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + 2f * by, r.height + 2f * by);

        /// <summary>
        /// The areas (on their levels) a person 0.3 m round cannot walk to from the front door. Each area's floor, less the
        /// stairs too low to walk under and the stairwells, falls apart in pieces; a door joins the pieces on its two sides
        /// (when its leaf can swing there), stairs the piece at their foot with the one at their top. Works from the plan, not
        /// from colliders (which a project may leave out).
        /// </summary>
        static List<(int level, Area a)> Unreached(Frame f, List<Area> areas, float t, IList<BuildingLevel> levels, List<(int level, Rect r)> blocked,
            List<(int level, Area a, Area b, BuilderOpening o)> joins, BuilderOpening entrance, List<Flight> flights, Dictionary<(int, Area), RoomKind> kinds)
        {
            bool Shut((int level, Area a, int piece) n) => kinds.TryGetValue((n.level, n.a), out var k) && (k == RoomKind.Bedroom || k == RoomKind.Bathroom || k == RoomKind.Ensuite);
            bool Suite((int level, Area a, int piece) n) => kinds.TryGetValue((n.level, n.a), out var k) && k == RoomKind.Ensuite;
            const float R = 0.3f, Step = 0.1f;
            var grids = new Dictionary<(int, Area), (Rect box, int nx, int ny, int[] piece)>();
            (Rect box, int nx, int ny, int[] piece) Cells(int li, Area a)
            {
                if (grids.TryGetValue((li, a), out var g)) return g;
                var inside = Inside(a, t);
                var box = Rect.MinMaxRect(inside.xMin + R, inside.yMin + R, Mathf.Max(inside.xMin + R, inside.xMax - R), Mathf.Max(inside.yMin + R, inside.yMax - R));
                int nx = Mathf.FloorToInt(box.width / Step) + 1, ny = Mathf.FloorToInt(box.height / Step) + 1;
                var piece = new int[nx * ny];
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        var p = new Vector2(box.xMin + i * Step, box.yMin + j * Step);
                        piece[j * nx + i] = blocked.Exists(x => x.level == li && Grow(x.r, R).Contains(p)) ? -1 : 0;
                    }
                // pieces: cells joined side by side
                int next = 0;
                for (int s = 0; s < piece.Length; s++)
                {
                    if (piece[s] != 0) continue;
                    piece[s] = ++next;
                    var q = new Stack<int>();
                    q.Push(s);
                    while (q.Count > 0)
                    {
                        int c = q.Pop(), ci = c % nx, cj = c / nx;
                        foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            int ni = ci + di, nj = cj + dj;
                            if (ni < 0 || nj < 0 || ni >= nx || nj >= ny || piece[nj * nx + ni] != 0) continue;
                            piece[nj * nx + ni] = next;
                            q.Push(nj * nx + ni);
                        }
                    }
                }
                grids[(li, a)] = g = (box, nx, ny, piece);
                return g;
            }
            // the piece a point (front's plan) stands in on a level: the nearest open cell within 0.2 m, or none
            (int, Area, int)? At(int li, Vector2 p)
            {
                var a = AreaAt(areas, p);
                if (a == null) return null;
                var g = Cells(li, a);
                int ci = Mathf.RoundToInt((p.x - g.box.xMin) / Step), cj = Mathf.RoundToInt((p.y - g.box.yMin) / Step);
                for (int r = 0; r <= 2; r++)
                    for (int dj = -r; dj <= r; dj++)
                        for (int di = -r; di <= r; di++)
                        {
                            int i = Mathf.Clamp(ci + di, 0, g.nx - 1), j = Mathf.Clamp(cj + dj, 0, g.ny - 1);
                            var c = new Vector2(g.box.xMin + i * Step, g.box.yMin + j * Step);
                            if ((c - p).magnitude <= 0.2f + R && g.piece[j * g.nx + i] > 0) return (li, a, g.piece[j * g.nx + i]);
                        }
                return null;
            }
            Vector2 PlanOf(int li, Vector3 world) { f.level = levels[li].transform; return f.FromWorld(world); }
            bool Works(BuilderOpening o) => o != null && o.isActiveAndEnabled && !BuilderSystem.OpeningIssues.ContainsKey(o);

            var links = new List<((int, Area, int)? a, (int, Area, int)? b)>();
            // a door: its two sides, when its leaf has room to swing to one of them (no flight too low or stairwell there)
            ((int, Area, int)? a, (int, Area, int)? b) Through(int li, BuilderOpening o)
            {
                Vector2 p = PlanOf(li, o.transform.position), n = (PlanOf(li, o.transform.position + o.transform.forward) - p).normalized, s = new Vector2(-n.y, n.x);
                float w = Mathf.Max(0.6f, o.width);
                bool Swings(float side)
                {
                    for (float d = 0.1f; d <= w; d += 0.1f)
                        for (float k = -0.5f; k <= 0.5f; k += 0.25f)
                        {
                            var q = p + n * (side * d) + s * (k * w);
                            if (blocked.Exists(x => x.level == li && x.r.Contains(q))) return false;
                        }
                    return true;
                }
                if (!Swings(1f) && !Swings(-1f)) return (null, null);
                return (At(li, p + n * 0.55f), At(li, p - n * 0.55f));
            }
            var log = new StringBuilder();
            foreach (var x in blocked) log.Append($"\n blocked L{x.level} {x.r}");
            foreach (var j in joins)
                if (Works(j.o)) { links.Add(Through(j.level, j.o)); log.Append($"\n door L{j.level} {j.o.name} {j.a.name}|{j.b.name}: {links[links.Count - 1].a?.Item3}/{links[links.Count - 1].b?.Item3} at {PlanOf(j.level, j.o.transform.position)}"); }
                else log.Append($"\n door L{j.level} {(j.o ? j.o.name : "none")} {j.a.name}|{j.b.name}: not working");
            foreach (var fl in flights)
            {
                var bottom = At(fl.level, PlanOf(fl.level, fl.stairs.transform.TransformPoint(Vector3.back * 0.6f)));
                (int, Area, int)? top = null;
                foreach (var p in StairsOff(fl.stairs))
                    if ((top = At(fl.level + 1, PlanOf(fl.level + 1, p))) != null) break;
                links.Add((bottom, top));
                log.Append($"\n stairs L{fl.level} foot {fl.foot} low {fl.low}: {bottom?.Item2.name}/{bottom?.Item3} to {top?.Item2.name}/{top?.Item3} off {string.Join(" ", StairsOff(fl.stairs).Select(q => PlanOf(fl.level + 1, q)))}");
                foreach (var a in areas) log.Append($"\n  area {a.name} inside {Inside(a, t)}");
            }
            var reached = new HashSet<(int, Area, int)>();
            if (Works(entrance))
            {
                var (a, b) = Through(0, entrance);
                log.Append($"\n entrance {a?.Item2.name}/{a?.Item3} {b?.Item2.name}/{b?.Item3}");
                if (a != null) reached.Add(a.Value);
                if (b != null) reached.Add(b.Value);
            }
            for (bool more = true; more;)
            {
                more = false;
                foreach (var (a, b) in links)
                {
                    if (a == null || b == null) continue;
                    // a bedroom or the bathroom is gone into, never through to another room
                    // (but on into its own dressing room)
                    bool fromA = reached.Contains(a.Value) && (!Shut(a.Value) || Suite(b.Value)), fromB = reached.Contains(b.Value) && (!Shut(b.Value) || Suite(a.Value));
                    if (fromA && reached.Add(b.Value) || fromB && reached.Add(a.Value)) more = true;
                }
            }
            LastCheck = log.ToString();
            var missing = new List<(int, Area)>();
            for (int li = 0; li < levels.Count; li++)
                foreach (var a in areas)
                    if (!reached.Any(x => x.Item1 == li && x.Item2 == a)) missing.Add((li, a));
            return missing;
        }

        /// <summary>What the last walk through a house found (blocked parts, doors, stairs): for tests.</summary>
        internal static string LastCheck;

        /// <summary>Why the last <see cref="Build"/> gave up (the building was left as it was), or null.</summary>
        internal static string LastProblem;

        /// <summary>Tells the user in the Scene view why the house was not built.</summary>
        internal static void ShowProblem()
        {
            if (LastProblem != null) SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(LastProblem), 6.0);
        }

        internal static bool Private(Area a) => a.kind == RoomKind.Bedroom || a.kind == RoomKind.Bathroom || a.kind == RoomKind.Ensuite;

        /// <summary>Which rooms a door to another room is put on first: the hall, the living room, other rooms, the kitchen last.</summary>
        internal static int PassOrder(Area a) => a.kind == RoomKind.Hall ? 0 : a.kind == RoomKind.Living ? 1 : a.kind == RoomKind.Kitchen ? 3 : 2;

        /// <summary>The area a point of the front's plan lies in, or null.</summary>
        /// <summary>The index of the area a point of the front's plan lies in, or -1.</summary>
        internal static int AreaAtIndex(List<Area> areas, Vector2 p) => areas.IndexOf(AreaAt(areas, p));

        internal static Area AreaAt(List<Area> areas, Vector2 p) => areas.FirstOrDefault(a => p.x > a.u0 - Eps && p.x < a.u1 + Eps && p.y > a.v0 - Eps && p.y < a.v1 + Eps);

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
        internal static Rect Inside(Area a, float t) => new Rect(a.u0 + t * 0.5f, a.v0 + t * 0.5f, a.W - t, a.H - t);

        /// <summary>
        /// The rooms' names: downstairs the living room at the front, the kitchen at the back, the hall; upstairs the
        /// bedrooms, a bathroom (the smallest of three or more rooms) and the landing.
        /// </summary>
        internal static void Name(Layout plan, bool ground, List<Area> walkedThrough = null)
        {
            walkedThrough ??= new List<Area>();
            int k = 0;
            foreach (var a in plan.halls) { a.name = a == plan.spine ? ground ? "Hall" : "Landing" : "Corridor"; a.kind = RoomKind.Hall; }
            var rooms = plan.rooms.OrderBy(a => a.v0).ThenBy(a => a.u0).ToList();
            foreach (var a in rooms) a.name = null;
            if (ground)
            {
                var living = rooms.OrderBy(a => Mathf.Abs(a.v0 - plan.frontV) < 0.05f ? 0 : 1).ThenByDescending(a => a.W * a.H).FirstOrDefault();
                if (living != null) { living.name = "Living Room"; living.kind = RoomKind.Living; }
                var kitchen = rooms.Where(a => a.name == null).OrderByDescending(a => a.v1).ThenByDescending(a => a.W * a.H).FirstOrDefault();
                if (kitchen != null) { kitchen.name = "Kitchen"; kitchen.kind = RoomKind.Kitchen; }
                foreach (var a in rooms) if (a.name == null) { a.name = "Room " + ++k; a.kind = RoomKind.Room; }
            }
            else
            {
                // the bathroom and the bedrooms: the first way of naming them (the bathroom in the smallest room it can be,
                // or none) in which every room can be walked to from the halls and the stairs' room without going through a
                // bedroom or the bathroom; a bedroom in the way becomes a study, but one bedroom is always left
                var start = plan.halls.Concat(walkedThrough).Distinct().ToList();
                bool Fits(Area bath, Dictionary<Area, (string name, RoomKind kind)> names)
                {
                    names.Clear();
                    int beds = 0;
                    foreach (var a in rooms)
                        if (a == bath) names[a] = ("Bathroom", RoomKind.Bathroom);
                        else if (walkedThrough.Contains(a)) names[a] = ("Study", RoomKind.Room);
                        else { names[a] = (null, RoomKind.Bedroom); beds++; }
                    if (beds == 0)
                    {
                        // the stairs' room is the only one left for a bedroom: it stays one (and this way up is refused)
                        var only = rooms.FirstOrDefault(a => a != bath);
                        if (only == null) return false;
                        names[only] = (null, RoomKind.Bedroom);
                        beds = 1;
                    }
                    for (;;)
                    {
                        var seen = new HashSet<Area>(start);
                        var todo = new Queue<Area>(start.Where(a => !names.TryGetValue(a, out var n) || n.kind == RoomKind.Room));
                        while (todo.Count > 0)
                        {
                            var x = todo.Dequeue();
                            foreach (var y in rooms)
                                if (!seen.Contains(y) && Shared(x, y, out _, out _, out float lo, out float hi) && hi - lo >= 1.1f)
                                {
                                    seen.Add(y);
                                    if (names[y].kind == RoomKind.Room) todo.Enqueue(y);
                                }
                        }
                        if (rooms.All(seen.Contains)) return true;
                        if (beds <= 1) return start.Count == 0;
                        var way = rooms.Where(a => seen.Contains(a) && names[a].kind == RoomKind.Bedroom)
                            .FirstOrDefault(a => rooms.Any(r => !seen.Contains(r) && Shared(a, r, out _, out _, out float lo, out float hi) && hi - lo >= 1.1f));
                        if (way == null) return false;
                        names[way] = ("Study", RoomKind.Room);
                        beds--;
                    }
                }
                var chosen = new Dictionary<Area, (string, RoomKind)>();
                var tries = (rooms.Count >= 3 ? rooms.Where(a => !walkedThrough.Contains(a)).OrderBy(a => a.W * a.H) : Enumerable.Empty<Area>()).Append(null);
                if (!tries.Any(b => Fits(b, chosen))) Fits(tries.First(), chosen);
                foreach (var a in rooms)
                {
                    var (n, kind) = chosen[a];
                    a.kind = kind;
                    a.name = n ?? "Bedroom " + ++k;
                }
                // the stairs come up into the storey's only room, a bedroom: the landing beyond it leads nowhere else, so it
                // is the bedroom's dressing room (gone into from it), not a hall to be walked through it to
                if (rooms.Count == 1 && walkedThrough.Contains(rooms[0]))
                    foreach (var a in plan.halls) { a.name = "Dressing Room"; a.kind = RoomKind.Ensuite; }
            }
        }

        /// <summary>A rectangle's sides on the outer walls: where along, at what, and whether it faces the front.</summary>
        internal static IEnumerable<(bool alongU, float at, float lo, float hi, bool front)> Outside(Area a, List<Vector2> poly)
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
        static BuilderStairs HallStairs(Frame f, BuilderRoom hall, Rect inside, bool reverse, out Rect foot)
        {
            foot = Rect.zero;
            var st = StairOps.Create(StairPreset.Straight, hall.transform, Vector3.zero);
            // reverse: against the right wall, climbing to the front from the back
            Vector2 dir = f.Plan(0f, reverse ? -1f : 1f) - f.Plan(0f, 0f);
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
            var to = reverse ? new Vector2(inside.xMax - 0.02f - size.x, inside.yMax - entry - size.y) : new Vector2(inside.xMin + 0.02f, inside.yMin + entry);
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
