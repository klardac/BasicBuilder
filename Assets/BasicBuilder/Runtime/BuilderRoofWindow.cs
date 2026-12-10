using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A window in a <see cref="BuilderRoof"/> it is placed under: a hole in the roof with a frame and glass, lying on the
    /// slope. Move it anywhere over the roof and it settles on the slope there. Its mesh is generated in the editor; bake
    /// it to keep the mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Roof Window")]
    public sealed class BuilderRoofWindow : MonoBehaviour
    {
        [SerializeField, Min(0.2f), Tooltip("Width of the hole, along the eaves (m).")]
        internal float width = 0.8f;

        [SerializeField, Min(0.2f), Tooltip("Height of the hole, up the slope (m).")]
        internal float height = 1.2f;

        [SerializeField, Min(0.06f), Tooltip("Width of the frame (m): 5 cm of it lie on the roof around the hole.")]
        internal float frameWidth = 0.1f;

        [SerializeField, Tooltip("Frame. Empty = the pipeline's default material.")]
        internal Material frameMaterial;

        [SerializeField, Tooltip("Glass. Empty = frame material.")]
        internal Material glassMaterial;

        [SerializeField, HideInInspector] internal string signature = "";

        /// <summary>The roof this window is in.</summary>
        public BuilderRoof Roof => transform.parent != null ? transform.parent.GetComponentInParent<BuilderRoof>(true) : null;
    }
}
