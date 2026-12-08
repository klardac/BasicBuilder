using System;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>A corner of a wall path or floor outline, in the object's local X / Z plane.</summary>
    [Serializable]
    public struct PlanPoint
    {
        [Tooltip("Position in the object's local space: x = X, y = Z.")]
        public Vector2 position;

        [Min(0f), Tooltip("Corner bevel radius (m). 0 = sharp corner.")]
        public float radius;

        [Min(1), Tooltip("Segments of the rounded corner. 1 = straight chamfer.")]
        public int segments;

        public PlanPoint(Vector2 position, float radius = 0f, int segments = 8)
        {
            this.position = position;
            this.radius = radius;
            this.segments = segments;
        }

        public PlanPoint(float x, float z, float radius = 0f, int segments = 8) : this(new Vector2(x, z), radius, segments) { }
    }
}
