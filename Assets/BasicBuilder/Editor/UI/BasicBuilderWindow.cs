using System;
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

        internal Tool tool;
        Vector2 scroll;
        LibraryWindow library;

        [MenuItem("Tools/Basic Builder/Basic Builder", false, 0)]
        public static void Open() => GetWindow<BasicBuilderWindow>().minSize = new Vector2(440f, 380f);

        void OnEnable()
        {
            titleContent = new GUIContent("Basic Builder");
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
            using (new EditorGUILayout.HorizontalScope(GUILayout.ExpandHeight(true)))
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(ToolWidth)))
                    foreach (var (t, tip) in Tools)
                    {
                        bool on = GUILayout.Toggle(tool == t, new GUIContent(t.ToString(), tip), "Button", GUILayout.Height(30f));
                        if (on && tool != t) { tool = t; EditorPrefs.SetInt(ToolPref, (int)t); scroll = Vector2.zero; }
                    }
                using (new EditorGUILayout.VerticalScope())
                {
                    // the library's tabs scroll themselves
                    bool own = tool == Tool.Openings || tool == Tool.Materials || tool == Tool.Presets;
                    if (!own) scroll = EditorGUILayout.BeginScrollView(scroll);
                    Panel();
                    if (!own) EditorGUILayout.EndScrollView();
                }
            }
            Bottom();
        }

        internal const float ToolWidth = 96f;

        // ------------------------------------------------------------------ header: the building, its level, the system

        void Header()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var b = BuilderContext.ActiveBuilding;
                GUILayout.Label(new GUIContent(b != null ? b.name : "No building selected", "The building of the selection."), EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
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
                        menu.ShowAsContext();
                    }
                }
                else if (BuilderContext.ActiveLevel != null) GUILayout.Label(BuilderContext.ActiveLevel.name, EditorStyles.miniLabel);
                string system = BuilderContext.ActiveBackend == BackendKind.Plan ? "3.0" : BuilderContext.ActiveBackend == BackendKind.Legacy ? "2.x" : "3.0";
                GUILayout.Label(new GUIContent(system, "The building's system: 3.0 (plan) or 2.x (parts)."), EditorStyles.miniBoldLabel, GUILayout.Width(28f));
            }
        }

        // ------------------------------------------------------------------ the tool's panel

        void Panel()
        {
            GUILayout.Label(tool.ToString(), EditorStyles.largeLabel);
            switch (tool)
            {
                case Tool.Build:
                    Command("Draw House", "A finished house in a rectangle.", () => DrawTool.Activate(DrawTool.Mode.House));
                    Command("Draw Walls", "Walls by their corners.", () => DrawTool.Activate(DrawTool.Mode.Walls));
                    Command("Draw Floor", "A floor by its corners.", () => DrawTool.Activate(DrawTool.Mode.Floor));
                    Command("Draw Railing", "A railing by its corners.", () => DrawTool.Activate(DrawTool.Mode.Railing));
                    Command("Place Columns", "Click to place columns.", PlaceColumnsTool.Activate);
                    Command("Mirror / Array", "Mirror the selection, or give it an array.", MirrorArrayTool.Activate);
                    Command("Measure", "Click two points for their distance.", MeasureTool.Activate);
                    EditorGUILayout.Space(6f);
                    Command("Building Manager", "Every building of the scene: its levels, its system, bake and export.", BuildingManager.Open);
                    break;
                case Tool.Openings:
                    Command("Place Openings", "Click walls to add windows, doors and niches.", PlaceOpeningsTool.Activate);
                    Library(0);
                    break;
                case Tool.Rooms:
                    Command("Draw Room", "A room by two corners.", () => DrawTool.Activate(DrawTool.Mode.Room));
                    bool rooms = EditorGUILayout.ToggleLeft(new GUIContent("Show Rooms", "Every room's name and floor area in the Scene view."), RoomLabels.Show);
                    if (rooms != RoomLabels.Show) { RoomLabels.Show = rooms; SceneView.RepaintAll(); }
                    break;
                case Tool.Roof:
                    Command("Add Roof", "A roof on the selected closed wall, or at the view's centre.", AddRoof.Place);
                    break;
                case Tool.Stairs:
                    foreach (StairPreset p in Enum.GetValues(typeof(StairPreset)))
                    {
                        var preset = p;
                        Command("Draw " + ObjectNames.NicifyVariableName(p.ToString()) + " Stairs", "Stairs by their foot and the way up.",
                            () => { EditorPrefs.SetInt("BasicBuilder.Draw.Stairs", (int)preset); DrawTool.Activate(DrawTool.Mode.Stairs); });
                    }
                    Command("Add Spiral Stairs", "Spiral stairs at the view's centre, on the active level.", AddStairs.Spiral);
                    break;
                case Tool.Furniture:
                    Furniture();
                    break;
                case Tool.Materials:
                    Command("Paint", "Click faces to give them the library's selected material.", () => ToolManager.SetActiveTool<PaintTool>());
                    Library(1);
                    break;
                case Tool.Presets:
                    Command("Styles", "Saved windows, doors and walls.", StylesWindow.Open);
                    Library(2);
                    break;
            }
        }

        static void Command(string name, string tip, Action run)
        {
            if (GUILayout.Button(new GUIContent(name, tip), GUILayout.Height(24f))) run();
        }

        // the room of the selection (a room, or a piece of furniture in one)
        static bool SelectedRoom(out BuildingData d, out PartId room)
        {
            room = PartId.None;
            if (!DirectEdit.SelectedPart(out d, out var id) || d == null || !d.TryFind(id, out var part)) return false;
            if (part.kind == PartKind.Room) room = id;
            else if (part.kind == PartKind.Furniture) room = d.Plan.furniture[part.index].room;
            return !room.IsNone;
        }

        static void Furniture()
        {
            bool has = SelectedRoom(out var d, out var room);
            using (new EditorGUI.DisabledScope(!has))
                if (EditorGUILayout.DropdownButton(new GUIContent("Add To Selected Room", has ? "A model of its usual size in the room, on its floor, against a wall when near one." : "Select a room (or furniture in one) first."), FocusType.Passive, GUILayout.Height(24f)))
                {
                    var menu = new GenericMenu();
                    PlanFurnitureRules.Menu(menu, "", type => PlanFurnitureRules.AddToRoom(d, room, type));
                    menu.ShowAsContext();
                }
            EditorGUILayout.HelpBox("Or right-click a floor in the Scene view: Add Furniture Here. A selected piece: drag it, turn it with its ring, right-click it for Duplicate, Mirror and Make Array.", MessageType.None);
        }

        // the library's tab, drawn here (its own window draws the same)
        void Library(int tab)
        {
            EditorGUILayout.Space(6f);
            if (library == null) library = CreateInstance<LibraryWindow>();
            library.hideFlags = HideFlags.HideAndDontSave;
            library.DrawIn(this, tab);
        }

        // ------------------------------------------------------------------ bottom bar

        void Bottom()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                Snap = GUILayout.Toggle(Snap, new GUIContent("Snap", "Snap while dragging parts (hold Ctrl to move freely either way)."), EditorStyles.toolbarButton);
                var s = BuilderSettings.instance;
                GUILayout.Label(new GUIContent("Grid", "The snap step for handles and drawing (metres)."), EditorStyles.miniLabel);
                float grid = EditorGUILayout.DelayedFloatField(s.gridSize, EditorStyles.toolbarTextField, GUILayout.Width(40f));
                if (!Mathf.Approximately(grid, s.gridSize) && grid > 0.001f) { s.gridSize = grid; s.SaveSettings(); BuilderSettings.RaiseChanged(); }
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
