using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A7 evaluation: the rooms a level's walls enclose, found from their drawn lines, as <see cref="RoomSide"/> lists a
    /// <see cref="PlanRoom"/> could take. Nothing is changed and nothing calls it on its own: Codex decides whether rooms
    /// are found automatically. The walls' lines are split where they meet or cross; each enclosed face of what they make
    /// is a room (a wall that ends inside one is left out of its sides). Rounded corners count as sharp.
    /// </summary>
    internal static class RoomDiscovery
    {
        const float Eps = 1e-3f;

        struct Seg
        {
            public Vector2 a, b;
            public PartId wall, edge;
        }

        struct Half
        {
            public int from, to;
            public int seg;      // the segment it runs along
            public bool forward; // from its edge's start to its end
        }

        /// <summary>The enclosed rooms on <paramref name="level"/>, largest first; each with its floor area (between the lines).</summary>
        public static List<(List<RoomSide> sides, float area)> Find(BuildingPlan p, PartId level)
        {
            var segs = new List<Seg>();
            foreach (var w in p.walls)
            {
                if (w.level != level) continue;
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    if ((b - a).sqrMagnitude > Eps * Eps) segs.Add(new Seg { a = a, b = b, wall = w.id, edge = w.corners[e].edge });
                }
            }

            // every segment split at the points on it: others' ends and crossings
            var nodes = new List<Vector2>();
            int Node(Vector2 q)
            {
                for (int i = 0; i < nodes.Count; i++) if ((nodes[i] - q).sqrMagnitude < Eps * Eps) return i;
                nodes.Add(q);
                return nodes.Count - 1;
            }
            var halves = new List<Half>();
            for (int s = 0; s < segs.Count; s++)
            {
                var g = segs[s];
                Vector2 d = g.b - g.a;
                float len2 = d.sqrMagnitude;
                var cuts = new List<float> { 0f, 1f };
                for (int o = 0; o < segs.Count; o++)
                {
                    if (o == s) continue;
                    var h = segs[o];
                    foreach (var q in new[] { h.a, h.b })
                    {
                        float t = Vector2.Dot(q - g.a, d) / len2;
                        if (t > 1e-4f && t < 1f - 1e-4f && Distance(g.a + d * t, q) < Eps) cuts.Add(t);
                    }
                    if (Cross(g.a, g.b, h.a, h.b, out float tc) && tc > 1e-4f && tc < 1f - 1e-4f) cuts.Add(tc);
                }
                cuts.Sort();
                for (int i = 0; i + 1 < cuts.Count; i++)
                {
                    if (cuts[i + 1] - cuts[i] < 1e-5f) continue;
                    int n0 = Node(g.a + d * cuts[i]), n1 = Node(g.a + d * cuts[i + 1]);
                    if (n0 == n1) continue;
                    halves.Add(new Half { from = n0, to = n1, seg = s, forward = true });
                    halves.Add(new Half { from = n1, to = n0, seg = s, forward = false });
                }
            }

            // out of each node, its half-edges by angle; a face keeps to its left: at each node, the sharpest turn right
            var outOf = new List<int>[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) outOf[i] = new List<int>();
            for (int h = 0; h < halves.Count; h++) outOf[halves[h].from].Add(h);
            float Angle(int h) { var v = nodes[halves[h].to] - nodes[halves[h].from]; return Mathf.Atan2(v.y, v.x); }
            foreach (var list in outOf) list.Sort((x, y) => Angle(x).CompareTo(Angle(y)));
            int Twin(int h) => h ^ 1; // added in pairs
            int Next(int h)
            {
                var list = outOf[halves[h].to];
                int back = list.IndexOf(Twin(h));
                return list[(back - 1 + list.Count) % list.Count]; // clockwise from the way back: the face on the left
            }

            var rooms = new List<(List<RoomSide>, float)>();
            var done = new bool[halves.Count];
            for (int start = 0; start < halves.Count; start++)
            {
                if (done[start]) continue;
                var cycle = new List<int>();
                int h = start;
                while (!done[h]) { done[h] = true; cycle.Add(h); h = Next(h); }
                if (h != start) continue;
                float area = 0f;
                foreach (int c in cycle) { Vector2 a = nodes[halves[c].from], b = nodes[halves[c].to]; area += a.x * b.y - b.x * a.y; }
                area *= 0.5f;
                if (area <= 1e-4f) continue; // the outside (clockwise), or nothing

                // a wall that ends inside: run along both ways, so left out
                var on = new HashSet<int>(cycle);
                var sides = new List<RoomSide>();
                foreach (int c in cycle)
                {
                    if (on.Contains(Twin(c))) continue;
                    var g = segs[halves[c].seg];
                    var side = new RoomSide { wall = g.wall, edge = g.edge, left = halves[c].forward };
                    if (sides.Count > 0 && Same(sides[sides.Count - 1], side)) continue; // pieces of one edge
                    sides.Add(side);
                }
                while (sides.Count > 1 && Same(sides[0], sides[sides.Count - 1])) sides.RemoveAt(sides.Count - 1);
                if (sides.Count >= 3) rooms.Add((sides, area));
            }
            rooms.Sort((x, y) => y.Item2.CompareTo(x.Item2));
            return rooms;
        }

        static bool Same(RoomSide a, RoomSide b) => a.wall == b.wall && a.edge == b.edge && a.left == b.left;

        static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;

        // where segment a-b properly crosses c-d, as a share of a-b
        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t)
        {
            t = 0f;
            Vector2 r = b - a, s = d - c;
            float den = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(den) < 1e-9f) return false;
            Vector2 ac = c - a;
            t = (ac.x * s.y - ac.y * s.x) / den;
            float u = (ac.x * r.y - ac.y * r.x) / den;
            return u > 1e-4f && u < 1f - 1e-4f;
        }

        /// <summary>Whether the plan already has a room with these sides (in any order).</summary>
        public static bool Known(BuildingPlan p, List<RoomSide> sides)
        {
            foreach (var r in p.rooms)
            {
                if (r.sides.Count != sides.Count) continue;
                bool all = true;
                foreach (var s in sides) if (!r.sides.Exists(x => Same(x, s))) { all = false; break; }
                if (all) return true;
            }
            return false;
        }
    }
}
