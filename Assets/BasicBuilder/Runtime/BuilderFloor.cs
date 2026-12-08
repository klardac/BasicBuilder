using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A floor slab from a closed outline of corners. Its top is at the object's origin, the slab hangs below.
    /// The mesh is generated in the editor; bake it to keep the mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Floor")]
    public sealed class BuilderFloor : MonoBehaviour
    {
        [SerializeField] internal List<PlanPoint> points = new List<PlanPoint>();

        [SerializeField, Tooltip("Use the level's slab thickness.")]
        internal bool autoThickness = true;

        [SerializeField, Min(0.01f)] internal float thickness = 0.2f;

        [SerializeField, Tooltip("Raises the floor's top above the object's origin (m).")]
        internal float topOffset;

        [SerializeField] internal Material topMaterial;

        [SerializeField, Tooltip("Underside (ceiling of the level below). Empty = top material.")]
        internal Material bottomMaterial;

        [SerializeField, Tooltip("Slab edges. Empty = top material.")]
        internal Material edgeMaterial;

        [SerializeField] internal bool generateCollider = true;

        [SerializeField, HideInInspector] internal string signature = "";

        public IReadOnlyList<PlanPoint> Points => points;
    }
}
