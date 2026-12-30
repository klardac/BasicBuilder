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

        /// <summary>
        /// M10.5a: where a new piece of this size (M10.5b: else turned a quarter) goes in a room: inside it, clear of its walls, the stairs and the
        /// floor's holes (stair openings) on its level and the furniture there; the free place nearest the room's middle (none
        /// free: the middle, as before).
        /// </summary>
        internal static bool FreeSpot(BuildingPlan p, PlanRoom r, Vector2 size, out Vector2 at, out bool turned)
        {
            var outline = Outline(p, r);
            var mid = Vector2.zero;
            foreach (var q in outline) mid += q;
            at = mid;
            turned = false;
            if (outline.Count == 0) return false;
            mid /= outline.Count;
            var blocks = new List<Rect>();
            Rect Around(IEnumerable<Vector2> pts)
            {
                Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
                foreach (var q in pts) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            }
            foreach (var f in p.furniture) if (f.level == r.level) blocks.Add(Around(Footprint(p, f)));
            foreach (var st in p.stairs)
            {
                if (st.level != r.level) continue;
                if (st.kind == StairsKind.Spiral) { float rad = st.spiral.outerRadius; blocks.Add(new Rect(st.position.x - rad, st.position.y - rad, rad * 2f, rad * 2f)); continue; }
                var lay = StairMesher.Plan(PlanGeometry.Stairs(p, st));
                var origin = PlanGeometry.StairsOrigin(p, st);
                var turn = PlanGeometry.StairsTurn(st);
                var pts = new List<Vector2>();
                foreach (var pl in lay.modules)
                    foreach (float along in new[] { 0f, pl.length })
                        foreach (float across in new[] { pl.acrossMin, pl.acrossMax })
                        {
                            var w = origin + turn * pl.Point(along, across, 0f);
                            pts.Add(new Vector2(w.x, w.z));
                        }
                if (pts.Count > 0) blocks.Add(Around(pts));
            }
            foreach (var fl in p.floors)
                if (fl.level == r.level)
                    foreach (var h in fl.holes) if (h.corners.Count > 0) blocks.Add(Around(h.corners.ConvertAll(c => c.position)));
            var walls = new List<(Vector2 a, Vector2 b, float clear)>();
            foreach (var w in p.walls)
            {
                if (w.level != r.level) continue;
                for (int k = 0; k < w.EdgeCount; k++) walls.Add((w.corners[k].position, w.corners[(k + 1) % w.corners.Count].position, w.thickness * 0.5f + 0.02f));
            }
            var half = size * 0.5f;
            bool Free(Vector2 c)
            {
                var box = new Rect(c - half, size);
                foreach (var q in new[] { new Vector2(box.xMin, box.yMin), new Vector2(box.xMax, box.yMin), new Vector2(box.xMin, box.yMax), new Vector2(box.xMax, box.yMax) })
                    if (!Inside(outline, q)) return false;
                foreach (var b in blocks) if (box.Overlaps(b)) return false;
                foreach (var (a, b, clear) in walls)
                {
                    // the wall's segment against the box grown by half the wall
                    var grown = new Rect(box.x - clear, box.y - clear, box.width + clear * 2f, box.height + clear * 2f);
                    float len = Vector2.Distance(a, b);
                    int n = Mathf.Max(1, Mathf.CeilToInt(len / 0.05f));
                    for (int i = 0; i <= n; i++) if (grown.Contains(Vector2.Lerp(a, b, i / (float)n))) return false;
                }
                return true;
            }
            Vector2 lo = outline[0], hi = outline[0];
            foreach (var q in outline) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            bool Search(out Vector2 spot)
            {
                spot = mid;
                if (Free(mid)) return true;
                const float step = 0.1f;
                bool found = false;
                float bestD = float.MaxValue;
                for (float x = lo.x + half.x; x <= hi.x - half.x + 1e-4f; x += step)
                    for (float y = lo.y + half.y; y <= hi.y - half.y + 1e-4f; y += step)
                    {
                        var c = new Vector2(x, y);
                        float dd = (c - mid).sqrMagnitude;
                        if (dd < bestD && Free(c)) { spot = c; bestD = dd; found = true; }
                    }
                return found;
            }
            if (Search(out at)) return true;
            // M10.5b: turned a quarter (a sofa along a hall); never the middle when nothing is free (it put pieces into each other)
            if (Mathf.Approximately(size.x, size.y)) return false;
            size = new Vector2(size.y, size.x);
            half = size * 0.5f;
            turned = true;
            return Search(out at);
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
        internal static PartId AddAt(BuildingData d, PartId level, Vector2 at, FurnitureType type, int style = 0)
        {
            var id = PartId.None;
            PlanEdits.Edit(d, "Add Furniture", p =>
            {
                id = BuildingPlanOps.AddFurniture(p, level, at, new PlanFurnitureModel { type = type, size = FurnitureMesher.DefaultSize(type), style = style, seed = Random.Range(0, 10000) }, FurnitureAnchor.Floor, FurnitureMesher.MountHeight(type));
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

        /// <summary>M10.5b: why the last <see cref="AddToRoom"/> added nothing (null when it did).</summary>
        internal static string NoPlace;

        /// <summary>
        /// A generated model of its usual size on the room's floor, the free place nearest its middle (clear of the walls, the
        /// stairs, the floor's holes and the other furniture); one Undo step; selected. None, with <see cref="NoPlace"/>, when no
        /// place is free (M10.5b: the caller has it placed by hand).
        /// </summary>
        internal static PartId AddToRoom(BuildingData d, PartId room, FurnitureType type, int style = 0)
        {
            var id = PartId.None;
            NoPlace = null;
            PlanEdits.Edit(d, "Add Furniture", p =>
            {
                var r = p.rooms.Find(x => x.id == room);
                if (r == null) return false;
                var size = FurnitureMesher.DefaultSize(type);
                if (!FreeSpot(p, r, new Vector2(size.x, size.z), out var at, out bool turned)) // M10.5a: not on the others, the stairs or a wall
                {
                    NoPlace = $"No free place for the {UnityEditor.ObjectNames.NicifyVariableName(type.ToString())} in this room: walls, stairs or other furniture are in the way. Click a floor to place it.";
                    return false;
                }
                id = BuildingPlanOps.AddFurniture(p, r.level, at, new PlanFurnitureModel { type = type, size = size, style = style, seed = Random.Range(0, 10000) }, FurnitureAnchor.Floor, FurnitureMesher.MountHeight(type));
                if (id.IsNone) return false;
                var f = BuildingPlanOps.Furniture(p, id);
                f.room = room;
                if (turned) f.rotation = 90f;
                var floor = p.floors.Find(x => x.source == OutlineSource.FollowRoom && x.follow == room);
                if (floor != null) f.floor = floor.id;
                return true;
            });
            if (!id.IsNone) DirectEdit.SelectId(d, id);
            return id;
        }
    }
}
