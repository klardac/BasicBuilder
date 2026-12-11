using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A rectangular room: its walls, floor and (if you like) roof are its children and follow it. Its origin is the middle of
    /// its floor. Move it with the blue square, size it with the cubes. Where it meets an older room (one moved or made before
    /// it) parallel to it, its walls stop at that room's wall and the two share it; whatever of it lies inside the other room is
    /// cut away (its openings there are kept hidden and come back when the room moves out). Rooms with a roof that touch share
    /// one roof.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Room")]
    public sealed class BuilderRoom : MonoBehaviour
    {
        [SerializeField, Min(0.3f), Tooltip("Inside width (m): between the walls' inner faces, along the room's X.")]
        internal float width = 4f;
        [SerializeField, Min(0.3f), Tooltip("Inside depth (m): between the walls' inner faces, along the room's Z.")]
        internal float depth = 3f;
        [SerializeField, Min(0.02f), Tooltip("Thickness of the room's walls (m).")]
        internal float thickness = 0.2f;
        [SerializeField, Tooltip("A roof over the room. Rooms with a roof that touch share one.")]
        internal bool roof;
        // which room gives way: the one with the higher number (moved or made last)
        [SerializeField, HideInInspector] internal int order;
        // openings in a part of the walls cut away, kept to come back
        [SerializeField, HideInInspector] internal List<BuilderOpening> hidden = new List<BuilderOpening>();

        public float Width => width;
        public float Depth => depth;
        public float Thickness => thickness;
        public bool Roof => roof;
    }
}
