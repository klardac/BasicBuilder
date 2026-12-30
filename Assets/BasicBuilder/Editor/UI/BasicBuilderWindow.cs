using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.1: Basic Builder in one dockable window. The header says the building, its level and the system; the tools are on
    /// the left (Build, Openings, Rooms, Roof, Stairs, Furniture, Materials, Presets), each with its commands and, where it has
    /// them, the library's windows, doors, materials and presets; snap, grid, lengths, LOD and settings are at the bottom.
    /// The Building Manager stays a window of its own; a part's every setting stays in the Inspector.
    /// </summary>
    internal sealed class BasicBuilderWindow : EditorWindow
    {
        internal enum Tool { Build, Openings, Rooms, Roof, Stairs, Furniture, Materials, Presets }

        static string IconOf(Tool t) => t switch
        {
            Tool.Build => "walls", Tool.Openings => "openings", Tool.Rooms => "rooms", Tool.Roof => "roof", Tool.Stairs => "stairs",
            Tool.Furniture => "furniture", Tool.Materials => "materials", _ => "styles",
        };

        static readonly (Tool tool, string tip)[] Tools =
        {
            (Tool.Build, "Draw a house, walls, floors and railings; place columns; mirror, array and measure."),
            (Tool.Openings, "Windows, doors and niches: place them on walls, or drag one from the library onto a wall."),
            (Tool.Rooms, "Draw rooms; show their names and areas."),
            (Tool.Roof, "Add a roof on the selected closed wall, or at the view's centre."),
            (Tool.Stairs, "Draw stairs by their foot and the way up, or add spiral stairs."),
            (Tool.Furniture, "Add furniture to the selected room (or right-click a floor: Add Furniture Here)."),
            (Tool.Materials, "Paint faces, or drag a material onto a face."),
            (Tool.Presets, "Saved windows, doors and walls; your presets and buildings."),
        };

        const string SnapPref = "BasicBuilder.Snap", ToolPref = "BasicBuilder.Window.Tool";
        /// <summary>Snapping while dragging a part (off: as with Ctrl held).</summary>
        internal static bool Snap { get => EditorPrefs.GetBool(SnapPref, true); set => EditorPrefs.SetBool(SnapPref, value); }

        /// <summary>A move that takes no grid steps: Ctrl (Cmd) held, or Snap off.</summary>
        internal static bool Free(Event e) => e.control || e.command || !Snap;

        static readonly float[] Grids = { 0.01f, 0.05f, 0.1f, 0.25f, 0.5f, 1f };
        static readonly string[] GridNames = { "1 cm", "5 cm", "10 cm", "25 cm", "50 cm", "1 m", "Custom" };
        bool customGrid;

        /// <summary>Which of the quick choices a grid is (the last, Custom, for any other).</summary>
        internal static int GridChoice(float grid)
        {
            int i = System.Array.FindIndex(Grids, g => Mathf.Abs(g - grid) < 1e-4f);
            return i < 0 ? Grids.Length : i;
        }

        internal Tool tool;
        Vector2 scroll;
        internal string search = "";
        const string NarrowPref = "BasicBuilder.Window.Narrow";
        /// <summary>The tools' column as icons only (M10.5: it folds).</summary>
        internal static bool Narrow { get => EditorPrefs.GetBool(NarrowPref, false); set => EditorPrefs.SetBool(NarrowPref, value); }
        LibraryWindow library;

        [MenuItem("Tools/Basic Builder/Basic Builder", false, 0)]
        public static void Open() => GetWindow<BasicBuilderWindow>().minSize = new Vector2(440f, 380f);

        void OnEnable()
        {
            titleContent = new GUIContent("Basic Builder");
            wantsMouseMove = true; // the catalogue's hover
            tool = (Tool)EditorPrefs.GetInt(ToolPref, 0);
            Selection.selectionChanged += Repaint;
            BuilderContext.Changed += Repaint;
        }

        void OnDisable()
        {
            Selection.selectionChanged -= Repaint;
            BuilderContext.Changed -= Repaint;
            if (library != null) DestroyImmediate(library);
        }

        void OnGUI()
        {
            Header();
            Search();
            using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
            {
                Rail();
                using (new EditorGUILayout.VerticalScope())
                {
                    // M10.6: one scroll for every tool (the library's tabs too), up and down only: the tiles fit the width
                    scroll = EditorGUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
                    if (string.IsNullOrEmpty(search)) Panel(); else Results();
                    EditorGUILayout.EndScrollView();
                }
            }
            Bottom();
        }

        internal const float ToolWidth = 112f, NarrowWidth = 40f;

        internal float PanelWidth => position.width - (Narrow ? NarrowWidth : ToolWidth) - 36f; // its scroll bar and margins

        // the tools, each with its icon (folded: icons only)
        void Rail()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(Narrow ? NarrowWidth : ToolWidth)))
            {
                foreach (var (t, tip) in Tools)
                {
                    var icon = ToolIcons.Get(IconOf(t));
                    var content = Narrow ? new GUIContent(icon, t + ": " + tip) : new GUIContent(" " + t, icon, tip);
                    var r = GUILayoutUtility.GetRect(content, RailStyle, GUILayout.Height(30f), GUILayout.ExpandWidth(true));
                    bool on = tool == t && string.IsNullOrEmpty(search); // M10.6: a search goes through every tool: none is lit
                    if (on) EditorGUI.DrawRect(r, new Color(DirectEdit.Accent.r, DirectEdit.Accent.g, DirectEdit.Accent.b, 0.22f));
                    if (on) EditorGUI.DrawRect(new Rect(r.x, r.y, 3f, r.height), DirectEdit.Accent);
                    else if (r.Contains(Event.current.mousePosition)) EditorGUI.DrawRect(r, new Color(0.5f, 0.5f, 0.5f, 0.12f));
                    if (GUI.Button(r, content, RailStyle) && tool != t) { tool = t; EditorPrefs.SetInt(ToolPref, (int)t); scroll = Vector2.zero; search = ""; GUI.FocusControl(null); }
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent(Narrow ? "»" : "«", Narrow ? "Show the tools' names." : "Icons only."), EditorStyles.miniButton)) Narrow = !Narrow;
            }
        }

        static GUIStyle railStyle;
        static GUIStyle RailStyle => railStyle ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 4, 2, 2), imagePosition = ImagePosition.ImageLeft, fixedHeight = 0f };

        // ------------------------------------------------------------------ search: tools, furniture, presets

        void Search()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var s = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                if (s != search) { search = s; scroll = Vector2.zero; }
                if (!string.IsNullOrEmpty(search) && GUILayout.Button(new GUIContent("×", "Clear the search."), EditorStyles.toolbarButton, GUILayout.Width(20f))) { search = ""; GUI.FocusControl(null); }
            }
        }

        // what the search finds: every tool's commands, the furniture, the presets
        void Results()
        {
            GUILayout.Label("Results in every tool", EditorStyles.largeLabel);
            var found = new List<Cmd>();
            foreach (var (t, _) in Tools) foreach (var c in Commands(t)) if (FurnitureCatalog.Matches(c.name + " " + t + " " + c.tip, search)) found.Add(c);
            if (found.Count > 0) Tiles(found);
            var models = FurnitureCatalog.Shown(FurnitureCatalog.Shelf.All, -1, search);
            if (models.Count > 0)
            {
                GUILayout.Label("Furniture", EditorStyles.boldLabel);
                FurnitureCatalog.Draw(this, PanelWidth, search, false);
            }
            int library = Lib().DrawIn(this, -1, PanelWidth, search); // M10.6: windows, doors, materials and presets that match
            if (found.Count == 0 && models.Count == 0 && library == 0) EditorGUILayout.HelpBox("Nothing matches \"" + search + "\".", MessageType.None);
        }

        // ------------------------------------------------------------------ header: the building, its level, the system

        void Header()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("BASIC BUILDER", EditorStyles.miniBoldLabel, GUILayout.Width(92f));
                GUILayout.FlexibleSpace();
                var b = BuilderContext.ActiveBuilding;
                GUILayout.Label(new GUIContent(b != null ? b.name : "No building selected", "The building of the selection."), EditorStyles.boldLabel);
                GUILayout.Space(8f);
                if (b is BuildingData d && d.Plan != null)
                {
                    int i = d.Plan.levels.FindIndex(l => l.id == BuilderContext.ActiveLevelId);
                    if (EditorGUILayout.DropdownButton(new GUIContent("Level " + (Mathf.Max(0, i) + 1), "The active level: new parts go there."), FocusType.Passive, EditorStyles.toolbarDropDown))
                    {
                        var menu = new GenericMenu();
                        for (int k = 0; k < d.Plan.levels.Count; k++)
                        {
                            var id = d.Plan.levels[k].id;
                            menu.AddItem(new GUIContent("Level " + (k + 1)), id == BuilderContext.ActiveLevelId, () => DirectEdit.SelectId(d, id));
                        }
                        menu.AddSeparator("");
                        ViewCommands.Fill(menu);
                        menu.ShowAsContext();
                    }
                }
                else if (BuilderContext.ActiveLevel != null) GUILayout.Label(BuilderContext.ActiveLevel.name, EditorStyles.miniLabel);
                string system = BuilderContext.ActiveBackend == BackendKind.Plan ? "3.0" : BuilderContext.ActiveBackend == BackendKind.Legacy ? "2.x" : "3.0";
                GUILayout.Label(new GUIContent(system, "The building's system: 3.0 (plan) or 2.x (parts)."), EditorStyles.miniBoldLabel, GUILayout.Width(28f));
            }
        }

        // ------------------------------------------------------------------ the tool's panel

        internal readonly struct Cmd
        {
            public readonly string name, tip, icon;
            public readonly Action run;
            public readonly Func<bool> on; // M10.6: on now (its tool active, its view on)
            public Cmd(string name, string tip, string icon, Action run, Func<bool> on = null) { this.name = name; this.tip = tip; this.icon = icon; this.run = run; this.on = on; }
        }

        /// <summary>A tool's commands (its tiles; the search goes through them all).</summary>
        internal static List<Cmd> Commands(Tool t)
        {
            var l = new List<Cmd>();
            switch (t)
            {
                case Tool.Build:
                    l.Add(new Cmd("House", "A finished house in a rectangle.", "house", () => DrawTool.Activate(DrawTool.Mode.House), () => Drawing(DrawTool.Mode.House)));
                    l.Add(new Cmd("Wall", "Walls by their corners.", "walls", () => DrawTool.Activate(DrawTool.Mode.Walls), () => Drawing(DrawTool.Mode.Walls)));
                    l.Add(new Cmd("Room", "A room by two corners.", "room", () => DrawTool.Activate(DrawTool.Mode.Room), () => Drawing(DrawTool.Mode.Room)));
                    l.Add(new Cmd("Floor", "A floor by its corners.", "floor", () => DrawTool.Activate(DrawTool.Mode.Floor), () => Drawing(DrawTool.Mode.Floor)));
                    l.Add(new Cmd("Column", "Click to place columns.", "columns", PlaceColumnsTool.Activate, Active<PlaceColumnsTool>));
                    l.Add(new Cmd("Railing", "A railing by its corners.", "railing", () => DrawTool.Activate(DrawTool.Mode.Railing), () => Drawing(DrawTool.Mode.Railing)));
                    l.Add(new Cmd("Mirror / Array", "Mirror the selection, or give it an array.", "mirror", MirrorArrayTool.Activate, Active<MirrorArrayTool>));
                    l.Add(new Cmd("Measure", "Click two points for their distance.", "measure", MeasureTool.Activate, Active<MeasureTool>));
                    l.Add(new Cmd("Buildings", "Every building of the scene: its levels, its system, bake and export (the Building Manager).", "fit", BuildingManager.Open));
                    break;
                case Tool.Openings:
                    l.Add(new Cmd("Place Openings", "Click walls to add windows, doors and niches.", "openings", PlaceOpeningsTool.Activate, Active<PlaceOpeningsTool>));
                    break;
                case Tool.Rooms:
                    l.Add(new Cmd("Draw Room", "A room by two corners.", "room", () => DrawTool.Activate(DrawTool.Mode.Room), () => Drawing(DrawTool.Mode.Room)));
                    l.Add(new Cmd("Show Rooms", "Every room's name and floor area in the Scene view (again: off).", "rooms", () => { RoomLabels.Show = !RoomLabels.Show; SceneView.RepaintAll(); }, () => RoomLabels.Show));
                    break;
                case Tool.Roof:
                    l.Add(new Cmd("Add Roof", "A roof on the selected closed wall, or at the view's centre.", "roof", AddRoof.Place));
                    l.Add(new Cmd("Hide Roofs", "Roofs out of the view and of picking, to edit under them (again: back).", "roof window", () => ViewCommands.HideRoofs(!PlanMeshes.HideRoofs), () => PlanMeshes.HideRoofs));
                    break;
                case Tool.Stairs:
                    foreach (StairPreset p in Enum.GetValues(typeof(StairPreset)))
                    {
                        var preset = p;
                        l.Add(new Cmd(ObjectNames.NicifyVariableName(p.ToString()), "Draw stairs by their foot and the way up.", "stairs",
                            () => { EditorPrefs.SetInt("BasicBuilder.Draw.Stairs", (int)preset); DrawTool.Activate(DrawTool.Mode.Stairs); }));
                    }
                    l.Add(new Cmd("Spiral", "Spiral stairs at the view's centre, on the active level.", "stairs", AddStairs.Spiral));
                    break;
                case Tool.Materials:
                    l.Add(new Cmd("Paint", "Click faces to give them the library's selected material.", "paint", () => ToolManager.SetActiveTool<PaintTool>(), Active<PaintTool>));
                    break;
                case Tool.Presets:
                    l.Add(new Cmd("Styles", "Saved windows, doors and walls.", "styles", StylesWindow.Open));
                    break;
            }
            return l;
        }

        static bool Active<T>() => ToolManager.activeToolType == typeof(T);
        static bool Drawing(DrawTool.Mode m) => Active<DrawTool>() && DrawTool.CurrentMode == m;

        void Panel()
        {
            GUILayout.Label(tool.ToString(), EditorStyles.largeLabel);
            Tiles(Commands(tool));
            switch (tool)
            {
                case Tool.Openings: Library(0); break;
                case Tool.Furniture: Furniture(); break;
                case Tool.Materials: Library(1); break;
                case Tool.Presets: Library(2); break;
            }
        }

        // commands as tiles: an icon over a name, as many to a row as fit
        void Tiles(List<Cmd> cmds)
        {
            if (cmds.Count == 0) return;
            const float w = 84f, h = 66f, gap = 6f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((PanelWidth + gap) / (w + gap)));
            int rows = (cmds.Count + cols - 1) / cols;
            var area = GUILayoutUtility.GetRect(PanelWidth, rows * (h + gap));
            var e = Event.current;
            for (int i = 0; i < cmds.Count; i++)
            {
                var c = cmds[i];
                var r = new Rect(area.x + (i % cols) * (w + gap), area.y + (i / cols) * (h + gap), w, h);
                bool hover = r.Contains(e.mousePosition);
                bool on = c.on != null && c.on();
                if (e.type == EventType.Repaint)
                {
                    // M10.6: on (the accent's back and a thick frame), hover (a lighter back, a thin frame), neither
                    var a = DirectEdit.Accent;
                    EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, hover ? 0.1f : 0.05f) : new Color(0f, 0f, 0f, hover ? 0.1f : 0.05f));
                    if (on) { EditorGUI.DrawRect(r, new Color(a.r, a.g, a.b, 0.22f)); Outline(r, a, 2f); }
                    else if (hover) Outline(r, new Color(a.r, a.g, a.b, 0.55f), 1f);
                    var icon = ToolIcons.Get(c.icon);
                    if (icon != null) GUI.DrawTexture(new Rect(r.center.x - 16f, r.y + 8f, 32f, 32f), icon, ScaleMode.ScaleToFit);
                }
                GUI.Label(new Rect(r.x + 2f, r.y + 42f, r.width - 4f, 20f), new GUIContent(c.name, c.tip), TileName);
                if (GUI.Button(r, new GUIContent("", c.tip), GUIStyle.none)) c.run();
                if (e.type == EventType.MouseMove && hover) Repaint();
            }
            EditorGUILayout.Space(4f);
        }

        static void Outline(Rect r, Color c, float w)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, w), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - w, r.width, w), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, w, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        static GUIStyle tileName;
        static GUIStyle TileName => tileName ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };

        void Furniture()
        {
            FurnitureCatalog.Draw(this, PanelWidth, "");
            EditorGUILayout.HelpBox("Or right-click a floor in the Scene view: Add Furniture Here. A selected piece: drag it, turn it with its ring, its handles size it; right-click it for Duplicate, Mirror and Make Array.", MessageType.None);
        }

        LibraryWindow Lib()
        {
            if (library == null) library = CreateInstance<LibraryWindow>();
            library.hideFlags = HideFlags.HideAndDontSave;
            return library;
        }

        // the library's tab, drawn here in the catalogue's tiles (M10.6; its own window keeps its look)
        void Library(int tab)
        {
            EditorGUILayout.Space(6f);
            Lib().DrawIn(this, tab, PanelWidth);
        }

        // ------------------------------------------------------------------ bottom bar

        void Bottom()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                Snap = GUILayout.Toggle(Snap, new GUIContent(Snap ? "Snap ✓" : "Snap", "Snap while dragging parts (off, or Ctrl held: free)."), EditorStyles.toolbarButton);
                var s = BuilderSettings.instance;
                GUILayout.Label(new GUIContent("Grid", "The snap step for handles and drawing."), EditorStyles.miniLabel);
                int was = customGrid ? Grids.Length : GridChoice(s.gridSize);
                int pick = EditorGUILayout.Popup(was, GridNames, EditorStyles.toolbarPopup, GUILayout.Width(66f));
                if (pick != was)
                {
                    customGrid = pick == Grids.Length;
                    if (!customGrid) { s.gridSize = Grids[pick]; s.SaveSettings(); BuilderSettings.RaiseChanged(); }
                }
                if (pick == Grids.Length)
                {
                    float grid = EditorGUILayout.DelayedFloatField(new GUIContent("", "A step of your own (metres)."), s.gridSize, EditorStyles.toolbarTextField, GUILayout.Width(44f));
                    if (!Mathf.Approximately(grid, s.gridSize) && grid > 0.001f) { s.gridSize = grid; s.SaveSettings(); BuilderSettings.RaiseChanged(); }
                }
                bool lengths = GUILayout.Toggle(LengthLabels.Show, new GUIContent("Measurements", "Every wall's lengths in the Scene view, selected or not."), EditorStyles.toolbarButton);
                if (lengths != LengthLabels.Show) { LengthLabels.Show = lengths; SceneView.RepaintAll(); }
                bool lod = GUILayout.Toggle(PlanLod.On, new GUIContent("LOD", "3.0 buildings drawn simpler far away (LOD1, LOD2)."), EditorStyles.toolbarButton);
                if (lod != PlanLod.On) { PlanLod.On = lod; SceneView.RepaintAll(); }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Settings", "Basic Builder's project settings."), EditorStyles.toolbarButton))
                    SettingsService.OpenProjectSettings("Project/Basic Builder");
            }
        }
    }
}
