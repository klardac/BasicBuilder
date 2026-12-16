using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Compact Building Storage (Settings > Large Scenes, off by default): the parts' meshes are kept in the Library
    /// (<see cref="MeshCache"/>), not in the scene file. While a scene is saved its parts' meshes are left out (only those
    /// the Library holds by their signature), and put back at once after. When it is opened, the first refresh takes them
    /// from the Library, or builds them again. A player build builds or takes them for its own copy of each scene; play mode,
    /// bakes and prefab exports work on the open scene, which has them. Switching it off: the next save keeps them again.
    /// A scene saved for the first time keeps its meshes (its objects have no lasting ids yet).
    /// </summary>
    [InitializeOnLoad]
    internal sealed class CompactStorage : IProcessSceneWithReport
    {
        static readonly List<(MeshFilter mf, MeshCollider mc, Mesh mesh)> left = new List<(MeshFilter, MeshCollider, Mesh)>();

        static CompactStorage()
        {
            EditorSceneManager.sceneSaving += Saving;
            EditorSceneManager.sceneSaved += _ => PutBack();
        }

        /// <summary>Meshes left out of the last save.</summary>
        internal static int LeftOut;

        static void Saving(Scene scene, string path)
        {
            if (!BuilderSettings.instance.compactStorage) return;
            // whichever saving hook comes first: nothing an undo left waiting is saved as it was
            BuilderSystem.Settle();
            PutBack();
            // every part's mesh in the Library first; then only what it holds is left out
            MeshCache.WriteScene(scene);
            foreach (var part in BuilderSystem.PartsUnder(scene.GetRootGameObjects()))
            {
                var mf = part != null ? part.GetComponent<MeshFilter>() : null;
                var mesh = mf != null ? mf.sharedMesh : null;
                var sig = BuilderSystem.SignatureOf(mesh);
                if (sig == null || !MeshCache.Holds(sig)) continue;
                var mc = part.GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh != mesh) mc = null;
                left.Add((mf, mc, mesh));
                mf.sharedMesh = null;
                if (mc != null) mc.sharedMesh = null;
            }
            LeftOut = left.Count;
        }

        /// <summary>What was left out of the save put back (nothing changes in the open scene).</summary>
        static void PutBack()
        {
            foreach (var (mf, mc, mesh) in left)
            {
                if (mf != null && mf.sharedMesh == null) mf.sharedMesh = mesh;
                if (mc != null && mc.sharedMesh == null) mc.sharedMesh = mesh;
            }
            left.Clear();
        }

        public int callbackOrder => 0;

        /// <summary>A scene as a player build takes it (from its file): its parts without a mesh get it (from the Library, or built).</summary>
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return; // play mode: the open scene has its meshes
            Fill(scene);
        }

        /// <summary>The scene's parts that have no mesh get one; returns how many.</summary>
        internal static int Fill(Scene scene)
        {
            var parts = BuilderSystem.PartsUnder(scene.GetRootGameObjects())
                .Where(p => p != null && p.GetComponent<MeshFilter>() is MeshFilter mf && mf.sharedMesh == null).ToList();
            if (parts.Count > 0) BuilderSystem.Refresh(parts, false);
            return parts.Count;
        }
    }
}
