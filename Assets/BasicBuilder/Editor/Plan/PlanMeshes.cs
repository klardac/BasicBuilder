using System.Collections.Generic;
using System.Text;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The geometry of the 3.0 buildings, made from their plans and never saved. Buildings with the same plan share one mesh
    /// (looked up by what it is made of, not by whose it is), and its picking data: which wall (by place in the plan) each
    /// triangle belongs to, so a click on a shared mesh finds the right wall of the right building. A building being dragged
    /// draws a mesh of its own, made again in place on every move from only the walls the move reaches, so a shared mesh is
    /// never changed; when the drag ends it shares again. No lightmap UVs in the editor (bake and lighting make their own).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanMeshes
    {
        /// <summary>A shared mesh's triangles in the building's space, each with the part (kind and place in its plan list) it belongs to.</summary>
        internal sealed class Picking
        {
            public Vector3[] vertices;
            public int[] triangles;
            public int[] partOf;      // per triangle: a piece below
            public int[] slotIn;      // per triangle: its submesh in that piece (the part's material slot, M6.2)
            public PartKind[] kindOf; // per piece: Wall or Floor
            public int[] indexOf;     // per piece: its place in the plan's walls or floors
            public Bounds[] chunks;   // M9.4c: the box of each run of PlanPicking.Chunk triangles (made at the first ray)
        }

        sealed class Shared
        {
            public Mesh mesh;
            public Picking picking; // M9.8: made at the first ray that needs it, let go when long unused (PickingCap)
            public int users;
            public int used;
        }

        sealed class Piece
        {
            public PartKind kind; // Wall or Floor, at index in its list (as of the last build)
            public int index;
            public string sig;
            public MeshBuilder mb;
            public Material[] mats;
            public int[] slotOf = new int[0];
            // M7.3: its geometry before its cutters (null: not cut), and the box of that geometry
            public MeshBuilder uncut;
            public MeshBuilder boxed;
            public Bounds box;
            // M7.3b: the cutters that cut it as made last, the first slot of their faces, its own materials; its last good cut
            public List<PlanCutter> cutList;
            public int first;
            public Material[] plain;
            public MeshBuilder lastCut;
            public Material[] lastMats;
            // M7.5: each slot's UV override (null: none on any)
            public PlanUv[] uv;
        }

        sealed class Live
        {
            public int revision = int.MinValue;
            // M9.7: the plan's hash without its furniture when it was built, and the revision last compared with it
            public ulong stamp, furniture;
            public int compared = int.MinValue;
            public string key;        // the shared mesh used, or null
            public Mesh own;          // the building's own mesh while it is dragged
            // M9.5: during a drag, what is made again (the dynamic preview, in a mesh and renderer of its own) and the set it was split by
            public Mesh moving;
            public GameObject movingHolder;
            public readonly HashSet<Piece> dynamic = new HashSet<Piece>();
            public bool split;
            public Dictionary<PartId, Piece> parts = new Dictionary<PartId, Piece>();
            public readonly Dictionary<PartId, Piece> dragged = new Dictionary<PartId, Piece>(); // parts made again during a drag
            public readonly List<Piece> order = new List<Piece>();
            public readonly List<Material> materials = new List<Material>(); // this building's, submesh by submesh (the mesh may be shared by buildings with others)
            // M7.3a: the arrays whose copies are in meshes of their own, the copies left in the building's mesh (cut), the cells shown
            public readonly HashSet<PartId> big = new HashSet<PartId>();
            public readonly HashSet<PartId> pulled = new HashSet<PartId>();
            public List<CellUse> cells = new List<CellUse>();
            public BuildingPlan resolved;
            // M7.3b: the cutter being edited (its cuts chained on the others') and the revision it was prepared for
            public PartId active;
            public int prepared = int.MinValue;
            // M9.8: when its pieces were last used, and whether they were let go (made again from the plan when needed)
            public int touched;
            public bool released;
        }

        static readonly Dictionary<string, Shared> shared = new Dictionary<string, Shared>();
        static readonly Dictionary<BuildingData, Live> live = new Dictionary<BuildingData, Live>();
        static readonly MeshBuilder all = new MeshBuilder { keepPrimitives = false };
        static readonly List<Material> distinct = new List<Material>();
        static readonly List<Material> slots = new List<Material>(8);
        static readonly List<SurfaceUv> surfaces = new List<SurfaceUv>();
        static readonly Dictionary<Material, SurfaceUv> uvOf = new Dictionary<Material, SurfaceUv>();

        /// <summary>Walls run through the mesher so far (the others came from what was kept), for tests and benches.</summary>
        internal static int WallsMeshed { get; private set; }
        /// <summary>Meshes in use, each shared by every building with its plan.</summary>
        internal static int SharedMeshes => shared.Count;
        /// <summary>The buildings whose geometry is kept here.</summary>
        internal static IEnumerable<BuildingData> Buildings => live.Keys;

        static PlanMeshes()
        {
            BuildingData.Enabled += d => Track(d);
            BuildingData.Disabled += Drop;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            // a building's static flags changed (Contribute GI: lightmap UVs): its mesh is made again
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream stream) =>
            {
                for (int i = 0; i < stream.length; i++)
                {
                    if (stream.GetEventType(i) != ObjectChangeKind.ChangeGameObjectOrComponentProperties) continue;
                    stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var e);
                    if (EditorUtility.InstanceIDToObject(e.instanceId) is GameObject go && go.TryGetComponent(out BuildingData d) && live.TryGetValue(d, out var l))
                    { l.revision = int.MinValue; l.stamp = 0; }
                }
            };
            EditorApplication.delayCall += () =>
            {
                foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (d.isActiveAndEnabled) Track(d);
            };
        }

        static Live Track(BuildingData d)
        {
            if (!live.TryGetValue(d, out var l)) { live[d] = l = new Live(); PlanPickIndex.Dirty(d); }
            return l;
        }

        /// <summary>Whether the building shows a drag's preview (its own mesh).</summary>
        internal static bool Dragged(BuildingData d) => live.TryGetValue(d, out var l) && l.own != null;

        /// <summary>
        /// M9.5: the building's geometry at a lower detail level, into <paramref name="into"/>; its materials, submesh by submesh
        /// (null: not built). 1: its closed (outer) walls without their holes, a flat pane on each face where an opening is
        /// (glass for a window, the reveal's material for a door), and its roofs (no roof parts, inner walls, floors, stairs,
        /// railings, opening models, trims, sills or mouldings). 2: each level's outline (its largest closed wall, L and U
        /// shapes kept) as a solid from its walls' bottom to their top, and its roofs.
        /// </summary>
        internal static Material[] LodMesh(BuildingData d, int level, Mesh into)
        {
            if (!live.TryGetValue(d, out var l) || !Hold(d, l) || l.resolved == null || l.order.Count == 0) return null;
            var p = l.resolved;
            var pick = new List<Piece>();
            foreach (var x in l.order)
                if (x.kind == PartKind.Roof) pick.Add(new Piece { kind = x.kind, index = x.index, mb = x.mb, mats = x.mats, uv = x.uv }); // its slots laid out for this mesh alone
            if (level == 1)
            {
                for (int i = 0; i < p.walls.Count; i++)
                {
                    if (!p.walls[i].closed) continue;
                    var mats = new List<Material>();
                    var spec = PlanGeometry.Spec(p, i, mats);
                    var holes = new List<OpeningSpec>(spec.openings);
                    spec.openings.Clear();
                    var mb = new MeshBuilder { keepPrimitives = false };
                    var res = WallMesher.Build(mb, spec);
                    if (res.path == null || mb.VertexCount == 0) continue;
                    while (mats.Count < WallMesher.SlotCount) mats.Add(mats.Count > 0 ? mats[0] : null);
                    int glass = mats.Count, door = mats.Count + 1;
                    mats.Add(LodGlass);
                    mats.Add(mats[WallMesher.SlotJamb] ?? mats[0]);
                    float t = Mathf.Max(0.01f, spec.thickness);
                    foreach (var h in holes)
                        for (int side = 1; side >= -1; side -= 2)
                        {
                            float x = spec.offset + side * (t * 0.5f + 0.01f);
                            float sm = (h.s0 + h.s1) * 0.5f;
                            var n = res.path.Normal(sm, res.path.Piece(sm)) * side;
                            int q0 = mb.AddVertex(res.path.Position(h.s0, x, h.v0), n, new Vector2(h.s0, h.v0));
                            int q1 = mb.AddVertex(res.path.Position(h.s1, x, h.v0), n, new Vector2(h.s1, h.v0));
                            int q2 = mb.AddVertex(res.path.Position(h.s1, x, h.v1), n, new Vector2(h.s1, h.v1));
                            int q3 = mb.AddVertex(res.path.Position(h.s0, x, h.v1), n, new Vector2(h.s0, h.v1));
                            var geo = Vector3.Cross(mb.Position(q1) - mb.Position(q0), mb.Position(q2) - mb.Position(q0));
                            int slot = h.kind == OpeningKind.Door ? door : glass;
                            if (Vector3.Dot(geo, n) >= 0f) mb.AddQuad(q0, q1, q2, q3, slot); else mb.AddQuad(q0, q3, q2, q1, slot);
                        }
                    pick.Add(new Piece { kind = PartKind.Wall, index = i, mb = mb, mats = mats.ToArray() });
                }
            }
            else
            {
                foreach (var lv in p.levels)
                {
                    int outer = -1; float area = -1f;
                    for (int i = 0; i < p.walls.Count; i++)
                    {
                        var w = p.walls[i];
                        if (w.level != lv.id || !w.closed || w.corners.Count < 3) continue;
                        float a = 0f;
                        for (int k = 0; k < w.corners.Count; k++) { var u = w.corners[k].position; var v = w.corners[(k + 1) % w.corners.Count].position; a += u.x * v.y - v.x * u.y; }
                        if (Mathf.Abs(a) > area) { area = Mathf.Abs(a); outer = i; }
                    }
                    if (outer < 0) continue;
                    var mats = new List<Material>();
                    var spec = PlanGeometry.Spec(p, outer, mats);
                    var outline = new List<Node2>();
                    foreach (var c in p.walls[outer].corners) outline.Add(new Node2(c.position));
                    var mb = new MeshBuilder { keepPrimitives = false };
                    Shapes.Slab(mb, outline, new List<List<Node2>>(), spec.bottom, spec.top, 0, 0, 0);
                    pick.Add(new Piece { kind = PartKind.Wall, index = outer, mb = mb, mats = new[] { mats.Count > 0 ? mats[0] : null } });
                }
            }
            if (pick.Count == 0) return null;
            return Combine(pick, into).ToArray();
        }

        /// <summary>
        /// M9.5: the building's drawn walls, floors, roofs, stairs, railings and columns as one new mesh, without its window and
        /// door models, rugs and mouldings (as its own colliders; a bake's Static Mesh collider; the caller destroys it). Null when
        /// not built.
        /// </summary>
        internal static Mesh ColliderMesh(BuildingData d)
        {
            if (!live.TryGetValue(d, out var l) || !Hold(d, l) || l.order.Count == 0) return null;
            var pick = new List<Piece>();
            foreach (var x in l.order)
                if (x.kind != PartKind.Opening && x.kind != PartKind.Rug && x.kind != PartKind.Moulding) pick.Add(new Piece { kind = x.kind, index = x.index, mb = x.mb, mats = x.mats, uv = x.uv });
            if (pick.Count == 0) return null;
            var m = new Mesh { name = "Basic Builder 3 • " + d.name + " (collider)" };
            Combine(pick, m);
            return m;
        }

        /// <summary>
        /// M9.5 (M9.6: by the plan's own levels and rooms): the building's geometry as a bake with the Bake window's Combine and
        /// Exterior Only gives it: new meshes (the caller saves or destroys them), each with its materials and a name; null when
        /// not built.
        /// <list type="bullet">
        /// <item>Exterior Only: without its inner walls (every edge with a room on both sides; a wall with no room beside it, a
        /// garden wall or a courtyard's face, stays), their openings and mouldings, and the stairs, railings, columns and rugs
        /// in a room; floors, roofs and roof parts kept. A plan without rooms keeps everything.</item>
        /// <item>Separate (None): one mesh. By Material: one mesh a material. By Level: one mesh a level (each part on its own
        /// level). By Room: one mesh a room, one for the level's parts of more than one room (Shared: the walls between rooms
        /// and their openings, once) and one for those of none (Unassigned: outer faces of no room, roofs).</item>
        /// </list>
        /// </summary>
        internal static List<(string name, Mesh mesh, Material[] mats)> BakeMeshes(BuildingData d, CombineMode combine, bool exteriorOnly, bool lightmap)
        {
            if (!live.TryGetValue(d, out var l) || !Hold(d, l) || l.resolved == null || l.order.Count == 0) return null;
            var p = l.resolved;
            var levelOrder = new List<PlanLevel>(p.levels);
            levelOrder.Sort((x, y) => x.elevation.CompareTo(y.elevation));
            int LevelIndex(PartId id) => levelOrder.FindIndex(q => q.id == id);
            int LevelAt(float y) { int at = 0; for (int i = 0; i < levelOrder.Count; i++) if (y >= levelOrder[i].elevation - 0.01f) at = i; return at; }
            static bool Inside(List<Vector2> poly, Vector2 q)
            {
                bool c = false;
                for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                    if ((poly[i].y > q.y) != (poly[j].y > q.y) && q.x < (poly[j].x - poly[i].x) * (q.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
                return c;
            }

            // the rooms beside each wall edge, on its left and right; a wall's rooms; each room's outline
            var sides = new Dictionary<(PartId wall, PartId edge), (bool left, bool right)>();
            var roomsOf = new Dictionary<PartId, HashSet<int>>();
            var outlines = new List<(int room, int level, List<Vector2> poly)>();
            for (int r = 0; r < p.rooms.Count; r++)
            {
                foreach (var sd in p.rooms[r].sides)
                {
                    sides.TryGetValue((sd.wall, sd.edge), out var lr);
                    sides[(sd.wall, sd.edge)] = sd.left ? (true, lr.right) : (lr.left, true);
                    if (!roomsOf.TryGetValue(sd.wall, out var set)) roomsOf[sd.wall] = set = new HashSet<int>();
                    set.Add(r);
                }
                var poly = new List<Vector2>();
                foreach (var q in PlanGeometry.RoomOutline(p, p.rooms[r])) poly.Add(q.position);
                if (poly.Count >= 3) outlines.Add((r, LevelIndex(p.rooms[r].level), poly));
            }
            bool InnerWall(int w)
            {
                var wall = p.walls[w];
                int edges = wall.closed ? wall.corners.Count : wall.corners.Count - 1;
                if (edges <= 0) return false;
                for (int e = 0; e < edges; e++)
                    if (!sides.TryGetValue((wall.id, wall.corners[e].edge), out var lr) || !lr.left || !lr.right) return false;
                return true;
            }
            var inner = new bool[p.walls.Count];
            for (int i = 0; i < p.walls.Count; i++) inner[i] = InnerWall(i);
            int WallIndex(PartId id) => p.walls.FindIndex(q => q.id == id);
            // the counted parts' owners, as Pieces counts them (mouldings wall after wall, rugs floor after floor, roof parts roof after roof)
            var mouldingWall = new List<int>();
            for (int i = 0; i < p.walls.Count; i++) if (p.walls[i].mouldings != null) foreach (var _ in p.walls[i].mouldings) mouldingWall.Add(i);
            var rugFloor = new List<int>();
            for (int i = 0; i < p.floors.Count; i++) if (p.floors[i].rugs != null) foreach (var _ in p.floors[i].rugs) rugFloor.Add(i);
            var partRoof = new List<int>();
            for (int i = 0; i < p.roofs.Count; i++) if (p.roofs[i].parts != null) foreach (var _ in p.roofs[i].parts) partRoof.Add(i);

            // a piece's wall (walls, openings, mouldings), level and rooms
            int WallOf(Piece x) => x.kind switch
            {
                PartKind.Wall => x.index < p.walls.Count ? x.index : -1,
                PartKind.Opening => x.index < p.openings.Count ? WallIndex(p.openings[x.index].wall) : -1,
                PartKind.Moulding => x.index < mouldingWall.Count ? mouldingWall[x.index] : -1,
                _ => -1,
            };
            int LevelOf(Piece x, Vector3 mid)
            {
                int w = WallOf(x);
                PartId id = w >= 0 ? p.walls[w].level
                    : x.kind == PartKind.Floor && x.index < p.floors.Count ? p.floors[x.index].level
                    : x.kind == PartKind.Rug && x.index < rugFloor.Count ? p.floors[rugFloor[x.index]].level
                    : x.kind == PartKind.Roof && x.index < p.roofs.Count ? p.roofs[x.index].level
                    : x.kind == PartKind.RoofPart && x.index < partRoof.Count ? p.roofs[partRoof[x.index]].level
                    : x.kind == PartKind.Stairs && x.index < p.stairs.Count ? p.stairs[x.index].level
                    : x.kind == PartKind.Railing && x.index < p.railings.Count ? p.railings[x.index].level
                    : x.kind == PartKind.Column && p.columns != null && x.index < p.columns.Count ? p.columns[x.index].level
                    : PartId.None;
                int at = id.IsNone ? -1 : LevelIndex(id);
                return at >= 0 ? at : LevelAt(mid.y); // a part with no level of its own: where it is
            }
            int RoomAt(int level, Vector3 mid)
            {
                foreach (var o in outlines) if (o.level == level && Inside(o.poly, new Vector2(mid.x, mid.z))) return o.room;
                return -1;
            }
            const int Shared = -2, Unassigned = -1;
            int RoomOf(Piece x, int level, Vector3 mid)
            {
                int w = WallOf(x);
                if (w >= 0) return roomsOf.TryGetValue(p.walls[w].id, out var set) ? set.Count == 1 ? First(set) : Shared : Unassigned;
                int f = x.kind == PartKind.Floor ? x.index : x.kind == PartKind.Rug && x.index < rugFloor.Count ? rugFloor[x.index] : -1;
                if (f >= 0 && f < p.floors.Count)
                    return p.floors[f].source == OutlineSource.FollowRoom ? p.rooms.FindIndex(q => q.id == p.floors[f].follow) : RoomAt(level, mid);
                if (x.kind == PartKind.Roof || x.kind == PartKind.RoofPart) return Unassigned;
                return RoomAt(level, mid);
            }
            static int First(HashSet<int> set) { foreach (var v in set) return v; return -1; }
            bool Kept(Piece x, int level, Vector3 mid)
            {
                if (!exteriorOnly || p.rooms.Count == 0) return true;
                int w = WallOf(x);
                if (w >= 0) return !inner[w];
                switch (x.kind)
                {
                    case PartKind.Stairs: case PartKind.Railing: case PartKind.Column: case PartKind.Rug: return RoomAt(level, mid) < 0;
                    default: return true; // floors, roofs, roof parts
                }
            }

            var groups = new SortedDictionary<(int level, int room), List<Piece>>();
            foreach (var x in l.order)
            {
                var mid = Middle(x.mb);
                int level = LevelOf(x, mid);
                if (!Kept(x, level, mid)) continue;
                var key = combine == CombineMode.ByLevel ? (level, 0) : combine == CombineMode.ByRoom ? (level, RoomOf(x, level, mid)) : (0, 0);
                if (!groups.TryGetValue(key, out var g)) groups[key] = g = new List<Piece>();
                g.Add(new Piece { kind = x.kind, index = x.index, mb = x.mb, mats = x.mats, uv = x.uv }); // its slots laid out for this mesh alone
            }
            var made = new List<(string, Mesh, Material[])>();
            foreach (var kv in groups)
            {
                string level = "Level " + (kv.Key.level + 1);
                string name = combine == CombineMode.ByLevel ? level
                    : combine == CombineMode.ByRoom ? kv.Key.room == Shared ? level + " Shared" : kv.Key.room == Unassigned || kv.Key.room >= p.rooms.Count ? level + " Unassigned"
                        : $"{level} {p.rooms[kv.Key.room].name} {kv.Key.room + 1}"
                    : d.name;
                var m = new Mesh { name = "Basic Builder 3 • " + d.name + (combine == CombineMode.None ? "" : " " + name) };
                var mats = Combine(kv.Value, m, lightmap: lightmap).ToArray();
                if (combine != CombineMode.ByMaterial) { made.Add((name, m, mats)); continue; }
                for (int sub = 0; sub < m.subMeshCount; sub++) made.Add((mats[sub] != null ? mats[sub].name : "Material " + (sub + 1), Submesh(m, sub), new[] { mats[sub] }));
                Object.DestroyImmediate(m);
            }
            return made;
        }

        static Vector3 Middle(MeshBuilder mb)
        {
            if (mb.VertexCount == 0) return Vector3.zero;
            Vector3 lo = mb.Position(0), hi = lo;
            for (int i = 1; i < mb.VertexCount; i++) { var v = mb.Position(i); lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
            return (lo + hi) * 0.5f;
        }

        // one submesh of m as a mesh of its own, with only the vertices it uses
        static Mesh Submesh(Mesh m, int sub)
        {
            var tris = m.GetTriangles(sub);
            var map = new Dictionary<int, int>();
            var v = m.vertices; var n = m.normals; var t = m.tangents; var uv = m.uv; var uv2 = m.uv2;
            List<Vector3> nv = new List<Vector3>(), nn = new List<Vector3>(); List<Vector4> nt = new List<Vector4>(); List<Vector2> nuv = new List<Vector2>(), nuv2 = new List<Vector2>();
            for (int i = 0; i < tris.Length; i++)
            {
                if (!map.TryGetValue(tris[i], out int k))
                {
                    k = map[tris[i]] = nv.Count;
                    nv.Add(v[tris[i]]);
                    if (n.Length > 0) nn.Add(n[tris[i]]);
                    if (t.Length > 0) nt.Add(t[tris[i]]);
                    if (uv.Length > 0) nuv.Add(uv[tris[i]]);
                    if (uv2.Length > 0) nuv2.Add(uv2[tris[i]]);
                }
                tris[i] = k;
            }
            var o = new Mesh { name = m.name + " " + sub, indexFormat = nv.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            o.SetVertices(nv);
            if (nn.Count > 0) o.SetNormals(nn);
            if (nt.Count > 0) o.SetTangents(nt);
            if (nuv.Count > 0) o.SetUVs(0, nuv);
            if (nuv2.Count > 0) o.SetUVs(1, nuv2);
            o.SetTriangles(tris, 0);
            o.RecalculateBounds();
            return o;
        }

        static Material lodGlass;
        internal static Color LodGlassColor = new Color(0.56f, 0.57f, 0.59f);
        internal static float LodGlassSmoothness = 0.5f;
        // a stand-in for a window seen from afar (one for every building; never saved). M9.8: light grey, near what LOD0's
        // frames and panes average from LOD1's distance (the pixels changing at the switch 13% -> 6.4-7%; a light frame
        // round each pane, 4 quads a side, measured 7.6-7.8%: not kept)
        static Material LodGlass
        {
            get
            {
                if (lodGlass != null) return lodGlass;
                lodGlass = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Basic Builder 3 • LOD glass", hideFlags = HideFlags.HideAndDontSave };
                var c = LodGlassColor;
                if (lodGlass.HasProperty("_BaseColor")) lodGlass.SetColor("_BaseColor", c);
                if (lodGlass.HasProperty("_Color")) lodGlass.SetColor("_Color", c);
                if (lodGlass.HasProperty("_Smoothness")) lodGlass.SetFloat("_Smoothness", LodGlassSmoothness);
                return lodGlass;
            }
        }

        /// <summary>Whether the building's geometry is kept here (it is enabled in an open scene).</summary>
        internal static bool Tracked(BuildingData d) => d != null && live.ContainsKey(d);

        /// <summary>
        /// A6: the time (ms) the editor gives building geometry each frame; at least one building is made a frame. Those made
        /// again after an edit come first, then the selected, then the nearest to the Scene view's camera; one not made yet
        /// shows its proxy, a box round its plan.
        /// </summary>
        internal static double BudgetMs = 2.0;
        /// <summary>Buildings waiting for their geometry (for benches and tests).</summary>
        internal static int Waiting { get; private set; }

        static readonly List<BuildingData> stale = new List<BuildingData>();
        // the order they are made in, sorted only when a building comes to wait that is not in it (an edit, a scene opened)
        static readonly List<(int rank, float far, BuildingData d)> queue = new List<(int, float, BuildingData)>();
        static readonly HashSet<BuildingData> queued = new HashSet<BuildingData>();
        static int head;
        static (int active, int count) selected; // when the selection changes, the selected go first
        static readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        internal static void Update()
        {
            Collect();
            KeepHeld();
            Landed();
            List<BuildingData> gone = null;
            stale.Clear();
            bool fresh = false;
            foreach (var kv in live)
            {
                if (kv.Key == null) (gone ??= new List<BuildingData>()).Add(kv.Key);
                else if (kv.Value.revision != kv.Key.Revision && kv.Value.own == null && !FurnitureOnly(kv.Key, kv.Value)) { stale.Add(kv.Key); fresh |= !queued.Contains(kv.Key); }
            }
            if (gone != null) foreach (var d in gone) Drop(d);
            Waiting = stale.Count;
            if (stale.Count == 0) { queue.Clear(); queued.Clear(); head = 0; return; }
            if (stale.Count == 1) { Build(stale[0]); Waiting = 0; queue.Clear(); queued.Clear(); head = 0; return; }

            var now = (Selection.activeInstanceID, Selection.count);
            if (fresh || now != selected || head >= queue.Count)
            {
                selected = now;
                var view = SceneView.lastActiveSceneView;
                Vector3 eye = view != null && view.camera != null ? view.camera.transform.position : Vector3.zero;
                queue.Clear(); queued.Clear(); head = 0; aheadTo = 0;
                foreach (var d in stale)
                {
                    int rank = live[d].key != null ? 0 : Selection.Contains(d.gameObject) ? 1 : 2;
                    queue.Add((rank, (d.transform.position - eye).sqrMagnitude, d));
                    queued.Add(d);
                    if (rank == 2 && d.TryGetComponent(out MeshFilter mf) && mf.sharedMesh == null) Proxy(d, mf);
                }
                queue.Sort((a, b) => a.rank != b.rank ? a.rank.CompareTo(b.rank) : a.far.CompareTo(b.far));
            }
            watch.Restart();
            int made = 0;
            if (aheadTo < head) aheadTo = head;
            if (MeshAhead && ShareGeometry && aheadTask == null && queue.Count - head > 1 && aheadTo - head < 8) // each waiting building once, 32 at a time
                using (PlanTiming.Time("build: walls ahead")) { Ahead(aheadTo, 32); aheadTo += 32; }
            while (head < queue.Count && (made == 0 || watch.Elapsed.TotalMilliseconds < BudgetMs))
            {
                var d = queue[head++].d;
                if (d == null || !live.TryGetValue(d, out var l) || l.revision == d.Revision || l.own != null) continue; // made, gone or dragged meanwhile
                Build(d);
                queued.Remove(d); // waiting again later (edited), it is sorted in again
                made++;
            }
            Waiting = stale.Count - made;
            if (Waiting > 0) SceneView.RepaintAll();
        }

        /// <summary>M9.5: while several buildings wait, the walls of the next ones are meshed on worker threads first.</summary>
        internal static bool MeshAhead = true;
        static int aheadTo; // the queue's buildings before it have had their walls meshed ahead
        // M9.8: the batch meshing on the thread pool while the main thread builds (it waited for it before: up to 164 ms)
        static System.Threading.Tasks.Task aheadTask;
        static bool[] aheadFailed;
        static MeshBuilder[] aheadMade;
        internal static int AheadWalls;
        static readonly List<(string sig, System.Action<MeshBuilder> make, MeshBuilder mb)> ahead = new List<(string, System.Action<MeshBuilder>, MeshBuilder)>();
        static readonly HashSet<string> aheadSigs = new HashSet<string>();
        // what was meshed ahead, kept till its building is built (the geometry cache holds it weakly)
        static readonly Queue<MeshBuilder> heldAhead = new Queue<MeshBuilder>();

        // the walls of queue[from .. from + count) not meshed yet, meshed at once on the thread pool and put in the geometry
        // cache, where Pieces finds them. Their specs are made here, on the main thread (they read the plan's materials);
        // only the meshing, which touches no Unity object, runs elsewhere.
        static void Ahead(int from, int count)
        {
            ahead.Clear();
            aheadSigs.Clear();
            for (int q = from; q < queue.Count && q < from + count; q++)
            {
                var d = queue[q].d;
                if (d == null || !d.Usable || !live.TryGetValue(d, out var l) || l.revision == d.Revision || l.own != null) continue;
                var p = PlanArrays.Resolved(d);
                for (int i = 0; i < p.walls.Count; i++)
                {
                    var spec = PlanGeometry.Spec(p, i, slots);
                    string sig = Compact(PlanGeometry.Signature(spec, slots.ToArray()));
                    if (!aheadSigs.Add(sig) || (geometry.TryGetValue(sig, out var weak) && weak.TryGetTarget(out _))) continue;
                    bool sourced = false;
                    foreach (var o in spec.openings) sourced |= !ReferenceEquals(o.source, null);
                    if (sourced) continue; // a 2.x opening's name is read for its warnings: the main thread's
                    ahead.Add((sig, mb => WallMesher.Build(mb, spec), null));
                }
            }
            if (ahead.Count == 0) return;
            var failed = aheadFailed = new bool[ahead.Count];
            var batch = ahead.ToArray();
            var made = aheadMade = new MeshBuilder[batch.Length];
            AheadWalls += batch.Length;
            aheadTask = System.Threading.Tasks.Task.Run(() => System.Threading.Tasks.Parallel.For(0, batch.Length, k =>
            {
                try
                {
                    var scratch = aheadScratch ??= new MeshBuilder { keepPrimitives = false };
                    scratch.Clear();
                    batch[k].make(scratch);
                    made[k] = scratch.Exact();
                }
                catch { failed[k] = true; } // made again on the main thread by Pieces, where its error shows
            }));
        }

        // the batch's walls, once meshed, put in the geometry cache (on the main thread); those the main thread made meanwhile kept
        static void Landed(bool wait = false)
        {
            if (aheadTask == null || !aheadTask.IsCompleted && !wait) return;
            try { aheadTask.Wait(); } catch { } // a failed wall is made again by Pieces
            aheadTask = null;
            for (int k = 0; k < ahead.Count; k++)
            {
                if (aheadFailed[k] || aheadMade[k] == null) continue;
                var sig = ahead[k].sig;
                var mb = aheadMade[k];
                if (geometry.TryGetValue(sig, out var weak) && weak.TryGetTarget(out _)) continue;
                geometry[sig] = new System.WeakReference<MeshBuilder>(mb);
                heldAhead.Enqueue(mb);
                GeometryMade++;
            }
            while (heldAhead.Count > 1024) heldAhead.Dequeue();
            ahead.Clear();
        }

        // ------------------------------------------------------------------ proxies
        static readonly Dictionary<(int, int, int, int, int, int), Mesh> proxies = new Dictionary<(int, int, int, int, int, int), Mesh>();
        static Material proxyMaterial;

        /// <summary>Until its geometry is made: a box round the building's plan (shared by those of its size), not pickable.</summary>
        static void Proxy(BuildingData d, MeshFilter mf)
        {
            PlanPickIndex.Dirty(d);
            var p = d.Plan;
            if (p == null || !d.Usable) return;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var w in p.walls) foreach (var c in w.corners) { min = Vector2.Min(min, c.position); max = Vector2.Max(max, c.position); }
            foreach (var f in p.floors) foreach (var c in f.corners) { min = Vector2.Min(min, c.position); max = Vector2.Max(max, c.position); }
            if (min.x > max.x) return;
            float bottom = float.MaxValue, top = float.MinValue;
            foreach (var l in p.levels) { bottom = Mathf.Min(bottom, l.elevation); top = Mathf.Max(top, l.elevation + l.height); }
            var lo = new Vector3(min.x, bottom, min.y);
            var hi = new Vector3(max.x, top, max.y);
            static int Cm(float v) => Mathf.RoundToInt(v * 100f);
            var key = (Cm(lo.x), Cm(lo.y), Cm(lo.z), Cm(hi.x), Cm(hi.y), Cm(hi.z));
            if (!proxies.TryGetValue(key, out var mesh))
            {
                mesh = new Mesh { name = "Basic Builder 3 • proxy", hideFlags = HideFlags.HideAndDontSave };
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z);
                mesh.vertices = v;
                mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
                mesh.RecalculateNormals();
                proxies[key] = mesh;
            }
            if (proxyMaterial == null) proxyMaterial = BuilderSystem.DefaultMaterial(null);
            mf.sharedMesh = mesh;
            d.GetComponent<MeshRenderer>().sharedMaterial = proxyMaterial;
        }

        /// <summary>Whether the building shows its proxy (its geometry not made yet).</summary>
        internal static bool ShowsProxy(BuildingData d) => d.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && proxies.ContainsValue(mf.sharedMesh);

        /// <summary>Makes (or finds) the building's mesh for its plan as it is now.</summary>
        /// <summary>
        /// Roofs left out of the meshes (and so of picking), to edit what is under them. For this editor session only (kept over
        /// script reloads, off when the editor starts): not in the plan, and never left on for the next session or a test run.
        /// </summary>
        /// <summary>
        /// M8.2 / M8.3: the buildings made whole (their roofs in, hidden for editing or not) while <paramref name="act"/> runs,
        /// then as they were shown. A bake or an export is of the whole building.
        /// </summary>
        internal static void Whole(IEnumerable<BuildingData> buildings, System.Action act)
        {
            bool hid = HideRoofs;
            var iso = isolated; // M10.5a: every level too
            HideRoofs = false;
            isolated = null;
            try
            {
                foreach (var d in buildings) if (d != null && d.Usable) Build(d);
                act();
            }
            finally
            {
                HideRoofs = hid;
                isolated = iso;
                if (hid || iso != null) foreach (var d in buildings) if (d != null && d.Usable) Build(d);
            }
        }

        // M10.5a: Isolate Level: one building shows (and picks) only one level's parts
        static BuildingData isolated;
        static PartId isolatedLevel;

        /// <summary>Whether a building shows only one of its levels now (that level).</summary>
        internal static bool Isolating(BuildingData d, out PartId level)
        {
            level = isolatedLevel;
            return isolated != null && isolated == d;
        }

        /// <summary>Only that level of the building shown and picked (null: every level of every building again).</summary>
        internal static void Isolate(BuildingData d, PartId level)
        {
            var was = isolated;
            isolated = d;
            isolatedLevel = level;
            if (was != null && was != d && was.Usable) Build(was);
            if (d != null && d.Usable) Build(d);
            UnityEditor.SceneView.RepaintAll();
        }

        /// <summary>The isolated building, kept aside while something needs every building whole (a bake, an export).</summary>
        internal static BuildingData IsolatedBuilding { get => isolated; set => isolated = value; }

        // the pieces of other levels left out while the building is isolated (its key says so: its own mesh)
        static string Isolated(BuildingData d, BuildingPlan p, Live l, string key)
        {
            if (!Isolating(d, out var level)) return key;
            l.order.RemoveAll(x => { var at = LevelOf(p, x); return !at.IsNone && at != level; });
            return key + "|isolated " + level;
        }

        /// <summary>The level a piece is on (none: not known, kept).</summary>
        static PartId LevelOf(BuildingPlan p, Piece x)
        {
            int i = x.index;
            switch (x.kind)
            {
                case PartKind.Wall: return i >= 0 && i < p.walls.Count ? p.walls[i].level : PartId.None;
                case PartKind.Opening:
                    if (i < 0 || i >= p.openings.Count) return PartId.None;
                    foreach (var w in p.walls) if (w.id == p.openings[i].wall) return w.level;
                    return PartId.None;
                case PartKind.Floor: return i >= 0 && i < p.floors.Count ? p.floors[i].level : PartId.None;
                case PartKind.Roof: return i >= 0 && i < p.roofs.Count ? p.roofs[i].level : PartId.None;
                case PartKind.Stairs: return i >= 0 && i < p.stairs.Count ? p.stairs[i].level : PartId.None;
                case PartKind.Railing: return i >= 0 && i < p.railings.Count ? p.railings[i].level : PartId.None;
                case PartKind.Column: return p.columns != null && i >= 0 && i < p.columns.Count ? p.columns[i].level : PartId.None;
                case PartKind.Rug:
                    foreach (var f in p.floors) { int n = f.rugs?.Count ?? 0; if (i < n) return f.level; i -= n; }
                    return PartId.None;
                case PartKind.RoofPart:
                    foreach (var r in p.roofs) { int n = r.parts?.Count ?? 0; if (i < n) return r.level; i -= n; }
                    return PartId.None;
                case PartKind.Moulding:
                    foreach (var w in p.walls) { int n = w.mouldings?.Count ?? 0; if (i < n) return w.level; i -= n; }
                    return PartId.None;
                default: return PartId.None;
            }
        }

        public static bool HideRoofs
        {
            get => UnityEditor.SessionState.GetBool("BasicBuilder3.HideRoofs", false);
            set => UnityEditor.SessionState.SetBool("BasicBuilder3.HideRoofs", value);
        }

        // M9.7: only the furniture changed since it was built: nothing to make again (the furniture is drawn apart). A change
        // with nothing different (Changed() after meshes were lost) still makes it again.
        static bool FurnitureOnly(BuildingData d, Live l)
        {
            if (l.stamp == 0 || l.compared == d.Revision || !d.Usable) return false;
            l.compared = d.Revision;
            if (Stamp(d.Plan) != l.stamp) return false;
            ulong f = FurnitureStamp(d.Plan);
            if (f == l.furniture) return false;
            l.furniture = f;
            l.revision = d.Revision;
            return true;
        }

        static ulong Fnv(ulong h, string s) { foreach (char c in s) { h ^= c; h *= 1099511628211UL; } return h; }

        // the furniture's hash
        internal static ulong FurnitureStamp(BuildingPlan p)
        {
            ulong h = 14695981039346656037UL;
            if (p.furniture != null) foreach (var f in p.furniture) h = Fnv(h, f != null ? JsonUtility.ToJson(f) : "-");
            return h;
        }

        // the plan's hash (FNV-1a over its JSON) without its furniture
        internal static ulong Stamp(BuildingPlan p)
        {
            var keep = p.furniture;
            p.furniture = null;
            try
            {
                ulong h = Fnv(14695981039346656037UL, JsonUtility.ToJson(p));
                return h == 0 ? 1 : h;
            }
            finally { p.furniture = keep; }
        }

        public static void Build(BuildingData d)
        {
            if (live.TryGetValue(d, out var was) && was.revision != d.Revision && was.own == null && FurnitureOnly(d, was)) return; // M9.7
            PlanPickIndex.Dirty(d); // M9.4c: filed again where its new geometry is
            PlanLod.Dirty(d); // M9.4e prototype
            var l = Track(d);
            l.touched = ++holdClock;
            l.released = false; // its pieces made below
            l.revision = d.Revision;
            l.stamp = d.Usable ? Stamp(d.Plan) : 0;
            l.furniture = d.Usable ? FurnitureStamp(d.Plan) : 0;
            l.compared = d.Revision;
            var mf = d.GetComponent<MeshFilter>();
            var mr = d.GetComponent<MeshRenderer>();
            if (!d.Usable)
            {
                Release(l);
                Uncell(d, l);
                mf.sharedMesh = null;
                return;
            }
            bool lightmap = Lightmapped(d);
            string key;
            using (PlanTiming.Time("build: pieces")) key = Pieces(l.resolved = PlanArrays.Resolved(d), l, PlanArrays.Copies(d), lightmap); // M7.2: with the arrays' copies
            key = Isolated(d, l.resolved, l, key); // M10.5a
            string arrays;
            using (PlanTiming.Time("build: arrays")) arrays = Arrays(d, l, lightmap);
            if (l.own == null && l.key == key && shared.TryGetValue(key, out var same) && mf.sharedMesh == same.mesh)
            {
                Show(mf, mr, same.mesh, l.materials);
                using (PlanTiming.Time("build: colliders")) PlanColliders.Sync(d, key + arrays, same.mesh);
                using (PlanTiming.Time("build: doors")) PlanDoors.Sync(d);
                PlanImageOps.Follow(d); // M7.5: the plan images on its levels
                return;
            }
            if (!shared.TryGetValue(key, out var s))
            {
                var mesh = new Mesh { name = "Basic Builder 3 • " + d.name, hideFlags = HideFlags.HideAndDontSave };
                s = shared[key] = new Shared { mesh = mesh };
                using (PlanTiming.Time("build: combine")) Combine(l.order, mesh, lightmap: lightmap);
            }
            s.users++; // before the old one is let go, so a mesh kept is never made again
            Release(l);
            l.key = key;
            Show(mf, mr, s.mesh, l.materials);
            using (PlanTiming.Time("build: colliders")) PlanColliders.Sync(d, key + arrays, s.mesh);
            using (PlanTiming.Time("build: doors")) PlanDoors.Sync(d);
            PlanImageOps.Follow(d);
        }

        /// <summary>
        /// M9.8: buildings' pieces (each part's geometry, for LODs, bakes, picking, cuts and drags) are kept for the
        /// <see cref="HeldCap"/> buildings used last; the others' are let go, once a second, and made again from the plan when
        /// needed (PiecesRemade). Kept anyway: selected (held again at once when selected), previewing or dragged buildings,
        /// those LOD meshes are still waited for, and those with cutters or big arrays.
        /// shortcut: cutters and big arrays keep their pieces (their cut and cell caches are not checked for a remake); a cap by count, not bytes.
        /// </summary>
        internal static int HeldCap = 500;
        internal static int PiecesRemade, PiecesLetGo;
        static int holdClock;
        static double letGoAt;
        static int heldSelection = int.MinValue;
        static readonly List<(int touched, BuildingData d, Live l)> holding = new List<(int, BuildingData, Live)>();

        /// <summary>Buildings whose pieces are kept now (benches).</summary>
        internal static int Held
        {
            get { int n = 0; foreach (var l in live.Values) if (!l.released && l.order.Count > 0) n++; return n; }
        }

        // its pieces made again if they were let go; false: not built as its plan is now (it is waiting)
        static bool Hold(BuildingData d, Live l)
        {
            l.touched = ++holdClock;
            if (!l.released) return true;
            if (d == null || !d.Usable || l.revision != d.Revision) return false;
            l.released = false;
            PiecesRemade++;
            using (PlanTiming.Time("pieces: made again")) Pieces(l.resolved = PlanArrays.Resolved(d), l, PlanArrays.Copies(d), Lightmapped(d));
            return true;
        }

        static void KeepHeld()
        {
            int sel = Selection.activeInstanceID ^ Selection.count;
            if (sel != heldSelection)
            {
                heldSelection = sel;
                foreach (var go in Selection.gameObjects)
                {
                    var d = go != null ? go.GetComponentInParent<BuildingData>() : null;
                    if (d != null && live.TryGetValue(d, out var l)) Hold(d, l);
                }
            }
            double now = EditorApplication.timeSinceStartup;
            if (now < letGoAt) return;
            letGoAt = now + 1.0;
            LetGo();
        }

        internal static void LetGo()
        {
            holding.Clear();
            foreach (var kv in live) if (!kv.Value.released && kv.Value.order.Count > 0) holding.Add((kv.Value.touched, kv.Key, kv.Value));
            if (holding.Count <= HeldCap) return;
            holding.Sort((a, b) => a.touched.CompareTo(b.touched));
            int over = holding.Count - HeldCap * 3 / 4;
            foreach (var (_, d, l) in holding)
            {
                if (over <= 0) break;
                if (d == null || l.own != null || previewing.d == d || l.big.Count > 0 || l.cells.Count > 0) continue;
                if (l.resolved != null && l.resolved.cutters != null && l.resolved.cutters.Count > 0) continue;
                if (Selection.Contains(d.gameObject) || PlanLod.Wants(d)) continue;
                l.order.Clear();
                l.parts = new Dictionary<PartId, Piece>();
                l.released = true;
                PiecesLetGo++;
                over--;
            }
            holding.Clear();
        }

        /// <summary>The picking data of the building's shared mesh; none while it is dragged or not built.</summary>
        internal static bool TryPicking(BuildingData d, out Picking picking)
        {
            picking = null;
            if (!live.TryGetValue(d, out var l) || l.own != null || l.key == null || !shared.TryGetValue(l.key, out var s)) return false;
            if (s.picking == null)
            {
                // the pieces as built are the mesh's layout only while the building is as built
                if (l.revision != d.Revision || !Hold(d, l) || l.order.Count == 0) return false;
                using (PlanTiming.Time("picking: made")) s.picking = PickingOf(l.order, s.mesh);
                s.used = ++pickClock; // before the others are let go: it is the latest
                if (++Pickings > PickingCap) LetPickingsGo();
            }
            s.used = ++pickClock;
            picking = s.picking;
            return true;
        }

        /// <summary>
        /// M9.8: shared meshes with their picking data made (the triangles' parts; as large as the mesh, on the managed heap):
        /// only those rays went into lately. Over the cap, the least lately used quarter is let go (made again if needed).
        /// </summary>
        internal static int PickingCap = 256;
        internal static int Pickings;
        static int pickClock;

        static void LetPickingsGo()
        {
            var made = new List<Shared>();
            foreach (var x in shared.Values) if (x.picking != null) made.Add(x);
            made.Sort((a, b) => a.used.CompareTo(b.used));
            for (int i = 0; i < made.Count - PickingCap * 3 / 4; i++) made[i].picking = null;
            Pickings = Mathf.Min(made.Count, PickingCap * 3 / 4);
        }

        /// <summary>
        /// Shows <paramref name="preview"/> on the building in a mesh of its own, the plan unchanged. Only the parts the change
        /// reaches are made again: for a wall (<paramref name="kind"/> Wall, its place <paramref name="index"/>), the walls that
        /// may join it before or after the move and the floors that follow it; for a floor, that floor. None: every part.
        /// </summary>
        public static void Preview(BuildingData d, BuildingPlan preview, PartKind kind = PartKind.None, int index = -1, PartId dragged = default)
        {
            using (PlanTiming.Mark("preview: anchors")) Anchors.Preview(d, preview);
            int roofPart = 0, rugPreview = 0;
            var l = Track(d);
            if (l.own == null) Hold(d, l); // its parts kept are what the preview starts from
            l.order.Clear();
            remade.Clear();
            // M9.4d: an opening moved or resized: its wall (its hole) and its own model are made again, nothing else (the wall's
            // outline, its other openings, the floors and roofs following it stay as they are)
            var openingWall = PartId.None;
            if (kind == PartKind.Opening)
                for (int k = 0; k < preview.openings.Count; k++)
                    if (preview.openings[k].id == dragged || dragged.IsNone && k == index) { openingWall = preview.openings[k].wall; break; }
            for (int i = 0; i < preview.walls.Count; i++)
            {
                var w = preview.walls[i];
                bool remake = kind == PartKind.None || kind == PartKind.Wall && Reaches(preview, d.Plan, index, i) || !openingWall.IsNone && w.id == openingWall;
                var piece = Dragged(l, w.id, remake, out bool fresh);
                if (piece.mats == null) { PlanGeometry.Spec(preview, i, slots); piece.mats = slots.ToArray(); } // a drag moves parts, never changes their materials
                if (fresh) using (PlanTiming.Mark("preview: wall mesh")) using (PlanTiming.Time("preview: wall mesh")) { WallMesher.Build(piece.mb, PlanGeometry.Spec(preview, i)); WallsMeshed++; }
                piece.kind = PartKind.Wall; piece.index = i;
                l.order.Add(piece);
            }
            for (int i = 0; i < preview.openings.Count; i++)
            {
                var o = preview.openings[i];
                if (o.fill != OpeningFill.Generated) continue;
                // made again with its wall, or when it is the one dragged (moved, resized in the inspector)
                int wi = preview.walls.FindIndex(w => w.id == o.wall);
                bool remake = kind == PartKind.None || kind == PartKind.Wall && wi >= 0 && Reaches(preview, d.Plan, index, wi) || kind == PartKind.Opening && (o.id == dragged || i == index);
                var piece = Dragged(l, o.id, remake, out bool fresh);
                if (piece.mats == null) piece.mats = PlanGeometry.OpeningModelMaterials(preview, o);
                if (fresh) using (PlanTiming.Mark("preview: opening model")) using (PlanTiming.Time("preview: opening model"))
                    if (PlanGeometry.OpeningModel(preview, o, out var at, out var turn) is OpeningModelSpec spec) PlanGeometry.MeshOpeningModel(piece.mb, spec, at, turn);
                piece.kind = PartKind.Opening; piece.index = i;
                l.order.Add(piece);
            }
            var moved = kind == PartKind.Wall && index >= 0 && index < preview.walls.Count ? preview.walls[index].id : PartId.None;
            for (int i = 0; i < preview.floors.Count; i++)
            {
                var f = preview.floors[i];
                // stairs moved or changed: the stairwells they cut move with them
                bool remake = kind == PartKind.None || kind == PartKind.Floor && i == index || !moved.IsNone && PlanGeometry.Follows(preview, f, moved) || kind == PartKind.Stairs;
                var piece = Dragged(l, f.id, remake, out bool fresh);
                if (piece.mats == null) piece.mats = PlanGeometry.FloorMaterials(preview, f);
                if (fresh) using (PlanTiming.Mark("preview: floor mesh")) PlanGeometry.MeshFloor(piece.mb, PlanGeometry.Floor(preview, i));
                piece.kind = PartKind.Floor; piece.index = i;
                l.order.Add(piece);
                if (f.rugs != null)
                    foreach (var r in f.rugs)
                    {
                        // made again with its floor, or when it is the one moved
                        var rp = Dragged(l, r.id, fresh || kind == PartKind.Rug && r.id == dragged, out bool again);
                        if (rp.mats == null) rp.mats = PlanGeometry.RugMaterials(r);
                        if (again) PlanGeometry.MeshRug(rp.mb, PlanGeometry.FloorTop(preview, f), r);
                        rp.kind = PartKind.Rug; rp.index = rugPreview++;
                        l.order.Add(rp);
                    }
            }
            for (int i = 0; i < preview.roofs.Count; i++)
            {
                var r = preview.roofs[i];
                if (HideRoofs) break;
                bool remake = kind == PartKind.None || kind == PartKind.Roof && i == index || !moved.IsNone && PlanGeometry.Follows(preview, r, moved)
                    || kind == PartKind.RoofPart && i == index; // a part moved on it: a window's hole moves
                var piece = Dragged(l, r.id, remake, out bool fresh);
                if (piece.mats == null) piece.mats = PlanGeometry.RoofMaterials(preview, r);
                RoofSpec spec = null; float bottom = 0f;
                if (fresh) using (PlanTiming.Mark("preview: roof mesh")) { spec = PlanGeometry.Roof(preview, i, out bottom); PlanGeometry.MeshRoof(piece.mb, spec, bottom); }
                piece.kind = PartKind.Roof; piece.index = i;
                l.order.Add(piece);
                RoofMesher.Surface surface = null;
                foreach (var rp in r.parts)
                {
                    // a roof made again takes its parts with it; a part moved on its own is made again alone
                    var part = Dragged(l, rp.id, fresh || kind == PartKind.RoofPart && rp.id == dragged, out bool again);
                    if (part.mats == null) part.mats = PlanGeometry.RoofPartMaterials(preview, rp);
                    if (again) using (PlanTiming.Mark("preview: roof part mesh"))
                    {
                        spec ??= PlanGeometry.Roof(preview, i, out bottom);
                        surface ??= new RoofMesher.Surface(spec);
                        PlanGeometry.MeshRoofPart(part.mb, surface, bottom, rp);
                    }
                    part.kind = PartKind.RoofPart; part.index = roofPart++;
                    l.order.Add(part);
                }
            }
            for (int i = 0; i < preview.stairs.Count; i++)
            {
                var st = preview.stairs[i];
                var piece = Dragged(l, st.id, kind == PartKind.None || kind == PartKind.Stairs && st.id == dragged, out bool fresh);
                if (piece.mats == null) piece.mats = PlanGeometry.StairsMaterials(preview, st);
                if (fresh) PlanGeometry.MeshStairs(piece.mb, preview, st);
                piece.kind = PartKind.Stairs; piece.index = i;
                l.order.Add(piece);
            }
            for (int i = 0; i < preview.railings.Count; i++)
            {
                var rl = preview.railings[i];
                bool remake = kind == PartKind.None || kind == PartKind.Railing && rl.id == dragged || kind == PartKind.Stairs && rl.stairs == dragged && !dragged.IsNone;
                var piece = Dragged(l, rl.id, remake, out bool fresh);
                if (piece.mats == null) piece.mats = PlanGeometry.RailingMaterials(preview, rl);
                if (fresh) { var rs = PlanGeometry.Railing(preview, rl, out var turn, out var at); if (rs.path.Count >= 2) PlanGeometry.MeshRailing(piece.mb, rs, turn, at); }
                piece.kind = PartKind.Railing; piece.index = i;
                l.order.Add(piece);
            }
            if (preview.columns != null)
                for (int i = 0; i < preview.columns.Count; i++)
                {
                    var c = preview.columns[i];
                    var piece = Dragged(l, c.id, kind == PartKind.None || kind == PartKind.Column && c.id == dragged, out bool fresh);
                    if (piece.mats == null) piece.mats = PlanGeometry.ColumnMaterials(preview, c);
                    if (fresh) PlanGeometry.MeshColumn(piece.mb, preview, c);
                    piece.kind = PartKind.Column; piece.index = i;
                    l.order.Add(piece);
                }
            // M7.5: a wall's mouldings are made again with it
            int mouldingAt = 0;
            for (int i = 0; i < preview.walls.Count; i++)
                if (preview.walls[i].mouldings != null)
                    foreach (var m in preview.walls[i].mouldings)
                    {
                        int at = mouldingAt++;
                        bool remake = kind == PartKind.None || kind == PartKind.Wall && Reaches(preview, d.Plan, index, i);
                        if (!remake && !l.parts.ContainsKey(m.id)) continue; // not shown before either (nothing to show)
                        var spec = remake ? PlanGeometry.Moulding(preview, i, m) : null;
                        if (remake && spec == null) continue;
                        var piece = Dragged(l, m.id, remake, out bool fresh);
                        if (piece.mats == null) piece.mats = PlanGeometry.MouldingMaterials(preview, m);
                        if (fresh) using (PlanTiming.Mark("preview: moulding mesh")) PlanGeometry.MeshMoulding(piece.mb, spec);
                        piece.kind = PartKind.Moulding; piece.index = at;
                        l.order.Add(piece);
                    }
            using (PlanTiming.Time("preview: mapped")) Mapped(preview, l.order, null);
            // shortcut: the arrays' copies stay as last made while a part is dragged (made again on letting go), until drags need them live
            foreach (var copy in PlanArrays.Copies(d).Keys)
                if (l.parts.TryGetValue(copy, out var piece)) l.order.Add(piece);
            Isolated(d, preview, l, null); // M10.5a
            ShowSplit(d, l); // M9.5
        }

        // the piece a part shows during a drag: made again (cleared, `fresh`) when the change reaches it, else the one last built
        static Piece Dragged(Live l, PartId id, bool remake, out bool fresh)
        {
            fresh = false;
            if (!remake && l.parts.TryGetValue(id, out var kept)) return kept;
            if (!l.dragged.TryGetValue(id, out var piece)) l.dragged[id] = piece = new Piece { mb = new MeshBuilder { keepPrimitives = false } };
            else if (!remake) return piece;
            piece.mb.Clear();
            fresh = true;
            remade.Add(piece);
            return piece;
        }

        // M9.5: the pieces made again by the preview being built (its dynamic part)
        static readonly HashSet<Piece> remade = new HashSet<Piece>();
        static readonly List<Piece> stillPieces = new List<Piece>(), movingPieces = new List<Piece>();
        internal const string MovingName = "Basic Builder 3 • moving";

        /// <summary>
        /// M9.5: the drag's preview in two meshes: what it does not change (combined once a drag, on the building's renderer, in
        /// a mesh of its own: the shared one is never touched) and what it makes again (combined on every move, on a hidden child
        /// renderer). Split again when the parts made again change. Neither is saved or in the Undo history.
        /// </summary>
        static void ShowSplit(BuildingData d, Live l)
        {
            var mf = d.GetComponent<MeshFilter>();
            var mr = d.GetComponent<MeshRenderer>();
            if (l.own == null) l.own = new Mesh { name = "Basic Builder 3 • " + d.name + " (editing)", hideFlags = HideFlags.HideAndDontSave };
            bool same = l.split && l.dynamic.SetEquals(remade);
            movingPieces.Clear();
            foreach (var piece in l.order) if (remade.Contains(piece)) movingPieces.Add(piece);
            if (movingPieces.Count == l.order.Count) // everything made again (a whole-building preview): one mesh, as before
            {
                EndSplit(l);
                List<Material> all;
                using (PlanTiming.Mark("preview: combine")) using (PlanTiming.Time("preview: combine")) all = Combine(l.order, l.own, dragging: true);
                Release(l, keepOwn: true);
                using (PlanTiming.Mark("preview: show")) Show(mf, mr, l.own, all);
                return;
            }
            if (!same)
            {
                stillPieces.Clear();
                foreach (var piece in l.order) if (!remade.Contains(piece)) stillPieces.Add(piece);
                List<Material> still;
                using (PlanTiming.Mark("preview: combine still")) using (PlanTiming.Time("preview: combine still")) still = Combine(stillPieces, l.own, dragging: true);
                Release(l, keepOwn: true);
                Show(mf, mr, l.own, still);
                l.dynamic.Clear();
                l.dynamic.UnionWith(remade);
                l.split = true;
            }
            if (l.movingHolder == null)
            {
                l.movingHolder = new GameObject(MovingName) { hideFlags = HideFlags.HideAndDontSave };
                l.movingHolder.transform.SetParent(d.transform, false);
                l.movingHolder.AddComponent<MeshFilter>().hideFlags = HideFlags.HideAndDontSave;
                l.movingHolder.AddComponent<MeshRenderer>().hideFlags = HideFlags.HideAndDontSave;
                l.moving = new Mesh { name = "Basic Builder 3 • " + d.name + " (moving)", hideFlags = HideFlags.HideAndDontSave };
            }
            l.movingHolder.layer = d.gameObject.layer;
            var hmr = l.movingHolder.GetComponent<MeshRenderer>();
            hmr.shadowCastingMode = mr.shadowCastingMode;
            hmr.receiveShadows = mr.receiveShadows;
            List<Material> moving;
            using (PlanTiming.Mark("preview: combine moving")) using (PlanTiming.Time("preview: combine moving")) moving = Combine(movingPieces, l.moving, dragging: true);
            using (PlanTiming.Mark("preview: show")) Show(l.movingHolder.GetComponent<MeshFilter>(), hmr, l.moving, moving);
            hmr.enabled = movingPieces.Count > 0;
        }

        static void EndSplit(Live l)
        {
            if (l.movingHolder != null) Object.DestroyImmediate(l.movingHolder);
            if (l.moving != null) Object.DestroyImmediate(l.moving);
            l.movingHolder = null; l.moving = null;
            l.dynamic.Clear();
            l.split = false;
        }

        /// <summary>The drag is over: the building shares a mesh again (its own one is dropped).</summary>
        public static void EndPreview(BuildingData d)
        {
            PlanFurnitureDraw.EndDrag(d); // M9.7
            if (previewing.d == d) previewing = default;
            foreach (var k in new List<(BuildingData, PartKind, int)>(lastShown.Keys)) if (k.Item1 == d) { lastShown.Remove(k); flying.Remove(k); }
            var l = Track(d);
            EndSplit(l);
            if (l.own != null) { Object.DestroyImmediate(l.own); l.own = null; }
            l.dragged.Clear();
            uvOf.Clear();
            l.revision = int.MinValue; l.stamp = 0;
            using (PlanTiming.Time("end preview: build")) Build(d);
            using (PlanTiming.Time("end preview: anchors")) Anchors.EndPreview(d);
        }

        // Whether wall i may join wall `changed`, where that one is now or where it was: an open wall (a closed one takes no
        // joins) on the same level whose box, grown by the thicker wall, overlaps. Nothing allocated.
        static bool Reaches(BuildingPlan now, BuildingPlan was, int changed, int i)
        {
            if (i == changed) return true;
            var w = now.walls[i];
            if (w.closed && w.corners.Count >= 3) return false;
            var c = now.walls[changed];
            if (w.level != c.level) return false;
            float grow = Mathf.Max(w.thickness, c.thickness) + 0.05f;
            Box(w, 0f, out var min, out var max);
            Box(c, grow, out var cmin, out var cmax);
            if (Overlap(min, max, cmin, cmax)) return true;
            if (changed < was.walls.Count && was.walls[changed].id == c.id)
            {
                Box(was.walls[changed], grow, out cmin, out cmax);
                if (Overlap(min, max, cmin, cmax)) return true;
            }
            return false;
        }

        static void Box(PlanWall w, float grow, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            for (int k = 0; k < w.corners.Count; k++) { min = Vector2.Min(min, w.corners[k].position); max = Vector2.Max(max, w.corners[k].position); }
            float g = grow + w.thickness;
            min -= new Vector2(g, g); max += new Vector2(g, g);
        }

        static bool Overlap(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1) => a0.x <= b1.x && b0.x <= a1.x && a0.y <= b1.y && b0.y <= a1.y;

        // The parts' pieces in plan order, walls then floors, into l.order (each made again only when its signature changed);
        // returns the mesh key.
        /// <summary>
        /// A building that takes part in baked lighting (Contribute GI) gets lightmap UVs; no other does, and none while it is
        /// dragged (A3: no UV2 in the editor's edits).
        /// </summary>
        internal static bool Lightmapped(BuildingData d) => (GameObjectUtility.GetStaticEditorFlags(d.gameObject) & StaticEditorFlags.ContributeGI) != 0;

        static string Pieces(BuildingPlan p, Live l, IReadOnlyDictionary<PartId, ArrayCopy> copies, bool lightmap = false)
        {
            var kept = new Dictionary<PartId, Piece>(p.walls.Count + p.floors.Count + p.roofs.Count);
            Big(p, l);
            int roofPart = 0, rugAt = 0;
            var sb = new StringBuilder(lightmap ? "U1#" : "U0#"); // a mesh with lightmap UVs has another key
            l.order.Clear();
            var timing = PlanTiming.Time("pieces: walls"); // M9.5: where a build's time goes (the open bench)
            for (int i = 0; i < p.walls.Count; i++)
            {
                var spec = PlanGeometry.Spec(p, i, slots);
                var mats = slots.ToArray();
                string sig = Compact(PlanGeometry.Signature(spec, mats));
                if (!l.parts.TryGetValue(p.walls[i].id, out var piece) || piece.sig != sig)
                    piece = new Piece { sig = sig, mb = Geometry(sig, mb => { WallMesher.Build(mb, spec); WallsMeshed++; }) };
                piece.mats = mats; // a mesh kept may now have other materials
                piece.kind = PartKind.Wall; piece.index = i;
                kept[p.walls[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
            }
            timing.Dispose(); timing = PlanTiming.Time("pieces: openings");
            // generated windows and doors (M3.3): pieces of their own, shared by signature like the walls
            for (int i = 0; i < p.openings.Count; i++)
            {
                var o = p.openings[i];
                var spec = PlanGeometry.OpeningModel(p, o, out var at, out var turn);
                if (spec == null) continue;
                var mats = PlanGeometry.OpeningModelMaterials(p, o);
                Extra(l, kept, sb, o.id, PartKind.Opening, i, PlanGeometry.OpeningModelSignature(spec, at, turn, mats), mats, mb => PlanGeometry.MeshOpeningModel(mb, spec, at, turn));
            }
            timing.Dispose(); timing = PlanTiming.Time("pieces: floors");
            for (int i = 0; i < p.floors.Count; i++)
            {
                var shape = PlanGeometry.Floor(p, i);
                var mats = PlanGeometry.FloorMaterials(p, p.floors[i]);
                string sig = Compact(PlanGeometry.FloorSignature(shape, mats));
                if (!l.parts.TryGetValue(p.floors[i].id, out var piece) || piece.sig != sig)
                    piece = new Piece { sig = sig, mb = Geometry(sig, mb => PlanGeometry.MeshFloor(mb, shape)) };
                piece.mats = mats;
                piece.kind = PartKind.Floor; piece.index = i;
                kept[p.floors[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
                // M7.5: its rugs, counted floor after floor (see PlanPicking)
                if (p.floors[i].rugs != null)
                    foreach (var r in p.floors[i].rugs)
                    {
                        var rug = r; float top = shape.top;
                        var rm = PlanGeometry.RugMaterials(rug);
                        Extra(l, kept, sb, rug.id, PartKind.Rug, rugAt++, PlanGeometry.RugSignature(top, rug, rm), rm, mb => PlanGeometry.MeshRug(mb, top, rug));
                    }
            }
            timing.Dispose(); timing = PlanTiming.Time("pieces: roofs");
            for (int i = 0; i < p.roofs.Count && !HideRoofs; i++)
            {
                var spec = PlanGeometry.Roof(p, i, out float bottom);
                var mats = PlanGeometry.RoofMaterials(p, p.roofs[i]);
                string sig = Compact(PlanGeometry.RoofSignature(spec, bottom, mats));
                if (!l.parts.TryGetValue(p.roofs[i].id, out var piece) || piece.sig != sig)
                    piece = new Piece { sig = sig, mb = Geometry(sig, mb => PlanGeometry.MeshRoof(mb, spec, bottom)) };
                piece.mats = mats;
                piece.kind = PartKind.Roof; piece.index = i;
                kept[p.roofs[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
                RoofParts(p, i, spec, bottom, sig, l, kept, sb, ref roofPart);
            }
            timing.Dispose(); timing = PlanTiming.Time("pieces: stairs, railings, columns");
            for (int i = 0; i < p.stairs.Count; i++)
            {
                var st = p.stairs[i];
                if (Celled(p, l, copies, PartKind.Stairs, i, st.id, kept)) continue;
                var mats = PlanGeometry.StairsMaterials(p, st);
                Extra(l, kept, sb, st.id, PartKind.Stairs, i, PlanGeometry.StairsSignature(p, st, mats), mats, mb => PlanGeometry.MeshStairs(mb, p, st));
            }
            for (int i = 0; i < p.railings.Count; i++)
            {
                if (Celled(p, l, copies, PartKind.Railing, i, p.railings[i].id, kept)) continue;
                var spec = PlanGeometry.Railing(p, p.railings[i], out var turn, out var at);
                if (spec.path.Count < 2) continue;
                var mats = PlanGeometry.RailingMaterials(p, p.railings[i]);
                Extra(l, kept, sb, p.railings[i].id, PartKind.Railing, i, PlanGeometry.RailingSignature(spec, turn, at, mats), mats, mb => PlanGeometry.MeshRailing(mb, spec, turn, at));
            }
            if (p.columns != null)
                for (int i = 0; i < p.columns.Count; i++)
                {
                    var c = p.columns[i];
                    if (Celled(p, l, copies, PartKind.Column, i, c.id, kept)) continue;
                    var mats = PlanGeometry.ColumnMaterials(p, c);
                    Extra(l, kept, sb, c.id, PartKind.Column, i, PlanGeometry.ColumnSignature(p, c, mats), mats, mb => PlanGeometry.MeshColumn(mb, p, c));
                }
            timing.Dispose(); timing = PlanTiming.Time("pieces: mouldings");
            // M7.5: the walls' mouldings, counted wall after wall (see PlanPicking)
            int moulding = 0;
            for (int i = 0; i < p.walls.Count; i++)
                if (p.walls[i].mouldings != null)
                    foreach (var m in p.walls[i].mouldings)
                    {
                        int at = moulding++;
                        var spec = PlanGeometry.Moulding(p, i, m);
                        if (spec == null) continue;
                        var mats = PlanGeometry.MouldingMaterials(p, m);
                        Extra(l, kept, sb, m.id, PartKind.Moulding, at, PlanGeometry.MouldingSignature(spec, m, mats), mats, mb => PlanGeometry.MeshMoulding(mb, spec));
                    }
            timing.Dispose();
            using (PlanTiming.Time("build: cuts")) Cuts(p, l, sb);
            using (PlanTiming.Time("pieces: mapped")) Mapped(p, l.order, sb);
            l.parts = kept;
            // which of the parts' slots share a material: the submesh layout, the only thing of the materials in the key
            using (PlanTiming.Time("pieces: layout")) LayOut(l.order, l.materials);
            sb.Append('L');
            foreach (var piece in l.order) { for (int s = 0; s < piece.mb.SubmeshCount; s++) sb.Append(piece.slotOf[s]).Append(','); sb.Append(';'); }
            return Hash128.Compute(sb.ToString()).ToString();
        }

        // A6: a part's geometry by its signature (which holds all it is made from), shared by every building that has it, so a
        // town of the same houses meshes each part once. Weak: kept while a building's piece holds it. Never changed once made
        // (a drag makes its own, see Dragged).
        static readonly Dictionary<string, System.WeakReference<MeshBuilder>> geometry = new Dictionary<string, System.WeakReference<MeshBuilder>>();
        static int pruneAt = 1024;
        /// <summary>Parts' geometry made, and found made already (for benches).</summary>
        internal static int GeometryMade, GeometryFound;
        /// <summary>For benches only: off makes every building's parts again, as before A6.</summary>
        internal static bool ShareGeometry = true;

        /// <summary>
        /// M9.8: a part's signature (everything it is made from, often kilobytes) as 32 hex digits of two 64-bit hashes of it:
        /// what the pieces, the geometry cache and the buildings' mesh keys keep (it was most of the managed heap).
        /// </summary>
        internal static string Compact(string sig)
        {
            if (sig == null || sig.Length <= 32) return sig;
            ulong a = 14695981039346656037UL, b = 0x9E3779B97F4A7C15UL ^ (ulong)sig.Length;
            foreach (char c in sig)
            {
                a ^= c; a *= 1099511628211UL;                 // FNV-1a
                b = (b ^ c) * 0xBF58476D1CE4E5B9UL; b ^= b >> 31; // a multiply-xorshift mix
            }
            return a.ToString("x16") + b.ToString("x16");
        }

        static readonly Stack<MeshBuilder> scratches = new Stack<MeshBuilder>();
        [System.ThreadStatic] static MeshBuilder aheadScratch;

        static MeshBuilder Geometry(string sig, System.Action<MeshBuilder> make)
        {
            if (ShareGeometry && geometry.TryGetValue(sig, out var weak) && weak.TryGetTarget(out var found)) { GeometryFound++; return found; }
            // M9.8: made in a builder filled again for each part, kept as an exact copy (no grown lists left as garbage)
            var scratch = scratches.Count > 0 ? scratches.Pop() : new MeshBuilder { keepPrimitives = false };
            scratch.Clear();
            make(scratch);
            var mb = scratch.Exact();
            scratches.Push(scratch);
            GeometryMade++;
            if (!ShareGeometry) return mb;
            geometry[sig] = new System.WeakReference<MeshBuilder>(mb);
            if (geometry.Count > pruneAt)
            {
                var dead = new List<string>();
                foreach (var kv in geometry) if (!kv.Value.TryGetTarget(out _)) dead.Add(kv.Key);
                foreach (var k in dead) geometry.Remove(k);
                pruneAt = Mathf.Max(1024, geometry.Count * 2);
            }
            return mb;
        }

        // ------------------------------------------------------------------ M7.3a: big arrays in meshes of their own

        /// <summary>
        /// A big array's copies (64 or more, or over 100 000 vertices; small again under 48 and 75 000) are not in the
        /// building's mesh: they are cells of 8 x 8 copies (64 in a line) of their sources' geometry moved, each a mesh of its own
        /// shown by an object under "Array Meshes", shared by every cell (of any building) made of the same; so an edit elsewhere
        /// makes no copy again, and one to the array only its cells. Not one object a copy.
        /// shortcut: only arrays of columns, stairs and free railings stepped flat (a copy is then its source moved); walls
        /// (joins), mirrors and steps up stay in the building's mesh, until such arrays are measured big.
        /// </summary>
        internal const string ArraysHolder = "Array Meshes";
        const int Enter = 64, Leave = 48, EnterVertices = 100000, LeaveVertices = 75000;

        internal sealed class Cell
        {
            public Mesh mesh;
            public int users;
            public Vector3[] vertices;
            public int[] triangles, partOf, slotIn;
            public (int x, int y, int source)[] entries;
        }

        internal sealed class CellUse
        {
            public string key;
            public Cell cell;
            public PartId array;
            public int x, y;              // its first copy's place in the array
            public Vector3 offset;        // from its sources, in the building's space
            public PartId[] sources;      // by entry source
            public PartKind[] kinds;
            public MeshRenderer renderer;
        }

        static readonly Dictionary<string, Cell> cells = new Dictionary<string, Cell>();
        /// <summary>Cell meshes made (benches and tests).</summary>
        internal static int CellsMade;

        // whether an array's copies are its sources moved: a Linear or Grid array stepped flat, of columns, stairs or free railings
        static bool Movable(BuildingPlan p, PlanArray a)
        {
            if (a.type == ArrayType.Mirror || a.type == ArrayType.Path || a.type == ArrayType.FillWall || Mathf.Abs(a.step.y) > 1e-6f || a.type == ArrayType.Grid && Mathf.Abs(a.secondStep.y) > 1e-6f) return false;
            foreach (var s in a.sources)
                if (BuildingPlanOps.Column(p, s) == null && BuildingPlanOps.Stairs(p, s) == null && !(BuildingPlanOps.Railing(p, s) is PlanRailing r && r.stairs.IsNone)) return false;
            return a.sources.Count > 0;
        }

        // which arrays are big now (with their sources' vertices as made last; hysteresis so one copy more or less does not move them)
        static void Big(BuildingPlan p, Live l)
        {
            l.pulled.Clear();
            if (p.arrays == null || p.arrays.Count == 0) { l.big.Clear(); return; }
            var now = new HashSet<PartId>();
            foreach (var a in p.arrays)
            {
                if (!Movable(p, a)) continue;
                int rows = a.type == ArrayType.Grid ? Mathf.Max(1, a.countY) : 1, cols = Mathf.Max(1, a.countX);
                int n = rows * cols - 1;
                foreach (var e in a.excluded) if (e.x < cols && e.y < rows && (e.x != 0 || e.y != 0)) n--;
                long v = 0;
                foreach (var s in a.sources) if (l.parts.TryGetValue(s, out var piece)) v += piece.mb.VertexCount;
                v *= n;
                bool was = l.big.Contains(a.id);
                if (was ? n >= Leave || v >= LeaveVertices : n >= Enter || v > EnterVertices) now.Add(a.id);
            }
            l.big.Clear();
            l.big.UnionWith(now);
        }

        // a copy of a big array: not a piece (its cell shows it), unless a cutter reaches it (then a piece, cut as any part)
        static bool Celled(BuildingPlan p, Live l, IReadOnlyDictionary<PartId, ArrayCopy> copies, PartKind kind, int i, PartId id, Dictionary<PartId, Piece> kept)
        {
            if (l.big.Count == 0 || !copies.TryGetValue(id, out var c) || !l.big.Contains(c.array)) return false;
            if (p.cutters == null || p.cutters.Count == 0 || !PlanCutters.Cuts(kind) || !kept.TryGetValue(c.source, out var src)) return true;
            var a = p.arrays.Find(x => x.id == c.array);
            var box = Box(src);
            box.center += PlanArrays.Offset(a, c.x, c.y);
            if (PlanCutters.For(p, kind, i, box) == null) return true;
            l.pulled.Add(id);
            return false;
        }

        // the big arrays' cells made (or found) and shown; returns their key (for the colliders: they change with the copies)
        static string Arrays(BuildingData d, Live l, bool lightmap)
        {
            var p = l.resolved;
            var old = l.cells;
            l.cells = new List<CellUse>();
            var holder = d.transform.Find(ArraysHolder);
            if (l.big.Count == 0)
            {
                foreach (var u in old) Let(u.key);
                if (holder != null) Object.DestroyImmediate(holder.gameObject);
                return "";
            }
            if (holder == null)
            {
                holder = new GameObject(ArraysHolder) { layer = d.gameObject.layer }.transform;
                holder.SetParent(d.transform, false);
            }
            var keep = new HashSet<Transform>();
            var all = new StringBuilder("A");
            var mr0 = d.GetComponent<MeshRenderer>();
            var flags = GameObjectUtility.GetStaticEditorFlags(d.gameObject);
            for (int ai = 0; ai < p.arrays.Count; ai++)
            {
                var a = p.arrays[ai];
                if (!l.big.Contains(a.id)) continue;
                // its sources' pieces: a column, stairs and their railings, a railing
                var ids = new List<PartId>(); var kinds = new List<PartKind>(); var pieces = new List<Piece>();
                void Add(PartId id, PartKind k) { ids.Add(id); kinds.Add(k); pieces.Add(l.parts.TryGetValue(id, out var pc) ? pc : null); }
                foreach (var s in a.sources)
                {
                    if (BuildingPlanOps.Column(p, s) != null) Add(s, PartKind.Column);
                    else if (BuildingPlanOps.Stairs(p, s) != null) { Add(s, PartKind.Stairs); foreach (var rl in p.railings) if (rl.stairs == s) Add(rl.id, PartKind.Railing); }
                    else Add(s, PartKind.Railing);
                }
                // its materials, one submesh each, and where each source's slots go
                var mats = new List<Material>();
                var map = new int[pieces.Count][];
                var head = new StringBuilder(lightmap ? "U1|" : "U0|");
                void F(float v) => head.Append(v.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
                F(a.step.x); F(a.step.z); F(a.secondStep.x); F(a.secondStep.z); head.Append((int)a.type).Append('|');
                for (int k = 0; k < pieces.Count; k++)
                {
                    var g = pieces[k] == null ? null : pieces[k].uncut ?? pieces[k].mb; // a copy is its source uncut: the cutters cut parts, not copies
                    map[k] = new int[g?.SubmeshCount ?? 0];
                    head.Append(pieces[k]?.sig ?? "-").Append('|');
                    if (pieces[k]?.uv is PlanUv[] uv) foreach (var u in uv) { F(u.on ? 1 : 0); F(u.scale.x); F(u.scale.y); F(u.rotation); F(u.offset.x); F(u.offset.y); }
                    for (int s = 0; s < map[k].Length; s++)
                    {
                        var m = pieces[k].mats[s < pieces[k].mats.Length ? s : 0];
                        int at = mats.IndexOf(m);
                        if (at < 0) { at = mats.Count; mats.Add(m); }
                        map[k][s] = at;
                        head.Append(at).Append(',');
                    }
                }
                // the copies by cell
                int nx = a.type == ArrayType.Grid ? 8 : 64, ny = a.type == ArrayType.Grid ? 8 : 1;
                var by = new Dictionary<(int, int), List<(int, int, int)>>();
                foreach (var (x, y, _, _, _) in PlanArrays.Slots(a))
                {
                    var at = (x / nx, y / ny);
                    if (!by.TryGetValue(at, out var list)) by[at] = list = new List<(int, int, int)>();
                    for (int k = 0; k < pieces.Count; k++)
                        if (pieces[k] != null && (l.pulled.Count == 0 || !l.pulled.Contains(PartId.Derive(a.id, ids[k], x, y)))) list.Add((x - at.Item1 * nx, y - at.Item2 * ny, k));
                }
                var arrayObject = holder.Find("Array " + (ai + 1));
                if (arrayObject == null) { arrayObject = new GameObject("Array " + (ai + 1)) { layer = d.gameObject.layer }.transform; arrayObject.SetParent(holder, false); }
                keep.Add(arrayObject);
                string prefix = head.ToString();
                foreach (var kv in by)
                {
                    if (kv.Value.Count == 0) continue;
                    var sb = new StringBuilder(prefix);
                    foreach (var (x, y, k) in kv.Value) sb.Append(x).Append(',').Append(y).Append(',').Append(k).Append(';');
                    string key = Hash128.Compute(sb.ToString()).ToString();
                    if (!cells.TryGetValue(key, out var cell)) cells[key] = cell = MakeCell(a, kv.Value, pieces, map, mats, lightmap);
                    cell.users++;
                    all.Append(key).Append(kv.Key.Item1).Append(',').Append(kv.Key.Item2).Append(';');
                    string name = $"Cell {kv.Key.Item1},{kv.Key.Item2}";
                    var t = arrayObject.Find(name);
                    if (t == null)
                    {
                        t = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = d.gameObject.layer }.transform;
                        t.SetParent(arrayObject, false);
                    }
                    keep.Add(t);
                    var offset = PlanArrays.Offset(a, kv.Key.Item1 * nx, kv.Key.Item2 * ny);
                    if (t.localPosition != offset) t.localPosition = offset;
                    var mr = t.GetComponent<MeshRenderer>();
                    Show(t.GetComponent<MeshFilter>(), mr, cell.mesh, mats);
                    if (mr.shadowCastingMode != mr0.shadowCastingMode) mr.shadowCastingMode = mr0.shadowCastingMode;
                    if (mr.receiveShadows != mr0.receiveShadows) mr.receiveShadows = mr0.receiveShadows;
                    if (GameObjectUtility.GetStaticEditorFlags(t.gameObject) != flags) GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
                    l.cells.Add(new CellUse { key = key, cell = cell, array = a.id, x = kv.Key.Item1 * nx, y = kv.Key.Item2 * ny, offset = offset, sources = ids.ToArray(), kinds = kinds.ToArray(), renderer = mr });
                }
            }
            foreach (var u in old) Let(u.key); // after the new ones are counted, so a cell kept is never made again
            // the objects of cells no more
            for (int i = holder.childCount - 1; i >= 0; i--)
            {
                var ao = holder.GetChild(i);
                if (!keep.Contains(ao)) { Object.DestroyImmediate(ao.gameObject); continue; }
                for (int j = ao.childCount - 1; j >= 0; j--) if (!keep.Contains(ao.GetChild(j))) Object.DestroyImmediate(ao.GetChild(j).gameObject);
            }
            return Hash128.Compute(all.ToString()).ToString();
        }

        static Cell MakeCell(PlanArray a, List<(int x, int y, int k)> entries, List<Piece> pieces, int[][] map, List<Material> mats, bool lightmap)
        {
            var mb = new MeshBuilder { keepPrimitives = false };
            foreach (var (x, y, k) in entries)
            {
                var g = pieces[k].uncut ?? pieces[k].mb;
                int at = mb.VertexCount;
                mb.Append(g, map[k], pieces[k].uv); // its source's UV override, as copies in the building's mesh have (M7.5)
                mb.Move(at, Vector3.zero, Quaternion.identity, PlanArrays.Offset(a, x, y));
            }
            mb.EnsureSubmeshes(mats.Count);
            surfaces.Clear();
            foreach (var m in mats) surfaces.Add(SurfaceUv.For(m));
            var mesh = new Mesh { name = "Basic Builder 3 • array cell", hideFlags = HideFlags.HideAndDontSave };
            mb.ToMesh(null, surfaces, lightmap, mesh);
            CellsMade++;
            // which entry each triangle is, submesh by submesh, as laid out
            var partOf = new List<int>(); var slotIn = new List<int>(); var tris = new List<int>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                for (int e = 0; e < entries.Count; e++)
                {
                    var g = pieces[entries[e].k].uncut ?? pieces[entries[e].k].mb;
                    for (int s = 0; s < g.SubmeshCount; s++)
                        if (map[entries[e].k][s] == sub) for (int t = g.TrianglesIn(s); t > 0; t--) { partOf.Add(e); slotIn.Add(s); }
                }
                tris.AddRange(mesh.GetTriangles(sub));
            }
            return new Cell { mesh = mesh, vertices = mesh.vertices, triangles = tris.ToArray(), partOf = partOf.ToArray(), slotIn = slotIn.ToArray(), entries = entries.ToArray() };
        }

        static void Let(string key)
        {
            if (key == null || !cells.TryGetValue(key, out var c) || --c.users > 0) return;
            Object.DestroyImmediate(c.mesh);
            cells.Remove(key);
        }

        static void Uncell(BuildingData d, Live l)
        {
            foreach (var u in l.cells) Let(u.key);
            l.cells.Clear();
            var holder = d.transform.Find(ArraysHolder);
            if (holder != null) Object.DestroyImmediate(holder.gameObject);
        }

        /// <summary>The big arrays' cells the building shows (tests and picking).</summary>
        internal static IReadOnlyList<CellUse> CellsOf(BuildingData d) => live.TryGetValue(d, out var l) ? l.cells : (IReadOnlyList<CellUse>)System.Array.Empty<CellUse>();

        /// <summary>
        /// The nearest triangle of the building's array cells hit by a ray in its space nearer than <paramref name="t"/>: the
        /// copy (its kind and place in the resolved plan) and its material slot.
        /// </summary>
        internal static bool RaycastCells(BuildingData d, Vector3 o, Vector3 dir, ref float t, out PartKind kind, out int index, out int slot)
        {
            kind = PartKind.None; index = -1; slot = -1;
            if (!live.TryGetValue(d, out var l) || l.cells.Count == 0) return false;
            CellUse hit = null; int entry = -1;
            var ray = new Ray(Vector3.zero, dir);
            foreach (var u in l.cells)
            {
                var c = u.cell;
                var from = o - u.offset;
                ray.origin = from;
                if (c.mesh == null || !c.mesh.bounds.IntersectRay(ray)) continue;
                for (int i = 0; i < c.triangles.Length; i += 3)
                    if (PlanPicking.Hit(from, dir, c.vertices[c.triangles[i]], c.vertices[c.triangles[i + 1]], c.vertices[c.triangles[i + 2]], out float h) && h < t)
                    { t = h; hit = u; entry = c.partOf[i / 3]; slot = c.slotIn[i / 3]; }
            }
            if (hit == null) return false;
            var (x, y, k) = hit.cell.entries[entry];
            kind = hit.kinds[k];
            if (!PlanArrays.CopyOf(d, PartId.Derive(hit.array, hit.sources[k], hit.x + x, hit.y + y), out var copy)) return false;
            index = copy.index;
            return true;
        }

        /// <summary>Whether a world ray meets one of the building's array cells' boxes.</summary>
        internal static bool CellsMeet(BuildingData d, Ray ray)
        {
            if (!live.TryGetValue(d, out var l)) return false;
            foreach (var u in l.cells) if (u.renderer != null && u.renderer.bounds.IntersectRay(ray)) return true;
            return false;
        }

        // ------------------------------------------------------------------ M7.3: cutters

        // a part's cut geometry by its signature and its cutters', shared as the parts' geometry is
        static readonly Dictionary<string, System.WeakReference<MeshBuilder>> cuts = new Dictionary<string, System.WeakReference<MeshBuilder>>();

        static Bounds Box(Piece piece)
        {
            if (piece.boxed == piece.mb) return piece.box;
            var mb = piece.mb;
            var b = new Bounds(mb.VertexCount > 0 ? mb.Position(0) : Vector3.zero, Vector3.zero);
            for (int i = 1; i < mb.VertexCount; i++) b.Encapsulate(mb.Position(i));
            piece.boxed = mb;
            return piece.box = b;
        }

        static PartId IdOf(BuildingPlan p, Piece piece) => piece.kind switch
        {
            PartKind.Wall => p.walls[piece.index].id, PartKind.Floor => p.floors[piece.index].id, PartKind.Roof => p.roofs[piece.index].id,
            PartKind.Column => p.columns[piece.index].id, _ => p.stairs[piece.index].id,
        };

        static string Key(Piece piece, int first, BuildingPlan p, List<PlanCutter> cutters) => piece.sig + "|" + first + PlanCutters.Signature(p, cutters);

        // the part's materials, then a slot a cutter (by its place among the building's cutters: the faces it cuts)
        static Material[] Mats(Material[] plain, int first, BuildingPlan p, List<PlanCutter> cutters)
        {
            int top = 0;
            foreach (var c in cutters) top = Mathf.Max(top, PlanCutters.Slot(p, c) + 1);
            var mats = new Material[first + top];
            for (int s = 0; s < mats.Length; s++) mats[s] = s < first && s < plain.Length ? plain[s] : plain[0];
            foreach (var c in cutters) if (c.material != null) mats[first + PlanCutters.Slot(p, c)] = c.material;
            return mats;
        }

        // M7.3b: the cut of the cutter edited, on the others' cut (made when it was selected): its local cut only. Null: not ready.
        static MeshBuilder Chain(BuildingPlan p, Live l, Piece piece, MeshBuilder plain, List<PlanCutter> cutters, int first)
        {
            if (l.active.IsNone) return null;
            int k = cutters.FindIndex(c => c.id == l.active);
            if (k < 0) return null;
            var others = new List<PlanCutter>(cutters);
            others.RemoveAt(k);
            string key = others.Count == 0 ? null : Key(piece, first, p, others);
            var on = key == null ? plain : Find(key);
            // let go before the others' cut is made: waited for (less than cutting them all again, which would race it)
            if (on == null && pending.TryGetValue(key, out var t))
            {
                pending.Remove(key);
                try { t.Wait(); } catch (System.AggregateException) { }
                if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && t.Result != null) { on = t.Result; held[key] = on; Keep(key, on); }
            }
            if (on == null) return null;
            return PlanCutters.Cut(on, p, new List<PlanCutter> { cutters[k] }, first, out _, cutters);
        }

        // the parts the cutters touch made with their cuts (only theirs: the other parts' keys stay as they were)
        static void Cuts(BuildingPlan p, Live l, StringBuilder sb)
        {
            foreach (var piece in l.order)
            {
                if (piece.uncut != null) { piece.mb = piece.uncut; piece.uncut = null; } // as made this time, before its cut
                piece.cutList = null;
                piece.plain = piece.mats;
                if (p.cutters == null || p.cutters.Count == 0 || !PlanCutters.Cuts(piece.kind)) continue;
                var cutters = PlanCutters.For(p, piece.kind, piece.index, Box(piece));
                if (cutters == null) { piece.lastCut = null; continue; }
                var id = IdOf(p, piece);
                int first = Mathf.Max(piece.mb.SubmeshCount, piece.mats.Length);
                piece.first = first;
                piece.cutList = cutters;
                string key = Key(piece, first, p, cutters);
                var cut = Find(key);
                var mats = Mats(piece.mats, first, p, cutters);
                if (cut == null)
                {
                    cut = Chain(p, l, piece, piece.mb, cutters, first);
                    string why = null;
                    if (cut == null) cut = PlanCutters.Cut(piece.mb, p, cutters, first, out why);
                    if (cut == null)
                    {
                        // the last good cut kept (the holes the user has stay), else the part uncut; mesh and colliders alike
                        var last = piece.lastCut != null ? piece : l.parts.TryGetValue(id, out var old) && old.lastCut != null ? old : null;
                        PlanCutters.Failed[id] = why;
                        Debug.LogWarning($"Basic Builder 3: a cut of {piece.kind} {id} failed ({why}); {(last != null ? "its last cut is kept" : "it is left uncut")}.");
                        if (last == null) continue;
                        cut = last.lastCut;
                        mats = last.lastMats;
                        piece.lastCut = last.lastCut; piece.lastMats = last.lastMats;
                        sb.Append("F").Append(key.Substring(piece.sig.Length)).Append('#');
                        piece.uncut = piece.mb; piece.mb = cut; piece.mats = mats;
                        continue;
                    }
                    Keep(key, cut);
                }
                PlanCutters.Failed.Remove(id);
                sb.Append(key.Substring(piece.sig.Length)).Append('#');
                if (cut == piece.mb) { piece.lastCut = null; continue; } // its box met a cutter, its geometry did not
                piece.uncut = piece.mb;
                piece.mb = cut;
                piece.mats = mats;
                piece.lastCut = cut; piece.lastMats = mats;
            }
        }

        // ------------------------------------------------------------------ M7.3b: the cutter edited

        // the cuts the cutter edited needs (the others' cut of the parts it cuts, and its cuts made while dragged): held while it is
        static Dictionary<string, MeshBuilder> held = new Dictionary<string, MeshBuilder>();
        static readonly Dictionary<string, System.Threading.Tasks.Task<MeshBuilder>> pending = new Dictionary<string, System.Threading.Tasks.Task<MeshBuilder>>();
        static readonly HashSet<string> wanted = new HashSet<string>();
        /// <summary>Cuts being made on worker threads (benches and tests).</summary>
        internal static int Preparing => pending.Count;
        // the cutter dragged (shown again when a cut it waits for is made), each part's cut in flight and last shown
        static (BuildingData d, PlanCutter moved, int revision) previewing;
        static readonly Dictionary<(BuildingData, PartKind, int), string> flying = new Dictionary<(BuildingData, PartKind, int), string>();
        static readonly Dictionary<(BuildingData, PartKind, int), (MeshBuilder mb, Material[] mats)> lastShown = new Dictionary<(BuildingData, PartKind, int), (MeshBuilder, Material[])>();

        static MeshBuilder Find(string key) =>
            held.TryGetValue(key, out var h) ? h : cuts.TryGetValue(key, out var weak) && weak.TryGetTarget(out var c) ? c : null;

        static void Keep(string key, MeshBuilder cut) => cuts[key] = new System.WeakReference<MeshBuilder>(cut);

        /// <summary>
        /// The cutter selected on the building (none: no more): the others' cut of every part it cuts made on a worker thread
        /// (the editor stays usable), so moving it cuts it alone. Called again when the plan changed; cheap when it did not.
        /// </summary>
        internal static void Prepare(BuildingData d, PartId cutter)
        {
            if (!live.TryGetValue(d, out var l) || l.revision != d.Revision || l.own != null) return; // not made yet, or dragged
            Hold(d, l);
            if (l.active == cutter && l.prepared == d.Revision) return;
            l.active = cutter;
            l.prepared = d.Revision;
            var was = held;
            held = new Dictionary<string, MeshBuilder>();
            wanted.Clear();
            var p = l.resolved;
            var c = cutter.IsNone || p == null ? null : BuildingPlanOps.Cutter(p, cutter);
            if (c == null) return;
            foreach (var piece in l.order)
            {
                if (piece.cutList == null || !piece.cutList.Contains(c)) continue;
                var others = new List<PlanCutter>(piece.cutList);
                others.Remove(c);
                var plain = piece.uncut ?? piece.mb;
                string key = Key(piece, piece.first, p, others);
                var on = others.Count == 0 ? plain : was.TryGetValue(key, out var h) ? h : Find(key);
                if (on != null) { held[key] = on; continue; }
                wanted.Add(key);
                if (pending.ContainsKey(key)) continue;
                var job = PlanCutters.Begin(plain, p, others, piece.first, out _);
                if (job != null) pending[key] = System.Threading.Tasks.Task.Run(() => PlanCutters.Run(job));
            }
        }

        // the worker threads' cuts taken in: kept only if still wanted (an older one never lands on a newer edit)
        static void Collect()
        {
            if (pending.Count == 0) return;
            List<string> done = null;
            foreach (var kv in pending) if (kv.Value.IsCompleted) (done ??= new List<string>()).Add(kv.Key);
            if (done == null) return;
            bool landed = false;
            foreach (var key in done)
            {
                var t = pending[key];
                pending.Remove(key);
                if (t.Status != System.Threading.Tasks.TaskStatus.RanToCompletion || t.Result == null || !wanted.Contains(key)) continue;
                held[key] = t.Result;
                Keep(key, t.Result);
                landed = true;
            }
            // the dragged cutter's preview shown again with what came in (and the next cut sent for where it is now); never on a
            // building gone or a plan changed under it (an Undo mid-drag): the preview is the plan it was made on, or none
            if (landed && previewing.d != null && previewing.d.Revision == previewing.revision) PreviewCutter(previewing.d, previewing.moved);
            else if (landed) previewing = default;
            SceneView.RepaintAll();
        }

        /// <summary>Waits for the cuts being made, and those they lead to (tests and benches).</summary>
        internal static void WaitPrepared()
        {
            while (pending.Count > 0)
            {
                foreach (var t in new List<System.Threading.Tasks.Task<MeshBuilder>>(pending.Values)) t.Wait();
                Collect();
            }
        }

        /// <summary>
        /// The building shown with a cutter where it is dragged (<paramref name="moved"/>: a copy of it, the plan unchanged), in
        /// a mesh of its own: each part it leaves or meets is the others' cut with it cut again alone, on a worker thread (one
        /// in flight a part; till it is made the part shows its last cut, and the cutter's wire where it goes). A part whose
        /// others' cut is not made yet stays as it was. Ended with <see cref="EndPreview"/>.
        /// </summary>
        public static void PreviewCutter(BuildingData d, PlanCutter moved)
        {
            var l = Track(d);
            var p = l.resolved;
            if (p == null || l.revision != d.Revision) return;
            int gi = p.cutters.FindIndex(c => c.id == moved.id);
            if (gi < 0) return;
            previewing = (d, moved, d.Revision);
            var was = p.cutters[gi];
            p.cutters[gi] = moved; // for this call only: its place, the others as they are
            try
            {
                var order = new List<Piece>(l.order.Count);
                foreach (var piece in l.order)
                {
                    bool had = piece.cutList != null && piece.cutList.Contains(was);
                    var now = PlanCutters.Cuts(piece.kind) ? PlanCutters.For(p, piece.kind, piece.index, Box(piece)) : null;
                    bool has = now != null && now.Contains(moved);
                    if (!had && !has) { order.Add(piece); continue; }
                    var plain = piece.uncut ?? piece.mb;
                    int first = piece.cutList != null ? piece.first : Mathf.Max(plain.SubmeshCount, piece.mats.Length);
                    var others = new List<PlanCutter>(now ?? new List<PlanCutter>());
                    others.Remove(moved);
                    var on = others.Count == 0 ? plain : had ? Find(Key(piece, first, p, others)) : piece.mb;
                    if (on == null) { order.Add(piece); continue; } // not made yet: as it was
                    MeshBuilder mb = on;
                    var mats = others.Count == 0 ? piece.plain : Mats(piece.plain, first, p, others);
                    var part = (d, piece.kind, piece.index);
                    if (has)
                    {
                        string key = Key(piece, first, p, now);
                        var cut = Find(key);
                        if (cut == null)
                        {
                            if (!flying.TryGetValue(part, out var fk) || !pending.ContainsKey(fk))
                            {
                                PlanCutters.Made++;
                                var job = PlanCutters.Begin(on, p, new List<PlanCutter> { moved }, first, out _, now);
                                if (job != null) { pending[key] = System.Threading.Tasks.Task.Run(() => PlanCutters.Run(job)); wanted.Add(key); flying[part] = key; }
                            }
                            if (lastShown.TryGetValue(part, out var last)) order.Add(new Piece { kind = piece.kind, index = piece.index, sig = piece.sig, mb = last.mb, mats = last.mats, uv = Cut(piece.uv, last.mb) });
                            else order.Add(piece);
                            continue;
                        }
                        held[key] = cut; // its letting go finds it made
                        mb = cut;
                        mats = Mats(piece.plain, first, p, now);
                    }
                    lastShown[part] = (mb, mats);
                    order.Add(new Piece { kind = piece.kind, index = piece.index, sig = piece.sig, mb = mb, mats = mats, uv = Cut(piece.uv, mb) });
                }
                if (l.own == null) l.own = new Mesh { name = "Basic Builder 3 • " + d.name + " (editing)", hideFlags = HideFlags.HideAndDontSave };
                List<Material> shown;
                using (PlanTiming.Time("preview: combine")) shown = Combine(order, l.own, dragging: true);
                Release(l, keepOwn: true);
                Show(d.GetComponent<MeshFilter>(), d.GetComponent<MeshRenderer>(), l.own, shown);
            }
            finally { p.cutters[gi] = was; }
        }

        /// <summary>A part as made last: its geometry, before its cut, its cut faces' first slot and its cutters (tests).</summary>
        internal static bool CutOf(BuildingData d, PartKind kind, int index, out MeshBuilder mb, out MeshBuilder plain, out int first, out List<PlanCutter> cutters)
        {
            mb = plain = null; first = 0; cutters = null;
            if (!live.TryGetValue(d, out var l) || !Hold(d, l)) return false;
            var piece = l.order.Find(x => x.kind == kind && x.index == index);
            if (piece == null) return false;
            mb = piece.mb; plain = piece.uncut ?? piece.mb; first = piece.first; cutters = piece.cutList;
            return true;
        }

        /// <summary>The building's parts cut by its cutters as made last (their kind, index in the resolved plan and geometry).</summary>
        internal static List<(PartKind kind, int index, MeshBuilder mb)> CutParts(BuildingData d)
        {
            var r = new List<(PartKind, int, MeshBuilder)>();
            var l = Track(d);
            Hold(d, l);
            foreach (var piece in l.order) if (piece.uncut != null) r.Add((piece.kind, piece.index, piece.mb));
            return r;
        }

        // a part made by one call: kept while its signature is the same
        static void Extra(Live l, Dictionary<PartId, Piece> kept, StringBuilder sb, PartId id, PartKind kind, int index, string sig, Material[] mats, System.Action<MeshBuilder> make)
        {
            sig = Compact(sig);
            if (!l.parts.TryGetValue(id, out var piece) || piece.sig != sig)
                piece = new Piece { sig = sig, mb = Geometry(sig, make) };
            piece.mats = mats;
            piece.kind = kind; piece.index = index;
            kept[id] = piece;
            l.order.Add(piece);
            sb.Append(sig).Append('#');
        }

        // the windows, chimneys and solar panels on roof i; their index counts them over all roofs (see PlanPicking)
        static void RoofParts(BuildingPlan p, int i, RoofSpec spec, float bottom, string roofSig, Live l, Dictionary<PartId, Piece> kept, StringBuilder sb, ref int counted)
        {
            var parts = p.roofs[i].parts;
            if (parts.Count == 0) return;
            RoofMesher.Surface surface = null;
            foreach (var rp in parts)
            {
                var mats = PlanGeometry.RoofPartMaterials(p, rp);
                var part = rp;
                Extra(l, kept, sb, rp.id, PartKind.RoofPart, counted++, PlanGeometry.RoofPartSignature(roofSig, rp, mats), mats, mb =>
                {
                    surface ??= new RoofMesher.Surface(spec);
                    PlanGeometry.MeshRoofPart(mb, surface, bottom, part);
                });
            }
        }

        // ------------------------------------------------------------------ M7.5: UV overrides

        static readonly List<Material> uvMats = new List<Material>();
        static readonly List<PlanGeometry.SlotRole> uvRoles = new List<PlanGeometry.SlotRole>();

        /// <summary>
        /// Each piece's slots' UV override (a wall face's, else its part's, else the building's), written in the mesh key
        /// (<paramref name="sb"/>) so only buildings mapped alike share a mesh; the pieces' own geometry stays as made (shared).
        /// The cut faces of a part take its override; the copies in an array's cells take their source's (Arrays).
        /// </summary>
        static void Mapped(BuildingPlan p, List<Piece> order, StringBuilder sb)
        {
            bool any = p.uv.on || p.walls.Exists(w => w.uv.on || w.faces != null && w.faces.Exists(f => f.uv.on)) || p.floors.Exists(f => f.uv.on) || p.roofs.Exists(r => r.uv.on)
                || p.stairs.Exists(s => s.uv.on) || p.railings.Exists(r => r.uv.on) || p.columns.Exists(c => c.uv.on);
            foreach (var piece in order)
            {
                piece.uv = null;
                if (!any) continue;
                var own = piece.kind switch
                {
                    PartKind.Wall when piece.index < p.walls.Count => p.walls[piece.index].uv,
                    PartKind.Floor when piece.index < p.floors.Count => p.floors[piece.index].uv,
                    PartKind.Roof when piece.index < p.roofs.Count => p.roofs[piece.index].uv,
                    PartKind.Stairs when piece.index < p.stairs.Count => p.stairs[piece.index].uv,
                    PartKind.Railing when piece.index < p.railings.Count => p.railings[piece.index].uv,
                    PartKind.Column when piece.index < p.columns.Count => p.columns[piece.index].uv,
                    _ => default,
                };
                var on = own.on ? own : p.uv;
                var w = piece.kind == PartKind.Wall && piece.index < p.walls.Count ? p.walls[piece.index] : null;
                bool faces = w != null && w.faces != null && w.faces.Exists(f => f.uv.on);
                if (!on.on && !faces) continue;
                var uv = new PlanUv[piece.mb.SubmeshCount];
                for (int s = 0; s < uv.Length; s++) uv[s] = on;
                if (faces)
                {
                    PlanGeometry.Spec(p, piece.index, uvMats, uvRoles);
                    for (int s = 0; s < uvRoles.Count && s < uv.Length; s++)
                        if (uvRoles[s].kind == PlanGeometry.SlotKind.Face && w.faces[uvRoles[s].index].uv.on) uv[s] = w.faces[uvRoles[s].index].uv;
                }
                piece.uv = uv;
                if (sb == null) continue;
                sb.Append('V').Append(order.IndexOf(piece)).Append(':');
                foreach (var u in uv) { if (!u.on) { sb.Append('-'); continue; } sb.Append(u.scale.x.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(u.scale.y.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(u.rotation.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(u.offset.x.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(u.offset.y.ToString("R", CultureInfo.InvariantCulture)).Append(';'); }
            }
        }

        // a piece's overrides on its cut (more slots: the cut faces take the part's, its first slot's)
        static PlanUv[] Cut(PlanUv[] uv, MeshBuilder mb)
        {
            if (uv == null || mb.SubmeshCount <= uv.Length) return uv;
            var r = new PlanUv[mb.SubmeshCount];
            for (int s = 0; s < r.Length; s++) r[s] = s < uv.Length ? uv[s] : uv[0];
            return r;
        }

        /// <summary>The pieces in one mesh, one submesh per distinct material; returns the materials in submesh order (a list kept for the next call).</summary>
        static List<Material> Combine(List<Piece> pieces, Mesh into, bool dragging = false, bool lightmap = false)
        {
            LayOut(pieces, distinct);
            all.Clear();
            foreach (var piece in pieces) all.Append(piece.mb, piece.slotOf, piece.uv);
            surfaces.Clear();
            foreach (var m in distinct)
            {
                // the texture sizes are looked up once a drag (the settings and materials do not change during one)
                if (!dragging || m == null) { surfaces.Add(SurfaceUv.For(m)); continue; }
                if (!uvOf.TryGetValue(m, out var uv)) uvOf[m] = uv = SurfaceUv.For(m);
                surfaces.Add(uv);
            }
            all.ToMesh(null, surfaces, lightmap && !dragging, into); // null: keeps the mesh's name (reading it makes a string)
            return distinct;
        }

        // each piece's slots onto the building's submeshes, one per distinct material, in the order they come
        static void LayOut(List<Piece> pieces, List<Material> into)
        {
            into.Clear();
            foreach (var piece in pieces)
            {
                if (piece.slotOf.Length < piece.mb.SubmeshCount) piece.slotOf = new int[piece.mb.SubmeshCount];
                for (int s = 0; s < piece.mb.SubmeshCount; s++)
                {
                    var m = piece.mats[s < piece.mats.Length ? s : 0];
                    int k = into.IndexOf(m);
                    if (k < 0) { k = into.Count; into.Add(m); }
                    piece.slotOf[s] = k;
                }
            }
        }

        // which part each triangle of the combined mesh came from: submesh by submesh, piece by piece, as Combine laid them out
        static Picking PickingOf(List<Piece> pieces, Mesh mesh)
        {
            var partOf = new List<int>();
            var slotIn = new List<int>();
            var tris = new List<int>();
            for (int k = 0; k < mesh.subMeshCount; k++)
            {
                for (int i = 0; i < pieces.Count; i++)
                    for (int s = 0; s < pieces[i].mb.SubmeshCount; s++)
                        if (pieces[i].slotOf[s] == k)
                            for (int t = pieces[i].mb.TrianglesIn(s); t > 0; t--) { partOf.Add(i); slotIn.Add(s); }
                tris.AddRange(mesh.GetTriangles(k));
            }
            var kinds = new PartKind[pieces.Count];
            var places = new int[pieces.Count];
            for (int i = 0; i < pieces.Count; i++) { kinds[i] = pieces[i].kind; places[i] = pieces[i].index; }
            return new Picking { vertices = mesh.vertices, triangles = tris.ToArray(), partOf = partOf.ToArray(), slotIn = slotIn.ToArray(), kindOf = kinds, indexOf = places };
        }

        static readonly List<Material> current = new List<Material>();

        static void Show(MeshFilter mf, MeshRenderer mr, Mesh mesh, IReadOnlyList<Material> mats)
        {
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;
            mr.GetSharedMaterials(current); // no array made when nothing changed
            bool same = current.Count == mats.Count;
            for (int i = 0; same && i < mats.Count; i++) same = current[i] == mats[i];
            if (!same) mr.sharedMaterials = mats is Material[] a ? a : new List<Material>(mats).ToArray();
        }

        static void Release(Live l, bool keepOwn = false)
        {
            if (l.key != null && shared.TryGetValue(l.key, out var s) && --s.users <= 0)
            {
                if (s.picking != null) Pickings--;
                Object.DestroyImmediate(s.mesh);
                shared.Remove(l.key);
            }
            l.key = null;
            if (!keepOwn && l.own != null) { Object.DestroyImmediate(l.own); l.own = null; }
        }

        static void Drop(BuildingData d)
        {
            PlanPickIndex.Dirty(d);
            if (previewing.d == d) previewing = default; // gone (its scene closed): a cut landing later shows nothing
            foreach (var k in new List<(BuildingData, PartKind, int)>(lastShown.Keys)) if (k.Item1 == d) { lastShown.Remove(k); flying.Remove(k); }
            if (!live.TryGetValue(d, out var l)) return;
            EndSplit(l); // M9.5: a drag's moving mesh, if its building went mid-drag
            Release(l);
            foreach (var u in l.cells) Let(u.key);
            l.cells.Clear();
            live.Remove(d);
        }

        internal static void Clear()
        {
            foreach (var l in live.Values) Release(l);
            live.Clear();
            foreach (var s in shared.Values) Object.DestroyImmediate(s.mesh);
            shared.Clear();
            foreach (var c in cells.Values) Object.DestroyImmediate(c.mesh);
            cells.Clear();
            geometry.Clear();
            foreach (var m in proxies.Values) Object.DestroyImmediate(m);
            proxies.Clear();
        }

        /// <summary>Every building's geometry now (tests, and after a setting changed).</summary>
        internal static void BuildAll()
        {
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (d.isActiveAndEnabled) Build(d);
        }
    }
}
