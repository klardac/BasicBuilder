using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    [CustomEditor(typeof(BuilderRoom)), CanEditMultipleObjects]
    internal sealed class BuilderRoomEditor : Editor
    {
        internal static readonly Color MoveColor = new Color(0.25f, 0.55f, 1f, 1f);

        // Unity's own move gizmo sits on the blue square and moves the room up and down: hidden while a room is selected
        void OnEnable() => Tools.hidden = true;
        void OnDisable() => Tools.hidden = false;

        public override void OnInspectorGUI()
        {
            var r0 = (BuilderRoom)target;
            InspectorUI.Header("Room", targets.Length > 1 ? $"{targets.Length} rooms selected" : $"{Units.Length(r0.width)} × {Units.Length(r0.depth)} inside", null, "Room");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Size", "Drag the blue square in the Scene view to move the room (it lands on other rooms' walls and the grid; Ctrl: freely), " +
                                               "the cubes to size it (one side, or with Ctrl both)."))
            {
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width (inside)", 0.5f, 20f);
                InspectorUI.Length(serializedObject.FindProperty("depth"), "Depth (inside)", 0.5f, 20f);
                InspectorUI.Length(serializedObject.FindProperty("thickness"), "Wall Thickness", 0.05f, 1f);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("roof"), new GUIContent("Roof", "A roof over the room; rooms with a roof that touch share one."));
            }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty(targets);
            }
            if (targets.Length == 1)
            {
                var crossing = RoomLayout.Crossing(r0);
                if (crossing != null)
                    EditorGUILayout.HelpBox($"It overlaps '{crossing.name}' at an angle: rooms join only when their sides are parallel.", MessageType.Warning);
                if (r0.hidden.Count > 0)
                    EditorGUILayout.HelpBox($"{r0.hidden.Count} opening(s) on walls cut away by another room are kept hidden: they come back when the room moves out.", MessageType.None);
            }
            if (targets.Length == 1 && GUILayout.Button(new GUIContent("Add The Same Room Above", "The same room on the level above (a new level if there is none), with its walls' and floor's settings; a roof goes up to it.")))
                Selection.activeGameObject = RoomLayout.AddAbove(r0)?.gameObject;
            EditorGUILayout.HelpBox("Where the room meets a room moved or made before it, it shares that room's wall; what lies inside that room is cut away. " +
                                    "Its walls, floor and roof follow the room: edit their materials and openings on them, their shape here.", MessageType.None);
        }

        void OnSceneGUI()
        {
            var r = (BuilderRoom)target;
            var t = r.transform;
            // size: a cube on each inner face
            Vector3 middle = t.position + t.up * 0.05f;
            foreach (bool alongX in new[] { true, false })
            {
                Vector3 axis = alongX ? t.right : t.forward;
                float size = alongX ? r.width : r.depth;
                using (new Handles.DrawingScope(MoveColor))
                    if (PartHandles.Size(middle, axis, size, 0.5f, out float next, out Vector3 shift))
                    {
                        Undo.RecordObjects(new Object[] { r, t }, "Size Room");
                        if (alongX) r.width = next; else r.depth = next;
                        t.position += shift;
                        BuilderSystem.MarkDirty(r);
                    }
            }
            Move(r);
        }

        /// <summary>The blue square in the middle of the floor: moves the room onto other rooms' walls and the grid (Ctrl: freely).</summary>
        static void Move(BuilderRoom r)
        {
            var t = r.transform;
            Vector3 p = t.position;
            float size = HandleUtility.GetHandleSize(p) * 0.2f;
            using (new Handles.DrawingScope(MoveColor))
            {
                Handles.DrawSolidRectangleWithOutline(new[] { p + (t.right + t.forward) * size * 0.5f, p + (t.right - t.forward) * size * 0.5f, p - (t.right + t.forward) * size * 0.5f, p + (t.forward - t.right) * size * 0.5f },
                    new Color(MoveColor.r, MoveColor.g, MoveColor.b, 0.25f), MoveColor);
                EditorGUI.BeginChangeCheck();
                Vector3 raw = Handles.Slider2D(p, t.up, t.right, t.forward, size, Handles.RectangleHandleCap, Vector2.zero);
                if (!EditorGUI.EndChangeCheck()) return;
                Vector3 at = Event.current.control ? raw : Snap(r, raw);
                at.y = p.y;
                Undo.RecordObject(t, "Move Room");
                t.position = at;
                BuilderSystem.MarkDirty(t);
            }
        }

        /// <summary>Where a room dragged to <paramref name="raw"/> lands: on the parent's grid, and a side within a wall's thickness of another room's side on it.</summary>
        internal static Vector3 Snap(BuilderRoom r, Vector3 raw)
        {
            var t = r.transform;
            var parent = t.parent;
            float g = BuilderSettings.instance.SafeGrid;
            Vector3 l = parent != null ? parent.InverseTransformPoint(raw) : raw;
            l = new Vector3(Mathf.Round(l.x / g) * g, l.y, Mathf.Round(l.z / g) * g);
            Vector3 at = parent != null ? parent.TransformPoint(l) : l;
            Vector3 delta = t.InverseTransformVector(at - t.position);
            var h = RoomLayout.Half(r);
            float bestX = float.MaxValue, bestZ = float.MaxValue;
            foreach (var o in RoomLayout.Rooms(parent))
            {
                if (o == r || !RoomLayout.In(r, o, 0f, out var b)) continue;
                // the other room as seen from the room where it would be
                float x0 = b.x0 - delta.x, x1 = b.x1 - delta.x, z0 = b.z0 - delta.z, z1 = b.z1 - delta.z;
                float reach = Mathf.Max(r.thickness, o.thickness) + 0.02f;
                if (z0 < h.y + reach && z1 > -h.y - reach)
                    foreach (float theirs in new[] { x0, x1 })
                        foreach (float mine in new[] { -h.x, h.x })
                            if (Mathf.Abs(theirs - mine) <= reach && Mathf.Abs(theirs - mine) < Mathf.Abs(bestX)) bestX = theirs - mine;
                if (x0 < h.x + reach && x1 > -h.x - reach)
                    foreach (float theirs in new[] { z0, z1 })
                        foreach (float mine in new[] { -h.y, h.y })
                            if (Mathf.Abs(theirs - mine) <= reach && Mathf.Abs(theirs - mine) < Mathf.Abs(bestZ)) bestZ = theirs - mine;
            }
            if (bestX != float.MaxValue) at += t.right * bestX;
            if (bestZ != float.MaxValue) at += t.forward * bestZ;
            return at;
        }

        /// <summary>The room a wall, floor or roof belongs to (its shape comes from the room), or null.</summary>
        internal static BuilderRoom Owner(Component part) => part != null && part.transform.parent != null ? part.transform.parent.GetComponent<BuilderRoom>() : null;

        /// <summary>For a room's part: where its shape is edited.</summary>
        internal static void Note(Component part) => Note(Owner(part));

        internal static void Note(BuilderRoom room, string follows = "its shape follows the room.")
        {
            if (room == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox($"Part of the room '{room.name}': {follows}", MessageType.None);
                if (GUILayout.Button("Select Room", GUILayout.Width(90f), GUILayout.Height(38f))) Selection.activeGameObject = room.gameObject;
            }
        }
    }
}
