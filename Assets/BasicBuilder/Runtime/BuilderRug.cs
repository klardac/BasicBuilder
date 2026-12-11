using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A rug on the <see cref="BuilderFloor"/> it is placed under: it lies on the floor's top wherever it is moved, turned
    /// as the object is. The object's position is its middle. Its mesh is generated in the editor; bake it to keep the mesh.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Rug")]
    public sealed class BuilderRug : MonoBehaviour
    {
        [SerializeField, Min(0.1f), Tooltip("Size along the object's X (m).")]
        internal float width = 2f;

        [SerializeField, Min(0.1f), Tooltip("Size along the object's Z (m).")]
        internal float depth = 1.4f;

        [SerializeField, Range(0.002f, 0.05f), Tooltip("Thickness (m).")]
        internal float thickness = 0.012f;

        [SerializeField, Min(0f), Tooltip("Rounds the corners (m). Half the smaller side: round ends.")]
        internal float cornerRadius;

        [SerializeField, Min(0f), Tooltip("Width of a border round it (m), in its own material. 0: none.")]
        internal float border = 0.12f;

        [SerializeField, Tooltip("The rug. Empty = the pipeline's default material.")]
        internal Material material;

        [SerializeField, Tooltip("Its border. Empty = rug material.")]
        internal Material borderMaterial;

        [SerializeField, HideInInspector] internal string signature = "";

        /// <summary>The floor it lies on.</summary>
        public BuilderFloor Floor => transform.parent != null ? transform.parent.GetComponentInParent<BuilderFloor>(true) : null;
    }
}
