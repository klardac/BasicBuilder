using System.Collections.Generic;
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
