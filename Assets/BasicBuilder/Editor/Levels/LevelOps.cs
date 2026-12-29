using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Which levels the Scene view shows.</summary>
    internal enum LevelVisibility
    {
        All = 0,
        ActiveOnly = 1,
        ActiveAndBelow = 2,
    }

    /// <summary>Creating, stacking, removing and showing building levels. Every change can be undone.</summary>
    internal static class LevelOps
    {
        public static Building CreateBuilding(string name, Vector3 position, Transform parent = null)
        {
            var s = BuilderSettings.instance;
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Building");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            var b = go.AddComponent<Building>();
            b.defaultLevelHeight = Mathf.Max(0.5f, s.levelHeight);
            b.defaultSlabThickness = Mathf.Max(0f, s.slabThickness);
            var ground = NewLevel(b, 0, b.defaultLevelHeight, b.defaultSlabThickness);
            b.activeLevel = ground;
            Restack(b);
            return b;
        }

        /// <summary>Adds a level on top of the building, or a basement under it.</summary>
        public static BuildingLevel AddLevel(Building b, bool above)
        {
            var levels = b.GetLevels();
            int index;
            float height = b.defaultLevelHeight;
            if (levels.Count == 0) index = 0;
            else if (above)
            {
                var top = levels[levels.Count - 1];
                index = top.index + 1;
                height = top.height;
            }
            else index = levels[0].index - 1;
            var l = NewLevel(b, index, height, b.defaultSlabThickness);
            Restack(b);
            return l;
        }

        /// <summary>
        /// A copy of the level, with everything on it, right above it (the levels above move up one). One undo step.
        /// Move it elsewhere with <see cref="MoveLevel"/>.
        /// </summary>
        public static BuildingLevel DuplicateLevel(BuildingLevel l)
        {
            var b = l.GetComponentInParent<Building>();
            if (b == null) return null;
            Undo.IncrementCurrentGroup();
            foreach (var other in b.GetLevels())
                if (other.index > l.index) SetIndex(other, other.index + 1);
            var go = Object.Instantiate(l.gameObject, l.transform.parent);
            Undo.RegisterCreatedObjectUndo(go, "Duplicate Level");
            var copy = go.GetComponent<BuildingLevel>();
            copy.index = l.index + 1;
            go.name = l.name == BuildingLevel.DefaultName(l.index) ? BuildingLevel.DefaultName(copy.index) : l.name + " Copy";
            SortSiblings(b);
            Restack(b);
            Undo.SetCurrentGroupName("Duplicate Level");
            BuilderSystem.MarkDirty(b);
            return copy;
        }

        /// <summary>
        /// Repeats the levels from <paramref name="first"/> to <paramref name="last"/> (one level or a run of them) <paramref name="times"/>
        /// times right above them, with everything on them; the levels above move up. When the run is the building's top, only the
        /// new top keeps the roofs. One undo step, one rebuild. Returns the copies, lowest first.
        /// </summary>
        public static List<BuildingLevel> RepeatLevels(BuildingLevel first, BuildingLevel last, int times)
        {
            var copies = new List<BuildingLevel>();
            var b = first != null ? first.GetComponentInParent<Building>() : null;
            if (b == null || last == null || last.GetComponentInParent<Building>() != b || times < 1) return copies;
            if (last.index < first.index) (first, last) = (last, first);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var levels = b.GetLevels();
            var run = levels.Where(l => l.index >= first.index && l.index <= last.index).OrderBy(l => l.index).ToList();
            bool top = levels.Max(l => l.index) == last.index;
            int k = run.Count;
            foreach (var other in levels)
                if (other.index > last.index) SetIndex(other, other.index + k * times);
            for (int t = 1; t <= times; t++)
                foreach (var l in run)
                {
                    var go = Object.Instantiate(l.gameObject, l.transform.parent);
                    Undo.RegisterCreatedObjectUndo(go, "Repeat Levels");
                    var copy = go.GetComponent<BuildingLevel>();
                    copy.index = l.index + k * t;
                    go.name = l.name == BuildingLevel.DefaultName(l.index) ? BuildingLevel.DefaultName(copy.index) : l.name;
                    copies.Add(copy);
                }
            // a roof belongs on the top only: the run and the copies under the last one lose theirs
            if (top)
                foreach (var l in run.Concat(copies.Take(k * (times - 1))))
                {
                    foreach (var r in l.GetComponentsInChildren<BuilderRoom>(true))
                        if (r.roof) { Undo.RecordObject(r, "Repeat Levels"); r.roof = false; }
                    foreach (var roof in l.GetComponentsInChildren<BuilderRoof>(true))
                        if (roof != null && roof.GetComponentInParent<BuilderRoom>() == null) Undo.DestroyObjectImmediate(roof.gameObject);
                }
            SortSiblings(b);
            Restack(b);
            Undo.SetCurrentGroupName("Repeat Levels");
            Undo.CollapseUndoOperations(group);
            BuilderSystem.MarkDirty(b);
            return copies;
        }

        /// <summary>Swaps the level with the one above (+1) or below (-1), with everything on them.</summary>
        public static void MoveLevel(BuildingLevel l, int direction)
        {
            var b = l.GetComponentInParent<Building>();
            if (b == null) return;
            var levels = b.GetLevels();
            int i = levels.IndexOf(l), j = i + (direction > 0 ? 1 : -1);
            if (i < 0 || j < 0 || j >= levels.Count) return;
            var other = levels[j];
            int a = l.index, c = other.index;
            SetIndex(l, c);
            SetIndex(other, a);
            SortSiblings(b);
            Restack(b);
            BuilderSystem.MarkDirty(b);
        }

        /// <summary>A new index; a default name follows it.</summary>
        static void SetIndex(BuildingLevel l, int index)
        {
            Undo.RecordObject(l, "Reorder Levels");
            Undo.RecordObject(l.gameObject, "Reorder Levels");
            if (l.name == BuildingLevel.DefaultName(l.index)) l.name = BuildingLevel.DefaultName(index);
            l.index = index;
        }

        static BuildingLevel NewLevel(Building b, int index, float height, float slab)
        {
            var go = new GameObject(BuildingLevel.DefaultName(index));
            Undo.RegisterCreatedObjectUndo(go, "Add Level");
            go.transform.SetParent(b.transform, false);
            var l = go.AddComponent<BuildingLevel>();
            l.index = index;
            l.height = Mathf.Max(0.5f, height);
            l.slabThickness = Mathf.Max(0f, slab);
            SortSiblings(b);
            return l;
        }

        /// <summary>Removes a level and everything on it, then closes the gap.</summary>
        public static void RemoveLevel(BuildingLevel l)
        {
            var b = l.Building;
            HistoryOps.Record("Remove Level " + l.name, new[] { l.gameObject }, true);
            Undo.DestroyObjectImmediate(l.gameObject);
            if (b == null) return;
            Reindex(b);
            Restack(b);
        }

        /// <summary>Gives the levels consecutive indices (basements stay negative), keeping their order.</summary>
        internal static void Reindex(Building b)
        {
            var levels = b.GetLevels();
            int basements = levels.Count(l => l.index < 0);
            for (int i = 0; i < levels.Count; i++)
            {
                int ni = i - basements;
                var l = levels[i];
                if (l.index == ni) continue;
                Undo.RecordObject(l, "Reindex Levels");
                bool defaultName = l.gameObject.name == BuildingLevel.DefaultName(l.index);
                l.index = ni;
                if (defaultName)
                {
                    Undo.RecordObject(l.gameObject, "Reindex Levels");
                    l.gameObject.name = BuildingLevel.DefaultName(ni);
                }
            }
            SortSiblings(b);
        }

        /// <summary>
        /// Computes every level's elevation (auto levels stack on the ground floor; basements hang under it)
        /// and moves the level objects there, carrying everything on them.
        /// </summary>
        public static void Restack(Building b)
        {
            if (b == null) return;
            var levels = b.GetLevels();
            var elev = ComputeElevations(levels);
            for (int i = 0; i < levels.Count; i++)
            {
                var l = levels[i];
                var t = l.transform;
                var want = new Vector3(0f, elev[i], 0f);
                if (!Mathf.Approximately(l.elevation, elev[i]))
                {
                    Undo.RecordObject(l, "Stack Levels");
                    l.elevation = elev[i];
                }
                if (t.localPosition != want || t.localRotation != Quaternion.identity || t.localScale != Vector3.one)
                {
                    Undo.RecordObject(t, "Stack Levels");
                    t.localPosition = want;
                    t.localRotation = Quaternion.identity;
                    t.localScale = Vector3.one;
                }
            }
            SceneView.RepaintAll();
        }

        /// <summary>Elevations of <paramref name="levels"/> (sorted bottom to top), without changing anything.</summary>
        internal static float[] ComputeElevations(IReadOnlyList<BuildingLevel> levels)
        {
            int count = levels.Count;
            var elev = new float[count];
            int g = 0;
            while (g < count && levels[g].index < 0) g++;
            for (int i = g; i < count; i++)
            {
                if (!levels[i].autoElevation) elev[i] = levels[i].elevation;
                else elev[i] = i == g ? 0f : elev[i - 1] + levels[i - 1].height;
            }
            for (int i = g - 1; i >= 0; i--)
            {
                if (!levels[i].autoElevation) elev[i] = levels[i].elevation;
                else elev[i] = (i + 1 < count ? elev[i + 1] : 0f) - levels[i].height;
            }
            return elev;
        }

        /// <summary>Room height of a level: up to the underside of the next level's slab.</summary>
        public static float ClearHeight(BuildingLevel l)
        {
            var b = l.Building;
            if (b == null) return l.height;
            var levels = b.GetLevels();
            int i = levels.IndexOf(l);
            float slabAbove = i >= 0 && i + 1 < levels.Count ? levels[i + 1].slabThickness : 0f;
            return Mathf.Max(0.1f, l.height - slabAbove);
        }

        static void SortSiblings(Building b)
        {
            // levels first, bottom to top; other children keep their order after them
            var levels = b.GetLevels();
            for (int i = 0; i < levels.Count; i++)
                if (levels[i].transform.GetSiblingIndex() != i)
                    Undo.SetSiblingIndex(levels[i].transform, i, "Sort Levels");
        }

        public static void SetActive(Building b, BuildingLevel l)
        {
            if (b == null || l == null || b.activeLevel == l) return;
            Undo.RecordObject(b, "Set Active Level");
            b.activeLevel = l;
            ApplyVisibility(b, GetVisibility(b));
            SceneView.RepaintAll();
        }

        // ------------------------------------------------------------------ visibility (Scene view only)

        static string VisibilityKey(Building b) => "BasicBuilder.LevelVisibility." + Ids.Of(b);

        public static LevelVisibility GetVisibility(Building b) => (LevelVisibility)SessionState.GetInt(VisibilityKey(b), 0);

        /// <summary>Hides levels in the Scene view only (like the hierarchy's eye icon; the game is not affected).</summary>
        public static void ApplyVisibility(Building b, LevelVisibility mode)
        {
            if (b == null) return;
            SessionState.SetInt(VisibilityKey(b), (int)mode);
            var svm = SceneVisibilityManager.instance;
            var active = b.ActiveLevel;
            foreach (var l in b.GetLevels())
            {
                bool show = mode == LevelVisibility.All || active == null || l == active
                    || mode == LevelVisibility.ActiveAndBelow && l.index <= active.index;
                if (show) svm.Show(l.gameObject, true);
                else svm.Hide(l.gameObject, true);
            }
        }

        // per level, in the Scene view only: hidden, locked (not pickable), ghost (hidden, drawn as an outline)

        public static bool IsHidden(BuildingLevel l) => SceneVisibilityManager.instance.IsHidden(l.gameObject, true);

        public static void SetHidden(BuildingLevel l, bool hidden)
        {
            if (hidden) SceneVisibilityManager.instance.Hide(l.gameObject, true);
            else SceneVisibilityManager.instance.Show(l.gameObject, true);
            if (!hidden) SetGhost(l, false);
        }

        public static bool IsLocked(BuildingLevel l) => SceneVisibilityManager.instance.IsPickingDisabled(l.gameObject, true);

        public static void SetLocked(BuildingLevel l, bool locked)
        {
            if (locked) SceneVisibilityManager.instance.DisablePicking(l.gameObject, true);
            else SceneVisibilityManager.instance.EnablePicking(l.gameObject, true);
        }

        static string GhostKey(BuildingLevel l) => "BasicBuilder.Ghost." + Ids.Of(l);

        public static bool IsGhost(BuildingLevel l) => SessionState.GetBool(GhostKey(l), false);

        public static void SetGhost(BuildingLevel l, bool ghost)
        {
            SessionState.SetBool(GhostKey(l), ghost);
            LevelGhosts.Stale();
            if (ghost) SceneVisibilityManager.instance.Hide(l.gameObject, true);
            SceneView.RepaintAll();
        }

        // ------------------------------------------------------------------ selection helpers

        /// <summary>The building of the selection, else the only building in the open scenes.</summary>
        public static Building FindBuilding()
        {
            var t = Selection.activeTransform;
            if (t != null)
            {
                var b = t.GetComponentInParent<Building>();
                if (b != null) return b;
            }
            // M7.6b: a 3.0 building is worked on: not the scene's only 2.x one
            if (BuilderContext.ActiveBackend == BackendKind.Plan || t != null && t.GetComponentInParent<BuildingData>(true) != null) return null;
            var all = Object.FindObjectsByType<Building>(FindObjectsSortMode.None);
            return all.Length == 1 ? all[0] : null;
        }

        /// <summary>The building whose level grid / labels to draw: only while it or something on it is selected.</summary>
        public static Building SelectedBuilding()
        {
            var t = Selection.activeTransform;
            return t != null ? t.GetComponentInParent<Building>() : null;
        }

        /// <summary>
        /// Moves objects onto a level. Objects already on a level of the building keep their height above
        /// their floor; other objects keep their world position.
        /// </summary>
        public static int MoveToLevel(IEnumerable<Transform> objects, BuildingLevel level)
        {
            int moved = 0;
            foreach (var t in objects)
            {
                if (t == null || t == level.transform || t.GetComponent<Building>() != null || t.GetComponent<BuildingLevel>() != null) continue;
                if (level.transform.IsChildOf(t)) continue;
                var from = t.parent != null ? t.parent.GetComponentInParent<BuildingLevel>() : null;
                float above = from != null ? t.position.y - from.transform.position.y : 0f;
                Undo.SetTransformParent(t, level.transform, "Move To Level");
                if (from != null && from != level)
                {
                    Undo.RecordObject(t, "Move To Level");
                    var p = t.position;
                    p.y = level.transform.position.y + above;
                    t.position = p;
                }
                moved++;
            }
            return moved;
        }
    }
}
