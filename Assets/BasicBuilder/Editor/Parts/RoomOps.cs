using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Finds the rooms a level's walls enclose (open walls that meet or cross, and closed walls) and gives each room
    /// without one a floor. The walls' centre lines form a plan graph; its smallest closed faces are the rooms.
    /// </summary>
    internal static class RoomOps
    {
        const float Weld = 0.02f;

        /// <summary>The rooms' outlines (centre lines, counter-clockwise) in the level's plan (x, z).</summary>
        public static List<List<Vector2>> FindRooms(BuildingLevel level)
        {
            var segs = new List<(Vector2 a, Vector2 b)>();
            var lt = level.transform;
            foreach (var w in level.GetComponentsInChildren<BuilderWall>())
            {
                if (!w.isActiveAndEnabled || w.points.Count < 2 || w.GetComponentInParent<BuildingLevel>() != level) continue;
                bool closed = w.closed && w.points.Count >= 3;
                var nodes = PlanOps.ToNodes(w.points, closed);
                var pts = new List<Vector2>();
                foreach (var n in nodes)
                {
                    Vector3 l = lt.InverseTransformPoint(w.transform.TransformPoint(new Vector3(n.p.x, 0f, n.p.y)));
                    pts.Add(new Vector2(l.x, l.z));
                }
                for (int i = 0; i + 1 < pts.Count; i++) segs.Add((pts[i], pts[i + 1]));
                if (closed) segs.Add((pts[pts.Count - 1], pts[0]));
            }
            return Faces(segs);
        }

        /// <summary>Smallest closed faces of a set of segments (split where they cross or touch).</summary>
        internal static List<List<Vector2>> Faces(List<(Vector2 a, Vector2 b)> segs)
        {
            // split every segment at the points where others cross or touch it
            var cuts = new List<List<float>>();
            foreach (var _ in segs) cuts.Add(new List<float> { 0f, 1f });
            for (int i = 0; i < segs.Count; i++)
                for (int j = i + 1; j < segs.Count; j++)
                {
                    var (p, p2) = segs[i];
                    var (q, q2) = segs[j];
                    Vector2 r = p2 - p, s = q2 - q;
                    float denom = Polyline.Cross(r, s);
                    if (Mathf.Abs(denom) > 1e-9f)
                    {
                        float t = Polyline.Cross(q - p, s) / denom, u = Polyline.Cross(q - p, r) / denom;
                        float tt = Weld / Mathf.Max(1e-6f, r.magnitude), uu = Weld / Mathf.Max(1e-6f, s.magnitude);
                        if (t >= -tt && t <= 1f + tt && u >= -uu && u <= 1f + uu)
                        {
                            cuts[i].Add(Mathf.Clamp01(t));
                            cuts[j].Add(Mathf.Clamp01(u));
                        }
                    }
                    // an end lying on the other segment (T joints that stop at a face)
                    foreach (var (end, on, k) in new[] { (q, i, j), (q2, i, j), (p, j, i), (p2, j, i) })
                    {
                        var (a, b) = segs[on];
                        Vector2 ab = b - a;
                        float t = Vector2.Dot(end - a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude);
                        if (t > 0f && t < 1f && (a + ab * t - end).magnitude < Weld + 0.15f) cuts[on].Add(t);
                    }
                }
            // nodes (welded) and undirected edges
            var nodes = new List<Vector2>();
            int Node(Vector2 p)
            {
                for (int i = 0; i < nodes.Count; i++) if ((nodes[i] - p).sqrMagnitude < Weld * Weld) return i;
                nodes.Add(p);
                return nodes.Count - 1;
            }
            var adj = new Dictionary<int, HashSet<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                var c = cuts[i];
                c.Sort();
                var (a, b) = segs[i];
                int prev = -1;
                foreach (float t in c)
                {
                    int n = Node(Vector2.Lerp(a, b, t));
                    if (prev >= 0 && prev != n)
                    {
                        if (!adj.ContainsKey(prev)) adj[prev] = new HashSet<int>();
                        if (!adj.ContainsKey(n)) adj[n] = new HashSet<int>();
                        adj[prev].Add(n);
                        adj[n].Add(prev);
                    }
                    prev = n;
                }
            }
            // half-edge walk: from u -> v, turn to the next edge clockwise from v -> u; bounded faces come out counter-clockwise
            var sorted = new Dictionary<int, List<int>>();
            foreach (var kv in adj)
            {
                var l = new List<int>(kv.Value);
                Vector2 o = nodes[kv.Key];
                l.Sort((x, y) => Angle(nodes[x] - o).CompareTo(Angle(nodes[y] - o)));
                sorted[kv.Key] = l;
            }
            var used = new HashSet<(int, int)>();
            var faces = new List<List<Vector2>>();
            foreach (var kv in sorted)
                foreach (int v0 in kv.Value)
                {
                    int u = kv.Key, v = v0;
                    if (used.Contains((u, v))) continue;
                    var face = new List<int>();
                    int guard = 0;
                    while (!used.Contains((u, v)) && guard++ < 10000)
                    {
                        used.Add((u, v));
                        face.Add(u);
                        var around = sorted[v];
                        int back = around.IndexOf(u);
                        int w = around[(back - 1 + around.Count) % around.Count]; // the next edge clockwise from v -> u
                        u = v; v = w;
                    }
                    if (face.Count < 3) continue;
                    var poly = face.ConvertAll(i => nodes[i]);
                    // drop points in the middle of a straight side
                    for (int i = poly.Count - 1; i >= 0 && poly.Count > 3; i--)
                    {
                        Vector2 a = poly[(i - 1 + poly.Count) % poly.Count], b = poly[i], cc = poly[(i + 1) % poly.Count];
                        if (Mathf.Abs(Polyline.Cross(b - a, cc - b)) < 1e-6f && Vector2.Dot(b - a, cc - b) > 0f) poly.RemoveAt(i);
                    }
                    float area = 0f;
                    for (int i = 0; i < poly.Count; i++) area += Polyline.Cross(poly[i], poly[(i + 1) % poly.Count]);
                    if (area * 0.5f > 0.5f) faces.Add(poly); // bounded rooms of at least half a square metre
                }
            return faces;
        }

        static float Angle(Vector2 d) => Mathf.Atan2(d.y, d.x);

        /// <summary>
        /// Gives every wall face around the room containing <paramref name="inRoom"/> (level plan) the material, as
        /// material zones exactly as long as the room (a face shared with the next room keeps its other part). One undo
        /// step. Returns how many faces were painted.
        /// </summary>
        public static int PaintRoom(BuildingLevel level, Vector2 inRoom, Material material)
        {
            var room = FindRooms(level).Where(r => Inside(inRoom, r)).OrderBy(r => Mathf.Abs(Area(r))).FirstOrDefault(); // the innermost room around the point
            if (room == null) return 0;
            int painted = 0;
            var lt = level.transform;
            foreach (var w in level.GetComponentsInChildren<BuilderWall>())
            {
                if (w.GetComponentInParent<BuildingLevel>() != level) continue;
                var info = BuilderSystem.Describe(w);
                var path = info.path;
                float L = path.Length, y = (info.Bottom + info.Top) * 0.5f;
                if (L < 1e-3f) continue;
                foreach (int side in new[] { 1, -1 })
                {
                    float x = (side > 0 ? info.XFront : info.XBack) + side * 0.05f; // just off the face
                    bool In(float s)
                    {
                        Vector3 p = lt.InverseTransformPoint(w.transform.TransformPoint(path.Position(Mathf.Clamp(s, 0f, L), x, y)));
                        return Inside(new Vector2(p.x, p.z), room);
                    }
                    // runs of the face that look into the room, their ends found to the millimetre
                    const float step = 0.05f;
                    for (float s = 0f; s < L;)
                    {
                        if (!In(s)) { s += step; continue; }
                        float a = s;
                        while (s < L && In(s)) s += step;
                        float b = Mathf.Min(s, L);
                        float a0 = Mathf.Max(0f, a - step), b1 = b;
                        for (int k = 0; k < 14; k++) { float m = (a0 + a) * 0.5f; if (In(m)) a = m; else a0 = m; }
                        if (b < L) { float b0 = b - step; for (int k = 0; k < 14; k++) { float m = (b0 + b1) * 0.5f; if (In(m)) b0 = m; else b1 = m; } b = b0; }
                        if (a <= step * 0.5f) a = 0f;
                        if (b - a < 0.01f) continue;
                        if (painted == 0) Undo.IncrementCurrentGroup();
                        Undo.RecordObject(w, "Paint Room");
                        w.zones.RemoveAll(z => z.back == (side < 0) && z.from < b && z.to > a && z.from >= a - 1e-3f && z.to <= b + 1e-3f);
                        w.zones.Add(new MaterialZone { back = side < 0, from = a, to = b, material = material });
                        painted++;
                    }
                }
            }
            if (painted > 0) { Undo.SetCurrentGroupName("Paint Room"); BuilderSystem.MarkDirty(); }
            return painted;
        }

        /// <summary>A point inside the floor, in its level's plan.</summary>
        public static Vector2 PointIn(BuilderFloor f)
        {
            var pts = f.points.Select(p => p.position).ToList();
            var c = pts.Aggregate(Vector2.zero, (a, b) => a + b) / Mathf.Max(1, pts.Count);
            if (!Inside(c, pts) && pts.Count >= 3)
            {
                // a bent outline: a little inside its first edge
                Vector2 a = pts[0], b = pts[1], n = new Vector2(-(b - a).y, (b - a).x).normalized * 0.05f;
                c = (a + b) * 0.5f + (Inside((a + b) * 0.5f + n, pts) ? n : -n);
            }
            var level = f.GetComponentInParent<BuildingLevel>();
            Vector3 w = f.transform.TransformPoint(new Vector3(c.x, 0f, c.y));
            Vector3 l = level != null ? level.transform.InverseTransformPoint(w) : w;
            return new Vector2(l.x, l.z);
        }

        static float Area(List<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++) a += p[i].x * p[(i + 1) % p.Count].y - p[(i + 1) % p.Count].x * p[i].y;
            return a * 0.5f;
        }

        static bool Inside(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>Adds a floor to every room of the level that has none. Returns how many were added.</summary>
        public static int AddFloors(BuildingLevel level)
        {
            int added = 0;
            var existing = level.GetComponentsInChildren<BuilderFloor>();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (var room in FindRooms(level))
            {
                Vector2 c = Vector2.zero;
                foreach (var p in room) c += p;
                c /= room.Count;
                if (!Shapes.PointInPolygon(c, room.ConvertAll(p => new Node2(p)))) c = (room[0] + room[1] + room[2]) / 3f;
                bool covered = false;
                foreach (var f in existing)
                {
                    Vector3 l = f.transform.InverseTransformPoint(level.transform.TransformPoint(new Vector3(c.x, 0f, c.y)));
                    var outline = PlanOps.ToNodes(f.points, true);
                    if (Shapes.PointInPolygon(new Vector2(l.x, l.z), outline)) { covered = true; break; }
                }
                if (covered) continue;
                var pts = room.ConvertAll(p => new PlanPoint(p, 0f));
                PartOps.CreateFloor(pts, level.transform, "Room Floor");
                added++;
            }
            Undo.SetCurrentGroupName("Add Room Floors");
            Undo.CollapseUndoOperations(group);
            return added;
        }
    }
}
