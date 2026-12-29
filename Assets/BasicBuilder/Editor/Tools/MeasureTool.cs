using System.Collections.Generic;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view tool: click two points for their distance (snapped to wall corners, middles and lines like the draw
    /// tool), or just hover inside a room for the clear width between the wall faces on either side of the mouse,
    /// square to the nearest wall (Shift: along it instead). Measured 1 m above the active level's floor.
    /// </summary>
    [EditorTool("Measure")]
    internal sealed class MeasureTool : EditorTool
    {
        static GUIContent icon;
        readonly List<Vector3> picked = new List<Vector3>();
        Vector3 hover;
        bool hoverValid;
        DrawSnap.Result snapped;
        // the clear width at the mouse: face to face
        bool across;
        Vector3 faceA, faceB;
        Rect panel;

        public override GUIContent toolbarIcon =>
            icon ??= new GUIContent(EditorGUIUtility.IconContent("d_MoveTool").image, "Measure (Basic Builder)\nClick two points, or hover inside a room.");

        public static void Activate()
        {
            ToolManager.SetActiveTool<MeasureTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view)) return;
            var e = Event.current;
            DrawPanel(view);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape || e.type == EventType.ContextClick)
            {
                ToolManager.RestorePreviousPersistentTool();
                e.Use();
                return;
            }
            float y = DrawTarget.Current().floorY; // M7.7: a 3.0 building's level too
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.KeyDown || e.type == EventType.KeyUp)
            {
                hoverValid = !e.alt && !panel.Contains(e.mousePosition) && Pick(e.mousePosition, y, e, out hover);
                across = hoverValid && picked.Count == 0 && ClearWidth(hover, y + 1f, e.shift, out faceA, out faceB);
                view.Repaint();
            }
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && hoverValid)
            {
                if (picked.Count >= 2) picked.Clear();
                picked.Add(hover);
                GUIUtility.hotControl = 0;
                e.Use();
            }
            if (e.type == EventType.Repaint) DrawMeasures();
        }

        bool Pick(Vector2 mouse, float y, Event e, out Vector3 p)
        {
            p = default;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            if (!new Plane(Vector3.up, new Vector3(0f, y, 0f)).Raycast(ray, out float t)) return false;
            p = ray.GetPoint(t);
            snapped = default;
            if (e.control) return true;
            var corners = new List<Vector3>();
            var sides = new List<(Vector3, Vector3)>();
            DrawSnap.Collect(y, corners, sides);
            var parent = PartOps.DefaultParent(out _);
            snapped = DrawSnap.Apply(p, p, corners, sides, picked, parent != null ? parent.right : Vector3.right, parent != null ? parent.forward : Vector3.forward);
            p = snapped.p;
            p.y = y;
            return true;
        }

        void DrawMeasures()
        {
            var col = new Color(1f, 0.85f, 0.2f, 1f);
            var style = new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.MiddleCenter };
            if (across)
            {
                Dimension(faceA, faceB, new Color(0.4f, 0.9f, 1f, 1f), style, "clear ");
            }
            if (picked.Count > 0)
            {
                Vector3 a = picked[0], b = picked.Count > 1 ? picked[1] : hoverValid ? hover : a;
                Dimension(a, b, col, style, "");
                foreach (var p in picked) { Handles.color = col; Handles.DrawWireDisc(p, Vector3.up, HandleUtility.GetHandleSize(p) * 0.06f); }
            }
            if (hoverValid)
            {
                Handles.color = snapped.what != null ? new Color(0.4f, 0.9f, 1f, 1f) : Color.white;
                Handles.DrawWireDisc(hover, Vector3.up, HandleUtility.GetHandleSize(hover) * 0.06f);
                if (snapped.what != null) Handles.Label(hover + Vector3.up * HandleUtility.GetHandleSize(hover) * 0.15f, snapped.what, EditorStyles.whiteMiniLabel);
            }
        }

        /// <summary>A dimension line with end ticks and its length.</summary>
        static void Dimension(Vector3 a, Vector3 b, Color color, GUIStyle style, string prefix)
        {
            float len = (b - a).magnitude;
            if (len < 1e-4f) return;
            Handles.color = color;
            Handles.DrawAAPolyLine(3f, a, b);
            Vector3 d = (b - a) / len, side = Vector3.Cross(Vector3.up, d);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
            side.Normalize();
            foreach (var p in new[] { a, b })
            {
                float s = HandleUtility.GetHandleSize(p) * 0.06f;
                Handles.DrawAAPolyLine(3f, p - side * s, p + side * s);
            }
            Vector3 flat = b - a;
            string text = prefix + Units.Length(len);
            if (Mathf.Abs(flat.y) > 1e-3f) text += $"\n(plan {Units.Length(new Vector2(flat.x, flat.z).magnitude)}, up {Units.Length(flat.y)})";
            Handles.Label((a + b) * 0.5f + Vector3.up * HandleUtility.GetHandleSize((a + b) * 0.5f) * 0.12f, text, style);
        }

        /// <summary>
        /// The clear width through point p at height h: the wall faces hit going both ways, square to the nearest
        /// wall (or along it).
        /// </summary>
        internal static bool ClearWidth(Vector3 p, float h, bool along, out Vector3 a, out Vector3 b)
        {
            a = b = default;
            var corners = new List<Vector3>();
            var sides = new List<(Vector3 a, Vector3 b)>();
            DrawSnap.Collect(p.y, corners, sides);
            float best = float.MaxValue;
            Vector3 dir = default;
            foreach (var (s0, s1) in sides)
            {
                Vector3 ab = s1 - s0;
                if (ab.sqrMagnitude < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(p - s0, ab) / ab.sqrMagnitude);
                float d = (s0 + ab * t - p).sqrMagnitude;
                if (d < best) { best = d; dir = ab.normalized; }
            }
            if (best == float.MaxValue) return false;
            if (!along) dir = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 o = new Vector3(p.x, h, p.z);
            if (!Hit(o, dir, out float ta) || !Hit(o, -dir, out float tb)) return false;
            a = o + dir * ta;
            b = o - dir * tb;
            return true;
        }

        // the walls' triangles in world space, until the scene changes
        static int cachedVersion = -1;
        static readonly List<(Bounds bounds, Vector3[] tris)> walls = new List<(Bounds, Vector3[])>();

        static List<(Bounds bounds, Vector3[] tris)> Walls()
        {
            // M7.7: 3.0 buildings' meshes too, made again when their plans change
            var plans = Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None);
            int version = DrawSnap.Version;
            foreach (var d in plans) version = version * 31 + d.Revision;
            if (cachedVersion == version) return walls;
            walls.Clear();
            var parts = new List<Component>(Object.FindObjectsByType<BuilderWall>(FindObjectsSortMode.None));
            parts.AddRange(plans);
            foreach (var w in parts)
            {
                if (w is Behaviour on && !on.isActiveAndEnabled) continue;
                var mf = w.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var m = w.transform.localToWorldMatrix;
                var v = mesh.vertices;
                var idx = mesh.triangles;
                var tris = new Vector3[idx.Length];
                for (int i = 0; i < idx.Length; i++) tris[i] = m.MultiplyPoint3x4(v[idx[i]]);
                var b = new Bounds(tris.Length > 0 ? tris[0] : w.transform.position, Vector3.zero);
                foreach (var p in tris) b.Encapsulate(p);
                walls.Add((b, tris));
            }
            cachedVersion = version;
            return walls;
        }

        /// <summary>The nearest wall face along the ray (the walls' meshes, front faces or back).</summary>
        static bool Hit(Vector3 origin, Vector3 dir, out float distance)
        {
            distance = float.MaxValue;
            var ray = new Ray(origin, dir);
            foreach (var (bounds, tris) in Walls())
            {
                if (!bounds.IntersectRay(ray, out float enter) || enter > distance) continue;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                    if (RayTriangle(origin, dir, tris[i], tris[i + 1], tris[i + 2], out float d) && d > 1e-4f && d < distance) distance = d;
            }
            return distance < float.MaxValue;
        }

        static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, pv = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, pv);
            if (Mathf.Abs(det) < 1e-9f) return false;
            float inv = 1f / det;
            Vector3 tv = o - a;
            float u = Vector3.Dot(tv, pv) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 qv = Vector3.Cross(tv, e1);
            float v = Vector3.Dot(d, qv) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, qv) * inv;
            return t > 1e-5f;
        }

        void DrawPanel(SceneView view)
        {
            Handles.BeginGUI();
            panel = new Rect(10, view.position.height - 130, 300, 98);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Measure", EditorStyles.boldLabel);
            if (picked.Count == 2) GUILayout.Label("Distance: " + Units.Length((picked[1] - picked[0]).magnitude), EditorStyles.boldLabel);
            else if (across) GUILayout.Label("Clear width: " + Units.Length((faceB - faceA).magnitude), EditorStyles.boldLabel);
            GUILayout.Label("Click two points: their distance. Hover in a room: the clear width between the walls " +
                "(Shift: along the wall).   Ctrl: no snapping   Esc / right click: leave", EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
