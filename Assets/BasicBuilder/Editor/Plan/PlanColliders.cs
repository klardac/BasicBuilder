using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A 3.0 building's colliders, under its "Colliders" child, made from its plan as 2.43 makes its parts' colliders:
    /// <list type="bullet">
    /// <item>walls: boxes round their openings (an opening is never closed by a collider);</item>
    /// <item>floors: boxes when their sides meet square, else few convex pieces, round their holes;</item>
    /// <item>railings: a box along each straight piece;</item>
    /// <item>roofs, chimneys and stairs (a smooth ramp over each flight): one mesh collider.</item>
    /// </list>
    /// Made again when the building's mesh key changes, after an edit or a drag's release (never during a drag). The child's
    /// layer and <see cref="BuildingColliders"/> settings (trigger, physics material) stay, as does the building itself.
    /// </summary>
    internal static class PlanColliders
    {
        public const string HolderName = "Colliders";
        static readonly int[] One = new int[16]; // every submesh into one

        // the collider meshes (solid parts, convex floor pieces) of each collider key, and the holders using them
        static readonly Dictionary<string, (List<Mesh> meshes, HashSet<int> users)> meshes = new Dictionary<string, (List<Mesh>, HashSet<int>)>();

        /// <summary>Colliders made since the editor started (to check they are not made during a drag).</summary>
        internal static int Made { get; private set; }

        /// <summary>M9.6: the boxes over the shut leaves of the Static doors with Block Passage (centre, turn and size, building space).</summary>
        internal static List<(Vector3 centre, Quaternion turn, Vector3 size)> BlockBoxes(BuildingPlan p)
        {
            var l = new List<(Vector3, Quaternion, Vector3)>();
            foreach (var o in p.openings)
            {
                if (!Blocks(o)) continue;
                var s = PlanGeometry.OpeningModel(p, o, out var at, out var turn);
                if (s == null) continue;
                float y0 = s.y0 + s.threshold;
                l.Add((at + turn * new Vector3(0f, (y0 + s.y1) * 0.5f, s.z), turn, new Vector3(s.x1 - s.x0, s.y1 - y0, Mathf.Max(0.02f, s.leaf))));
            }
            return l;
        }

        static bool Blocks(PlanOpening o) =>
            o.fill == OpeningFill.Generated && o.kind == OpeningKind.Door && PlanGeometry.CanOpen(o.model) && o.model.doorMode == DoorMode.Static && o.model.blockPassage;

        /// <summary>Brings the building's colliders up to its plan (<paramref name="key"/>: its mesh key; <paramref name="render"/>: its mesh).</summary>
        public static void Sync(BuildingData d, string key, Mesh render)
        {
            var p = PlanArrays.Resolved(d); // M7.2: the arrays' copies too
            var holder = d.transform.Find(HolderName);
            if (p.colliders == PartCollider.None)
            {
                if (holder != null) Clear(holder);
                if (holder != null && holder.TryGetComponent(out BuildingColliders off)) Leave(off);
                return;
            }
            string want = p.colliders + (p.colliders == PartCollider.Simple && p.mergeColliders ? "m|" : "|") + key;
            // which Static doors block the way (not in the mesh: the mesh is the same either way)
            foreach (var o in p.openings) if (Blocks(o)) want += "|b" + o.id;
            BuildingColliders settings;
            if (holder == null)
            {
                var go = new GameObject(HolderName) { layer = d.gameObject.layer };
                go.transform.SetParent(d.transform, false);
                settings = go.AddComponent<BuildingColliders>();
                holder = go.transform;
            }
            else if (!holder.TryGetComponent(out settings)) settings = holder.gameObject.AddComponent<BuildingColliders>();
            if (settings.key == want && Whole(holder, render))
            {
                if (meshes.TryGetValue(want, out var e)) e.users.Add(settings.GetInstanceID()); // a copy of a building uses them too
                return;
            }
            Leave(settings);
            if (p.colliders == PartCollider.Mesh) { Clear(holder); Add<MeshCollider>(holder, "Mesh").sharedMesh = render; }
            else
            {
                // M5.7a: the colliders there are set again rather than destroyed and made again (a MouseUp's largest cost)
                Reuse(holder);
                var cut = new Dictionary<(PartKind, int), MeshBuilder>();
                if (p.cutters != null && p.cutters.Count > 0) foreach (var (k, i, mb) in PlanMeshes.CutParts(d)) cut[(k, i)] = mb;
                try { Simple(p, holder, want, settings, cut); }
                finally { Unused(); }
            }
            foreach (var c in holder.GetComponentsInChildren<Collider>(true))
            {
                c.isTrigger = settings.isTrigger;
                c.sharedMaterial = settings.material;
                c.gameObject.layer = holder.gameObject.layer;
            }
            settings.key = want;
            Made++;
        }

        // every mesh collider still has its mesh (meshes are not saved: after a reload they are made again)
        static bool Whole(Transform holder, Mesh render)
        {
            foreach (var mc in holder.GetComponentsInChildren<MeshCollider>(true))
                if (mc.sharedMesh == null || mc.name == "Mesh" && mc.sharedMesh != render) return false;
            return true;
        }

        static void Clear(Transform holder)
        {
            for (int i = holder.childCount - 1; i >= 0; i--) Object.DestroyImmediate(holder.GetChild(i).gameObject);
        }

        // the holder no longer uses its key's meshes: they go when no holder does
        static void Leave(BuildingColliders settings)
        {
            if (string.IsNullOrEmpty(settings.key) || !meshes.TryGetValue(settings.key, out var e)) { settings.key = ""; return; }
            e.users.Remove(settings.GetInstanceID());
            if (e.users.Count == 0)
            {
                foreach (var m in e.meshes) if (m != null) Object.DestroyImmediate(m);
                meshes.Remove(settings.key);
            }
            settings.key = "";
        }

        // what a holder had, to be used again: its groups' boxes, and its other colliders' objects by name
        static readonly Dictionary<Transform, (List<BoxCollider> boxes, int next)> boxesOf = new Dictionary<Transform, (List<BoxCollider>, int)>();
        static readonly Dictionary<string, List<GameObject>> objectsOf = new Dictionary<string, List<GameObject>>();
        static readonly List<Transform> groupsOf = new List<Transform>();
        // M7.1/M7.2: the columns' capsules all on one object (an array of a thousand makes no object more)
        static Transform capsules;
        static List<CapsuleCollider> capsulesHad = new List<CapsuleCollider>();
        static int capsulesUsed;
        const string Capsules = "Capsules";

        static void Reuse(Transform holder)
        {
            boxesOf.Clear(); objectsOf.Clear(); groupsOf.Clear();
            capsules = null; capsulesHad.Clear(); capsulesUsed = 0;
            for (int i = 0; i < holder.childCount; i++)
            {
                var c = holder.GetChild(i);
                if (c.name == Capsules && capsules == null) { capsules = c; capsulesHad.AddRange(c.GetComponents<CapsuleCollider>()); }
                else if (c.name.StartsWith("Boxes")) { boxesOf[c] = (new List<BoxCollider>(c.GetComponents<BoxCollider>()), 0); groupsOf.Add(c); }
                else
                {
                    if (!objectsOf.TryGetValue(c.name, out var l)) objectsOf[c.name] = l = new List<GameObject>();
                    l.Add(c.gameObject);
                }
            }
        }

        // what was not used again goes
        static void Unused()
        {
            foreach (var g in groupsOf)
            {
                if (g == null) continue;
                var (boxes, next) = boxesOf[g];
                if (next == 0) { Object.DestroyImmediate(g.gameObject); continue; }
                for (int i = next; i < boxes.Count; i++) Object.DestroyImmediate(boxes[i]);
            }
            foreach (var l in objectsOf.Values) foreach (var go in l) if (go != null) Object.DestroyImmediate(go);
            boxesOf.Clear(); objectsOf.Clear(); groupsOf.Clear();
            if (capsules != null)
            {
                if (capsulesUsed == 0) Object.DestroyImmediate(capsules.gameObject);
                else for (int i = capsulesUsed; i < capsulesHad.Count; i++) Object.DestroyImmediate(capsulesHad[i]);
            }
            capsules = null; capsulesHad.Clear(); capsulesUsed = 0;
        }

        static CapsuleCollider Capsule(Transform holder)
        {
            if (capsules == null)
            {
                var go = new GameObject(Capsules) { layer = holder.gameObject.layer };
                go.transform.SetParent(holder, false);
                capsules = go.transform;
            }
            return capsulesUsed < capsulesHad.Count ? capsulesHad[capsulesUsed++] : AddCapsule();
            CapsuleCollider AddCapsule() { capsulesUsed++; var c = capsules.gameObject.AddComponent<CapsuleCollider>(); capsulesHad.Add(c); return c; }
        }

        static T Add<T>(Transform holder, string name) where T : Collider
        {
            if (objectsOf.TryGetValue(name, out var had))
                for (int i = 0; i < had.Count; i++)
                    if (had[i] != null && had[i].TryGetComponent(out T same))
                    {
                        had.RemoveAt(i);
                        return same;
                    }
            var go = new GameObject(name) { layer = holder.gameObject.layer };
            go.transform.SetParent(holder, false);
            return go.AddComponent<T>();
        }

        // A6: boxes turned the same way share one object (a town of thousands keeps few GameObjects). A box turned a quarter
        // about the vertical is the same box with its sides swapped, so the boxes of square-cornered walls all go on one.
        static void Box(Transform holder, Vector3 centre, Quaternion rotation, Vector3 size)
        {
            var e = rotation.eulerAngles;
            bool upright = Mathf.Abs(Mathf.DeltaAngle(e.x, 0f)) < 1e-3f && Mathf.Abs(Mathf.DeltaAngle(e.z, 0f)) < 1e-3f;
            int quarter = Mathf.RoundToInt(e.y / 90f);
            if (upright && Mathf.Abs(Mathf.DeltaAngle(e.y, quarter * 90f)) < 1e-3f)
            {
                if ((quarter & 1) == 1) size = new Vector3(size.z, size.y, size.x);
                rotation = Quaternion.identity;
            }
            string name = rotation == Quaternion.identity ? "Boxes" : "Boxes " + rotation.ToString("F5");
            var local = Quaternion.Inverse(rotation) * centre;
            if (pending != null)
            {
                if (!pending.TryGetValue(name, out var l)) pending[name] = l = (rotation, new List<Bounds>());
                l.boxes.Add(new Bounds(local, size));
                return;
            }
            Emit(holder, name, rotation, local, size);
        }

        // M5.7c: the boxes to merge, by group, while the walls, floors and railings are made
        static Dictionary<string, (Quaternion rotation, List<Bounds> boxes)> pending;

        /// <summary>
        /// Boxes that together are exactly one box (the same extent on two axes, touching or overlapping on the third) made
        /// that box, until none are left. Nothing is made bigger than what was there: the shape stays as it was.
        /// </summary>
        internal static List<Bounds> Merge(List<Bounds> boxes)
        {
            const float eps = 1e-4f;
            var l = new List<Bounds>(boxes);
            // along each axis in turn: boxes of one section (the other two extents, to 0.1 mm) sorted and swept, each joined
            // to the one before when they touch; again until a round joins none (n log n a round, few rounds)
            static long Q(float v) => (long)Mathf.Round(v / eps);
            for (int round = 0, still = 0; still < 3 && round < 12; round++)
            {
                int axis = round % 3, u = (axis + 1) % 3, v = (axis + 2) % 3, before = l.Count;
                var groups = new Dictionary<(long, long, long, long), List<Bounds>>();
                foreach (var b in l)
                {
                    var k = (Q(b.min[u]), Q(b.max[u]), Q(b.min[v]), Q(b.max[v]));
                    if (!groups.TryGetValue(k, out var g)) groups[k] = g = new List<Bounds>();
                    g.Add(b);
                }
                var next = new List<Bounds>(l.Count);
                foreach (var g in groups.Values)
                {
                    g.Sort((x, y) => x.min[axis].CompareTo(y.min[axis]));
                    var run = g[0];
                    for (int i = 1; i < g.Count; i++)
                    {
                        if (g[i].min[axis] <= run.max[axis] + eps) { run.Encapsulate(g[i]); continue; }
                        next.Add(run);
                        run = g[i];
                    }
                    next.Add(run);
                }
                l = next;
                still = l.Count == before ? still + 1 : 0;
            }
            return l;
        }

        static void Emit(Transform holder, string name, Quaternion rotation, Vector3 local, Vector3 size)
        {
            var group = holder.Find(name);
            if (group == null)
            {
                group = new GameObject(name) { layer = holder.gameObject.layer }.transform;
                group.SetParent(holder, false);
                group.localRotation = rotation;
            }
            BoxCollider b;
            if (boxesOf.TryGetValue(group, out var pool) && pool.next < pool.boxes.Count)
            {
                b = pool.boxes[pool.next];
                boxesOf[group] = (pool.boxes, pool.next + 1);
            }
            else
            {
                b = group.gameObject.AddComponent<BoxCollider>();
                if (boxesOf.TryGetValue(group, out pool)) { pool.boxes.Add(b); boxesOf[group] = (pool.boxes, pool.next + 1); }
                else { boxesOf[group] = (new List<BoxCollider> { b }, 1); groupsOf.Add(group); }
            }
            b.center = local;
            b.size = size;
        }

        static void Simple(BuildingPlan p, Transform holder, string key, BuildingColliders settings, Dictionary<(PartKind, int), MeshBuilder> cut)
        {
            // made again when not there, or lost (after a reload); the holders using them stay listed
            bool made = !meshes.TryGetValue(key, out var e) || e.meshes.Exists(m => m == null);
            if (made) e = (new List<Mesh>(), e.users ?? new HashSet<int>());
            int next = 0;
            Mesh MeshOf(System.Action<MeshBuilder> build)
            {
                // the same key: the same meshes, in the same order
                if (!made) return next < e.meshes.Count ? e.meshes[next++] : null;
                var mb = new MeshBuilder { keepPrimitives = false };
                build(mb);
                var m = mb.ToMesh("Basic Builder 3 Collider", null, false);
                m.hideFlags = HideFlags.HideAndDontSave;
                e.meshes.Add(m);
                next++;
                return m;
            }

            if (p.mergeColliders) pending = new Dictionary<string, (Quaternion, List<Bounds>)>();
            try
            {
                // M7.3: a part a cutter cut is no box: its cut mesh is its collider (no invisible wall where the cut is)
                for (int i = 0; i < p.walls.Count; i++) if (!cut.ContainsKey((PartKind.Wall, i))) Walls(holder, PlanGeometry.Spec(p, i));
                for (int i = 0; i < p.floors.Count; i++) if (!cut.ContainsKey((PartKind.Floor, i))) Floor(holder, PlanGeometry.Floor(p, i), MeshOf);
                foreach (var rl in p.railings) Railing(holder, PlanGeometry.Railing(p, rl, out var turn, out var at), turn, at);
                if (p.columns != null) for (int i = 0; i < p.columns.Count; i++) if (!cut.ContainsKey((PartKind.Column, i))) Column(holder, p, p.columns[i]);
                // M7.5: a moulding with Generate Collider: its mesh (off by default, as in 2.43)
                if (p.walls.Exists(w => w.mouldings != null && w.mouldings.Exists(m => m.generateCollider)))
                {
                    var mm = MeshOf(mb =>
                    {
                        for (int i = 0; i < p.walls.Count; i++)
                            if (p.walls[i].mouldings != null)
                                foreach (var m in p.walls[i].mouldings)
                                    if (m.generateCollider && PlanGeometry.Moulding(p, i, m) is PlanGeometry.MouldingSpec ms) PlanGeometry.MeshMoulding(mb, ms);
                    });
                    if (mm != null && mm.vertexCount > 0) Add<MeshCollider>(holder, "Mouldings").sharedMesh = mm;
                }
                if (cut.Count > 0)
                {
                    var cm = MeshOf(mb => { foreach (var kv in cut) if (kv.Key.Item1 != PartKind.Roof && kv.Key.Item1 != PartKind.Stairs) mb.Append(kv.Value, new int[kv.Value.SubmeshCount]); });
                    if (cm != null && cm.vertexCount > 0) Add<MeshCollider>(holder, "Cut Parts").sharedMesh = cm;
                }
            }
            finally
            {
                var merge = pending;
                pending = null;
                if (merge != null)
                    foreach (var kv in merge)
                        foreach (var b in Merge(kv.Value.boxes)) Emit(holder, kv.Key, kv.Value.rotation, b.center, b.size);
            }
            // a Static door with Block Passage: a box over its shut leaf (M4.5; off by default, as before)
            foreach (var o in p.openings)
            {
                if (!Blocks(o)) continue;
                var s = PlanGeometry.OpeningModel(p, o, out var oat, out var oturn);
                if (s == null) continue;
                float y0 = s.y0 + s.threshold;
                Box(holder, oat + oturn * new Vector3(0f, (y0 + s.y1) * 0.5f, s.z), oturn, new Vector3(s.x1 - s.x0, s.y1 - y0, Mathf.Max(0.02f, s.leaf)));
            }

            bool solid = p.roofs.Count > 0 || p.stairs.Count > 0;
            if (solid)
            {
                var mesh = MeshOf(mb =>
                {
                    for (int i = 0; i < p.roofs.Count; i++)
                    {
                        var spec = PlanGeometry.Roof(p, i, out float bottom);
                        int from = mb.VertexCount;
                        if (cut.TryGetValue((PartKind.Roof, i), out var cr)) mb.Append(cr, new int[cr.SubmeshCount]);
                        else
                        {
                            var part = new MeshBuilder { keepPrimitives = false };
                            PlanGeometry.MeshRoof(part, spec, bottom);
                            mb.Append(part, One);
                        }
                        RoofMesher.Surface surface = null;
                        foreach (var rp in p.roofs[i].parts)
                        {
                            if (rp.kind != RoofPartKind.Chimney) continue; // windows and panels lie on the roof
                            surface ??= new RoofMesher.Surface(spec);
                            var c = new MeshBuilder { keepPrimitives = false };
                            if (PlanGeometry.MeshRoofPart(c, surface, bottom, rp)) mb.Append(c, One);
                        }
                    }
                    foreach (var st in p.stairs)
                    {
                        if (st.kind == StairsKind.Spiral) { PlanGeometry.SpiralCollider(mb, p, st); continue; } // M7.5: its own mode
                        // a smooth ramp over each flight, easy for a character to walk (2.43's Ramp collider)
                        var r = new MeshBuilder { keepPrimitives = false };
                        StairMesher.Build(r, PlanGeometry.Stairs(p, st), true);
                        r.Move(0, Vector3.zero, PlanGeometry.StairsTurn(st), PlanGeometry.StairsOrigin(p, st));
                        mb.Append(r, One);
                    }
                });
                if (mesh != null && mesh.vertexCount > 0) Add<MeshCollider>(holder, "Roofs and Stairs").sharedMesh = mesh;
            }
            if (made) meshes[key] = e;
            e.users.Add(settings.GetInstanceID());
        }

        // 2.43's wall boxes: each straight piece split round its openings (niches are not holes), lengthened at corners
        static void Walls(Transform holder, WallSpec spec)
        {
            var path = new WallPath(spec.path, spec.closed, spec.startCap, spec.endCap);
            float bottom = spec.bottom, top = spec.top, t = Mathf.Max(0.01f, spec.thickness), x = spec.offset;
            var through = spec.openings.FindAll(o => o.kind != OpeningKind.Niche);
            var st = path.stations;
            for (int p = 0; p + 1 < st.Length; p++)
            {
                float s0 = st[p], s1 = st[p + 1];
                if (s1 - s0 < 1e-3f) continue;
                var xs = new List<float> { s0, s1 };
                var ys = new List<float> { bottom, top };
                var here = through.FindAll(o => o.s1 > s0 + 1e-4f && o.s0 < s1 - 1e-4f);
                foreach (var o in here)
                {
                    xs.Add(Mathf.Clamp(o.s0, s0, s1)); xs.Add(Mathf.Clamp(o.s1, s0, s1));
                    ys.Add(Mathf.Clamp(o.v0, bottom, top)); ys.Add(Mathf.Clamp(o.v1, bottom, top));
                }
                xs = Distinct(xs); ys = Distinct(ys);
                var solid = new bool[xs.Count - 1, ys.Count - 1];
                for (int i = 0; i + 1 < xs.Count; i++)
                    for (int j = 0; j + 1 < ys.Count; j++)
                    {
                        float cx = (xs[i] + xs[i + 1]) * 0.5f, cy = (ys[j] + ys[j + 1]) * 0.5f;
                        solid[i, j] = !here.Exists(o => cx > o.s0 && cx < o.s1 && cy > o.v0 && cy < o.v1);
                    }
                bool cornerA = path.closed || p > 0, cornerB = path.closed || p + 2 < st.Length;
                foreach (var (a, b, lo, hi) in SimpleColliders.Cover(xs, ys, solid))
                {
                    Vector3 p0 = path.Position(a, x, (lo + hi) * 0.5f), p1 = path.Position(b, x, (lo + hi) * 0.5f);
                    var d = p1 - p0;
                    var dir = new Vector3(d.x, 0f, d.z).normalized;
                    float ea = cornerA && a <= s0 + 1e-4f ? t * 0.5f : 0f, eb = cornerB && b >= s1 - 1e-4f ? t * 0.5f : 0f;
                    Box(holder, (p0 + p1) * 0.5f + dir * ((eb - ea) * 0.5f), Quaternion.FromToRotation(Vector3.right, dir), new Vector3(d.magnitude + ea + eb, hi - lo, t));
                }
            }
        }

        static List<float> Distinct(List<float> l)
        {
            l.Sort();
            var r = new List<float>();
            foreach (float v in l) if (r.Count == 0 || v - r[r.Count - 1] > 1e-4f) r.Add(v);
            return r;
        }

        // 2.43's floor colliders: boxes for square sides, else convex pieces (a box when one is a rectangle)
        static void Floor(Transform holder, PlanGeometry.FloorShape s, System.Func<System.Action<MeshBuilder>, Mesh> meshOf)
        {
            // stairwells (M4.2): each piece of the slab, its holes and wells open
            foreach (var (o, h) in PlanGeometry.FloorParts(s)) Floor(holder, o.ConvertAll(n => n.p), h.ConvertAll(x => x.ConvertAll(n => n.p)), s.bottom, s.top, meshOf);
        }

        static void Floor(Transform holder, List<Vector2> outline, List<List<Vector2>> holes, float bottom, float top, System.Func<System.Action<MeshBuilder>, Mesh> meshOf)
        {
            void B(Vector2 c, Vector2 size, Vector2 axis) => Box(holder, new Vector3(c.x, (bottom + top) * 0.5f, c.y),
                Quaternion.FromToRotation(Vector3.right, new Vector3(axis.x, 0f, axis.y)), new Vector3(size.x, top - bottom, size.y));
            var pieces = SimpleColliders.Rectilinear(outline, holes) ? null : SimpleColliders.ConvexPieces(outline, holes);
            if (pieces == null || pieces.Count == 0)
            {
                foreach (var (c, size, axis) in SimpleColliders.FloorRects(outline, holes)) B(c, size, axis);
                return;
            }
            foreach (var piece in pieces)
            {
                if (SimpleColliders.Rectangle(piece, out var c, out var size, out var axis)) { B(c, size, axis); continue; }
                var mesh = meshOf(mb => Prism(mb, piece, bottom, top));
                var mc = Add<MeshCollider>(holder, "Piece");
                mc.convex = true;
                mc.sharedMesh = mesh;
            }
        }

        static void Prism(MeshBuilder mb, List<Vector2> outline, float bottom, float top)
        {
            int n = outline.Count;
            for (int i = 0; i < n; i++) mb.AddVertex(new Vector3(outline[i].x, bottom, outline[i].y), Vector3.down, Vector2.zero);
            for (int i = 0; i < n; i++) mb.AddVertex(new Vector3(outline[i].x, top, outline[i].y), Vector3.up, Vector2.zero);
            for (int i = 1; i + 1 < n; i++) { mb.AddTriangle(0, i + 1, i, 0); mb.AddTriangle(n, n + i, n + i + 1, 0); }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                mb.AddTriangle(i, j, n + j, 0); mb.AddTriangle(i, n + j, n + i, 0);
            }
        }

        // M7.1, 2.43's: a box round a square column's shaft, a capsule round a round or polygon one (wider rings left out)
        static void Column(Transform holder, BuildingPlan p, PlanColumn c)
        {
            var s = PlanGeometry.Column(p, c);
            var at = PlanGeometry.ColumnOrigin(p, c);
            var turn = PlanGeometry.ColumnTurn(c);
            float h = Mathf.Max(0.05f, s.height);
            if (s.section == ColumnSection.Rectangle) { Box(holder, at + turn * new Vector3(0f, h * 0.5f, 0f), turn, new Vector3(s.width, h, s.depth)); return; }
            var cap = Capsule(holder);
            cap.direction = 1;
            cap.radius = s.width * 0.5f;
            cap.height = Mathf.Max(h, s.width);
            cap.center = at + new Vector3(0f, h * 0.5f, 0f);
        }

        // 2.43's railing boxes: one along each straight piece, as high as the rail, tilted with a flight
        static void Railing(Transform holder, RailingSpec spec, Quaternion turn, Vector3 at)
        {
            var path = spec.path;
            int n = path.Count, segments = spec.closed && n >= 3 ? n : n - 1;
            float width = Mathf.Max(spec.postSize, spec.railWidth, spec.panelThickness);
            float h = Mathf.Max(0.3f, spec.height);
            for (int i = 0; i < segments; i++)
            {
                if (path[i].breakAfter) continue;
                Vector3 a = at + turn * path[i].p, b = at + turn * path[(i + 1) % n].p, d = b - a;
                float len = d.magnitude;
                if (len < 0.01f) continue;
                Vector3 dir = d / len;
                Vector3 right = Vector3.Cross(Vector3.up, dir);
                if (right.sqrMagnitude < 1e-8f) continue;
                right.Normalize();
                Vector3 up = Vector3.Cross(dir, right);
                float cos = Mathf.Max(0.2f, Vector3.Dot(up, Vector3.up));
                Box(holder, (a + b) * 0.5f + Vector3.up * (h * 0.5f), Quaternion.LookRotation(dir, up), new Vector3(width, h * cos, len + spec.postSize));
            }
        }
    }
}
