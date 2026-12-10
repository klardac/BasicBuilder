using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    public enum RoofType
    {
        /// <summary>A flat slab (any outline).</summary>
        Flat = 0,
        /// <summary>One slope (mono-pitch), rectangular outline.</summary>
        Shed = 1,
        /// <summary>Two slopes meeting at a ridge, with gable ends (rectangular outline).</summary>
        Gable = 2,
        /// <summary>Slopes on every side (rectangular outline).</summary>
        Hip = 3,
    }

    /// <summary>
    /// A roof over an outline of corners: the outer face of the walls it covers. The object's origin is on their top; inside
    /// a slope's underside starts at their inner top edge and outside the eaves hang over. Sloped roofs need a rectangular outline
    /// (other outlines get a flat roof). Its mesh is generated in the editor; bake it to keep the mesh.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Roof")]
    public sealed class BuilderRoof : MonoBehaviour
    {
        [SerializeField, Tooltip("The roof's corners in plan (x, z). Sloped roofs keep a rectangle. Edit them with the Scene view handles.")] internal List<PlanPoint> points = new List<PlanPoint>();

        [SerializeField, Tooltip("Flat (any outline), shed (one slope), gable (two slopes and gable walls) or hip (slopes on every side).")] internal RoofType type = RoofType.Gable;

        [SerializeField, Range(5f, 70f), Tooltip("Slope of the roof (degrees).")]
        internal float pitch = 30f;

        [SerializeField, Min(0f), Tooltip("How far the eaves hang over the outline (m).")]
        internal float overhang = 0.3f;

        [SerializeField, Min(0.02f), Tooltip("Thickness of the roof, square to its slope (m).")]
        internal float thickness = 0.15f;

        [SerializeField, Tooltip("Gable / hip: run the ridge across the short side instead of along the long one. Shed: slope the other way.")]
        internal bool turn;

        [SerializeField, Tooltip("Fill the triangles under the roof's ends (gable walls).")]
        internal bool fillGables = true;

        [SerializeField, Min(0.02f), Tooltip("Thickness of the walls under the roof (m): the gable walls', and inside a sloped roof starts at the inner face of the walls.")]
        internal float gableThickness = 0.2f;

        [SerializeField, Tooltip("Roof surface.")]
        internal Material roofMaterial;

        [SerializeField, Tooltip("Underside (soffit). Empty = roof material.")]
        internal Material undersideMaterial;

        [SerializeField, Tooltip("Eaves and verges (fascia, barge boards). Empty = roof material.")]
        internal Material edgeMaterial;

        [SerializeField, Tooltip("Gable walls. Empty = the project's wall material.")]
        internal Material gableMaterial;

        [SerializeField, Tooltip("Give the roof a collider.")] internal bool generateCollider = true;

        [SerializeField, HideInInspector] internal string signature = "";

        public IReadOnlyList<PlanPoint> Points => points;
        public RoofType Type => type;
    }
}
