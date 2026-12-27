using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Area = BasicBuilder.EditorTools.HouseOps.Area;
using RoomKind = BasicBuilder.EditorTools.HouseOps.RoomKind;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Works a house out from its options (M5.1), as 2.43's <see cref="HouseOps"/> does but with no scene object: the wings,
    /// hall and rooms (<see cref="HouseOps.Plan"/>), their names per storey, the stairs (placed by their real footprint), and
    /// then, on the plan the walls were written into, the doors (every room a way in, never through a bedroom or the
    /// bathroom, clear of the stairs and stairwells) and the windows. The same options and seed give the same house.
    /// </summary>
    internal static class HouseLayoutSolver
    {
        const float Eps = HouseOps.Eps;

        /// <summary>Why the options cannot be a house (null when they can).</summary>
        public static string Problem(HouseOptions o)
        {
            if (o == null || o.outline == null) return "A house needs an outline.";
            if (o.floors < 1 || o.floors > 3) return "A house has 1 to 3 storeys.";
            return HouseOps.Problem(o.outline);
        }

        /// <summary>The house's areas, names and stairs (its doors and windows come once its walls are in a plan: <see cref="Openings"/>).</summary>
        public static HouseLayout Solve(HouseOptions o, HouseOps.UpperWay way, BuildingPlan probe)
        {
            var outline = HouseOps.Simplify(o.outline);
            var f = HouseOps.Frame.For(outline, o.front);
            float t = o.thickness;
            var vary = o.seed != 0 ? new System.Random(o.seed) : null;
            var plan = HouseOps.Plan(HouseOps.CentreLine(outline.ConvertAll(f.Front), t), t, o.floors > 1, vary);
            var L = new HouseLayout { options = o, frame = f, plan = plan, way = way };
            L.areas = plan.halls.Concat(plan.rooms).ToList();
            Snap(L);
            for (int li = 0; li < o.floors; li++)
            {
                var s = new HouseStorey();
                L.storeys.Add(s);
                if (li == 0) HouseOps.Name(plan, true);
                else HouseOps.Name(plan, false, L.flights.Where(fl => fl.level + 1 == li).Select(fl => L.areas[fl.area]).ToList());
                foreach (var a in L.areas) s.rooms.Add((a.name, a.kind));
                if (li == 0 && o.floors > 1)
                {
                    var fl = GroundFlight(L, probe);
                    if (fl == null) return null;
                    L.flights.Add(fl);
                }
                if (li == 1 && o.floors > 2)
                {
                    var fl = UpperFlight(L, probe, way);
                    if (fl == null) return null;
                    L.flights.Add(fl);
                }
            }
            return L;
        }

        /// <summary>
        /// Lines of areas closer than 12 cm made one (2.43's rooms were boxes of their own, so a few cm between two of them
        /// made a little step; on 3.0's shared walls it would be a sliver of wall): onto the outer walls' line where there is
        /// one, else the first.
        /// </summary>
        static void Snap(HouseLayout L)
        {
            const float near = 0.12f;
            float[] Lines(IEnumerable<float> own, IEnumerable<float> outer)
            {
                var o = new HashSet<float>(outer);
                var all = own.Concat(outer).Distinct().OrderBy(x => x).ToList();
                var keep = new List<float>();
                for (int i = 0; i < all.Count;)
                {
                    int j = i;
                    while (j + 1 < all.Count && all[j + 1] - all[i] < near) j++;
                    var group = all.GetRange(i, j - i + 1);
                    keep.Add(group.Any(o.Contains) ? group.First(o.Contains) : group[0]);
                    i = j + 1;
                }
                return keep.ToArray();
            }
            var poly = L.plan.poly;
            var us = Lines(L.areas.SelectMany(a => new[] { a.u0, a.u1 }), poly.Select(q => q.x));
            var vs = Lines(L.areas.SelectMany(a => new[] { a.v0, a.v1 }), poly.Select(q => q.y));
            float To(float[] lines, float x) { foreach (var l in lines) if (Mathf.Abs(l - x) < near) return l; return x; }
            foreach (var a in L.areas) { a.u0 = To(us, a.u0); a.u1 = To(us, a.u1); a.v0 = To(vs, a.v0); a.v1 = To(vs, a.v1); }
        }

        // the stairs go up from the hall, along its left wall, climbing away from the front door; else from the largest room
        static HouseFlight GroundFlight(HouseLayout L, BuildingPlan probe)
        {
            var plan = L.plan;
            float t = L.options.thickness;
            if (plan.spine != null && HallStairs(L, probe, 0, HouseOps.Inside(plan.spine, t), false) is HouseFlight hs) return hs;
            foreach (var a in plan.rooms.OrderByDescending(a => a.W * a.H))
                if (RoomStairs(L, probe, 0, L.areas.IndexOf(a), false) is HouseFlight rs) return rs;
            var big = plan.rooms.OrderByDescending(a => a.W * a.H).FirstOrDefault();
            return big != null ? RoomStairs(L, probe, 0, L.areas.IndexOf(big), true) : null;
        }

        // a third storey: stairs from the first upper one, the given way
        static HouseFlight UpperFlight(HouseLayout L, BuildingPlan probe, HouseOps.UpperWay way)
        {
            var plan = L.plan;
            float t = L.options.thickness;
            var lower = L.flights[0];
            bool hallBelow = plan.spine != null && lower.area == L.areas.IndexOf(plan.spine);
            if (way == HouseOps.UpperWay.Stacked)
            {
                if (hallBelow)
                {
                    var fl = HallStairs(L, probe, 1, HouseOps.Inside(plan.spine, t), false);
                    if (fl != null) L.under.RemoveAt(L.under.Count - 1);
                    return fl;
                }
                return RoomStairs(L, probe, 1, lower.area, false);
            }
            if (way == HouseOps.UpperWay.Opposite)
                return plan.spine != null ? HallStairs(L, probe, 1, HouseOps.Inside(plan.spine, t), true) : null;
            foreach (var a in plan.rooms.Where(a => L.areas.IndexOf(a) != lower.area).OrderByDescending(a => a.W * a.H))
                if (RoomStairs(L, probe, 1, L.areas.IndexOf(a), false) is HouseFlight rs) return rs;
            return null;
        }

        static PlanStairs NewStairs(BuildingPlan probe, int level, StairPreset preset, Vector2 dir)
        {
            var lv = probe.levels[level].id;
            return new PlanStairs
            {
                level = lv, toLevel = BuildingPlanOps.LevelAbove(probe, lv), position = Vector2.zero,
                rotation = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, modules = StairOps.Modules(preset), style = StairStyle.Slab,
            };
        }

        /// <summary>Where stairs lie in the front's plan: their lowest and highest corners.</summary>
        internal static (Vector2 min, Vector2 max) Footprint(BuildingPlan p, HouseOps.Frame f, PlanStairs st)
        {
            var lay = StairMesher.Plan(PlanGeometry.Stairs(p, st));
            var origin = PlanGeometry.StairsOrigin(p, st);
            var turn = PlanGeometry.StairsTurn(st);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var pl in lay.modules)
                foreach (float along in new[] { 0f, pl.length })
                    foreach (float across in new[] { pl.acrossMin, pl.acrossMax })
                    {
                        var w = origin + turn * pl.Point(along, across, 0f);
                        var q = f.Front(new Vector2(w.x, w.z));
                        min = Vector2.Min(min, q);
                        max = Vector2.Max(max, q);
                    }
            return (min, max);
        }

        // moves stairs so their lowest corner in the front's plan is at a point
        static void MoveTo(HouseOps.Frame f, PlanStairs st, Vector2 min, Vector2 to)
        {
            Vector2 shift = to - min;
            st.position += f.Plan(shift.x, shift.y) - f.Plan(0f, 0f);
        }

        /// <summary>
        /// Straight stairs in the hall (its inside in the front's plan): against its left wall, the bottom step a little in
        /// from the front door, climbing towards the back (reverse: against the right wall, climbing to the front). Null
        /// when they do not fit.
        /// </summary>
        static HouseFlight HallStairs(HouseLayout L, BuildingPlan probe, int level, Rect inside, bool reverse)
        {
            var f = L.frame;
            var st = NewStairs(probe, level, StairPreset.Straight, f.Plan(0f, reverse ? -1f : 1f) - f.Plan(0f, 0f));
            var (min, max) = Footprint(probe, f, st);
            Vector2 size = max - min;
            // room before the bottom step and to step off at the top: as much as the hall has, down to 0.9 m each
            float entry = -1f;
            foreach (var (e, off) in new[] { (HouseOps.Entry, 1f), (1.2f, 0.9f), (0.9f, 0.9f) })
                if (e + size.y + off <= inside.height) { entry = e; break; }
            if (size.x > inside.width - 0.9f || entry < 0f) return null;
            var to = reverse ? new Vector2(inside.xMax - 0.02f - size.x, inside.yMax - entry - size.y) : new Vector2(inside.xMin + 0.02f, inside.yMin + entry);
            MoveTo(f, st, min, to);
            var foot = new Rect(to, size);
            // the part too low to walk under (2.0 m of head room under a flight 0.45 m deep), and where a door fits under it
            float rise = Mathf.Max(0.5f, PlanGeometry.StairsRise(probe, st));
            float low = Mathf.Min(foot.height, 2.45f / rise * foot.height), door = Mathf.Min(foot.height, HouseOps.UnderStairsHeadroom / rise * foot.height);
            var spine = L.plan.spine;
            var fl = new HouseFlight { level = level, area = L.areas.IndexOf(spine), stairs = st, foot = foot, railing = RailingSide.Right };
            fl.low = reverse ? new Rect(foot.x, foot.yMax - low, foot.width, low) : new Rect(foot.x, foot.y, foot.width, low);
            if (reverse) L.under.Add((level, spine.u1, float.NegativeInfinity, foot.yMax - door));
            else L.under.Add((level, spine.u0, foot.yMin + door, float.PositiveInfinity));
            return fl;
        }

        /// <summary>
        /// Stairs in a room: along its left end wall going back, or along its back wall going right, straight or turning back,
        /// whichever fits first. When none fits: null, or with <paramref name="force"/> the last one anyway.
        /// </summary>
        static HouseFlight RoomStairs(HouseLayout L, BuildingPlan probe, int level, int area, bool force)
        {
            var f = L.frame;
            var inside = HouseOps.Inside(L.areas[area], L.options.thickness);
            var options = new[] { (StairPreset.Straight, true), (StairPreset.Straight, false), (StairPreset.UShape, true), (StairPreset.UShape, false) };
            for (int oi = 0; oi < options.Length; oi++)
            {
                var (preset, up) = options[oi];
                // they climb towards the corner: the bottom step is out in the room, where it can be reached
                var st = NewStairs(probe, level, preset, up ? f.Plan(0f, -1f) - f.Plan(0f, 0f) : f.Plan(-1f, 0f) - f.Plan(0f, 0f));
                var (min, max) = Footprint(probe, f, st);
                Vector2 size = max - min;
                // straight ones climb to the wall: room on the top step for a person (0.3 m round) before it
                float gap = preset == StairPreset.Straight ? 0.4f : 0.02f;
                bool fits = up ? size.x + 0.4f <= inside.width && size.y + 0.9f + gap <= inside.height
                               : size.x + 0.9f + gap <= inside.width && size.y + 0.6f <= inside.height;
                if (!fits && oi < options.Length - 1) continue;
                if (!fits && !force) return null;
                // against the left end wall up to the front, or against the back wall up to the left end
                Vector2 to = up ? new Vector2(inside.xMin + 0.02f, inside.yMin + gap) : new Vector2(inside.xMin + gap, inside.yMax - 0.02f - size.y);
                MoveTo(f, st, min, to);
                var foot = new Rect(to, size);
                return new HouseFlight { level = level, area = area, stairs = st, foot = foot, low = foot, railing = RailingSide.Left };
            }
            return null;
        }

        /// <summary>The stairwells cut into a storey's floors (in the plan), as one rectangle in the front's plan (zero when none).</summary>
        internal static Rect Well(HouseLayout L, BuildingPlan p, PartId level)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            for (int i = 0; i < p.floors.Count; i++)
            {
                if (p.floors[i].level != level) continue;
                foreach (var well in PlanGeometry.Floor(p, i).wells)
                    foreach (var n in well)
                    {
                        var q = L.frame.Front(n.p);
                        min = Vector2.Min(min, q);
                        max = Vector2.Max(max, q);
                    }
            }
            return min.x > max.x ? Rect.zero : Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        /// <summary>
        /// Every storey's doors and windows, written into <paramref name="p"/> (its walls and stairs already there) as 2.43's
        /// house makes them: the front door clear of the stairs, the hall's pieces opening into one another, every room a door
        /// onto a hall or a room already reached (a narrower door, then an open doorway, never into a bedroom or the
        /// bathroom), and windows on the outer walls.
        /// </summary>
        public static void Openings(HouseLayout L, BuildingPlan p)
        {
            var o = L.options;
            float t = o.thickness;
            var plan = L.plan;
            var styles = HouseOps.Styles(o.theme);
            var areas = L.areas;
            for (int li = 0; li < L.storeys.Count; li++)
            {
                var storey = L.storeys[li];
                bool ground = li == 0;
                // the names as they were made for this storey
                for (int k = 0; k < areas.Count; k++) { areas[k].name = storey.rooms[k].name; areas[k].kind = storey.rooms[k].kind; }

                // where no door may go: round stairs starting here (and before their bottom step), round a stairwell arriving
                // here (a door in a wall beside a stairwell needs a person's width, 0.6 m, between the two: off its line, 0.7 m)
                var keepOut = new List<(Rect r, float off)>();
                foreach (var fl in L.flights)
                {
                    if (fl.level == li) keepOut.Add((HouseOps.Grow(fl.foot, 0.4f), 0.2f));
                    if (fl.level + 1 == li)
                    {
                        var well = Well(L, p, storey.level);
                        keepOut.Add(well.width > 0f ? (HouseOps.Grow(well, 0.1f), 0.6f + t * 0.5f) : (HouseOps.Grow(fl.foot, 0.4f), 0.2f));
                    }
                }
                bool Free(bool alongU, float along, float at, float half)
                {
                    // under a hall flight's high end: a door in the wall it leans on, with head room over it
                    if (!alongU && L.under.Exists(u => u.level == li && Mathf.Abs(at - u.at) < Eps && along - half >= u.lo && along + half <= u.hi))
                        return true;
                    foreach (var (r, off) in keepOut)
                        if (alongU ? along + half > r.xMin && along - half < r.xMax && at > r.yMin - off && at < r.yMax + off
                                   : along + half > r.yMin && along - half < r.yMax && at > r.xMin - off && at < r.xMax + off) return false;
                    return true;
                }
                HouseOpening Open(string style, bool alongU, float at, float pos, float width, bool door, bool doorway, int a, int b, bool outside)
                {
                    var h = new HouseOpening { level = li, alongU = alongU, at = at, pos = pos, style = style, width = width, door = door, doorway = doorway, a = a, b = b, outside = outside };
                    h.id = PlanHouseWriter.Opening(L, p, storey, h);
                    if (h.id.IsNone) return null;
                    storey.openings.Add(h);
                    return h;
                }
                // a door (or a doorway) on a shared side, as near its middle as the stairs let it be; null when none fits
                HouseOpening Door(string style, bool alongU, float at, float lo, float hi, float half, float width, bool doorway, int a, int b)
                {
                    float min = lo + t * 0.5f + half + 0.08f, max = hi - t * 0.5f - half - 0.08f, mid = HouseOps.Grid((lo + hi) * 0.5f);
                    if (max < min - Eps) return null;
                    for (float d = 0f; d <= (hi - lo) * 0.5f + 0.05f; d += 0.1f)
                        foreach (float s in new[] { mid + d, mid - d })
                        {
                            float pos = Mathf.Clamp(s, min, max);
                            if (!Free(alongU, pos, at, half)) continue;
                            var made = Open(style, alongU, at, pos, width, true, doorway, a, b, false);
                            if (made != null) return made;
                        }
                    return null;
                }

                // the front door (a window above it upstairs), clear of the stairs
                float doorU = plan.doorU;
                if (!Free(true, doorU, plan.frontV, 0.6f)) doorU = Mathf.Min(plan.main.u1 - 1f, keepOut.Max(k => k.r.xMax) + 0.6f);
                var front = Open(ground ? styles.door : styles.front, true, plan.frontV, doorU, 0f, ground, false, ground ? HouseOps.AreaAtIndex(areas, new Vector2(doorU, plan.frontV + t)) : -1, -1, true);
                if (ground) storey.entrance = front;

                // the hall's pieces open into one another
                foreach (var (a, c) in plan.links)
                    if (HouseOps.Shared(a, c, out bool au, out float at, out float lo, out float hi))
                    {
                        float clear = Mathf.Min(a.hall ? Mathf.Min(a.W, a.H) : 9f, Mathf.Min(c.W, c.H)) - t - 0.3f;
                        float w = Mathf.Clamp(clear, 0.8f, hi - lo - t - 0.4f);
                        Door("Open Doorway", au, at, lo, hi, w * 0.5f, w, true, areas.IndexOf(a), areas.IndexOf(c));
                    }

                // every room a way in, in this order: a door onto a hall, onto a room already reached, a narrower door, an
                // open doorway (not into a bedroom or the bathroom); never through a bedroom or the bathroom
                var reached = new HashSet<Area>(plan.halls);
                if (plan.halls.Count == 0) reached.Add(plan.rooms.OrderBy(a => Mathf.Abs(a.v0 - plan.frontV) < Eps && plan.doorU > a.u0 && plan.doorU < a.u1 ? 0 : 1).First());
                var doorWays = new (string style, float half, float width, float need, bool open)[] { (styles.inside, 0.45f, 0f, 1.2f, false), (styles.inside, 0.4f, 0.8f, 1.1f, false), ("Open Doorway", 0.45f, 0.9f, 1.2f, true) };
                for (bool more = true; more;)
                {
                    more = false;
                    foreach (var r in plan.rooms.Where(x => !reached.Contains(x)).ToList())
                        foreach (var dw in doorWays)
                        {
                            if (dw.open && HouseOps.Private(r)) continue;
                            HouseOpening made = null;
                            // (a bedroom's dressing room is a door off the bedroom)
                            foreach (var to in reached.Where(x => !HouseOps.Private(x) || x.kind == RoomKind.Ensuite && r.kind == RoomKind.Bedroom).OrderBy(HouseOps.PassOrder).ToList())
                            {
                                if (!HouseOps.Shared(r, to, out bool au, out float at, out float lo, out float hi) || hi - lo < dw.need) continue;
                                made = Door(dw.open ? "Open Doorway" : dw.style, au, at, lo, hi, dw.half, dw.width, dw.open, areas.IndexOf(r), areas.IndexOf(to));
                                if (made != null) break;
                            }
                            if (made == null) continue;
                            reached.Add(r);
                            more = true;
                            break;
                        }
                    // a room left that only a bedroom reached could lead to: that one becomes a study, which may be walked
                    // through (the plan changes, privacy does not); never the bathroom, never the last bedroom
                    if (!more && plan.rooms.Count(x => x.kind == RoomKind.Bedroom) > 1)
                        foreach (var q in reached.Where(x => x.kind == RoomKind.Bedroom).OrderByDescending(x => x.W * x.H).ToList())
                            if (plan.rooms.Any(r => !reached.Contains(r) && HouseOps.Shared(r, q, out _, out _, out float lo, out float hi) && hi - lo >= 1.1f))
                            {
                                Rename(L, p, li, q, "Study", RoomKind.Room);
                                more = true;
                                break;
                            }
                    // a bedroom only the bathroom leads to: that one becomes the bathroom, and the bathroom a study walked
                    // through to it (another bedroom is left)
                    if (!more && plan.rooms.Count(x => x.kind == RoomKind.Bedroom) > 1)
                        foreach (var q in reached.Where(x => x.kind == RoomKind.Bathroom).ToList())
                        {
                            var r = plan.rooms.FirstOrDefault(x => !reached.Contains(x) && x.kind == RoomKind.Bedroom && HouseOps.Shared(x, q, out _, out _, out float lo, out float hi) && hi - lo >= 1.1f);
                            if (r == null) continue;
                            Rename(L, p, li, r, "Bathroom", RoomKind.Bathroom);
                            Rename(L, p, li, q, "Study", RoomKind.Room);
                            more = true;
                            break;
                        }
                }

                // windows on the outer walls: more at the front, one or two on the other sides
                foreach (var a in areas)
                    foreach (var (alongU, at, lo, hi, isFront) in HouseOps.Outside(a, plan.poly))
                    {
                        if (a.hall && isFront) continue; // the front door is there
                        float len = hi - lo - t;
                        if (len < 1.4f) continue;
                        int n = isFront ? Mathf.Max(1, Mathf.FloorToInt(len / 2.4f)) : len >= 4.5f && !a.hall ? 2 : 1;
                        for (int k = 0; k < n; k++)
                        {
                            float s = lo + t * 0.5f + len * (k + 0.5f) / n;
                            if (isFront && Mathf.Abs(s - doorU) < 1.3f) continue;
                            if (Free(alongU, s, at, 0.6f)) Open(isFront ? styles.front : styles.window, alongU, at, s, 0f, false, false, areas.IndexOf(a), -1, true);
                        }
                    }
                for (int k = 0; k < areas.Count; k++) storey.rooms[k] = (areas[k].name, areas[k].kind);
            }
        }

        // a room named again on a storey (a study walked through, a bathroom moved): in the layout and in the plan
        static void Rename(HouseLayout L, BuildingPlan p, int li, Area a, string name, RoomKind kind)
        {
            a.name = name;
            a.kind = kind;
            int k = L.areas.IndexOf(a);
            var room = BuildingPlanOps.Room(p, L.storeys[li].roomIds[k]);
            if (room != null) room.name = name;
        }
    }
}
