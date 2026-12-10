using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>Which end of the wall a moulding's height is measured from.</summary>
    public enum MouldingAnchor
    {
        /// <summary>Above the wall's bottom (skirtings, chair rails).</summary>
        Bottom = 0,
        /// <summary>Below the wall's top (cornices).</summary>
        Top = 1,
    }

    public enum MouldingSides
    {
        Front = 0,
        Back = 1,
        Both = 2,
    }

    /// <summary>A point of a moulding's profile: x out from the wall, y up from its base (m).</summary>
    [Serializable]
    public struct MouldingPoint
    {
        [Tooltip("A point of the profile: x out from the wall's face, y up (m).")] public Vector2 position;
        [Tooltip("Rounds the profile at this point (m).")] [Min(0f)] public float radius;
        [Tooltip("Segments of the rounding.")] [Min(1)] public int segments;

        public MouldingPoint(float x, float y, float radius = 0f, int segments = 4)
        {
            position = new Vector2(x, y);
            this.radius = radius;
            this.segments = segments;
        }
    }

    /// <summary>
    /// A profile (skirting, chair rail, cornice, string course) swept along the faces of its parent
    /// <see cref="BuilderWall"/>: mitred at sharp corners, bent around rounded ones, broken where an opening crosses it.
    /// The object stays on the wall's origin. Its mesh is generated in the editor; bake it to keep the mesh.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Moulding")]
    public sealed class BuilderMoulding : MonoBehaviour
    {
        [SerializeField, Tooltip("Bottom: Height is measured up from the wall's bottom (skirtings, chair rails). Top: down from its top (cornices).")] internal MouldingAnchor anchor = MouldingAnchor.Bottom;

        [SerializeField, Tooltip("Height of the profile's base above the wall's bottom (or below its top), m.")]
        internal float height;

        [SerializeField, Tooltip("Which face of the wall the moulding runs along: front, back or both.")] internal MouldingSides sides = MouldingSides.Front;

        [SerializeField, Tooltip("Break the moulding where an opening (with its trim) crosses it.")]
        internal bool stopAtOpenings = true;

        [SerializeField, Tooltip("The profile: x out from the wall, y up. It is closed against the wall.")]
        internal List<MouldingPoint> profile = new List<MouldingPoint>();

        [SerializeField, Tooltip("Material of the moulding. Empty = the wall's edge material.")] internal Material material;

        [SerializeField, Tooltip("Give the moulding a collider.")] internal bool generateCollider;

        [SerializeField, HideInInspector] internal string signature = "";

        /// <summary>The wall this moulding runs along.</summary>
        public BuilderWall Wall => transform.parent != null ? transform.parent.GetComponentInParent<BuilderWall>(true) : null;
    }
}
