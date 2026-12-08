using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Bake: walls, floors and columns keep their current mesh (and collider) as plain objects; their Basic Builder
    /// settings and the opening settings are removed, so they never change again. Window and door models stay.
    /// The bake itself is one undo step.
    /// </summary>
    internal static class BakeOps
    {
        public static void BakeWithConfirm(GameObject[] roots)
        {
            var parts = Collect(roots);
            if (parts.Count == 0)
            {
                EditorUtility.DisplayDialog("Bake", "The selection has no Basic Builder walls, floors or columns.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Bake",
                    $"Bake {parts.Count} part(s)? Their meshes stay as they are now and can no longer be edited with Basic Builder " +
                    "(Undo right after baking still brings the settings back).", "Bake", "Cancel")) return;
            Bake(roots);
        }

        static List<Component> Collect(GameObject[] roots)
        {
            var parts = new List<Component>();
            foreach (var r in roots.Where(r => r != null))
            {
                parts.AddRange(r.GetComponentsInChildren<BuilderWall>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderFloor>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderColumn>(true));
            }
            return parts.Distinct().ToList();
        }

        /// <summary>Bakes every wall, floor and column under the roots. Returns how many were baked.</summary>
        public static int Bake(GameObject[] roots)
        {
            var parts = Collect(roots);
            if (parts.Count == 0) return 0;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Bake");
            foreach (var p in parts)
            {
                if (p is BuilderWall w)
                {
                    BuilderSystem.Refresh(w, true);
                    foreach (var o in w.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.Wall == w) Undo.DestroyObjectImmediate(o);
                }
                else if (p is BuilderFloor f) BuilderSystem.Refresh(f, true);
                else if (p is BuilderColumn c) BuilderSystem.Refresh(c, true);
                var mf = p.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    // a new mesh object: the baked mesh is never mistaken for a builder mesh again
                    var copy = Object.Instantiate(mf.sharedMesh);
                    copy.name = mf.sharedMesh.name.Replace("Builder ", "Baked ");
                    Undo.RecordObject(mf, "Bake");
                    mf.sharedMesh = copy;
                    var mc = p.GetComponent<MeshCollider>();
                    if (mc != null)
                    {
                        Undo.RecordObject(mc, "Bake");
                        mc.sharedMesh = copy;
                    }
                }
                Undo.DestroyObjectImmediate(p);
            }
            Undo.CollapseUndoOperations(group);
            return parts.Count;
        }
    }
}
