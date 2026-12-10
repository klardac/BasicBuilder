using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A hole in its parent <see cref="BuilderFloor"/> (a shaft, a skylight, a stairwell drawn by hand). The object's
    /// position is the hole's middle; it is a rectangle (optionally with rounded corners) turned with the object.
    /// Stairs that arrive at a floor cut their own stairwell (see <see cref="BuilderFloor"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Floor Hole")]
    public sealed class BuilderFloorHole : MonoBehaviour
    {
        [SerializeField, Min(0.05f), Tooltip("Size along the object's X (m).")]
        internal float width = 1f;

        [SerializeField, Min(0.05f), Tooltip("Size along the object's Z (m).")]
        internal float depth = 1f;

        [SerializeField, Min(0f), Tooltip("Rounds the corners (m). Half the smaller side makes round ends; half of both a circle.")]
        internal float cornerRadius;

        [SerializeField, Tooltip("Segments of each rounded corner."), Min(1)] internal int cornerSegments = 8;

        /// <summary>The floor this hole cuts.</summary>
        public BuilderFloor Floor => transform.parent != null ? transform.parent.GetComponentInParent<BuilderFloor>(true) : null;
    }
}
