using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Checks and edits of a <see cref="BuildingPlan"/>, with no GameObject, Undo or mesh: the editor wraps them in one Undo step.
    /// An edit that cannot keep every opening on its wall changes nothing and returns false.
    /// </summary>
    public static class BuildingPlanOps
    {
        /// <summary>A plan with a new building id and a ground floor.</summary>
        public static BuildingPlan New(float levelHeight = 3f, float slab = 0.2f)
        {
            var p = new BuildingPlan { building = PartId.New() };
            AddLevel(p, 0, 0f, levelHeight, slab);
            return p;
        }

        /// <summary>Brings an older plan up to <see cref="BuildingPlan.Current"/>. False (and the plan untouched) for a newer or unknown version.</summary>
        public static bool Upgrade(BuildingPlan p)
        {
            if (p == null || p.schema < 1 || p.schema > BuildingPlan.Current) return false;
            // one step per version, oldest first; each keeps every id
            if (p.schema == 1) { p.floors ??= new List<PlanFloor>(); p.schema = 2; } // 2: floors and rooms (the lists were not there)
            p.floors ??= new List<PlanFloor>();
            p.rooms ??= new List<PlanRoom>();
            p.roofs ??= new List<PlanRoof>();
            foreach (var w in p.walls) if (w != null) w.zones ??= new List<MaterialZone>(); // A3.2: not in older schema 2 plans
            return true;
        }

        /// <summary>True when the plan can be read and edited; else the problems found.</summary>
        public static bool Validate(BuildingPlan p, List<string> problems = null)
        {
            int before = problems?.Count ?? 0;
            bool ok = true;
            void Bad(string why) { ok = false; problems?.Add(why); }
            if (p == null) { Bad("no plan"); return false; }
            if (p.schema < 1 || p.schema > BuildingPlan.Current) { Bad("schema " + p.schema + " is not 1.." + BuildingPlan.Current); return false; }
            if (p.building.IsNone) Bad("the building has no id");
            if (p.levels == null || p.walls == null || p.openings == null) { Bad("a part list is missing"); return false; }

            var seen = new HashSet<PartId>();
            void Id(PartId id, string what) { if (id.IsNone) Bad(what + " has no id"); else if (!seen.Add(id)) Bad(what + " " + id + " uses an id already taken"); }
            seen.Add(p.building);
            var levels = new HashSet<PartId>();
            foreach (var l in p.levels) { Id(l.id, "level"); levels.Add(l.id); if (!(l.height > 0f) || !Finite(l.elevation) || !(l.slab >= 0f)) Bad("level " + l.id + " has a bad size"); }
            var edges = new Dictionary<PartId, PartId>(); // edge -> wall
            foreach (var w in p.walls)
            {
                if (w == null || w.corners == null) { Bad("a wall is missing"); continue; }
                Id(w.id, "wall");
                if (!levels.Contains(w.level)) Bad("wall " + w.id + " is on no level");
                if (w.corners.Count < (w.closed ? 3 : 2)) Bad("wall " + w.id + " has too few corners");
                if (!(w.thickness > 0f) || !(w.height > 0f) || !Finite(w.baseOffset)) Bad("wall " + w.id + " has a bad size");
                if (!(w.wainscotHeight > 0f) || w.zones == null) Bad("wall " + w.id + " has a bad lower part or zone list");
                else foreach (var z in w.zones) if (!Finite(z.from) || !Finite(z.to) || !(z.height >= 0f)) Bad("a zone of wall " + w.id + " is not a number");
                for (int i = 0; i < w.corners.Count; i++)
                {
                    var c = w.corners[i];
                    Id(c.id, "corner");
                    if (!Finite(c.position.x) || !Finite(c.position.y) || !(c.radius >= 0f)) Bad("corner " + c.id + " is not a number");
                    if (i < w.EdgeCount) { Id(c.edge, "edge"); edges[c.edge] = w.id; }
                    else if (!c.edge.IsNone) Bad("the open end of wall " + w.id + " has an edge");
                }
            }
            foreach (var o in p.openings)
            {
                Id(o.id, "opening");
                if (!edges.TryGetValue(o.edge, out var wall) || wall != o.wall) Bad("opening " + o.id + " is on no edge of its wall");
                if (!Finite(o.along) || !(o.width > 0f) || !(o.height > 0f) || !(o.bottom >= 0f)) Bad("opening " + o.id + " has a bad size");
                if (!(o.trimWidth >= 0f) || !(o.trimDepth >= 0f) || !(o.sillDepth >= 0f) || !(o.sillOverhang >= 0f) || !(o.sillThickness >= 0f)) Bad("opening " + o.id + " has a bad trim or sill");
            }
            if (p.floors == null || p.rooms == null || p.roofs == null) { Bad("the floor, room or roof list is missing"); return false; }
            var rooms = new HashSet<PartId>();
            foreach (var r in p.rooms)
            {
                if (r == null || r.sides == null) { Bad("a room is missing"); continue; }
                Id(r.id, "room");
                rooms.Add(r.id);
                if (!levels.Contains(r.level)) Bad("room " + r.id + " is on no level");
                if (r.sides.Count < 3) Bad("room " + r.id + " has too few sides");
                foreach (var s in r.sides) if (!edges.TryGetValue(s.edge, out var sw) || sw != s.wall) Bad("a side of room " + r.id + " is on no edge of its wall");
            }
            void Loop(List<PlanCorner> cs, string what, PartId owner, bool needed)
            {
                if (cs == null) { Bad(what + " " + owner + " has no corner list"); return; }
                if (cs.Count == 0 && !needed) return;
                if (cs.Count < 3) Bad(what + " " + owner + " has too few corners");
                foreach (var c in cs)
                {
                    Id(c.id, what + " corner"); Id(c.edge, what + " edge");
                    if (!Finite(c.position.x) || !Finite(c.position.y) || !(c.radius >= 0f)) Bad(what + " corner " + c.id + " is not a number");
                }
            }
            foreach (var f in p.floors)
            {
                if (f == null) { Bad("a floor is missing"); continue; }
                Id(f.id, "floor");
                if (!levels.Contains(f.level)) Bad("floor " + f.id + " is on no level");
                if (!(f.thickness > 0f) || !Finite(f.topOffset)) Bad("floor " + f.id + " has a bad size");
                switch (f.source)
                {
                    case OutlineSource.Independent: Loop(f.corners, "floor", f.id, true); break;
                    case OutlineSource.FollowWall:
                        var w = Wall(p, f.follow);
                        if (w == null || !w.closed || w.corners.Count < 3) Bad("floor " + f.id + " follows no closed wall");
                        Loop(f.corners, "floor", f.id, false);
                        break;
                    case OutlineSource.FollowRoom:
                        if (!rooms.Contains(f.follow)) Bad("floor " + f.id + " follows no room");
                        Loop(f.corners, "floor", f.id, false);
                        break;
                    default: Bad("floor " + f.id + " follows a kind of part this version does not have"); break;
                }
                if (f.holes == null) { Bad("floor " + f.id + " has no hole list"); continue; }
                foreach (var h in f.holes) { if (h == null) { Bad("a hole is missing"); continue; } Id(h.id, "hole"); Loop(h.corners, "hole", h.id, true); }
            }
            foreach (var r in p.roofs)
            {
                if (r == null) { Bad("a roof is missing"); continue; }
                Id(r.id, "roof");
                if (!levels.Contains(r.level)) Bad("roof " + r.id + " is on no level");
                if (!(r.thickness > 0f) || !(r.pitch >= 5f && r.pitch <= 70f) || !(r.overhang >= 0f) || !(r.gableThickness > 0f) || !Finite(r.raise) || !(r.parapet >= 0f && r.parapet < 100f)) Bad("roof " + r.id + " has a bad size");
                switch (r.source)
                {
                    case OutlineSource.Independent: Loop(r.corners, "roof", r.id, true); break;
                    case OutlineSource.FollowWall:
                        var w = Wall(p, r.follow);
                        if (w == null || !w.closed || w.corners.Count < 3) Bad("roof " + r.id + " follows no closed wall");
                        Loop(r.corners, "roof", r.id, false);
                        break;
                    case OutlineSource.FollowRoom:
                        if (!rooms.Contains(r.follow)) Bad("roof " + r.id + " follows no room");
                        Loop(r.corners, "roof", r.id, false);
                        break;
                    default: Bad("roof " + r.id + " follows a kind of part this version does not have"); break;
                }
            }
            return ok && (problems == null || problems.Count == before);
        }

        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        public static PartId AddLevel(BuildingPlan p, int index, float elevation, float height = 3f, float slab = 0.2f)
        {
            var l = new PlanLevel { id = PartId.New(), index = index, elevation = elevation, height = height, slab = slab };
            p.levels.Add(l);
            return l.id;
        }

        public static PartId AddWall(BuildingPlan p, PartId level, IList<Vector2> points, bool closed, float thickness = 0.2f)
        {
            if (points == null || points.Count < (closed ? 3 : 2) || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            var w = new PlanWall { id = PartId.New(), level = level, closed = closed, thickness = thickness };
            for (int i = 0; i < points.Count; i++)
                w.corners.Add(new PlanCorner { id = PartId.New(), position = points[i], edge = closed || i < points.Count - 1 ? PartId.New() : PartId.None });
            p.walls.Add(w);
            return w.id;
        }

        public static PlanWall Wall(BuildingPlan p, PartId id) => p.walls.Find(w => w.id == id);

        /// <summary>The index of the corner an edge leaves from, or -1.</summary>
        public static int EdgeStart(PlanWall w, PartId edge)
        {
            if (edge.IsNone) return -1;
            for (int i = 0; i < w.EdgeCount; i++) if (w.corners[i].edge == edge) return i;
            return -1;
        }

        static Vector2 Pos(PlanWall w, int i) => w.corners[(i % w.corners.Count + w.corners.Count) % w.corners.Count].position;

        public static float EdgeLength(PlanWall w, int start) => Vector2.Distance(Pos(w, start), Pos(w, start + 1));

        /// <summary>The plan point of an opening's middle.</summary>
        public static Vector2 OpeningPoint(PlanWall w, PlanOpening o)
        {
            int i = EdgeStart(w, o.edge);
            Vector2 a = Pos(w, i), b = Pos(w, i + 1);
            float len = Vector2.Distance(a, b);
            return len < 1e-6f ? a : a + (b - a) * (o.along / len);
        }

        public static PartId AddOpening(BuildingPlan p, PartId wall, PartId edge, float along, float width, float height, float bottom = 0f, OpeningKind kind = OpeningKind.Window)
        {
            var w = Wall(p, wall);
            if (w == null || EdgeStart(w, edge) < 0) return PartId.None;
            var o = new PlanOpening
            {
                id = PartId.New(), wall = wall, edge = edge, along = along, width = width, height = height, bottom = kind == OpeningKind.Door ? 0f : bottom, kind = kind,
                // 2.43's trim and sill sizes, ready for when they are turned on
                trimWidth = 0.08f, trimDepth = 0.03f, sillDepth = 0.03f, sillOverhang = 0.04f, sillThickness = 0.05f,
            };
            p.openings.Add(o);
            return o.id;
        }

        public static bool RemoveOpening(BuildingPlan p, PartId id) => p.openings.RemoveAll(o => o.id == id) > 0;

        // ------------------------------------------------------------------ floors

        static List<PlanCorner> Corners(IList<Vector2> points)
        {
            var r = new List<PlanCorner>(points.Count);
            foreach (var q in points) r.Add(new PlanCorner { id = PartId.New(), position = q, edge = PartId.New() });
            return r;
        }

        /// <summary>A floor with corners of its own.</summary>
        public static PartId AddFloor(BuildingPlan p, PartId level, IList<Vector2> points)
        {
            if (points == null || points.Count < 3 || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            var f = new PlanFloor { id = PartId.New(), level = level, source = OutlineSource.Independent, corners = Corners(points) };
            p.floors.Add(f);
            return f.id;
        }

        /// <summary>A floor under a closed wall, reaching its outer face and moving with it.</summary>
        public static PartId AddFloorUnder(BuildingPlan p, PartId wall)
        {
            var w = Wall(p, wall);
            if (w == null || !w.closed || w.corners.Count < 3) return PartId.None;
            var f = new PlanFloor { id = PartId.New(), level = w.level, source = OutlineSource.FollowWall, follow = wall };
            p.floors.Add(f);
            return f.id;
        }

        public static PlanFloor Floor(BuildingPlan p, PartId id) => p.floors.Find(f => f.id == id);

        public static PartId AddHole(BuildingPlan p, PartId floor, IList<Vector2> points)
        {
            var f = Floor(p, floor);
            if (f == null || points == null || points.Count < 3) return PartId.None;
            var h = new PlanHole { id = PartId.New(), corners = Corners(points) };
            f.holes.Add(h);
            return h.id;
        }

        public static bool RemoveHole(BuildingPlan p, PartId hole)
        {
            foreach (var f in p.floors) if (f.holes.RemoveAll(h => h.id == hole) > 0) return true;
            return false;
        }

        public static bool RemoveFloor(BuildingPlan p, PartId id) => p.floors.RemoveAll(f => f.id == id) > 0;

        /// <summary>
        /// Gives a floor that follows something the outline it has now (<paramref name="outline"/>, as the editor makes it), as
        /// corners of its own: it looks the same and no longer moves with what it followed.
        /// </summary>
        public static bool Unlink(BuildingPlan p, PartId floor, IList<Vector2> outline)
        {
            var f = Floor(p, floor);
            if (f == null || f.source == OutlineSource.Independent || outline == null || outline.Count < 3) return false;
            f.corners = Corners(outline);
            f.source = OutlineSource.Independent;
            f.follow = PartId.None;
            return true;
        }

        // ------------------------------------------------------------------ rooms

        public static PlanRoom Room(BuildingPlan p, PartId id) => p.rooms.Find(r => r.id == id);

        /// <summary>A room round the given wall faces (in order round it).</summary>
        public static PartId AddRoom(BuildingPlan p, PartId level, IList<RoomSide> sides, string name = "Room")
        {
            if (sides == null || sides.Count < 3 || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            foreach (var s in sides) { var w = Wall(p, s.wall); if (w == null || EdgeStart(w, s.edge) < 0) return PartId.None; }
            var r = new PlanRoom { id = PartId.New(), level = level, name = name, sides = new List<RoomSide>(sides) };
            p.rooms.Add(r);
            return r.id;
        }

        /// <summary>A room inside a closed wall: every edge, on the inside.</summary>
        public static PartId AddRoomIn(BuildingPlan p, PartId wall, string name = "Room")
        {
            var w = Wall(p, wall);
            if (w == null || !w.closed || w.corners.Count < 3) return PartId.None;
            float area = 0f;
            for (int i = 0; i < w.corners.Count; i++) { Vector2 a = w.corners[i].position, b = Pos(w, i + 1); area += a.x * b.y - b.x * a.y; }
            var sides = new List<RoomSide>(w.corners.Count);
            foreach (var c in w.corners) sides.Add(new RoomSide { wall = wall, edge = c.edge, left = area > 0f }); // anticlockwise: inside is on the left
            return AddRoom(p, w.level, sides, name);
        }

        /// <summary>
        /// The room box of 2.43 as a tool: a closed wall whose inner faces are <paramref name="width"/> x <paramref name="depth"/>
        /// round <paramref name="centre"/>, and a room inside it. The wall is an ordinary wall afterwards, edited freely.
        /// </summary>
        public static PartId CreateRoom(BuildingPlan p, PartId level, Vector2 centre, float width, float depth, float thickness = 0.2f, string name = "Room")
        {
            if (!(width > 0f) || !(depth > 0f) || !(thickness > 0f)) return PartId.None;
            float x = width * 0.5f + thickness * 0.5f, z = depth * 0.5f + thickness * 0.5f;
            var wall = AddWall(p, level, new[] { centre + new Vector2(-x, -z), centre + new Vector2(x, -z), centre + new Vector2(x, z), centre + new Vector2(-x, z) }, true, thickness);
            return wall.IsNone ? PartId.None : AddRoomIn(p, wall, name);
        }

        public static bool RemoveRoom(BuildingPlan p, PartId id) => p.rooms.RemoveAll(r => r.id == id) > 0;

        /// <summary>The rooms with a side on a wall.</summary>
        public static void RoomsUsing(BuildingPlan p, PartId wall, List<PartId> into)
        {
            foreach (var r in p.rooms) if (r.sides.Exists(s => s.wall == wall)) into.Add(r.id);
        }

        /// <summary>A floor following a room's boundary.</summary>
        public static PartId AddFloorIn(BuildingPlan p, PartId room)
        {
            var r = Room(p, room);
            if (r == null) return PartId.None;
            var f = new PlanFloor { id = PartId.New(), level = r.level, source = OutlineSource.FollowRoom, follow = room };
            p.floors.Add(f);
            return f.id;
        }

        /// <summary>The floors and roofs that follow a part (a wall, a room).</summary>
        public static void Followers(BuildingPlan p, PartId part, List<PartId> into)
        {
            foreach (var f in p.floors) if (f.source != OutlineSource.Independent && f.follow == part) into.Add(f.id);
            foreach (var r in p.roofs) if (r.source != OutlineSource.Independent && r.follow == part) into.Add(r.id);
        }

        // ------------------------------------------------------------------ roofs

        public static PlanRoof Roof(BuildingPlan p, PartId id) => p.roofs.Find(r => r.id == id);

        /// <summary>A roof over corners of its own, at the top of its level.</summary>
        public static PartId AddRoof(BuildingPlan p, PartId level, IList<Vector2> points, RoofType type = RoofType.Gable)
        {
            if (points == null || points.Count < 3 || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            var r = new PlanRoof { id = PartId.New(), level = level, source = OutlineSource.Independent, corners = Corners(points), type = type };
            p.roofs.Add(r);
            return r.id;
        }

        /// <summary>A roof on a closed wall, to its outer face, following it.</summary>
        public static PartId AddRoofOn(BuildingPlan p, PartId wall, RoofType type = RoofType.Gable)
        {
            var w = Wall(p, wall);
            if (w == null || !w.closed || w.corners.Count < 3) return PartId.None;
            var r = new PlanRoof { id = PartId.New(), level = w.level, source = OutlineSource.FollowWall, follow = wall, type = type };
            p.roofs.Add(r);
            return r.id;
        }

        /// <summary>A roof over a room, to its walls' outer faces, following them.</summary>
        public static PartId AddRoofOver(BuildingPlan p, PartId room, RoofType type = RoofType.Gable)
        {
            var rm = Room(p, room);
            if (rm == null) return PartId.None;
            var r = new PlanRoof { id = PartId.New(), level = rm.level, source = OutlineSource.FollowRoom, follow = room, type = type };
            p.roofs.Add(r);
            return r.id;
        }

        public static bool RemoveRoof(BuildingPlan p, PartId id) => p.roofs.RemoveAll(r => r.id == id) > 0;

        /// <summary>A roof that follows something gets its outline now as corners of its own (and its walls' thickness for its gables).</summary>
        public static bool UnlinkRoof(BuildingPlan p, PartId roof, IList<Vector2> outline, float gableThickness)
        {
            var r = Roof(p, roof);
            if (r == null || r.source == OutlineSource.Independent || outline == null || outline.Count < 3) return false;
            r.corners = Corners(outline);
            r.gableThickness = Mathf.Max(0.02f, gableThickness);
            r.source = OutlineSource.Independent;
            r.follow = PartId.None;
            return true;
        }

        /// <summary>Deletes a wall and the openings on it (named in <paramref name="removed"/>).</summary>
        public static bool RemoveWall(BuildingPlan p, PartId id, List<PartId> removed = null)
        {
            int i = p.walls.FindIndex(w => w.id == id);
            if (i < 0) return false;
            foreach (var o in p.openings) if (o.wall == id) removed?.Add(o.id);
            p.openings.RemoveAll(o => o.wall == id);
            p.walls.RemoveAt(i);
            return true;
        }

        /// <summary>Moves a corner. The openings on its two edges stay where they are (at the nearest place on the moved edge).</summary>
        public static bool MoveCorner(BuildingPlan p, PartId wall, PartId corner, Vector2 to)
        {
            int wi = -1, ci = -1;
            for (int k = 0; k < p.walls.Count && wi < 0; k++) if (p.walls[k].id == wall) wi = k;
            if (wi >= 0) for (int k = 0; k < p.walls[wi].corners.Count && ci < 0; k++) if (p.walls[wi].corners[k].id == corner) ci = k;
            return ci >= 0 && MoveCornerAt(p, wi, ci, to);
        }

        /// <summary><see cref="MoveCorner"/> by place in the lists, with nothing allocated (the drag path).</summary>
        public static bool MoveCornerAt(BuildingPlan p, int wallIndex, int cornerIndex, Vector2 to)
        {
            if (float.IsNaN(to.x) || float.IsNaN(to.y) || float.IsInfinity(to.x) || float.IsInfinity(to.y)) return false;
            var w = p.walls[wallIndex];
            int n = w.corners.Count;
            int before = w.closed || cornerIndex > 0 ? (cornerIndex - 1 + n) % n : -1;    // the edge that ends here
            int after = cornerIndex < w.EdgeCount ? cornerIndex : -1;                      // the edge that starts here
            Vector2 from = w.corners[cornerIndex].position;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.wall != w.id) continue;
                int e = before >= 0 && o.edge == w.corners[before].edge ? before : after >= 0 && o.edge == w.corners[after].edge ? after : -1;
                if (e < 0) continue;
                Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % n].position;
                Vector2 a2 = e == cornerIndex ? to : a, b2 = (e + 1) % n == cornerIndex ? to : b;
                float len = Vector2.Distance(a, b), len2 = Vector2.Distance(a2, b2);
                if (len < 1e-6f || len2 < 1e-6f) continue;
                Vector2 at = a + (b - a) * (o.along / len);
                o.along = Vector2.Dot(at - a2, (b2 - a2) / len2);
                p.openings[q] = o;
            }
            var c = w.corners[cornerIndex]; c.position = to; w.corners[cornerIndex] = c;
            return true;
        }

        /// <summary>
        /// Whether every opening on the wall fits on its edge (<paramref name="margin"/> clear of both ends) and under the wall's
        /// top, and no edge is shorter than <paramref name="minEdge"/>. Openings that do not are added to <paramref name="misfits"/> (indices).
        /// </summary>
        public static bool Fits(BuildingPlan p, int wallIndex, float wallHeight, List<int> misfits = null, float margin = 0.05f, float minEdge = 0.1f)
        {
            var w = p.walls[wallIndex];
            bool ok = true;
            for (int e = 0; e < w.EdgeCount; e++) if (EdgeLength(w, e) < minEdge) ok = false;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.wall != w.id) continue;
                int e = EdgeStart(w, o.edge);
                float len = e < 0 ? 0f : EdgeLength(w, e);
                bool fits = e >= 0 && o.along - o.width * 0.5f >= margin - 1e-4f && o.along + o.width * 0.5f <= len - margin + 1e-4f
                    && o.bottom + o.height <= wallHeight - 0.02f + 1e-4f;
                if (fits) continue;
                ok = false;
                misfits?.Add(q);
            }
            return ok;
        }

        /// <summary>
        /// Splits an edge with a new corner <paramref name="at"/> metres from its start. The first part keeps the edge's id, the
        /// second gets a new one; openings whose middle lies past the new corner move onto the second part at the same place.
        /// </summary>
        public static PartId InsertCorner(BuildingPlan p, PartId wall, PartId edge, float at)
        {
            var w = Wall(p, wall);
            int i = w == null ? -1 : EdgeStart(w, edge);
            if (i < 0) return PartId.None;
            Vector2 a = Pos(w, i), b = Pos(w, i + 1);
            float len = Vector2.Distance(a, b);
            if (!(at > 1e-4f && at < len - 1e-4f)) return PartId.None;
            var c = new PlanCorner { id = PartId.New(), position = a + (b - a) * (at / len), edge = PartId.New() };
            w.corners.Insert(i + 1, c);
            for (int k = 0; k < p.openings.Count; k++)
            {
                var o = p.openings[k];
                if (o.edge != edge || o.along <= at) continue;
                o.edge = c.edge; o.along -= at; p.openings[k] = o;
            }
            return c.id;
        }

        /// <summary>
        /// Removes a corner. In the middle of a wall its two edges become one, which keeps the first edge's id, and their
        /// openings stay at the nearest place on it. An open wall's end corner goes with its edge, only when that edge has no opening.
        /// </summary>
        public static bool RemoveCorner(BuildingPlan p, PartId wall, PartId corner)
        {
            var w = Wall(p, wall);
            int k = w == null ? -1 : w.corners.FindIndex(c => c.id == corner);
            if (k < 0 || w.corners.Count <= (w.closed ? 3 : 2)) return false;
            int n = w.corners.Count;
            if (!w.closed && (k == 0 || k == n - 1))
            {
                var gone = k == 0 ? w.corners[0].edge : w.corners[n - 2].edge;
                if (p.openings.Exists(o => o.edge == gone) || p.rooms.Exists(r => r.sides.Exists(s => s.edge == gone))) return false;
                w.corners.RemoveAt(k);
                if (k == n - 1) { var last = w.corners[n - 2]; last.edge = PartId.None; w.corners[n - 2] = last; }
                return true;
            }
            int j = (k - 1 + n) % n;
            PartId keep = w.corners[j].edge, drop = w.corners[k].edge;
            Vector2 a = w.corners[j].position, mid = w.corners[k].position, b = Pos(w, k + 1);
            float len = Vector2.Distance(a, b);
            Vector2 dir = len > 1e-6f ? (b - a) / len : Vector2.zero;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.edge != keep && o.edge != drop) continue;
                Vector2 from = o.edge == keep ? a : mid, to = o.edge == keep ? mid : b;
                float l = Vector2.Distance(from, to);
                Vector2 at = l > 1e-6f ? from + (to - from) * (o.along / l) : from;
                o.edge = keep; o.along = Mathf.Clamp(Vector2.Dot(at - a, dir), 0f, len);
                p.openings[q] = o;
            }
            foreach (var r in p.rooms)
            {
                // a room on both edges keeps one side on the merged edge; on the dropped one only, it moves to the merged one
                bool onKeep = r.sides.Exists(s => s.edge == keep);
                for (int s = r.sides.Count - 1; s >= 0; s--)
                {
                    if (r.sides[s].edge != drop) continue;
                    if (onKeep) r.sides.RemoveAt(s);
                    else { var side = r.sides[s]; side.edge = keep; r.sides[s] = side; }
                }
            }
            w.corners.RemoveAt(k);
            return true;
        }

        /// <summary>
        /// Turns a wall round: the corners run the other way, every edge keeps its id between the same two corners, and each
        /// opening stays where it is, measured from the edge's new start and facing the same side as before.
        /// </summary>
        public static bool Reverse(BuildingPlan p, PartId wall)
        {
            var w = Wall(p, wall);
            if (w == null) return false;
            int n = w.corners.Count, edgeCount = w.EdgeCount;
            var lengths = new Dictionary<PartId, float>();
            var between = new Dictionary<(PartId, PartId), PartId>();
            for (int i = 0; i < edgeCount; i++)
            {
                var e = w.corners[i].edge;
                lengths[e] = EdgeLength(w, i);
                between[(w.corners[i].id, w.corners[(i + 1) % n].id)] = e;
            }
            var turned = new List<PlanCorner>(n);
            for (int j = 0; j < n; j++) turned.Add(w.corners[w.closed ? (n - j) % n : n - 1 - j]);
            for (int j = 0; j < n; j++)
            {
                var c = turned[j];
                c.edge = j < edgeCount ? between[(turned[(j + 1) % n].id, c.id)] : PartId.None;
                turned[j] = c;
            }
            w.corners = turned;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.wall != wall) continue;
                o.along = lengths[o.edge] - o.along; o.faceBack = !o.faceBack;
                p.openings[q] = o;
            }
            foreach (var r in p.rooms)
                for (int s = 0; s < r.sides.Count; s++)
                    if (r.sides[s].wall == wall) { var side = r.sides[s]; side.left = !side.left; r.sides[s] = side; }
            return true;
        }
    }
}
