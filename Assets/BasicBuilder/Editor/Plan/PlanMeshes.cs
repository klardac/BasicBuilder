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
        /// <summary>A shared mesh's triangles in the building's space, each with its wall's place in the plan's wall list.</summary>
        internal sealed class Picking
        {
            public Vector3[] vertices;
            public int[] triangles;
            public int[] wallOf; // per triangle
        }

        sealed class Shared
        {
            public Mesh mesh;
            public Material[] materials;
            public Picking picking;
            public int users;
        }

        sealed class Piece
        {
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
            public Dictionary<PartId, Piece> walls = new Dictionary<PartId, Piece>();
            public readonly Dictionary<PartId, Piece> dragged = new Dictionary<PartId, Piece>(); // walls made again during a drag
            public readonly List<Piece> order = new List<Piece>();
        }

        static readonly Dictionary<string, Shared> shared = new Dictionary<string, Shared>();
        static readonly Dictionary<BuildingData, Live> live = new Dictionary<BuildingData, Live>();
        static readonly MeshBuilder all = new MeshBuilder { keepPrimitives = false };
        static readonly List<Material> distinct = new List<Material>();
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
            string key = Pieces(d.Plan, l);
            if (l.own == null && l.key == key && shared.TryGetValue(key, out var same) && mf.sharedMesh == same.mesh) return;
            if (!shared.TryGetValue(key, out var s))
            {
                var mesh = new Mesh { name = "Basic Builder 3 • " + d.name, hideFlags = HideFlags.HideAndDontSave };
                s = shared[key] = new Shared { mesh = mesh };
                s.materials = Combine(l.order, mesh).ToArray();
                s.picking = PickingOf(l.order, mesh);
            }
            s.users++; // before the old one is let go, so a mesh kept is never made again
            Release(l);
            l.key = key;
            Show(mf, mr, s.mesh, s.materials);
        }

        /// <summary>The picking data of the building's shared mesh; none while it is dragged or not built.</summary>
        internal static bool TryPicking(BuildingData d, out Picking picking)
        {
            picking = null;
            return live.TryGetValue(d, out var l) && l.own == null && l.key != null && shared.TryGetValue(l.key, out var s) && (picking = s.picking) != null;
        }

        /// <summary>
        /// Shows <paramref name="preview"/> on the building in a mesh of its own, the plan unchanged. Only the walls near
        /// <paramref name="changed"/> (its place in the wall list) before and after the move are made again; -1: every wall.
        /// </summary>
        public static void Preview(BuildingData d, BuildingPlan preview, int changed = -1)
        {
            var l = Track(d);
            l.order.Clear();
            for (int i = 0; i < preview.walls.Count; i++)
            {
                var w = preview.walls[i];
                Piece piece;
                if (changed < 0 || Reaches(preview, d.Plan, changed, i))
                {
                    if (!l.dragged.TryGetValue(w.id, out piece)) l.dragged[w.id] = piece = new Piece { mb = new MeshBuilder { keepPrimitives = false } };
                    piece.mb.Clear();
                    if (piece.mats == null) piece.mats = PlanGeometry.Materials(w); // a drag moves walls, never changes their materials
                    WallMesher.Build(piece.mb, PlanGeometry.Spec(preview, i));
                    WallsMeshed++;
                }
                else if (!l.walls.TryGetValue(w.id, out piece))
                {
                    piece = l.dragged[w.id] = new Piece { mb = new MeshBuilder { keepPrimitives = false }, mats = PlanGeometry.Materials(w) };
                    WallMesher.Build(piece.mb, PlanGeometry.Spec(preview, i));
                    WallsMeshed++;
                }
                l.order.Add(piece);
            }
            if (l.own == null) l.own = new Mesh { name = "Basic Builder 3 • " + d.name + " (editing)", hideFlags = HideFlags.HideAndDontSave };
            var mats = Combine(l.order, l.own, dragging: true);
            Release(l, keepOwn: true);
            Show(d.GetComponent<MeshFilter>(), d.GetComponent<MeshRenderer>(), l.own, mats);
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

        // The walls' pieces in plan order into l.order (each made again only when its signature changed); returns the mesh key.
        static string Pieces(BuildingPlan p, Live l)
        {
            var kept = new Dictionary<PartId, Piece>(p.walls.Count);
            var sb = new StringBuilder("U0#"); // no lightmap UVs: a mesh with them has another key
            l.order.Clear();
            for (int i = 0; i < p.walls.Count; i++)
            {
                var spec = PlanGeometry.Spec(p, i);
                var mats = PlanGeometry.Materials(p.walls[i]);
                string sig = PlanGeometry.Signature(spec, mats);
                if (!l.walls.TryGetValue(p.walls[i].id, out var piece) || piece.sig != sig)
                {
                    piece = new Piece { sig = sig, mb = new MeshBuilder { keepPrimitives = false }, mats = mats };
                    WallMesher.Build(piece.mb, spec);
                    WallsMeshed++;
                }
                kept[p.walls[i].id] = piece;
                l.order.Add(piece);
                sb.Append(sig).Append('#');
            }
            l.walls = kept;
            return Hash128.Compute(sb.ToString()).ToString();
        }

        /// <summary>The pieces in one mesh, one submesh per distinct material; returns the materials in submesh order (a list kept for the next call).</summary>
        static List<Material> Combine(List<Piece> pieces, Mesh into, bool dragging = false)
        {
            distinct.Clear();
            all.Clear();
            foreach (var piece in pieces)
            {
                if (piece.slotOf.Length < piece.mb.SubmeshCount) piece.slotOf = new int[piece.mb.SubmeshCount];
                for (int s = 0; s < piece.mb.SubmeshCount; s++)
                {
                    var m = piece.mats[s < piece.mats.Length ? s : 0];
                    int k = distinct.IndexOf(m);
                    if (k < 0) { k = distinct.Count; distinct.Add(m); }
                    piece.slotOf[s] = k;
                }
                all.Append(piece.mb, piece.slotOf);
            }
            surfaces.Clear();
            foreach (var m in distinct)
            {
                // the texture sizes are looked up once a drag (the settings and materials do not change during one)
                if (!dragging || m == null) { surfaces.Add(SurfaceUv.For(m)); continue; }
                if (!uvOf.TryGetValue(m, out var uv)) uvOf[m] = uv = SurfaceUv.For(m);
                surfaces.Add(uv);
            }
            all.ToMesh(null, surfaces, false, into); // null: keeps the mesh's name (reading it makes a string)
            return distinct;
        }

        // which wall each triangle of the combined mesh came from: submesh by submesh, piece by piece, as Combine laid them out
        static Picking PickingOf(List<Piece> pieces, Mesh mesh)
        {
            var wallOf = new List<int>();
            var tris = new List<int>();
            for (int k = 0; k < mesh.subMeshCount; k++)
            {
                for (int i = 0; i < pieces.Count; i++)
                    for (int s = 0; s < pieces[i].mb.SubmeshCount; s++)
                        if (pieces[i].slotOf[s] == k)
                            for (int t = pieces[i].mb.TrianglesIn(s); t > 0; t--) wallOf.Add(i);
                tris.AddRange(mesh.GetTriangles(k));
            }
            return new Picking { vertices = mesh.vertices, triangles = tris.ToArray(), wallOf = wallOf.ToArray() };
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
