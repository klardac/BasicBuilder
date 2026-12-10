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
        internal enum Mode { Walls = 0, Floor = 1, Railing = 2, Room = 3 }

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

        static bool FloorUnderRoom
        {
            get => EditorPrefs.GetBool(FloorPref, true);
            set => EditorPrefs.SetBool(FloorPref, value);
        }

        public override GUIContent toolbarIcon =>
            icon ??= new GUIContent(EditorGUIUtility.IconContent("d_editicon.sml").image, "Draw Walls, Floors and Railings (Basic Builder)");

        public static void Activate(Mode mode)
        {
            CurrentMode = mode;
            ToolManager.SetActiveTool<DrawTool>();
            SceneView.lastActiveSceneView?.Focus();
        }

        public override void OnActivated() { points.Clear(); typed = ""; }

        public override void OnWillBeDeactivated() { points.Clear(); typed = ""; }

        public override void OnToolGUI(EditorWindow window)
        {
            if (!(window is SceneView view)) return;
            var e = Event.current;
            DrawPanel(view);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            PartOps.DefaultParent(out float floorY);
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

            if (e.type == EventType.KeyDown)
            {
                char ch = e.character;
                // a room has two sizes: it is drawn with its corners only
                if (points.Count > 0 && CurrentMode != Mode.Room && (char.IsDigit(ch) || ch == '.' || ch == ',') && !e.control && !e.alt)
                {
                    typed += ch == ',' ? '.' : ch;
                    e.Use();
                    view.Repaint();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    if (typed.Length > 0) typed = "";
                    else if (points.Count > 0) points.Clear(); else ToolManager.RestorePreviousPersistentTool();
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
                bool closesLoop = points.Count >= 3 && (HandleUtility.WorldToGUIPoint(points[0]) - e.mousePosition).magnitude < 12f;
                bool doubleClick = EditorApplication.timeSinceStartup - lastClick < 0.3 && points.Count >= 2;
                lastClick = EditorApplication.timeSinceStartup;
                if (CurrentMode == Mode.Room)
                {
                    // a room: two opposite corners
                    if (points.Count == 0) points.Add(hover);
                    else if (RoomFits(points[0], hover)) { points.Add(hover); Finish(true); }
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
            if (e.shift && points.Count > 0)
            {
                // 45 degree steps from the last corner
                Vector3 last = points[points.Count - 1], d = p - last;
                float ang = Mathf.Round(Mathf.Atan2(d.z, d.x) / (Mathf.PI / 4f)) * (Mathf.PI / 4f);
                float len = new Vector2(d.x, d.z).magnitude;
                if (!e.control) len = Mathf.Round(len / BuilderSettings.instance.SafeGrid) * BuilderSettings.instance.SafeGrid;
                p = last + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * len;
            }
            else if (!e.control)
            {
                // snap in the parent's space (the building may be rotated)
                var parent = PartOps.DefaultParent(out _);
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
            p.y = y;
            return true;
        }

        void DrawPreview()
        {
            var col = CurrentMode == Mode.Walls || CurrentMode == Mode.Room ? new Color(1f, 0.6f, 0.15f, 1f) : CurrentMode == Mode.Railing ? new Color(0.85f, 0.55f, 1f, 1f) : new Color(0.3f, 0.75f, 1f, 1f);
            var line = new List<Vector3>(points);
            if (hoverValid) line.Add(hover);
            if (CurrentMode == Mode.Room && line.Count == 2) line = Rectangle(line[0], line[1]);
            if (CurrentMode == Mode.Floor && line.Count >= 3) line.Add(line[0]);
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
                        var parent = PartOps.DefaultParent(out _);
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
            panel = new Rect(10, view.position.height - 32 - panelHeight, 320, panelHeight);
            GUILayout.BeginArea(panel, EditorStyles.helpBox);
            GUILayout.Label("Draw Walls, Floors and Railings", EditorStyles.boldLabel);
            CurrentMode = (Mode)GUILayout.Toolbar((int)CurrentMode, new[] { "Walls", "Floor", "Railing", "Room" });
            if (CurrentMode == Mode.Room)
            {
                using (new EditorGUI.DisabledScope(Style != null))
                    Thickness = EditorGUILayout.FloatField(new GUIContent("Wall Thickness (m)", "Thickness of the walls you draw."), Thickness);
                RoofOnRoom = EditorGUILayout.ToggleLeft("Add a roof", RoofOnRoom);
                GUILayout.Label("Click two opposite corners: walls, a floor" + (RoofOnRoom ? " and a roof." : "."), EditorStyles.miniLabel);
            }
            if (CurrentMode == Mode.Walls)
            {
                Style = (WallStyle)EditorGUILayout.ObjectField(new GUIContent("Style", "A saved wall (Tools > Basic Builder > Styles)."), Style, typeof(WallStyle), false);
                using (new EditorGUI.DisabledScope(Style != null))
                    Thickness = EditorGUILayout.FloatField(new GUIContent("Thickness (m)", "Thickness of the walls you draw."), Thickness);
                FloorUnderRoom = EditorGUILayout.ToggleLeft("Add a floor when the walls form a room", FloorUnderRoom);
            }
            if (CurrentMode != Mode.Walls || Style == null)
            {
                var o = EditorGUILayout.ObjectField(new GUIContent("Material / Texture", "Used for what you draw (a texture gets a material made for it)."), Surface, typeof(Object), false);
                if (o == null || o is Material || o is Texture2D) Surface = o;
            }
            var b = LevelOps.FindBuilding();
            string where = b != null && b.ActiveLevel != null ? $"On {b.name} / {b.ActiveLevel.name}" : "No building selected: drawing at height 0";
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
            var parent = PartOps.DefaultParent(out _);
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

        /// <summary>Whether a room between these corners has space inside: both sides longer than the walls are thick.</summary>
        internal static bool RoomFits(Vector3 a, Vector3 b)
        {
            var r = Rectangle(a, b);
            float t = Style != null ? Style.thickness : Thickness;
            return (r[1] - r[0]).magnitude > t && (r[2] - r[1]).magnitude > t;
        }

        const string RoofPref = "BasicBuilder.Draw.RoofOnRoom";
        static bool RoofOnRoom { get => EditorPrefs.GetBool(RoofPref, false); set => EditorPrefs.SetBool(RoofPref, value); }

        void Finish(bool closed)
        {
            if (CurrentMode == Mode.Room)
            {
                if (points.Count < 2 || !RoomFits(points[0], points[1])) return;
                var rect = Rectangle(points[0], points[1]);
                rect.RemoveAt(rect.Count - 1);
                points.Clear();
                points.AddRange(rect);
                closed = true;
            }
            int min = closed ? 3 : 2;
            if (points.Count < min) return;
            var parent = PartOps.DefaultParent(out _);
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
                if (CurrentMode == Mode.Room)
                {
                    PartOps.FloorFromWall(w);
                    if (RoofOnRoom) RoofOps.OnWall(w);
                }
                else if (closed && FloorUnderRoom) PartOps.FloorFromWall(w);
            }
            Undo.SetCurrentGroupName(CurrentMode == Mode.Floor ? "Draw Floor" : CurrentMode == Mode.Railing ? "Draw Railing" : CurrentMode == Mode.Room ? "Draw Room" : "Draw Wall");
            Undo.CollapseUndoOperations(group);
            BuilderSystem.MarkDirty();
            points.Clear();
            Selection.activeGameObject = created;
        }
    }
}
