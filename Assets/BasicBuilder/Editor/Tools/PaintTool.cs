using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Paint mode (I): the first click takes the material of the face under the mouse (any mesh), every click after paints
    /// a Basic Builder face with it (the face's own material field, as dragging a material onto it does); Ctrl + click takes
    /// another material, Shift + click paints the inside of every wall round the room clicked in. I, Esc or a right click
    /// leaves it. Each click is one undo step.
    /// </summary>
    [EditorTool("Paint Materials")]
    internal sealed class PaintTool : EditorTool
    {
        internal static Material Current;
        /// <summary>What a click paints on a 3.0 building (M6.2).</summary>
        internal static PaintScope Scope = PaintScope.Face;
        static GUIContent icon;
        Rect panel;
        string hover;
        int stroke = -1; // the Undo group of a stroke being painted (Face: dragged over several faces)

        public override GUIContent toolbarIcon => icon ??= new GUIContent(ToolIcons.Get("paint"), "Paint Materials (Basic Builder): I");

        [Shortcut("Basic Builder/Paint Materials", typeof(SceneView), KeyCode.I)]
        static void Toggle()
        {
            if (ToolManager.activeToolType == typeof(PaintTool)) ToolManager.RestorePreviousPersistentTool();
            else
            {
                if (!BuilderToolRouter.Allow(Capability.Paint, "Paint tools")) return;
                Current = null;
                ToolManager.SetActiveTool<PaintTool>();
            }
        }

        /// <summary>M10.7: a library material clicked ("Click: paint with it"): the next clicks paint with it (the tool started if off).</summary>
        internal static void Use(Material m)
        {
            if (m == null) return;
            if (ToolManager.activeToolType != typeof(PaintTool))
            {
                if (!BuilderToolRouter.Allow(Capability.Paint, "Paint tools")) return;
                ToolManager.SetActiveTool<PaintTool>();
            }
            Current = m;
            SceneView.RepaintAll();
        }

        public override void OnActivated() => BuilderToolRouter.Guard(Capability.Paint, "Paint tools");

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
            if (e.type == EventType.MouseMove)
            {
                hover = PlanHit(e.mousePosition, out var ph) ? $"{ph.data.name}: {ph.kind}" :
                    MaterialDrop.Pick(e.mousePosition, out var owner, out string field) ? $"{owner.name}: {ObjectNames.NicifyVariableName(field)}" : null;
                view.Repaint();
            }
            // M10.9: what a click paints, at the mouse (near a frame or the eaves it is the frame or the roof, not the wall)
            if (e.type == EventType.Repaint && hover != null && Current != null && !panel.Contains(e.mousePosition))
            {
                Handles.BeginGUI();
                var tip = new GUIContent(hover);
                var size = EditorStyles.helpBox.CalcSize(tip);
                GUI.Label(new Rect(e.mousePosition.x + 16f, e.mousePosition.y + 12f, size.x + 4f, size.y), tip, EditorStyles.helpBox);
                Handles.EndGUI();
            }
            // a 3.0 building: painted with the scope chosen; a stroke over several faces is one Undo step
            if (e.button == 0 && !e.alt && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag && stroke >= 0) && !panel.Contains(e.mousePosition) && PlanHit(e.mousePosition, out var hit))
            {
                if (e.type == EventType.MouseDown) { Undo.IncrementCurrentGroup(); stroke = Undo.GetCurrentGroup(); }
                if (Current == null || e.control) Current = PlanPaint.Shown(hit.data.Plan, hit);
                else if (e.type == EventType.MouseDown || Scope == PaintScope.Face) PlanPaint.Paint(hit, Current, Scope);
                GUIUtility.hotControl = id;
                e.Use();
                return;
            }
            if (e.type == EventType.MouseUp && stroke >= 0)
            {
                Undo.CollapseUndoOperations(stroke);
                stroke = -1;
                GUIUtility.hotControl = 0;
                e.Use();
                return;
            }
            if (e.type != EventType.MouseDown || e.button != 0 || e.alt || panel.Contains(e.mousePosition)) return;
            if (Current == null || e.control) Take(e.mousePosition);
            else if (e.shift) PaintRoom(e.mousePosition);
            else Paint(e.mousePosition, Current);
            GUIUtility.hotControl = 0;
            e.Use();
        }

        /// <summary>The face of a 3.0 building under the mouse.</summary>
        internal static bool PlanHit(Vector2 mouse, out PaintHit hit)
        {
            hit = default;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            // an opening door's leaf is an object of its own
            if (PlanPaint.HitLeaf(HandleUtility.PickGameObject(mouse, false), ray, out hit)) return true;
            var cam = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            return PlanPicking.Pick(ray, cam, out var d, out _, out _) && PlanPaint.Hit(d, ray, out hit);
        }

        /// <summary>The material of the face under the mouse: its renderer's, for the triangle hit.</summary>
        internal static bool Take(Vector2 mouse)
        {
            var go = HandleUtility.PickGameObject(mouse, false);
            var mf = go != null ? go.GetComponent<MeshFilter>() : null;
            var r = go != null ? go.GetComponent<Renderer>() : null;
            if (mf == null || r == null || mf.sharedMesh == null) return false;
            if (!MaterialDrop.Raycast(mf, HandleUtility.GUIPointToWorldRay(mouse), out int submesh, out _, out _)) return false;
            var mats = r.sharedMaterials;
            if (submesh < 0 || submesh >= mats.Length || mats[submesh] == null) return false;
            Current = mats[submesh];
            return true;
        }

        /// <summary>Gives the Basic Builder face under the mouse a material (its own field). One undo step.</summary>
        internal static bool Paint(Vector2 mouse, Material m)
        {
            if (m == null || !MaterialDrop.Pick(mouse, out var owner, out string field)) return false;
            return Set(owner, field, m);
        }

        internal static bool Set(Object owner, string field, Material m)
        {
            var so = new SerializedObject(owner);
            var prop = so.FindProperty(field);
            if (prop == null) return false;
            prop.objectReferenceValue = m;
            so.ApplyModifiedProperties();
            BuilderSystem.MarkDirty(owner);
            return true;
        }

        /// <summary>The inside of every wall round the room clicked in (on the side of the face clicked).</summary>
        static void PaintRoom(Vector2 mouse)
        {
            var go = HandleUtility.PickGameObject(mouse, false);
            var mf = go != null ? go.GetComponent<MeshFilter>() : null;
            var level = go != null ? go.GetComponentInParent<BuildingLevel>() : null;
            if (mf == null || level == null) return;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            if (!MaterialDrop.Raycast(mf, ray, out _, out _, out float t)) return;
            // just in front of the face hit, on the camera's side: inside the room seen
            var t3 = mf.transform;
            Vector3 o = t3.InverseTransformPoint(ray.origin), d = t3.InverseTransformDirection(ray.direction);
            Vector3 hit = t3.TransformPoint(o + d * t) - ray.direction * 0.1f;
            Vector3 l = level.transform.InverseTransformPoint(hit);
            Undo.SetCurrentGroupName("Paint Room");
            RoomOps.PaintRoom(level, new Vector2(l.x, l.z), Current);
        }

        void DrawPanel(SceneView view)
        {
            Handles.BeginGUI();
            panel = ContextToolbar.ToolPanel(view, 300, 118);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Paint Materials", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var preview = Current != null ? AssetPreview.GetAssetPreview(Current) ?? AssetPreview.GetMiniThumbnail(Current) : null;
                GUILayout.Label(preview, GUILayout.Width(36), GUILayout.Height(36));
                Current = (Material)EditorGUILayout.ObjectField(Current, typeof(Material), false);
            }
            Scope = (PaintScope)EditorGUILayout.EnumPopup(new GUIContent("3.0 Buildings", "Face: one wall side or face. Part: all of it. Same Material: every face showing it. Outside / Inside Walls: the walls' faces that look out, or in."), Scope);
            GUILayout.Label(Current == null ? "Click a face to take its material." : (hover != null ? $"Click: paint {hover}. " : "Click: paint. ") + "Ctrl + click: take. Shift + click: the room's walls. I / Esc: leave.",
                EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
