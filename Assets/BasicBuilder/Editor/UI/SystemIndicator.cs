using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The toolbar's system indicator: which system the selected building is made with (Legacy 2.x, Plan 3.0 Alpha, Mixed), its
    /// name and level; with no building selected, what new buildings are made with, and a menu to choose it. On a building it
    /// only tells: a building's system is never switched here (converting is its own command).
    /// </summary>
    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class SystemIndicator : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/system";

        public SystemIndicator()
        {
            clicked += ShowMenu;
            BuilderContext.Changed += Show;
            RegisterCallback<DetachFromPanelEvent>(_ => BuilderContext.Changed -= Show);
            style.borderLeftWidth = 4f;
            Show();
        }

        /// <summary>What the indicator says and its colour mark, for a context (also for tests).</summary>
        internal static (string text, string tip, Color mark) Look()
        {
            var kind = BuilderContext.ActiveBackend;
            string where = BuilderContext.ActiveBuilding != null ? " · " + BuilderContext.ActiveBuilding.name : "";
            if (BuilderContext.ActiveBuilding is Building b && b.ActiveLevel != null) where += " · " + b.ActiveLevel.name;
            if (BuilderContext.ActiveBuilding is BuildingData d && !BuilderContext.ActiveLevelId.IsNone)
            {
                int i = d.Plan.levels.FindIndex(l => l.id == BuilderContext.ActiveLevelId);
                if (i >= 0) where += " · Level " + (i + 1);
            }
            return kind switch
            {
                BackendKind.Legacy => ("Legacy 2.x" + where, "This building is made with Basic Builder 2.x (its parts are GameObjects).", Mark(0.6f, 0.6f, 0.6f)),
                BackendKind.Plan => ("Plan 3.0 Alpha" + where, "This building is made with the Basic Builder 3.0 plan (one object, its parts are data).", Mark(0.15f, 0.7f, 0.7f)),
                BackendKind.Mixed => ("Mixed", "2.x and 3.0 parts are selected together: only what both can do is on.", Mark(0.95f, 0.55f, 0.1f)),
                _ => ("New Building Mode · " + BuilderContext.Backend(BuilderContext.NewBuildingSystem).Name, "No building selected: new buildings are made with this system (click to choose).", Color.clear),
            };
        }

        static Color Mark(float r, float g, float b) => new Color(r, g, b, 1f);

        void Show()
        {
            var (t, tip, mark) = Look();
            if (text != t) text = t;
            tooltip = tip;
            style.borderLeftColor = mark;
        }

        void ShowMenu()
        {
            var menu = new GenericMenu();
            if (BuilderContext.ActiveBackend == BackendKind.None)
            {
                menu.AddItem(new GUIContent("New Buildings/Legacy 2.x"), BuilderContext.NewBuildingSystem == BackendKind.Legacy, () => BuilderContext.NewBuildingSystem = BackendKind.Legacy);
                menu.AddItem(new GUIContent("New Buildings/Plan 3.0 Alpha"), BuilderContext.NewBuildingSystem == BackendKind.Plan, () => BuilderContext.NewBuildingSystem = BackendKind.Plan);
            }
            else
            {
                menu.AddDisabledItem(new GUIContent(Look().text));
                menu.AddDisabledItem(new GUIContent("A building keeps its system: converting is a command of its own."));
            }
            menu.ShowAsContext();
        }
    }
}
