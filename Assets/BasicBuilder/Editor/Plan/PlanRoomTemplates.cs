using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.9c: rooms of a 3.0 building kept as an asset (its walls cut to the rooms' sides, their faces and materials, the
    /// openings on them with their models, the rooms, the floors following them with their holes and rugs, mouldings and
    /// the openings' arrays that are all inside), in plan space about its middle. Nothing of the building it came from.
    /// </summary>
    internal sealed class PlanRoomTemplate : ScriptableObject
    {
        public List<PlanWall> walls = new List<PlanWall>();
        public List<PlanOpening> openings = new List<PlanOpening>();
        public List<PlanFloor> floors = new List<PlanFloor>();
        public List<PlanRoom> rooms = new List<PlanRoom>();
        public List<PlanArray> arrays = new List<PlanArray>();
        /// <summary>M9.8: the rooms' furniture, where it stands; M9.9: one on a wall in the template stays on it (else on the floor there).</summary>
        public List<PlanFurniture> furniture = new List<PlanFurniture>();
        /// <summary>What the rooms had that the template does not keep (it reached outside them), said when saved.</summary>
        public List<string> leftOut = new List<string>();
    }

    /// <summary>
    /// M7.9c: room templates saved from a 3.0 building's rooms and placed on a level: moved, turned in quarter turns, mirrored
    /// across X or Z; every placing new ids and one Undo step. Walls that would lie along walls already there share them
    /// (one rectangular room, by the M2.5b rules rooms are drawn with), else the placing is refused with why.
    /// </summary>
    internal static class PlanRoomTemplates
    {
        internal static string Folder = "Assets/Basic Builder Presets/3.0/Room Templates"; // tests use a folder of their own

        public static List<PlanRoomTemplate> All() =>
            AssetDatabase.FindAssets("t:" + nameof(PlanRoomTemplate)).Select(g => AssetDatabase.LoadAssetAtPath<PlanRoomTemplate>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(x => x != null).OrderBy(x => x.name).ToList();

        static T Clone<T>(T x) => JsonUtility.FromJson<T>(JsonUtility.ToJson(x));

        // ------------------------------------------------------------------ saving

        /// <summary>The template of these rooms (not saved); null when there is no room.</summary>
        public static PlanRoomTemplate Make(BuildingPlan p, IList<PartId> roomIds)
        {
            var rooms = roomIds.Select(id => BuildingPlanOps.Room(p, id)).Where(r => r != null).Distinct().ToList();
            if (rooms.Count == 0) return null;
            var t = ScriptableObject.CreateInstance<PlanRoomTemplate>();
            var used = new Dictionary<PartId, HashSet<PartId>>();
            foreach (var r in rooms) foreach (var s in r.sides) { if (!used.TryGetValue(s.wall, out var set)) used[s.wall] = set = new HashSet<PartId>(); set.Add(s.edge); }

            // the middle of the rooms' walls: the template's origin
            var lo = new Vector2(float.MaxValue, float.MaxValue); var hi = -lo;
            foreach (var kv in used) { var w = BuildingPlanOps.Wall(p, kv.Key); if (w != null) foreach (var c in w.corners) { lo = Vector2.Min(lo, c.position); hi = Vector2.Max(hi, c.position); } }
            var origin = new Vector2(Mathf.Round((lo.x + hi.x) * 5f) / 10f, Mathf.Round((lo.y + hi.y) * 5f) / 10f);

            var wallOf = new Dictionary<PartId, PartId>(); // an edge: the template wall it is on
            foreach (var kv in used)
            {
                var w = BuildingPlanOps.Wall(p, kv.Key);
                if (w == null) continue;
                int n = w.corners.Count, edges = w.EdgeCount;
                bool On(int e) => e >= 0 && e < edges && kv.Value.Contains(w.corners[e].edge);
                if (Enumerable.Range(0, edges).All(On))
                {
                    var whole = Clone(w);
                    t.walls.Add(whole);
                    for (int e = 0; e < edges; e++) wallOf[w.corners[e].edge] = whole.id;
                    continue;
                }
                if (w.zones.Count > 0) t.leftOut.Add($"Wall {p.walls.IndexOf(w) + 1}: its material zones (only part of it is in the template)");
                // each run of the rooms' sides along it: an open wall of its own
                for (int e = 0; e < edges; e++)
                {
                    int prev = w.closed ? (e - 1 + edges) % edges : e - 1;
                    if (!On(e) || On(prev)) continue;
                    var run = new List<int>();
                    for (int k = e; On(k) && run.Count < edges; k = w.closed ? (k + 1) % edges : k + 1) run.Add(k);
                    var part = Clone(w);
                    part.id = PartId.New();
                    part.closed = false;
                    part.zones.Clear();
                    part.corners = new List<PlanCorner>();
                    foreach (int k in run) part.corners.Add(w.corners[k]);
                    var end = w.corners[(run[run.Count - 1] + 1) % n];
                    end.edge = PartId.None;
                    part.corners.Add(end);
                    var ids = new HashSet<PartId>(run.Select(k => w.corners[k].edge));
                    part.faces.RemoveAll(f => !ids.Contains(f.edge));
                    part.mouldings.RemoveAll(m => m.edges.Count > 0 && !m.edges.Exists(ids.Contains));
                    foreach (var m in part.mouldings) { m.id = PartId.New(); m.edges.RemoveAll(x => !ids.Contains(x)); }
                    t.walls.Add(part);
                    foreach (var id in ids) wallOf[id] = part.id;
                }
            }
            foreach (var r in rooms)
            {
                var c = Clone(r);
                for (int k = 0; k < c.sides.Count; k++) { var s = c.sides[k]; s.wall = wallOf[s.edge]; c.sides[k] = s; }
                t.rooms.Add(c);
            }
            var openingIds = new HashSet<PartId>();
            foreach (var o in p.openings)
                if (used.TryGetValue(o.wall, out var on) && on.Contains(o.edge)) { var c = o; c.wall = wallOf[o.edge]; t.openings.Add(c); openingIds.Add(o.id); }
            var roomIds2 = new HashSet<PartId>(rooms.Select(r => r.id));
            var wholeWalls = new HashSet<PartId>(t.walls.Select(w => w.id));
            foreach (var f in p.floors)
                if (f.source == OutlineSource.FollowRoom && roomIds2.Contains(f.follow) || f.source == OutlineSource.FollowWall && wholeWalls.Contains(f.follow) && p.walls.Exists(w => w.id == f.follow))
                    t.floors.Add(Clone(f));
            if (p.arrays != null)
                foreach (var a in p.arrays)
                {
                    if (a.sources.Count > 0 && a.sources.All(openingIds.Contains)) { t.arrays.Add(Clone(a)); continue; }
                    if (a.sources.Exists(s => used.ContainsKey(s) || openingIds.Contains(s))) t.leftOut.Add("An array of its walls or openings that reaches outside the rooms");
                }
            if (p.furniture != null)
                foreach (var f in p.furniture)
                {
                    if (!roomIds2.Contains(f.room)) continue;
                    var c = Clone(f);
                    if (c.anchor == FurnitureAnchor.Wall && wallOf.TryGetValue(f.edge, out var tw)) c.wall = tw; // the template's wall it is on (its edge keeps its id)
                    else
                    {
                        BuildingPlanOps.FurniturePlace(p, f, out c.position, out c.rotation);
                        if (c.anchor == FurnitureAnchor.Wall) { c.anchor = FurnitureAnchor.Floor; c.wall = c.edge = PartId.None; }
                    }
                    if (c.source == FurnitureSource.Prefab && c.prefab != null && !EditorUtility.IsPersistent(c.prefab)) t.leftOut.Add("A model that is not an asset");
                    t.furniture.Add(c);
                }
            foreach (var rf in p.roofs) if (rf.source == OutlineSource.FollowRoom && roomIds2.Contains(rf.follow) || rf.source == OutlineSource.FollowWall && used.ContainsKey(rf.follow)) t.leftOut.Add("A roof over them (roofs are not in room templates)");
            foreach (var c in p.cutters) if (c.targets.Exists(x => used.ContainsKey(x) || openingIds.Contains(x) || t.floors.Exists(f => f.id == x))) t.leftOut.Add("A cutter through them");
            foreach (var o in t.openings) if (o.fill == OpeningFill.Prefab && o.prefab != null && !EditorUtility.IsPersistent(o.prefab)) t.leftOut.Add("A model that is not an asset");
            t.leftOut = t.leftOut.Distinct().ToList();

            // about its origin
            foreach (var w in t.walls) for (int k = 0; k < w.corners.Count; k++) { var c = w.corners[k]; c.position -= origin; w.corners[k] = c; }
            foreach (var f in t.floors)
            {
                for (int k = 0; k < f.corners.Count; k++) { var c = f.corners[k]; c.position -= origin; f.corners[k] = c; }
                foreach (var h in f.holes) for (int k = 0; k < h.corners.Count; k++) { var c = h.corners[k]; c.position -= origin; h.corners[k] = c; }
                foreach (var rug in f.rugs) rug.at -= origin;
            }
            foreach (var f in t.furniture) f.position -= origin;
            foreach (var a in t.arrays) { a.mirrorPoint -= new Vector3(origin.x, 0f, origin.y); for (int k = 0; k < a.path.Count; k++) a.path[k] -= origin; }
            // materials that are not assets would be lost with the scene: left out (their part takes the building's)
            bool lost = false;
            PlanPresets.Swap(t, m => { if (m != null && !EditorUtility.IsPersistent(m)) { lost = true; return null; } return m; });
            if (lost) t.leftOut.Add("Materials that are not assets (their parts take the building's)");
            return t;
        }

        public static PlanRoomTemplate Save(BuildingData d, IList<PartId> rooms, string name)
        {
            if (d == null || !d.Usable) return null;
            var t = Make(d.Plan, rooms);
            if (t == null) return null;
            UvTestScene.EnsureFolder(Folder);
            AssetDatabase.CreateAsset(t, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{(string.IsNullOrWhiteSpace(name) ? "Room" : name)}.asset"));
            AssetDatabase.SaveAssets();
            if (t.leftOut.Count > 0) Debug.Log($"Basic Builder: room template {t.name} saved without: {string.Join("; ", t.leftOut)}.", t);
            return t;
        }

        // ------------------------------------------------------------------ placing

        /// <summary>Where a template plan point goes: mirrored, turned (quarter turns, +x to -z first), then at <paramref name="at"/>.</summary>
        public static Vector2 Move(Vector2 v, Vector2 at, int turns, bool mirrorX, bool mirrorZ)
        {
            if (mirrorX) v.x = -v.x;
            if (mirrorZ) v.y = -v.y;
            for (int k = 0; k < ((turns % 4) + 4) % 4; k++) v = new Vector2(v.y, -v.x);
            return at + v;
        }

        /// <summary>
        /// The template on a level of the plan (null), or why not (the plan may then be half changed: call it in an edit thrown
        /// away on failure). <paramref name="made"/>: the rooms it made.
        /// </summary>
        public static string Into(BuildingPlan q, PartId level, PlanRoomTemplate t, Vector2 at, int turns, bool mirrorX, bool mirrorZ, List<PartId> made)
        {
            if (t == null || t.rooms.Count == 0) return "The template has no room.";
            if (q.levels.FindIndex(l => l.id == level) < 0) return "There is no such level.";
            bool flip = mirrorX ^ mirrorZ;
            var map = new Dictionary<PartId, PartId>();
            PartId M(PartId id) => id.IsNone ? id : map.TryGetValue(id, out var n) ? n : map[id] = PartId.New();
            Vector2 T(Vector2 v) => Move(v, at, turns, mirrorX, mirrorZ);
            float Yaw(float degrees)
            {
                var dir = new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));
                var m = T(dir) - T(Vector2.zero);
                return Mathf.Atan2(m.x, m.y) * Mathf.Rad2Deg;
            }

            // the walls, moved; mirrored ones turned round so their fronts stay out (an edge keeps its id, walked the other way)
            var walls = new List<PlanWall>();
            var lengths = new Dictionary<PartId, float>();
            foreach (var w0 in t.walls)
            {
                var w = Clone(w0);
                w.id = M(w0.id); w.level = level;
                for (int k = 0; k < w.corners.Count; k++) { var c = w.corners[k]; c.id = M(c.id); c.edge = M(c.edge); c.position = T(c.position); w.corners[k] = c; }
                for (int k = 0; k < w.EdgeCount; k++) lengths[w.corners[k].edge] = BuildingPlanOps.EdgeLength(w, k);
                for (int k = 0; k < w.faces.Count; k++) { var f = w.faces[k]; f.edge = M(f.edge); w.faces[k] = f; }
                foreach (var m in w.mouldings) { m.id = M(m.id); for (int k = 0; k < m.edges.Count; k++) m.edges[k] = M(m.edges[k]); }
                if (flip) PlanArrays.Reverse(w);
                walls.Add(w);
            }
            var openings = new List<PlanOpening>();
            foreach (var o0 in t.openings)
            {
                var o = o0;
                o.id = M(o0.id); o.wall = M(o0.wall); o.edge = M(o0.edge);
                if (flip)
                {
                    o.along = (lengths.TryGetValue(o.edge, out float len) ? len : 0f) - o0.along;
                    o.holeOffset.x = -o0.holeOffset.x;
                    if (o0.model.leaves != DoorLeaves.Double) o.model.leaves = o0.model.leaves == DoorLeaves.HingeLeft ? DoorLeaves.HingeRight : DoorLeaves.HingeLeft;
                }
                openings.Add(o);
            }

            // along walls already there: one rectangular room shares them (M2.5b), anything else is refused
            if (Along(q, level, walls) is string where)
            {
                if (t.rooms.Count != 1 || walls.Exists(w => w.alignment != WallAlignment.Center) || !Box(t.rooms[0], walls, out var box, out float th))
                    return $"The template's walls would lie along walls already there ({where}). Only a template of one rectangular room shares them: place it clear of them.";
                var shared = new List<PartId>();
                if (Shared(q, level, t, walls, openings, box, th, M, T, Yaw, shared) is string refused) return refused;
                made?.AddRange(shared);
                Furnish(q, level, t, _ => shared.Count > 0 ? shared[0] : PartId.None, null, null, T, Yaw, flip); // its walls are the room's new ones: on the floor
                return null;
            }

            q.walls.AddRange(walls);
            q.openings.AddRange(openings);
            foreach (var r0 in t.rooms)
            {
                var r = Clone(r0);
                r.id = M(r0.id); r.level = level;
                for (int k = 0; k < r.sides.Count; k++) { var s = r.sides[k]; s.wall = M(s.wall); s.edge = M(s.edge); r.sides[k] = s; }
                q.rooms.Add(r);
                made?.Add(r.id);
            }
            foreach (var f0 in t.floors) q.floors.Add(Floor(f0, level, M, T, Yaw, flip));
            q.arrays ??= new List<PlanArray>();
            foreach (var a0 in t.arrays)
            {
                var a = Clone(a0);
                a.id = M(a0.id);
                for (int k = 0; k < a.sources.Count; k++) a.sources[k] = M(a.sources[k]);
                q.arrays.Add(a);
            }
            Furnish(q, level, t, M, M, lengths, T, Yaw, flip);
            return null;
        }

        // M9.8: the template's furniture, moved, in its room (on the room's floor, if it has one); mirrored: left and right swapped
        // M9.9: one on a wall: on the placed wall (`ids`: the template's ids to the placed ones; mirrored, along from the edge's other
        // end, its face kept as an opening's is); without them (the room's walls made new) on the floor where it stands
        static void Furnish(BuildingPlan q, PartId level, PlanRoomTemplate t, System.Func<PartId, PartId> room, System.Func<PartId, PartId> ids,
            Dictionary<PartId, float> lengths, System.Func<Vector2, Vector2> T, System.Func<float, float> Yaw, bool flip)
        {
            if (t.furniture == null || t.furniture.Count == 0) return;
            q.furniture ??= new List<PlanFurniture>();
            BuildingPlan template = null;
            foreach (var f0 in t.furniture)
            {
                var f = Clone(f0);
                f.id = PartId.New(); f.level = level; f.room = room(f0.room);
                f.floor = q.floors.Find(x => x.source == OutlineSource.FollowRoom && x.follow == f.room)?.id ?? PartId.None;
                if (flip && f.model != null) f.model.mirrored = !f.model.mirrored;
                if (f0.anchor == FurnitureAnchor.Wall)
                {
                    if (ids != null)
                    {
                        f.wall = ids(f0.wall); f.edge = ids(f0.edge);
                        if (flip) f.along = (lengths.TryGetValue(f.edge, out float len) ? len : 0f) - f0.along;
                        q.furniture.Add(f);
                        continue;
                    }
                    template ??= new BuildingPlan { walls = t.walls };
                    BuildingPlanOps.FurniturePlace(template, f0, out var at, out float yaw);
                    f.anchor = FurnitureAnchor.Floor; f.wall = f.edge = PartId.None;
                    f.position = T(at); f.rotation = Yaw(yaw);
                    q.furniture.Add(f);
                    continue;
                }
                f.position = T(f0.position); f.rotation = Yaw(f0.rotation);
                q.furniture.Add(f);
            }
        }

        static PlanFloor Floor(PlanFloor f0, PartId level, System.Func<PartId, PartId> M, System.Func<Vector2, Vector2> T, System.Func<float, float> Yaw, bool flip)
        {
            var f = Clone(f0);
            f.id = M(f0.id); f.level = level; f.follow = M(f0.follow);
            for (int k = 0; k < f.corners.Count; k++) { var c = f.corners[k]; c.id = M(c.id); c.edge = M(c.edge); c.position = T(c.position); f.corners[k] = c; }
            if (flip) f.corners.Reverse();
            foreach (var h in f.holes)
            {
                h.id = M(h.id);
                for (int k = 0; k < h.corners.Count; k++) { var c = h.corners[k]; c.id = M(c.id); c.edge = M(c.edge); c.position = T(c.position); h.corners[k] = c; }
                if (flip) h.corners.Reverse();
            }
            foreach (var r in f.rugs) { r.id = M(r.id); r.at = T(r.at); r.rotation = Yaw(r.rotation); }
            return f;
        }

        /// <summary>Where a wall of these would lie along a wall of the level already there (null: nowhere).</summary>
        static string Along(BuildingPlan q, PartId level, List<PlanWall> walls)
        {
            foreach (var w in walls)
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    float len = (b - a).magnitude;
                    if (len < 1e-4f) continue;
                    var u = (b - a) / len;
                    foreach (var o in q.walls)
                    {
                        if (o.level != level) continue;
                        for (int k = 0; k < o.EdgeCount; k++)
                        {
                            Vector2 c = o.corners[k].position, d = o.corners[(k + 1) % o.corners.Count].position;
                            float ol = (d - c).magnitude;
                            if (ol < 1e-4f) continue;
                            var v = (d - c) / ol;
                            if (Mathf.Abs(u.x * v.y - u.y * v.x) > 1e-3f) continue; // not parallel
                            float off = Mathf.Abs((c - a).x * u.y - (c - a).y * u.x);
                            if (off > (w.thickness + o.thickness) * 0.5f + 0.02f) continue;
                            float s0 = Vector2.Dot(c - a, u), s1 = Vector2.Dot(d - a, u);
                            if (Mathf.Min(len, Mathf.Max(s0, s1)) - Mathf.Max(0f, Mathf.Min(s0, s1)) < 0.05f) continue;
                            return $"near ({a.x:0.##}, {a.y:0.##})";
                        }
                    }
                }
            return null;
        }

        // a room of four sides, each along x or z: its walls' centre lines as a box (x0, z0, x1, z1) and their thickness
        static bool Box(PlanRoom r0, List<PlanWall> walls, out float[] box, out float th)
        {
            box = null; th = 0.2f;
            if (r0.sides.Count != 4) return false;
            var lo = new Vector2(float.MaxValue, float.MaxValue); var hi = -lo;
            foreach (var w in walls)
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    if (Mathf.Abs(a.x - b.x) > 1e-3f && Mathf.Abs(a.y - b.y) > 1e-3f) return false;
                    lo = Vector2.Min(lo, Vector2.Min(a, b)); hi = Vector2.Max(hi, Vector2.Max(a, b));
                    th = w.thickness;
                }
            box = new[] { lo.x, lo.y, hi.x, hi.y };
            return hi.x - lo.x > 0.3f && hi.y - lo.y > 0.3f;
        }

        // one rectangular room drawn with the rooms' rules (its sides along walls there share them), then the template's on it
        static string Shared(BuildingPlan q, PartId level, PlanRoomTemplate t, List<PlanWall> walls, List<PlanOpening> openings, float[] box, float th,
            System.Func<PartId, PartId> M, System.Func<Vector2, Vector2> T, System.Func<float, float> Yaw, List<PartId> made)
        {
            int before = q.walls.Count;
            var r0 = t.rooms[0];
            var room = PlanDraw.RoomOn(q, level, box, th, null, null, false, r0.name, out var why, floor: false);
            if (room.IsNone) return why ?? "The room could not be drawn there.";
            made?.Add(room);
            // its own new walls: the template's wall settings (materials, height...)
            for (int i = before; i < q.walls.Count; i++) PlanPresets.CopySettings(PartKind.Wall, walls[0], q.walls[i]);
            // each opening on the side it was on, at the same place
            var r = BuildingPlanOps.Room(q, room);
            var lengths = new Dictionary<PartId, PlanWall>();
            foreach (var w in walls) foreach (var c in w.corners) if (!c.edge.IsNone) lengths[c.edge] = w;
            foreach (var o in openings)
            {
                if (!lengths.TryGetValue(o.edge, out var tw)) continue;
                int e = BuildingPlanOps.EdgeStart(tw, o.edge);
                Vector2 a = tw.corners[e].position, b = tw.corners[(e + 1) % tw.corners.Count].position;
                var mid = a + (b - a).normalized * o.along;
                bool placed = false;
                foreach (var s in r.sides)
                {
                    var w = BuildingPlanOps.Wall(q, s.wall);
                    int k = BuildingPlanOps.EdgeStart(w, s.edge);
                    Vector2 c = w.corners[k].position, d = w.corners[(k + 1) % w.corners.Count].position;
                    float len = (d - c).magnitude, along = Vector2.Dot(mid - c, (d - c) / len);
                    var foot = c + (d - c) / len * along;
                    if ((foot - mid).magnitude > (w.thickness + tw.thickness) * 0.5f + 0.02f || along < 0f || along > len) continue;
                    var n = o;
                    n.wall = w.id; n.edge = s.edge; n.along = along;
                    // facing the way it did: its front face on the room's side as before
                    if (Vector2.Dot((d - c) / len, (b - a).normalized) < 0f) n.faceBack = !o.faceBack;
                    if (PlanOpeningRules.Clash(q, n) is string clash) return $"An opening of the template does not fit on the wall it shares: {clash}";
                    q.openings.Add(n);
                    placed = true;
                    break;
                }
                if (!placed) return "An opening of the template is on no side of the room.";
            }
            foreach (var f0 in t.floors.Where(f => f.source == OutlineSource.FollowRoom))
            {
                var fl = BuildingPlanOps.Floor(q, BuildingPlanOps.AddFloorIn(q, room));
                if (fl == null) return "Its floor could not be made.";
                var from = Floor(f0, level, M, T, Yaw, false);
                PlanPresets.CopySettings(PartKind.Floor, from, fl);
                fl.holes = from.holes;
                fl.rugs = from.rugs;
            }
            q.arrays ??= new List<PlanArray>();
            foreach (var a0 in t.arrays)
            {
                var a = Clone(a0);
                a.id = M(a0.id);
                bool ok = true;
                for (int k = 0; k < a.sources.Count; k++)
                {
                    a.sources[k] = M(a0.sources[k]); // each opening kept its new id on the wall it is on now
                    if (!q.openings.Exists(o => o.id == a.sources[k])) { ok = false; break; }
                }
                if (ok) q.arrays.Add(a);
            }
            return null;
        }

        /// <summary>The template placed in the building (one Undo step), selected: the rooms made, or none and why.</summary>
        public static List<PartId> Place(BuildingData d, PartId level, PlanRoomTemplate t, Vector2 at, int turns, bool mirrorX, bool mirrorZ, out string why)
        {
            var made = new List<PartId>();
            string refusal = null;
            Undo.IncrementCurrentGroup();
            bool ok = PlanEdits.Edit(d, "Place Room Template", q => (refusal = Into(q, level, t, at, turns, mirrorX, mirrorZ, made)) == null);
            why = ok ? null : refusal ?? "That would break the building's plan, so nothing was placed.";
            if (!ok) { made.Clear(); return made; }
            PlanMeshes.Build(d);
            if (made.Count > 0) DirectEdit.SelectId(d, made[0]);
            return made;
        }

        /// <summary>Whether it would go there: null, or why not (the building's plan unchanged).</summary>
        public static string Check(BuildingData d, PartId level, PlanRoomTemplate t, Vector2 at, int turns, bool mirrorX, bool mirrorZ)
        {
            var q = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
            var why = Into(q, level, t, at, turns, mirrorX, mirrorZ, null);
            if (why == null && !BuildingPlanOps.Validate(q)) why = "That would break the building's plan.";
            return why ?? PlanArrays.OpeningsFit(q);
        }
    }
}
