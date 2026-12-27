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
    /// M2: the shared drawing tools write to the selected building's system. Into a 3.0 building a finished drawing goes
    /// straight into its plan (one Undo step, no 2.x objects); with nothing selected and Plan chosen for new buildings it
    /// makes a 3.0 building; a 2.x selection still gets 2.x parts. A refused drawing changes nothing.
    /// </summary>
    public class PlanDrawTests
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
            BuilderContext.Refresh();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None))
                if (d.name.StartsWith("Basic Builder 3 • Building")) Object.DestroyImmediate(d.gameObject);
            made.Clear();
            BuilderContext.NewBuildingSystem = pref;
            BuilderContext.Refresh();
        }

        BuildingData Plan(float x)
        {
            var d = DirectEdit.CreateSample();
            d.transform.position = new Vector3(x, 0f, 0f);
            made.Add(d.gameObject);
            Undo.IncrementCurrentGroup();
            return d;
        }

        static Vector3[] Line(BuildingData d, params Vector2[] p) => p.Select(v => d.transform.TransformPoint(new Vector3(v.x, 0f, v.y))).ToArray();

        static int Count<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        [Test]
        public void AWallDrawnOnA3Building_IsOnePlanWall_AndOneUndoStep()
        {
            var d = Plan(0f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            Assert.IsTrue(t.IsPlan);
            Assert.AreSame(d, t.data);
            Assert.AreEqual(d.Plan.levels[0].id, t.level);
            int walls = d.Plan.walls.Count, legacy = Count<BuilderWall>(), buildings = Count<BuildingData>();
            int group = Undo.GetCurrentGroup();
            var id = PlanDraw.Wall(t, Line(d, new Vector2(-4f, 8f), new Vector2(4f, 8f), new Vector2(4f, 12f)), false, 0.25f, null, null, false);
            Assert.IsFalse(id.IsNone);
            Assert.AreEqual(walls + 1, d.Plan.walls.Count);
            var w = d.Plan.walls.Last();
            Assert.AreEqual(3, w.corners.Count);
            Assert.AreEqual(0.25f, w.thickness, 1e-5f);
            Assert.AreEqual(new Vector2(4f, 12f), w.corners[2].position);
            Assert.AreEqual(legacy, Count<BuilderWall>(), "no 2.x wall made on the way");
            Assert.AreEqual(buildings, Count<BuildingData>());
            Assert.AreEqual(id, BuilderContext.ActivePlanPart.id, "the new wall is selected");
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend);
            Assert.AreEqual(group + 1, Undo.GetCurrentGroup(), "one Undo step");
            Undo.PerformUndo();
            Assert.AreEqual(walls, d.Plan.walls.Count, "one undo takes the wall away");
        }

        [Test]
        public void AClosedWallWithFloor_FollowsTheWall()
        {
            var d = Plan(30f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            int floors = d.Plan.floors.Count;
            var id = PlanDraw.Wall(DrawTarget.Current(), Line(d, new Vector2(10f, 0f), new Vector2(14f, 0f), new Vector2(14f, 3f), new Vector2(10f, 3f)), true, 0.2f, null, null, true);
            Assert.IsFalse(id.IsNone);
            Assert.AreEqual(floors + 1, d.Plan.floors.Count);
            Assert.AreEqual(OutlineSource.FollowWall, d.Plan.floors.Last().source);
            Assert.AreEqual(id, d.Plan.floors.Last().follow);
        }

        [Test]
        public void NothingSelected_AndPlanForNewBuildings_MakesA3Building_InOneUndoStep()
        {
            BuilderContext.NewBuildingSystem = BackendKind.Plan;
            var t = DrawTarget.Current();
            Assert.IsTrue(t.IsPlan);
            Assert.IsNull(t.data);
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.DrawWall));
            int buildings = Count<BuildingData>(), legacy = Count<BuilderWall>();
            Undo.IncrementCurrentGroup();
            var id = PlanDraw.Wall(t, new[] { new Vector3(60f, 0f, 0f), new Vector3(66f, 0f, 0f) }, false, 0.2f, null, null, false);
            Assert.IsFalse(id.IsNone);
            Assert.AreEqual(buildings + 1, Count<BuildingData>());
            Assert.AreEqual(legacy, Count<BuilderWall>());
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend, "the new building's wall is selected: the next drawing goes in it");
            var d = BuilderContext.ActivePlanPart.building;
            Assert.AreEqual(new Vector3(60f, 0f, 0f), d.transform.position);
            Assert.AreEqual(new Vector2(6f, 0f), d.Plan.walls[0].corners[1].position);
            Undo.PerformUndo();
            Assert.AreEqual(buildings, Count<BuildingData>(), "one undo takes the building away");
        }

        [Test]
        public void ARefusedDrawing_ChangesNothing()
        {
            var d = Plan(90f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            string before = JsonUtility.ToJson(d.Plan);
            int group = Undo.GetCurrentGroup();
            Assert.IsTrue(PlanDraw.Wall(DrawTarget.Current(), Line(d, new Vector2(0f, 9f), new Vector2(3f, 9f)), false, 0f, null, null, false).IsNone, "a wall of no thickness");
            Assert.AreEqual(before, JsonUtility.ToJson(d.Plan));
            // with no building, none is made
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            BuilderContext.NewBuildingSystem = BackendKind.Plan;
            BuilderContext.Refresh();
            int buildings = Count<BuildingData>();
            Assert.IsTrue(PlanDraw.Wall(DrawTarget.Current(), new[] { new Vector3(120f, 0f, 0f), new Vector3(121f, 0f, 0f) }, false, 0f, null, null, false).IsNone);
            Assert.AreEqual(buildings, Count<BuildingData>());
        }

        [Test]
        public void A2xSelection_StillDraws2x_AndAMixedOneNothing()
        {
            var b = LevelOps.CreateBuilding("Draw 2.x", new Vector3(150f, 0f, 0f));
            made.Add(b.gameObject);
            Selection.activeGameObject = b.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            Assert.AreEqual(BackendKind.Legacy, t.system);
            Assert.AreSame(b.ActiveLevel.transform, t.frame);
            var d = Plan(170f);
            Selection.objects = new Object[] { b.gameObject, d.gameObject };
            BuilderContext.Refresh();
            var tool = ToolManager.activeToolType;
            DrawTool.Activate(DrawTool.Mode.Walls);
            Assert.AreEqual(tool, ToolManager.activeToolType, "no drawing on a Mixed selection");
            // a 3.0 building: walls yes, the tools not moved yet no
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.DrawWall));
            Assert.IsTrue(BuilderToolRouter.Confirm(d, Capability.DrawRailing, "Railings"), "railings since M4.3");
            Assert.IsTrue(BuilderToolRouter.Confirm(d, Capability.PlaceColumns, "Columns"), "columns since M7.1");
            Assert.IsFalse(BuilderToolRouter.Confirm(d, Capability.MirrorArray, "Mirror / Array tools"));
            Assert.IsTrue(BuilderToolRouter.Confirm(d, Capability.CreateHouse, "Houses"), "houses since M5.5");
        }

        [Test]
        public void ARoomDrawnOnA3Building_HasWallsFloorAndRoof_InOneUndoStep()
        {
            var d = Plan(240f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.CreateRoom));
            var p = d.Plan;
            int walls = p.walls.Count, rooms = p.rooms.Count, floors = p.floors.Count, roofs = p.roofs.Count, legacy = Count<BuilderWall>() + Count<BuilderRoom>();
            int group = Undo.GetCurrentGroup();
            var w = Line(d, new Vector2(10f, -2f), new Vector2(15f, 2f));
            var id = PlanDraw.Room(DrawTarget.Current(), w[0], w[1], 0.2f, null, null, true);
            Assert.IsFalse(id.IsNone);
            p = d.Plan;
            Assert.AreEqual(rooms + 1, p.rooms.Count);
            Assert.AreEqual(walls + 1, p.walls.Count);
            Assert.AreEqual(floors + 1, p.floors.Count);
            Assert.AreEqual(roofs + 1, p.roofs.Count);
            Assert.AreEqual(OutlineSource.FollowRoom, p.floors.Last().source);
            Assert.AreEqual(OutlineSource.FollowRoom, p.roofs.Last().source);
            // its walls' outer faces on the corners clicked: the centre line half a thickness inside
            var c = p.walls.Last().corners.Select(x => x.position).ToList();
            Assert.AreEqual(10.1f, c.Min(v => v.x), 1e-4f);
            Assert.AreEqual(14.9f, c.Max(v => v.x), 1e-4f);
            Assert.AreEqual(1.9f, c.Max(v => v.y), 1e-4f);
            Assert.AreEqual(legacy, Count<BuilderWall>() + Count<BuilderRoom>(), "no 2.x room on the way");
            Assert.AreEqual(id, BuilderContext.ActivePlanPart.id, "the room is selected");
            Assert.AreEqual(group + 1, Undo.GetCurrentGroup());
            Undo.PerformUndo();
            Assert.AreEqual(rooms, d.Plan.rooms.Count);
            Assert.AreEqual(walls, d.Plan.walls.Count);
            Assert.AreEqual(floors, d.Plan.floors.Count);
            Assert.AreEqual(roofs, d.Plan.roofs.Count);
        }

        [Test]
        public void AFloorDrawnOnA3Building_IsItsOwn_TurningThePlansWay()
        {
            var d = Plan(280f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.DrawFloor));
            int floors = d.Plan.floors.Count, legacy = Count<BuilderFloor>();
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var top = new Material(shader) { name = "Draw Floor Test" };
            try
            {
                int group = Undo.GetCurrentGroup();
                // drawn clockwise
                var id = PlanDraw.Floor(DrawTarget.Current(), Line(d, new Vector2(10f, 10f), new Vector2(10f, 14f), new Vector2(16f, 14f), new Vector2(16f, 10f)), top);
                Assert.IsFalse(id.IsNone);
                var f = d.Plan.floors.Last();
                Assert.AreEqual(floors + 1, d.Plan.floors.Count);
                Assert.AreEqual(OutlineSource.Independent, f.source);
                Assert.AreEqual(4, f.corners.Count);
                float area = 0f;
                for (int i = 0; i < 4; i++) area += f.corners[i].position.x * f.corners[(i + 1) % 4].position.y - f.corners[(i + 1) % 4].position.x * f.corners[i].position.y;
                Assert.Greater(area, 0f, "counter-clockwise");
                Assert.AreSame(top, f.topMaterial);
                Assert.AreEqual(legacy, Count<BuilderFloor>(), "no 2.x floor on the way");
                Assert.AreEqual(group + 1, Undo.GetCurrentGroup());
                Undo.PerformUndo();
                Assert.AreEqual(floors, d.Plan.floors.Count);
            }
            finally { Object.DestroyImmediate(top); }
        }

        [Test]
        public void TheRoofButton_OnA3WallRoomOrNothing()
        {
            var d = Plan(320f);
            var p = d.Plan;
            // the sample's outer wall is closed; a roof follows it
            var outer = p.walls.First(w => w.closed);
            DirectEdit.SelectId(d, outer.corners[0].edge);
            Assert.IsTrue(BuilderToolRouter.CanRun(Capability.EditRoof));
            int roofs = p.roofs.Count;
            int group = Undo.GetCurrentGroup();
            Assert.IsTrue(BuilderToolRouter.Run(Capability.EditRoof, "Roofs", AddRoof.Place));
            Assert.AreEqual(roofs + 1, d.Plan.roofs.Count);
            var roof = d.Plan.roofs.Last();
            Assert.AreEqual(OutlineSource.FollowWall, roof.source);
            Assert.AreEqual(outer.id, roof.follow);
            Assert.AreEqual(roof.id, BuilderContext.ActivePlanPart.id, "the roof is selected (to edit it)");
            Assert.AreEqual(group + 1, Undo.GetCurrentGroup(), "one Undo step");
            // again on the wall: the roof there is selected, no second one
            DirectEdit.SelectId(d, outer.corners[0].edge);
            AddRoof.Place();
            Assert.AreEqual(roofs + 1, d.Plan.roofs.Count);
            Assert.AreEqual(roof.id, BuilderContext.ActivePlanPart.id);
            // on a room
            var room = d.Plan.rooms.First();
            DirectEdit.SelectId(d, room.id);
            AddRoof.Place();
            Assert.AreEqual(OutlineSource.FollowRoom, d.Plan.roofs.Last().source);
            Assert.AreEqual(room.id, d.Plan.roofs.Last().follow);
            // the building alone: a roof of its own
            DirectEdit.ClearSelection();
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            int before = d.Plan.roofs.Count, legacy = Count<BuilderRoof>();
            AddRoof.Place();
            Assert.AreEqual(before + 1, d.Plan.roofs.Count);
            Assert.AreEqual(OutlineSource.Independent, d.Plan.roofs.Last().source);
            Assert.AreEqual(4, d.Plan.roofs.Last().corners.Count);
            Assert.AreEqual(legacy, Count<BuilderRoof>(), "no 2.x roof on the way");
            Undo.PerformUndo();
            Assert.AreEqual(before, d.Plan.roofs.Count);
        }

        [Test]
        public void HundredDrawsUndone_LeaveNoMesh()
        {
            var d = Plan(200f);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            var pts = Line(d, new Vector2(-3f, 6f), new Vector2(3f, 6f));
            // warm: the first draw makes the shared pieces once
            PlanDraw.Wall(t, pts, false, 0.2f, null, null, false);
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            for (int i = 0; i < 100; i++)
            {
                Assert.IsFalse(PlanDraw.Wall(t, pts, false, 0.2f + i * 0.001f, null, null, false).IsNone);
                Undo.PerformUndo();
            }
            PlanMeshes.Build(d);
            int after = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            System.IO.File.WriteAllText("Logs/plan_draw_meshes.md", $"# 100 draws + undo\nmeshes before {meshes}, after {after}\n");
            Assert.AreEqual(meshes, after, "no mesh left behind");
        }
    }
}
