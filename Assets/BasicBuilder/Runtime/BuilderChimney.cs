using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A chimney on a <see cref="BuilderRoof"/> it is placed under. It stands on the slope and always rises over the ridge.
    /// Move it anywhere over the roof, turn it as you like. Its mesh is generated in the editor; bake it to keep the mesh
    /// and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Chimney")]
    public sealed class BuilderChimney : MonoBehaviour
    {
        [SerializeField, Min(0.1f), Tooltip("Size along the object's X (m).")]
        internal float width = 0.8f;

        [SerializeField, Min(0.1f), Tooltip("Size along the object's Z (m).")]
        internal float depth = 0.6f;

        [SerializeField, Min(0f), Tooltip("How far its top rises over the roof's ridge (m).")]
        internal float overRidge = 0.6f;

        [SerializeField, Min(0f), Tooltip("How far it reaches down under the roof (m), to a fireplace for example. 0: it ends in the roof.")]
        internal float down;

        [SerializeField, Range(0, 4), Tooltip("Chimney pots on its top.")]
        internal int pots = 2;

        [SerializeField, Tooltip("Stack. Empty = the project's wall material.")]
        internal Material material;

        [SerializeField, Tooltip("Cap and pots. Empty = stack material.")]
        internal Material capMaterial;

        [SerializeField, Tooltip("Give the chimney a collider.")] internal bool generateCollider = true;

        [SerializeField, HideInInspector] internal string signature = "";

        /// <summary>The roof this chimney stands on.</summary>
        public BuilderRoof Roof => transform.parent != null ? transform.parent.GetComponentInParent<BuilderRoof>(true) : null;
    }
}
