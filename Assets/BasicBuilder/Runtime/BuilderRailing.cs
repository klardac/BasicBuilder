using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>What fills a railing between its posts.</summary>
    public enum RailingInfill
    {
        /// <summary>Vertical balusters (spindles).</summary>
        Balusters = 0,
        /// <summary>A solid panel (glass, wood, metal sheet).</summary>
        Panel = 1,
        /// <summary>Horizontal bars.</summary>
        Bars = 2,
        /// <summary>Posts and rails only.</summary>
        None = 3,
    }

    /// <summary>Cross-section of rails, posts and balusters.</summary>
    public enum RailingShape
    {
        Square = 0,
        Round = 1,
    }

    /// <summary>Which side of the stairs a railing follows (walking up).</summary>
    public enum RailingSide
    {
        Right = 0,
        Left = 1,
    }

    /// <summary>What tops a railing's posts.</summary>
    public enum PostCap
    {
        /// <summary>The posts end under the handrail.</summary>
        None = 0,
        /// <summary>They rise through it, with a flat cap.</summary>
        Flat = 1,
        Pyramid = 2,
        Ball = 3,
    }

    /// <summary>
    /// A railing (korkuluk): a handrail on posts with balusters, a panel or bars between them. It runs along a line
    /// of corners drawn on the level (balconies, galleries) or follows a side of a <see cref="BuilderStairs"/>, up
    /// its flights and around its landings. Its mesh is generated in the editor; bake it to keep the mesh and drop
    /// the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Railing")]
    public sealed class BuilderRailing : MonoBehaviour
    {
        [SerializeField, Tooltip("Corners in the object's local X / Z plane (when it does not follow stairs).")]
        internal List<PlanPoint> points = new List<PlanPoint>();

        [SerializeField, Tooltip("Join the last corner to the first one.")]
        internal bool closed;

        [SerializeField, Tooltip("Follow these stairs instead of the corners. The railing must be a child of the stairs (or share their space).")]
        internal BuilderStairs stairs;

        [SerializeField, Tooltip("Following stairs: which side of them, seen walking up.")] internal RailingSide side = RailingSide.Right;

        [SerializeField, Min(0f), Tooltip("Distance from the stairs' edge to the railing's centre line (m).")]
        internal float inset = 0.05f;

        [SerializeField, Min(0.3f), Tooltip("Height of the handrail's top above the floor or the stairs' nosings (m).")]
        internal float height = 1.0f;

        [SerializeField, Tooltip("Handrail cross-section: square or round.")] internal RailingShape railShape = RailingShape.Square;

        [SerializeField, Min(0.01f), Tooltip("Handrail width (diameter of a round rail), m.")]
        internal float railWidth = 0.06f;

        [SerializeField, Min(0.01f), Tooltip("Handrail height (square rails), m.")]
        internal float railHeight = 0.05f;

        [SerializeField, Tooltip("A rail low down, that the infill stands on.")]
        internal bool bottomRail = true;

        [SerializeField, Min(0f), Tooltip("Height of the bottom rail's top above the floor (m).")]
        internal float bottomRailHeight = 0.1f;

        [SerializeField, Min(0.01f), Tooltip("Post width (m).")]
        internal float postSize = 0.08f;

        [SerializeField, Tooltip("What tops the posts: nothing (they end under the handrail), or a flat cap, pyramid or ball over it.")]
        internal PostCap postCap = PostCap.None;

        [SerializeField, Tooltip("Balusters turned on a lathe instead of straight ones (about 200 triangles each).")]
        internal bool turnedBalusters;

        [SerializeField, Min(0.3f), Tooltip("Longest run between two posts (m). Posts also stand on every sharp corner.")]
        internal float postSpacing = 1.5f;

        [SerializeField, Tooltip("Between the posts: balusters (never a gap wider than Max Gap), a panel, horizontal bars, or nothing.")] internal RailingInfill infill = RailingInfill.Balusters;

        [SerializeField, Tooltip("Cross-section of the balusters or bars: square or round.")] internal RailingShape balusterShape = RailingShape.Square;

        [SerializeField, Min(0.005f), Tooltip("Baluster width (diameter of round ones), m.")]
        internal float balusterSize = 0.025f;

        [SerializeField, Min(0.03f), Tooltip("Largest gap between balusters (m). 0.11 m keeps a child's head from passing through.")]
        internal float balusterGap = 0.11f;

        [SerializeField, Min(0.005f), Tooltip("Panel thickness (m).")]
        internal float panelThickness = 0.02f;

        [SerializeField, Min(1), Tooltip("Horizontal bars between the rails.")]
        internal int barCount = 4;

        [SerializeField, Tooltip("Rails.")]
        internal Material railMaterial;

        [SerializeField, Tooltip("Posts. Empty = rail material.")]
        internal Material postMaterial;

        [SerializeField, Tooltip("Balusters, panel or bars. Empty = post material.")]
        internal Material infillMaterial;

        [SerializeField, Tooltip("Simple: a box along every straight run of the railing, as high as its rail. Mesh: a Mesh Collider of the exact mesh. None: no collider.")]
        internal PartCollider colliderType = (PartCollider)(-1); // -1: an older part, set from its old settings on its next build

        // replaced by colliderType; read once to carry an older part's choice over
        [SerializeField, HideInInspector, Tooltip("Replaced by Collider.")]
        internal bool generateCollider = true;

        // new parts (and Reset in the inspector)
        void Reset() => colliderType = PartCollider.Simple;

        [SerializeField, HideInInspector] internal string signature = "";

        public IReadOnlyList<PlanPoint> Points => points;
        public BuilderStairs Stairs => stairs;
    }
}
