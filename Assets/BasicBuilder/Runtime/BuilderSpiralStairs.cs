using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Spiral stairs: wedge steps around a central column, climbing the level's height in the given turn, with an
    /// optional handrail along the outside. The object's origin is the column's foot; the first step starts on +Z.
    /// Its mesh is generated in the editor; bake it to keep the mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Spiral Stairs")]
    public sealed class BuilderSpiralStairs : MonoBehaviour
    {
        [SerializeField, Min(0.02f), Tooltip("Radius of the central column (m).")]
        internal float columnRadius = 0.1f;

        [SerializeField, Min(0.4f), Tooltip("Outer radius of the steps (m).")]
        internal float radius = 1f;

        [SerializeField, Range(90f, 1080f), Tooltip("How far the stairs turn from bottom to top (degrees).")]
        internal float turn = 360f;

        [SerializeField, Tooltip("Turn clockwise seen from above.")]
        internal bool clockwise;

        [SerializeField, Tooltip("Rise from the level: up to the next level's floor.")]
        internal bool autoRise = true;

        [SerializeField, Tooltip("Height the stairs climb (used when Rise From Level is off)."), Min(0.05f)] internal float rise = 3f;

        [SerializeField, Min(0.05f), Tooltip("Preferred riser height (m); the number of steps follows from it.")]
        internal float targetRiser = 0.19f;

        [SerializeField, Min(0.01f), Tooltip("Thickness of each step (m).")]
        internal float stepThickness = 0.05f;

        [SerializeField, Tooltip("A pole through the middle.")]
        internal bool column = true;

        [SerializeField, Tooltip("A handrail with balusters along the outside.")]
        internal bool railing = true;

        [SerializeField, Tooltip("Height of the railing above the steps' front edges (m)."), Min(0.5f)] internal float railingHeight = 0.9f;

        [SerializeField, Tooltip("Material of the steps.")] internal Material stepMaterial;

        [SerializeField, Tooltip("Column. Empty = step material.")]
        internal Material columnMaterial;

        [SerializeField, Tooltip("Railing. Empty = column material.")]
        internal Material railingMaterial;

        [SerializeField, Tooltip("Give the stairs a collider.")] internal bool generateCollider = true;
        [SerializeField, Tooltip("Ramp: one smooth slope round the column (characters walk up it). Mesh: the exact steps. None: no collider.")]
        internal StairCollider colliderMode = (StairCollider)(-1); // -1: an older part, set from Give Collider on its next build
        void Reset() => colliderMode = StairCollider.Ramp;

        [SerializeField, HideInInspector] internal string signature = "";
    }
}
