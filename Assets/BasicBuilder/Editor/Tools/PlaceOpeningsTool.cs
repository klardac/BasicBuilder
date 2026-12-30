using System.Collections.Generic;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view tool: click on a Basic Builder wall to add an opening there — a plain hole, or a window /
    /// door prefab. The opening is put under the wall, centred in its thickness and facing the clicked side;
    /// a door stands on the wall's bottom, a window gets the sill height.
    /// </summary>
    [EditorTool("Place Openings")]
    internal sealed class PlaceOpeningsTool : EditorTool
    {
        const string P = "BasicBuilder.Place.";
        static GUIContent icon;
        Rect panel;

        internal struct Hover
        {
            public bool valid;
            public BuilderWall wall;
            public BuilderSystem.WallInfo info;
            public float s, y;
            public int side;
        }

        Hover hover;
        PlanHover planHover; // a 3.0 wall nearer than any 2.x one

        public override GUIContent toolbarIcon =>
            icon ??= new GUIContent(EditorGUIUtility.IconContent("d_Prefab Icon").image, "Place Openings (Basic Builder)\nClick on a wall to add a window, door or niche.");

        internal static GameObject Prefab
        {
            get
            {
                string guid = EditorPrefs.GetString(P + "Prefab", "");
                return string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            }
            set => EditorPrefs.SetString(P + "Prefab", value != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)) : "");
        }

        static OpeningKind Kind { get => (OpeningKind)EditorPrefs.GetInt(P + "Kind", 0); set => EditorPrefs.SetInt(P + "Kind", (int)value); }
        static OpeningShape Shape { get => (OpeningShape)EditorPrefs.GetInt(P + "Shape", 0); set => EditorPrefs.SetInt(P + "Shape", (int)value); }
        static float Width { get => EditorPrefs.GetFloat(P + "Width", 1.2f); set => EditorPrefs.SetFloat(P + "Width", Mathf.Max(0.1f, value)); }
        static float Height { get => EditorPrefs.GetFloat(P + "Height", 1.4f); set => EditorPrefs.SetFloat(P + "Height", Mathf.Max(0.1f, value)); }
        static float Sill { get => EditorPrefs.GetFloat(P + "Sill", 0.9f); set => EditorPrefs.SetFloat(P + "Sill", Mathf.Max(0f, value)); }
        static float Step { get => EditorPrefs.GetFloat(P + "Step", 0.25f); set => EditorPrefs.SetFloat(P + "Step", Mathf.Max(0f, value)); }
        // more than one: a row along the wall (a live array), or the wall filled between margins
        static readonly string[] Repeats = { "One", "Row", "Fill Wall" };
        static int Repeat { get => EditorPrefs.GetInt(P + "Repeat", 0); set => EditorPrefs.SetInt(P + "Repeat", value); }
        static int RepeatCount { get => EditorPrefs.GetInt(P + "RepeatCount", 4); set => EditorPrefs.SetInt(P + "RepeatCount", Mathf.Max(1, value)); }
        static float RepeatSpacing { get => EditorPrefs.GetFloat(P + "RepeatSpacing", 2f); set => EditorPrefs.SetFloat(P + "RepeatSpacing", Mathf.Max(0.1f, value)); }
        static float RepeatMargin { get => EditorPrefs.GetFloat(P + "RepeatMargin", 1f); set => EditorPrefs.SetFloat(P + "RepeatMargin", Mathf.Max(0f, value)); }

        /// <summary>The placed opening's copies, as the panel's Repeat says (an array: change it in the inspector after).</summary>
        static void AddRepeat(GameObject go)
        {
            if (Repeat == 0 || go == null) return;
            var a = Undo.AddComponent<BuilderArray>(go);
            a.mode = Repeat == 1 ? ArrayMode.Line : ArrayMode.FillWall;
            a.count = RepeatCount;
            a.spacing = RepeatSpacing;
            a.startMargin = a.endMargin = RepeatMargin;
            a.fitByCount = true;
            BuilderSystem.MarkDirty(go);
        }
        static OpeningStyle Style
        {
            get
            {
                string guid = EditorPrefs.GetString(P + "Style", "");
                return string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<OpeningStyle>(AssetDatabase.GUIDToAssetPath(guid));
            }
            set => EditorPrefs.SetString(P + "Style", value != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)) : "");
        }
        static bool GenerateModel { get => EditorPrefs.GetBool(P + "Model", false); set => EditorPrefs.SetBool(P + "Model", value); }

        /// <summary>Starts the tool with a style.</summary>
        public static void Use(OpeningStyle style)
        {
            Style = style;
            ToolManager.SetActiveTool<PlaceOpeningsTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        /// <summary>Starts the tool with an opening prefab (a library window or door).</summary>
        public static void Use(GameObject prefab)
        {
            Style = null;
            Prefab = prefab;
            ToolManager.SetActiveTool<PlaceOpeningsTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        static bool Trim { get => EditorPrefs.GetBool(P + "Trim", false); set => EditorPrefs.SetBool(P + "Trim", value); }
        static bool AddSill { get => EditorPrefs.GetBool(P + "SillOn", false); set => EditorPrefs.SetBool(P + "SillOn", value); }

        public static void Activate()
        {
            if (!BuilderToolRouter.Allow(Capability.PlaceOpening, "Openings")) return;
            if (Selection.activeObject is GameObject go && EditorUtility.IsPersistent(go)) Prefab = go;
            ToolManager.SetActiveTool<PlaceOpeningsTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        /// <summary>M10.7: the wall toolbar's +Door / +Window: that kind at its usual size, with its model (a door with its leaf).</summary>
        public static void Activate(OpeningKind kind)
        {
            Style = null;
            Prefab = null;
            Kind = kind;
            GenerateModel = kind != OpeningKind.Niche;
            if (kind == OpeningKind.Door) { Width = 0.9f; Height = 2.1f; }
            else if (kind == OpeningKind.Window) { Width = 1.2f; Height = 1.4f; Sill = 0.9f; }
            Activate();
        }

        public override void OnActivated() => BuilderToolRouter.Guard(Capability.PlaceOpening, "Openings");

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
                var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                bool free = !e.alt && !panel.Contains(e.mousePosition);
                float legacy = float.MaxValue;
                hover.valid = free && PickWall(ray, out hover, out legacy);
                planHover.valid = free && PlanOpeningPlace.Pick(ray, out planHover) && (!hover.valid || planHover.distance < legacy);
                if (planHover.valid) hover.valid = false;
                if (e.type != EventType.MouseDown) view.Repaint();
            }
            if (planHover.valid) { OnPlanWall(e); return; }
            if (!hover.valid) return;

            Pose(hover, out float s, out float v0, out float w, out float h);
            if (e.type == EventType.Repaint) Preview(hover, s, v0, w, h);
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                Place(hover, s, v0);
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }

        // a 3.0 wall under the mouse: the same settings, into its plan (one Undo step), nothing made before the click
        void OnPlanWall(Event e)
        {
            var h = planHover;
            Settings(out var kind, out var shape, out float w, out float ht);
            var style = Style;
            var preset = style == null && Prefab != null ? Prefab.GetComponent<BuilderOpening>() : null;
            float sill = style != null ? style.sillHeight : preset != null ? preset.placeHeight : Sill;
            PlanOpeningPlace.Pose(h, kind, w, sill, Step, out float along, out float bottom);
            string why = PlanOpeningPlace.Check(h, along, w, ht, bottom);
            // your own model (a prefab with no opening settings): the hole is sized to it, as on 2.x walls
            var own = style == null && Prefab != null && preset == null ? Prefab : null;
            if (own != null)
            {
                var size = PlanOpeningPlace.Size(own);
                w = size.x; ht = size.y;
                PlanOpeningPlace.Pose(h, kind, w, sill, Step, out along, out bottom);
                why = PlanOpeningPlace.Check(h, along, w, ht, bottom);
            }
            // M7.8: a row (or the side filled): ordinary openings, each checked
            // M7.9b: Fill Wall: one opening and its Fill Wall array (they are previewed where it puts them)
            var alongs = Repeat == 0 ? new List<float> { along } : PlanOpeningPlace.Row(h, Repeat == 2, RepeatCount, along, RepeatSpacing, RepeatMargin, w);
            bool fill = Repeat == 2;
            if (why == null) foreach (float s in alongs) if ((why = PlanOpeningPlace.Check(h, s, w, ht, bottom)) != null) break;
            if (why == null && Repeat != 0)
                for (int a = 0; a < alongs.Count && why == null; a++)
                    for (int b = a + 1; b < alongs.Count; b++)
                        if (Mathf.Abs(alongs[a] - alongs[b]) < w) { why = "The openings would overlap: more spacing, or fewer."; break; }
            if (e.type == EventType.Repaint) foreach (float s in alongs) PlanOpeningPlace.Preview(h, s, bottom, w, ht, why);
            if (e.type != EventType.MouseDown || e.button != 0 || e.alt) return;
            GUIUtility.hotControl = 0;
            e.Use();
            if (why != null) { BuilderToolRouter.Refuse(why); return; }
            if (!BuilderToolRouter.Confirm(h.data, Capability.PlaceOpening, "Openings")) return;
            bool trim = Trim, addSill = AddSill, model = GenerateModel;
            if (fill && own != null) { BuilderToolRouter.Refuse("A wall is filled with generated openings or holes: your own model is placed one at a time."); return; }
            int group = Undo.GetCurrentGroup();
            var made = PlanOpeningPlace.Place(h, kind, fill ? new List<float> { alongs[0] } : alongs, w, ht, bottom, o =>
            {
                if (style != null) return PlanOpeningPlace.From(style, o);
                if (preset != null) return PlanOpeningPlace.From(preset, o);
                o.shape = shape;
                o.trim = trim;
                o.sill = addSill && kind == OpeningKind.Window;
                // Model on: a generated window or door; off: the hole alone (a door without one is a passage)
                if (own != null) { o.fill = OpeningFill.Prefab; o.prefab = own; }
                else if (model && kind != OpeningKind.Niche) { o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(kind); }
                return o;
            });
            if (made.Count == 0) { BuilderToolRouter.Refuse("That would break the building's plan, so nothing was placed."); return; }
            if (fill)
            {
                var id0 = made[0];
                int count = RepeatCount; float margin = RepeatMargin;
                PlanFields.Commit(h.data, "Fill Wall", q =>
                {
                    var arr = BuildingPlanOps.Array(q, BuildingPlanOps.AddArray(q, new[] { id0 }, count, Vector3.zero));
                    arr.type = ArrayType.FillWall; arr.fitByCount = true; arr.startMargin = arr.endMargin = margin; arr.step = Vector3.zero;
                });
                Undo.CollapseUndoOperations(group + 1);
            }
            foreach (var id in made)
            {
                var placed = h.data.Plan.openings.Find(x => x.id == id);
                if (placed.fill == OpeningFill.Prefab) PlanOpeningPlace.Instance(h.data, id, placed.prefab);
            }
        }

        void DrawPanel(SceneView view)
        {
            Handles.BeginGUI();
            panel = new Rect(10, view.position.height - 272, 300, 240);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Place Openings", EditorStyles.boldLabel);
            Style = (OpeningStyle)EditorGUILayout.ObjectField(new GUIContent("Style", "A saved window or door (Tools > Basic Builder > Styles). Overrides the settings below."), Style, typeof(OpeningStyle), false);
            using (new EditorGUI.DisabledScope(Style != null))
                Prefab = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Prefab (optional)", "Your own window or door: the hole is sized to it."), Prefab, typeof(GameObject), false);
            var preset = Prefab != null ? Prefab.GetComponent<BuilderOpening>() : null;
            using (new EditorGUI.DisabledScope(preset != null || Style != null))
            {
                Kind = (OpeningKind)EditorGUILayout.EnumPopup(new GUIContent("Kind", "Window, door or niche."), Kind);
                Shape = (OpeningShape)EditorGUILayout.EnumPopup(new GUIContent("Shape", "Rectangle, arch or circle."), Shape);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUIUtility.labelWidth = 50;
                    Width = EditorGUILayout.FloatField(new GUIContent("Width", "Width of new holes (m)."), Width);
                    Height = EditorGUILayout.FloatField(new GUIContent("Height", "Height of new holes (m)."), Height);
                    EditorGUIUtility.labelWidth = 0;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    Trim = EditorGUILayout.ToggleLeft("Trim", Trim, GUILayout.Width(80));
                    using (new EditorGUI.DisabledScope(Kind != OpeningKind.Window))
                        AddSill = EditorGUILayout.ToggleLeft("Sill", AddSill, GUILayout.Width(80));
                    using (new EditorGUI.DisabledScope(Prefab != null))
                        GenerateModel = EditorGUILayout.ToggleLeft(new GUIContent("Model", "Generate a frame with glass (or a door leaf)."), GenerateModel, GUILayout.Width(80));
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUIUtility.labelWidth = 50;
                using (new EditorGUI.DisabledScope(Style != null))
                    Sill = EditorGUILayout.FloatField(new GUIContent("Sill", "Height of a window's bottom above the floor (m)."), Sill);
                Step = EditorGUILayout.FloatField(new GUIContent("Step", "Snap step along the wall (m). 0 = no snapping."), Step);
                EditorGUIUtility.labelWidth = 0;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUIUtility.labelWidth = 50;
                Repeat = EditorGUILayout.Popup(new GUIContent("Repeat", "One opening, a row of them a spacing apart, or the wall filled between margins (an array: change it in the inspector after)."), Repeat, Repeats);
                using (new EditorGUI.DisabledScope(Repeat == 0))
                    RepeatCount = EditorGUILayout.IntField(new GUIContent("Count", "How many, the clicked one included."), RepeatCount);
                EditorGUIUtility.labelWidth = 0;
            }
            if (Repeat != 0)
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUIUtility.labelWidth = 50;
                    if (Repeat == 1) RepeatSpacing = EditorGUILayout.FloatField(new GUIContent("Spacing", "From one opening's middle to the next (m)."), RepeatSpacing);
                    else RepeatMargin = EditorGUILayout.FloatField(new GUIContent("Margin", "From each end of the straight stretch of wall to the nearest opening's edge (m)."), RepeatMargin);
                    EditorGUIUtility.labelWidth = 0;
                }
            GUILayout.Label("Click a wall: place   Esc / right click: exit   (Step: snap along the wall, 0 = off)", EditorStyles.wordWrappedMiniLabel);
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        internal static bool PickWall(Ray worldRay, out Hover h) => PickWall(worldRay, out h, out _);

        /// <summary>The nearest 2.x wall face under a world ray, and its world distance.</summary>
        internal static bool PickWall(Ray worldRay, out Hover h, out float best)
        {
            h = default;
            best = float.MaxValue;
            foreach (var w in UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuilderWall>())
            {
                if (w.points.Count < 2 || !w.isActiveAndEnabled) continue;
                var info = BuilderSystem.Describe(w);
                var t = w.transform;
                var ray = new Ray(t.InverseTransformPoint(worldRay.origin), t.InverseTransformDirection(worldRay.direction));
                if (!info.path.Raycast(ray, info.XFront, info.XBack, info.Bottom, info.Top, out float s, out float y, out int side, out float dist)) continue;
                float worldDist = (t.TransformPoint(ray.GetPoint(dist)) - worldRay.origin).magnitude;
                if (worldDist >= best) continue;
                best = worldDist;
                h = new Hover { valid = true, wall = w, info = info, s = s, y = y, side = side };
            }
            return h.valid;
        }

        static void Settings(out OpeningKind kind, out OpeningShape shape, out float w, out float h)
        {
            var style = Style;
            if (style != null) { kind = style.kind; shape = style.shape; w = style.width; h = style.height; return; }
            var preset = Prefab != null ? Prefab.GetComponent<BuilderOpening>() : null;
            if (preset != null) { kind = preset.kind; shape = preset.shape; w = preset.width; h = preset.height; }
            else { kind = Kind; shape = Shape; w = Width; h = Height; }
        }

        static void Pose(Hover hv, out float s, out float v0, out float w, out float h)
        {
            Settings(out var kind, out _, out w, out h);
            var preset = Style == null && Prefab != null ? Prefab.GetComponent<BuilderOpening>() : null;
            float sill = Style != null ? Style.sillHeight : preset != null ? preset.placeHeight : Sill;
            Pose(hv, kind, w, h, sill, Step, out s, out v0);
        }

        /// <summary>Where an opening goes on the wall under the mouse (also for openings dropped onto walls).</summary>
        internal static void Pose(Hover hv, OpeningKind kind, float w, float h, float sill, float step, out float s, out float v0)
        {
            s = hv.s;
            if (step > 0f) s = Mathf.Round(s / step) * step;
            float L = hv.info.path.Length;
            if (!hv.info.path.closed) s = Mathf.Clamp(s, w * 0.5f + 0.03f, Mathf.Max(w * 0.5f + 0.03f, L - w * 0.5f - 0.03f));
            v0 = kind == OpeningKind.Door ? hv.info.Bottom : kind == OpeningKind.Window ? hv.info.Bottom + sill : hv.y - h * 0.5f;
        }

        static void Preview(Hover hv, float s, float v0, float w, float h)
        {
            var path = hv.info.path;
            float x = hv.side > 0 ? hv.info.XFront : hv.info.XBack;
            var pts = new[]
            {
                path.Position(s - w * 0.5f, x, v0), path.Position(s + w * 0.5f, x, v0),
                path.Position(s + w * 0.5f, x, v0 + h), path.Position(s - w * 0.5f, x, v0 + h), path.Position(s - w * 0.5f, x, v0),
            };
            using (new Handles.DrawingScope(new Color(0.3f, 1f, 0.45f, 1f), hv.wall.transform.localToWorldMatrix))
            {
                Handles.DrawAAPolyLine(3f, pts);
                Handles.Label(pts[3], $" {w:0.00} x {h:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }

        static void Place(Hover hv, float s, float v0)
        {
            Settings(out var kind, out var shape, out float w, out float h);
            var wall = hv.wall;
            var style = Style;
            var prefab = style != null ? (style.model == StyleModel.Prefab ? style.prefab : null) : Prefab;
            if (style == null && prefab != null && prefab.GetComponent<BuilderOpening>() != null) { AddRepeat(PlacePrefab(prefab, hv, s, v0)); return; }
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            GameObject go;
            if (prefab != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wall.gameObject.scene);
                Undo.RegisterCreatedObjectUndo(go, "Place Opening");
                OpeningOps.DisableBasicCutter(go);
            }
            else
            {
                go = new GameObject(kind == OpeningKind.Door ? "Door" : kind == OpeningKind.Niche ? "Niche" : "Window");
                Undo.RegisterCreatedObjectUndo(go, "Place Opening");
            }
            Undo.SetTransformParent(go.transform, wall.transform, "Place Opening");
            var o = go.GetComponent<BuilderOpening>();
            if (o == null)
            {
                o = Undo.AddComponent<BuilderOpening>(go);
                o.kind = kind;
                o.shape = shape;
                o.width = w;
                o.height = h;
                o.trim = Trim;
                o.sill = AddSill && kind == OpeningKind.Window;
                if (style != null) StyleOps.Apply(style, o);
                else if (prefab == null && GenerateModel) OpeningOps.AddModel(o);
                if (prefab != null) OpeningOps.FitToModel(o);
            }
            Undo.RecordObject(o, "Place Opening");
            o.faceBack = hv.side < 0;
            float y = kind == OpeningKind.Door ? hv.info.Bottom - o.holeOffset.y : v0 - o.holeOffset.y;
            go.transform.position = wall.transform.TransformPoint(hv.info.path.Position(s, hv.info.spec.offset, y));
            BuilderSystem.Refresh(wall);
            Undo.SetCurrentGroupName("Place Opening");
            AddRepeat(go);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
        }

        /// <summary>A ready opening prefab (a window or door with its <see cref="BuilderOpening"/>) on the wall. One undo step.</summary>
        internal static GameObject PlacePrefab(GameObject prefab, Hover hv, float s, float v0)
        {
            var wall = hv.wall;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wall.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(go, "Place Opening");
            OpeningOps.DisableBasicCutter(go);
            Undo.SetTransformParent(go.transform, wall.transform, "Place Opening");
            var o = go.GetComponent<BuilderOpening>();
            Undo.RecordObject(o, "Place Opening");
            o.faceBack = hv.side < 0;
            go.transform.position = wall.transform.TransformPoint(hv.info.path.Position(s, hv.info.spec.offset, v0 - o.holeOffset.y));
            BuilderSystem.Refresh(wall);
            var model = go.GetComponent<BuilderOpeningModel>();
            if (model != null) BuilderSystem.Refresh(model, true);
            Undo.SetCurrentGroupName("Place " + prefab.name);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            return go;
        }
    }
}
