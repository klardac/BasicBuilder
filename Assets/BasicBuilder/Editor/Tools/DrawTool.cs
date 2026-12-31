using System.Collections.Generic;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view tool: click corners on the active level to draw a wall line, a floor outline or a railing.
    /// Click the first corner (or press Enter / double-click) to finish; Backspace removes the last corner,
    /// Esc cancels. Corners snap to the grid (hold Ctrl for free placement, Shift for 45 degree steps).
    /// </summary>
    [EditorTool("Draw Walls, Floors and Railings")]
    internal sealed class DrawTool : EditorTool
    {
        internal enum Mode { Walls = 0, Floor = 1, Railing = 2, Room = 3, House = 4, Stairs = 5 }

        const string ModePref = "BasicBuilder.Draw.Mode";
        const string ThicknessPref = "BasicBuilder.Draw.Thickness";
        const string FloorPref = "BasicBuilder.Draw.FloorUnderRoom";

        static GUIContent icon;
        readonly List<Vector3> points = new List<Vector3>();
        Vector3 hover;
        bool hoverValid;
        DrawSnap.Result snapped;
        Rect panel;
        double lastClick;
        /// <summary>A length being typed (Enter places the next corner that far towards the mouse).</summary>
        string typed = "";

        internal static Mode CurrentMode
        {
            get => (Mode)EditorPrefs.GetInt(ModePref, 0);
            set => EditorPrefs.SetInt(ModePref, (int)value);
        }

        static float Thickness
        {
            get => EditorPrefs.GetFloat(ThicknessPref, BuilderSettings.instance.wallThickness);
            set => EditorPrefs.SetFloat(ThicknessPref, Mathf.Max(0.01f, value));
        }

        internal static WallStyle Style
        {
            get
            {
                string guid = EditorPrefs.GetString("BasicBuilder.Draw.WallStyle", "");
                return string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<WallStyle>(AssetDatabase.GUIDToAssetPath(guid));
            }
            set => EditorPrefs.SetString("BasicBuilder.Draw.WallStyle", value != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)) : "");
        }

        /// <summary>The material for what is drawn (walls' front, floors' top, railings): a material or a texture.</summary>
        static Object Surface
        {
            get
            {
                string guid = EditorPrefs.GetString("BasicBuilder.Draw.Surface", "");
                return string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(guid));
            }
            set => EditorPrefs.SetString("BasicBuilder.Draw.Surface", value != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)) : "");
        }

        static Material SurfaceMaterial => Surface is Material m ? m : StyleOps.MaterialFor(Surface as Texture2D);

        static int HouseFloors { get => EditorPrefs.GetInt("BasicBuilder.House.Floors", 2); set => EditorPrefs.SetInt("BasicBuilder.House.Floors", Mathf.Clamp(value, 1, 3)); }
        static float HouseThickness { get => EditorPrefs.GetFloat("BasicBuilder.House.Thickness", 0.2f); set => EditorPrefs.SetFloat("BasicBuilder.House.Thickness", Mathf.Max(0.05f, value)); }
        static int HouseTheme { get => EditorPrefs.GetInt("BasicBuilder.House.Theme", 0); set => EditorPrefs.SetInt("BasicBuilder.House.Theme", value); }

        /// <summary>A rectangle by two corners: a room.</summary>
        static bool TwoCorners => CurrentMode == Mode.Room || CurrentMode == Mode.Stairs;

        static StairPreset StairsKind { get => (StairPreset)EditorPrefs.GetInt("BasicBuilder.Draw.Stairs", 0); set => EditorPrefs.SetInt("BasicBuilder.Draw.Stairs", (int)value); }

        // two points of stairs: their foot and the way up, apart
        static bool Fits(Vector3 a, Vector3 b) => CurrentMode == Mode.Stairs ? (b - a).sqrMagnitude > 0.09f : RoomFits(a, b);

        // where the drawing goes (a 2.x level, a 3.0 building, a new building), worked out each pass; and where it was started
        static DrawTarget target, started;

        static bool FloorUnderRoom
        {
            get => EditorPrefs.GetBool(FloorPref, true);
            set => EditorPrefs.SetBool(FloorPref, value);
        }

        public override GUIContent toolbarIcon =>
            icon ??= new GUIContent(EditorGUIUtility.IconContent("d_editicon.sml").image, "Draw Walls, Floors and Railings (Basic Builder)");

        /// <summary>What a mode needs of the system, and its name in messages.</summary>
        internal static (Capability need, string what) Needs(Mode mode) => mode switch
        {
            Mode.Floor => (Capability.DrawFloor, "Floors"),
            Mode.Railing => (Capability.DrawRailing, "Railings"),
            Mode.Room => (Capability.CreateRoom, "Rooms"),
            Mode.Stairs => (Capability.AddStairs, "Stairs"),
            Mode.House => (Capability.CreateHouse, "Houses"),
            _ => (Capability.DrawWall, "Walls"),
        };

        public static void Activate(Mode mode)
        {
            var (need, what) = Needs(mode);
            if (!BuilderToolRouter.Allow(need, what)) return;
            CurrentMode = mode;
            ToolManager.SetActiveTool<DrawTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        public override void OnActivated()
        {
            points.Clear(); typed = "";
            var (need, what) = Needs(CurrentMode);
            BuilderToolRouter.Guard(need, what); // started from Unity's Tools overlay, not a Basic Builder button
        }

        public override void OnWillBeDeactivated() { points.Clear(); typed = ""; PlanHousePreview.Cancel(); }

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view)) return;
            var e = Event.current;
            DrawPanel(view);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            Retarget();
            float floorY = target.floorY;
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.MouseDown)
            {
                hoverValid = !panel.Contains(e.mousePosition) && Pick(e.mousePosition, floorY, e, out hover);
                if (e.type != EventType.MouseDown) view.Repaint();
            }

            // a right click (without dragging the view) finishes what is drawn, if it is enough, and leaves the tool
            if (e.type == EventType.ContextClick)
            {
                if (points.Count >= (CurrentMode == Mode.Floor ? 3 : 2)) Finish(CurrentMode == Mode.Floor);
                points.Clear();
                typed = "";
                ToolManager.RestorePreviousPersistentTool();
                e.Use();
                return;
            }

            // a 3.0 house drawn and waiting (M5.5): Enter makes it, Esc leaves it; clicks go to the panel
            if (PlanHousePreview.Active)
            {
                if (CurrentMode != Mode.House) PlanHousePreview.Cancel();
                else
                {
                    if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { PlanHousePreview.Finished(PlanHousePreview.Create()); e.Use(); }
                    else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { PlanHousePreview.Cancel(); e.Use(); }
                    else if (e.type == EventType.MouseDown && e.button == 0 && !panel.Contains(e.mousePosition)) e.Use();
                    if (e.type == EventType.Repaint) PlanHousePreview.Draw();
                    return;
                }
            }

            if (e.type == EventType.KeyDown)
            {
                char ch = e.character;
                // a room has two sizes: it is drawn with its corners only
                if (points.Count > 0 && !TwoCorners && (char.IsDigit(ch) || ch == '.' || ch == ',') && !e.control && !e.alt)
                {
                    typed += ch == ',' ? '.' : ch;
                    e.Use();
                    view.Repaint();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    Escape();
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Backspace && typed.Length > 0) { typed = typed.Substring(0, typed.Length - 1); e.Use(); }
                else if (e.keyCode == KeyCode.Backspace && points.Count > 0) { points.RemoveAt(points.Count - 1); e.Use(); }
                else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && typed.Length > 0)
                {
                    PlaceTyped();
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Finish(CurrentMode == Mode.Floor); e.Use(); }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && hoverValid)
            {
                if (points.Count == 0) started = target;
                bool closesLoop = points.Count >= 3 && (HandleUtility.WorldToGUIPoint(points[0]) - e.mousePosition).magnitude < 12f;
                bool doubleClick = EditorApplication.timeSinceStartup - lastClick < 0.3 && points.Count >= 2;
                lastClick = EditorApplication.timeSinceStartup;
                if (TwoCorners)
                {
                    // a room: two opposite corners
                    if (points.Count == 0) points.Add(hover);
                    else if (Fits(points[0], hover)) { points.Add(hover); Finish(true); }
                    // M10.9: it said nothing (a stale thick wall made every small room "not fit")
                    else if (CurrentMode == Mode.Room) SceneView.lastActiveSceneView?.ShowNotification(new GUIContent($"Too small for its walls: more than {2f * (Style != null ? Style.thickness : Thickness) + 0.3f:0.##} m both ways (Wall Thickness {(Style != null ? Style.thickness : Thickness):0.##} m)."));
                }
                else if (closesLoop) Finish(true);
                else if (doubleClick) Finish(CurrentMode == Mode.Floor);
                else if (points.Count == 0 || (points[points.Count - 1] - hover).sqrMagnitude > 1e-8f) points.Add(hover);
                GUIUtility.hotControl = 0;
                e.Use();
            }

            if (e.type == EventType.Repaint) DrawPreview();
        }

        /// <summary>The next corner at the typed length from the last one, towards the mouse.</summary>
        void PlaceTyped()
        {
            if (!float.TryParse(typed, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float len) || len <= 1e-4f || points.Count == 0)
            {
                typed = "";
                return;
            }
            Vector3 last = points[points.Count - 1];
            Vector3 dir = hoverValid ? hover - last : points.Count > 1 ? last - points[points.Count - 2] : Vector3.right;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) dir = Vector3.right;
            points.Add(last + dir.normalized * len);
            typed = "";
        }

        bool Pick(Vector2 mouse, float y, Event e, out Vector3 p)
        {
            p = default;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            var plane = new Plane(Vector3.up, new Vector3(0, y, 0));
            if (!plane.Raycast(ray, out float t)) return false;
            p = ray.GetPoint(t);
            Vector3 raw = p;
            snapped = default;
            if (e.shift && points.Count > 0 && CurrentMode != Mode.House)
            {
                // 45 degree steps from the last corner
                Vector3 last = points[points.Count - 1], d = p - last;
                float ang = Mathf.Round(Mathf.Atan2(d.z, d.x) / (Mathf.PI / 4f)) * (Mathf.PI / 4f);
                float len = new Vector2(d.x, d.z).magnitude;
                if (!BasicBuilderWindow.Free(e)) len = Mathf.Round(len / BuilderSettings.instance.SafeGrid) * BuilderSettings.instance.SafeGrid;
                p = last + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * len;
            }
            else if (!BasicBuilderWindow.Free(e))
            {
                // snap in the parent's space (the building may be rotated; a house makes a building of its own)
                var parent = CurrentMode == Mode.House ? null : target.frame;
                float g = BuilderSettings.instance.SafeGrid;
                Vector3 local = parent != null ? parent.InverseTransformPoint(p) : p;
                local.x = Mathf.Round(local.x / g) * g;
                local.z = Mathf.Round(local.z / g) * g;
                p = parent != null ? parent.TransformPoint(local) : local;
                p.y = y; raw.y = y;
                // the walls on this floor: their corners, middles and lines, and corners in line
                var corners = new List<Vector3>();
                var sides = new List<(Vector3, Vector3)>();
                DrawSnap.Collect(y, corners, sides);
                snapped = DrawSnap.Apply(p, raw, corners, sides, points,
                    parent != null ? parent.right : Vector3.right, parent != null ? parent.forward : Vector3.forward);
                p = snapped.p;
            }
            if (CurrentMode == Mode.House && points.Count > 0)
            {
                // a house's corners are square: along X or Z from the last corner. M10.9: the second corner only when it is
                // near an axis (within about 15°); away from both it is the opposite corner of a rectangle (two corners and
                // Enter), which the axis lock made impossible
                Vector3 last = points[points.Count - 1];
                float dx = Mathf.Abs(p.x - last.x), dz = Mathf.Abs(p.z - last.z);
                if (points.Count > 1 || dz < dx * 0.27f || dx < dz * 0.27f) { if (dx > dz) p.z = last.z; else p.x = last.x; }
            }
            p.y = y;
            return true;
        }

        void DrawPreview()
        {
            var col = CurrentMode == Mode.Walls || TwoCorners ? new Color(1f, 0.6f, 0.15f, 1f) : CurrentMode == Mode.Railing ? new Color(0.85f, 0.55f, 1f, 1f) : new Color(0.3f, 0.75f, 1f, 1f);
            var line = new List<Vector3>(points);
            if (hoverValid) line.Add(hover);
            if (CurrentMode == Mode.Room && line.Count == 2) line = Rectangle(line[0], line[1]);
            if (CurrentMode == Mode.House && line.Count == 2 && points.Count == 1) line = Square(line[0], line[1]);
            if ((CurrentMode == Mode.Floor || CurrentMode == Mode.House) && line.Count >= 3) line.Add(line[0]);
            Handles.color = col;
            if (line.Count >= 2) Handles.DrawAAPolyLine(4f, line.ToArray());
            foreach (var p in points)
                Handles.DotHandleCap(0, p, Quaternion.identity, HandleUtility.GetHandleSize(p) * 0.04f, EventType.Repaint);
            if (points.Count >= 3)
            {
                Handles.color = Color.yellow;
                Handles.DrawWireDisc(points[0], Vector3.up, HandleUtility.GetHandleSize(points[0]) * 0.12f);
            }
            if (hoverValid)
            {
                if (snapped.guides != null)
                {
                    Handles.color = new Color(0.4f, 0.9f, 1f, 0.9f);
                    foreach (var (from, to) in snapped.guides) Handles.DrawDottedLine(from, to, 3f);
                }
                if (snapped.what != null)
                {
                    Handles.color = new Color(0.4f, 0.9f, 1f, 1f);
                    Handles.DrawWireDisc(hover, Vector3.up, HandleUtility.GetHandleSize(hover) * 0.1f);
                    Handles.Label(hover + Vector3.up * HandleUtility.GetHandleSize(hover) * 0.15f, snapped.what, EditorStyles.whiteMiniLabel);
                }
                Handles.color = Color.white;
                Handles.DrawWireDisc(hover, Vector3.up, HandleUtility.GetHandleSize(hover) * 0.06f);
                if (points.Count > 0)
                {
                    float len = (hover - points[points.Count - 1]).magnitude;
                    string text = typed.Length > 0 ? $"{typed}_ m  (Enter)" : Units.Length(len);
                    if (CurrentMode == Mode.Room)
                    {
                        var parent = target.frame;
                        var d = parent != null ? parent.InverseTransformVector(hover - points[0]) : hover - points[0];
                        text = $"{Units.Length(Mathf.Abs(d.x))} × {Units.Length(Mathf.Abs(d.z))}";
                    }
                    Handles.Label((hover + points[points.Count - 1]) * 0.5f, text, EditorStyles.whiteBoldLabel);
                }
            }
        }

        void DrawPanel(SceneView view)
        {
            Handles.BeginGUI();
            panel = ContextToolbar.ToolPanel(view, 320, panelHeight);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Draw Walls, Floors and Railings", EditorStyles.boldLabel);
            CurrentMode = (Mode)GUILayout.Toolbar((int)CurrentMode, new[] { "Walls", "Floor", "Railing", "Room", "House", "Stairs" });
            if (CurrentMode == Mode.Stairs)
            {
                StairsKind = (StairPreset)EditorGUILayout.EnumPopup(new GUIContent("Kind", "Straight, or two flights turning on a landing."), StairsKind);
                GUILayout.Label("Click their foot, then the way up: stairs up to the next level (they follow its height), with a railing on their right. Plan 3.0 buildings.", EditorStyles.wordWrappedMiniLabel);
            }
            if (CurrentMode == Mode.House)
            {
                HouseFloors = EditorGUILayout.IntSlider(new GUIContent("Storeys", "With more than one, stairs go up from the hall."), HouseFloors, 1, 3);
                HouseThickness = EditorGUILayout.FloatField(new GUIContent("Wall Thickness (m)", "Every wall's, inside and out."), HouseThickness);
                var names = System.Array.ConvertAll(Library.Themes, d => d.name);
                HouseTheme = EditorGUILayout.Popup(new GUIContent("Theme", "Materials, doors and windows."), Mathf.Clamp(HouseTheme, 0, names.Length - 1), names);
                GUILayout.Label("Click its corners (they turn square); click the first one or press Enter to close it. Two opposite corners and Enter: a rectangle. " +
                                "Its front faces the camera. Drag the House's corners after to change it.", EditorStyles.wordWrappedMiniLabel);
                PlanHousePreview.Panel();
            }
            if (CurrentMode == Mode.Room)
            {
                using (new EditorGUI.DisabledScope(Style != null))
                    Thickness = EditorGUILayout.FloatField(new GUIContent("Wall Thickness (m)", "Thickness of the walls you draw."), Thickness);
                RoofOnRoom = EditorGUILayout.ToggleLeft("Add a roof", RoofOnRoom);
                GUILayout.Label("Click two opposite corners: a room with walls (inside the corners), a floor" + (RoofOnRoom ? " and a roof." : ".") +
                                " Move it with its blue square onto another room's wall to share it.", EditorStyles.wordWrappedMiniLabel);
            }
            if (CurrentMode == Mode.Walls)
            {
                Style = (WallStyle)EditorGUILayout.ObjectField(new GUIContent("Style", "A saved wall (Tools > Basic Builder > Styles)."), Style, typeof(WallStyle), false);
                using (new EditorGUI.DisabledScope(Style != null))
                    Thickness = EditorGUILayout.FloatField(new GUIContent("Thickness (m)", "Thickness of the walls you draw."), Thickness);
                FloorUnderRoom = EditorGUILayout.ToggleLeft("Add a floor when the walls form a room", FloorUnderRoom);
            }
            if (CurrentMode != Mode.House && (CurrentMode != Mode.Walls || Style == null))
            {
                var o = EditorGUILayout.ObjectField(new GUIContent("Material / Texture", "Used for what you draw (a texture gets a material made for it)."), Surface, typeof(Object), false);
                if (o == null || o is Material || o is Texture2D) Surface = o;
            }
            string where;
            if (target.IsPlan)
                where = target.data != null ? $"On {target.data.name} / Level {target.data.Plan.levels.FindIndex(l => l.id == target.level) + 1} (Plan 3.0)" : "No building selected: a new Plan 3.0 building";
            else
            {
                var b = LevelOps.FindBuilding();
                where = b != null && b.ActiveLevel != null ? $"On {b.name} / {b.ActiveLevel.name}" : "No building selected: drawing at height 0";
            }
            var (modeNeed, modeName) = Needs(CurrentMode);
            if (BuilderToolRouter.WhyNotFor(target.IsPlan ? (target.data != null ? BackendKind.Plan : BackendKind.None) : BackendKind.Legacy, modeNeed, modeName) is string off)
                GUILayout.Label(off, EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label(where, EditorStyles.miniLabel);
            GUILayout.Label("Click: corner   Type a length + Enter: exact corner   First corner / Enter: finish   Backspace: undo   Esc / right click: leave   Shift: 45°   Ctrl: free (no grid, no snapping to walls)", EditorStyles.wordWrappedMiniLabel);
            // as high as what is in it
            if (Event.current.type == EventType.Repaint)
            {
                float used = GUILayoutUtility.GetLastRect().yMax + 6f;
                if (Mathf.Abs(used - panelHeight) > 1f) { panelHeight = used; view.Repaint(); }
            }
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        float panelHeight = 168f;

        /// <summary>The axis-aligned rectangle (in the active level's plan) with these opposite corners, closed.</summary>
        internal static List<Vector3> Rectangle(Vector3 a, Vector3 b)
        {
            var parent = target.frame;
            Vector3 la = parent != null ? parent.InverseTransformPoint(a) : a, lb = parent != null ? parent.InverseTransformPoint(b) : b;
            var l = new List<Vector3> { la, new Vector3(lb.x, la.y, la.z), new Vector3(lb.x, la.y, lb.z), new Vector3(la.x, la.y, lb.z) };
            // counter-clockwise in plan (x, z), the way the other tools draw rooms: the walls' fronts face out
            float area = 0f;
            for (int i = 0; i < 4; i++) area += l[i].x * l[(i + 1) % 4].z - l[(i + 1) % 4].x * l[i].z;
            if (area < 0f) l.Reverse();
            var r = l.ConvertAll(p => parent != null ? parent.TransformPoint(p) : p);
            r.Add(r[0]);
            return r;
        }

        /// <summary>The rectangle with these opposite corners along the world's axes (a new building's plan), closed.</summary>
        static List<Vector3> Square(Vector3 a, Vector3 b) =>
            new List<Vector3> { a, new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(a.x, a.y, b.z), a };

        /// <summary>Whether a room (or a house) between these corners has space inside its walls.</summary>
        internal static bool RoomFits(Vector3 a, Vector3 b)
        {
            var r = Rectangle(a, b);
            float t = Style != null ? Style.thickness : Thickness;
            return (r[1] - r[0]).magnitude > 2f * t + 0.3f && (r[2] - r[1]).magnitude > 2f * t + 0.3f;
        }

        /// <summary>A room whose walls' outer faces are on the clicked corners.</summary>
        void FinishRoom()
        {
            if (!Check()) return;
            if (target.IsPlan) { FinishPlan(true); return; }
            var parent = target.frame;
            Vector3 a = parent != null ? parent.InverseTransformPoint(points[0]) : points[0], b = parent != null ? parent.InverseTransformPoint(points[1]) : points[1];
            var style = Style;
            float t = style != null ? style.thickness : Thickness;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var room = RoomLayout.Create(parent, new Vector3((a.x + b.x) * 0.5f, parent != null ? 0f : a.y, (a.z + b.z) * 0.5f), Quaternion.identity,
                Mathf.Abs(b.x - a.x) - 2f * t, Mathf.Abs(b.z - a.z) - 2f * t, t, RoofOnRoom);
            var w = room.GetComponentInChildren<BuilderWall>(true);
            if (w != null)
            {
                if (style != null) StyleOps.Apply(style, w);
                else if (SurfaceMaterial != null) w.frontMaterial = SurfaceMaterial;
            }
            BuilderSystem.MarkDirty(room);
            Undo.SetCurrentGroupName("Draw Room");
            Undo.CollapseUndoOperations(group);
            points.Clear();
            Selection.activeGameObject = room.gameObject;
        }

        /// <summary>
        /// A house inside the clicked corners (two: a rectangle; more: the outline, closed with a square corner if the last
        /// side does not reach the first corner), its front towards the camera.
        /// </summary>
        void FinishHouse()
        {
            var corners = new List<Vector3>(points);
            // M10.9: two corners on one line (Snap puts them there easily) made a flat rectangle, refused as "four corners"
            if (corners.Count == 2 && (Mathf.Abs(corners[0].x - corners[1].x) < 1f || Mathf.Abs(corners[0].z - corners[1].z) < 1f))
            {
                SceneView.lastActiveSceneView?.ShowNotification(new GUIContent("Two corners make a rectangle when they are opposite corners, 1 m apart or more both ways. Or click every corner."));
                return;
            }
            if (corners.Count == 2) corners = Square(corners[0], corners[1]).GetRange(0, 4);
            else
            {
                Vector3 first = corners[0], last = corners[corners.Count - 1];
                if (Mathf.Abs(first.x - last.x) > 1e-3f && Mathf.Abs(first.z - last.z) > 1e-3f) corners.Add(new Vector3(last.x, last.y, first.z));
            }
            Vector3 min = corners[0], max = corners[0];
            foreach (var p in corners) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            Vector3 centre = (min + max) * 0.5f;
            var outline = corners.ConvertAll(p => new Vector2(p.x - centre.x, p.z - centre.z));
            string problem = HouseOps.Problem(outline);
            if (problem != null)
            {
                SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(problem));
                return;
            }
            points.Clear();
            if (!Library.Installed)
            {
                if (!EditorUtility.DisplayDialog("Basic Builder", "The house is made with the library's materials, doors and windows. Install the library now?", "Install", "Cancel")) return;
                Library.Install();
            }
            var cam = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera.transform.position : centre - Vector3.forward;
            if (target.IsPlan)
            {
                // 3.0 (M5.5): straight into a plan, shown first as lines; Create (or Enter) makes it
                PlanHousePreview.Start(centre, new HouseOptions
                {
                    outline = outline, floors = HouseFloors, thickness = HouseThickness, front = HouseOps.Facing(centre, cam),
                    theme = Library.Theme(Library.Themes[Mathf.Clamp(HouseTheme, 0, Library.Themes.Length - 1)].name),
                });
                return;
            }
            var h = HouseOps.Create(centre, outline, HouseFloors, HouseThickness,
                Library.Theme(Library.Themes[Mathf.Clamp(HouseTheme, 0, Library.Themes.Length - 1)].name), HouseOps.Facing(centre, cam));
            if (h == null) { HouseOps.ShowProblem(); return; }
            Selection.activeGameObject = h.gameObject;
        }

        /// <summary>
        /// As the drawing is written: the same system and building it was started on (the selection can change while drawing),
        /// and one that can take it. Else it is dropped with the reason.
        /// </summary>
        /// <summary>Works out where the drawing goes; a drawing started on another level, building or stage is dropped.</summary>
        internal void Retarget()
        {
            target = DrawTarget.Current();
            if (points.Count == 0 || target.Same(started)) return;
            points.Clear();
            typed = "";
            BuilderToolRouter.Refuse("The level, building or stage changed while drawing, so the drawing was dropped.");
        }

        /// <summary>Esc: the typed length, else the corners drawn, else the tool. Nothing was written, so nothing is left.</summary>
        internal void Escape()
        {
            if (typed.Length > 0) typed = "";
            else if (points.Count > 0) points.Clear(); else ToolManager.RestorePreviousPersistentTool();
        }

        /// <summary>A corner, as a click puts it (for tests: the tool's own clicks also snap first).</summary>
        internal void Corner(Vector3 p)
        {
            if (points.Count == 0) started = target;
            points.Add(p);
        }

        internal int Corners => points.Count;

        bool Check()
        {
            var (need, what) = Needs(CurrentMode);
            var now = DrawTarget.Current();
            bool ok = now.system == started.system && now.data == started.data;
            if (!ok) BuilderToolRouter.Refuse("The selection changed while drawing, so nothing was made. Draw it again.");
            else ok = BuilderToolRouter.Confirm(now.IsPlan ? now.data : (Object)now.frame, need, what);
            if (!ok) points.Clear();
            return ok;
        }

        // a drawing into a 3.0 building: straight into its plan, one Undo step
        void FinishPlan(bool closed)
        {
            var pts = new List<Vector3>(points);
            points.Clear();
            typed = "";
            var made = CurrentMode switch
            {
                Mode.Walls => PlanDraw.Wall(target, pts, closed, Thickness, Style, SurfaceMaterial, FloorUnderRoom),
                Mode.Room => PlanDraw.Room(target, pts[0], pts[1], Thickness, Style, SurfaceMaterial, RoofOnRoom),
                Mode.Floor => PlanDraw.Floor(target, pts, SurfaceMaterial),
                Mode.Stairs => PlanDraw.Stairs(target, pts[0], pts[1], StairsKind),
                Mode.Railing => PlanDraw.Railing(target, pts, closed),
                _ => PartId.None,
            };
            if (made.IsNone) BuilderToolRouter.Refuse(PlanDraw.Refusal ?? "That would break the building's plan, so nothing was made.");
        }

        const string RoofPref = "BasicBuilder.Draw.RoofOnRoom";
        static bool RoofOnRoom { get => EditorPrefs.GetBool(RoofPref, false); set => EditorPrefs.SetBool(RoofPref, value); }

        /// <summary>Finishes what is drawn, as Enter does (closed: a loop, or a room's two corners).</summary>
        internal void Finish(bool closed)
        {
            if (CurrentMode == Mode.Stairs)
            {
                if (points.Count < 2 || !Fits(points[0], points[1])) return;
                if (!target.IsPlan) { points.Clear(); BuilderToolRouter.Refuse("Stairs are drawn on Plan 3.0 buildings; for 2.x ones use the Stairs button."); return; }
                if (!Check()) return;
                FinishPlan(false);
                return;
            }
            if (TwoCorners)
            {
                if (points.Count < 2 || !RoomFits(points[0], points[1])) return;
                FinishRoom();
                return;
            }
            if (CurrentMode == Mode.House)
            {
                if (points.Count >= 2) FinishHouse();
                return;
            }
            int min = closed ? 3 : 2;
            if (points.Count < min) return;
            if (!Check()) return;
            if (target.IsPlan) { FinishPlan(closed); return; }
            var parent = target.frame;
            var local = new List<PlanPoint>();
            int seg = BuilderSettings.instance.cornerSegments;
            foreach (var p in points)
            {
                Vector3 l = parent != null ? parent.InverseTransformPoint(p) : p;
                local.Add(new PlanPoint(l.x, l.z, 0f, seg));
            }
            float y = parent != null ? 0f : points[0].y;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            GameObject created;
            if (CurrentMode == Mode.Floor)
            {
                var f = PartOps.CreateFloor(local, parent);
                f.transform.localPosition = new Vector3(0f, y, 0f);
                if (SurfaceMaterial != null) { f.topMaterial = SurfaceMaterial; BuilderSystem.Refresh(f, true); }
                created = f.gameObject;
            }
            else if (CurrentMode == Mode.Railing)
            {
                var rl = RailingOps.Create(local, closed, parent, new Vector3(0f, y, 0f));
                if (SurfaceMaterial != null) { rl.railMaterial = SurfaceMaterial; BuilderSystem.Refresh(rl, true); }
                created = rl.gameObject;
            }
            else
            {
                var style = Style;
                var w = PartOps.CreateWall(local, closed, parent, style != null ? style.thickness : Thickness);
                w.transform.localPosition = new Vector3(0f, y, 0f);
                if (style != null) StyleOps.Apply(style, w);
                else if (SurfaceMaterial != null) { w.frontMaterial = SurfaceMaterial; BuilderSystem.Refresh(w, true); }
                created = w.gameObject;
                if (closed && FloorUnderRoom) PartOps.FloorFromWall(w);
            }
            Undo.SetCurrentGroupName(CurrentMode == Mode.Floor ? "Draw Floor" : CurrentMode == Mode.Railing ? "Draw Railing" : CurrentMode == Mode.Room ? "Draw Room" : "Draw Wall");
            Undo.CollapseUndoOperations(group);
            BuilderSystem.MarkDirty(created);
            points.Clear();
            Selection.activeGameObject = created;
        }
    }
}
