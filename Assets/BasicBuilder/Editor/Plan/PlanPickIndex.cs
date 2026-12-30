using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M9.4c: the 3.0 buildings filed by where they are (a <see cref="SpatialGrid{T}"/> of 50 m cells over their renderers' and
    /// array cells' bounds), so a pick walks only the cells its ray crosses, nearest first. A building is filed again when it is
    /// built, shown as a proxy, moved, re-parented or taken away; everything after an Undo or Redo and a scene opened or closed.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanPickIndex
    {
        internal const float Cell = 50f;
        static readonly SpatialGrid<BuildingData> grid = new SpatialGrid<BuildingData>(Cell);
        static readonly HashSet<BuildingData> dirty = new HashSet<BuildingData>();
        static bool all = true;

        static PlanPickIndex()
        {
            ObjectChangeEvents.changesPublished += Changed;
            Undo.undoRedoPerformed += Rebuild;
            EditorSceneManager.sceneOpened += (s, m) => Rebuild();
            EditorSceneManager.sceneClosed += s => Rebuild();
            EditorSceneManager.newSceneCreated += (s, a, m) => Rebuild();
        }

        /// <summary>Every building filed again before the next pick.</summary>
        internal static void Rebuild() { all = true; dirty.Clear(); grid.Clear(); } // M9.8: holding no building that went

        /// <summary>The building filed again (where it is now, or taken out) before the next pick.</summary>
        internal static void Dirty(BuildingData d) { if (d is null) Rebuild(); else if (!all) dirty.Add(d); }

        static void Changed(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
                switch (stream.GetEventType(i))
                {
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var p); Mark(p.instanceId); break;
                    case ObjectChangeKind.ChangeGameObjectParent:
                        stream.GetChangeGameObjectParentEvent(i, out var r); Mark(r.instanceId); break;
                    case ObjectChangeKind.ChangeGameObjectStructure:
                        stream.GetChangeGameObjectStructureEvent(i, out var s); Mark(s.instanceId); break;
                    case ObjectChangeKind.ChangeGameObjectStructureHierarchy:
                        stream.GetChangeGameObjectStructureHierarchyEvent(i, out var h); Mark(h.instanceId); break;
                    case ObjectChangeKind.CreateGameObjectHierarchy:
                        stream.GetCreateGameObjectHierarchyEvent(i, out var c); Mark(c.instanceId); break;
                    case ObjectChangeKind.DestroyGameObjectHierarchy:
                    case ObjectChangeKind.ChangeScene:
                        Rebuild(); break;
                }
        }

        // a changed object: the buildings at or under it (a parent moved moves them)
        static void Mark(int id)
        {
            var o = EditorUtility.InstanceIDToObject(id);
            var go = o as GameObject ?? (o is Component k ? k.gameObject : null);
            if (go == null || all) return; // all are filed again anyway
            if (go.TryGetComponent(out BuildingData own)) { dirty.Add(own); return; }
            foreach (var d in go.GetComponentsInChildren<BuildingData>(true)) dirty.Add(d); // allocates; edits only, not picks
        }

        static void Refresh()
        {
            if (all)
            {
                all = false;
                dirty.Clear();
                grid.Clear();
                foreach (var d in PlanMeshes.Buildings) File(d);
                return;
            }
            if (dirty.Count == 0) return;
            foreach (var d in dirty) File(d);
            dirty.Clear();
        }

        static void File(BuildingData d)
        {
            if (d == null || !PlanMeshes.Tracked(d) || !d.TryGetComponent(out MeshRenderer r)) { grid.Unregister(d); return; }
            var b = r.bounds;
            foreach (var u in PlanMeshes.CellsOf(d)) if (u.renderer != null) b.Encapsulate(u.renderer.bounds);
            grid.Register(d, b);
        }

        /// <summary>The buildings a ray may meet, the cells it crosses nearest first (see <see cref="SpatialGrid{T}.WalkRay"/>).</summary>
        internal static void Walk<V>(Ray ray, ref V visitor) where V : struct, IRayVisitor<BuildingData>
        {
            Refresh();
            grid.WalkRay(ray, ref visitor);
        }

        /// <summary>How many buildings are filed (for tests).</summary>
        internal static int Count { get { Refresh(); return grid.Count; } }

        /// <summary>The bounds the building is filed with (for tests).</summary>
        internal static bool Filed(BuildingData d, out Bounds b) { Refresh(); return grid.TryGetBounds(d, out b); }
    }
}
