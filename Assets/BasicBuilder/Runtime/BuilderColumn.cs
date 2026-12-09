using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>The cross-section of a column.</summary>
    public enum ColumnSection
    {
        /// <summary>A square or rectangular pillar (kolon), optionally with rounded corners.</summary>
        Rectangle = 0,
        /// <summary>A round column (sütun).</summary>
        Round = 1,
        /// <summary>A regular polygon (octagonal pillars and the like), a flat side facing each axis.</summary>
        Polygon = 2,
    }

    /// <summary>Which end of the column a ring keeps its distance to when the column's height changes.</summary>
    public enum RingAnchor
    {
        /// <summary>Part of the base: keeps its height above the bottom.</summary>
        Bottom = 0,
        /// <summary>Part of the capital: keeps its distance below the top.</summary>
        Top = 1,
    }

    /// <summary>
    /// A ring of a column's profile (a base or capital moulding). Rings anchored to the bottom form the base,
    /// rings anchored to the top form the capital, and the shaft stretches between them (9-slice), so the
    /// mouldings keep their size whatever the column's height and section.
    /// </summary>
    [Serializable]
    public struct ColumnRing
    {
        [Tooltip("Bottom: the ring stays at its height above the base (a base ring). Top: it stays at its distance below the top (a capital ring), so base and capital keep their size when the column grows.")] public RingAnchor anchor;

        [Min(0f), Tooltip("Height above the bottom (base rings) or distance below the top (capital rings), m.")]
        public float height;

        [Tooltip("How far the ring stands out from the shaft's surface (m). Negative = cut in.")]
        public float offset;

        [Min(0f), Tooltip("Rounds the profile at this ring (m). Two neighbouring rings rounded by half their distance make a half-round moulding (torus).")]
        public float radius;

        [Min(1), Tooltip("Segments of the rounding. 1 = straight chamfer.")]
        public int segments;

        public ColumnRing(RingAnchor anchor, float height, float offset, float radius = 0f, int segments = 6)
        {
            this.anchor = anchor;
            this.height = height;
            this.offset = offset;
            this.radius = radius;
            this.segments = segments;
        }
    }

    /// <summary>
    /// A column: a square / rectangular pillar (kolon) or a round column (sütun), with a base and a capital made of
    /// profile rings. The object's origin is the middle of the column's bottom. Its mesh is generated in the editor;
    /// bake it to keep the mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Column")]
    public sealed class BuilderColumn : MonoBehaviour
    {
        [SerializeField, Tooltip("The shaft's cross-section: square or rectangular, round, or a polygon.")] internal ColumnSection section = ColumnSection.Rectangle;

        [SerializeField, Min(0.02f), Tooltip("Width along X (the diameter of round and polygon columns), m.")]
        internal float width = 0.4f;

        [SerializeField, Min(0.02f), Tooltip("Depth along Z (rectangular columns), m.")]
        internal float depth = 0.4f;

        [SerializeField, Min(0f), Tooltip("Rounds the corners of a rectangular column (m). Half the width makes round ends.")]
        internal float cornerRadius;

        [SerializeField, Min(1), Tooltip("Segments of each rounded corner. 1 = straight chamfer.")]
        internal int cornerSegments = 4;

        [SerializeField, Min(3), Tooltip("Segments around a round column, or the sides of a polygon.")]
        internal int sides = 24;

        [SerializeField, Tooltip("Height from the level: up to the underside of the next level's slab.")]
        internal bool autoHeight = true;

        [SerializeField, Tooltip("Height of the column (used when Height From Level is off)."), Min(0.05f)] internal float height = 2.8f;

        [SerializeField, Tooltip("How much thinner the shaft gets towards the top (m, on each side). The capital follows it.")]
        internal float taper;

        [SerializeField, Tooltip("The shaft's gentle swelling (entasis), m. Needs more than one shaft segment.")]
        internal float entasis;

        [SerializeField, Min(1), Tooltip("Horizontal bands of the shaft.")]
        internal int shaftSegments = 1;

        [SerializeField, Tooltip("Base and capital rings (see Ring Anchor).")]
        internal List<ColumnRing> rings = new List<ColumnRing>();

        [SerializeField, Tooltip("Shaft.")]
        internal Material material;

        [SerializeField, Tooltip("Base and capital mouldings. Empty = shaft material.")]
        internal Material trimMaterial;

        [SerializeField, Tooltip("Top and bottom faces. Empty = moulding material.")]
        internal Material capMaterial;

        [SerializeField, Tooltip("Close the bottom face (hidden when the column stands on a floor).")]
        internal bool capBottom = true;

        [SerializeField, Tooltip("Simple: a capsule for a round or polygon column, a box for a square one (the shaft; wider rings are left out). Mesh: a Mesh Collider of the exact mesh. None: no collider.")]
        internal PartCollider colliderType = (PartCollider)(-1); // -1: an older part, set from its old settings on its next build

        // replaced by colliderType; read once to carry an older part's choice over
        [SerializeField, HideInInspector, Tooltip("Replaced by Collider.")]
        internal bool generateCollider = true;

        // new parts (and Reset in the inspector)
        void Reset() => colliderType = PartCollider.Simple;

        [SerializeField, HideInInspector] internal string signature = "";

        public ColumnSection Section => section;
        public IReadOnlyList<ColumnRing> Rings => rings;
    }
}
