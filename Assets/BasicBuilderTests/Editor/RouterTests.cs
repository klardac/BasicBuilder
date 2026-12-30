using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M0: the shared tools route to the selected building's system (2.x or 3.0), never quietly to the other one; the context
    /// is worked out from the selection without Undo steps; the system indicator says which system is in use.
    /// </summary>
    public class RouterTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        BackendKind pref;

        [SetUp]
        public void SetUp()
        {
            pref = BuilderContext.NewBuildingSystem;
            BuilderContext.NewBuildingSystem = BackendKind.Legacy;
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            BuilderContext.NewBuildingSystem = pref;
            BuilderContext.Refresh();
        }

        Building Legacy(float x)
        {
            var b = LevelOps.CreateBuilding("Router 2.x", new Vector3(x, 0f, 0f));
            made.Add(b.gameObject);
            PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0f, 0f)), new PlanPoint(new Vector2(4f, 0f)) }, false, b.GetLevels()[0].transform, 0.2f, "Router Wall");
            return b;
        }

        BuildingData Plan(float x)
        {
            var d = DirectEdit.CreateSample();
            d.transform.position = new Vector3(x, 0f, 0f);
            made.Add(d.gameObject);
            return d;
        }

        static void SelectWallFace(BuildingData d, int wall = 0)
        {
            DirectEdit.Select(d, new PlanTarget { kind = DragKind.Edge, wall = wall, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1 });
        }

        [Test]
        public void NothingSelected_IsNewBuildingMode_WithThePreferredSystem()
        {
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.None, BuilderContext.ActiveBackend);
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.DrawWall), "new 2.x buildings: every tool");
            StringAssert.StartsWith("New Building Mode · Legacy 2.x", SystemIndicator.Look().text);

            BuilderContext.NewBuildingSystem = BackendKind.Plan;
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.DrawWall), "new 3.0 buildings: the tools moved (M2) are on");
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.PlaceColumns), "columns since M7.1");
            Assert.IsFalse(BuilderToolRouter.CanRun(Capability.Convert), "the tools not moved yet are off");
            StringAssert.Contains("Plan 3.0", BuilderToolRouter.WhyNot(Capability.Convert, "Conversion tools"));
            StringAssert.StartsWith("New Building Mode · Plan 3.0 Alpha", SystemIndicator.Look().text);
        }

        [Test]
        public void LegacySelection_RoutesToLegacy()
        {
            var b = Legacy(0f);
            var wall = b.GetComponentInChildren<BuilderWall>();
            Selection.activeGameObject = wall.gameObject;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Legacy, BuilderContext.ActiveBackend);
            Assert.AreSame(b, BuilderContext.ActiveBuilding);
            Assert.AreSame(b.GetLevels()[0], BuilderContext.ActiveLevel);
            Assert.AreSame(wall.gameObject, BuilderContext.ActivePart);
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.PlaceColumns));
            StringAssert.StartsWith("Legacy 2.x · Router 2.x", SystemIndicator.Look().text);

            // a 2.x part on its own is 2.x too
            var lone = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0f, 0f)), new PlanPoint(new Vector2(2f, 0f)) }, false, null, 0.2f, "Router Lone Wall");
            made.Add(lone.gameObject);
            Selection.activeGameObject = lone.gameObject;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Legacy, BuilderContext.ActiveBackend);
            Assert.IsNull(BuilderContext.ActiveBuilding);
        }

        [Test]
        public void PlanSelection_RoutesToPlan_AndAToolNotMovedYetMakesNothing()
        {
            var d = Plan(100f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend);
            Assert.AreSame(d, BuilderContext.ActiveBuilding);
            StringAssert.StartsWith("Plan 3.0 Alpha · " + d.name, SystemIndicator.Look().text);

            int columns = Object.FindObjectsByType<BuilderColumn>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            bool ran = BuilderToolRouter.Run(Capability.Convert, "Conversion tools", () => ColumnOps.Create(ColumnSection.Round, ColumnPreset.Plain, d.transform, Vector3.zero));
            Assert.IsFalse(ran);
            Assert.AreEqual("Conversion tools are not available for Plan buildings yet.", BuilderToolRouter.LastRefusal);
            // the tool's own ways in (shortcut, palette) stop there too
            var tool = ToolManager.activeToolType;
            MirrorArrayTool.Activate();
            Assert.AreEqual(tool, ToolManager.activeToolType, "no 2.x tool starts on a 3.0 building");
            Assert.AreEqual(columns, Object.FindObjectsByType<BuilderColumn>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no 2.x column under a 3.0 building");
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "nothing made");
        }

        [Test]
        public void PlanPartSelected_WithoutUnitysSelection_IsPlan_AndNoUndoStep()
        {
            var d = Plan(200f);
            Selection.objects = new Object[0];
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            string name = Undo.GetCurrentGroupName();
            SelectWallFace(d);
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend, "the part selection changed the context by itself");
            Assert.AreSame(d, BuilderContext.ActivePlanPart.building);
            Assert.AreEqual(d.Plan.walls[0].corners[0].edge, BuilderContext.ActivePlanPart.id);
            Assert.AreEqual(PartKind.Edge, BuilderContext.ActiveSubElement);
            Assert.AreEqual(d.Plan.walls[0].level, BuilderContext.ActiveLevelId);
            StringAssert.DoesNotContain("Level", SystemIndicator.Look().text, "M10.6: the level is on the level menu beside it, once");
            Assert.AreEqual(0, Selection.objects.Length, "Unity's selection is left alone");
            Assert.AreEqual(group, Undo.GetCurrentGroup(), "selecting is no Undo step");
            Assert.AreEqual(name, Undo.GetCurrentGroupName());
            DirectEdit.ClearSelection();
            Assert.AreEqual(BackendKind.None, BuilderContext.ActiveBackend);
        }

        [Test]
        public void MixedSelection_OnlyWhatBothCanDo()
        {
            var b = Legacy(300f);
            var d = Plan(320f);
            Selection.objects = new Object[] { b.GetComponentInChildren<BuilderWall>().gameObject, d.gameObject };
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Mixed, BuilderContext.ActiveBackend);
            Assert.IsNull(BuilderContext.ActiveBuilding);
            Assert.AreEqual("Mixed", SystemIndicator.Look().text);
            Assert.IsFalse(BuilderToolRouter.CanRun(Capability.DrawWall));
            StringAssert.Contains("2.x and 3.0", BuilderToolRouter.WhyNot(Capability.DrawWall, "Walls"));
        }

        [Test]
        public void FromA2xWall_ToA3Wall_AndBack()
        {
            var b = Legacy(400f);
            var d = Plan(420f);
            var e = Plan(440f);
            var wall = b.GetComponentInChildren<BuilderWall>().gameObject;
            // (Unity tells of its selection changes on the next editor update; Basic Builder's part selection at once)
            Selection.activeGameObject = wall;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Legacy, BuilderContext.ActiveBackend);
            Selection.objects = new Object[0];
            BuilderContext.Refresh();
            SelectWallFace(d);
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend);
            Assert.AreSame(d, BuilderContext.ActiveBuilding);
            // another 3.0 building
            SelectWallFace(e, 1);
            Assert.AreSame(e, BuilderContext.ActiveBuilding);
            DirectEdit.ClearSelection();
            Selection.activeGameObject = wall;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Legacy, BuilderContext.ActiveBackend);
            Assert.AreSame(b, BuilderContext.ActiveBuilding);
        }

        [Test]
        public void A3xClick_WithA2xWallSelected_IsPlanAtOnce_AndEveryViewShowsIt()
        {
            var b = Legacy(600f);
            var d = Plan(620f);
            var wall = b.GetComponentInChildren<BuilderWall>().gameObject;
            Selection.activeGameObject = wall;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Legacy, BuilderContext.ActiveBackend);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            SelectWallFace(d); // no clearing in between
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend, "the click wins at once, no Mixed");
            Assert.AreSame(d, BuilderContext.ActiveBuilding);
            Assert.AreSame(d.gameObject, Selection.activeGameObject, "Unity's Inspector shows the same building");
            Assert.AreSame(d, BuilderSelection.Current.Data, "and so does the Basic Builder Inspector");
            Assert.AreEqual(group, Undo.GetCurrentGroup(), "no Undo step");
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.None));

            // a new Unity selection makes the part selection old at once
            Selection.activeGameObject = wall;
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Legacy, BuilderContext.ActiveBackend);
            Assert.IsNull(BuilderContext.ActivePlanPart.building);
            Assert.AreSame(b, BuilderContext.ActiveBuilding);

            // Mixed only when both are selected on purpose
            Selection.objects = new Object[] { wall, d.gameObject };
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Mixed, BuilderContext.ActiveBackend);
        }

        [Test]
        public void OneDecision_ForEveryWayIn()
        {
            var b = Legacy(700f);
            var d = Plan(720f);
            var wall = b.GetComponentInChildren<BuilderWall>().gameObject;
            Selection.objects = new Object[] { wall, d.gameObject };
            BuilderContext.Refresh();
            foreach (Capability c in System.Enum.GetValues(typeof(Capability)))
                if (c != Capability.None) Assert.IsFalse(BuilderToolRouter.CanRun(c), $"{c} on a Mixed selection");
            Assert.IsFalse(BuilderToolRouter.Guard(Capability.Paint, "Paint tools"), "Unity's Tools overlay: refused too");
            Assert.IsFalse(BuilderToolRouter.Run(Capability.DrawWall, "Walls", () => Assert.Fail("ran")));
            // the target decides when the tool writes (a Library drop, a click that places)
            Assert.IsTrue(BuilderToolRouter.Confirm(wall, Capability.Convert, "Conversion tools"));
            Assert.IsFalse(BuilderToolRouter.Confirm(d, Capability.Convert, "Conversion tools"));
            Assert.AreEqual(BackendKind.Plan, BuilderToolRouter.SystemOf(d.gameObject));
            Assert.AreEqual(BackendKind.Legacy, BuilderToolRouter.SystemOf(wall));
            Assert.AreEqual(BackendKind.None, BuilderToolRouter.SystemOf(null));
        }

        [Test]
        public void WorkingOutTheContext_IsQuick()
        {
            var house = HouseOps.Create(new Vector3(500f, 0f, 0f), 11f, 9f, 2, 0.2f, null, HouseSide.MinusZ);
            if (house != null) made.Add(house.gameObject);
            var d = Plan(540f);
            var times = new List<double>();
            var sw = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 300; i++)
            {
                if (i % 2 == 0) SelectWallFace(d); else DirectEdit.ClearSelection();
                Selection.activeGameObject = i % 3 == 0 && house != null ? house.GetComponentInChildren<BuilderWall>().gameObject : null;
                sw.Restart();
                BuilderContext.Refresh();
                sw.Stop();
                times.Add(sw.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            double p95 = times[(int)(times.Count * 0.95)];
            System.IO.File.WriteAllText("Logs/router_timing.md", $"# Context refresh\nP50 {times[times.Count / 2]:0.000} ms, P95 {p95:0.000} ms, max {times[times.Count - 1]:0.000} ms\n");
            Assert.LessOrEqual(p95, 1.0, "selection P95 within 1 ms");
        }
    }
}
