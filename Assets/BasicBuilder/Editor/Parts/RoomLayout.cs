using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Keeps each <see cref="BuilderRoom"/>'s walls, floors and roof in step with it and with the rooms next to it (rooms under
    /// one parent, parallel to each other). A room gives way to the rooms older than it (a lower <c>order</c>: moved or made
    /// before it): the parts of its walls on or inside an older room are cut away, so where two rooms meet one wall is left;
    /// its floor leaves out what lies inside an older room. Fronts of walls facing into another room take the inside material.
    /// Rooms with a roof that touch share one roof over all of them. Everything here is worked out again from the rooms, so
    /// it is not recorded for undo: undoing a room's move undoes the rest.
    /// </summary>
    internal static class RoomLayout
    {
        const float Eps = 0.01f;

        internal struct Box
        {
            public float x0, x1, z0, z1;
            public bool Contains(Vector2 p) => p.x > x0 && p.x < x1 && p.y > z0 && p.y < z1;
        }

        // the size and place each room had when last seen: one that changed since then gives way to the others
        static readonly Dictionary<int, (Vector3, Quaternion, Vector3)> seen = new Dictionary<int, (Vector3, Quaternion, Vector3)>();
        static bool undoing;

        static RoomLayout()
        {
            Undo.undoRedoPerformed += () => undoing = true;
            BuilderSettings.Changed += laidOut.Clear;
        }

        // what each parent's rooms (and everything under them, and the rooms on the level above) looked like when they
        // were last laid out: a parent whose rooms have not changed since is not laid out again
        static readonly Dictionary<int, long> laidOut = new Dictionary<int, long>();

        // each room as it was when last laid out: its own fingerprint and where it reached
        static readonly Dictionary<int, (long print, Rect reach)> roomSeen = new Dictionary<int, (long, Rect)>();
        // the rooms each parent had when last laid out: where a room gone since was is laid out again
        static readonly Dictionary<int, HashSet<int>> roomIds = new Dictionary<int, HashSet<int>>();

        /// <summary>A room's place, size and everything under it (their change counts).</summary>
        static long RoomPrint(BuilderRoom r)
        {
            unchecked
            {
                var t = r.transform;
                long h = Ids.Of(r);
                void Add(long v) => h = h * 1000003L + v;
                Add(t.position.GetHashCode());
                Add(t.rotation.GetHashCode());
                Add(t.lossyScale.GetHashCode());
                foreach (var c in r.GetComponentsInChildren<Component>(true)) if (c != null) Add(EditorUtility.GetDirtyCount(c));
                return h;
            }
        }

        static long Fingerprint(Transform parent, List<BuilderRoom> rooms)
        {
            unchecked
            {
                long h = rooms.Count;
                void Add(long v) => h = h * 1000003L + v;
                foreach (var r in rooms) Add(RoomPrint(r));
                // the rooms above shape the lean-tos
                var level = parent != null ? parent.GetComponent<BuildingLevel>() : null;
                var levels = level != null && level.Building != null ? level.Building.GetLevels() : null;
                int at = levels != null ? levels.IndexOf(level) : -1;
                if (at >= 0 && at + 1 < levels.Count)
                    foreach (var o in Rooms(levels[at + 1].transform))
                    {
                        Add(Ids.Of(o));
                        Add(o.transform.position.GetHashCode());
                        Add(EditorUtility.GetDirtyCount(o));
                    }
                return h;
            }
        }

        /// <summary>
        /// Lays out a parent's rooms unless nothing about them changed since the last time (always after an undo): only the
        /// rooms that changed and those near where they were or are, when that can be told; else all of them.
        /// </summary>
        static void LayOut(Transform parent, bool always)
        {
            int key = parent != null ? Ids.Of(parent) : 0;
            var rooms = Rooms(parent);
            if (!always && laidOut.TryGetValue(key, out long was) && was == Fingerprint(parent, rooms)) return;
            HashSet<BuilderRoom> only = null;
            // after an undo: all of them
            if (!always && laidOut.ContainsKey(key) && roomIds.TryGetValue(key, out var had))
            {
                // the rooms that changed, where they were and where they are now
                var around = new List<Rect>();
                bool unknown = false;
                var ids = new HashSet<int>(rooms.Select(Ids.Of));
                // a room gone: where it was (not known: all of them)
                foreach (int id in had)
                    if (!ids.Contains(id))
                    {
                        if (roomSeen.TryGetValue(id, out var gone)) around.Add(gone.reach);
                        else unknown = true;
                    }
                foreach (var r in rooms)
                {
                    if (!roomSeen.TryGetValue(Ids.Of(r), out var seenAs)) { around.Add(Reach(r)); continue; } // new
                    if (seenAs.print == RoomPrint(r)) continue;
                    around.Add(seenAs.reach);
                    around.Add(Reach(r));
                }
                // nothing of their own changed (the rooms above): all of them
                if (around.Count == 0) unknown = true;
                if (!unknown)
                {
                    only = new HashSet<BuilderRoom>();
                    foreach (var r in rooms)
                    {
                        var reach = Reach(r);
                        foreach (var a in around) if (a.Overlaps(reach)) { only.Add(r); break; }
                    }
                }
            }
            Update(parent, only);
            foreach (var r in only ?? (IEnumerable<BuilderRoom>)rooms) roomSeen[Ids.Of(r)] = (RoomPrint(r), Reach(r));
            var now = Rooms(parent);
            laidOut[key] = Fingerprint(parent, now);
            roomIds[key] = new HashSet<int>(now.Select(Ids.Of));
        }

        /// <summary>A room's plan bounds in the world, widened by its walls: two rooms whose bounds do not meet do not touch.</summary>
        static Rect Reach(BuilderRoom r)
        {
            var t = r.transform;
            var s = t.lossyScale;
            float k = (Half(r).magnitude + r.thickness + 0.05f) * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
            var p = t.position;
            return new Rect(p.x - k, p.z - k, 2f * k, 2f * k);
        }

        /// <summary>A new room on a parent (a level), with its walls, floor and roof. One undo step with what comes before it.</summary>
        public static BuilderRoom Create(Transform parent, Vector3 localCentre, Quaternion localRotation, float width, float depth, float thickness, bool roof, string name = "Room")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Room");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localCentre;
            go.transform.localRotation = localRotation;
            var r = go.AddComponent<BuilderRoom>();
            r.width = Mathf.Max(0.3f, width);
            r.depth = Mathf.Max(0.3f, depth);
            r.thickness = Mathf.Max(0.02f, thickness);
            r.roof = roof;
            var rooms = Rooms(parent);
            r.order = rooms.Select(o => o.order).DefaultIfEmpty(0).Max() + 1;
            // only the new room and the rooms near it: laying out every room for each new one grows with their count squared
            UpdateNear(r);
            return r;
        }

        /// <summary>A room and the rooms near it under its parent: their walls, floors, roof groups and lean-tos.</summary>
        static void UpdateNear(BuilderRoom r)
        {
            var reach = Reach(r);
            Update(r.transform.parent, new HashSet<BuilderRoom>(Rooms(r.transform.parent).Where(o => Reach(o).Overlaps(reach))));
        }

        /// <summary>
        /// The same room on the level above (a new level when there is none): its size and its walls' and floor's settings, not
        /// its openings. A roof it has goes up to it. One undo step.
        /// </summary>
        public static BuilderRoom AddAbove(BuilderRoom r)
        {
            var level = r.transform.parent != null ? r.transform.parent.GetComponent<BuildingLevel>() : null;
            var building = level != null ? level.Building : null;
            if (building == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var levels = building.GetLevels();
            int at = levels.IndexOf(level);
            var up = at + 1 < levels.Count ? levels[at + 1] : LevelOps.AddLevel(building, true);
            var oldRoof = r.transform.Cast<Transform>().Select(c => c.GetComponent<BuilderRoof>()).FirstOrDefault(x => x != null);
            BuilderRoof keep = null;
            if (r.roof)
            {
                // the roof's settings go up with it
                if (oldRoof != null) { keep = Object.Instantiate(oldRoof); keep.hideFlags = HideFlags.HideAndDontSave; Undo.DestroyObjectImmediate(oldRoof.gameObject); }
                Undo.RecordObject(r, "Add Room Above");
                r.roof = false;
            }
            Vector3 centre = up.transform.InverseTransformPoint(r.transform.position);
            var room = Create(up.transform, new Vector3(centre.x, 0f, centre.z), Quaternion.Inverse(up.transform.rotation) * r.transform.rotation, r.width, r.depth, r.thickness, keep != null || r.roof, r.name);
            // the walls' and the floor's settings (their shapes are the room's)
            T First<T>(BuilderRoom x) where T : Component => x.transform.Cast<Transform>().Select(c => c.GetComponent<T>()).FirstOrDefault(c => c != null);
            var (wFrom, wTo) = (First<BuilderWall>(r), First<BuilderWall>(room));
            if (wFrom != null && wTo != null) { EditorUtility.CopySerialized(wFrom, wTo); wTo.signature = ""; }
            var (fFrom, fTo) = (First<BuilderFloor>(r), First<BuilderFloor>(room));
            if (fFrom != null && fTo != null) { EditorUtility.CopySerialized(fFrom, fTo); fTo.signature = ""; }
            UpdateNear(room);
            if (keep != null)
            {
                var newRoof = First<BuilderRoof>(room) ?? up.GetComponentsInChildren<BuilderRoof>().FirstOrDefault(x => x.transform.parent.GetComponent<BuilderRoom>() != null);
                if (newRoof != null) { EditorUtility.CopySerialized(keep, newRoof); newRoof.signature = ""; }
                Object.DestroyImmediate(keep.gameObject);
                UpdateNear(room);
            }
            // the room below loses its roof and gains lean-tos: it and the rooms near it
            UpdateNear(r);
            BuilderSystem.MarkDirty(level, up);
            Undo.SetCurrentGroupName("Add Room Above");
            Undo.CollapseUndoOperations(group);
            return room;
        }

        /// <summary>The rooms under a parent (null: at the scene's top).</summary>
        public static List<BuilderRoom> Rooms(Transform parent)
        {
            var l = new List<BuilderRoom>();
            if (parent != null) { foreach (Transform c in parent) if (c.TryGetComponent<BuilderRoom>(out var r) && r.isActiveAndEnabled) l.Add(r); }
            else foreach (var r in StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuilderRoom>()) if (r.transform.parent == null && r.isActiveAndEnabled) l.Add(r);
            l.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
            return l;
        }

        /// <summary>Every room in the open scenes (or prefab), before the parts are built.</summary>
        static readonly Unity.Profiling.ProfilerMarker marker = new Unity.Profiling.ProfilerMarker("BasicBuilder.Rooms");

        public static void UpdateAll() => UpdateRooms(StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuilderRoom>());

        /// <summary>The rooms in these objects, or that these objects are in (and the other rooms beside them).</summary>
        public static void UpdateIn(IEnumerable<GameObject> scopes)
        {
            var rooms = new HashSet<BuilderRoom>();
            foreach (var s in scopes)
            {
                if (s == null) continue;
                rooms.UnionWith(s.GetComponentsInChildren<BuilderRoom>());
                var up = s.GetComponentInParent<BuilderRoom>();
                if (up != null) rooms.Add(up);
            }
            if (rooms.Count > 0) UpdateRooms(rooms);
        }

        /// <summary>These rooms (and the others under their parents), and nothing else; none: only an undo seen is let go.</summary>
        internal static void UpdateThese(IEnumerable<BuilderRoom> rooms) => UpdateRooms(rooms);

        static void UpdateRooms(IEnumerable<BuilderRoom> rooms)
        {
            using var _ = marker.Auto();
            bool wasUndo = undoing;
            undoing = false;
            var parents = new HashSet<Transform>();
            bool top = false;
            foreach (var r in rooms)
            {
                if (!r.isActiveAndEnabled) continue;
                var t = r.transform;
                var pose = (t.position, t.rotation, new Vector3(r.width, r.depth, r.thickness));
                int id = Ids.Of(r);
                // moved or resized since last seen (not by an undo): it gives way now
                if (!wasUndo && seen.TryGetValue(id, out var was) && was != pose)
                {
                    int newest = Rooms(t.parent).Max(o => o.order);
                    if (r.order < newest || Rooms(t.parent).Count(o => o.order == newest) > 1)
                    {
                        Undo.RecordObject(r, "Move Room");
                        r.order = newest + 1;
                    }
                }
                seen[id] = pose;
                if (t.parent != null) parents.Add(t.parent); else top = true;
            }
            foreach (var p in parents) LayOut(p, wasUndo);
            if (top) LayOut(null, wasUndo);
        }

        /// <summary>The rooms under one parent: their walls, floors and roofs.</summary>
        public static void Update(Transform parent) => Update(parent, null);

        /// <summary>
        /// The rooms under one parent, or only <paramref name="only"/> of them (null: all): their walls and floors, the roofs of
        /// every roof group they are in, their lean-tos.
        /// </summary>
        static void Update(Transform parent, HashSet<BuilderRoom> only)
        {
            var rooms = Rooms(parent);
            // each room looks only at the rooms near it (in their order)
            var reach = new Dictionary<BuilderRoom, Rect>();
            var index = new Dictionary<BuilderRoom, int>();
            for (int i = 0; i < rooms.Count; i++) { reach[rooms[i]] = Reach(rooms[i]); index[rooms[i]] = i; }
            var nearOf = Neighbours(rooms, reach);
            for (int i = 0; i < rooms.Count; i++)
            {
                if (only != null && !only.Contains(rooms[i])) continue;
                var near = nearOf(rooms[i]);
                var older = near.Where(o => index[o] < i).ToList();
                Walls(rooms[i], older, near);
                Floors(rooms[i], older);
            }
            if (only == null) Roofs(rooms, nearOf);
            else
            {
                // every room a roof of theirs may reach through rooms that touch, in their order
                var group = new HashSet<BuilderRoom>(only);
                var todo = new Queue<BuilderRoom>(only);
                while (todo.Count > 0)
                {
                    var r = todo.Dequeue();
                    foreach (var o in nearOf(r)) if (group.Add(o)) todo.Enqueue(o);
                }
                Roofs(rooms.Where(group.Contains).ToList(), nearOf);
            }
            foreach (var r in rooms) if (only == null || only.Contains(r)) LeanTos(r);
        }

        /// <summary>
        /// For a room, the rooms whose reach meets its own (itself too), in their order: looked up in a grid of cells as big as the
        /// biggest reach, not by going through every room.
        /// </summary>
        static System.Func<BuilderRoom, List<BuilderRoom>> Neighbours(List<BuilderRoom> rooms, Dictionary<BuilderRoom, Rect> reach)
        {
            float cell = 1f;
            foreach (var r in rooms) cell = Mathf.Max(cell, reach[r].width, reach[r].height);
            var grid = new Dictionary<(int, int), List<int>>();
            (int x0, int z0, int x1, int z1) Cells(Rect a) =>
                (Mathf.FloorToInt(a.xMin / cell), Mathf.FloorToInt(a.yMin / cell), Mathf.FloorToInt(a.xMax / cell), Mathf.FloorToInt(a.yMax / cell));
            for (int i = 0; i < rooms.Count; i++)
            {
                var c = Cells(reach[rooms[i]]);
                for (int x = c.x0; x <= c.x1; x++)
                    for (int z = c.z0; z <= c.z1; z++)
                    {
                        if (!grid.TryGetValue((x, z), out var list)) grid[(x, z)] = list = new List<int>();
                        list.Add(i);
                    }
            }
            return a =>
            {
                var mine = reach[a];
                var c = Cells(mine);
                var found = new HashSet<int>();
                for (int x = c.x0; x <= c.x1; x++)
                    for (int z = c.z0; z <= c.z1; z++)
                        if (grid.TryGetValue((x, z), out var list))
                            foreach (int i in list) if (mine.Overlaps(reach[rooms[i]])) found.Add(i);
                var order = found.ToList();
                order.Sort();
                return order.ConvertAll(i => rooms[i]);
            };
        }

        /// <summary>Half the room's size at its walls' centre line.</summary>
        internal static Vector2 Half(BuilderRoom r) => new Vector2((r.width + r.thickness) * 0.5f, (r.depth + r.thickness) * 0.5f);

        /// <summary>
        /// Another room's centre-line rectangle in this room's plan, grown by <paramref name="grow"/>; false when the two are not
        /// parallel (0, 90, 180 or 270 degrees apart) or not on one floor.
        /// </summary>
        internal static bool In(BuilderRoom a, BuilderRoom b, float grow, out Box box, bool anyHeight = false)
        {
            box = default;
            var m = a.transform.worldToLocalMatrix * b.transform.localToWorldMatrix;
            Vector3 c = m.MultiplyPoint3x4(Vector3.zero);
            Vector3 ax = m.MultiplyVector(Vector3.right).normalized;
            if (!anyHeight && Mathf.Abs(c.y) > 0.5f || Mathf.Abs(ax.y) > 0.01f) return false;
            float angle = Mathf.Atan2(ax.z, ax.x) * Mathf.Rad2Deg;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, Mathf.Round(angle / 90f) * 90f)) > 0.5f) return false;
            var h = Half(b) + Vector2.one * grow;
            bool turned = Mathf.Abs(ax.z) > 0.7f;
            float hx = turned ? h.y : h.x, hz = turned ? h.x : h.y;
            box = new Box { x0 = c.x - hx, x1 = c.x + hx, z0 = c.z - hz, z1 = c.z + hz };
            return true;
        }

        /// <summary>Whether two rooms overlap at an angle (they do not join): for a warning.</summary>
        public static BuilderRoom Crossing(BuilderRoom r)
        {
            var mine = Corners(r);
            foreach (var o in Rooms(r.transform.parent))
            {
                if (o == r || In(r, o, 0f, out _)) continue;
                var theirs = Corners(o);
                var bm = new Bounds(mine[0], Vector3.zero); foreach (var p in mine) bm.Encapsulate(p);
                var bo = new Bounds(theirs[0], Vector3.zero); foreach (var p in theirs) bo.Encapsulate(p);
                bm.Expand(new Vector3(0f, 2f, 0f)); bo.Expand(new Vector3(0f, 2f, 0f));
                if (bm.Intersects(bo)) return o;
            }
            return null;
        }

        static Vector3[] Corners(BuilderRoom r)
        {
            var h = Half(r) + Vector2.one * r.thickness * 0.5f;
            return new[] { new Vector3(-h.x, 0, -h.y), new Vector3(h.x, 0, -h.y), new Vector3(h.x, 0, h.y), new Vector3(-h.x, 0, h.y) }
                .Select(p => r.transform.TransformPoint(p)).ToArray();
        }

        /// <summary>The part of an axis-aligned segment (from a to e) inside a box (its sides included), as distances along it.</summary>
        static bool Clip(Vector2 a, Vector2 e, Box b, out float t0, out float t1, float near = Eps)
        {
            t0 = t1 = 0f;
            Vector2 d = e - a;
            float len = d.magnitude;
            if (len < 1e-6f) return false;
            Vector2 u = d / len;
            bool alongX = Mathf.Abs(u.x) > 0.5f;
            float across = alongX ? a.y : a.x;
            if (across < (alongX ? b.z0 : b.x0) - near || across > (alongX ? b.z1 : b.x1) + near) return false;
            float s = alongX ? a.x : a.y, ds = alongX ? u.x : u.y;
            float ta = ((alongX ? b.x0 : b.z0) - s) / ds, tb = ((alongX ? b.x1 : b.z1) - s) / ds;
            t0 = Mathf.Max(0f, Mathf.Min(ta, tb));
            t1 = Mathf.Min(len, Mathf.Max(ta, tb));
            return t1 > t0 + 1e-4f;
        }

        // ------------------------------------------------------------------ walls

        sealed class Piece
        {
            public List<Vector2> points = new List<Vector2>();
            public bool closed;
            public float s0, s1; // along the room's loop (s1 may pass its length)
        }

        static void Walls(BuilderRoom r, List<BuilderRoom> older, List<BuilderRoom> all)
        {
            var h = Half(r);
            // the centre line, counter-clockwise: the fronts face out
            var loop = new[] { new Vector2(-h.x, -h.y), new Vector2(h.x, -h.y), new Vector2(h.x, h.y), new Vector2(-h.x, h.y) };
            var start = new float[5];
            for (int i = 0; i < 4; i++) start[i + 1] = start[i] + (loop[(i + 1) % 4] - loop[i]).magnitude;
            float total = start[4];
            Vector2 At(float s)
            {
                s = Mathf.Repeat(s, total);
                int i = 0;
                while (i < 3 && s > start[i + 1]) i++;
                return Vector2.Lerp(loop[i], loop[(i + 1) % 4], (s - start[i]) / (start[i + 1] - start[i]));
            }

            // what lies on or inside an older room is cut away
            var cuts = new List<Vector2>();
            foreach (var o in older)
                if (In(r, o, 0f, out var box))
                {
                    // a side within a wall's thickness of the older room's wall (not lined up exactly) still merges into it
                    float near = Mathf.Max(Eps, (r.thickness + o.thickness) * 0.5f);
                    for (int i = 0; i < 4; i++)
                        if (Clip(loop[i], loop[(i + 1) % 4], box, out float t0, out float t1, near)) cuts.Add(new Vector2(start[i] + t0, start[i] + t1));
                }
            cuts.Sort((a, b) => a.x.CompareTo(b.x));
            var merged = new List<Vector2>();
            foreach (var c in cuts)
                if (merged.Count > 0 && c.x <= merged[merged.Count - 1].y + 1e-4f) merged[merged.Count - 1] = new Vector2(merged[merged.Count - 1].x, Mathf.Max(merged[merged.Count - 1].y, c.y));
                else merged.Add(c);

            var pieces = new List<Piece>();
            if (merged.Count == 0) pieces.Add(new Piece { points = loop.ToList(), closed = true, s0 = 0f, s1 = total });
            else
                for (int k = 0; k < merged.Count; k++)
                {
                    float s0 = merged[k].y, s1 = k + 1 < merged.Count ? merged[k + 1].x : merged[0].x + total;
                    if (s1 - s0 < r.thickness + 0.05f) continue; // a stub that would stick out of the wall it meets
                    var p = new Piece { s0 = s0, s1 = s1 };
                    p.points.Add(At(s0));
                    for (int i = 0; i < 8; i++)
                    {
                        float corner = start[i % 4] + (i >= 4 ? total : 0f);
                        if (corner > s0 + 1e-4f && corner < s1 - 1e-4f) p.points.Add(loop[i % 4]);
                    }
                    p.points.Add(At(s1));
                    pieces.Add(p);
                }

            // the walls: one per piece, the first one kept as the others' pattern
            var walls = new List<BuilderWall>();
            // an array's copies of a wall are the array's, not more walls of the room (it would take them apart)
            foreach (Transform c in r.transform) if (c.TryGetComponent<BuilderWall>(out var w) && !c.TryGetComponent<BuilderArrayCopy>(out _)) walls.Add(w);
            var openings = new List<BuilderOpening>();
            foreach (var w in walls)
                foreach (Transform c in w.transform)
                    if (c.TryGetComponent<BuilderOpening>(out var o)) openings.Add(o);
            bool changed = r.hidden.RemoveAll(o => o == null) > 0;
            foreach (var o in r.hidden) if (!openings.Contains(o)) openings.Add(o);
            // one kept hidden under the room that the list lost (an undo puts the list back, not where the opening was moved)
            foreach (Transform c in r.transform)
                if (c.TryGetComponent<BuilderOpening>(out var o) && !openings.Contains(o)) { openings.Add(o); r.hidden.Add(o); }
            while (walls.Count < Mathf.Max(1, pieces.Count)) walls.Add(NewPart<BuilderWall>(r, "Wall", walls.Count > 0 ? walls[0] : null));

            for (int k = 0; k < pieces.Count; k++)
            {
                var w = walls[k];
                var spans = new List<Vector2>();
                float along = 0f;
                var pts = pieces[k].points;
                int n = pieces[k].closed ? pts.Count : pts.Count - 1;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = pts[i], e = pts[(i + 1) % pts.Count], d = (e - a).normalized, front = new Vector2(d.y, -d.x) * (r.thickness * 0.5f + 0.02f);
                    foreach (var o in all)
                        if (o != r && In(r, o, 0f, out var box) && Clip(a + front, e + front, box, out float t0, out float t1))
                            spans.Add(new Vector2(along + t0, along + t1));
                    along += (e - a).magnitude;
                }
                changed |= Set(w, pts, pieces[k].closed, r.thickness, spans);
            }
            if (pieces.Count == 0 && walls[0].gameObject.activeSelf) { walls[0].gameObject.SetActive(false); changed = true; }

            // each opening goes to the piece it is on; one on a part cut away is kept hidden in the room
            foreach (var o in openings)
            {
                Vector3 l = r.transform.InverseTransformPoint(o.transform.position);
                Vector2 q = new Vector2(l.x, l.z);
                float best = float.MaxValue, s = 0f;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 a = loop[i], e = loop[(i + 1) % 4];
                    float t = Mathf.Clamp(Vector2.Dot(q - a, (e - a).normalized), 0f, (e - a).magnitude);
                    float dist = (a + (e - a).normalized * t - q).magnitude;
                    if (dist < best) { best = dist; s = start[i] + t; }
                }
                // it must fit on the piece, clear of the walls its ends meet: else it is kept hidden, not pushed along
                float half = o.width * 0.5f + (o.trim ? o.trimWidth : 0f) + r.thickness * 0.5f + 0.05f;
                bool Fits(Piece p, float at) => at - half >= p.s0 && at + half <= p.s1;
                int on = pieces.FindIndex(p => p.closed || Fits(p, s) || Fits(p, s + total));
                if (on >= 0)
                {
                    if (o.transform.parent != walls[on].transform) { o.transform.SetParent(walls[on].transform, true); changed = true; }
                    if (r.hidden.Remove(o)) { o.gameObject.SetActive(true); changed = true; }
                }
                else if (!r.hidden.Contains(o) || o.gameObject.activeSelf || o.transform.parent != r.transform)
                {
                    o.transform.SetParent(r.transform, true);
                    o.gameObject.SetActive(false);
                    if (!r.hidden.Contains(o)) r.hidden.Add(o);
                    changed = true;
                }
            }
            // walls no piece needs go; what else is on them stays with the first
            for (int k = Mathf.Max(1, pieces.Count); k < walls.Count; k++)
            {
                // (its generated colliders go with it)
                foreach (var c in walls[k].transform.Cast<Transform>().ToList()) if (c.name != SimpleColliders.Name) c.SetParent(walls[0].transform, true);
                Object.DestroyImmediate(walls[k].gameObject);
                changed = true;
            }
            if (changed) Changed(r);
        }

        /// <summary>A new part on the room, a copy of the pattern's settings (its shape is set after).</summary>
        static T NewPart<T>(BuilderRoom r, string name, T pattern) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(r.transform, false);
            var p = go.AddComponent<T>();
            if (pattern != null)
            {
                EditorUtility.CopySerialized(pattern, p);
                go.name = pattern.name;
                go.layer = pattern.gameObject.layer;
                go.isStatic = pattern.gameObject.isStatic;
            }
            return p;
        }

        static bool Set(BuilderWall w, List<Vector2> pts, bool closed, float thickness, List<Vector2> spans)
        {
            bool changed = false;
            if (!Same(w.points, pts) || w.closed != closed || w.thickness != thickness || w.alignment != WallAlignment.Center || !w.autoJoin || !spans.SequenceEqual(w.insideSpans))
            {
                w.points = pts.Select(p => new PlanPoint(p)).ToList();
                w.closed = closed;
                w.thickness = thickness;
                w.alignment = WallAlignment.Center;
                w.autoJoin = true;
                w.insideSpans = spans;
                w.signature = "";
                EditorUtility.SetDirty(w);
                changed = true;
            }
            changed |= Home(w.transform);
            if (!w.gameObject.activeSelf) { w.gameObject.SetActive(true); changed = true; }
            return changed;
        }

        static bool Same(List<PlanPoint> have, List<Vector2> want) =>
            have.Count == want.Count && have.Select(p => p.position).SequenceEqual(want) && have.All(p => p.radius == 0f);

        /// <summary>Puts a part on its room's origin.</summary>
        static bool Home(Transform t)
        {
            if (t.localPosition == Vector3.zero && t.localRotation == Quaternion.identity && t.localScale == Vector3.one) return false;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one;
            return true;
        }

        static void Changed(Component c)
        {
            EditorUtility.SetDirty(c);
            if (c.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
        }

        // ------------------------------------------------------------------ floors

        static void Floors(BuilderRoom r, List<BuilderRoom> older)
        {
            var h = Half(r) + Vector2.one * r.thickness * 0.5f; // to the walls' outer face
            var own = new Box { x0 = -h.x, x1 = h.x, z0 = -h.y, z1 = h.y };
            var boxes = new List<Box>();
            foreach (var o in older) if (In(r, o, o.thickness * 0.5f, out var b)) boxes.Add(b);
            var outlines = Region(own, boxes, false);

            var floors = new List<BuilderFloor>();
            foreach (Transform c in r.transform) if (c.TryGetComponent<BuilderFloor>(out var f) && !c.TryGetComponent<BuilderArrayCopy>(out _)) floors.Add(f);
            while (floors.Count < Mathf.Max(1, outlines.Count)) floors.Add(NewPart<BuilderFloor>(r, "Floor", floors.Count > 0 ? floors[0] : null));
            bool changed = false;
            for (int k = 0; k < outlines.Count; k++)
            {
                var f = floors[k];
                if (!Same(f.points, outlines[k]))
                {
                    f.points = outlines[k].Select(p => new PlanPoint(p)).ToList();
                    f.signature = "";
                    EditorUtility.SetDirty(f);
                    changed = true;
                }
                changed |= Home(f.transform);
                if (!f.gameObject.activeSelf) { f.gameObject.SetActive(true); changed = true; }
            }
            if (outlines.Count == 0 && floors[0].gameObject.activeSelf) { floors[0].gameObject.SetActive(false); changed = true; }
            for (int k = Mathf.Max(1, outlines.Count); k < floors.Count; k++)
            {
                foreach (var c in floors[k].transform.Cast<Transform>().ToList()) if (c.name != SimpleColliders.Name) c.SetParent(floors[0].transform, true);
                Object.DestroyImmediate(floors[k].gameObject);
                changed = true;
            }
            if (changed) Changed(r);
        }

        /// <summary>
        /// The outlines (counter-clockwise) of a box less some boxes (<paramref name="union"/> false), or of the boxes together
        /// (true, the box is then only the first of them): one outline when it is one piece without holes, else rectangles.
        /// </summary>
        static List<List<Vector2>> Region(Box own, List<Box> boxes, bool union, bool rectangles = false)
        {
            var xs = new List<float> { own.x0, own.x1 };
            var zs = new List<float> { own.z0, own.z1 };
            foreach (var b in boxes) { xs.Add(b.x0); xs.Add(b.x1); zs.Add(b.z0); zs.Add(b.z1); }
            float lx = union ? xs.Min() : own.x0, hx = union ? xs.Max() : own.x1, lz = union ? zs.Min() : own.z0, hz = union ? zs.Max() : own.z1;
            xs = Steps(xs, lx, hx);
            zs = Steps(zs, lz, hz);
            int nx = xs.Count - 1, nz = zs.Count - 1;
            var keep = new bool[nx, nz];
            int count = 0;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    var c = new Vector2((xs[i] + xs[i + 1]) * 0.5f, (zs[j] + zs[j + 1]) * 0.5f);
                    bool inBox = boxes.Any(b => b.Contains(c));
                    keep[i, j] = union ? inBox || own.Contains(c) : !inBox;
                    if (keep[i, j]) count++;
                }
            var result = new List<List<Vector2>>();
            if (count == 0) return result;
            if (count == nx * nz)
            {
                result.Add(new List<Vector2> { new Vector2(xs[0], zs[0]), new Vector2(xs[nx], zs[0]), new Vector2(xs[nx], zs[nz]), new Vector2(xs[0], zs[nz]) });
                return result;
            }
            bool K(int i, int j) => i >= 0 && j >= 0 && i < nx && j < nz && keep[i, j];
            // the cells' outer edges, counter-clockwise round the kept cells
            var next = new Dictionary<(int, int), (int, int)>();
            bool simple = !rectangles;
            void Edge((int, int) a, (int, int) b) { if (next.ContainsKey(a)) simple = false; else next[a] = b; }
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    if (!keep[i, j]) continue;
                    if (!K(i, j - 1)) Edge((i, j), (i + 1, j));
                    if (!K(i + 1, j)) Edge((i + 1, j), (i + 1, j + 1));
                    if (!K(i, j + 1)) Edge((i + 1, j + 1), (i, j + 1));
                    if (!K(i - 1, j)) Edge((i, j + 1), (i, j));
                }
            if (simple)
            {
                var first = next.Keys.First();
                var loop = new List<(int, int)>();
                var at = first;
                do { loop.Add(at); at = next[at]; } while (at != first && loop.Count <= next.Count);
                if (loop.Count == next.Count)
                {
                    // corners only (no points along a straight side)
                    var pts = new List<Vector2>();
                    for (int i = 0; i < loop.Count; i++)
                    {
                        var (pa, pb) = (loop[(i + loop.Count - 1) % loop.Count], loop[(i + 1) % loop.Count]);
                        var c = loop[i];
                        bool straight = (pa.Item1 == c.Item1 && c.Item1 == pb.Item1) || (pa.Item2 == c.Item2 && c.Item2 == pb.Item2);
                        if (!straight) pts.Add(new Vector2(xs[c.Item1], zs[c.Item2]));
                    }
                    result.Add(pts);
                    return result;
                }
            }
            if (union) return result; // a roof needs one outline: the caller falls back
            // rectangles: runs along x, joined with the same run in the next row
            var used = new bool[nx, nz];
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    if (!keep[i, j] || used[i, j]) continue;
                    int i1 = i;
                    while (i1 + 1 < nx && keep[i1 + 1, j] && !used[i1 + 1, j]) i1++;
                    int j1 = j;
                    while (j1 + 1 < nz && Enumerable.Range(i, i1 - i + 1).All(k => keep[k, j1 + 1] && !used[k, j1 + 1])) j1++;
                    for (int a = i; a <= i1; a++) for (int b = j; b <= j1; b++) used[a, b] = true;
                    result.Add(new List<Vector2> { new Vector2(xs[i], zs[j]), new Vector2(xs[i1 + 1], zs[j]), new Vector2(xs[i1 + 1], zs[j1 + 1]), new Vector2(xs[i], zs[j1 + 1]) });
                }
            return result;
        }

        /// <summary>The cut lines between lo and hi, sorted, without near repeats.</summary>
        static List<float> Steps(List<float> v, float lo, float hi)
        {
            var r = new List<float>();
            foreach (float x in v.Select(x => Mathf.Clamp(x, lo, hi)).OrderBy(x => x))
                if (r.Count == 0 || x - r[r.Count - 1] > 1e-4f) r.Add(x);
            return r;
        }

        // ------------------------------------------------------------------ roofs

        static void Roofs(List<BuilderRoom> rooms, System.Func<BuilderRoom, List<BuilderRoom>> nearOf)
        {
            var roofs = new List<BuilderRoof>();
            foreach (var r in rooms)
                foreach (Transform c in r.transform)
                    if (c.TryGetComponent<BuilderRoof>(out var rf)) roofs.Add(rf);
            var pattern = roofs.FirstOrDefault();
            var with = rooms.Where(r => r.roof).ToList();
            // rooms with a roof that touch: one roof
            var group = with.Select((r, i) => i).ToArray();
            int Find(int i) => group[i] == i ? i : group[i] = Find(group[i]);
            var at = new Dictionary<BuilderRoom, int>();
            for (int i = 0; i < with.Count; i++) at[with[i]] = i;
            for (int i = 0; i < with.Count; i++)
                foreach (var o in nearOf(with[i]))
                {
                    if (!at.TryGetValue(o, out int j) || j <= i) continue;
                    var hi = Half(with[i]) + Vector2.one * (with[i].thickness * 0.5f + Eps);
                    if (In(with[i], with[j], with[j].thickness * 0.5f, out var b) && b.x0 <= hi.x && b.x1 >= -hi.x && b.z0 <= hi.y && b.z1 >= -hi.y)
                        group[Find(j)] = Find(i);
                }
            var used = new HashSet<BuilderRoof>();
            foreach (var g in Enumerable.Range(0, with.Count).GroupBy(Find))
            {
                var members = g.Select(i => with[i]).ToList();
                var owner = members[0]; // the oldest
                var roof = roofs.FirstOrDefault(rf => rf.transform.parent == owner.transform && !used.Contains(rf))
                           ?? roofs.FirstOrDefault(rf => members.Any(m => rf.transform.parent == m.transform) && !used.Contains(rf));
                bool changed = false;
                if (roof == null)
                {
                    roof = NewPart<BuilderRoof>(owner, "Roof", pattern);
                    if (pattern == null) roof.type = RoofType.Gable;
                    changed = true;
                }
                used.Add(roof);
                if (roof.transform.parent != owner.transform) { roof.transform.SetParent(owner.transform, false); changed = true; }
                // its outline: every member's outer face together
                var h = Half(owner) + Vector2.one * owner.thickness * 0.5f;
                var own = new Box { x0 = -h.x, x1 = h.x, z0 = -h.y, z1 = h.y };
                var boxes = new List<Box>();
                foreach (var m in members.Skip(1)) if (In(owner, m, m.thickness * 0.5f, out var b)) boxes.Add(b);
                var outline = Region(own, boxes, true).FirstOrDefault()
                              ?? new List<Vector2> { new Vector2(own.x0, own.z0), new Vector2(own.x1, own.z0), new Vector2(own.x1, own.z1), new Vector2(own.x0, own.z1) };
                var firstWall = owner.transform.Cast<Transform>().Select(c => c.GetComponent<BuilderWall>()).FirstOrDefault(w => w != null);
                float top = firstWall != null ? BuilderSystem.WallHeight(firstWall) + firstWall.baseOffset : 2.8f;
                if (!Same(roof.points, outline) || roof.wall != null || roof.gableThickness != owner.thickness)
                {
                    roof.points = outline.Select(p => new PlanPoint(p)).ToList();
                    roof.wall = null;
                    roof.gableThickness = owner.thickness;
                    roof.signature = "";
                    changed = true;
                }
                var t = roof.transform;
                if (t.localPosition != new Vector3(0f, top, 0f) || t.localRotation != Quaternion.identity)
                {
                    t.localPosition = new Vector3(0f, top, 0f);
                    t.localRotation = Quaternion.identity;
                    changed = true;
                }
                if (!roof.gameObject.activeSelf) { roof.gameObject.SetActive(true); changed = true; }
                if (changed) { Changed(roof); Changed(owner); }
            }
            // roofs no group needs: what is on them (windows, chimneys) goes to the roof over their room, else with them
            foreach (var rf in roofs)
            {
                if (used.Contains(rf)) continue;
                var room = rf.transform.parent.GetComponent<BuilderRoom>();
                var to = used.FirstOrDefault(u => room != null && room.roof && Find(with.IndexOf(room)) == Find(with.IndexOf(u.transform.parent.GetComponent<BuilderRoom>())));
                if (to != null) foreach (var c in rf.transform.Cast<Transform>().ToList()) c.SetParent(to.transform, true);
                var scene = rf.gameObject.scene;
                Object.DestroyImmediate(rf.gameObject);
                if (scene.IsValid()) EditorSceneManager.MarkSceneDirty(scene);
            }
        }
            // ------------------------------------------------------------------ lean-to roofs

        const string LeanToName = "Lean-to Roofs";

        /// <summary>The room a roof belongs to (its own roof, or one of its lean-tos), whose walls give its outline and gable thickness; else null.</summary>
        internal static BuilderRoom RoofOwner(BuilderRoof roof)
        {
            var p = roof != null ? roof.transform.parent : null;
            if (p != null && p.name == LeanToName) p = p.parent;
            return p != null ? p.GetComponent<BuilderRoom>() : null;
        }

        /// <summary>
        /// A room without a roof of its own whose top a room on the level above covers only in part: the rest gets roofs that
        /// slope down and away from the walls above (one per rectangle of it), under a child of the room.
        /// </summary>
        static void LeanTos(BuilderRoom r)
        {
            var holder = r.transform.Find(LeanToName);
            var have = holder != null ? holder.Cast<Transform>().Select(c => c.GetComponent<BuilderRoof>()).Where(c => c != null).ToList() : new List<BuilderRoof>();
            var pieces = new List<(List<Vector2> outline, int high)>();
            var level = r.transform.parent != null ? r.transform.parent.GetComponent<BuildingLevel>() : null;
            var building = level != null ? level.Building : null;
            if (!r.roof && building != null)
            {
                var levels = building.GetLevels();
                int at = levels.IndexOf(level);
                var above = new List<Box>();
                if (at >= 0 && at + 1 < levels.Count)
                {
                    var mine = Reach(r);
                    foreach (var o in Rooms(levels[at + 1].transform))
                        if (mine.Overlaps(Reach(o)) && In(r, o, o.thickness * 0.5f, out var b, true)) above.Add(b);
                }
                var h = Half(r) + Vector2.one * r.thickness * 0.5f;
                var own = new Box { x0 = -h.x, x1 = h.x, z0 = -h.y, z1 = h.y };
                // only where a room above stands over part of it: a room with nothing above keeps its own roof setting
                if (above.Any(b => b.x0 < own.x1 && b.x1 > own.x0 && b.z0 < own.z1 && b.z1 > own.z0))
                    foreach (var rect in Region(own, above, false, true))
                    {
                        // the high side is the one against a room above
                        float x0 = rect.Min(p => p.x), x1 = rect.Max(p => p.x), z0 = rect.Min(p => p.y), z1 = rect.Max(p => p.y);
                        var mids = new[] { new Vector2((x0 + x1) * 0.5f, z0 - 0.05f), new Vector2(x1 + 0.05f, (z0 + z1) * 0.5f), new Vector2((x0 + x1) * 0.5f, z1 + 0.05f), new Vector2(x0 - 0.05f, (z0 + z1) * 0.5f) };
                        var len = new[] { x1 - x0, z1 - z0, x1 - x0, z1 - z0 };
                        int high = Enumerable.Range(0, 4).Where(i => above.Any(b => b.Contains(mids[i]))).OrderByDescending(i => len[i]).DefaultIfEmpty(-1).First();
                        if (high < 0) continue;
                        pieces.Add((new List<Vector2> { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) }, high));
                    }
            }
            bool changed = false;
            if (pieces.Count > 0 && holder == null)
            {
                holder = new GameObject(LeanToName).transform;
                holder.SetParent(r.transform, false);
                changed = true;
            }
            var firstWall = r.transform.Cast<Transform>().Select(c => c.GetComponent<BuilderWall>()).FirstOrDefault(w => w != null);
            float top = firstWall != null ? BuilderSystem.WallHeight(firstWall) + firstWall.baseOffset : 2.8f;
            for (int k = 0; k < pieces.Count; k++)
            {
                BuilderRoof roof;
                if (k < have.Count) roof = have[k];
                else
                {
                    var go = new GameObject("Lean-to Roof");
                    go.transform.SetParent(holder, false);
                    roof = go.AddComponent<BuilderRoof>();
                    roof.type = RoofType.Shed;
                    roof.pitch = 20f;
                    roof.overhang = 0.3f;
                    roof.gutters = true;
                    roof.thickness = 0.12f;
                    have.Add(roof);
                    changed = true;
                }
                var (outline, high) = pieces[k];
                // the outline starts at the low side, so the shed rises towards the walls above; that side stops short of
                // them by the overhang, which brings it back to their face
                var c = new List<Vector2>(outline);
                float o = roof.overhang;
                if (high == 0) { c[0] += new Vector2(0, o); c[1] += new Vector2(0, o); }
                if (high == 1) { c[1] -= new Vector2(o, 0); c[2] -= new Vector2(o, 0); }
                if (high == 2) { c[2] -= new Vector2(0, o); c[3] -= new Vector2(0, o); }
                if (high == 3) { c[3] += new Vector2(o, 0); c[0] += new Vector2(o, 0); }
                int low = (high + 2) % 4;
                var pts = Enumerable.Range(0, 4).Select(i => c[(low + i) % 4]).ToList();
                if (!Same(roof.points, pts) || roof.type != RoofType.Shed || roof.turn || roof.wall != null)
                {
                    roof.points = pts.Select(p => new PlanPoint(p)).ToList();
                    roof.type = RoofType.Shed;
                    roof.turn = false;
                    roof.wall = null;
                    roof.gableThickness = r.thickness;
                    roof.signature = "";
                    Changed(roof);
                    changed = true;
                }
                var t = roof.transform;
                if (t.localPosition != new Vector3(0f, top, 0f) || t.localRotation != Quaternion.identity)
                {
                    t.localPosition = new Vector3(0f, top, 0f);
                    t.localRotation = Quaternion.identity;
                    changed = true;
                }
            }
            for (int k = pieces.Count; k < have.Count; k++) { Object.DestroyImmediate(have[k].gameObject); changed = true; }
            if (pieces.Count == 0 && holder != null && holder.childCount == 0) { Object.DestroyImmediate(holder.gameObject); changed = true; }
            if (changed) Changed(r);
        }

    }
}
