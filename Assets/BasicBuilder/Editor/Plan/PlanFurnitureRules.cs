using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M9.7d: furniture against rooms and walls: what is outside its room, the nearest wall face, adding to a room.</summary>
    internal static class PlanFurnitureRules
    {
        /// <summary>A piece of furniture in a room with its footprint (partly) outside the room's inner outline.</summary>
        internal static bool OutsideItsRoom(BuildingPlan p, PlanFurniture f)
        {
            var room = f.room.IsNone ? null : p.rooms.Find(r => r.id == f.room);
            if (room == null) return false;
            var outline = Outline(p, room);
            if (outline.Count < 3) return false;
            foreach (var q in Footprint(p, f)) if (!Inside(outline, q)) return true;
            return false;
        }

        /// <summary>The corners of its footprint on the plan (a prefab's: a 0.5 m square).</summary>
        internal static IEnumerable<Vector2> Footprint(BuildingPlan p, PlanFurniture f)
        {
            BuildingPlanOps.FurniturePlace(p, f, out var at, out float yaw);
            var half = f.source == FurnitureSource.Generated ? new Vector2(f.model.size.x, f.model.size.z) * 0.5f : Vector2.one * 0.25f * f.scale;
            var turn = Quaternion.Euler(0f, yaw, 0f);
            for (int k = 0; k < 4; k++)
            {
                var c = turn * new Vector3((k & 1) == 0 ? -half.x : half.x, 0f, (k & 2) == 0 ? -half.y : half.y);
                yield return at + new Vector2(c.x, c.z) * 0.98f; // a touch inside: flush against a wall is in
            }
        }

        static List<Vector2> Outline(BuildingPlan p, PlanRoom room)
        {
            var l = new List<Vector2>();
            foreach (var q in PlanGeometry.RoomOutline(p, room)) l.Add(q.position);
            return l;
        }

        static bool Inside(List<Vector2> poly, Vector2 q)
        {
            bool c = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].y > q.y) != (poly[j].y > q.y) && q.x < (poly[j].x - poly[i].x) * (q.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }

        /// <summary>The wall face of a level nearest a plan point: its wall, edge, side and the distance along the edge.</summary>
        internal static bool NearestFace(BuildingPlan p, PartId level, Vector2 at, out PartId wall, out PartId edge, out bool left, out float along)
        {
            wall = edge = PartId.None; left = false; along = 0f;
            float best = float.MaxValue;
            foreach (var w in p.walls)
            {
                if (w.level != level) continue;
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    float len = Vector2.Distance(a, b);
                    if (len < 1e-6f) continue;
                    var dir = (b - a) / len;
                    float t = Mathf.Clamp(Vector2.Dot(at - a, dir), 0f, len);
                    var near = a + dir * t;
                    float dist = Vector2.Distance(at, near);
                    if (dist >= best) continue;
                    best = dist; wall = w.id; edge = w.corners[e].edge; along = t;
                    left = Vector2.Dot(at - near, new Vector2(dir.y, -dir.x)) < 0f;
                }
            }
            return !wall.IsNone;
        }

        // ------------------------------------------------------------------ M9.8: tools

        /// <summary>How near a wall face a piece dragged on the floor gets its back put against it, turned to face out (metres).</summary>
        internal static float SnapDistance = 0.3f;

        /// <summary>
        /// A generated piece on the floor near a wall face: its back against the face, facing out; true if it was. It stays
        /// anchored to the floor (its plan place and turn set).
        /// </summary>
        internal static bool Snap(BuildingPlan p, PlanFurniture f, Vector2 to)
        {
            if (f.anchor != FurnitureAnchor.Floor || f.source != FurnitureSource.Generated || f.model == null || SnapDistance <= 0f) return false;
            if (!NearestFace(p, f.level, to, out var wall, out var edge, out bool left, out float along)) return false;
            var probe = new PlanFurniture { anchor = FurnitureAnchor.Wall, wall = wall, edge = edge, left = left, along = along, model = f.model };
            if (!BuildingPlanOps.FurniturePlace(p, probe, out var at, out float yaw) || Vector2.Distance(at, to) > SnapDistance) return false;
            f.position = at;
            f.rotation = Mathf.Repeat(yaw + 180f, 360f) - 180f;
            return true;
        }

        static PlanFurniture Copy(PlanFurniture f) => JsonUtility.FromJson<PlanFurniture>(JsonUtility.ToJson(f));

        // beside a piece: its width and 0.1 m along its right
        static Vector2 Beside(BuildingPlan p, PlanFurniture f, out float yaw)
        {
            BuildingPlanOps.FurniturePlace(p, f, out var at, out yaw);
            float w = (f.model != null && f.source == FurnitureSource.Generated ? f.model.size.x : 0.5f * f.scale) + 0.1f;
            var right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            return at + new Vector2(right.x, right.z) * w;
        }

        /// <summary>
        /// A copy of a piece beside it (<paramref name="mirrored"/>: its left and right swapped), on the floor where it lands,
        /// turned as it is; one Undo step; selected. Its id (None: refused).
        /// </summary>
        internal static PartId Duplicate(BuildingData d, PartId id, bool mirrored = false)
        {
            var made = PartId.None;
            PlanEdits.Edit(d, mirrored ? "Mirror Furniture" : "Duplicate Furniture", p =>
            {
                var f = BuildingPlanOps.Furniture(p, id);
                if (f == null) return false;
                var c = Copy(f);
                c.id = PartId.New();
                if (!AlongItsWall(p, c))
                {
                    c.position = Beside(p, f, out float yaw);
                    c.rotation = yaw;
                    if (c.anchor == FurnitureAnchor.Wall) { c.anchor = FurnitureAnchor.Floor; c.wall = c.edge = PartId.None; } // its height kept (a wall cabinet stays up)
                }
                if (mirrored && c.model != null) c.model.mirrored = !c.model.mirrored;
                p.furniture.Add(c);
                made = c.id;
                return true;
            });
            if (!made.IsNone) DirectEdit.SelectId(d, made);
            return made;
        }

        // M9.9: a copy of a piece on a wall stays on it: its width and 0.1 m further along the edge, or back, where it fits
        static bool AlongItsWall(BuildingPlan p, PlanFurniture c)
        {
            if (c.anchor != FurnitureAnchor.Wall || !(BuildingPlanOps.Wall(p, c.wall) is PlanWall w)) return false;
            int e = BuildingPlanOps.EdgeStart(w, c.edge);
            if (e < 0) return false;
            float len = BuildingPlanOps.EdgeLength(w, e);
            float width = c.source == FurnitureSource.Generated && c.model != null ? c.model.size.x : 0.5f * c.scale, step = width + 0.1f;
            foreach (float along in new[] { c.along + step, c.along - step })
                if (along >= width * 0.5f - 1e-4f && along <= len - width * 0.5f + 1e-4f) { c.along = along; BuildingPlanOps.FurniturePlace(p, c, out c.position, out _); return true; }
            return false;
        }

        /// <summary>A piece's left and right swapped where it stands; one Undo step.</summary>
        internal static bool MirrorInPlace(BuildingData d, PartId id) =>
            PlanEdits.Edit(d, "Mirror Furniture", p => BuildingPlanOps.Furniture(p, id) is PlanFurniture f && f.model != null && (f.model.mirrored = !f.model.mirrored) | true);

        /// <summary>A generated model of its usual size at a plan point of a level (in the room there, if any); one Undo step; selected.</summary>
        internal static PartId AddAt(BuildingData d, PartId level, Vector2 at, FurnitureType type)
        {
            var id = PartId.None;
            PlanEdits.Edit(d, "Add Furniture", p =>
            {
                id = BuildingPlanOps.AddFurniture(p, level, at, new PlanFurnitureModel { type = type, size = FurnitureMesher.DefaultSize(type), seed = Random.Range(0, 10000) }, FurnitureAnchor.Floor, FurnitureMesher.MountHeight(type));
                if (id.IsNone) return false;
                var f = BuildingPlanOps.Furniture(p, id);
                var room = p.rooms.Find(r => r.level == level && Inside(Outline(p, r), at));
                if (room != null)
                {
                    f.room = room.id;
                    var floor = p.floors.Find(x => x.source == OutlineSource.FollowRoom && x.follow == room.id);
                    if (floor != null) f.floor = floor.id;
                }
                Snap(p, f, at);
                return true;
            });
            if (!id.IsNone) DirectEdit.SelectId(d, id);
            return id;
        }

        /// <summary>The Add Furniture menu's items (by category) under <paramref name="prefix"/>, each calling <paramref name="add"/>.</summary>
        internal static void Menu(UnityEditor.GenericMenu menu, string prefix, System.Action<FurnitureType> add)
        {
            foreach (FurnitureType t in System.Enum.GetValues(typeof(FurnitureType)))
            {
                var type = t;
                menu.AddItem(new GUIContent(prefix + FurnitureMesher.Categories[FurnitureMesher.Category(t)] + "/" + UnityEditor.ObjectNames.NicifyVariableName(t.ToString())), false, () => add(type));
            }
        }

        /// <summary>A generated model of its usual size at the room's middle, on its floor, in the room; one Undo step; selected.</summary>
        internal static PartId AddToRoom(BuildingData d, PartId room, FurnitureType type)
        {
            var id = PartId.None;
            PlanEdits.Edit(d, "Add Furniture", p =>
            {
                var r = p.rooms.Find(x => x.id == room);
                if (r == null) return false;
                var outline = Outline(p, r);
                var mid = Vector2.zero;
                foreach (var q in outline) mid += q;
                if (outline.Count > 0) mid /= outline.Count;
                id = BuildingPlanOps.AddFurniture(p, r.level, mid, new PlanFurnitureModel { type = type, size = FurnitureMesher.DefaultSize(type), seed = Random.Range(0, 10000) }, FurnitureAnchor.Floor, FurnitureMesher.MountHeight(type));
                if (id.IsNone) return false;
                var f = BuildingPlanOps.Furniture(p, id);
                f.room = room;
                var floor = p.floors.Find(x => x.source == OutlineSource.FollowRoom && x.follow == room);
                if (floor != null) f.floor = floor.id;
                return true;
            });
            if (!id.IsNone) DirectEdit.SelectId(d, id);
            return id;
        }
    }
}
