using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>Which building system a selection is made of: 2.x (parts as GameObjects) or 3.0 (a building plan).</summary>
    internal enum BackendKind { None, Legacy, Plan, Mixed }

    /// <summary>What a backend can do. A tool needs one or more of these; one it lacks stays off, with the reason.</summary>
    [Flags]
    internal enum Capability
    {
        None = 0,
        DrawWall = 1 << 0,
        CreateRoom = 1 << 1,
        CreateHouse = 1 << 2,
        PlaceOpening = 1 << 3,
        EditRoof = 1 << 4,
        AddStairs = 1 << 5,
        Paint = 1 << 6,
        Bake = 1 << 7,
        Convert = 1 << 8,
        DrawFloor = 1 << 9,
        DrawRailing = 1 << 10,
        PlaceColumns = 1 << 11,
        AddCutter = 1 << 12,
        MirrorArray = 1 << 13,
    }

    /// <summary>One building system behind the shared tools: whether an object is its, and what it can do.</summary>
    internal interface IBuilderBackend
    {
        BackendKind Kind { get; }
        /// <summary>Its name as the user sees it.</summary>
        string Name { get; }
        /// <summary>What it can do now (for a selection of its own, or for a new building).</summary>
        Capability Capabilities { get; }
        /// <summary>Whether <paramref name="go"/> is a part of this system; its building (null for a part on its own).</summary>
        bool Owns(GameObject go, out Object building);
    }

    /// <summary>Basic Builder 2.x: buildings, levels and parts as GameObjects.</summary>
    internal sealed class LegacyBackend : IBuilderBackend
    {
        public BackendKind Kind => BackendKind.Legacy;
        public string Name => "Legacy 2.x";
        public Capability Capabilities => (Capability)~0;

        public bool Owns(GameObject go, out Object building)
        {
            building = null;
            if (go == null || go.GetComponentInParent<BuildingData>(true) != null) return false;
            var b = go.GetComponentInParent<Building>(true);
            if (b != null) { building = b; return true; }
            if (go.TryGetComponent<BuilderPlanImage>(out var img) && img.building != null) return false; // M7.6b: a 3.0 building's
            // a part of its own (a wall, a roof... outside any building)
            foreach (var c in go.GetComponents<MonoBehaviour>())
                if (c != null && c.GetType().Namespace == "BasicBuilder" && c.GetType().Name.StartsWith("Builder")) return true;
            return false;
        }
    }

    /// <summary>
    /// Basic Builder 3.0 alpha: a building is one <see cref="BuildingData"/> and its plan. Its tools come in step by step (M2 on):
    /// until a tool is moved, the plan cannot do it, and the tool says so.
    /// </summary>
    internal sealed class PlanBackend : IBuilderBackend
    {
        public BackendKind Kind => BackendKind.Plan;
        public string Name => "Plan 3.0 Alpha";
        /// <summary>The tools that write a BuildingPlan (M2 adds them one by one).</summary>
        public Capability Capabilities => Capability.DrawWall | Capability.CreateRoom | Capability.DrawFloor | Capability.EditRoof | Capability.PlaceOpening | Capability.AddStairs | Capability.DrawRailing | Capability.CreateHouse | Capability.Paint | Capability.PlaceColumns | Capability.AddCutter | Capability.MirrorArray | Capability.Bake; // M7.7: their 3.0 ways

        public bool Owns(GameObject go, out Object building)
        {
            building = go != null ? go.GetComponentInParent<BuildingData>(true) : null;
            // M7.6b: a plan image lies beside its 3.0 building, on one of its levels
            if (building == null && go != null && go.TryGetComponent<BuilderPlanImage>(out var img) && img.building != null) building = img.building;
            return building != null;
        }
    }

    /// <summary>
    /// What Basic Builder is working on now: the system, building, level and part the selection is in, the active tool and
    /// what can be done. Editor-only and never saved: no scene file, no Undo step. Worked out again when the selection (Unity's
    /// or Basic Builder's own part selection), the stage or the scene changes; never every frame.
    /// </summary>
    [InitializeOnLoad]
    internal static class BuilderContext
    {
        public static readonly LegacyBackend Legacy = new LegacyBackend();
        public static readonly PlanBackend Plan = new PlanBackend();
        static readonly IBuilderBackend[] backends = { Legacy, Plan };

        public static BackendKind ActiveBackend { get; private set; }
        /// <summary>A 2.x <see cref="Building"/> or a 3.0 <see cref="BuildingData"/>; null with no building (or more than one).</summary>
        public static Object ActiveBuilding { get; private set; }
        /// <summary>A 2.x level's object, or a 3.0 level's id.</summary>
        public static BuildingLevel ActiveLevel { get; private set; }
        public static PartId ActiveLevelId { get; private set; }
        /// <summary>The selected 2.x part's object, or the selected 3.0 part.</summary>
        public static GameObject ActivePart { get; private set; }
        public static PartRef ActivePlanPart { get; private set; }
        public static PartKind ActiveSubElement { get; private set; }
        /// <summary>The tool last started through the router (its name).</summary>
        public static string ActiveTool { get; internal set; }
        /// <summary>The stage the context is about: the prefab being edited, or the main stage.</summary>
        public static UnityEditor.SceneManagement.Stage Stage { get; private set; }
        public static Capability Capabilities { get; private set; }
        /// <summary>The backends of the selection (empty with nothing of Basic Builder's selected).</summary>
        public static IReadOnlyList<IBuilderBackend> Selected => selectedBackends;

        static readonly List<IBuilderBackend> selectedBackends = new List<IBuilderBackend>();

        public static event Action Changed;

        const string PrefKey = "BasicBuilder.NewBuildingSystem";

        /// <summary>The system new standalone buildings are made with (Legacy until the 3.0 tools are all there).</summary>
        public static BackendKind NewBuildingSystem
        {
            get => EditorPrefs.GetInt(PrefKey, (int)BackendKind.Legacy) == (int)BackendKind.Plan ? BackendKind.Plan : BackendKind.Legacy;
            set { EditorPrefs.SetInt(PrefKey, (int)(value == BackendKind.Plan ? BackendKind.Plan : BackendKind.Legacy)); Refresh(); }
        }

        public static IBuilderBackend Backend(BackendKind kind) => kind == BackendKind.Plan ? Plan : kind == BackendKind.Legacy ? Legacy : null;

        static BuilderContext()
        {
            Selection.selectionChanged += Refresh;
            DirectEdit.SelectionChanged += Refresh;
            PrefabStage.prefabStageOpened += _ => Refresh();
            PrefabStage.prefabStageClosing += _ => EditorApplication.delayCall += Refresh;
            EditorSceneManager.activeSceneChangedInEditMode += (_, _) => Refresh();
            EditorApplication.delayCall += Refresh;
        }

        /// <summary>Works the context out again from the selection.</summary>
        public static void Refresh()
        {
            Stage = StageUtility.GetCurrentStage();
            selectedBackends.Clear();
            var buildings = new HashSet<Object>();
            GameObject part = null;
            foreach (var go in Selection.gameObjects)
            {
                if (go == null || StageUtility.GetStage(go) != Stage) continue;
                foreach (var b in backends)
                    if (b.Owns(go, out var building))
                    {
                        if (!selectedBackends.Contains(b)) selectedBackends.Add(b);
                        if (building != null) buildings.Add(building);
                        part ??= go;
                        break;
                    }
            }
            // Basic Builder's own selection of a 3.0 part (it leaves Unity's selection alone)
            ActivePlanPart = default;
            ActiveSubElement = PartKind.None;
            ActiveLevelId = PartId.None;
            // it counts only with Unity's selection empty or its building alone: a part selection Unity's selection has moved on
            // from is old (it ends on the next update), never half of a Mixed selection
            if (DirectEdit.SelectedPart(out var data, out var id) && StageUtility.GetStage(data.gameObject) == Stage
                && (Selection.objects.Length == 0 || (Selection.objects.Length == 1 && Selection.activeGameObject == data.gameObject)))
            {
                if (!selectedBackends.Contains(Plan)) selectedBackends.Add(Plan);
                buildings.Add(data);
                ActivePlanPart = new PartRef(data, id);
                if (data.TryFind(id, out var found)) ActiveSubElement = found.kind;
                ActiveLevelId = LevelOf(data, id);
            }

            ActiveBackend = selectedBackends.Count == 0 ? BackendKind.None : selectedBackends.Count == 1 ? selectedBackends[0].Kind : BackendKind.Mixed;
            ActiveBuilding = buildings.Count == 1 ? buildings.First() : null;
            ActivePart = part;
            ActiveLevel = ActiveBuilding is Building lb ? lb.ActiveLevel : null;
            if (ActiveBuilding is BuildingData pd && ActiveLevelId.IsNone && pd.Plan != null && pd.Plan.levels.Count > 0) ActiveLevelId = pd.Plan.levels[0].id;

            // with nothing selected: what new buildings are made with; with both systems selected: what both can do
            // with both systems selected: nothing (no tool writes to two systems at once)
            Capabilities = ActiveBackend == BackendKind.None ? Backend(NewBuildingSystem).Capabilities
                : ActiveBackend == BackendKind.Mixed ? Capability.None : selectedBackends[0].Capabilities;
            Changed?.Invoke();
        }

        /// <summary>The level a 3.0 part is on (its wall's, floor's, roof's...); none for the building itself.</summary>
        internal static PartId LevelOf(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return PartId.None;
            var p = d.Plan;
            switch (part.kind)
            {
                case PartKind.Level: return id;
                case PartKind.Wall: return p.walls[part.index].level;
                case PartKind.Corner: case PartKind.Edge: case PartKind.Moulding: return p.walls[part.wall].level;
                case PartKind.Opening: return d.TryFind(p.openings[part.index].wall, out var w) ? p.walls[w.index].level : PartId.None;
                case PartKind.Floor: return p.floors[part.index].level;
                case PartKind.FloorCorner: case PartKind.FloorEdge: case PartKind.Hole: case PartKind.Rug: return p.floors[part.wall].level;
                case PartKind.Room: return p.rooms[part.index].level;
                case PartKind.Roof: return p.roofs[part.index].level;
                case PartKind.RoofCorner: case PartKind.RoofEdge: case PartKind.RoofPart: return p.roofs[part.wall].level;
                case PartKind.Stairs: return p.stairs[part.index].level;
                case PartKind.Railing: return p.railings[part.index].level;
                case PartKind.Column: return p.columns[part.index].level;
                case PartKind.Cutter: return p.cutters[part.index].level;
                case PartKind.Array:
                    foreach (var s in p.arrays[part.index].sources) { var l = LevelOf(d, s); if (!l.IsNone) return l; }
                    return PartId.None;
                default: return PartId.None;
            }
        }
    }
}
