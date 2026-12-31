using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view tool: click to place columns on the active level's floor, snapped to the grid (Ctrl: free).
    /// A column selected when the tool starts is the template (every setting and ring is copied); otherwise the
    /// panel's section and profile preset are used.
    /// </summary>
    [EditorTool("Place Columns")]
    internal sealed class PlaceColumnsTool : EditorTool
    {
        const string P = "BasicBuilder.Columns.";
        static GUIContent icon;
        static BuilderColumn template;
        static PlanColumn planTemplate; // M7.1: a 3.0 column selected when the tool starts
        Rect panel;
        bool hasPoint;
        Vector3 point;
        Transform parent;

        public override GUIContent toolbarIcon =>
            icon ??= new GUIContent(EditorGUIUtility.IconContent("d_PreMatCylinder").image, "Place Columns (Basic Builder)\nClick on the level's floor to add a column.");

        static ColumnSection Section { get => (ColumnSection)EditorPrefs.GetInt(P + "Section", 0); set => EditorPrefs.SetInt(P + "Section", (int)value); }
        static ColumnPreset Preset { get => (ColumnPreset)EditorPrefs.GetInt(P + "Preset", 0); set => EditorPrefs.SetInt(P + "Preset", (int)value); }

        public static void Activate()
        {
            if (!BuilderToolRouter.Allow(Capability.PlaceColumns, "Columns")) return;
            template = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<BuilderColumn>() : null;
            var sel = BuilderSelection.Current;
            planTemplate = sel.PartKind == PartKind.Column && sel.Building is BuildingData d ? BuildingPlanOps.Column(d.Plan, sel.PartId) : null;
            ToolManager.SetActiveTool<PlaceColumnsTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        public override void OnActivated() => BuilderToolRouter.Guard(Capability.PlaceColumns, "Columns");

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view)) return;
            var e = Event.current;
            DrawPanel(view);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            // Esc or a right click (without dragging the view) leaves the tool
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape || e.type == EventType.ContextClick) { ToolManager.RestorePreviousPersistentTool(); e.Use(); return; }

            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.MouseDown)
            {
                hasPoint = !e.alt && !panel.Contains(e.mousePosition) && Pick(HandleUtility.GUIPointToWorldRay(e.mousePosition), !BasicBuilderWindow.Free(e), out point, out parent);
                if (e.type != EventType.MouseDown) view.Repaint();
            }
            if (!hasPoint) return;

            if (e.type == EventType.Repaint)
            {
                float r = template != null ? Mathf.Max(template.width, template.depth) * 0.5f : planTemplate != null ? Mathf.Max(planTemplate.width, planTemplate.depth) * 0.5f : 0.2f;
                Quaternion rot = parent != null ? parent.rotation : Quaternion.identity;
                Handles.color = new Color(0.3f, 1f, 0.45f, 1f);
                Handles.DrawWireDisc(point, rot * Vector3.up, r, 2f);
                Handles.DrawLine(point, point + rot * Vector3.up * 2.5f, 2f);
            }
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                Place(point, parent);
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }

        void DrawPanel(SceneView view)
        {
            Handles.BeginGUI();
            panel = ContextToolbar.ToolPanel(view, 300, 118);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Place Columns", EditorStyles.boldLabel);
            template = (BuilderColumn)EditorGUILayout.ObjectField(new GUIContent("Template (optional)", "A column to copy: new columns take its section, size, profile and materials."), template, typeof(BuilderColumn), true);
            if (planTemplate != null) GUILayout.Label("Copies the selected column.", EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(template != null || planTemplate != null))
            {
                Section = (ColumnSection)EditorGUILayout.EnumPopup(new GUIContent("Section", "Cross-section of new columns."), Section);
                Preset = (ColumnPreset)EditorGUILayout.EnumPopup(new GUIContent("Profile", "Base and capital of new columns."), Preset);
            }
            GUILayout.Label("Click: place   Ctrl: off the grid   Esc / right click: exit", EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        static PartId picked; // the level the last pick stands on (M10.12)

        /// <summary>
        /// M10.12: the level a column clicked with <paramref name="active"/> on stands on, and where: the active level where one
        /// of its floors is under the click, else the first level below with a floor there, else the ground floor (the lowest
        /// level that is not a basement, M10.13: never a basement by mistake, outside the building). Before, a click beside the
        /// building with an upper level active left the column hanging at that level's height.
        /// </summary>
        internal static PartId StandingLevel(BuildingData d, PartId active, Ray ray, out Vector3 at)
        {
            at = default;
            var p = d.Plan; var t = d.transform;
            int ai = p.levels.FindIndex(l => l.id == active);
            if (ai < 0) return PartId.None;
            float top = p.levels[ai].elevation;
            var below = p.levels.Where(l => l.elevation <= top + 1e-4f).OrderByDescending(l => l.elevation).ToList();
            foreach (var l in below)
            {
                if (!Hit(l, out var w)) continue;
                var local = t.InverseTransformPoint(w);
                var q = new Vector2(local.x, local.z);
                foreach (var f in p.floors)
                {
                    if (f.level != l.id) continue;
                    var o = PlanGeometry.FloorOutline(p, f);
                    if (o.Count >= 3 && Shapes.PointInPolygon(q, o.ConvertAll(c => c.position))) { at = w; return l.id; }
                }
            }
            // no floor under it: the ground floor (else the lowest level, a building of basements only)
            var ground = p.levels.Where(l => l.index >= 0).OrderBy(l => l.index).Concat(p.levels.OrderBy(l => l.elevation)).First();
            return Hit(ground, out at) ? ground.id : PartId.None;

            bool Hit(PlanLevel l, out Vector3 point)
            {
                point = default;
                var plane = new Plane(t.up, t.TransformPoint(new Vector3(0f, l.elevation, 0f)));
                if (!plane.Raycast(ray, out float hit) || hit > 5000f) return false;
                point = ray.GetPoint(hit);
                return true;
            }
        }

        /// <summary>The clicked point on the active level's floor (or the ground), snapped in the level's space.</summary>
        static bool Pick(Ray ray, bool snap, out Vector3 p, out Transform parent)
        {
            p = default;
            var t = DrawTarget.Current();
            if (t.IsPlan)
            {
                // M7.1: a 3.0 building's level, snapped in its plan
                parent = t.frame;
                picked = t.level;
                if (t.data != null) { picked = StandingLevel(t.data, t.level, ray, out p); if (picked.IsNone) return false; }
                else
                {
                    var floor = new Plane(t.frame != null ? t.frame.up : Vector3.up, new Vector3(0f, t.floorY, 0f));
                    if (!floor.Raycast(ray, out float hit) || hit > 5000f) return false;
                    p = ray.GetPoint(hit);
                }
                if (!snap) return true;
                float step = BuilderSettings.instance.SafeGrid;
                var l = t.ToLocal(p);
                p = t.ToWorld(new Vector3(Mathf.Round(l.x / step) * step, l.y, Mathf.Round(l.z / step) * step));
                return true;
            }
            var b = LevelOps.FindBuilding();
            var level = b != null ? b.ActiveLevel : null;
            parent = level != null ? level.transform : null;
            Vector3 origin = parent != null ? parent.position : Vector3.zero;
            Vector3 up = parent != null ? parent.up : Vector3.up;
            var plane = new Plane(up, origin);
            if (!plane.Raycast(ray, out float d) || d > 5000f) return false;
            p = ray.GetPoint(d);
            if (!snap) return true;
            float g = BuilderSettings.instance.SafeGrid;
            Vector3 local = parent != null ? parent.InverseTransformPoint(p) : p;
            local = new Vector3(Mathf.Round(local.x / g) * g, 0f, Mathf.Round(local.z / g) * g);
            p = parent != null ? parent.TransformPoint(local) : local;
            return true;
        }

        static void Place(Vector3 world, Transform parent)
        {
            var t = DrawTarget.Current();
            if (t.IsPlan)
            {
                var copy = planTemplate != null ? JsonUtility.FromJson<PlanColumn>(JsonUtility.ToJson(planTemplate)) : ColumnOps.Settings(Section, Preset);
                PlanDraw.Write(t, "Place Column", world, (q, d, level) =>
                {
                    var l = d.transform.InverseTransformPoint(world);
                    return BuildingPlanOps.AddColumn(q, picked.IsNone ? level : picked, new Vector2(l.x, l.z), JsonUtility.FromJson<PlanColumn>(JsonUtility.ToJson(copy)));
                });
                return;
            }
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            BuilderColumn c;
            Vector3 local = parent != null ? parent.InverseTransformPoint(world) : world;
            if (template != null)
            {
                c = ColumnOps.Create(template.section, ColumnPreset.Plain, parent, local, template.name);
                EditorUtility.CopySerialized(template, c);
                c.signature = "";
                c.transform.localRotation = template.transform.parent == parent ? template.transform.localRotation : Quaternion.identity;
                BuilderSystem.Refresh(c, true);
            }
            else c = ColumnOps.Create(Section, Preset, parent, local);
            Undo.SetCurrentGroupName("Place Column");
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = c.gameObject;
        }
    }
}
