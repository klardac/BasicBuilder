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
                var c = Plan(d, new[] { a, b });
                float th = style != null ? style.thickness : thickness;
                // the walls' centre lines: half a thickness inside the corners clicked
                var box = new[] { Mathf.Min(c[0].x, c[1].x) + th * 0.5f, Mathf.Min(c[0].y, c[1].y) + th * 0.5f, Mathf.Max(c[0].x, c[1].x) - th * 0.5f, Mathf.Max(c[0].y, c[1].y) - th * 0.5f };
                return RoomOn(q, level, box, th, style, front, roof, "Room", out Refusal);
            });

        /// <summary>
        /// A room on a level of a plan by its walls' centre lines (<paramref name="box"/>: x0, z0, x1, z1): its sides along
        /// walls already there use them (M2.5/M2.5b), the rest are its own walls; a floor following it, a roof over it if
        /// asked for. None, and why in <paramref name="refusal"/>, when it cannot be made (the plan may then be half changed:
        /// call it inside an edit that is thrown away on failure).
        /// </summary>
        public static PartId RoomOn(BuildingPlan q, PartId level, float[] box, float th, WallStyle style, Material front, bool roof, string name, out string refusal, bool floor = true)
        {
                var segments = new List<Segment>();
                refusal = Share(q, level, th, box, segments);
                if (refusal != null) return PartId.None;
                if (box[2] - box[0] < th + 0.3f || box[3] - box[1] < th + 0.3f) { refusal = "The room is too small inside its walls."; return PartId.None; }
                var sides = new List<RoomSide>();
                if (!segments.Exists(x => x.shared != null))
                {
                    // no neighbour: one closed wall round it
                    var corner = new[] { new Vector2(box[0], box[1]), new Vector2(box[2], box[1]), new Vector2(box[2], box[3]), new Vector2(box[0], box[3]) };
                    var wall = BuildingPlanOps.AddWall(q, level, corner, true, th);
                    if (wall.IsNone) return wall;
                    var w = q.walls[Last(q.walls)];
                    Style(w, style, front);
                    for (int k = 0; k < 4; k++) sides.Add(new RoomSide { wall = wall, edge = w.corners[k].edge, left = true });
                }
                else
                {
                    // round the room from a shared piece: its own walls, one open wall for each run of pieces with no neighbour
                    int first = segments.FindIndex(x => x.shared != null);
                    var order = new List<Segment>();
                    for (int i = 0; i < segments.Count; i++) order.Add(segments[(first + i) % segments.Count]);
                    for (int i = 0; i < order.Count; i++)
                    {
                        if (order[i].shared is RoomSide shared) { sides.Add(shared); continue; }
                        int m = i;
                        while (m + 1 < order.Count && order[m + 1].shared == null) m++;
                        var pts = new List<Vector2> { order[i].from };
                        for (int j = i; j <= m; j++) pts.Add(order[j].to);
                        var wall = BuildingPlanOps.AddWall(q, level, pts, false, th);
                        if (wall.IsNone) return wall;
                        var w = q.walls[Last(q.walls)];
                        Style(w, style, front);
                        for (int j = 0; j < m - i + 1; j++) sides.Add(new RoomSide { wall = wall, edge = w.corners[j].edge, left = true });
                        i = m;
                    }
                }
                var room = BuildingPlanOps.AddRoom(q, level, sides, name);
                if (room.IsNone) return room;
                if (floor && BuildingPlanOps.AddFloorIn(q, room).IsNone) return PartId.None;
                if (roof && BuildingPlanOps.AddRoofOver(q, room).IsNone) return PartId.None;
                return room;
        }

        // where an edge's wall's centre line crosses the z axis (an edge along x) or the x axis (along z)
        static float CentreLine(PlanWall w, int e, bool alongX)
        {
            Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position, u = (b - a).normalized;
            var n = new Vector2(u.y, -u.x) * PlanOps.CenterOffset(w.alignment, w.thickness);
            return alongX ? a.y + n.y : a.x + n.x;
        }

        /// <summary>A piece of a room's side, walking round it: a face of a wall already there, or one to be built.</summary>
        struct Segment
        {
            public Vector2 from, to;
            public RoomSide? shared;
        }

        /// <summary>
        /// The pieces of a room's box (x0, z0, x1, z1; sides counter-clockwise from the one at z0), walking round it. A wall
        /// edge already there along a side (parallel, its wall touching or overlapping the side's wall) is shared: the side
        /// moves onto its centre line, and where the room runs only partly along it the wall is split at the room's corners
        /// (M2.5b: its ids, faces, materials and openings kept; the other rooms on it go along both parts), so the shared part
        /// is one wall. Null, or why the room cannot be made safely; then nothing was changed.
        /// </summary>
        static string Share(BuildingPlan q, PartId level, float th, float[] box, List<Segment> segments)
        {
            const float eps = 1e-3f;
            // side k: along x (k = 0, 2) or z (1, 3), at box[line[k]]
            int[] line = { 1, 2, 3, 0 };
            var hits = new List<(PlanWall w, int e, float at)>[4];
            for (int k = 0; k < 4; k++)
            {
                hits[k] = new List<(PlanWall, int, float)>();
                bool alongX = k % 2 == 0;
                float v = box[line[k]], lo = alongX ? box[0] : box[1], hi = alongX ? box[2] : box[3];
                foreach (var w in q.walls)
                {
                    if (w.level != level) continue;
                    for (int e = 0; e < w.EdgeCount; e++)
                    {
                        Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position, u = (b - a).normalized;
                        if (Mathf.Abs(alongX ? u.y : u.x) > eps) continue; // not parallel
                        float at = CentreLine(w, e, alongX);
                        if (Mathf.Abs(at - v) > (th + w.thickness) * 0.5f + 0.02f) continue;
                        float elo = Mathf.Min(alongX ? a.x : a.y, alongX ? b.x : b.y), ehi = Mathf.Max(alongX ? a.x : a.y, alongX ? b.x : b.y);
                        if (Mathf.Min(hi, ehi) - Mathf.Max(lo, elo) < 0.05f) continue; // end to end, not along
                        hits[k].Add((w, e, at));
                    }
                }
                if (hits[k].Count == 0) continue;
                float line0 = hits[k][0].at;
                if (hits[k].Exists(h => Mathf.Abs(h.at - line0) > 0.02f)) return "The walls along one side of this room are not in line, so it cannot share them. Draw it along one of them.";
                box[line[k]] = line0;
            }
            Vector2 centre = new Vector2((box[0] + box[2]) * 0.5f, (box[1] + box[3]) * 0.5f);
            // what is shared on each side, along it (lo..hi), and where walls already there are split
            var pieces = new List<(float s0, float s1, PlanWall w)>[4];
            var splits = new List<(PlanWall w, bool alongX, float at, float line)>();
            for (int k = 0; k < 4; k++)
            {
                pieces[k] = new List<(float, float, PlanWall)>();
                bool alongX = k % 2 == 0;
                float lo = alongX ? box[0] : box[1], hi = alongX ? box[2] : box[3];
                foreach (var (w, e, at) in hits[k])
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    float ea = alongX ? a.x : a.y, eb = alongX ? b.x : b.y, elo = Mathf.Min(ea, eb), ehi = Mathf.Max(ea, eb);
                    float s0 = Mathf.Max(lo, elo), s1 = Mathf.Min(hi, ehi);
                    if (s1 - s0 < 0.05f) continue;
                    if (pieces[k].Exists(x => Mathf.Min(x.s1, s1) - Mathf.Max(x.s0, s0) > eps)) return "Two walls already overlap along this room's side, so it cannot share them.";
                    pieces[k].Add((s0, s1, w));
                    foreach (float cut in new[] { s0, s1 })
                    {
                        if (cut < elo + eps || cut > ehi - eps) continue; // the room ends where the wall's edge does
                        if (cut - elo < 0.1f || ehi - cut < 0.1f) return "This room's corner is too close to the corner of the wall it shares. Draw it to that corner, or 10 cm or more away from it.";
                        var edgeId = w.corners[e].edge;
                        foreach (var o in q.openings)
                        {
                            if (o.wall != w.id || o.edge != edgeId) continue;
                            float mid = ea + Mathf.Sign(eb - ea) * o.along;
                            if (Mathf.Abs(cut - mid) < o.width * 0.5f + PlanOpeningRules.Gap)
                                return $"This room's corner would split the wall it shares through a {(o.kind == OpeningKind.Door ? "door" : o.kind == OpeningKind.Niche ? "niche" : "window")}. Move the room, or the opening, so its corner is clear of it.";
                        }
                        splits.Add((w, alongX, cut, at));
                    }
                }
                pieces[k].Sort((x, y) => x.s0.CompareTo(y.s0));
            }
            // now split them (nothing above changed the plan)
            foreach (var (w, alongX, cut, at) in splits)
            {
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    float ea = alongX ? a.x : a.y, eb = alongX ? b.x : b.y;
                    if (Mathf.Abs((alongX ? b.y - a.y : b.x - a.x)) > eps || Mathf.Abs(cut - ea) < eps || Mathf.Abs(cut - eb) < eps) continue;
                    if (Mathf.Min(ea, eb) > cut || Mathf.Max(ea, eb) < cut) continue;
                    if (Mathf.Abs(CentreLine(w, e, alongX) - at) > 0.02f) continue; // another of its edges, on another line
                    if (BuildingPlanOps.InsertCorner(q, w.id, w.corners[e].edge, Mathf.Abs(cut - ea)).IsNone) return "That would break the plan of the wall it shares.";
                    break;
                }
            }
            // the box's sides walking round it: shared pieces as the faces of those walls, the rest to be built
            var corner = new[] { new Vector2(box[0], box[1]), new Vector2(box[2], box[1]), new Vector2(box[2], box[3]), new Vector2(box[0], box[3]) };
            for (int k = 0; k < 4; k++)
            {
                bool alongX = k % 2 == 0, forward = k < 2; // sides 0 and 1 walk towards +x / +z, 2 and 3 back
                float v = box[line[k]];
                Vector2 P(float s) => alongX ? new Vector2(s, v) : new Vector2(v, s);
                var list = new List<Segment>();
                float lo = alongX ? box[0] : box[1], hi = alongX ? box[2] : box[3], from = lo;
                foreach (var (s0, s1, w) in pieces[k])
                {
                    if (s0 - from > eps) list.Add(new Segment { from = P(from), to = P(s0) });
                    // the edge of w along s0..s1 (after the splits)
                    int found = -1;
                    for (int e = 0; e < w.EdgeCount && found < 0; e++)
                    {
                        Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                        float ea = alongX ? a.x : a.y, eb = alongX ? b.x : b.y;
                        if (Mathf.Abs(alongX ? b.y - a.y : b.x - a.x) > eps || Mathf.Abs(CentreLine(w, e, alongX) - v) > 0.02f) continue;
                        if (Mathf.Abs(Mathf.Min(ea, eb) - s0) < 2e-3f && Mathf.Abs(Mathf.Max(ea, eb) - s1) < 2e-3f) found = e;
                    }
                    if (found < 0) return "The wall it shares could not be split there.";
                    Vector2 wa = w.corners[found].position, wb = w.corners[(found + 1) % w.corners.Count].position;
                    float cross = (wb.x - wa.x) * (centre.y - wa.y) - (wb.y - wa.y) * (centre.x - wa.x);
                    list.Add(new Segment { from = P(s0), to = P(s1), shared = new RoomSide { wall = w.id, edge = w.corners[found].edge, left = cross > 0f } });
                    from = s1;
                }
                if (hi - from > eps) list.Add(new Segment { from = P(from), to = P(hi) });
                if (!forward)
                {
                    list.Reverse();
                    for (int i = 0; i < list.Count; i++) { var g = list[i]; (g.from, g.to) = (g.to, g.from); list[i] = g; }
                }
                // the corners snap exactly onto the box's (its sides moved onto the walls they share)
                if (list.Count > 0)
                {
                    var g0 = list[0]; g0.from = corner[k]; list[0] = g0;
                    var gn = list[list.Count - 1]; gn.to = corner[(k + 1) % 4]; list[list.Count - 1] = gn;
                }
                segments.AddRange(list);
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
            w.style = style; // M7.9e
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
