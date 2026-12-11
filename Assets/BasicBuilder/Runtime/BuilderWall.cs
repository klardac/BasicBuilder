using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>Which face of the wall lies on the drawn line.</summary>
    public enum WallAlignment
    {
        /// <summary>The line runs through the middle of the wall.</summary>
        Center = 0,
        /// <summary>The front face (the right-hand side, walking along the line) is on the line.</summary>
        Front = 1,
        /// <summary>The back face (the left-hand side) is on the line.</summary>
        Back = 2,
    }

    /// <summary>A material on part of one face of a wall, from one distance along it to another, up to a height (metres).</summary>
    [System.Serializable]
    public struct MaterialZone
    {
        [Tooltip("On the back face (else the front).")] public bool back;
        [Min(0f)] public float from;
        [Min(0f)] public float to;
        [Min(0f), Tooltip("Up to this height above the wall's bottom (m). 0: the whole height.")] public float height;
        public Material material;
    }

    /// <summary>
    /// A wall drawn as a line of corners (open or closed). Its mesh is generated in the editor from clean quads,
    /// with the openings (<see cref="BuilderOpening"/> children) woven into the quad grid. Bake it to keep the
    /// mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Wall")]
    public sealed class BuilderWall : MonoBehaviour
    {
        [SerializeField, Tooltip("The wall's corners in plan (x, z), with an optional rounding radius each. Edit them with the Scene view handles.")] internal List<PlanPoint> points = new List<PlanPoint>();

        [SerializeField, Tooltip("Join the last corner to the first one (a room).")]
        internal bool closed;

        [SerializeField, Tooltip("Wall thickness (m)."), Min(0.01f)] internal float thickness = 0.2f;

        [SerializeField, Tooltip("Height from the level: up to the underside of the next level's slab.")]
        internal bool autoHeight = true;

        [SerializeField, Tooltip("Wall height (used when Height From Level is off)."), Min(0.05f)] internal float height = 2.8f;

        [SerializeField, Tooltip("Raises the wall's bottom above the object's origin (m).")]
        internal float baseOffset;

        [SerializeField, Tooltip("Where the drawn line runs: through the wall's middle, along its front face or along its back face.")] internal WallAlignment alignment = WallAlignment.Center;

        [SerializeField, Tooltip("Front face (right-hand side walking along the line).")]
        internal Material frontMaterial;

        [SerializeField, Tooltip("Back face. Empty = front material.")]
        internal Material backMaterial;

        [SerializeField, Tooltip("Top, bottom and end faces. Empty = front material.")]
        internal Material edgeMaterial;

        [SerializeField, Tooltip("Inner faces of the openings (reveals). Empty = front material.")]
        internal Material jambMaterial;

        [SerializeField, Tooltip("Lower part of the wall: tiles, panelling, a stone base. Empty: none.")]
        internal Material wainscotMaterial;

        [SerializeField, Min(0.05f), Tooltip("Height of the lower part (m).")]
        internal float wainscotHeight = 1f;

        [SerializeField, Tooltip("Which faces have the lower part.")]
        internal MouldingSides wainscotSides = MouldingSides.Both;

        [SerializeField, Tooltip("Join the wall's open ends to other walls they touch: mitred where two ends meet, cut at the other wall's face where an end meets its side.")]
        internal bool autoJoin = true;

        [SerializeField, Tooltip("Other materials on parts of a face (along the wall, in metres from its start): a room's paint, a tiled strip.")]
        internal System.Collections.Generic.List<MaterialZone> zones = new System.Collections.Generic.List<MaterialZone>();

        [SerializeField, Tooltip("Simple: the fewest boxes that fill the wall and leave its openings open. Mesh: a Mesh Collider of the exact mesh. None: no collider.")]
        internal PartCollider colliderType = (PartCollider)(-1); // -1: an older part, set from its old settings on its next build

        // replaced by colliderType; read once to carry an older part's choice over
        [SerializeField, HideInInspector, Tooltip("Replaced by Collider.")]
        internal bool generateCollider = true;

        // new parts (and Reset in the inspector)
        void Reset() => colliderType = PartCollider.Simple;

        [SerializeField, HideInInspector] internal string signature = "";
        // set by its room: stretches of the front (from, to along the wall) that face into another room and take the back's material
        [SerializeField, HideInInspector] internal List<Vector2> insideSpans = new List<Vector2>();

        public IReadOnlyList<PlanPoint> Points => points;
        public bool Closed => closed;
        public float Thickness => thickness;
        public WallAlignment Alignment => alignment;
    }
}
