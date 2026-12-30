using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.8: 2.43's Mirror tool on a 3.0 part: a mirrored part of its own (not an array), beside it (a copy) or in its place.
    /// Made as a Mirror array's copy is (doors hinged the other side, stairs turning the other way), then kept. One Undo step.
    /// </summary>
    internal static class PlanMirror
    {
        /// <summary>The part's plan extent and an array step that clears it; false: not a part arrays copy.</summary>
        internal static bool Extent(BuildingPlan p, PartId source, out Vector2 lo, out Vector2 hi, out float step)
        {
            step = 2f;
            lo = hi = Vector2.zero;
            if (BuildingPlanOps.Column(p, source) is PlanColumn c) { step = Mathf.Max(c.width, c.depth) + 1.6f; lo = hi = c.position; return true; }
            if (BuildingPlanOps.Furniture(p, source) is PlanFurniture fu) // M9.8
            {
                BuildingPlanOps.FurniturePlace(p, fu, out var at, out _);
                var half = fu.model != null ? fu.model.size * 0.5f : Vector3.one * 0.5f;
                lo = at - new Vector2(half.x, half.z); hi = at + new Vector2(half.x, half.z);
                step = (fu.model != null ? Mathf.Max(fu.model.size.x, fu.model.size.z) : 1f) + 0.2f;
                return true;
            }
            if (BuildingPlanOps.Stairs(p, source) is PlanStairs st) { step = st.width + 1f; lo = hi = st.position; return true; }
            if (BuildingPlanOps.Wall(p, source) is PlanWall w)
            {
                lo = new Vector2(float.MaxValue, float.MaxValue); hi = -lo;
                foreach (var q in w.corners) { lo = Vector2.Min(lo, q.position); hi = Vector2.Max(hi, q.position); }
                step = Mathf.Max(1f, hi.x - lo.x + 1f);
                return true;
            }
            if (BuildingPlanOps.Railing(p, source) is PlanRailing rl)
            {
                if (rl.points.Count == 0) return true;
                lo = new Vector2(float.MaxValue, float.MaxValue); hi = -lo;
                foreach (var q in rl.points) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                return true;
            }
            return false;
        }

        /// <summary>
        /// The part mirrored across a line along Z (<paramref name="acrossZ"/>: along X): beside it, or through its middle in
        /// its place (it goes). Its id (None: refused, <paramref name="why"/> says why).
        /// </summary>
        public static PartId Mirror(BuildingData d, PartId source, bool inPlace, bool acrossZ, out string why)
        {
            why = null;
            var p = d.Plan;
            if (!PlanArrays.Copies(p, source) || !Extent(p, source, out var lo, out var hi, out float step))
            {
                why = "Walls, stairs, railings and columns can be mirrored.";
                return PartId.None;
            }
            if (inPlace)
            {
                var followers = new List<PartId>();
                BuildingPlanOps.Followers(p, source, followers);
                if (followers.Count > 0 || p.rooms.Exists(r => r.sides.Exists(s => s.wall == source)))
                    why = "Floors, roofs or rooms follow it: mirror a copy, or unlink them first.";
                else if (PlanArrays.Of(p, source).Any())
                    why = "It is an array's source: mirror a copy.";
                else if (BuildingPlanOps.Railing(p, source) is PlanRailing rl && !rl.stairs.IsNone)
                    why = "It follows its stairs: mirror the stairs.";
                if (why != null) return PartId.None;
            }
            Vector2 mid = (lo + hi) * 0.5f;
            float gap = Mathf.Min(step, 2f) * 0.5f;
            var point = inPlace ? new Vector3(mid.x, 0f, mid.y) : acrossZ ? new Vector3(mid.x, 0f, hi.y + gap) : new Vector3(hi.x + gap, 0f, mid.y);
            var normal = acrossZ ? Vector3.forward : Vector3.right;
            var made = PartId.None;
            Undo.IncrementCurrentGroup();
            bool ok = PlanEdits.Edit(d, inPlace ? "Mirror" : "Mirror Copy", q =>
            {
                // its mirror array's copy, alone, made on a copy of the plan
                var tmp = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(q));
                tmp.arrays = new List<PlanArray>();
                var arr = BuildingPlanOps.Array(tmp, BuildingPlanOps.AddArray(tmp, new[] { source }, 2, Vector3.zero));
                arr.type = ArrayType.Mirror; arr.mirrorPoint = point; arr.mirrorNormal = normal;
                var copies = new Dictionary<PartId, ArrayCopy>();
                PlanArrays.Expand(tmp, copies);
                var ids = new HashSet<PartId>(copies.Keys);
                made = copies.FirstOrDefault(kv => kv.Value.source == source).Key;
                if (made.IsNone) return false;
                q.walls.AddRange(tmp.walls.FindAll(x => ids.Contains(x.id)));
                q.openings.AddRange(tmp.openings.FindAll(x => ids.Contains(x.id)));
                q.stairs.AddRange(tmp.stairs.FindAll(x => ids.Contains(x.id)));
                q.railings.AddRange(tmp.railings.FindAll(x => ids.Contains(x.id)));
                q.columns.AddRange(tmp.columns.FindAll(x => ids.Contains(x.id)));
                if (!inPlace) return true;
                // in its place: it goes (with what hangs on it), cutters through it cut the mirrored one
                q.openings.RemoveAll(o => o.wall == source);
                q.walls.RemoveAll(x => x.id == source);
                q.railings.RemoveAll(x => x.id == source || x.stairs == source);
                q.stairs.RemoveAll(x => x.id == source);
                q.columns.RemoveAll(x => x.id == source);
                foreach (var c in q.cutters) for (int k = 0; k < c.targets.Count; k++) if (c.targets[k] == source) c.targets[k] = made;
                return true;
            });
            if (!ok) { why = "That would break the building's plan, so nothing was mirrored."; return PartId.None; }
            PlanMeshes.Build(d);
            DirectEdit.SelectId(d, made);
            return made;
        }

        /// <summary>The Mirror items of a part's menu (copy or in place, across X or Z).</summary>
        internal static void Items(GenericMenu menu, string prefix, BuildingData d, PartId part)
        {
            foreach (var (name, inPlace, acrossZ) in new[] { ("Mirror Copy (Across X)", false, false), ("Mirror Copy (Across Z)", false, true), ("Mirror In Place (Across X)", true, false), ("Mirror In Place (Across Z)", true, true) })
                menu.AddItem(new GUIContent(prefix + name), false, () => { if (Mirror(d, part, inPlace, acrossZ, out var why).IsNone) BuilderToolRouter.Refuse(why); });
        }
    }
}
