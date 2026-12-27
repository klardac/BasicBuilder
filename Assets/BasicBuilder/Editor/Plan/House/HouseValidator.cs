using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Area = BasicBuilder.EditorTools.HouseOps.Area;
using RoomKind = BasicBuilder.EditorTools.HouseOps.RoomKind;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Checks a house written into a plan (M5.1/M5.3), before it goes into the scene: the plan is sound, every door it was
    /// given is really there, and a person 0.3 m round can walk from the front door to every room of every storey, through
    /// the doors and up the stairs, never through a bedroom or the bathroom (as 2.43's house check: each area's floor less
    /// the stairs too low to walk under and the stairwells falls apart in pieces; a door joins the pieces on its sides
    /// when its leaf can swing to one of them, stairs the piece at their foot with the one at their top).
    /// </summary>
    internal static class HouseValidator
    {
        const float R = 0.3f, Step = 0.1f;

        /// <summary>Null when the house can be built; else what is wrong (the rooms that cannot be reached).</summary>
        public static string Check(HouseLayout L, BuildingPlan p)
        {
            var problems = new List<string>();
            if (!BuildingPlanOps.Validate(p, problems)) return "The plan is not sound: " + string.Join("; ", problems);
            foreach (var s in L.storeys)
                foreach (var h in s.openings)
                    if (h.id.IsNone || !p.openings.Exists(o => o.id == h.id)) return "A door was not made.";
            var missing = Unreached(L, p);
            return missing.Count == 0 ? null : "no way in to " + string.Join(", ", missing);
        }

        static List<string> Unreached(HouseLayout L, BuildingPlan p)
        {
            var areas = L.areas;
            float t = L.options.thickness;
            var f = L.frame;
            // too low to walk under, and the stairwells (front's plan)
            var blocked = new List<(int level, Rect r)>();
            foreach (var fl in L.flights)
            {
                blocked.Add((fl.level, fl.low));
                var well = HouseLayoutSolver.Well(L, p, L.storeys[fl.level + 1].level);
                if (well.width > 0f) blocked.Add((fl.level + 1, well));
            }
            bool Shut((int level, Area a, int piece) n) { var k = Kind(L, n.level, n.a); return k == RoomKind.Bedroom || k == RoomKind.Bathroom || k == RoomKind.Ensuite; }
            bool Suite((int level, Area a, int piece) n) => Kind(L, n.level, n.a) == RoomKind.Ensuite;

            var grids = new Dictionary<(int, Area), (Rect box, int nx, int ny, int[] piece)>();
            (Rect box, int nx, int ny, int[] piece) Cells(int li, Area a)
            {
                if (grids.TryGetValue((li, a), out var g)) return g;
                var inside = HouseOps.Inside(a, t);
                var box = Rect.MinMaxRect(inside.xMin + R, inside.yMin + R, Mathf.Max(inside.xMin + R, inside.xMax - R), Mathf.Max(inside.yMin + R, inside.yMax - R));
                int nx = Mathf.FloorToInt(box.width / Step) + 1, ny = Mathf.FloorToInt(box.height / Step) + 1;
                var piece = new int[nx * ny];
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        var q = new Vector2(box.xMin + i * Step, box.yMin + j * Step);
                        piece[j * nx + i] = blocked.Exists(x => x.level == li && HouseOps.Grow(x.r, R).Contains(q)) ? -1 : 0;
                    }
                int next = 0;
                for (int s = 0; s < piece.Length; s++)
                {
                    if (piece[s] != 0) continue;
                    piece[s] = ++next;
                    var stack = new Stack<int>();
                    stack.Push(s);
                    while (stack.Count > 0)
                    {
                        int c = stack.Pop(), ci = c % nx, cj = c / nx;
                        foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        {
                            int ni = ci + di, nj = cj + dj;
                            if (ni < 0 || nj < 0 || ni >= nx || nj >= ny || piece[nj * nx + ni] != 0) continue;
                            piece[nj * nx + ni] = next;
                            stack.Push(nj * nx + ni);
                        }
                    }
                }
                grids[(li, a)] = g = (box, nx, ny, piece);
                return g;
            }
            // the piece a point (front's plan) stands in on a level: the nearest open cell within 0.2 m, or none
            (int, Area, int)? At(int li, Vector2 q)
            {
                var a = HouseOps.AreaAt(areas, q);
                if (a == null) return null;
                var g = Cells(li, a);
                int ci = Mathf.RoundToInt((q.x - g.box.xMin) / Step), cj = Mathf.RoundToInt((q.y - g.box.yMin) / Step);
                for (int r = 0; r <= 2; r++)
                    for (int dj = -r; dj <= r; dj++)
                        for (int di = -r; di <= r; di++)
                        {
                            int i = Mathf.Clamp(ci + di, 0, g.nx - 1), j = Mathf.Clamp(cj + dj, 0, g.ny - 1);
                            var c = new Vector2(g.box.xMin + i * Step, g.box.yMin + j * Step);
                            if ((c - q).magnitude <= 0.2f + R && g.piece[j * g.nx + i] > 0) return (li, a, g.piece[j * g.nx + i]);
                        }
                return null;
            }
            // a door: its two sides, when its leaf has room to swing to one of them (no flight too low or stairwell there)
            ((int, Area, int)? a, (int, Area, int)? b) Through(HouseOpening o)
            {
                Vector2 q = o.Point, n = o.Normal, s = new Vector2(-n.y, n.x);
                var po = p.openings.Find(x => x.id == o.id);
                float w = Mathf.Max(0.6f, po.width);
                int li = o.level;
                bool Swings(float side)
                {
                    for (float d = 0.1f; d <= w; d += 0.1f)
                        for (float k = -0.5f; k <= 0.5f; k += 0.25f)
                        {
                            var c = q + n * (side * d) + s * (k * w);
                            if (blocked.Exists(x => x.level == li && x.r.Contains(c))) return false;
                        }
                    return true;
                }
                if (!Swings(1f) && !Swings(-1f)) return (null, null);
                return (At(li, q + n * 0.55f), At(li, q - n * 0.55f));
            }

            var links = new List<((int, Area, int)? a, (int, Area, int)? b)>();
            foreach (var s in L.storeys)
                foreach (var o in s.openings)
                    if (o.door && !o.outside) links.Add(Through(o));
            foreach (var fl in L.flights)
            {
                var spec = PlanGeometry.Stairs(p, fl.stairs);
                var origin = PlanGeometry.StairsOrigin(p, fl.stairs);
                var turn = PlanGeometry.StairsTurn(fl.stairs);
                Vector2 Front(Vector3 local) { var w = origin + turn * local; return f.Front(new Vector2(w.x, w.z)); }
                var bottom = At(fl.level, Front(Vector3.back * 0.6f));
                // where one steps off at the top: straight on, else to the left or the right of the top step
                var lay = StairMesher.Plan(spec);
                var side = Vector3.Cross(Vector3.up, lay.endDir).normalized * (spec.width * 0.5f + 0.45f);
                var back = -lay.endDir * 0.4f;
                (int, Area, int)? top = null;
                foreach (var q in new[] { lay.end + lay.endDir * 0.45f, lay.end + back - side, lay.end + back + side })
                    if ((top = At(fl.level + 1, Front(q))) != null) break;
                links.Add((bottom, top));
            }
            var reached = new HashSet<(int, Area, int)>();
            var entrance = L.storeys[0].entrance;
            if (entrance != null)
            {
                var (a, b) = Through(entrance);
                if (a != null) reached.Add(a.Value);
                if (b != null) reached.Add(b.Value);
            }
            for (bool more = true; more;)
            {
                more = false;
                foreach (var (a, b) in links)
                {
                    if (a == null || b == null) continue;
                    // a bedroom or the bathroom is gone into, never through to another room (but on into its own dressing room)
                    bool fromA = reached.Contains(a.Value) && (!Shut(a.Value) || Suite(b.Value)), fromB = reached.Contains(b.Value) && (!Shut(b.Value) || Suite(a.Value));
                    if (fromA && reached.Add(b.Value) || fromB && reached.Add(a.Value)) more = true;
                }
            }
            var missing = new List<string>();
            for (int li = 0; li < L.storeys.Count; li++)
                for (int k = 0; k < areas.Count; k++)
                    if (!reached.Any(x => x.Item1 == li && x.Item2 == areas[k])) missing.Add($"storey {li + 1} / {L.storeys[li].rooms[k].name}");
            return missing;
        }

        static RoomKind Kind(HouseLayout L, int level, Area a) => L.storeys[level].rooms[L.areas.IndexOf(a)].kind;
    }
}
