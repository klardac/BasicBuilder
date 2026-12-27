using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The parts' meshes kept in the Library (Settings > Large Scenes > Mesh Cache In Library, off by default), each once by
    /// the signature it was built from (a signature says everything a mesh is made of, so one mesh serves every part, building
    /// and scene of that signature, also after Save As), in 256 files by the signature's first byte, written when a scene is
    /// saved. A part with no mesh (a scene saved without them) gets its mesh from there when the signature worked out from
    /// what the part is now is kept; else it is built as always. A broken, older or half-written file is ignored and written
    /// again. Rebuild All never reads it.
    /// </summary>
    [InitializeOnLoad]
    internal static class MeshCache
    {
        /// <summary>The file layout's version; the geometry's version is in every signature and in the header.</summary>
        internal const int Format = 1;
        const uint Magic = 0x43_4D_42_42; // "BBMC"

        internal static string Folder => Path.Combine("Library", "BasicBuilderCache", "Meshes", "v" + Format);

        static readonly ProfilerMarker findMarker = new ProfilerMarker("BasicBuilder.MeshCache.Find");
        static readonly ProfilerMarker readMarker = new ProfilerMarker("BasicBuilder.MeshCache.Read");
        static readonly ProfilerMarker writeMarker = new ProfilerMarker("BasicBuilder.MeshCache.Write");

        /// <summary>A mesh as kept: what it needs to be made again exactly.</summary>
        internal sealed class Data
        {
            public string name;
            public IndexFormat indexFormat;
            public Vector3[] positions, normals;
            public Vector4[] tangents;
            public Color32[] colors;
            public Vector2[] uv, uv2;
            public MeshTopology[] topologies;
            public int[][] indices;
        }

        // every mesh read or written this session, by signature (a signature says all a mesh is made of, so one kept for
        // any building serves every part of that signature); the files already read; and the meshes made from them, shared
        // by the parts of one signature as the builder shares them (forgotten with their scene)
        static readonly Dictionary<string, Data> bySig = new Dictionary<string, Data>();
        static readonly HashSet<string> read = new HashSet<string>();
        static readonly Dictionary<string, Mesh> made = new Dictionary<string, Mesh>();
        // the signatures in each file read or written
        static readonly Dictionary<string, HashSet<string>> inFile = new Dictionary<string, HashSet<string>>();

        internal static int Restored, Missed, Written;
        internal static double ReadMs, FindMs, WriteMs;

        static MeshCache()
        {
            EditorSceneManager.sceneSaved += Saved;
            EditorSceneManager.sceneClosed += _ => ForgetScene();
            AssemblyReloadEvents.beforeAssemblyReload += ForgetSession;
        }

        static bool On => BuilderSettings.instance.meshCache || BuilderSettings.instance.compactStorage;

        /// <summary>
        /// The mesh a part with none would get from the Library for this signature (made from what was kept, or the one
        /// already made for another part of the same signature); null when there is none.
        /// </summary>
        /// <summary>Whether this mesh is one the cache keeps (made from the Library for a signature): not to be freed.</summary>
        internal static bool Holds(Mesh m) => made.ContainsValue(m);

        internal static Mesh Find(Component part, string sig)
        {
            if (!On || part == null || string.IsNullOrEmpty(sig)) return null;
            using var _ = findMarker.Auto();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (made.TryGetValue(sig, out var mesh) && mesh != null) { Restored++; return mesh; }
                if (!bySig.TryGetValue(sig, out var data))
                {
                    if (!Read(FileOf(sig)) || !bySig.TryGetValue(sig, out data)) { Missed++; return null; }
                }
                mesh = Make(data);
                made[sig] = mesh;
                Restored++;
                return mesh;
            }
            finally { FindMs += sw.Elapsed.TotalMilliseconds; }
        }

        /// <summary>The file a signature is kept in.</summary>
        static string FileOf(string sig) => Path.Combine(Folder, Hash128.Compute(sig).ToString().Substring(0, 2) + ".bbpack");

        /// <summary>A file's meshes added to those known; false when it is not there or broken (then deleted).</summary>
        static bool Read(string file)
        {
            if (!read.Add(file)) return true;
            using var _ = readMarker.Auto();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Dictionary<string, Data> entries = null;
            if (File.Exists(file))
            {
                try
                {
                    using var r = new BinaryReader(File.OpenRead(file));
                    if (r.ReadUInt32() != Magic || r.ReadInt32() != Format || r.ReadString() != BuilderSystem.GeometryVersionId) throw new InvalidDataException();
                    int n = r.ReadInt32();
                    entries = new Dictionary<string, Data>(n);
                    for (int i = 0; i < n; i++)
                    {
                        string sig = r.ReadString();
                        entries[sig] = ReadData(r);
                    }
                    if (r.ReadUInt32() != Magic) throw new InvalidDataException(); // cut short
                }
                catch (Exception)
                {
                    // broken or older: as if there were none; written again at the next save
                    entries = null;
                    try { File.Delete(file); } catch (IOException) { }
                }
            }
            ReadMs += sw.Elapsed.TotalMilliseconds;
            var sigs = inFile[file] = new HashSet<string>();
            if (entries == null) return false;
            foreach (var kv in entries) { bySig[kv.Key] = kv.Value; sigs.Add(kv.Key); }
            return true;
        }

        static void Saved(UnityEngine.SceneManagement.Scene scene)
        {
            // Compact Building Storage wrote them already, as the scene was being saved
            if (!On || BuilderSettings.instance.compactStorage) return;
            WriteScene(scene);
        }

        /// <summary>The scene's parts' meshes not kept yet added to their files. Returns how many meshes were added.</summary>
        internal static int WriteScene(UnityEngine.SceneManagement.Scene scene)
        {
            using var _ = writeMarker.Auto();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Directory.CreateDirectory(Folder);
            var adding = new Dictionary<string, List<string>>();
            int n = 0;
            foreach (var part in BuilderSystem.PartsUnder(scene.GetRootGameObjects()))
            {
                var mf = part != null ? part.GetComponent<MeshFilter>() : null;
                var mesh = mf != null ? mf.sharedMesh : null;
                var sig = BuilderSystem.SignatureOf(mesh);
                if (sig == null) continue;
                var file = FileOf(sig);
                Read(file);
                if (inFile[file].Contains(sig)) continue; // each mesh once
                bySig[sig] = DataOf(mesh);
                inFile[file].Add(sig);
                if (!adding.TryGetValue(file, out var l)) adding[file] = l = new List<string>();
                l.Add(sig);
                n++;
            }
            foreach (var file in adding.Keys) Write(file);
            WriteMs += sw.Elapsed.TotalMilliseconds;
            Written += n;
            return n;
        }

        /// <summary>A file written whole beside it, then put in its place: a write cut short leaves the old file.</summary>
        static bool Write(string file)
        {
            var sigs = inFile[file];
            string tmp = file + ".tmp";
            try
            {
                using (var w = new BinaryWriter(File.Create(tmp)))
                {
                    w.Write(Magic);
                    w.Write(Format);
                    w.Write(BuilderSystem.GeometryVersionId);
                    w.Write(sigs.Count);
                    foreach (var sig in sigs)
                    {
                        w.Write(sig);
                        WriteData(w, bySig[sig]);
                    }
                    w.Write(Magic);
                }
                if (File.Exists(file)) File.Replace(tmp, file, null);
                else File.Move(tmp, file);
                return true;
            }
            catch (IOException)
            {
                try { File.Delete(tmp); } catch (IOException) { }
                return false;
            }
        }

        // ------------------------------------------------------------------ meshes

        internal static Data DataOf(Mesh m)
        {
            var d = new Data
            {
                name = m.name,
                indexFormat = m.indexFormat,
                positions = m.vertices,
                normals = m.normals,
                tangents = m.tangents,
                colors = m.colors32,
                uv = m.uv,
                uv2 = m.uv2,
                topologies = new MeshTopology[m.subMeshCount],
                indices = new int[m.subMeshCount][],
            };
            for (int s = 0; s < m.subMeshCount; s++)
            {
                d.topologies[s] = m.GetTopology(s);
                d.indices[s] = m.GetIndices(s); // an empty one stays, so the materials stay in their places
            }
            return d;
        }

        internal static Mesh Make(Data d)
        {
            var m = new Mesh { name = d.name, indexFormat = d.indexFormat };
            m.vertices = d.positions;
            if (d.normals.Length == d.positions.Length) m.normals = d.normals;
            if (d.tangents.Length == d.positions.Length) m.tangents = d.tangents;
            if (d.colors.Length == d.positions.Length) m.colors32 = d.colors;
            if (d.uv.Length == d.positions.Length) m.uv = d.uv;
            if (d.uv2.Length == d.positions.Length) m.uv2 = d.uv2;
            m.subMeshCount = d.indices.Length;
            for (int s = 0; s < d.indices.Length; s++) m.SetIndices(d.indices[s], d.topologies[s], s, false);
            m.RecalculateBounds();
            return m;
        }

        static void WriteData(BinaryWriter w, Data d)
        {
            w.Write(d.name ?? "");
            w.Write((int)d.indexFormat);
            w.Write(d.positions.Length);
            foreach (var v in d.positions) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
            w.Write(d.normals.Length);
            foreach (var v in d.normals) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
            w.Write(d.tangents.Length);
            foreach (var v in d.tangents) { w.Write(v.x); w.Write(v.y); w.Write(v.z); w.Write(v.w); }
            w.Write(d.colors.Length);
            foreach (var c in d.colors) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); }
            w.Write(d.uv.Length);
            foreach (var v in d.uv) { w.Write(v.x); w.Write(v.y); }
            w.Write(d.uv2.Length);
            foreach (var v in d.uv2) { w.Write(v.x); w.Write(v.y); }
            w.Write(d.indices.Length);
            for (int s = 0; s < d.indices.Length; s++)
            {
                w.Write((int)d.topologies[s]);
                w.Write(d.indices[s].Length);
                foreach (int i in d.indices[s]) w.Write(i);
            }
        }

        static Data ReadData(BinaryReader r)
        {
            var d = new Data { name = r.ReadString(), indexFormat = (IndexFormat)r.ReadInt32() };
            d.positions = new Vector3[Count(r)];
            for (int i = 0; i < d.positions.Length; i++) d.positions[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            d.normals = new Vector3[Count(r)];
            for (int i = 0; i < d.normals.Length; i++) d.normals[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            d.tangents = new Vector4[Count(r)];
            for (int i = 0; i < d.tangents.Length; i++) d.tangents[i] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            d.colors = new Color32[Count(r)];
            for (int i = 0; i < d.colors.Length; i++) d.colors[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
            d.uv = new Vector2[Count(r)];
            for (int i = 0; i < d.uv.Length; i++) d.uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            d.uv2 = new Vector2[Count(r)];
            for (int i = 0; i < d.uv2.Length; i++) d.uv2[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            int subs = Count(r);
            d.topologies = new MeshTopology[subs];
            d.indices = new int[subs][];
            for (int s = 0; s < subs; s++)
            {
                d.topologies[s] = (MeshTopology)r.ReadInt32();
                var ix = new int[Count(r)];
                for (int i = 0; i < ix.Length; i++)
                {
                    ix[i] = r.ReadInt32();
                    if (ix[i] < 0 || ix[i] >= d.positions.Length) throw new InvalidDataException();
                }
                d.indices[s] = ix;
            }
            return d;
        }

        static int Count(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > 50_000_000) throw new InvalidDataException();
            return n;
        }

        // ------------------------------------------------------------------ housekeeping

        /// <summary>A scene closed: the meshes made for it forgotten (what was read stays known).</summary>
        internal static void ForgetScene() => made.Clear();

        /// <summary>Everything read this session forgotten (the files stay).</summary>
        internal static void ForgetSession()
        {
            ForgetScene();
            bySig.Clear();
            read.Clear();
            inFile.Clear();
        }

        /// <summary>Whether a mesh of this signature is kept (read or written this session).</summary>
        internal static bool Holds(string sig) => sig != null && bySig.ContainsKey(sig);

        /// <summary>Meshes known in memory.</summary>
        internal static int InMemory => bySig.Count;

        /// <summary>Every file deleted.</summary>
        internal static void ClearAll()
        {
            ForgetSession();
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Restored = Missed = Written = 0;
            ReadMs = FindMs = WriteMs = 0;
        }

        /// <summary>How many files and bytes the cache holds.</summary>
        internal static (int files, long bytes) Size()
        {
            if (!Directory.Exists(Folder)) return (0, 0);
            var fs = new DirectoryInfo(Folder).GetFiles("*.bbpack");
            return (fs.Length, fs.Sum(f => f.Length));
        }
    }
}
