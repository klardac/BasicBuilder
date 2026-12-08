using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// One storey of a <see cref="Building"/>. Its transform sits at the finished floor level (top of the slab);
    /// the slab reaches <see cref="SlabThickness"/> below it, and the next level starts <see cref="Height"/> above it.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Building Level")]
    public sealed class BuildingLevel : MonoBehaviour
    {
        [SerializeField, Tooltip("0 = ground floor, 1, 2 ... upper floors, -1, -2 ... basements.")]
        internal int index;

        [SerializeField, Min(0.5f), Tooltip("Floor-to-floor height (m): from this level's floor to the next level's floor.")]
        internal float height = 3f;

        [SerializeField, Min(0f), Tooltip("Thickness of this level's floor slab (m), below its floor level.")]
        internal float slabThickness = 0.2f;

        [SerializeField, Tooltip("Stack this level on the levels below (or under the levels above, for basements).")]
        internal bool autoElevation = true;

        [SerializeField, Tooltip("Floor level above the building's origin (m). Set automatically while Auto Elevation is on.")]
        internal float elevation;

        public int Index => index;
        public float Height => height;
        public float SlabThickness => slabThickness;
        public bool AutoElevation => autoElevation;

        /// <summary>Finished floor level, relative to the building (m).</summary>
        public float Elevation => elevation;

        /// <summary>The building this level belongs to.</summary>
        public Building Building => transform.parent != null ? transform.parent.GetComponent<Building>() : null;

        /// <summary>Default name of a level with this index.</summary>
        public static string DefaultName(int index) =>
            index == 0 ? "Ground Floor" : index > 0 ? "Level " + index : "Basement " + (-index);
    }
}
