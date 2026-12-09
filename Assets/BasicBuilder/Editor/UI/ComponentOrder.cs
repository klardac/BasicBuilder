using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Keeps Basic Builder's components (Wall, Opening, Column...) at the top of the inspector, right under the
    /// Transform, above the Mesh Filter and Mesh Renderer they drive. Done for the selection, so old scenes tidy up too.</summary>
    [InitializeOnLoad]
    internal static class ComponentOrder
    {
        static ComponentOrder()
        {
            // the inspector draws the GameObject's header whenever it shows one, with or without a selection event
            UnityEditor.Editor.finishedDefaultHeaderGUI += e =>
            {
                if (e.target is GameObject go && NeedsTidy(go)) Queue(go);
            };
            Selection.selectionChanged += () => { foreach (var go in Selection.gameObjects) if (go && NeedsTidy(go)) Queue(go); };
            ObjectFactory.componentWasAdded += c => { if (IsOurs(c)) Queue(c.gameObject); };
        }

        static readonly HashSet<GameObject> pending = new HashSet<GameObject>();

        // after the inspector has finished drawing: reordering in the middle of it would pull its editors away
        static void Queue(GameObject go)
        {
            if (pending.Add(go)) EditorApplication.delayCall += () => { pending.Remove(go); Tidy(go); };
        }

        static bool NeedsTidy(GameObject go)
        {
            var all = go.GetComponents<Component>();
            bool seenOther = false;
            for (int i = 1; i < all.Length; i++)
            {
                if (IsOurs(all[i])) { if (seenOther) return !EditorUtility.IsPersistent(go) && !PrefabUtility.IsPartOfPrefabInstance(go); }
                else seenOther = true;
            }
            return false;
        }

        static bool IsOurs(Component c) => c != null && c.GetType().Assembly == typeof(BuilderWall).Assembly;

        /// <summary>Moves our components under the Transform, keeping their own order. Prefab instances are left alone:
        /// Unity does not let their components be reordered.</summary>
        internal static void Tidy(GameObject go)
        {
            if (go == null || EditorUtility.IsPersistent(go) || PrefabUtility.IsPartOfPrefabInstance(go)) return;
            var ours = go.GetComponents<Component>().Where(IsOurs).ToList();
            for (int i = 0; i < ours.Count; i++)
            {
                // index 0 is the Transform
                int guard = 64;
                while (go.GetComponents<Component>().ToList().IndexOf(ours[i]) > i + 1 && guard-- > 0)
                    if (!ComponentUtility.MoveComponentUp(ours[i])) break;
            }
        }
    }
}
