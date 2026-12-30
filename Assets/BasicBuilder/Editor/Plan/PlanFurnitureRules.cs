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
