using System.Collections.Generic;
using System.Text;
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
            public PartKind[] kindOf; // per piece: Wall or Floor
            public int[] indexOf;     // per piece: its place in the plan's walls or floors
        }

        sealed class Shared
        {
            public Mesh mesh;
            public Picking picking;
            public int users;
        }

        sealed class Piece
        {
            public PartKind kind; // Wall or Floor, at index in its list (as of the last build)
            public int index;
            public string sig;
            public MeshBuilder mb;
            public Material[] mats;
            public int[] slotOf = new int[0];
        }

        sealed class Live
        {
            public int revision = int.MinValue;
            public string key;        // the shared mesh used, or null
            public Mesh own;          // the building's own mesh while it is dragged
            public Dictionary<PartId, Piece> parts = new Dictionary<PartId, Piece>();
            public readonly Dictionary<PartId, Piece> dragged = new Dictionary<PartId, Piece>(); // parts made again during a drag
            public readonly List<Piece> order = new List<Piece>();
            public readonly List<Material> materials = new List<Material>(); // this building's, submesh by submesh (the mesh may be shared by buildings with others)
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
                        l.revision = int.MinValue;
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
            if (!live.TryGetValue(d, out var l)) live[d] = l = new Live();
            return l;
        }

        static void Update()
        {
            List<BuildingData> stale = null, gone = null;
            foreach (var kv in live)
            {
                if (kv.Key == null) (gone ??= new List<BuildingData>()).Add(kv.Key);
                else if (kv.Value.revision != kv.Key.Revision && kv.Value.own == null) (stale ??= new List<BuildingData>()).Add(kv.Key);
            }
            if (gone != null) foreach (var d in gone) Drop(d);
            if (stale != null) foreach (var d in stale) Build(d);
        }

        /// <summary>Makes (or finds) the building's mesh for its plan as it is now.</summary>
        /// <summary>
        /// Roofs left out of the meshes (and so of picking), to edit what is under them. For this editor session only (kept over
        /// script reloads, off when the editor starts): not in the plan, and never left on for the next session or a test run.
        /// </summary>
        public static bool HideRoofs
        {
            get => UnityEditor.SessionState.GetBool("BasicBuilder3.HideRoofs", false);
            set => UnityEditor.SessionState.SetBool("BasicBuilder3.HideRoofs", value);
        }

        public static void Build(BuildingData d)
        {
            var l = Track(d);
            l.revision = d.Revision;
            var mf = d.GetComponent<MeshFilter>();
            var mr = d.GetComponent<MeshRenderer>();
            if (!d.Usable)
            {
                Release(l);
                mf.sharedMesh = null;
                return;
            }
            bool lightmap = Lightmapped(d);
            string key = Pieces(d.Plan, l, lightmap);
            if (l.own == null && l.key == key && shared.TryGetValue(key, out var same) && mf.sharedMesh == same.mesh) { Show(mf, mr, same.mesh, l.materials); PlanColliders.Sync(d, key, same.mesh); return; }
            if (!shared.TryGetValue(key, out var s))
            {
                var mesh = new Mesh { name = "Basic Builder 3 • " + d.name, hideFlags = HideFlags.HideAndDontSave };
                s = shared[key] = new Shared { mesh = mesh };
                Combine(l.order, mesh, lightmap: lightmap);
                s.picking = PickingOf(l.order, mesh);
            }
            s.users++; // before the old one is let go, so a mesh kept is never made again
            Release(l);
            l.key = key;
            Show(mf, mr, s.mesh, l.materials);
            PlanColliders.Sync(d, key, s.mesh);
        }

        /// <summary>The picking data of the building's shared mesh; none while it is dragged or not built.</summary>
        internal static bool TryPicking(BuildingData d, out Picking picking)
        {
            picking = null;
            return live.TryGetValue(d, out var l) && l.own == null && l.key != null && shared.TryGetValue(l.key, out var s) && (picking = s.picking) != null;
        }

        /// <summary>
        /// Shows <paramref name="preview"/> on the building in a mesh of its own, the plan unchanged. Only the parts the change
        /// reaches are made again: for a wall (<paramref name="kind"/> Wall, its place <paramref name="index"/>), the walls that
        /// may join it before or after the move and the floors that follow it; for a floor, that floor. None: every part.
        /// </summary>
        public static void Preview(BuildingData d, BuildingPlan preview, PartKind kind = PartKind.None, int index = -1, PartId dragged = default)
        {
            Anchors.Preview(d, preview);
            int roofPart = 0;
            var l = Track(d);
            l.order.Clear();
            for (int i = 0; i < preview.walls.Count; i++)
            {
                var w = preview.walls[i];
                bool remake = kind == PartKind.None || kind == PartKind.Wall && Reaches(preview, d.Plan, index, i);
                var piece = Dragged(l, w.id, remake, out bool fresh);
                if (piece.mats == null) { PlanGeometry.Spec(preview, i, slots); piece.mats = slots.ToArray(); } // a drag moves parts, never changes their materials
                if (fresh) { WallMesher.Build(piece.mb, PlanGeometry.Spec(preview, i)); WallsMeshed++; }
                piece.kind = PartKind.Wall; piece.index = i;
                l.order.Add(piece);
            }
            var moved = kind == PartKind.Wall && index >= 0 && index < preview.walls.Count ? preview.walls[index].id : PartId.None;
            for (int i = 0; i < preview.floors.Count; i++)
            {
                var f = preview.floors[i];
                bool remake = kind == PartKind.None || kind == PartKind.Floor && i == index || !moved.IsNone && PlanGeometry.Follows(preview, f, moved);
                var piece = Dragged(l, f.id, remake, out bool fresh);
                if (piece.mats == null) piece.mats = PlanGeometry.FloorMaterials(preview, f);
                if (fresh) PlanGeometry.MeshFloor(piece.mb, PlanGeometry.Floor(preview, i));
                piece.kind = PartKind.Floor; piece.index = i;
                l.order.Add(piece);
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
                if (fresh) { spec = PlanGeometry.Roof(preview, i, out bottom); PlanGeometry.MeshRoof(piece.mb, spec, bottom); }
                piece.kind = PartKind.Roof; piece.index = i;
                l.order.Add(piece);
                RoofMesher.Surface surface = null;
                foreach (var rp in r.parts)
                {
                    // a roof made again takes its parts with it; a part moved on its own is made again alone
                    var part = Dragged(l, rp.id, fresh || kind == PartKind.RoofPart && rp.id == dragged, out bool again);
                    if (part.mats == null) part.mats = PlanGeometry.RoofPartMaterials(preview, rp);
                    if (again)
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
            if (l.own == null) l.own = new Mesh { name = "Basic Builder 3 • " + d.name + " (editing)", hideFlags = HideFlags.HideAndDontSave };
            var mats = Combine(l.order, l.own, dragging: true);
            Release(l, keepOwn: true);
            Show(d.GetComponent<MeshFilter>(), d.GetComponent<MeshRenderer>(), l.own, mats);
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
            return piece;
        }

        /// <summary>The drag is over: the building shares a mesh again (its own one is dropped).</summary>
        public static void EndPreview(BuildingData d)
        {
            var l = Track(d);
            if (l.own != null) { Object.DestroyImmediate(l.own); l.own = null; }
            l.dragged.Clear();
            uvOf.Clear();
            l.revision = int.MinValue;
            Build(d);
            Anchors.EndPreview(d);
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

        static string Pieces(BuildingPlan p, Live l, bool lightmap = false)
        {
            var kept = new Dictionary<PartId, Piece>(p.walls.Count + p.floors.Count + p.roofs.Count);
            int roofPart = 0;
            var sb = new StringBuilder(lightmap ? "U1#" : "U0#"); // a mesh with lightmap UVs has another key
            l.order.Clear();
            for (int i = 0; i < p.walls.Count; i++)
            {
                var spec = PlanGeometry.Spec(p, i, slots);
                var mats = slots.ToArray();
                string sig = PlanGeometry.Signature(spec, mats);
                if (!l.parts.TryGetValue(p.walls[i].id, out var piece) || piece.sig != sig)
                {
                    piece = new Piece { sig = sig, mb = new MeshBuilder { keepPrimitives = false } };
                    WallMesher.Build(piece.mb, spec);
                    WallsMeshed++;
                }
                piece.mats = mats; // a mesh kept may now have other materials
                piece.kind = PartKind.Wall; piece.index = i;
                kept[p.walls[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
            }
            for (int i = 0; i < p.floors.Count; i++)
            {
                var shape = PlanGeometry.Floor(p, i);
                var mats = PlanGeometry.FloorMaterials(p, p.floors[i]);
                string sig = PlanGeometry.FloorSignature(shape, mats);
                if (!l.parts.TryGetValue(p.floors[i].id, out var piece) || piece.sig != sig)
                {
                    piece = new Piece { sig = sig, mb = new MeshBuilder { keepPrimitives = false } };
                    PlanGeometry.MeshFloor(piece.mb, shape);
                }
                piece.mats = mats;
                piece.kind = PartKind.Floor; piece.index = i;
                kept[p.floors[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
            }
            for (int i = 0; i < p.roofs.Count && !HideRoofs; i++)
            {
                var spec = PlanGeometry.Roof(p, i, out float bottom);
                var mats = PlanGeometry.RoofMaterials(p, p.roofs[i]);
                string sig = PlanGeometry.RoofSignature(spec, bottom, mats);
                if (!l.parts.TryGetValue(p.roofs[i].id, out var piece) || piece.sig != sig)
                {
                    piece = new Piece { sig = sig, mb = new MeshBuilder { keepPrimitives = false } };
                    PlanGeometry.MeshRoof(piece.mb, spec, bottom);
                }
                piece.mats = mats;
                piece.kind = PartKind.Roof; piece.index = i;
                kept[p.roofs[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
                RoofParts(p, i, spec, bottom, sig, l, kept, sb, ref roofPart);
            }
            for (int i = 0; i < p.stairs.Count; i++)
            {
                var st = p.stairs[i];
                var mats = PlanGeometry.StairsMaterials(p, st);
                Extra(l, kept, sb, st.id, PartKind.Stairs, i, PlanGeometry.StairsSignature(p, st, mats), mats, mb => PlanGeometry.MeshStairs(mb, p, st));
            }
            for (int i = 0; i < p.railings.Count; i++)
            {
                var spec = PlanGeometry.Railing(p, p.railings[i], out var turn, out var at);
                if (spec.path.Count < 2) continue;
                var mats = PlanGeometry.RailingMaterials(p, p.railings[i]);
                Extra(l, kept, sb, p.railings[i].id, PartKind.Railing, i, PlanGeometry.RailingSignature(spec, turn, at, mats), mats, mb => PlanGeometry.MeshRailing(mb, spec, turn, at));
            }
            l.parts = kept;
            // which of the parts' slots share a material: the submesh layout, the only thing of the materials in the key
            LayOut(l.order, l.materials);
            sb.Append('L');
            foreach (var piece in l.order) { for (int s = 0; s < piece.mb.SubmeshCount; s++) sb.Append(piece.slotOf[s]).Append(','); sb.Append(';'); }
            return Hash128.Compute(sb.ToString()).ToString();
        }

        // a part made by one call: kept while its signature is the same
        static void Extra(Live l, Dictionary<PartId, Piece> kept, StringBuilder sb, PartId id, PartKind kind, int index, string sig, Material[] mats, System.Action<MeshBuilder> make)
        {
            if (!l.parts.TryGetValue(id, out var piece) || piece.sig != sig)
            {
                piece = new Piece { sig = sig, mb = new MeshBuilder { keepPrimitives = false } };
                make(piece.mb);
            }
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

        /// <summary>The pieces in one mesh, one submesh per distinct material; returns the materials in submesh order (a list kept for the next call).</summary>
        static List<Material> Combine(List<Piece> pieces, Mesh into, bool dragging = false, bool lightmap = false)
        {
            LayOut(pieces, distinct);
            all.Clear();
            foreach (var piece in pieces) all.Append(piece.mb, piece.slotOf);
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
            var tris = new List<int>();
            for (int k = 0; k < mesh.subMeshCount; k++)
            {
                for (int i = 0; i < pieces.Count; i++)
                    for (int s = 0; s < pieces[i].mb.SubmeshCount; s++)
                        if (pieces[i].slotOf[s] == k)
                            for (int t = pieces[i].mb.TrianglesIn(s); t > 0; t--) partOf.Add(i);
                tris.AddRange(mesh.GetTriangles(k));
            }
            var kinds = new PartKind[pieces.Count];
            var places = new int[pieces.Count];
            for (int i = 0; i < pieces.Count; i++) { kinds[i] = pieces[i].kind; places[i] = pieces[i].index; }
            return new Picking { vertices = mesh.vertices, triangles = tris.ToArray(), partOf = partOf.ToArray(), kindOf = kinds, indexOf = places };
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
                Object.DestroyImmediate(s.mesh);
                shared.Remove(l.key);
            }
            l.key = null;
            if (!keepOwn && l.own != null) { Object.DestroyImmediate(l.own); l.own = null; }
        }

        static void Drop(BuildingData d)
        {
            if (!live.TryGetValue(d, out var l)) return;
            Release(l);
            live.Remove(d);
        }

        static void Clear()
        {
            foreach (var l in live.Values) Release(l);
            live.Clear();
            foreach (var s in shared.Values) Object.DestroyImmediate(s.mesh);
            shared.Clear();
        }

        /// <summary>Every building's geometry now (tests, and after a setting changed).</summary>
        internal static void BuildAll()
        {
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (d.isActiveAndEnabled) Build(d);
        }
    }
}
