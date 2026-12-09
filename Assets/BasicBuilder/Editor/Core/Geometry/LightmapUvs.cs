using System;
using System.Collections.Generic;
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
            try
            {
                UnwrapParam.SetDefaults(out var settings);
                settings.hardAngle = 88f;
                Unwrapping.GenerateSecondaryUVSet(mesh, settings);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Basic Builder] Lightmap UVs could not be generated for " + mesh.name + ": " + e.Message);
            }
        }
    }
}
