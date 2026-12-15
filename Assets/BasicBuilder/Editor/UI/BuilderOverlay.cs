using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.ShortcutManagement;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The Basic Builder toolbar in the Scene view (Overlays menu > Basic Builder): every tool one click away, the
    /// active level, styles, bake and help. Each tool also has a shortcut (Edit > Shortcuts > Basic Builder).
    /// </summary>
    [Overlay(typeof(SceneView), Id, "Basic Builder", true)]
    internal sealed class BuilderOverlay : ToolbarOverlay
    {
        public const string Id = "basic-builder-toolbar";

        // the buttons in the order and with the look chosen in the settings
        BuilderOverlay() : base(ToolbarItems.Ordered()) { }

        public override void OnCreated()
        {
            base.OnCreated();
            BuilderSettings.Changed += Relayout;
        }

        public override void OnWillBeDestroyed()
        {
            BuilderSettings.Changed -= Relayout;
            base.OnWillBeDestroyed();
        }

        void Relayout() => ToolbarItems.Rebuild(this);
    }

    abstract class BuilderButton : EditorToolbarButton
    {
        protected BuilderButton(string text, string icon, string tip)
        {
            // the icon and name the toolbar's settings give it
            string id = (string)GetType().GetField("Id")?.GetValue(null);
            this.icon = ToolbarItems.Icon(id);
            this.text = ToolbarItems.Text(id, text);
            tooltip = tip;
            clicked += Run;
        }

        protected abstract void Run();
    }

    /// <summary>Railings, columns, stairs and roofs in one menu.</summary>
    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class PartsMenu : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/parts";

        public PartsMenu()
        {
            text = ToolbarItems.Text(Id, "Parts");
            icon = ToolbarItems.Icon(Id);
            tooltip = "Railings, columns, stairs and roofs.";
            clicked += () =>
            {
                var m = new GenericMenu();
                m.AddItem(new GUIContent("Railing"), false, () => DrawTool.Activate(DrawTool.Mode.Railing));
                m.AddItem(new GUIContent("Columns"), false, PlaceColumnsTool.Activate);
                AddStairs.Items(m, "Stairs/");
                m.AddItem(new GUIContent("Roof"), false, AddRoof.Place);
                m.ShowAsContext();
            };
        }
    }

    /// <summary>What the Scene view shows (walls' lengths, rooms' names and areas) and the measuring tool, in one menu.</summary>
    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DetailsMenu : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/details";

        public DetailsMenu()
        {
            text = ToolbarItems.Text(Id, "Details");
            icon = ToolbarItems.Icon(Id);
            tooltip = "Show the walls' lengths and the rooms' areas; measure.";
            clicked += () =>
            {
                var m = new GenericMenu();
                m.AddItem(new GUIContent("Lengths"), LengthLabels.Show, () => { LengthLabels.Show = !LengthLabels.Show; SceneView.RepaintAll(); });
                m.AddItem(new GUIContent("Rooms"), RoomLabels.Show, () => { RoomLabels.Show = !RoomLabels.Show; SceneView.RepaintAll(); });
                m.AddSeparator("");
                m.AddItem(new GUIContent("Measure"), false, MeasureTool.Activate);
                m.ShowAsContext();
            };
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class MirrorArray : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/mirror";
        public MirrorArray() : base("Mirror / Array", null, "Mirror the selection across a plane (in place or as a copy), or give it an array of copies.") { }
        protected override void Run() => MirrorArrayTool.Activate();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawHouse : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/house";
        public DrawHouse() : base("House", null, "Click its corners (square turns, any shape: L, T...): a finished house inside them, with a hall, rooms, doors, windows, stairs and a roof.") { }
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.House);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawRoom : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/room";
        public DrawRoom() : base("Room", null, "Click two opposite corners: walls, a floor and (if you like) a roof in one go.") { }
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Room);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class ShowLengths : EditorToolbarToggle
    {
        public const string Id = BuilderOverlay.Id + "/lengths";

        public ShowLengths()
        {
            text = ToolbarItems.Text(Id, "Lengths");
            icon = ToolbarItems.Icon(Id);
            tooltip = "Show every wall's lengths in the Scene view, selected or not.";
            value = LengthLabels.Show;
            this.RegisterValueChangedCallback(e => { LengthLabels.Show = e.newValue; SceneView.RepaintAll(); });
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class ShowRooms : EditorToolbarToggle
    {
        public const string Id = BuilderOverlay.Id + "/rooms";

        public ShowRooms()
        {
            text = ToolbarItems.Text(Id, "Rooms");
            icon = ToolbarItems.Icon(Id);
            tooltip = "Show every room's name and floor area in the Scene view (rename a room's floor to name the room).";
            value = RoomLabels.Show;
            this.RegisterValueChangedCallback(e => { RoomLabels.Show = e.newValue; SceneView.RepaintAll(); });
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class MeasureButton : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/measure";
        public MeasureButton() : base("Measure", null, "Measure: click two points for their distance; hover a wall's face for the clear width to the wall across.") { }
        protected override void Run() => MeasureTool.Activate();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawWalls : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/walls";
        public DrawWalls() : base("Walls", "d_editicon.sml", "Draw walls on the active level (Alt+Shift+W).") { }
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Walls);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawFloor : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/floor";
        public DrawFloor() : base("Floor", null, "Draw a floor outline (Alt+Shift+F).") { }
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Floor);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawRailing : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/railing";
        public DrawRailing() : base("Railing", null, "Draw a railing (Alt+Shift+R).") { }
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Railing);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class PlaceOpenings : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/openings";
        public PlaceOpenings() : base("Openings", "d_Prefab Icon", "Click on walls to add windows, doors and niches (Alt+Shift+O).") { }
        protected override void Run() => PlaceOpeningsTool.Activate();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class PlaceColumns : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/columns";
        public PlaceColumns() : base("Columns", "d_PreMatCylinder", "Click to place columns (Alt+Shift+C).") { }
        protected override void Run() => PlaceColumnsTool.Activate();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class AddStairs : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/stairs";

        public AddStairs()
        {
            text = ToolbarItems.Text(Id, "Stairs");
            icon = ToolbarItems.Icon(Id);
            tooltip = "Add stairs at the view's centre on the active level.";
            clicked += () =>
            {
                var menu = new GenericMenu();
                Items(menu, "");
                menu.ShowAsContext();
            };
        }

        /// <summary>The kinds of stairs, as menu items (under a path).</summary>
        internal static void Items(GenericMenu menu, string path)
        {
            foreach (StairPreset p in System.Enum.GetValues(typeof(StairPreset)))
            {
                var pp = p;
                menu.AddItem(new GUIContent(path + ObjectNames.NicifyVariableName(p.ToString())), false, () => Select(StairOps.Create(pp, Parent(out var c), c).gameObject));
            }
            menu.AddItem(new GUIContent(path + "Spiral"), false, () => Select(StairOps.CreateSpiral(Parent(out var c), c).gameObject));
        }

        internal static Transform Parent(out Vector3 local)
        {
            var parent = PartOps.DefaultParent(out _);
            var view = SceneView.lastActiveSceneView;
            Vector3 p = view != null ? view.pivot : Vector3.zero;
            float g = BuilderSettings.instance.SafeGrid;
            local = parent != null ? parent.InverseTransformPoint(p) : p;
            local = new Vector3(Mathf.Round(local.x / g) * g, 0f, Mathf.Round(local.z / g) * g);
            return parent;
        }

        static void Select(GameObject go) => Selection.activeGameObject = go;
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class AddRoof : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/roof";
        public AddRoof() : base("Roof", null, "A roof on the selected closed wall (or a 6 x 4 m roof at the view's centre).") { }
        protected override void Run() => Place();

        internal static void Place()
        {
            var w = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<BuilderWall>() : null;
            if (w != null && w.closed) { Selection.activeGameObject = RoofOps.OnWall(w).gameObject; return; }
            var parent = AddStairs.Parent(out var c);
            Selection.activeGameObject = RoofOps.Create(new[]
            {
                new PlanPoint(c.x + 3f, c.z - 2f), new PlanPoint(c.x + 3f, c.z + 2f), new PlanPoint(c.x - 3f, c.z + 2f), new PlanPoint(c.x - 3f, c.z - 2f),
            }, parent, new Vector3(0f, 2.8f, 0f)).gameObject;
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class AddCutter : EditorToolbarButton
    {
        public const string Id = BuilderOverlay.Id + "/cutter";

        public AddCutter()
        {
            text = ToolbarItems.Text(Id, "Cutter");
            icon = ToolbarItems.Icon(Id);
            tooltip = "A boolean cutter at the view's centre: move it into walls, floors, roofs or meshes to cut them.";
            clicked += () =>
            {
                var menu = new GenericMenu();
                foreach (var shape in new[] { "Box", "Cylinder", "Sphere" })
                {
                    string item = "GameObject/Basic Builder/Boolean Cutter (" + shape + ")";
                    menu.AddItem(new GUIContent(shape), false, () => EditorApplication.ExecuteMenuItem(item));
                }
                menu.ShowAsContext();
            };
        }
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class LibraryButton : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/library";
        public LibraryButton() : base("Library", null, "Ready-made materials, windows and doors: drag them onto walls and faces.") { }
        protected override void Run() => LibraryWindow.Open();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class Styles : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/styles";
        public Styles() : base("Styles", "d_Favorite", "The style library: saved windows, doors and walls.") { }
        protected override void Run() => StylesWindow.Open();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class Bake : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/bake";
        public Bake() : base("Bake", null, "Bake: keep the meshes, remove the settings (Ctrl+Z undoes it).") { }
        protected override void Run() => BakeWindow.Open();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class Help : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/help";
        public Help() : base("?", null, "Quick start.") { }
        protected override void Run() => QuickStartWindow.Open();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class LevelDropdown : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/level";

        public LevelDropdown()
        {
            tooltip = "The active level: new parts go there.";
            clicked += ShowMenu;
            EditorApplication.update += Refresh;
            Selection.selectionChanged += Stale;
            EditorApplication.hierarchyChanged += Stale;
            RegisterCallback<UnityEngine.UIElements.DetachFromPanelEvent>(_ =>
            {
                EditorApplication.update -= Refresh;
                Selection.selectionChanged -= Stale;
                EditorApplication.hierarchyChanged -= Stale;
            });
            Refresh();
        }

        // the building is looked for again only when the selection or the scene changes: looking every frame goes through every building
        Building building;
        bool stale = true;

        void Stale() => stale = true;

        void Refresh()
        {
            if (stale) { building = LevelOps.FindBuilding(); stale = false; }
            var b = building;
            string t = b == null ? "No building" : b.ActiveLevel != null ? b.ActiveLevel.name : b.name;
            if (text != t) text = t;
        }

        void ShowMenu()
        {
            var menu = new GenericMenu();
            var b = LevelOps.FindBuilding();
            if (b == null)
            {
                menu.AddItem(new GUIContent("Create Building"), false, () => Selection.activeGameObject = LevelOps.CreateBuilding("Building", Vector3.zero).gameObject);
                menu.ShowAsContext();
                return;
            }
            foreach (var l in b.GetLevels())
            {
                var level = l;
                menu.AddItem(new GUIContent(l.name), l == b.ActiveLevel, () => LevelOps.SetActive(b, level));
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Add Level Above"), false, () => Selection.activeGameObject = LevelOps.AddLevel(b, true).gameObject);
            menu.AddItem(new GUIContent("Add Basement"), false, () => Selection.activeGameObject = LevelOps.AddLevel(b, false).gameObject);
            menu.AddItem(new GUIContent("Add Floors To Rooms"), false, () => RoomOps.AddFloors(b.ActiveLevel));
            menu.AddItem(new GUIContent("Problems..."), false, ProblemsWindow.Open);
            menu.AddItem(new GUIContent("Add Plan Image (to trace)"), false, () => PlanImageOps.Create(b.ActiveLevel));
            menu.AddItem(new GUIContent("Select Building"), false, () => Selection.activeGameObject = b.gameObject);
            menu.ShowAsContext();
        }
    }

    /// <summary>Shortcuts for the tools (rebind them in Edit > Shortcuts > Basic Builder).</summary>
    static class BuilderShortcuts
    {
        const ShortcutModifiers Mods = ShortcutModifiers.Alt | ShortcutModifiers.Shift;

        [Shortcut("Basic Builder/Draw Walls", typeof(SceneView), KeyCode.W, Mods)] static void Walls() => DrawTool.Activate(DrawTool.Mode.Walls);
        [Shortcut("Basic Builder/Draw Floor", typeof(SceneView), KeyCode.F, Mods)] static void Floor() => DrawTool.Activate(DrawTool.Mode.Floor);
        [Shortcut("Basic Builder/Draw Railing", typeof(SceneView), KeyCode.R, Mods)] static void Railing() => DrawTool.Activate(DrawTool.Mode.Railing);
        [Shortcut("Basic Builder/Place Openings", typeof(SceneView), KeyCode.O, Mods)] static void Openings() => PlaceOpeningsTool.Activate();
        [Shortcut("Basic Builder/Place Columns", typeof(SceneView), KeyCode.C, Mods)] static void Columns() => PlaceColumnsTool.Activate();
        [Shortcut("Basic Builder/Styles", KeyCode.S, Mods)] static void StylesWindowShortcut() => StylesWindow.Open();
    }
}
