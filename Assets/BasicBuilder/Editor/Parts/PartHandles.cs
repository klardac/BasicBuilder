using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Handles shared by the parts: a size with a cube at each end (one end moves, or with Ctrl both), and a square to move
    /// a part on the grid and onto the walls' corners and lines (Ctrl: freely).
    /// </summary>
    internal static class PartHandles
    {
        public static readonly Color MoveColor = new Color(1f, 0.6f, 0.2f, 1f);

        /// <summary>
        /// The new size and how far its middle moves (along the axis) when one end, <paramref name="reach"/> from the middle,
        /// is dragged: the other end stays; with <paramref name="both"/> it moves too and the middle stays.
        /// </summary>
        public static float Resize(float size, float reach, bool both, float step, float min, out float shift)
        {
            float next = both ? 2f * reach : size * 0.5f + reach;
            if (step > 0f) next = Mathf.Round(next / step) * step;
            next = Mathf.Max(min, next);
            shift = both ? 0f : (next - size) * 0.5f;
            return next;
        }

        /// <summary>
        /// Cubes at both ends of a size along an axis (in the current handle space): dragging one stretches that side only, the
        /// other stays; with Ctrl both sides stretch. Returns true with the new size and how far the middle moves.
        /// </summary>
        public static bool Size(Vector3 middle, Vector3 axis, float size, float min, out float next, out Vector3 shift, float step = 0.05f)
        {
            next = size;
            shift = Vector3.zero;
            bool changed = false;
            foreach (float end in new[] { 1f, -1f })
            {
                Vector3 at = middle + axis * (end * size * 0.5f);
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(at, axis * end, HandleUtility.GetHandleSize(at) * 0.07f, Handles.CubeHandleCap, 0f);
                if (!EditorGUI.EndChangeCheck()) continue;
                next = Resize(size, Vector3.Dot(moved - middle, axis * end), Event.current.control, step, min, out float s);
                shift = axis * (end * s);
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// A square at the part's origin to move it in plan: on its parent's grid and, on a level, onto the corners, middles and
        /// lines of the walls there. Ctrl: freely. One undo step per drag.
        /// </summary>
        public static void Move(Transform t, bool toWalls)
        {
            var parent = t.parent;
            Vector3 p = t.position;
            Vector3 right = parent != null ? parent.right : Vector3.right, ahead = parent != null ? parent.forward : Vector3.forward;
            float size = HandleUtility.GetHandleSize(p) * 0.16f;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            using (new Handles.DrawingScope(MoveColor))
            {
                EditorGUI.BeginChangeCheck();
                Vector3 raw = Handles.Slider2D(id, p, Vector3.up, right, ahead, size, Handles.RectangleHandleCap, Vector2.zero);
                if (!EditorGUI.EndChangeCheck()) return;
                Vector3 at = raw;
                if (!Event.current.control)
                {
                    float g = BuilderSettings.instance.SafeGrid;
                    Vector3 l = parent != null ? parent.InverseTransformPoint(raw) : raw;
                    l = new Vector3(Mathf.Round(l.x / g) * g, l.y, Mathf.Round(l.z / g) * g);
                    at = parent != null ? parent.TransformPoint(l) : l;
                    if (toWalls)
                    {
                        var corners = new List<Vector3>();
                        var sides = new List<(Vector3, Vector3)>();
                        DrawSnap.Collect(p.y, corners, sides);
                        at = DrawSnap.Apply(at, raw, corners, sides, new List<Vector3>(), right, ahead).p;
                    }
                }
                at.y = p.y;
                Undo.RecordObject(t, "Move " + t.name);
                t.position = at;
                BuilderSystem.MarkDirty(t);
            }
        }
    }
}
