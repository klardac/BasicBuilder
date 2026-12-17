using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The geometry of the 3.0 buildings, made from their plans and never saved. Buildings with the same plan share one mesh
    /// (looked up by what it is made of, not by whose it is). A building being dragged draws a mesh of its own, made again in
    /// place on every move, so a shared mesh is never changed; when the drag ends it shares again. Each wall's mesher output is
    /// kept, so a change re-meshes only the walls it reaches.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanMeshes
    {
        sealed class Shared
        {
            public Mesh mesh;
            public Material[] materials;
            public int users;
        }

        sealed class Piece
        {
            public string sig;
            public MeshBuilder mb;
            public Material[] mats;
        }

        sealed class Live
        {
            public int revision = int.MinValue;
            public string key;        // the shared mesh used, or null
            public Mesh own;          // the building's own mesh while it is dragged
            public Dictionary<PartId, Piece> walls = new Dictionary<PartId, Piece>();
        }

        static readonly Dictionary<string, Shared> shared = new Dictionary<string, Shared>();
        static readonly Dictionary<BuildingData, Live> live = new Dictionary<BuildingData, Live>();

        /// <summary>Walls run through the mesher so far (the others came from what was kept), for tests and benches.</summary>
        internal static int WallsMeshed { get; private set; }
        /// <summary>Meshes in use, each shared by every building with its plan.</summary>
        internal static int SharedMeshes => shared.Count;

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
            var pieces = Pieces(d.Plan, l, out string key);
            if (l.own == null && l.key == key && shared.TryGetValue(key, out var same) && mf.sharedMesh == same.mesh) return;
            if (!shared.TryGetValue(key, out var s))
            {
                var mesh = new Mesh { name = "Basic Builder 3 • " + d.name, hideFlags = HideFlags.HideAndDontSave };
                s = shared[key] = new Shared { mesh = mesh, materials = Combine(pieces, mesh, BuilderSettings.instance.lightmapUvs) };
            }
            s.users++; // before the old one is let go, so a mesh kept is never made again
            Release(l);
            l.key = key;
            Show(mf, mr, s.mesh, s.materials);
        }

        /// <summary>Shows <paramref name="preview"/> on the building in a mesh of its own (no lightmap UVs), the plan unchanged.</summary>
        public static void Preview(BuildingData d, BuildingPlan preview)
        {
            var l = Track(d);
            var pieces = Pieces(preview, l, out _);
            if (l.own == null) l.own = new Mesh { name = "Basic Builder 3 • " + d.name + " (editing)", hideFlags = HideFlags.HideAndDontSave };
            var mats = Combine(pieces, l.own, false);
            Release(l, keepOwn: true);
            Show(d.GetComponent<MeshFilter>(), d.GetComponent<MeshRenderer>(), l.own, mats);
        }

        /// <summary>The drag is over: the building shares a mesh again (its own one is dropped).</summary>
        public static void EndPreview(BuildingData d)
        {
            var l = Track(d);
            if (l.own != null) { Object.DestroyImmediate(l.own); l.own = null; }
            l.revision = int.MinValue;
            Build(d);
        }

        static List<Piece> Pieces(BuildingPlan p, Live l, out string key)
        {
            var list = new List<Piece>(p.walls.Count);
            var kept = new Dictionary<PartId, Piece>(p.walls.Count);
            var sb = new StringBuilder();
            for (int i = 0; i < p.walls.Count; i++)
            {
                var spec = PlanGeometry.Spec(p, i);
                var mats = PlanGeometry.Materials(p.walls[i]);
                string sig = PlanGeometry.Signature(spec, mats);
                if (!l.walls.TryGetValue(p.walls[i].id, out var piece) || piece.sig != sig)
                {
                    piece = new Piece { sig = sig, mb = new MeshBuilder(), mats = mats };
                    WallMesher.Build(piece.mb, spec);
                    WallsMeshed++;
                }
                kept[p.walls[i].id] = piece;
                list.Add(piece);
                sb.Append(sig).Append('#');
            }
            l.walls = kept;
            key = Hash128.Compute(sb.ToString()).ToString();
            return list;
        }

        /// <summary>The pieces in one mesh, one submesh per distinct material; returns the materials in submesh order.</summary>
        static Material[] Combine(List<Piece> pieces, Mesh into, bool lightmapUvs)
        {
            var distinct = new List<Material>();
            var all = new MeshBuilder();
            foreach (var piece in pieces)
            {
                var slotOf = new int[piece.mb.SubmeshCount];
                for (int s = 0; s < slotOf.Length; s++)
                {
                    var m = piece.mats[s < piece.mats.Length ? s : 0];
                    int k = distinct.IndexOf(m);
                    if (k < 0) { k = distinct.Count; distinct.Add(m); }
                    slotOf[s] = k;
                }
                all.Append(piece.mb, slotOf);
            }
            var surfaces = distinct.ConvertAll(m => SurfaceUv.For(m));
            all.ToMesh(into.name, surfaces, lightmapUvs, into);
            return distinct.ToArray();
        }

        static void Show(MeshFilter mf, MeshRenderer mr, Mesh mesh, Material[] mats)
        {
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;
            var current = mr.sharedMaterials;
            bool same = current.Length == mats.Length;
            for (int i = 0; same && i < mats.Length; i++) same = current[i] == mats[i];
            if (!same) mr.sharedMaterials = mats;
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
