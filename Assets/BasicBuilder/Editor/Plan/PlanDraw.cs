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

        // the room drawn by two opposite corners, as the 2.x tool makes it: its walls' outer faces on the corners, a floor
        // following the room, a roof over it if asked for
        public static PartId Room(DrawTarget t, Vector3 a, Vector3 b, float thickness, WallStyle style, Material front, bool roof) =>
            Write(t, "Draw Room", (a + b) * 0.5f, (q, d, level) =>
            {
                var c = Plan(d, new[] { a, b });
                float th = style != null ? style.thickness : thickness;
                float width = Mathf.Abs(c[1].x - c[0].x) - 2f * th, depth = Mathf.Abs(c[1].y - c[0].y) - 2f * th;
                var room = BuildingPlanOps.CreateRoom(q, level, (c[0] + c[1]) * 0.5f, width, depth, th);
                if (room.IsNone) return room;
                Style(q.walls[Last(q.walls)], style, front);
                if (BuildingPlanOps.AddFloorIn(q, room).IsNone) return PartId.None;
                if (roof && BuildingPlanOps.AddRoofOver(q, room).IsNone) return PartId.None;
                return room;
            });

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
