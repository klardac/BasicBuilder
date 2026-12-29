using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Lightmap UVs (UV2) for the built meshes. Unwrapping is the slowest step of a rebuild, so while a handle or a
    /// field is being dragged it waits, and the meshes are unwrapped once the mouse is let go (and before a bake or an
    /// export).
    /// </summary>
    [InitializeOnLoad]
    internal static class LightmapUvs
    {
        static readonly HashSet<Mesh> pending = new HashSet<Mesh>();

        static LightmapUvs()
        {
            EditorApplication.update += () => { if (pending.Count > 0 && GUIUtility.hotControl == 0) Finish(); };
        }

        /// <summary>Unwraps now, or after the drag when something is being dragged.</summary>
        public static void Generate(Mesh mesh)
        {
            if (mesh == null) return;
            if (GUIUtility.hotControl != 0) { pending.Add(mesh); return; }
            pending.Remove(mesh);
            Unwrap(mesh);
        }

        /// <summary>Whether the mesh still waits for its lightmap UVs.</summary>
        public static bool Waiting(Mesh mesh) => pending.Contains(mesh);

        /// <summary>Unwraps every mesh that waits.</summary>
        public static void Finish()
        {
            var list = new List<Mesh>(pending);
            pending.Clear();
            foreach (var m in list) if (m != null) Unwrap(m);
        }

        static void Unwrap(Mesh mesh)
        {
            try { UnwrapCached(mesh); }
            catch (Exception e)
            {
                Debug.LogWarning("[Basic Builder] Lightmap UVs could not be generated for " + mesh.name + ": " + e.Message);
            }
        }

        // ------------------------------------------------------------------ M9.4b: the Library's cache of lightmap UVs

        /// <summary>Raise when the unwrap (its settings or how they are used) changes: older cache entries are then never read.</summary>
        const int CacheVersion = 1;
        // shortcut: no eviction; one file per distinct mesh (its vertex count x 8 bytes). Delete the folder to clear it.
        internal static string CacheFolder = Path.Combine("Library", "BasicBuilder", "Uv2Cache");
        /// <summary>Cache reads that found the mesh's lightmap UVs, and unwraps done (for the benchmarks).</summary>
        internal static int Hits, Unwraps;

        /// <summary>
        /// The mesh unwrapped (Unity's defaults, hard angle 88°), from the Library's cache when the same geometry was unwrapped
        /// before. The unwrap may weld or split vertices, so the cache keeps the whole result: positions, normals, tangents,
        /// UV0, the lightmap UVs, colours and every submesh's triangles. The key: the mesh before it (positions, normals, UV0,
        /// triangles), the settings, the Unity version and <see cref="CacheVersion"/>.
        /// </summary>
        internal static void UnwrapCached(Mesh mesh)
        {
            UnwrapParam.SetDefaults(out var settings);
            settings.hardAngle = 88f;
            string path = Path.Combine(CacheFolder, Key(mesh, settings) + ".uv2");
            if (File.Exists(path) && Read(mesh, path)) { Hits++; return; }
            Unwrapping.GenerateSecondaryUVSet(mesh, settings);
            Unwraps++;
            Directory.CreateDirectory(CacheFolder);
            Write(mesh, path);
        }

        static void Put<T>(BinaryWriter w, T[] a) where T : struct
        {
            w.Write(a == null ? 0 : a.Length);
            if (a != null && a.Length > 0) w.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(a)));
        }

        static T[] Get<T>(BinaryReader r) where T : struct
        {
            int n = r.ReadInt32();
            var a = new T[n];
            if (n > 0)
            {
                var bytes = r.ReadBytes(n * Marshal.SizeOf<T>());
                if (bytes.Length != n * Marshal.SizeOf<T>()) throw new EndOfStreamException();
                MemoryMarshal.Cast<byte, T>(bytes).CopyTo(a);
            }
            return a;
        }

        static void Write(Mesh m, string path)
        {
            using var w = new BinaryWriter(File.Create(path));
            w.Write(CacheVersion);
            Put(w, m.vertices); Put(w, m.normals); Put(w, m.tangents); Put(w, m.uv); Put(w, m.uv2); Put(w, m.colors32);
            w.Write(m.subMeshCount);
            for (int i = 0; i < m.subMeshCount; i++) Put(w, m.GetTriangles(i));
        }

        // the cached result into the mesh; false (the mesh as it was) when the file is not a whole one
        static bool Read(Mesh m, string path)
        {
            try
            {
                using var r = new BinaryReader(File.OpenRead(path));
                if (r.ReadInt32() != CacheVersion) return false;
                var v = Get<Vector3>(r); var n = Get<Vector3>(r); var t = Get<Vector4>(r); var uv = Get<Vector2>(r); var uv2 = Get<Vector2>(r); var c = Get<Color32>(r);
                int subs = r.ReadInt32();
                var tris = new int[subs][];
                for (int i = 0; i < subs; i++) tris[i] = Get<int>(r);
                if (uv2.Length != v.Length || n.Length != v.Length) return false;
                m.Clear();
                m.indexFormat = v.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m.vertices = v; m.normals = n;
                if (t.Length == v.Length) m.tangents = t;
                if (uv.Length == v.Length) m.uv = uv;
                m.uv2 = uv2;
                if (c.Length == v.Length) m.colors32 = c;
                m.subMeshCount = subs;
                for (int i = 0; i < subs; i++) m.SetTriangles(tris[i], i, false);
                m.RecalculateBounds();
                return true;
            }
            catch (Exception) { return false; }
        }

        static string Key(Mesh mesh, UnwrapParam s)
        {
            var h = new Hash128();
            h.Append(mesh.vertices);
            h.Append(mesh.normals);
            h.Append(mesh.uv);
            for (int i = 0; i < mesh.subMeshCount; i++) { h.Append(i); h.Append(mesh.GetTriangles(i)); }
            h.Append(s.angleError); h.Append(s.areaError); h.Append(s.hardAngle); h.Append(s.packMargin);
            h.Append(Application.unityVersion);
            h.Append(CacheVersion);
            return h.ToString();
        }
    }
}
