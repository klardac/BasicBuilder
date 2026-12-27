using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Writes a worked-out house into a new <see cref="BuildingPlan"/> (M5.1-M5.4), never a scene: a level per storey with
    /// one closed outer wall, every hall and room drawn on it so that rooms side by side share one wall (M2.5b: no wall on
    /// top of another), a floor following each room (stairwells come from the stairs, M4.2), the stairs with their railing,
    /// one roof over the top storey's outer wall, and (called by the solver) the doors and windows. The plan is the
    /// user's from then on: nothing is kept that would rebuild it.
    /// </summary>
    internal static class PlanHouseWriter
    {
        /// <summary>A plan with the house's levels only: to measure stairs against before anything is written.</summary>
        public static BuildingPlan Levels(HouseOptions o)
        {
            var p = BuildingPlanOps.New(o.levelHeight, o.slab);
            for (int i = 1; i < o.floors; i++) BuildingPlanOps.AddLevel(p, i, i * o.levelHeight, o.levelHeight, o.slab);
            p.theme = o.theme;
            return p;
        }

        /// <summary>The house's walls, rooms, floors, stairs and roof in a new plan; null (and why) when a room could not be drawn.</summary>
        public static BuildingPlan Structure(HouseLayout L, out string problem)
        {
            problem = null;
            var o = L.options;
            var p = Levels(o);
            float t = o.thickness;
            var outer = L.plan.poly.ConvertAll(q => L.Plan(q.x, q.y));
            for (int li = 0; li < L.storeys.Count; li++)
            {
                var s = L.storeys[li];
                s.level = p.levels[li].id;
                s.outer = BuildingPlanOps.AddWall(p, s.level, outer, true, t);
                if (s.outer.IsNone) { problem = "The outer walls could not be made."; return null; }
                s.roomIds.Clear();
                for (int k = 0; k < L.areas.Count; k++)
                {
                    var id = PlanDraw.RoomOn(p, s.level, L.Box(L.areas[k]), t, null, null, false, s.rooms[k].name, out string why);
                    if (id.IsNone) { problem = $"{s.rooms[k].name} on storey {li + 1}: {why}"; return null; }
                    s.roomIds.Add(id);
                }
            }
            foreach (var fl in L.flights)
            {
                var st = fl.stairs;
                st.level = p.levels[fl.level].id;
                st.toLevel = p.levels[fl.level + 1].id;
                fl.id = BuildingPlanOps.AddStairs(p, st.level, st.position, st.rotation);
                var made = BuildingPlanOps.Stairs(p, fl.id);
                made.modules = new List<StairModule>(st.modules);
                made.style = st.style;
                made.toLevel = st.toLevel;
                fl.stairs = made;
                BuildingPlanOps.AddRailing(p, st.level, null, false, fl.id, fl.railing);
            }
            foreach (var fl in L.flights) StairwellRailing(L, p, fl);
            var top = L.storeys[L.storeys.Count - 1];
            var roof = BuildingPlanOps.AddRoofOn(p, top.outer, o.roof);
            if (!roof.IsNone)
            {
                var r = BuildingPlanOps.Roof(p, roof);
                r.pitch = o.roofPitch;
                r.overhang = 0.4f;
                r.gutters = r.ridgeTiles = true;
            }
            return p;
        }

        /// <summary>
        /// A railing round the stairwell the stairs cut into the floor above (derived from them, M4.2), as 2.43's house has:
        /// on its sides away from the walls and the one the stairs arrive at, with a way off at the top beside the stairs.
        /// </summary>
        static void StairwellRailing(HouseLayout L, BuildingPlan p, HouseFlight fl)
        {
            var f = L.frame;
            var above = L.storeys[fl.level + 1].level;
            var well = HouseLayoutSolver.Well(L, p, above);
            if (well.width <= 0f) return;
            Vector2 min = well.min - Vector2.one * 0.05f, max = well.max + Vector2.one * 0.05f;
            var c = new[] { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) };
            // sides: 0 front, 1 right, 2 back, 3 left; leave out the one on a wall and the one the stairs arrive at
            var lay = StairMesher.Plan(PlanGeometry.Stairs(p, fl.stairs));
            var origin = PlanGeometry.StairsOrigin(p, fl.stairs);
            var turn = PlanGeometry.StairsTurn(fl.stairs);
            Vector2 Front(Vector3 local) { var w = origin + turn * local; return f.Front(new Vector2(w.x, w.z)); }
            Vector2 e = Front(lay.endDir) - Front(Vector3.zero);
            int arrive = Mathf.Abs(e.x) > Mathf.Abs(e.y) ? e.x > 0f ? 1 : 3 : e.y > 0f ? 2 : 0;
            var inside = HouseOps.Inside(L.areas[fl.area], L.options.thickness);
            float reach = L.options.thickness + 0.1f;
            bool OnWall(int i)
            {
                Vector2 a = c[i], b = c[(i + 1) % 4], mid = (a + b) * 0.5f;
                bool alongU = Mathf.Abs(a.y - b.y) < 1e-4f;
                return alongU ? Mathf.Abs(mid.y - inside.yMin) < reach || Mathf.Abs(mid.y - inside.yMax) < reach
                              : Mathf.Abs(mid.x - inside.xMin) < reach || Mathf.Abs(mid.x - inside.xMax) < reach;
            }
            // where the next stairs up climb across a side (stacked in the hall), that part is theirs: the railing stops 5 cm
            // either side of them and goes on beyond (M5.7b)
            List<(Vector2 a, Vector2 b)> Pieces(int i)
            {
                Vector2 a = c[i], b = c[(i + 1) % 4];
                bool alongU = Mathf.Abs(a.y - b.y) < 1e-4f;
                float lo = alongU ? Mathf.Min(a.x, b.x) : Mathf.Min(a.y, b.y), hi = alongU ? Mathf.Max(a.x, b.x) : Mathf.Max(a.y, b.y), at = alongU ? a.y : a.x;
                var cuts = new List<(float lo, float hi)>();
                foreach (var o in L.flights)
                {
                    if (o.level != fl.level + 1) continue;
                    var r = HouseOps.Grow(o.foot, 0.05f);
                    bool crosses = alongU ? at > r.yMin && at < r.yMax : at > r.xMin && at < r.xMax;
                    if (crosses) cuts.Add(alongU ? (r.xMin, r.xMax) : (r.yMin, r.yMax));
                }
                var keep = new List<(float, float)> { (lo, hi) };
                foreach (var (c0, c1) in cuts)
                {
                    var next = new List<(float, float)>();
                    foreach (var (k0, k1) in keep)
                    {
                        if (c1 <= k0 || c0 >= k1) { next.Add((k0, k1)); continue; }
                        if (c0 - k0 > 0.1f) next.Add((k0, c0));
                        if (k1 - c1 > 0.1f) next.Add((c1, k1));
                    }
                    keep = next;
                }
                // in the side's own direction, from a to b
                bool forward = alongU ? b.x > a.x : b.y > a.y;
                var pieces = keep.ConvertAll(k => alongU ? (new Vector2(k.Item1, at), new Vector2(k.Item2, at)) : (new Vector2(at, k.Item1), new Vector2(at, k.Item2)));
                if (!forward) { pieces = pieces.ConvertAll(q => (q.Item2, q.Item1)); pieces.Reverse(); }
                return pieces;
            }
            var runs = new List<List<Vector2>>();
            for (int i = 0; i < 4; i++)
            {
                if (i == arrive || OnWall(i)) continue;
                foreach (var (a, b) in Pieces(i))
                {
                    if (runs.Count > 0 && runs[runs.Count - 1][runs[runs.Count - 1].Count - 1] == a) runs[runs.Count - 1].Add(b);
                    else runs.Add(new List<Vector2> { a, b });
                }
            }
            if (runs.Count > 1 && runs[runs.Count - 1][runs[runs.Count - 1].Count - 1] == runs[0][0]) { runs[runs.Count - 1].AddRange(runs[0].GetRange(1, runs[0].Count - 1)); runs.RemoveAt(0); }
            // the stairs arrive at a wall: leave a way off at the top, beside them
            foreach (var run in runs)
                foreach (int k in new[] { 0, run.Count - 1 })
                    if (run[k] == c[arrive] || run[k] == c[(arrive + 1) % 4])
                    {
                        Vector2 next = run[k == 0 ? 1 : run.Count - 2];
                        run[k] = Vector2.MoveTowards(run[k], next, Mathf.Min(1f, (next - run[k]).magnitude * 0.6f));
                    }
            foreach (var run in runs) BuildingPlanOps.AddRailing(p, above, run.ConvertAll(q => f.Plan(q.x, q.y)), false);
        }

        /// <summary>
        /// A door or window on the wall edge through its point, of its style (from the library; else a plain one), filled as
        /// the house's doors are to be; None, and nothing added, when no single edge holds it or it does not fit there.
        /// </summary>
        public static PartId Opening(HouseLayout L, BuildingPlan p, HouseStorey storey, HouseOpening h)
        {
            var o = L.options;
            var at = L.Plan(h.Point.x, h.Point.y);
            Vector2 along = (L.Plan(h.alongU ? 1f : 0f, h.alongU ? 0f : 1f) - L.Plan(0f, 0f)).normalized;
            var style = h.doorway ? null : Library.Style(h.style, HouseOps.LibraryFolder);
            bool door = h.door;
            float width = h.width > 0f ? h.width : style != null ? style.width : door ? 0.9f : 1.2f;
            float height = style != null ? style.height : door ? 2.1f : 1.4f;
            float bottom = door ? 0f : style != null ? style.sillHeight : 0.9f;
            foreach (var w in p.walls)
            {
                if (w.level != storey.level) continue;
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    float len = Vector2.Distance(a, b);
                    if (len < 1e-4f) continue;
                    Vector2 u = (b - a) / len;
                    if (Mathf.Abs(Mathf.Abs(Vector2.Dot(u, along)) - 1f) > 1e-3f) continue;
                    var rel = at - a;
                    float s = Vector2.Dot(rel, u);
                    if (Mathf.Abs(rel.x * u.y - rel.y * u.x) > 0.03f || s <= 0f || s >= len) continue;
                    var id = BuildingPlanOps.AddOpening(p, w.id, w.corners[e].edge, s, width, height, bottom, door ? OpeningKind.Door : OpeningKind.Window);
                    int i = p.openings.Count - 1;
                    var po = p.openings[i];
                    if (style != null) po = PlanOpeningPlace.From(style, po);
                    if (door) Doors(o, ref po, h.doorway);
                    // on the outer wall it faces out (its front face); inside, the side it was put on
                    p.openings[i] = po;
                    if (PlanOpeningRules.Clash(p, po, i) != null) { p.openings.RemoveAt(i); return PartId.None; }
                    return id;
                }
            }
            return PartId.None;
        }

        // a door as the house's doors are to be (M5.3): an open doorway is a passage, the others as asked for
        static void Doors(HouseOptions o, ref PlanOpening po, bool doorway)
        {
            if (doorway || o.doors == HouseDoors.Passage) { po.fill = OpeningFill.None; return; }
            if (o.doors == HouseDoors.Prefab && o.doorPrefab != null) { po.fill = OpeningFill.Prefab; po.prefab = o.doorPrefab; return; }
            if (po.fill != OpeningFill.Generated)
            {
                po.fill = OpeningFill.Generated;
                po.model = PlanOpeningModel.For(OpeningKind.Door);
                po.model.handle = true;
            }
            po.model.doorMode = o.doors == HouseDoors.Interactive ? DoorMode.Interactive : DoorMode.Static;
            po.model.blockPassage = o.doors == HouseDoors.Static && o.blockPassage;
        }
    }
}
