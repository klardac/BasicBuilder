using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Root of a building. Its levels (<see cref="BuildingLevel"/>) are direct children, stacked on top of each
    /// other; walls, floors and other parts live under a level and move with it when a level below changes height.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Building")]
    public sealed class Building : MonoBehaviour
    {
        // what tells its backups apart from those of another building of the same name (set at its first backup)
        [SerializeField, HideInInspector] internal string backupKey = "";
        [SerializeField, Min(0.5f), Tooltip("Floor-to-floor height of new levels (m).")]
        internal float defaultLevelHeight = 3f;

        [SerializeField, Min(0f), Tooltip("Slab thickness of new levels (m).")]
        internal float defaultSlabThickness = 0.2f;

        [SerializeField, Tooltip("Materials for the whole building: a part uses them wherever it has none of its own.")]
        internal BuildingTheme theme;

        [SerializeField, Min(0f), Tooltip("A foundation skirt round the ground floor's outside, this far down below its floor (m), for uneven ground. 0: none.")]
        internal float foundationDepth;

        [SerializeField, Tooltip("The foundation skirt's material. Empty: the ground floor's outer wall material.")]
        internal Material foundationMaterial;

        [SerializeField, Tooltip("The level new parts are drawn on.")]
        internal BuildingLevel activeLevel;

        public BuildingTheme Theme => theme;
        public float DefaultLevelHeight => defaultLevelHeight;
        public float DefaultSlabThickness => defaultSlabThickness;

        /// <summary>The level new parts are drawn on (the ground floor, or the lowest level, when none is set).</summary>
        public BuildingLevel ActiveLevel
        {
            get
            {
                if (activeLevel != null && activeLevel.transform.parent == transform) return activeLevel;
                var levels = GetLevels();
                foreach (var l in levels) if (l.Index == 0) return l;
                return levels.Count > 0 ? levels[0] : null;
            }
        }

        /// <summary>The levels, from the lowest basement to the top floor.</summary>
        public List<BuildingLevel> GetLevels()
        {
            var list = new List<BuildingLevel>();
            foreach (Transform c in transform)
                if (c.TryGetComponent(out BuildingLevel l)) list.Add(l);
            list.Sort((a, b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
            return list;
        }

        /// <summary>The level whose storey contains this height (building space), or null.</summary>
        public BuildingLevel LevelAtHeight(float y)
        {
            BuildingLevel best = null;
            foreach (var l in GetLevels())
                if (y >= l.Elevation - 1e-4f) best = l;
            return best;
        }
    }
}
