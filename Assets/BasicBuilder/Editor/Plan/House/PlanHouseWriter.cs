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
