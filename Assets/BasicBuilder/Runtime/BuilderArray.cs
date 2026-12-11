using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>How an array lays out its copies.</summary>
    public enum ArrayMode
    {
        /// <summary>In a line: a number of copies, a spacing apart.</summary>
        Line = 0,
        /// <summary>Spread evenly from the original to an end point.</summary>
        Fit = 1,
        /// <summary>Along a line of corners of its own.</summary>
        Path = 2,
        /// <summary>In rows and columns.</summary>
        Grid = 3,
        /// <summary>A window or door: as many as asked (or as fit) across its straight stretch of wall, inside margins at its ends.</summary>
        FillWall = 4,
    }

    /// <summary>An axis of the original's parent.</summary>
    public enum ArrayAxis { X = 0, Y = 1, Z = 2 }

    /// <summary>
    /// Copies of this object, laid out in a line, between two ends, along a path or in a grid, next to it (under its parent).
    /// They follow it: change the original or the settings and they are laid out again. A window or a door is copied along
    /// its wall (round its corners onto the next wall); copies that do not fit are left out. Apply frees the copies.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Array")]
    public sealed class BuilderArray : MonoBehaviour
    {
        [SerializeField, Tooltip("Line: a number of copies a spacing apart. Fit: spread from the original to an end. Path: along corners of its own. Grid: rows and columns.")]
        internal ArrayMode mode = ArrayMode.Line;
        [SerializeField, Min(1), Tooltip("How many, the original included (Grid: along the first axis).")] internal int count = 4;
        [SerializeField, Min(1), Tooltip("Grid: how many along the second axis.")] internal int countB = 2;
        [SerializeField, Tooltip("Distance between copies (m): pivot to pivot, or the gap between them.")] internal float spacing = 2f;
        [SerializeField, Tooltip("Grid: distance along the second axis (m).")] internal float spacingB = 2f;
        [SerializeField, Tooltip("The spacing is the gap between the copies (their size is added), not pivot to pivot.")] internal bool gap;
        [SerializeField, Tooltip("Direction of the line (the parent's axis). A window or door goes along its wall.")] internal ArrayAxis axis = ArrayAxis.X;
        [SerializeField, Tooltip("Grid: the second direction. A window or door: Y stacks them up its wall.")] internal ArrayAxis axisB = ArrayAxis.Z;
        [SerializeField, Tooltip("Fit: where the last copy goes, from the original (the parent's axes, m).")] internal Vector3 end = new Vector3(6f, 0f, 0f);
        [SerializeField, Tooltip("Fit: spread this many (else as many as the spacing allows, evened out).")] internal bool fitByCount = true;
        [SerializeField, Tooltip("Path: its corners after the original, from it (the parent's axes, m). Drag them in the Scene view.")]
        internal List<Vector3> path = new List<Vector3> { new Vector3(4f, 0f, 0f), new Vector3(4f, 0f, 4f) };
        [SerializeField, Tooltip("Path: each copy turns with the path.")] internal bool followPath = true;
        [SerializeField, Min(0f), Tooltip("Fill Wall: from the start of the straight stretch of wall to the first opening's edge (m).")] internal float startMargin = 1f;
        [SerializeField, Min(0f), Tooltip("Fill Wall: from the last opening's edge to the end of the stretch (m).")] internal float endMargin = 1f;
        [SerializeField, Tooltip("Fill Wall: the row sits in the middle of the room between the margins (else it starts at the first margin).")] internal bool center = true;
        // what the original looked like when the copies were made: they are made again when it changes
        [SerializeField, HideInInspector] internal string made = "";
        // how many copies were left out (did not fit on the wall)
        [System.NonSerialized] internal int leftOut;

        public ArrayMode Mode => mode;
        public int Count => count;
    }
}
