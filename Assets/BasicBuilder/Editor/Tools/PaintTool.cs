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
        static GUIContent icon;
        Rect panel;
        string hover;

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
                hover = MaterialDrop.Pick(e.mousePosition, out var owner, out string field) ? $"{owner.name}: {ObjectNames.NicifyVariableName(field)}" : null;
                view.Repaint();
            }
            if (e.type != EventType.MouseDown || e.button != 0 || e.alt || panel.Contains(e.mousePosition)) return;
            if (Current == null || e.control) Take(e.mousePosition);
            else if (e.shift) PaintRoom(e.mousePosition);
            else Paint(e.mousePosition, Current);
            GUIUtility.hotControl = 0;
            e.Use();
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
            panel = new Rect(10, view.position.height - 32 - 96, 300, 96);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Paint Materials", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                var preview = Current != null ? AssetPreview.GetAssetPreview(Current) ?? AssetPreview.GetMiniThumbnail(Current) : null;
                GUILayout.Label(preview, GUILayout.Width(36), GUILayout.Height(36));
                Current = (Material)EditorGUILayout.ObjectField(Current, typeof(Material), false);
            }
            GUILayout.Label(Current == null ? "Click a face to take its material." : (hover != null ? $"Click: paint {hover}. " : "Click: paint. ") + "Ctrl + click: take. Shift + click: the room's walls. I / Esc: leave.",
                EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }
    }
}
