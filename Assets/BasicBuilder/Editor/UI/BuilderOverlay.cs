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
        readonly string tip;

        protected BuilderButton(string text, string icon, string tip)
        {
            // the icon and name the toolbar's settings give it
            string id = (string)GetType().GetField("Id")?.GetValue(null);
            this.icon = ToolbarItems.Icon(id);
            this.text = ToolbarItems.Text(id, text);
            this.tip = tip;
            tooltip = tip;
            // through the router: on the selected building's system, or off with the reason
            clicked += () => { if (Need == Capability.None) Run(); else BuilderToolRouter.Run(Need, What, Run); };
            if (Need == Capability.None) return;
            BuilderContext.Changed += Sync;
            RegisterCallback<DetachFromPanelEvent>(_ => BuilderContext.Changed -= Sync);
            Sync();
        }

        /// <summary>What the tool needs of the system (none: it works with any).</summary>
        protected virtual Capability Need => Capability.None;
        /// <summary>The tool's name in a message ("Walls are not available for Plan buildings yet.").</summary>
        protected virtual string What => text;

        void Sync() => ToolSync(this, Need, What, tip);

        /// <summary>A tool's button on or off for the context, its tooltip saying why when off.</summary>
        internal static void ToolSync(VisualElement button, Capability need, string what, string tip)
        {
            string why = BuilderToolRouter.WhyNot(need, what);
            button.SetEnabled(why == null);
            button.tooltip = why == null ? tip : why + "\n\n" + tip;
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
                Item(m, "Railing", Capability.DrawRailing, "Railings", () => DrawTool.Activate(DrawTool.Mode.Railing));
                Item(m, "Columns", Capability.PlaceColumns, "Columns", PlaceColumnsTool.Activate);
                if (BuilderToolRouter.CanRun(Capability.AddStairs)) AddStairs.Items(m, "Stairs/");
                else m.AddDisabledItem(new GUIContent("Stairs"));
                Item(m, "Roof", Capability.EditRoof, "Roofs", AddRoof.Place);
                m.ShowAsContext();
            };
        }

        /// <summary>A menu item for a tool: greyed out (with the reason as its name) when the system cannot do it.</summary>
        internal static void Item(GenericMenu m, string name, Capability need, string what, GenericMenu.MenuFunction run)
        {
            string why = BuilderToolRouter.WhyNot(need, what);
            if (why == null) m.AddItem(new GUIContent(name), false, () => BuilderToolRouter.Run(need, what, () => run()));
            else m.AddDisabledItem(new GUIContent(name + "  (" + why + ")"));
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
        protected override Capability Need => Capability.MirrorArray;
        protected override string What => "Mirror / Array tools";
        protected override void Run() => MirrorArrayTool.Activate();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawHouse : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/house";
        public DrawHouse() : base("House", null, "Click its corners (square turns, any shape: L, T...): a finished house inside them, with a hall, rooms, doors, windows, stairs and a roof.") { }
        protected override Capability Need => Capability.CreateHouse;
        protected override string What => "Houses";
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.House);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawRoom : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/room";
        public DrawRoom() : base("Room", null, "Click two opposite corners: walls, a floor and (if you like) a roof in one go.") { }
        protected override Capability Need => Capability.CreateRoom;
        protected override string What => "Rooms";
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
        protected override Capability Need => Capability.DrawWall;
        protected override string What => "Walls";
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Walls);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawFloor : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/floor";
        public DrawFloor() : base("Floor", null, "Draw a floor outline (Alt+Shift+F).") { }
        protected override Capability Need => Capability.DrawFloor;
        protected override string What => "Floors";
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Floor);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class DrawRailing : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/railing";
        public DrawRailing() : base("Railing", null, "Draw a railing (Alt+Shift+R).") { }
        protected override Capability Need => Capability.DrawRailing;
        protected override string What => "Railings";
        protected override void Run() => DrawTool.Activate(DrawTool.Mode.Railing);
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class PlaceOpenings : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/openings";
        public PlaceOpenings() : base("Openings", "d_Prefab Icon", "Click on walls to add windows, doors and niches (Alt+Shift+O).") { }
        protected override Capability Need => Capability.PlaceOpening;
        protected override string What => "Openings";
        protected override void Run() => PlaceOpeningsTool.Activate();
    }

    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class PlaceColumns : BuilderButton
    {
        public const string Id = BuilderOverlay.Id + "/columns";
        public PlaceColumns() : base("Columns", "d_PreMatCylinder", "Click to place columns (Alt+Shift+C).") { }
        protected override Capability Need => Capability.PlaceColumns;
        protected override string What => "Columns";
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
            const string tip = "Add stairs at the view's centre on the active level.";
            tooltip = tip;
            clicked += () =>
            {
                if (!BuilderToolRouter.Allow(Capability.AddStairs, "Stairs")) return;
                var menu = new GenericMenu();
                Items(menu, "");
                menu.ShowAsContext();
            };
            void Sync() => BuilderButton.ToolSync(this, Capability.AddStairs, "Stairs", tip);
            BuilderContext.Changed += Sync;
            RegisterCallback<DetachFromPanelEvent>(_ => BuilderContext.Changed -= Sync);
            Sync();
        }

        /// <summary>Spiral stairs at the view's centre on the 3.0 building's active level (M7.6b).</summary>
        internal static void Spiral()
        {
            var t = DrawTarget.Current();
            if (t.data == null) { BuilderToolRouter.Refuse("Select a 3.0 building first: spiral stairs go on one of its levels."); return; }
            var view = SceneView.lastActiveSceneView;
            var at = t.ToLocal(view != null ? view.pivot : t.data.transform.position);
            DirectEdit.AddSpiralStairs(t.data, t.level.IsNone ? t.data.Plan.levels[0].id : t.level, new Vector2(at.x, at.z));
        }

        /// <summary>The kinds of stairs, as menu items (under a path).</summary>
        internal static void Items(GenericMenu menu, string path)
        {
            if (DrawTarget.Current().IsPlan)
            {
                // a 3.0 building (or a new one): drawn by their foot and the way up
                foreach (StairPreset p in System.Enum.GetValues(typeof(StairPreset)))
                {
                    var pp = p;
                    menu.AddItem(new GUIContent(path + "Draw " + ObjectNames.NicifyVariableName(p.ToString())), false, () =>
                    {
                        EditorPrefs.SetInt("BasicBuilder.Draw.Stairs", (int)pp);
                        DrawTool.Activate(DrawTool.Mode.Stairs);
                    });
                }
                if (DrawTarget.Current().data != null) menu.AddItem(new GUIContent(path + "Spiral (at the view's centre)"), false, AddStairs.Spiral); // M7.6b
                return;
            }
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
        protected override Capability Need => Capability.EditRoof;
        protected override string What => "Roofs";
        protected override void Run() => Place();

        internal static void Place()
        {
            var target = DrawTarget.Current();
            if (target.IsPlan)
            {
                // a 3.0 building (or a new one): into its plan, at the view's centre on the level's floor when nothing is selected
                var view = SceneView.lastActiveSceneView;
                var at = view != null ? view.pivot : Vector3.zero;
                float g = BuilderSettings.instance.SafeGrid;
                at = new Vector3(Mathf.Round(at.x / g) * g, target.floorY, Mathf.Round(at.z / g) * g);
                if (PlanDraw.Roof(target, at).IsNone) BuilderToolRouter.Refuse("That would break the building's plan, so no roof was made.");
                return;
            }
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
            const string tip = "A boolean cutter at the view's centre: move it into walls, floors, roofs or meshes to cut them.";
            tooltip = tip;
            void Sync() => BuilderButton.ToolSync(this, Capability.AddCutter, "Cutters", tip);
            BuilderContext.Changed += Sync;
            RegisterCallback<DetachFromPanelEvent>(_ => BuilderContext.Changed -= Sync);
            Sync();
            clicked += () =>
            {
                if (!BuilderToolRouter.Allow(Capability.AddCutter, "Cutters")) return;
                if (BuilderContext.ActiveBackend == BackendKind.Plan) { PlanCutter(); return; } // M7.7
                var menu = new GenericMenu();
                foreach (var shape in new[] { "Box", "Cylinder", "Sphere" })
                {
                    string item = "GameObject/Basic Builder/Boolean Cutter (" + shape + ")";
                    menu.AddItem(new GUIContent(shape), false, () => EditorApplication.ExecuteMenuItem(item));
                }
                menu.ShowAsContext();
            };
        }

        /// <summary>M7.7: a 3.0 cutter through the selected part, selected.</summary>
        internal static void PlanCutter()
        {
            var at = BuilderContext.ActivePlanPart;
            if (at.building == null || at.id.IsNone || at.id == at.building.Id) { BuilderToolRouter.Refuse("Select a part of the 3.0 building (a wall, a floor, a roof...): the cutter goes through it."); return; }
            var c = PlanInspector.AddCutter(at.building, at.id);
            if (c.IsNone) BuilderToolRouter.Refuse("That part cannot be cut.");
            else DirectEdit.SelectId(at.building, c);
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
        protected override Capability Need => Capability.Bake;
        protected override string What => "Bake tools";
        protected override void Run()
        {
            // M7.7 / M8.2: a 3.0 building bakes by its plan: as a copy next to it (it stays), or in its place (backed up first)
            if (BuilderContext.ActiveBuilding is BuildingData d)
            {
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent("Bake As Copy"), false, () => { if (PlanBake.Bake(d, PlanBake.Folder, BakeMode.Copy) is GameObject baked) Selection.activeGameObject = baked; });
                menu.AddItem(new GUIContent("Bake In Place (backed up first)"), false, () => { if (PlanBake.Bake(d, PlanBake.Folder, BakeMode.InPlace) is GameObject baked) Selection.activeGameObject = baked; });
                menu.ShowAsContext();
                return;
            }
            BakeWindow.Open();
        }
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
            // a 3.0 building's level is on the system indicator; this menu is the 2.x levels'
            // M7.7: a 3.0 building's levels (its active one: the selected part's)
            var pd = BuilderContext.ActiveBackend == BackendKind.Plan ? BuilderContext.ActiveBuilding as BuildingData : null;
            bool off = BuilderContext.ActiveBackend == BackendKind.Mixed || BuilderContext.ActiveBackend == BackendKind.Plan && pd == null;
            if (enabledSelf == off) SetEnabled(!off);
            string t;
            if (pd != null) { int i = pd.Plan.levels.FindIndex(l => l.id == BuilderContext.ActiveLevelId); t = "Level " + (Mathf.Max(0, i) + 1); }
            else { var b = building; t = b == null ? "No building" : b.ActiveLevel != null ? b.ActiveLevel.name : b.name; }
            if (text != t) text = t;
        }

        void ShowMenu()
        {
            var menu = new GenericMenu();
            if (BuilderContext.ActiveBackend == BackendKind.Plan && BuilderContext.ActiveBuilding is BuildingData pd)
            {
                // M7.7: a level of the 3.0 building, selected (new parts go on it)
                for (int i = 0; i < pd.Plan.levels.Count; i++)
                {
                    var id = pd.Plan.levels[i].id;
                    menu.AddItem(new GUIContent("Level " + (i + 1)), id == BuilderContext.ActiveLevelId, () => DirectEdit.SelectId(pd, id));
                }
                menu.ShowAsContext();
                return;
            }
            var b = LevelOps.FindBuilding();
            if (b == null)
            {
                menu.AddItem(new GUIContent("Create Building"), false, () => Selection.activeGameObject = BasicBuilderMenu.NewBuilding(Vector3.zero, null));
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

        // (each tool's Activate asks the router first)
        [Shortcut("Basic Builder/Draw Walls", typeof(SceneView), KeyCode.W, Mods)] static void Walls() => DrawTool.Activate(DrawTool.Mode.Walls);
        [Shortcut("Basic Builder/Draw Floor", typeof(SceneView), KeyCode.F, Mods)] static void Floor() => DrawTool.Activate(DrawTool.Mode.Floor);
        [Shortcut("Basic Builder/Draw Railing", typeof(SceneView), KeyCode.R, Mods)] static void Railing() => DrawTool.Activate(DrawTool.Mode.Railing);
        [Shortcut("Basic Builder/Place Openings", typeof(SceneView), KeyCode.O, Mods)] static void Openings() => PlaceOpeningsTool.Activate();
        [Shortcut("Basic Builder/Place Columns", typeof(SceneView), KeyCode.C, Mods)] static void Columns() => PlaceColumnsTool.Activate();
        [Shortcut("Basic Builder/Styles", KeyCode.S, Mods)] static void StylesWindowShortcut() => StylesWindow.Open();
    }
}
