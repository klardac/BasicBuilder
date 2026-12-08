using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Lets <see cref="BuilderOpening"/> children cut a mesh that is not a Basic Builder wall (an imported model, a
    /// ProBuilder or hand-made wall). The original mesh is kept here; the object shows a cut copy while openings are
    /// under it and the original again when they are gone. The mesh must be closed and readable (Read/Write on).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter))]
    [AddComponentMenu("Basic Builder/Cut Target (imported mesh)")]
    public sealed class BuilderCutTarget : MonoBehaviour
    {
        [SerializeField, Tooltip("The mesh before any cut.")]
        internal Mesh original;

        [SerializeField, HideInInspector] internal string signature = "";

        public Mesh Original => original;
    }
}
