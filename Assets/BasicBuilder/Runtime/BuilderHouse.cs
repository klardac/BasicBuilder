using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>The side of a house its front door is on (in the building's own axes).</summary>
    public enum HouseSide
    {
        [InspectorName("-Z")] MinusZ = 0,
        [InspectorName("+Z")] PlusZ = 1,
        [InspectorName("-X")] MinusX = 2,
        [InspectorName("+X")] PlusX = 3,
    }

    /// <summary>
    /// A finished house made of rooms (on the building): change a setting and it is built again, its outer walls inside its
    /// outline (any shape with square corners). The front decides where the door, the hall, the stairs and the larger windows go.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Building))]
    [AddComponentMenu("Basic Builder/House")]
    public sealed class BuilderHouse : MonoBehaviour
    {
        [SerializeField, Tooltip("The outside of the house in plan (the building's x, z), square corners only. Drag its corners in the Scene view. Empty: a rectangle of Width × Depth.")]
        internal List<Vector2> outline = new List<Vector2>();
        [SerializeField, Min(3f), Tooltip("Outside size along the building's X (m): the outline's width.")]
        internal float width = 10f;
        [SerializeField, Min(3f), Tooltip("Outside size along the building's Z (m): the outline's depth.")]
        internal float depth = 8f;
        [SerializeField, Range(1, 3), Tooltip("Storeys. With more than one, stairs go up from the living room.")]
        internal int floors = 2;
        [SerializeField, Min(0.05f), Tooltip("Thickness of every wall (m), inside and out.")]
        internal float thickness = 0.2f;
        [SerializeField, Tooltip("The side the front door is on: the living room, the stairs and the larger windows follow it.")]
        internal HouseSide front;
        // what the house looked like when it was built, to see whether it was changed by hand since
        [SerializeField, HideInInspector] internal string built = "";

        public float Width => width;
        public float Depth => depth;
        public int Floors => floors;
        public HouseSide Front => front;
        /// <summary>The outside of the house in plan (empty for a rectangle of Width × Depth).</summary>
        public IReadOnlyList<Vector2> Outline => outline;
    }
}
