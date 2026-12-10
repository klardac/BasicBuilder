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
        /// <summary>Slopes meeting at ridges, with gable ends (an outline with square corners: a rectangle, L, T...).</summary>
        Gable = 2,
        /// <summary>Slopes on every side (an outline with square corners: a rectangle, L, T...).</summary>
        Hip = 3,
    }

    /// <summary>
    /// A roof over an outline of corners: the outer face of the walls it covers. The object's origin is on their top; inside
    /// a slope's underside starts at their inner top edge and outside the eaves hang over. Sloped roofs need an outline with
    /// square corners (other outlines get a flat roof). It can follow a closed wall. Its mesh is generated in the editor; bake it to keep the mesh.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Roof")]
    public sealed class BuilderRoof : MonoBehaviour
    {
        [SerializeField, Tooltip("Follow this closed wall: the roof takes its outline, top and thickness, and stays on it when it changes. Empty: the roof keeps its own corners.")]
        internal BuilderWall wall;

        [SerializeField, Tooltip("The roof's corners in plan (x, z), when it follows no wall. Sloped roofs need square corners. Edit them with the Scene view handles.")] internal List<PlanPoint> points = new List<PlanPoint>();

        [SerializeField, Tooltip("Flat (any outline), shed (one slope), gable (two slopes and gable walls) or hip (slopes on every side).")] internal RoofType type = RoofType.Gable;

        [SerializeField, Range(5f, 70f), Tooltip("Slope of the roof (degrees).")]
        internal float pitch = 30f;

        [SerializeField, Min(0f), Tooltip("How far the eaves hang over the outline (m).")]
        internal float overhang = 0.3f;

        [SerializeField, Min(0.02f), Tooltip("Thickness of the roof, square to its slope (m).")]
        internal float thickness = 0.15f;

        [SerializeField, Tooltip("Gable on a rectangle: run the ridge across the short side instead of along the long one. Shed: slope the other way.")]
        internal bool turn;

        [SerializeField, Tooltip("Fill the triangles under the roof's ends (gable walls).")]
        internal bool fillGables = true;

        [SerializeField, Min(0.02f), Tooltip("Thickness of the walls under the roof (m): the gable walls', and inside a sloped roof starts at the inner face of the walls.")]
        internal float gableThickness = 0.2f;

        [SerializeField, Tooltip("A flat ceiling on top of the walls, under the slopes.")]
        internal bool ceiling;

        [SerializeField, Tooltip("Gutters along the eaves of a sloped roof.")]
        internal bool gutters;

        [SerializeField, Tooltip("Pipes from the gutters down the walls to the building's base.")]
        internal bool downpipes = true;

        [SerializeField, Tooltip("Caps along the ridges and hips of a sloped roof.")]
        internal bool ridgeTiles;

        [SerializeField, Min(0f), Tooltip("Height of a wall round the edge of a flat roof (m). 0: none.")]
        internal float parapet;

        [SerializeField, Tooltip("Roof surface.")]
        internal Material roofMaterial;

        [SerializeField, Tooltip("Underside (soffit) and ceiling. Empty = roof material.")]
        internal Material undersideMaterial;

        [SerializeField, Tooltip("Eaves and verges (fascia, barge boards). Empty = roof material.")]
        internal Material edgeMaterial;

        [SerializeField, Tooltip("Gutters and downpipes. Empty = eaves material.")]
        internal Material gutterMaterial;

        [SerializeField, Tooltip("Gable walls and parapet. Empty = the project's wall material.")]
        internal Material gableMaterial;

        [SerializeField, Tooltip("Give the roof a collider.")] internal bool generateCollider = true;

        [SerializeField, HideInInspector] internal string signature = "";

        public IReadOnlyList<PlanPoint> Points => points;
        public RoofType Type => type;
        public BuilderWall Wall => wall;
    }
}
