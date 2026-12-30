using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view tool for the selection: mirror it across a plane (X, Y or Z, through its middle or wherever the plane is
    /// dragged), in place or as a copy; or give it an array.
    /// </summary>
    [EditorTool("Mirror and Array")]
    internal sealed class MirrorArrayTool : EditorTool
    {
        static readonly Color PlaneColor = new Color(0.95f, 0.35f, 0.75f, 1f);
        static GUIContent icon;
        static int axis; // 0 X, 1 Y, 2 Z
        static Vector3? plane; // where it was dragged; null: the selection's middle
        Rect panel;
        float panelHeight = 150f;

        public override GUIContent toolbarIcon => icon ??= new GUIContent(EditorGUIUtility.IconContent("d_Mirror").image, "Mirror and Array (Basic Builder)");

        public static void Activate()
        {
            if (!BuilderToolRouter.Allow(Capability.MirrorArray, "Mirror / Array tools")) return;
            if (BuilderContext.ActiveBackend == BackendKind.Plan) { PlanMenu(); return; } // M7.7: a 3.0 part's arrays
            ToolManager.SetActiveTool<MirrorArrayTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        public override void OnActivated()
        {
            plane = null; Selection.selectionChanged += Forget;
            if (BuilderContext.ActiveBackend == BackendKind.Plan) { EditorApplication.delayCall += ToolManager.RestorePreviousPersistentTool; PlanMenu(); return; }
            BuilderToolRouter.Guard(Capability.MirrorArray, "Mirror / Array tools");
        }

        /// <summary>M7.7: the selected 3.0 part given an array (a Mirror array mirrors it); one Undo step each.</summary>
        internal static void PlanMenu()
        {
            var at = BuilderContext.ActivePlanPart;
            if (at.building == null || at.id.IsNone || at.id == at.building.Id)
            {
                BuilderToolRouter.Refuse("Select a part of the 3.0 building (a wall, a column, stairs...): its array is made from it.");
                return;
            }
            var menu = new GenericMenu();
            PlanMirror.Items(menu, "", at.building, at.id); // M7.8: a part of its own
            menu.AddSeparator("");
            foreach (var (name, type) in new[] { ("Mirror Array", ArrayType.Mirror), ("Linear Array", ArrayType.Linear), ("Grid Array", ArrayType.Grid), ("Path Array", ArrayType.Path) })
                menu.AddItem(new GUIContent(name), false, () =>
                {
                    var arr = PlanInspector.MakeArray(at.building, at.id, type);
                    if (arr.IsNone) BuilderToolRouter.Refuse("That part cannot be given an array.");
                    else DirectEdit.SelectId(at.building, arr);
                });
            menu.ShowAsContext();
        }
        public override void OnWillBeDeactivated() => Selection.selectionChanged -= Forget;
        static void Forget() => plane = null;

        /// <summary>The axes to mirror along: the selection's building's, else the world's.</summary>
        static Transform Frame()
        {
            var go = Selection.activeGameObject;
            var b = go != null ? go.GetComponentInParent<Building>() : null;
            return b != null ? b.transform : null;
        }

        static Vector3 Normal(int a)
        {
            var f = Frame();
            Vector3 n = a == 0 ? Vector3.right : a == 1 ? Vector3.up : Vector3.forward;
            return f != null ? f.TransformDirection(n) : n;
        }

        static Vector3 Point => plane ?? MirrorOps.Centre(Selection.gameObjects);

        /// <summary>Mirrors the selection across the building's (or world's) X, Y or Z through the plane; selects the copies.</summary>
        public static void Mirror(int along, bool copy, Vector3? through = null)
        {
            var done = MirrorOps.Mirror(Selection.gameObjects, through ?? Point, Normal(along), copy);
            if (copy && done.Count > 0) Selection.objects = done.ToArray();
        }

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view)) return;
            DrawPanel(view);
            if (Selection.gameObjects.Length == 0) return;
            Vector3 n = Normal(axis), p = Point;
            float size = HandleUtility.GetHandleSize(p) * 1.6f;
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up).normalized, v = Vector3.Cross(n, u);
            var quad = new[] { p + (u + v) * size, p + (u - v) * size, p - (u + v) * size, p + (v - u) * size };
            Handles.DrawSolidRectangleWithOutline(quad, new Color(PlaneColor.r, PlaneColor.g, PlaneColor.b, 0.12f), PlaneColor);
            using (new Handles.DrawingScope(PlaneColor))
            {
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(p, n, HandleUtility.GetHandleSize(p) * 0.9f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    if (!BasicBuilderWindow.Free(Event.current))
                    {
                        // on the grid along the axis, and onto the walls' lines and corners
                        var f = Frame();
                        float g = BuilderSettings.instance.SafeGrid;
                        Vector3 l = f != null ? f.InverseTransformPoint(moved) : moved;
                        l[axis] = Mathf.Round(l[axis] / g) * g;
                        moved = f != null ? f.TransformPoint(l) : l;
                        if (axis != 1)
                        {
                            var corners = new List<Vector3>();
                            var sides = new List<(Vector3, Vector3)>();
                            DrawSnap.Collect(moved.y, corners, sides);
                            var s = DrawSnap.Apply(moved, moved, corners, sides, new List<Vector3>(), f != null ? f.right : Vector3.right, f != null ? f.forward : Vector3.forward);
                            moved = p + n * Vector3.Dot(s.p - p, n);
                        }
                    }
                    plane = moved;
                }
            }
        }

        void DrawPanel(SceneView view)
        {
            Handles.BeginGUI();
            panel = new Rect(10, view.position.height - 32 - panelHeight, 300, panelHeight);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            var sel = Selection.gameObjects;
            GUILayout.Label("Mirror", EditorStyles.boldLabel);
            axis = GUILayout.Toolbar(axis, new[] { "X", "Y", "Z" });
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(plane == null ? "Plane through the selection's middle" : "Plane where you dragged it", EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(plane == null))
                    if (GUILayout.Button("Middle", EditorStyles.miniButton, GUILayout.Width(50f))) plane = null;
            }
            using (new EditorGUI.DisabledScope(sel.Length == 0))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Mirror", "Mirrors the selection across the plane."))) Mirror(axis, false);
                if (GUILayout.Button(new GUIContent("Mirror Copy", "A mirrored copy on the other side of the plane."))) Mirror(axis, true);
            }
            GUILayout.Space(4f);
            GUILayout.Label("Array", EditorStyles.boldLabel);
            var go = Selection.activeGameObject;
            using (new EditorGUI.DisabledScope(go == null))
            {
                bool has = go != null && go.GetComponent<BuilderArray>() != null;
                if (GUILayout.Button(new GUIContent(has ? "Edit The Array In The Inspector" : "Add Array",
                        "Copies of the selected object in a line, between two ends, along a path or in a grid; set them in the inspector.")) && !has)
                    ArrayOps.Add(go);
            }
            GUILayout.Label("Drag the arrow to move the plane (on the grid and the walls; Ctrl: freely). Right click or Esc: leave.", EditorStyles.wordWrappedMiniLabel);
            if (Event.current.type == EventType.Repaint)
            {
                float used = GUILayoutUtility.GetLastRect().yMax + 6f;
                if (Mathf.Abs(used - panelHeight) > 1f) { panelHeight = used; view.Repaint(); }
            }
            GUILayout.EndArea();
            Handles.EndGUI();
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape || e.type == EventType.ContextClick)
            {
                ToolManager.RestorePreviousPersistentTool();
                e.Use();
            }
        }
    }

    [CustomEditor(typeof(BuilderArray)), CanEditMultipleObjects]
    internal sealed class BuilderArrayEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var a = (BuilderArray)target;
            bool onWall = a.TryGetComponent<BuilderOpening>(out var o) && o.Wall != null;
            InspectorUI.Header("Array", $"{a.mode}, copies of {a.name}", null, "Array");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var mode = serializedObject.FindProperty("mode");
            EditorGUILayout.PropertyField(mode);
            var m = (ArrayMode)mode.enumValueIndex;
            bool fill = m == ArrayMode.FillWall;
            if (fill) { Prop("startMargin", "Start Margin"); Prop("endMargin", "End Margin"); Prop("center", "Center Between Margins"); Prop("fitByCount", "By Count"); }
            if (m != ArrayMode.Fit && !fill || serializedObject.FindProperty("fitByCount").boolValue) Prop("count", m == ArrayMode.Grid ? "Count (first axis)" : "Count");
            if (m == ArrayMode.Grid) Prop("countB", "Count (second axis)");
            if (m == ArrayMode.Fit) Prop("fitByCount", "Spread By Count");
            if (m != ArrayMode.Fit && !fill || !serializedObject.FindProperty("fitByCount").boolValue) Prop("spacing", "Spacing");
            if (m == ArrayMode.Grid) Prop("spacingB", "Spacing (second axis)");
            if (m != ArrayMode.Fit) Prop("gap", "Spacing Is The Gap");
            if (!onWall && (m == ArrayMode.Line || m == ArrayMode.Grid)) Prop("axis", m == ArrayMode.Grid ? "First Axis" : "Axis");
            if (m == ArrayMode.Grid) Prop("axisB", onWall ? "Second Axis (Y: up the wall)" : "Second Axis");
            if (m == ArrayMode.Fit) Prop("end", "End (from the original)");
            if (m == ArrayMode.Path) { Prop("path", "Path"); Prop("followPath", "Turn With The Path"); }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty(targets);
            }
            if (onWall)
                EditorGUILayout.HelpBox(m == ArrayMode.Path ? "A window or a door is copied along its wall: use Line, Fit, Grid or Fill Wall." :
                    "Copies go along the wall (round its corners onto the next wall); a grid's Y axis stacks them up the wall.", m == ArrayMode.Path ? MessageType.Warning : MessageType.None);
            if (!onWall && m == ArrayMode.FillWall) EditorGUILayout.HelpBox("Fill Wall is for a window or a door on a wall.", MessageType.Warning);
            if (a.leftOut > 0) EditorGUILayout.HelpBox($"{a.leftOut} cop{(a.leftOut == 1 ? "y does" : "ies do")} not fit (past the wall's end or a corner, or over another opening) and are left out.", MessageType.Warning);
            EditorGUILayout.HelpBox("The copies follow this object: edit it, not them. Drag the end or the path's corners in the Scene view.", MessageType.None);
            if (GUILayout.Button(new GUIContent("Apply (keep the copies, remove the array)", "The copies stay as they are, on their own.")))
                foreach (var t in targets) ArrayOps.Apply((BuilderArray)t);
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), InspectorUI.Tip(serializedObject.FindProperty(name), label), true);

        void OnSceneGUI()
        {
            var a = (BuilderArray)target;
            var t = a.transform;
            var parent = t.parent;
            Vector3 World(Vector3 offset) => parent != null ? parent.TransformPoint(t.localPosition + offset) : t.localPosition + offset;
            Vector3 Offset(Vector3 world) => (parent != null ? parent.InverseTransformPoint(world) : world) - t.localPosition;
            if (a.mode == ArrayMode.Fit && !(a.TryGetComponent<BuilderOpening>(out var o) && o.Wall != null))
            {
                Handles.DrawDottedLine(t.position, World(a.end), 4f);
                if (Point(World(a.end), out var to)) { Undo.RecordObject(a, "Array End"); a.end = Offset(to); BuilderSystem.MarkDirty(a); }
            }
            if (a.mode == ArrayMode.Path)
            {
                var pts = new List<Vector3> { t.position };
                pts.AddRange(a.path.Select(World));
                Handles.color = PartHandles.MoveColor;
                Handles.DrawAAPolyLine(3f, pts.ToArray());
                for (int i = 0; i < a.path.Count; i++)
                    if (Point(pts[i + 1], out var to)) { Undo.RecordObject(a, "Array Path"); a.path[i] = Offset(to); BuilderSystem.MarkDirty(a); }
            }
        }

        /// <summary>A point dragged flat: on the grid and onto the walls (Ctrl: freely).</summary>
        static bool Point(Vector3 at, out Vector3 to)
        {
            to = at;
            using (new Handles.DrawingScope(PartHandles.MoveColor))
            {
                EditorGUI.BeginChangeCheck();
                Vector3 raw = Handles.Slider2D(at, Vector3.up, Vector3.right, Vector3.forward, HandleUtility.GetHandleSize(at) * 0.08f, Handles.CubeHandleCap, Vector2.zero);
                if (!EditorGUI.EndChangeCheck()) return false;
                to = raw;
                if (!BasicBuilderWindow.Free(Event.current))
                {
                    float g = BuilderSettings.instance.SafeGrid;
                    to = new Vector3(Mathf.Round(raw.x / g) * g, at.y, Mathf.Round(raw.z / g) * g);
                    var corners = new List<Vector3>();
                    var sides = new List<(Vector3, Vector3)>();
                    DrawSnap.Collect(at.y, corners, sides);
                    to = DrawSnap.Apply(to, raw, corners, sides, new List<Vector3>(), Vector3.right, Vector3.forward).p;
                }
                to.y = at.y;
                return true;
            }
        }
    }

    [CustomEditor(typeof(BuilderArrayCopy))]
    internal sealed class BuilderArrayCopyEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var c = (BuilderArrayCopy)target;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox(c.source != null ? $"A copy made by the array on '{c.source.name}': edit the original, changes here are lost when the copies are laid out again." : "A copy whose array is gone.", MessageType.Info);
                if (c.source != null && GUILayout.Button("Select Original", GUILayout.Width(100f), GUILayout.Height(38f))) Selection.activeGameObject = c.source.gameObject;
            }
        }
    }
}
