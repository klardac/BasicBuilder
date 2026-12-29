using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    internal static class BasicBuilderMenu
    {
        const string Root = "Tools/Basic Builder/";

        [MenuItem("GameObject/Basic Builder/Building", false, 10)]
        static void CreateBuildingFromHierarchy(MenuCommand cmd)
        {
            if (Into3(cmd)) return;
            Selection.activeGameObject = NewBuilding(SpawnPoint(), (cmd.context as GameObject)?.transform);
        }

        [MenuItem(Root + "Create Building", false, 0)]
        static void CreateBuilding()
        {
            Selection.activeGameObject = NewBuilding(SpawnPoint(), null);
        }

        [MenuItem(Root + "Add Level Above", false, 20)]
        static void AddAbove() => Selection.activeGameObject = LevelOps.AddLevel(LevelOps.FindBuilding(), true).gameObject;

        [MenuItem(Root + "Add Basement", false, 21)]
        static void AddBasement() => Selection.activeGameObject = LevelOps.AddLevel(LevelOps.FindBuilding(), false).gameObject;

        [MenuItem(Root + "Add Level Above", true)]
        [MenuItem(Root + "Add Basement", true)]
        static bool HasBuilding() => LevelOps.FindBuilding() != null;

        [MenuItem(Root + "Add Floors To Rooms", false, 23)]
        static void AddRoomFloors()
        {
            var b = LevelOps.FindBuilding();
            var level = b != null ? b.ActiveLevel : null;
            if (level == null) return;
            int n = RoomOps.AddFloors(level);
            Debug.Log($"[Basic Builder] {n} room floor(s) added on {b.name} / {level.name}.");
        }

        [MenuItem(Root + "Add Floors To Rooms", true)]
        static bool CanAddRoomFloors() => LevelOps.FindBuilding() != null && LevelOps.FindBuilding().ActiveLevel != null;

        [MenuItem(Root + "Add Plan Image", false, 23)]
        static void AddPlanImage()
        {
            var tex = Selection.activeObject as Texture2D;
            if (BuilderContext.ActiveBuilding is BuildingData pd && pd.Plan != null) { PlanImageOps.Create(pd, BuilderContext.ActiveLevelId, tex); return; } // M7.5: a 3.0 building's level
            var b = LevelOps.FindBuilding();
            PlanImageOps.Create(b != null ? b.ActiveLevel : null, tex);
        }

        [MenuItem(Root + "Move Selection To Active Level", false, 22)]
        static void MoveToActiveLevel()
        {
            var b = LevelOps.FindBuilding();
            var level = b != null ? b.ActiveLevel : null;
            if (level == null) return;
            int n = LevelOps.MoveToLevel(Selection.transforms, level);
            Debug.Log($"[Basic Builder] Moved {n} object(s) to {b.name} / {level.name}.");
        }

        [MenuItem(Root + "Move Selection To Active Level", true)]
        static bool CanMoveToActiveLevel()
        {
            var b = LevelOps.FindBuilding();
            return b != null && b.ActiveLevel != null && Selection.transforms.Length > 0;
        }

        [MenuItem(Root + "Draw Walls", false, 30)]
        static void DrawWalls() => DrawTool.Activate(DrawTool.Mode.Walls);

        [MenuItem(Root + "Draw Floor", false, 31)]
        static void DrawFloor() => DrawTool.Activate(DrawTool.Mode.Floor);

        [MenuItem(Root + "Draw Railing", false, 34)]
        static void DrawRailing() => DrawTool.Activate(DrawTool.Mode.Railing);

        [MenuItem(Root + "Cut Opening Into Selected Mesh", false, 35)]
        static void CutIntoMesh()
        {
            var o = OpeningOps.AddToMesh(Selection.activeGameObject);
            if (o != null) Selection.activeGameObject = o.gameObject;
        }

        [MenuItem(Root + "Cut Opening Into Selected Mesh", true)]
        static bool CanCutIntoMesh()
        {
            var go = Selection.activeGameObject;
            return go != null && go.GetComponent<MeshFilter>() != null && go.GetComponent<BuilderWall>() == null && go.GetComponent<BuilderFloor>() == null && go.GetComponentInParent<BuildingData>(true) == null; // M7.6b: not a 3.0 building
        }

        [MenuItem(Root + "Place Openings", false, 32)]
        static void PlaceOpenings() => PlaceOpeningsTool.Activate();

        [MenuItem(Root + "Place Columns", false, 33)]
        static void PlaceColumns() => PlaceColumnsTool.Activate();

        [MenuItem("GameObject/Basic Builder/Column (Square)", false, 13)]
        static void CreateSquareColumn(MenuCommand cmd) => CreateColumn(cmd, ColumnSection.Rectangle, ColumnPreset.Pillar);

        [MenuItem("GameObject/Basic Builder/Column (Round, Classical)", false, 14)]
        static void CreateRoundColumn(MenuCommand cmd) => CreateColumn(cmd, ColumnSection.Round, ColumnPreset.Classical);

        static void CreateColumn(MenuCommand cmd, ColumnSection section, ColumnPreset preset)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            c.y = 0f;
            Selection.activeGameObject = ColumnOps.Create(section, preset, parent, c).gameObject;
        }

        [MenuItem("GameObject/Basic Builder/Stairs (Straight)", false, 15)]
        static void CreateStraightStairs(MenuCommand cmd) => CreateStairs(cmd, StairPreset.Straight);

        [MenuItem("GameObject/Basic Builder/Stairs (L)", false, 16)]
        static void CreateLStairs(MenuCommand cmd) => CreateStairs(cmd, StairPreset.LShape);

        [MenuItem("GameObject/Basic Builder/Stairs (U)", false, 17)]
        static void CreateUStairs(MenuCommand cmd) => CreateStairs(cmd, StairPreset.UShape);

        static void CreateStairs(MenuCommand cmd, StairPreset preset)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            c.y = 0f;
            Selection.activeGameObject = StairOps.Create(preset, parent, c).gameObject;
        }

        [MenuItem("GameObject/Basic Builder/Railing", false, 18)]
        static void CreateRailing(MenuCommand cmd)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            var rl = RailingOps.Create(new[] { new PlanPoint(c.x - 1.5f, c.z), new PlanPoint(c.x + 1.5f, c.z) }, false, parent, new Vector3(0f, 0f, 0f));
            Selection.activeGameObject = rl.gameObject;
        }

        [MenuItem("GameObject/Basic Builder/Roof", false, 19)]
        static void CreateRoof(MenuCommand cmd)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            var rf = RoofOps.Create(new[] { new PlanPoint(c.x + 3f, c.z - 2f), new PlanPoint(c.x + 3f, c.z + 2f), new PlanPoint(c.x - 3f, c.z + 2f), new PlanPoint(c.x - 3f, c.z - 2f) },
                parent, new Vector3(0f, 2.8f, 0f));
            Selection.activeGameObject = rf.gameObject;
        }

        [MenuItem("GameObject/Basic Builder/Spiral Stairs", false, 17)]
        static void CreateSpiralStairs(MenuCommand cmd)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            c.y = 0f;
            Selection.activeGameObject = StairOps.CreateSpiral(parent, c).gameObject;
        }

        [MenuItem("GameObject/Basic Builder/Boolean Cutter (Box)", false, 40)]
        static void CreateCutterBox(MenuCommand cmd) => CreateCutter(cmd, PrimitiveType.Cube, new Vector3(1f, 1.2f, 1f));

        [MenuItem("GameObject/Basic Builder/Boolean Cutter (Cylinder)", false, 41)]
        static void CreateCutterCylinder(MenuCommand cmd) => CreateCutter(cmd, PrimitiveType.Cylinder, new Vector3(1f, 0.6f, 1f));

        [MenuItem("GameObject/Basic Builder/Boolean Cutter (Sphere)", false, 42)]
        static void CreateCutterSphere(MenuCommand cmd) => CreateCutter(cmd, PrimitiveType.Sphere, Vector3.one);

        static void CreateCutter(MenuCommand cmd, PrimitiveType shape, Vector3 scale)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            var go = GameObject.CreatePrimitive(shape);
            go.name = "Boolean Cutter (" + (shape == PrimitiveType.Cube ? "Box" : shape.ToString()) + ")";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Object.DestroyImmediate(go.GetComponent<MeshRenderer>()); // the cutter is drawn as a gizmo
            go.transform.SetParent(parent, false);
            go.transform.position = SpawnPoint() + Vector3.up * 1.2f;
            go.transform.localScale = scale;
            go.AddComponent<BuilderBooleanCutter>();
            Undo.RegisterCreatedObjectUndo(go, "Create Boolean Cutter");
            Selection.activeGameObject = go;
            BuilderSystem.MarkDirty();
        }

        [MenuItem("GameObject/Basic Builder/Wall", false, 11)]
        static void CreateWall(MenuCommand cmd)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            var w = PartOps.CreateWall(new[] { new PlanPoint(c.x - 2f, c.z), new PlanPoint(c.x + 2f, c.z) }, false, parent, BuilderSettings.instance.wallThickness);
            Selection.activeGameObject = w.gameObject;
        }

        [MenuItem("GameObject/Basic Builder/Floor", false, 12)]
        static void CreateFloor(MenuCommand cmd)
        {
            if (Into3(cmd)) return;
            var parent = (cmd.context as GameObject)?.transform ?? PartOps.DefaultParent(out _);
            Vector3 c = parent != null ? parent.InverseTransformPoint(SpawnPoint()) : SpawnPoint();
            var f = PartOps.CreateFloor(new[]
            {
                new PlanPoint(c.x + 2f, c.z - 2f), new PlanPoint(c.x + 2f, c.z + 2f), new PlanPoint(c.x - 2f, c.z + 2f), new PlanPoint(c.x - 2f, c.z - 2f),
            }, parent);
            Selection.activeGameObject = f.gameObject;
        }

        [MenuItem(Root + "Bake...", false, 49)]
        static void OpenBakeWindow() => BakeWindow.Open();

        [MenuItem(Root + "Bake Selection", false, 50)]
        static void BakeSelection()
        {
            // M7.6b: a 3.0 building bakes by its plan, the rest as 2.x parts
            var sel = Selection.gameObjects;
            var plans = new System.Collections.Generic.List<BuildingData>();
            foreach (var go in sel) if (go.TryGetComponent(out BuildingData d)) plans.Add(d);
            if (plans.Count > 0) PlanBake.Bake(plans, BakeMode.Copy); // M8.2: as copies, the meshes they share one asset
            var old = System.Array.FindAll(sel, go => go != null && go.GetComponent<BuildingData>() == null);
            if (old.Length > 0) BakeOps.BakeWithConfirm(old);
        }

        [MenuItem(Root + "Bake Selection", true)]
        static bool CanBakeSelection() => Selection.gameObjects.Length > 0;

        [MenuItem(Root + "Bake Building", false, 51)]
        static void BakeBuilding()
        {
            var b = LevelOps.FindBuilding();
            if (b != null) BakeOps.BakeWithConfirm(new[] { b.gameObject });
        }

        [MenuItem(Root + "Bake Building", true)]
        static bool CanBakeBuilding() => LevelOps.FindBuilding() != null;

        [MenuItem(Root + "Rebuild All", false, 52)]
        static void RebuildAll() => BuilderSystem.RefreshAll(true);

        [MenuItem(Root + "Texel Density Checker", false, 40)]
        static void ToggleChecker() => TexelChecker.Enabled = !TexelChecker.Enabled;

        [MenuItem(Root + "Texel Density Checker", true)]
        static bool ToggleCheckerValidate()
        {
            Menu.SetChecked(Root + "Texel Density Checker", TexelChecker.Enabled);
            return true;
        }

        [MenuItem(Root + "Create Sample Scene", false, 60)]
        static void CreateTestScene() => UvTestScene.Create();

        [MenuItem(Root + "Styles", false, 45)]
        static void OpenStyles() => StylesWindow.Open();

        [MenuItem(Root + "Quick Start", false, 99)]
        static void OpenQuickStart() => QuickStartWindow.Open();

        [MenuItem(Root + "Settings...", false, 100)]
        static void OpenSettings() => SettingsService.OpenProjectSettings(BuilderSettingsProvider.Path);

        /// <summary>The Scene view's pivot, on the ground and snapped to the grid.</summary>
        /// <summary>
        /// M7.7: an empty building of the system new buildings are made with (a 3.0 one: one level, one Undo step); its object.
        /// </summary>
        internal static GameObject NewBuilding(Vector3 at, Transform parent)
        {
            if (BuilderContext.NewBuildingSystem != BackendKind.Plan) return LevelOps.CreateBuilding("Building", at, parent).gameObject;
            var go = new GameObject("Building");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = at;
            if (parent == null) UnityEditor.SceneManagement.StageUtility.PlaceGameObjectInCurrentStage(go);
            go.AddComponent<BuildingData>();
            Undo.RegisterCreatedObjectUndo(go, "Create Building");
            return go;
        }

        // M7.6b: a 2.x part made inside a 3.0 building would be lost to its plan
        static bool Into3(MenuCommand cmd)
        {
            var go = cmd.context as GameObject;
            if (go == null || go.GetComponentInParent<BuildingData>(true) == null) return false;
            BuilderToolRouter.Refuse("That is a 3.0 building: add its parts with the toolbar or its right-click menu.");
            return true;
        }

        static Vector3 SpawnPoint()
        {
            var view = SceneView.lastActiveSceneView;
            Vector3 p = view != null ? view.pivot : Vector3.zero;
            float g = BuilderSettings.instance.SafeGrid;
            return new Vector3(Mathf.Round(p.x / g) * g, 0f, Mathf.Round(p.z / g) * g);
        }
    }
}
