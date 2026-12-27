using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>One copy an array makes: its array, its source and where in the array it is.</summary>
    internal readonly struct ArrayCopy
    {
        public readonly PartId array, source;
        public readonly int x, y;
        public ArrayCopy(PartId array, PartId source, int x, int y) { this.array = array; this.source = source; this.x = x; this.y = y; }
    }

    /// <summary>
    /// M7.2: what a building's arrays make. Its plan with every copy added after the parts of its kind (so a part of the plan
    /// keeps its index), made again only when the plan changes: the meshes, colliders, doors and picking are made from it,
    /// the plan itself never holds a copy. A copy's ids are <see cref="PartId.Derive"/>(array, the source's id, x, y).
    /// </summary>
    internal static class PlanArrays
    {
        sealed class Resolution
        {
            public BuildingPlan from;
            public int revision;
            public BuildingPlan plan;
            public readonly Dictionary<PartId, ArrayCopy> copies = new Dictionary<PartId, ArrayCopy>();
        }

        static readonly ConditionalWeakTable<BuildingData, Resolution> resolved = new ConditionalWeakTable<BuildingData, Resolution>();
        static readonly Dictionary<PartId, ArrayCopy> none = new Dictionary<PartId, ArrayCopy>();

        /// <summary>The copy picked last in the Scene view (shown in its array's inspector).</summary>
        internal static PartId Picked;

        static bool Has(BuildingPlan p) => p.arrays != null && p.arrays.Count > 0;

        static Resolution Of(BuildingData d)
        {
            var p = d.Plan;
            var r = resolved.GetOrCreateValue(d);
            if (r.plan != null && r.from == p && r.revision == d.Revision) return r;
            r.from = p;
            r.revision = d.Revision;
            r.copies.Clear();
            r.plan = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            Expand(r.plan, r.copies);
            return r;
        }

        /// <summary>The building's plan with its arrays' copies (the plan itself when it has no array).</summary>
        public static BuildingPlan Resolved(BuildingData d) => d == null || d.Plan == null || !Has(d.Plan) ? d?.Plan : Of(d).plan;

        /// <summary>Every copy of the building's arrays, by its id.</summary>
        public static IReadOnlyDictionary<PartId, ArrayCopy> Copies(BuildingData d) => d == null || d.Plan == null || !Has(d.Plan) ? none : Of(d).copies;

        public static bool CopyOf(BuildingData d, PartId id, out ArrayCopy c)
        {
            c = default;
            return !id.IsNone && Copies(d).TryGetValue(id, out c);
        }

        /// <summary>The index in the plan of the part a picked (kind, index) of the resolved plan is, or is a copy of (-1: none).</summary>
        public static int SourceIndex(BuildingData d, PartKind kind, int index)
        {
            var p = d.Plan;
            if (!Has(p)) return index;
            int count = kind switch
            {
                PartKind.Wall => p.walls.Count, PartKind.Opening => p.openings.Count, PartKind.Stairs => p.stairs.Count,
                PartKind.Railing => p.railings.Count, PartKind.Column => p.columns.Count, _ => int.MaxValue,
            };
            if (index < count) return index;
            var r = Of(d).plan;
            PartId id = kind switch
            {
                PartKind.Wall => r.walls[index].id, PartKind.Opening => r.openings[index].id, PartKind.Stairs => r.stairs[index].id,
                PartKind.Railing => r.railings[index].id, PartKind.Column => r.columns[index].id, _ => PartId.None,
            };
            if (!CopyOf(d, id, out var c)) return -1;
            // a copied wall's opening is a copy of the source wall's opening at the same place in its list
            if (kind == PartKind.Opening)
            {
                var o = r.openings[index];
                var wall = r.walls.Find(w => w.id == o.wall);
                if (wall == null || !CopyOf(d, wall.id, out var wc)) return -1;
                for (int i = 0; i < p.openings.Count; i++)
                    if (p.openings[i].wall == wc.source && PartId.Derive(c.array, p.openings[i].id, c.x, c.y) == id) return i;
                return -1;
            }
            return d.TryFind(c.source, out var part) && part.kind == kind ? part.index : -1;
        }

        /// <summary>Adds every array's copies to <paramref name="p"/> (a copy of a plan: its lists grow).</summary>
        public static void Expand(BuildingPlan p, Dictionary<PartId, ArrayCopy> copies)
        {
            if (!Has(p)) return;
            // the sources as they are, before any copy is added
            var walls = new Dictionary<PartId, PlanWall>();
            foreach (var w in p.walls) walls[w.id] = w;
            var openings = new List<PlanOpening>(p.openings);
            var stairs = new Dictionary<PartId, PlanStairs>();
            foreach (var s in p.stairs) stairs[s.id] = s;
            var railings = new List<PlanRailing>(p.railings);
            var columns = new Dictionary<PartId, PlanColumn>();
            foreach (var c in p.columns) columns[c.id] = c;

            foreach (var a in p.arrays)
            {
                foreach (var (x, y, move, up, mirror) in Slots(a))
                {
                    PartId D(PartId id) => id.IsNone ? id : PartId.Derive(a.id, id, x, y);
                    void Note(PartId id, PartId source) => copies[id] = new ArrayCopy(a.id, source, x, y);
                    float Yaw(float degrees)
                    {
                        if (!mirror) return degrees;
                        var dir = new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));
                        var m = move(dir) - move(Vector2.zero);
                        return Mathf.Atan2(m.x, m.y) * Mathf.Rad2Deg;
                    }
                    foreach (var s in a.sources)
                    {
                        if (columns.TryGetValue(s, out var col))
                        {
                            var c = Clone(col);
                            c.id = D(col.id); c.position = move(col.position); c.rotation = Yaw(col.rotation); c.baseOffset += up;
                            p.columns.Add(c);
                            Note(c.id, s);
                        }
                        else if (stairs.TryGetValue(s, out var st))
                        {
                            var c = Clone(st);
                            c.id = D(st.id); c.position = move(st.position); c.rotation = Yaw(st.rotation); c.baseOffset += up;
                            // mirrored: they turn the other way
                            if (mirror) for (int k = 0; k < c.modules.Count; k++) { var m = c.modules[k]; m.turn = Turned(m.turn); c.modules[k] = m; }
                            p.stairs.Add(c);
                            Note(c.id, s);
                            foreach (var rl in railings)
                            {
                                if (rl.stairs != s) continue;
                                var r = Clone(rl);
                                r.id = D(rl.id); r.stairs = c.id;
                                if (mirror) r.side = r.side == RailingSide.Left ? RailingSide.Right : RailingSide.Left;
                                p.railings.Add(r);
                                Note(r.id, rl.id);
                            }
                        }
                        else if (walls.TryGetValue(s, out var wall))
                        {
                            // shortcut: a wall copy's bottom stays on its level (step up not used), until walls have a base offset
                            var c = Clone(wall);
                            c.id = D(wall.id);
                            var lengths = new Dictionary<PartId, float>();
                            float total = 0f;
                            for (int k = 0; k < c.EdgeCount; k++) { float len = BuildingPlanOps.EdgeLength(c, k); lengths[D(c.corners[k].edge)] = len; total += len; }
                            for (int k = 0; k < c.corners.Count; k++)
                            {
                                var q = c.corners[k];
                                q.id = D(q.id); q.edge = D(q.edge); q.position = move(q.position);
                                c.corners[k] = q;
                            }
                            for (int k = 0; k < c.faces.Count; k++) { var f = c.faces[k]; f.edge = D(f.edge); c.faces[k] = f; }
                            // mirrored: its corners the other way round, so its front stays the side it was (outside stays outside)
                            if (mirror)
                            {
                                Reverse(c);
                                for (int k = 0; k < c.zones.Count; k++) { var z = c.zones[k]; float from = z.from; z.from = Mathf.Max(0f, total - z.to); z.to = Mathf.Max(0f, total - from); c.zones[k] = z; }
                            }
                            p.walls.Add(c);
                            Note(c.id, s);
                            foreach (var o in openings)
                            {
                                if (o.wall != s) continue;
                                var oc = o;
                                oc.id = D(o.id); oc.wall = c.id; oc.edge = D(o.edge);
                                if (mirror)
                                {
                                    // along its edge the other way; a door hinged on its left is hinged on its right (it opens to the same side)
                                    oc.along = (lengths.TryGetValue(oc.edge, out float len) ? len : 0f) - o.along;
                                    if (o.model.leaves != DoorLeaves.Double) oc.model.leaves = o.model.leaves == DoorLeaves.HingeLeft ? DoorLeaves.HingeRight : DoorLeaves.HingeLeft;
                                }
                                p.openings.Add(oc);
                                Note(oc.id, o.id);
                            }
                        }
                        else
                        {
                            var rl = railings.Find(r => r.id == s);
                            if (rl == null || !rl.stairs.IsNone) continue; // a railing on stairs goes with its stairs
                            var r2 = Clone(rl);
                            r2.id = D(rl.id); r2.baseOffset += up;
                            for (int k = 0; k < r2.points.Count; k++) r2.points[k] = move(r2.points[k]);
                            if (mirror)
                            {
                                r2.points.Reverse();
                                if (r2.heights != null && r2.heights.Count == r2.points.Count) r2.heights.Reverse();
                            }
                            p.railings.Add(r2);
                            Note(r2.id, s);
                        }
                    }
                }
            }
        }

        /// <summary>Where an array's copies are: (x, y), how a plan point moves, how far up, whether mirrored.</summary>
        static IEnumerable<(int x, int y, System.Func<Vector2, Vector2> move, float up, bool mirror)> Slots(PlanArray a)
        {
            if (a.type == ArrayType.Mirror)
            {
                // M7.2b: one copy, mirrored in the plan about the line through mirrorPoint across mirrorNormal (no negative scale)
                var n = new Vector2(a.mirrorNormal.x, a.mirrorNormal.z);
                if (n.sqrMagnitude < 1e-12f || a.excluded.Exists(e => e.x == 1 && e.y == 0)) yield break;
                n.Normalize();
                var m = new Vector2(a.mirrorPoint.x, a.mirrorPoint.z);
                yield return (1, 0, q => q - 2f * Vector2.Dot(q - m, n) * n, 0f, true);
                yield break;
            }
            var skip = new HashSet<(int, int)>();
            foreach (var e in a.excluded) skip.Add((e.x, e.y));
            int rows = a.type == ArrayType.Grid ? Mathf.Max(1, a.countY) : 1;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < Mathf.Max(1, a.countX); x++)
                {
                    if (x == 0 && y == 0 || skip.Contains((x, y))) continue;
                    var off = a.step * x + (a.type == ArrayType.Grid ? a.secondStep * y : Vector3.zero);
                    var flat = new Vector2(off.x, off.z);
                    yield return (x, y, q => q + flat, off.y, false);
                }
        }

        static StairTurn Turned(StairTurn t) => t switch
        {
            StairTurn.Left => StairTurn.Right, StairTurn.Right => StairTurn.Left,
            StairTurn.UTurnLeft => StairTurn.UTurnRight, StairTurn.UTurnRight => StairTurn.UTurnLeft, _ => t,
        };

        // its corners the other way round, each edge keeping its id (as BuildingPlanOps.Reverse, its faces left as they are)
        static void Reverse(PlanWall w)
        {
            int n = w.corners.Count, edges = w.EdgeCount;
            var between = new Dictionary<(PartId, PartId), PartId>();
            for (int i = 0; i < edges; i++) between[(w.corners[i].id, w.corners[(i + 1) % n].id)] = w.corners[i].edge;
            var turned = new List<PlanCorner>(n);
            for (int j = 0; j < n; j++) turned.Add(w.corners[w.closed ? (n - j) % n : n - 1 - j]);
            for (int j = 0; j < n; j++)
            {
                var c = turned[j];
                c.edge = j < edges ? between[(turned[(j + 1) % n].id, c.id)] : PartId.None;
                turned[j] = c;
            }
            w.corners = turned;
        }

        static T Clone<T>(T part) => JsonUtility.FromJson<T>(JsonUtility.ToJson(part));

        // ------------------------------------------------------------------ M7.2c: a copy made a part, removed, restored

        /// <summary>
        /// The copies at a copy's place in its array (of every source: a wall with its openings, stairs with their railings)
        /// made parts of their own, with the ids they had; the array makes them no more. One Undo step.
        /// </summary>
        public static bool MakeUnique(BuildingData d, PartId copy)
        {
            if (!CopyOf(d, copy, out var c)) return false;
            var r = Resolved(d);
            var at = new HashSet<PartId>();
            foreach (var kv in Copies(d)) if (kv.Value.array == c.array && kv.Value.x == c.x && kv.Value.y == c.y) at.Add(kv.Key);
            var walls = r.walls.FindAll(x => at.Contains(x.id)).ConvertAll(Clone);
            var openings = r.openings.FindAll(x => at.Contains(x.id));
            var stairs = r.stairs.FindAll(x => at.Contains(x.id)).ConvertAll(Clone);
            var railings = r.railings.FindAll(x => at.Contains(x.id)).ConvertAll(Clone);
            var columns = r.columns.FindAll(x => at.Contains(x.id)).ConvertAll(Clone);
            bool ok = PlanEdits.Edit(d, "Make Unique", p =>
            {
                var a = BuildingPlanOps.Array(p, c.array);
                if (a == null) return false;
                p.walls.AddRange(walls); p.openings.AddRange(openings); p.stairs.AddRange(stairs); p.railings.AddRange(railings); p.columns.AddRange(columns);
                a.excluded.Add(new ArrayInstance(c.x, c.y, true));
                return true;
            });
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>The copies at a copy's place left out (Restore Copies brings them back). One Undo step.</summary>
        public static bool Remove(BuildingData d, PartId copy)
        {
            if (!CopyOf(d, copy, out var c)) return false;
            bool ok = PlanEdits.Edit(d, "Remove Copy", p =>
            {
                var a = BuildingPlanOps.Array(p, c.array);
                if (a == null) return false;
                a.excluded.Add(new ArrayInstance(c.x, c.y));
                return true;
            });
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>The copies removed from an array made again (not those made parts of their own). One Undo step.</summary>
        public static bool Restore(BuildingData d, PartId array)
        {
            bool ok = PlanEdits.Edit(d, "Restore Copies", p =>
            {
                var a = BuildingPlanOps.Array(p, array);
                return a != null && a.excluded.RemoveAll(e => !e.unique) > 0;
            });
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>The parts an array can copy (M7.2a).</summary>
        public static bool Copies(BuildingPlan p, PartId id) =>
            BuildingPlanOps.Column(p, id) != null || BuildingPlanOps.Stairs(p, id) != null || BuildingPlanOps.Wall(p, id) != null
            || BuildingPlanOps.Railing(p, id) is PlanRailing r && r.stairs.IsNone;

        /// <summary>The arrays a part is a source of.</summary>
        public static IEnumerable<PlanArray> Of(BuildingPlan p, PartId source)
        {
            if (p.arrays == null) yield break;
            foreach (var a in p.arrays) if (a.sources.Contains(source)) yield return a;
        }
    }
}
