using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The shared drawing tools' way into a 3.0 building (M2): a finished drawing goes straight into the BuildingPlan, as one
    /// Undo step, with no 2.x objects on the way. Nothing is written while drawing (the tool's preview is lines and labels
    /// only), so Esc leaves nothing behind. With no 3.0 building to draw in, the first drawing makes a new one.
    /// </summary>
    internal static class PlanDraw
    {
        /// <summary>Adds a part to a plan: (plan, building, level) to the part made, or None to refuse it.</summary>
        public delegate PartId Add(BuildingPlan plan, BuildingData building, PartId level);

        /// <summary>
        /// Writes a drawing into <paramref name="t"/>'s building (a new 3.0 building at <paramref name="origin"/> if it has none),
        /// one Undo step named <paramref name="label"/>, and selects the part made. None when the plan refused it: then
        /// nothing changed (and no building was made).
        /// </summary>
        public static PartId Write(DrawTarget t, string label, Vector3 origin, Add add)
        {
            Refusal = null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var made = PartId.None;
            var d = t.data;
            if (d == null)
            {
                var go = new GameObject("Basic Builder 3 • Building");
                go.transform.position = origin;
                StageUtility.PlaceGameObjectInCurrentStage(go);
                d = go.AddComponent<BuildingData>();
                var p = d.Plan;
                made = add(p, d, p.levels[0].id);
                if (made.IsNone || !BuildingPlanOps.Validate(p)) { Object.DestroyImmediate(go); return PartId.None; }
                d.Changed();
                BuildingIds.Claim(d);
                Undo.RegisterCreatedObjectUndo(go, label);
            }
            else if (!PlanEdits.Edit(d, label, q => !(made = add(q, d, t.level)).IsNone)) return PartId.None;
            PlanMeshes.Build(d);
            Undo.SetCurrentGroupName(label);
            Undo.CollapseUndoOperations(group);
            DirectEdit.SelectId(d, made);
            return made;
        }

        /// <summary>World points in a building's plan (its x and z).</summary>
        public static List<Vector2> Plan(BuildingData d, IList<Vector3> world)
        {
            var r = new List<Vector2>(world.Count);
            foreach (var w in world) { var l = d.transform.InverseTransformPoint(w); r.Add(new Vector2(l.x, l.z)); }
            return r;
        }

        /// <summary>The index of a part in its list (after an Add the new part is the last).</summary>
        public static int Last<T>(List<T> list) => list.Count - 1;

        /// <summary>Why the last drawing was refused (for the tool's notice), or null.</summary>
        public static string Refusal;

        // the room drawn by two opposite corners, as the 2.x tool makes it: its walls' outer faces on the corners, a floor
        // following the room, a roof over it if asked for. A side along a wall already there (another room's) uses that wall's
        // face instead of a second wall on top of it (M2.5): the room's own walls stop at it.
        public static PartId Room(DrawTarget t, Vector3 a, Vector3 b, float thickness, WallStyle style, Material front, bool roof) =>
            Write(t, "Draw Room", (a + b) * 0.5f, (q, d, level) =>
            {
                Refusal = null;
                var c = Plan(d, new[] { a, b });
                float th = style != null ? style.thickness : thickness;
                // the walls' centre lines: half a thickness inside the corners clicked
                var box = new[] { Mathf.Min(c[0].x, c[1].x) + th * 0.5f, Mathf.Min(c[0].y, c[1].y) + th * 0.5f, Mathf.Max(c[0].x, c[1].x) - th * 0.5f, Mathf.Max(c[0].y, c[1].y) - th * 0.5f };
                var shared = new RoomSide?[4];
                Refusal = Share(q, level, th, box, shared);
                if (Refusal != null) return PartId.None;
                if (box[2] - box[0] < th + 0.3f || box[3] - box[1] < th + 0.3f) { Refusal = "The room is too small inside its walls."; return PartId.None; }
                var corner = new[] { new Vector2(box[0], box[1]), new Vector2(box[2], box[1]), new Vector2(box[2], box[3]), new Vector2(box[0], box[3]) };
                var sides = new RoomSide[4];
                if (System.Array.TrueForAll(shared, x => x == null))
                {
                    // no neighbour: one closed wall round it
                    var wall = BuildingPlanOps.AddWall(q, level, corner, true, th);
                    if (wall.IsNone) return wall;
                    var w = q.walls[Last(q.walls)];
                    Style(w, style, front);
                    for (int k = 0; k < 4; k++) sides[k] = new RoomSide { wall = wall, edge = w.corners[k].edge, left = true };
                }
                else
                {
                    // its own walls: one open wall for each run of sides with no neighbour, from wall to wall
                    for (int k = 0; k < 4; k++) if (shared[k] is RoomSide x) sides[k] = x;
                    int first = System.Array.FindIndex(shared, x => x != null);
                    for (int i = 1; i <= 4; i++)
                    {
                        int k = (first + i) % 4;
                        if (shared[k] != null) continue;
                        int m = k;
                        while (shared[(m + 1) % 4] == null) m = (m + 1) % 4;
                        int count = (m - k + 4) % 4 + 1;
                        var pts = new List<Vector2>();
                        for (int j = 0; j <= count; j++) pts.Add(corner[(k + j) % 4]);
                        var wall = BuildingPlanOps.AddWall(q, level, pts, false, th);
                        if (wall.IsNone) return wall;
                        var w = q.walls[Last(q.walls)];
                        Style(w, style, front);
                        for (int j = 0; j < count; j++) sides[(k + j) % 4] = new RoomSide { wall = wall, edge = w.corners[j].edge, left = true };
                        i += count - 1;
                    }
                }
                var room = BuildingPlanOps.AddRoom(q, level, sides);
                if (room.IsNone) return room;
                if (BuildingPlanOps.AddFloorIn(q, room).IsNone) return PartId.None;
                if (roof && BuildingPlanOps.AddRoofOver(q, room).IsNone) return PartId.None;
                return room;
            });

        /// <summary>
        /// For each side of a room's box (x0, z0, x1, z1; sides counter-clockwise from the one at z0), a wall edge already there
        /// along it: parallel, its wall touching or overlapping the side's wall. The side moves onto that wall's centre line, and
        /// the room uses its face. Null, or why the room cannot be made safely (a side only partly along a wall).
        /// </summary>
        static string Share(BuildingPlan q, PartId level, float th, float[] box, RoomSide?[] shared)
        {
            const float eps = 1e-3f;
            // side k: along x (k = 0, 2) or z (1, 3), at box[line[k]]
            int[] line = { 1, 2, 3, 0 };
            var hit = new (PlanWall w, int e, float at, float lo, float hi)?[4];
            for (int k = 0; k < 4; k++)
            {
                bool alongX = k % 2 == 0;
                float v = box[line[k]], lo = alongX ? box[0] : box[1], hi = alongX ? box[2] : box[3], best = float.MaxValue;
                foreach (var w in q.walls)
                {
                    if (w.level != level) continue;
                    for (int e = 0; e < w.EdgeCount; e++)
                    {
                        Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position, u = (b - a).normalized;
                        if (Mathf.Abs(alongX ? u.y : u.x) > eps) continue; // not parallel
                        var n = new Vector2(u.y, -u.x) * PlanOps.CenterOffset(w.alignment, w.thickness);
                        float at = alongX ? a.y + n.y : a.x + n.x; // its wall's centre line
                        float dist = Mathf.Abs(at - v);
                        if (dist > (th + w.thickness) * 0.5f + 0.02f || dist >= best) continue;
                        float elo = Mathf.Min(alongX ? a.x : a.y, alongX ? b.x : b.y), ehi = Mathf.Max(alongX ? a.x : a.y, alongX ? b.x : b.y);
                        if (Mathf.Min(hi, ehi) - Mathf.Max(lo, elo) < 0.05f) continue; // end to end, not along
                        best = dist;
                        hit[k] = (w, e, at, elo, ehi);
                    }
                }
            }
            for (int k = 0; k < 4; k++) if (hit[k] is var h && h != null) box[line[k]] = h.Value.at;
            Vector2 centre = new Vector2((box[0] + box[2]) * 0.5f, (box[1] + box[3]) * 0.5f);
            for (int k = 0; k < 4; k++)
            {
                if (!(hit[k] is var h) || h == null) continue;
                bool alongX = k % 2 == 0;
                float lo = alongX ? box[0] : box[1], hi = alongX ? box[2] : box[3];
                if (h.Value.lo > lo + eps || h.Value.hi < hi - eps)
                    return "This room runs only partly along a wall already there. Draw it to that wall's ends, or away from it, so no wall is made on top of another.";
                var w = h.Value.w;
                Vector2 a = w.corners[h.Value.e].position, b = w.corners[(h.Value.e + 1) % w.corners.Count].position;
                float cross = (b.x - a.x) * (centre.y - a.y) - (b.y - a.y) * (centre.x - a.x);
                shared[k] = new RoomSide { wall = w.id, edge = w.corners[h.Value.e].edge, left = cross > 0f };
            }
            return null;
        }

        // a floor drawn by its corners, as the 2.x tool makes it: turning the plan's way (counter-clockwise), the tool's material
        // on top
        public static PartId Floor(DrawTarget t, IList<Vector3> world, Material top) =>
            Write(t, "Draw Floor", world[0], (q, d, level) =>
            {
                var pts = Plan(d, world);
                float area = 0f;
                for (int i = 0; i < pts.Count; i++) area += pts[i].x * pts[(i + 1) % pts.Count].y - pts[(i + 1) % pts.Count].x * pts[i].y;
                if (area < 0f) pts.Reverse();
                var id = BuildingPlanOps.AddFloor(q, level, pts);
                if (!id.IsNone && top != null) q.floors[Last(q.floors)].topMaterial = top;
                return id;
            });

        /// <summary>
        /// The Roof button on a 3.0 building, as on 2.x: on the selected closed wall or room a roof following it (the one already
        /// there is selected instead of a second), else a 6 x 4 m roof of its own round <paramref name="centre"/>. Edited after
        /// with its corners and edges in the Scene view and in the inspector.
        /// </summary>
        /// <summary>
        /// Stairs drawn by two points (M4.1): their foot's middle at <paramref name="foot"/>, going up towards
        /// <paramref name="towards"/>, up to the next level (they follow its height), with a railing on their right. One Undo step.
        /// </summary>
        public static PartId Stairs(DrawTarget t, Vector3 foot, Vector3 towards, StairPreset preset)
        {
            return Write(t, "Draw Stairs", foot, (q, b, level) =>
            {
                var ab = Plan(b, new[] { foot, towards });
                var dir = ab[1] - ab[0];
                if (dir.sqrMagnitude < 1e-6f) { Refusal = "Click where the stairs go up to, away from their foot."; return PartId.None; }
                float rotation = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                var id = BuildingPlanOps.AddStairs(q, level, ab[0], rotation);
                if (id.IsNone) return id;
                var st = BuildingPlanOps.Stairs(q, id);
                st.modules = StairOps.Modules(preset);
                return BuildingPlanOps.AddRailing(q, level, null, false, id).IsNone ? PartId.None : id;
            });
        }

        /// <summary>A railing along the clicked points on the level's floor (M4.3), one Undo step.</summary>
        public static PartId Railing(DrawTarget t, IList<Vector3> world, bool closed)
        {
            return Write(t, "Draw Railing", world[0], (q, b, level) => BuildingPlanOps.AddRailing(q, level, Plan(b, world), closed && world.Count >= 3));
        }

        public static PartId Roof(DrawTarget t, Vector3 centre)
        {
            var d = t.data;
            var sel = BuilderSelection.Current;
            if (d != null && sel.Data == d)
            {
                var p = d.Plan;
                var wall = PartId.None;
                var room = PartId.None;
                if (sel.PartKind == PartKind.Wall && BuildingPlanOps.Wall(p, sel.PartId) is PlanWall w && w.closed) wall = w.id;
                else if (sel.PartKind == PartKind.Room) room = sel.PartId;
                var there = p.roofs.Find(r => (!wall.IsNone && r.source == OutlineSource.FollowWall && r.follow == wall)
                                           || (!room.IsNone && r.source == OutlineSource.FollowRoom && r.follow == room));
                if (there != null) { DirectEdit.SelectId(d, there.id); return there.id; }
                if (!wall.IsNone) return Write(t, "Add Roof", centre, (q, _, __) => BuildingPlanOps.AddRoofOn(q, wall));
                if (!room.IsNone) return Write(t, "Add Roof", centre, (q, _, __) => BuildingPlanOps.AddRoofOver(q, room));
            }
            return Write(t, "Add Roof", centre, (q, b, level) =>
            {
                var c = Plan(b, new[] { centre })[0];
                return BuildingPlanOps.AddRoof(q, level, new[] { c + new Vector2(-3f, -2f), c + new Vector2(3f, -2f), c + new Vector2(3f, 2f), c + new Vector2(-3f, 2f) });
            });
        }

        static void Style(PlanWall w, WallStyle style, Material front)
        {
            if (style == null) { if (front != null) w.frontMaterial = front; return; }
            w.alignment = style.alignment;
            w.autoHeight = style.autoHeight;
            w.height = style.height;
            w.frontMaterial = style.frontMaterial;
            w.backMaterial = style.backMaterial;
            w.edgeMaterial = style.edgeMaterial;
            w.jambMaterial = style.jambMaterial;
        }

        // the walls drawn, as the 2.x tool makes them: a style's or the tool's thickness and materials
        public static PartId Wall(DrawTarget t, IList<Vector3> world, bool closed, float thickness, WallStyle style, Material front, bool floorUnder) =>
            Write(t, "Draw Wall", world[0], (q, d, level) =>
            {
                var id = BuildingPlanOps.AddWall(q, level, Plan(d, world), closed, style != null ? style.thickness : thickness);
                if (id.IsNone) return id;
                Style(q.walls[Last(q.walls)], style, front);
                if (closed && floorUnder && BuildingPlanOps.AddFloorUnder(q, id).IsNone) return PartId.None;
                return id;
            });
    }
}
