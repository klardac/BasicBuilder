using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// In the editor, draws the insides of the selected buildings only (Settings > Draw Insides Of Selected Buildings Only):
    /// the parts an exterior-only bake leaves out (see <see cref="InteriorOps"/>) of every other building are not drawn, so a
    /// scene of many buildings draws quicker. Only their drawing stops (Renderer.forceRenderingOff, which is not saved): their
    /// colliders stay, their meshes are built as before, and play mode and builds draw everything. forceRenderingOff is not
    /// per camera: in edit mode the Game view and camera previews leave them out too. A renderer already switched off this
    /// way by someone else is left as it is.
    /// </summary>
    [InitializeOnLoad]
    internal static class InteriorView
    {
        // each building's inside renderers and whether they are drawn now
        static readonly Dictionary<Building, (Renderer[] renderers, bool drawn)> insides = new Dictionary<Building, (Renderer[], bool)>();
        // the buildings whose parts were rebuilt since: their insides are found again
        static readonly HashSet<Building> touched = new HashSet<Building>();
        static bool everything = true;
        static bool queued;

        static InteriorView()
        {
            Selection.selectionChanged += Queue;
            BuilderSettings.Changed += Everything;
            EditorSceneManager.sceneOpened += (_, __) => Everything();
            EditorSceneManager.newSceneCreated += (_, __, ___) => Everything();
            PrefabStage.prefabStageOpened += _ => Everything();
            PrefabStage.prefabStageClosing += _ => Everything();
            // what is switched off here is not known after a domain reload: everything is drawn again before it
            AssemblyReloadEvents.beforeAssemblyReload += DrawAll;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) DrawAll();
                else if (s == PlayModeStateChange.EnteredEditMode) Everything();
            };
            Queue();
        }

        /// <summary>A part was rebuilt: its building's insides are found again.</summary>
        internal static void Touched(Component part)
        {
            var b = part != null ? part.GetComponentInParent<Building>(true) : null;
            if (b == null) return;
            touched.Add(b);
            Queue();
        }

        static void Everything()
        {
            everything = true;
            Queue();
        }

        static void Queue()
        {
            if (queued) return;
            queued = true;
            EditorApplication.delayCall += Apply;
        }

        static void Draw(Renderer[] renderers, bool on)
        {
            foreach (var r in renderers) if (r != null) r.forceRenderingOff = !on;
        }

        /// <summary>Every inside drawn again, and nothing kept (found again when it is next needed).</summary>
        static void DrawAll()
        {
            foreach (var kv in insides) Draw(kv.Value.renderers, true);
            insides.Clear();
            touched.Clear();
            everything = true;
        }

        static void Apply()
        {
            queued = false;
            if (!BuilderSettings.instance.selectedInsidesOnly || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (insides.Count > 0) DrawAll();
                return;
            }
            var open = new HashSet<Building>();
            foreach (var t in Selection.transforms)
            {
                var b = t != null ? t.GetComponentInParent<Building>(true) : null;
                if (b != null) open.Add(b);
            }
            if (everything)
            {
                DrawAll();
                everything = false;
                foreach (var b in StageUtility.GetCurrentStageHandle().FindComponentsOfType<Building>()) touched.Add(b);
            }
            // a building no longer selected is looked at again: it may have changed while it was
            foreach (var kv in insides) if (kv.Value.drawn && !open.Contains(kv.Key)) touched.Add(kv.Key);
            foreach (var b in touched)
            {
                if (insides.TryGetValue(b, out var had))
                {
                    Draw(had.renderers, true);
                    insides.Remove(b);
                }
                if (b == null) continue;
                var parts = BuilderSystem.PartsUnder(new[] { b.gameObject });
                // a renderer someone else switched off stays theirs
                var renderers = InteriorOps.Interior(parts).Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<Renderer>(true))
                    .Where(r => !r.forceRenderingOff).Distinct().ToArray();
                insides[b] = (renderers, true);
            }
            touched.Clear();
            foreach (var b in insides.Keys.ToList())
            {
                if (b == null) { insides.Remove(b); continue; }
                var (renderers, drawn) = insides[b];
                bool draw = open.Contains(b);
                if (draw == drawn) continue;
                Draw(renderers, draw);
                insides[b] = (renderers, draw);
            }
        }
    }
}
