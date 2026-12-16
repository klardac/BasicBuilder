using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// What a building looks like from further away, for the City Preview: its renderers (all of them, and those seen from
    /// outside), its bounds in its own space, a proxy (its outer walls, roofs, floors and columns, one mesh with a sub-mesh a
    /// material) and its box (the last level). Found once a building and again when a part of it is rebuilt.
    /// </summary>
    internal sealed class BuildingLook
    {
        public Renderer[] all, outside;
        public Bounds local;           // the building's renderers' bounds in its own space
        public Material boxMaterial;   // what its box is drawn with (its most used outer wall material)
        public Hash128 proxyKey;       // what its proxy is made of (not where it stands): equal for copies of one house
        public ProxyCache.Entry proxy; // made when first wanted

        static readonly Dictionary<Building, BuildingLook> looks = new Dictionary<Building, BuildingLook>();

        static BuildingLook()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += (_, __) => Clear();
        }

        internal static void Clear()
        {
            foreach (var l in looks.Values) ProxyCache.Release(l.proxy);
            looks.Clear();
        }

        internal static int Count => looks.Count;

        /// <summary>A part was rebuilt: its building is looked at again when next drawn.</summary>
        internal static void Touched(Component part)
        {
            if (looks.Count == 0 || part == null) return;
            var b = part.GetComponentInParent<Building>(true);
            if (b != null && looks.TryGetValue(b, out var l)) { ProxyCache.Release(l.proxy); looks.Remove(b); }
        }

        internal static BuildingLook Of(Building b)
        {
            // (a part rebuilt or gone says so through Touched; only the first renderer is looked at, for speed)
            if (looks.TryGetValue(b, out var l) && (l.all.Length == 0 || l.all[0] != null)) return l;
            if (l != null) ProxyCache.Release(l.proxy);
            looks[b] = l = Make(b);
            return l;
        }

        // the parts a proxy keeps: the big outer surfaces (small parts, models and indoor things are left out)
        static readonly Type[] proxyParts = { typeof(BuilderWall), typeof(BuilderRoof), typeof(BuilderFloor), typeof(BuilderColumn) };

        static BuildingLook Make(Building b)
        {
            var parts = BuilderSystem.PartsUnder(new[] { b.gameObject });
            var inside = new HashSet<GameObject>(InteriorOps.Interior(parts).Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<Transform>(true)).Select(t => t.gameObject));
            var all = b.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (r is MeshRenderer) && r.GetComponent<MeshFilter>()?.sharedMesh != null).ToArray();
            var l = new BuildingLook { all = all, outside = all.Where(r => !inside.Contains(r.gameObject)).ToArray() };
            var toLocal = b.transform.worldToLocalMatrix;
            bool any = false;
            var hash = new Hash128();
            hash.Append(ProxyCache.Version);
            var wallUse = new Dictionary<Material, int>();
            foreach (var r in l.outside)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var m = toLocal * r.localToWorldMatrix;
                var mb = mesh.bounds;
                foreach (var c in Corners(mb)) { var p = m.MultiplyPoint3x4(c); if (!any) { l.local = new Bounds(p, Vector3.zero); any = true; } else l.local.Encapsulate(p); }
                if (!proxyParts.Any(t => r.GetComponent(t) != null)) continue;
                hash.Append(ProxyCache.MeshHash(mesh).ToString());
                for (int i = 0; i < 16; i++) hash.Append(Mathf.Round(m[i] * 1000f));
                foreach (var mat in r.sharedMaterials) hash.Append(ProxyCache.MaterialKey(mat));
                if (r.GetComponent<BuilderWall>() != null && r.sharedMaterial != null) { wallUse.TryGetValue(r.sharedMaterial, out int n); wallUse[r.sharedMaterial] = n + 1; }
            }
            l.proxyKey = hash;
            l.boxMaterial = wallUse.Count > 0 ? wallUse.OrderByDescending(kv => kv.Value).First().Key : l.outside.Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
            return l;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
        }

        /// <summary>The proxy: the outer walls, roofs, floors and columns merged, a sub-mesh a material, in the building's space.</summary>
        internal static (Mesh mesh, Material[] materials) BuildProxy(Building b, BuildingLook l)
        {
            var toLocal = b.transform.worldToLocalMatrix;
            var groups = new Dictionary<Material, List<CombineInstance>>();
            foreach (var r in l.outside)
            {
                if (r == null || !proxyParts.Any(t => r.GetComponent(t) != null)) continue;
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var mat = i < mats.Length ? mats[i] : null;
                    if (mat == null) continue;
                    if (!groups.TryGetValue(mat, out var list)) groups[mat] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = toLocal * r.localToWorldMatrix });
                }
            }
            var parts = new List<CombineInstance>();
            var materials = new List<Material>();
            var temps = new List<Mesh>();
            foreach (var kv in groups)
            {
                var one = new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
                one.CombineMeshes(kv.Value.ToArray(), true, true);
                temps.Add(one);
                // an empty one would be left out of the merge below, and the materials after it would slip
                if (one.vertexCount == 0 || one.GetIndexCount(0) == 0) continue;
                parts.Add(new CombineInstance { mesh = one, transform = Matrix4x4.identity });
                materials.Add(kv.Key);
            }
            var proxy = new Mesh { name = "Basic Builder Proxy", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            if (parts.Count > 0) proxy.CombineMeshes(parts.ToArray(), false, false);
            foreach (var t in temps) Object.DestroyImmediate(t);
            if (proxy.vertexCount < 65536) proxy.indexFormat = IndexFormat.UInt16;
            proxy.RecalculateBounds();
            return (proxy, materials.ToArray());
        }
    }

    /// <summary>
    /// The proxies, kept in memory (hidden, never saved) and in the Library (made again if it is gone or broken), shared by
    /// buildings with the same key, given back when no building uses them and the cache is over its size.
    /// </summary>
    internal static class ProxyCache
    {
        /// <summary>The proxy maker's and file format's version: part of every key.</summary>
        internal const int Version = 2;
        /// <summary>How many proxies are kept in memory once no building uses them.</summary>
        internal static int KeepUnused = 256;

        internal sealed class Entry
        {
            public Hash128 key;
            public Mesh mesh;
            public Material[] materials;
            public int users;
            public long used;
            public bool fromDisk;
        }

        static readonly Dictionary<Hash128, Entry> entries = new Dictionary<Hash128, Entry>();
        static long clock;
        internal static int Made, Loaded, Shared;

        internal static string Folder => Path.Combine("Library", "BasicBuilderCache", "Proxies", "v" + Version);

        static ProxyCache()
        {
            AssemblyReloadEvents.beforeAssemblyReload += ClearMemory;
        }

        internal static int InMemory => entries.Count;

        /// <summary>What the proxies in memory take (bytes).</summary>
        internal static long MemoryBytes => entries.Values.Where(e => e.mesh != null).Sum(e => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(e.mesh));

        /// <summary>The building's proxy: from memory, else from the Library, else made (and written there).</summary>
        internal static Entry Get(Building b, BuildingLook l)
        {
            if (l.proxy != null && l.proxy.mesh != null) { l.proxy.used = ++clock; return l.proxy; }
            if (entries.TryGetValue(l.proxyKey, out var e) && e.mesh != null) { Shared++; }
            else
            {
                e = Load(l.proxyKey);
                if (e != null) Loaded++;
                else
                {
                    var (mesh, mats) = BuildingLook.BuildProxy(b, l);
                    e = new Entry { key = l.proxyKey, mesh = mesh, materials = mats };
                    Save(e);
                    Made++;
                }
                entries[l.proxyKey] = e;
            }
            e.users++;
            e.used = ++clock;
            l.proxy = e;
            Trim();
            return e;
        }

        internal static void Release(Entry e)
        {
            if (e != null && e.users > 0) e.users--;
        }

        static void Trim()
        {
            var unused = entries.Values.Where(x => x.users == 0).ToList();
            if (unused.Count <= KeepUnused) return;
            foreach (var x in unused.OrderBy(x => x.used).Take(unused.Count - KeepUnused))
            {
                if (x.mesh != null) Object.DestroyImmediate(x.mesh);
                entries.Remove(x.key);
            }
        }

        internal static void ClearMemory()
        {
            foreach (var e in entries.Values) if (e.mesh != null) Object.DestroyImmediate(e.mesh);
            entries.Clear();
            BuildingLook.Clear();
        }

        /// <summary>Every proxy thrown away, in memory and in the Library (they are made again when wanted).</summary>
        internal static void ClearAll()
        {
            ClearMemory();
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Made = Loaded = Shared = 0;
        }

        // ------------------------------------------------------------------ keys

        // each mesh's content hash, until a refresh writes meshes again (a part's mesh is rewritten in place)
        static readonly Dictionary<Mesh, Hash128> meshHashes = new Dictionary<Mesh, Hash128>();
        static int hashedAt = -1;

        /// <summary>A mesh's content (its positions, normals, UVs and triangles), not its instance: the same in every session.</summary>
        internal static Hash128 MeshHash(Mesh m)
        {
            if (hashedAt != BuilderSystem.Revision) { meshHashes.Clear(); hashedAt = BuilderSystem.Revision; }
            if (meshHashes.TryGetValue(m, out var h)) return h;
            h = new Hash128();
            h.Append(m.vertexCount);
            h.Append(m.subMeshCount);
            var v = m.vertices;
            if (v.Length > 0) h.Append(v);
            var n = m.normals;
            if (n.Length > 0) h.Append(n);
            var uv = m.uv;
            if (uv.Length > 0) h.Append(uv);
            for (int i = 0; i < m.subMeshCount; i++) { var t = m.GetTriangles(i); if (t.Length > 0) h.Append(t); }
            if (meshHashes.Count > 20000) meshHashes.Clear();
            meshHashes[m] = h;
            return h;
        }

        /// <summary>A material's lasting name: its asset's GUID and local id (or its name for one that is not an asset).</summary>
        internal static string MaterialKey(Material m)
        {
            if (m == null) return "-";
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out string guid, out long id) ? guid + ":" + id : "name:" + m.name;
        }

        static Material MaterialOf(string key)
        {
            if (key.StartsWith("name:") || key == "-") return null;
            var parts = key.Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[1], out long id)) return null;
            var path = AssetDatabase.GUIDToAssetPath(parts[0]);
            if (string.IsNullOrEmpty(path)) return null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is Material mat && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mat, out _, out long lid) && lid == id) return mat;
            return null;
        }

        // ------------------------------------------------------------------ the Library files

        static string FileOf(Hash128 key) => Path.Combine(Folder, key + ".proxy");

        static void Save(Entry e)
        {
            // a material that is not an asset cannot be found again from a file: such a proxy stays in memory only
            if (e.materials.Any(m => MaterialKey(m).StartsWith("name:"))) return;
            try
            {
                Directory.CreateDirectory(Folder);
                using var w = new BinaryWriter(File.Create(FileOf(e.key)));
                w.Write(Version);
                var m = e.mesh;
                var v = m.vertices; var n = m.normals; var uv = m.uv;
                w.Write(v.Length);
                foreach (var p in v) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                w.Write(n.Length);
                foreach (var p in n) { w.Write(p.x); w.Write(p.y); w.Write(p.z); }
                w.Write(uv.Length);
                foreach (var p in uv) { w.Write(p.x); w.Write(p.y); }
                w.Write(m.subMeshCount);
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s);
                    w.Write(MaterialKey(e.materials[s]));
                    w.Write(t.Length);
                    foreach (int i in t) w.Write(i);
                }
            }
            catch (IOException) { }
        }

        static Entry Load(Hash128 key)
        {
            var path = FileOf(key);
            if (!File.Exists(path)) return null;
            try
            {
                using var r = new BinaryReader(File.OpenRead(path));
                if (r.ReadInt32() != Version) throw new InvalidDataException();
                var v = new Vector3[r.ReadInt32()];
                for (int i = 0; i < v.Length; i++) v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var n = new Vector3[r.ReadInt32()];
                for (int i = 0; i < n.Length; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var uv = new Vector2[r.ReadInt32()];
                for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                int subs = r.ReadInt32();
                var mesh = new Mesh { name = "Basic Builder Proxy", indexFormat = v.Length < 65536 ? IndexFormat.UInt16 : IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
                mesh.vertices = v;
                if (n.Length == v.Length) mesh.normals = n;
                if (uv.Length == v.Length) mesh.uv = uv;
                mesh.subMeshCount = subs;
                var mats = new Material[subs];
                for (int s = 0; s < subs; s++)
                {
                    mats[s] = MaterialOf(r.ReadString());
                    var t = new int[r.ReadInt32()];
                    for (int i = 0; i < t.Length; i++) t[i] = r.ReadInt32();
                    if (t.Any(i => i < 0 || i >= v.Length)) throw new InvalidDataException();
                    mesh.SetTriangles(t, s);
                }
                if (mats.Any(m => m == null)) { Object.DestroyImmediate(mesh); return null; }
                mesh.RecalculateBounds();
                return new Entry { key = key, mesh = mesh, materials = mats, fromDisk = true };
            }
            catch (Exception)
            {
                // broken (or an older format): thrown away and made again
                try { File.Delete(path); } catch (IOException) { }
                return null;
            }
        }
    }
}
