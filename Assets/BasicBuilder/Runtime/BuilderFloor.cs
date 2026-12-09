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
        [SerializeField, Tooltip("The floor's corners in plan (x, z), with an optional rounding radius each. Edit them with the Scene view handles.")] internal List<PlanPoint> points = new List<PlanPoint>();

        [SerializeField, Tooltip("Use the level's slab thickness.")]
        internal bool autoThickness = true;

        [SerializeField, Tooltip("Slab thickness (used when Thickness From Level is off)."), Min(0.01f)] internal float thickness = 0.2f;

        [SerializeField, Tooltip("Raises the floor's top above the object's origin (m).")]
        internal float topOffset;

        [SerializeField, Tooltip("Material of the floor's top. Empty = the default floor material in the settings.")] internal Material topMaterial;

        [SerializeField, Tooltip("Underside (ceiling of the level below). Empty = top material.")]
        internal Material bottomMaterial;

        [SerializeField, Tooltip("Slab edges. Empty = top material.")]
        internal Material edgeMaterial;

        [SerializeField, Tooltip("Stairs that arrive at this floor cut a stairwell into it, wide enough for the headroom.")]
        internal bool stairwells = true;

        [SerializeField, Min(1.5f), Tooltip("Clear height kept above the treads of stairs coming up through the floor (m).")]
        internal float headroom = 2.1f;

        [SerializeField, Min(0f), Tooltip("Gap between a stairwell's edge and the stairs (m).")]
        internal float stairwellMargin = 0.05f;

        [SerializeField, Tooltip("Simple: box strips across the floor, around its holes (sloped or round edges are followed within a few cm). Mesh: a Mesh Collider of the exact mesh. None: no collider.")]
        internal PartCollider colliderType = (PartCollider)(-1); // -1: an older part, set from its old settings on its next build

        // replaced by colliderType; read once to carry an older part's choice over
        [SerializeField, HideInInspector, Tooltip("Replaced by Collider.")]
        internal bool generateCollider = true;

        // new parts (and Reset in the inspector)
        void Reset() => colliderType = PartCollider.Simple;

        [SerializeField, HideInInspector] internal string signature = "";

        public IReadOnlyList<PlanPoint> Points => points;
    }
}
