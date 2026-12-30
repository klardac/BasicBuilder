using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>One copy an array makes: its array, its source, where in the array it is and its place in its kind's list of the resolved plan.</summary>
    internal readonly struct ArrayCopy
    {
        public readonly PartId array, source;
        public readonly int x, y, index;
        public ArrayCopy(PartId array, PartId source, int x, int y, int index) { this.array = array; this.source = source; this.x = x; this.y = y; this.index = index; }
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
            public Dictionary<PartId, Made> made = new Dictionary<PartId, Made>();
        }

        // M7.3a: an array's copies as made last, kept while the array and its sources are the same (an edit elsewhere copies nothing)
        internal sealed class Made
        {
            public string key;
            public readonly List<PlanWall> walls = new List<PlanWall>();
            public readonly List<PlanOpening> openings = new List<PlanOpening>();
            public readonly List<PlanStairs> stairs = new List<PlanStairs>();
            public readonly List<PlanRailing> railings = new List<PlanRailing>();
            public readonly List<PlanColumn> columns = new List<PlanColumn>();
            public readonly List<PlanFurniture> furniture = new List<PlanFurniture>(); // M9.8
            public readonly List<(PartId id, PartId source, int x, int y, PartKind kind, int at)> notes = new List<(PartId, PartId, int, int, PartKind, int)>();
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
            var was = r.made;
            r.made = new Dictionary<PartId, Made>();
            Expand(r.plan, r.copies, was, r.made);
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
                if (d.TryFind(c.source, out var own) && own.kind == PartKind.Opening) return own.index; // M7.9b: an opening's own array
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
        public static void Expand(BuildingPlan p, Dictionary<PartId, ArrayCopy> copies, Dictionary<PartId, Made> was = null, Dictionary<PartId, Made> made = null)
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
            p.furniture ??= new List<PlanFurniture>();
            var furniture = new Dictionary<PartId, PlanFurniture>();
            foreach (var f in p.furniture) furniture[f.id] = f;

            foreach (var a in p.arrays)
            {
                // the copies made last when the array and its sources are as they were: the parts are only read, so shared
                string key = made != null ? Key(a, walls, openings, stairs, railings, columns) + FurnitureKey(a, furniture, walls) : null;
                if (key != null && was != null && was.TryGetValue(a.id, out var m0) && m0.key == key)
                {
                    int w = p.walls.Count, o = p.openings.Count, st = p.stairs.Count, rl = p.railings.Count, co = p.columns.Count, fu = p.furniture.Count;
                    p.walls.AddRange(m0.walls); p.openings.AddRange(m0.openings); p.stairs.AddRange(m0.stairs); p.railings.AddRange(m0.railings); p.columns.AddRange(m0.columns);
                    p.furniture.AddRange(m0.furniture);
                    foreach (var n in m0.notes)
                    {
                        int at = n.kind switch { PartKind.Wall => w, PartKind.Opening => o, PartKind.Stairs => st, PartKind.Railing => rl, PartKind.Furniture => fu, _ => co } + n.at;
                        copies[n.id] = new ArrayCopy(a.id, n.source, n.x, n.y, at);
                    }
                    made[a.id] = m0;
                    continue;
                }
                int w1 = p.walls.Count, o1 = p.openings.Count, s1 = p.stairs.Count, r1 = p.railings.Count, c1 = p.columns.Count, f1 = p.furniture.Count;
                var m1 = made != null ? new Made { key = key } : null;
                // M7.9b: a Fill Wall array's places on its opening's side; the source at the first (it is one of them)
                List<float> fill = null;
                if (a.type == ArrayType.FillWall && a.sources.Count == 1 && openings.FindIndex(o => o.id == a.sources[0]) is int fi && fi >= 0)
                {
                    fill = FillPlaces(walls.TryGetValue(openings[fi].wall, out var fw) ? fw : null, openings[fi], a);
                    int at = p.openings.FindIndex(o => o.id == a.sources[0]);
                    if (fill.Count > 0 && at >= 0) { var so = p.openings[at]; so.along = fill[0]; p.openings[at] = so; }
                }
                foreach (var (x, y, move, up, mirror) in fill != null ? FillSlots(a, fill.Count) : Slots(a))
                {
                    PartId D(PartId id) => id.IsNone ? id : PartId.Derive(a.id, id, x, y);
                    void Note(PartId id, PartId source)
                    {
                        // just added to its kind's list
                        var (kind, at) = p.columns.Count > 0 && p.columns[p.columns.Count - 1].id == id ? (PartKind.Column, p.columns.Count - 1)
                            : p.stairs.Count > 0 && p.stairs[p.stairs.Count - 1].id == id ? (PartKind.Stairs, p.stairs.Count - 1)
                            : p.railings.Count > 0 && p.railings[p.railings.Count - 1].id == id ? (PartKind.Railing, p.railings.Count - 1)
                            : p.walls.Count > 0 && p.walls[p.walls.Count - 1].id == id ? (PartKind.Wall, p.walls.Count - 1)
                            : (PartKind.Opening, p.openings.Count - 1);
                        copies[id] = new ArrayCopy(a.id, source, x, y, at);
                        m1?.notes.Add((id, source, x, y, kind, at - kind switch { PartKind.Wall => w1, PartKind.Opening => o1, PartKind.Stairs => s1, PartKind.Railing => r1, _ => c1 }));
                    }
                    float Yaw(float degrees)
                    {
                        if (!mirror && a.type != ArrayType.Path) return degrees; // a path's copies turn with it (M7.9a)
                        var dir = new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));
                        var m = move(dir) - move(Vector2.zero);
                        return Mathf.Atan2(m.x, m.y) * Mathf.Rad2Deg;
                    }
                    foreach (var s in a.sources)
                    {
                        if (furniture.TryGetValue(s, out var fu))
                        {
                            // M9.8: a copy stands where its source stands, moved (one on a wall: on the floor there, turned as it is)
                            var c = Clone(fu);
                            c.id = D(fu.id);
                            BuildingPlanOps.FurniturePlace(p, fu, out var at, out float yaw);
                            if (c.anchor == FurnitureAnchor.Wall) { c.anchor = FurnitureAnchor.Floor; c.wall = c.edge = PartId.None; }
                            c.position = move(at); c.rotation = Yaw(yaw); c.height += up;
                            if (mirror && c.model != null) c.model.mirrored = !c.model.mirrored;
                            p.furniture.Add(c);
                            // M9.9: a copy like any other (picked: its array selected; Make Unique, Remove Copy)
                            copies[c.id] = new ArrayCopy(a.id, s, x, y, p.furniture.Count - 1);
                            m1?.notes.Add((c.id, s, x, y, PartKind.Furniture, p.furniture.Count - 1 - f1));
                        }
                        else if (columns.TryGetValue(s, out var col))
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
                            if (mirror) { c.spiral.clockwise = !c.spiral.clockwise; c.spiral.startAngle = -c.spiral.startAngle; } // a spiral: its railings' sides swap below, so the outer stays outer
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
                            // shortcut: a copy's moulding is picked as its wall (selects the array), until mouldings are copies noted of their own
                            if (c.mouldings != null) foreach (var mc in c.mouldings) { mc.id = D(mc.id); for (int k = 0; k < mc.edges.Count; k++) mc.edges[k] = D(mc.edges[k]); }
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
                                    oc.holeOffset.x = -o.holeOffset.x;
                                    if (o.model.leaves != DoorLeaves.Double) oc.model.leaves = o.model.leaves == DoorLeaves.HingeLeft ? DoorLeaves.HingeRight : DoorLeaves.HingeLeft;
                                }
                                p.openings.Add(oc);
                                Note(oc.id, o.id);
                            }
                        }
                        else if (openings.FindIndex(o => o.id == s) is int oi && oi >= 0)
                        {
                            // M7.9b: an opening's copies stay on its side: spacing apart (Linear), or at the Fill Wall's places
                            var o = openings[oi];
                            var oc = o;
                            oc.id = D(o.id);
                            oc.along = fill != null ? (x < fill.Count ? fill[x] : o.along) : o.along + x * a.spacing;
                            p.openings.Add(oc);
                            Note(oc.id, s);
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
                if (m1 == null) continue;
                m1.walls.AddRange(p.walls.GetRange(w1, p.walls.Count - w1)); m1.openings.AddRange(p.openings.GetRange(o1, p.openings.Count - o1));
                m1.stairs.AddRange(p.stairs.GetRange(s1, p.stairs.Count - s1)); m1.railings.AddRange(p.railings.GetRange(r1, p.railings.Count - r1));
                m1.columns.AddRange(p.columns.GetRange(c1, p.columns.Count - c1));
                m1.furniture.AddRange(p.furniture.GetRange(f1, p.furniture.Count - f1));
                made[a.id] = m1;
            }
        }

        // all an array's copies are made from: the array, its sources, a wall's openings, stairs' railings
        static string Key(PlanArray a, Dictionary<PartId, PlanWall> walls, List<PlanOpening> openings, Dictionary<PartId, PlanStairs> stairs, List<PlanRailing> railings, Dictionary<PartId, PlanColumn> columns)
        {
            var sb = new System.Text.StringBuilder(JsonUtility.ToJson(a));
            foreach (var s in a.sources)
            {
                if (columns.TryGetValue(s, out var c)) sb.Append(JsonUtility.ToJson(c));
                else if (stairs.TryGetValue(s, out var st)) { sb.Append(JsonUtility.ToJson(st)); foreach (var r in railings) if (r.stairs == s) sb.Append(JsonUtility.ToJson(r)); }
                else if (walls.TryGetValue(s, out var w)) { sb.Append(JsonUtility.ToJson(w)); foreach (var o in openings) if (o.wall == s) sb.Append(JsonUtility.ToJson(o)); }
                else if (openings.FindIndex(o => o.id == s) is int oi && oi >= 0)
                {
                    // M7.9b: an opening's copies are where its side lets them be: its wall too
                    sb.Append(JsonUtility.ToJson(openings[oi]));
                    if (walls.TryGetValue(openings[oi].wall, out var ow)) sb.Append(JsonUtility.ToJson(ow));
                }
                else foreach (var r in railings) if (r.id == s) sb.Append(JsonUtility.ToJson(r));
                sb.Append('|');
            }
            return sb.ToString();
        }

        // M9.8: what furniture copies are made from: the furniture sources, a wall-anchored one's wall
        static string FurnitureKey(PlanArray a, Dictionary<PartId, PlanFurniture> furniture, Dictionary<PartId, PlanWall> walls)
        {
            System.Text.StringBuilder sb = null;
            foreach (var s in a.sources)
                if (furniture.TryGetValue(s, out var f))
                {
                    (sb ??= new System.Text.StringBuilder("F")).Append(JsonUtility.ToJson(f));
                    if (f.anchor == FurnitureAnchor.Wall && walls.TryGetValue(f.wall, out var w)) sb.Append(JsonUtility.ToJson(w));
                }
            return sb?.ToString() ?? "";
        }

        /// <summary>How far a copy at (x, y) of a Linear or Grid array is from its source, in the building's space.</summary>
        internal static Vector3 Offset(PlanArray a, int x, int y) => a.step * x + (a.type == ArrayType.Grid ? a.secondStep * y : Vector3.zero);

        /// <summary>Where an array's copies are: (x, y), how a plan point moves, how far up, whether mirrored.</summary>
        internal static IEnumerable<(int x, int y, System.Func<Vector2, Vector2> move, float up, bool mirror)> Slots(PlanArray a)
        {
            if (a.type == ArrayType.Path)
            {
                // M7.9a: the k-th along the path, from where the source stands (at its start), turned with it if asked
                var along = PathPlaces(a);
                if (along.Count == 0) yield break;
                PathAt(a.path, a.closed, along[0], out var p0, out float yaw0);
                var skipped = new HashSet<int>();
                foreach (var e in a.excluded) if (e.y == 0) skipped.Add(e.x);
                for (int k = 1; k < along.Count; k++)
                {
                    if (skipped.Contains(k)) continue;
                    PathAt(a.path, a.closed, along[k], out var pk, out float yawk);
                    float turn = a.alongPath ? (yawk - yaw0) * Mathf.Deg2Rad : 0f;
                    float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                    var from = p0; var to = pk;
                    yield return (k, 0, q => { var v = q - from; return to + new Vector2(v.x * cos + v.y * sin, -v.x * sin + v.y * cos); }, 0f, false);
                }
                yield break;
            }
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
                    var off = Offset(a, x, y);
                    var flat = new Vector2(off.x, off.z);
                    yield return (x, y, q => q + flat, off.y, false);
                }
        }

        // a Fill Wall array's copies: 1 .. count - 1 (none moved: its openings go along their side)
        static IEnumerable<(int x, int y, System.Func<Vector2, Vector2> move, float up, bool mirror)> FillSlots(PlanArray a, int count)
        {
            var skip = new HashSet<int>();
            foreach (var e in a.excluded) if (e.y == 0) skip.Add(e.x);
            for (int k = 1; k < count; k++) if (!skip.Contains(k)) yield return (k, 0, q => q, 0f, false);
        }

        /// <summary>
        /// M7.9b: where a Fill Wall array's openings go along their side (their middles; the source's first): between the margins,
        /// each from an opening's outer edge (its trim included); countX of them evenly, or as many as fit spacing apart, the row
        /// in the middle. None when the side is not there.
        /// </summary>
        internal static List<float> FillPlaces(PlanWall w, PlanOpening o, PlanArray a)
        {
            var r = new List<float>();
            int e = w == null ? -1 : BuildingPlanOps.EdgeStart(w, o.edge);
            if (e < 0) return r;
            float length = BuildingPlanOps.EdgeLength(w, e);
            float outer = o.width + (o.trim ? 2f * o.trimWidth : 0f);
            float c0 = a.startMargin + outer * 0.5f, c1 = length - a.endMargin - outer * 0.5f;
            if (c1 < c0) { r.Add((c0 + c1) * 0.5f); return r; }
            int n = a.fitByCount ? Mathf.Max(1, a.countX) : Mathf.Min(10000, Mathf.FloorToInt((c1 - c0) / Mathf.Max(0.01f, a.spacing) + 1e-4f) + 1);
            if (n == 1) { r.Add((c0 + c1) * 0.5f); return r; }
            float step = a.fitByCount ? (c1 - c0) / (n - 1) : a.spacing;
            float start = a.fitByCount ? c0 : c0 + ((c1 - c0) - (n - 1) * step) * 0.5f;
            for (int k = 0; k < n; k++) r.Add(start + k * step);
            return r;
        }

        /// <summary>
        /// M7.9b: whether every copy an opening's array makes fits its side, clear of the other openings (null), else why not.
        /// An edit that would leave one that does not is refused: the plan stays as it was.
        /// </summary>
        public static string OpeningsFit(BuildingPlan p)
        {
            if (p.arrays == null || !p.arrays.Exists(a => a.sources.Count == 1 && p.openings.Exists(o => o.id == a.sources[0]))) return null;
            var r = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            var copies = new Dictionary<PartId, ArrayCopy>();
            Expand(r, copies);
            for (int i = 0; i < r.openings.Count; i++)
            {
                if (i < p.openings.Count && !(p.arrays.Exists(a => a.sources.Contains(r.openings[i].id) && a.type == ArrayType.FillWall))) continue;
                if (i >= p.openings.Count && !(copies.TryGetValue(r.openings[i].id, out var c) && p.openings.Exists(o => o.id == c.source))) continue;
                if (PlanOpeningRules.Clash(r, r.openings[i], i) is string why) return $"An array's opening does not fit: {why}";
            }
            return null;
        }

        /// <summary>A path's length (corners on top of each other count for nothing; a closed one back to its start).</summary>
        internal static float PathLength(List<Vector2> path, bool closed)
        {
            float l = 0f;
            int n = path.Count, segs = closed ? n : n - 1;
            for (int i = 0; i < segs; i++) l += (path[(i + 1) % n] - path[i]).magnitude;
            return l;
        }

        /// <summary>
        /// The point <paramref name="s"/> along the path and its heading (degrees, as a part's yaw: 0 along +z). A point on a
        /// corner takes the side that ends there (the first corner: the first side), as 2.43 did.
        /// </summary>
        internal static bool PathAt(List<Vector2> path, bool closed, float s, out Vector2 at, out float yaw)
        {
            at = path.Count > 0 ? path[0] : Vector2.zero;
            yaw = 0f;
            int n = path.Count, segs = closed ? n : n - 1;
            float total = PathLength(path, closed);
            if (segs < 1 || total < 1e-6f) return false;
            if (closed) { s %= total; if (s < 0f) s += total; } else s = Mathf.Clamp(s, 0f, total);
            float run = 0f;
            int last = -1;
            for (int i = 0; i < segs; i++)
            {
                Vector2 a = path[i], b = path[(i + 1) % n];
                float len = (b - a).magnitude;
                if (len < 1e-5f) continue;
                last = i;
                if (s <= run + len + 1e-6f)
                {
                    var d = (b - a) / len;
                    at = a + d * Mathf.Clamp(s - run, 0f, len);
                    yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
                    return true;
                }
                run += len;
            }
            if (last < 0) return false;
            Vector2 la = path[last], lb = path[(last + 1) % n];
            var ld = (lb - la).normalized;
            at = lb;
            yaw = Mathf.Atan2(ld.x, ld.y) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>
        /// Where along its path a Path array's elements are (the source's first): countX spread between its margins, or as
        /// many as fit its spacing apart; a closed path's never twice on its start. At most 10000.
        /// </summary>
        internal static List<float> PathPlaces(PlanArray a)
        {
            var r = new List<float>();
            if (a.path == null || a.path.Count < 2) return r;
            float total = PathLength(a.path, a.closed);
            if (total < 1e-5f) return r;
            float s0 = a.startMargin, usable = a.closed ? total : Mathf.Max(0f, total - a.startMargin - a.endMargin);
            int n;
            if (a.fitByCount) n = Mathf.Max(1, a.countX);
            else n = a.closed ? Mathf.Max(1, Mathf.FloorToInt(total / Mathf.Max(0.01f, a.spacing) + 1e-4f)) : Mathf.FloorToInt(usable / Mathf.Max(0.01f, a.spacing) + 1e-4f) + 1;
            n = Mathf.Min(n, 10000);
            float step = a.fitByCount ? (a.closed ? total / n : n > 1 ? usable / (n - 1) : 0f) : a.spacing;
            for (int k = 0; k < n; k++) r.Add(s0 + k * step);
            return r;
        }

        static StairTurn Turned(StairTurn t) => t switch
        {
            StairTurn.Left => StairTurn.Right, StairTurn.Right => StairTurn.Left,
            StairTurn.UTurnLeft => StairTurn.UTurnRight, StairTurn.UTurnRight => StairTurn.UTurnLeft, _ => t,
        };

        // its corners the other way round, each edge keeping its id (as BuildingPlanOps.Reverse, its faces left as they are)
        internal static void Reverse(PlanWall w)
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
            var furniture = (r.furniture ?? new List<PlanFurniture>()).FindAll(x => at.Contains(x.id)).ConvertAll(Clone); // M9.9
            bool ok = PlanEdits.Edit(d, "Make Unique", p =>
            {
                var a = BuildingPlanOps.Array(p, c.array);
                if (a == null) return false;
                p.walls.AddRange(walls); p.openings.AddRange(openings); p.stairs.AddRange(stairs); p.railings.AddRange(railings); p.columns.AddRange(columns);
                (p.furniture ??= new List<PlanFurniture>()).AddRange(furniture);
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
            || BuildingPlanOps.Railing(p, id) is PlanRailing r && r.stairs.IsNone
            || p.openings.Exists(o => o.id == id && o.fill != OpeningFill.Prefab) // M7.9b: in a row, or filling its side
            || BuildingPlanOps.Furniture(p, id) != null; // M9.8

        /// <summary>The arrays a part is a source of.</summary>
        public static IEnumerable<PlanArray> Of(BuildingPlan p, PartId source)
        {
            if (p.arrays == null) yield break;
            foreach (var a in p.arrays) if (a.sources.Contains(source)) yield return a;
        }
    }
}
