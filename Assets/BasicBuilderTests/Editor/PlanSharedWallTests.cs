using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M2.5: rooms drawn side by side in a 3.0 building share one wall (each its own face), never a second wall on top; a
    /// room only partly along a wall is refused with the reason; deleting one room keeps the wall the other uses; moving the
    /// shared wall moves both rooms. And the drawing tool itself: Esc leaves nothing, a change of level, building or stage
    /// drops the drawing.
    /// </summary>
    public class PlanSharedWallTests
    {
        readonly List<Object> made = new List<Object>();
        BackendKind pref;

        [SetUp]
        public void SetUp()
        {
            pref = BuilderContext.NewBuildingSystem;
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o is Component c ? c.gameObject : o);
            made.Clear();
            BuilderContext.NewBuildingSystem = pref;
            BuilderContext.Refresh();
        }

        BuildingData Empty(float x)
        {
            var go = new GameObject("Shared Wall Test");
            go.transform.position = new Vector3(x, 0f, 0f);
            var d = go.AddComponent<BuildingData>();
            made.Add(go);
            Selection.activeGameObject = go;
            BuilderContext.Refresh();
            Undo.IncrementCurrentGroup();
            return d;
        }

        static Vector3 W(BuildingData d, float x, float z) => d.transform.TransformPoint(new Vector3(x, 0f, z));

        PartId Room(BuildingData d, float x0, float z0, float x1, float z1)
        {
            Selection.activeGameObject = d.gameObject; // the building, not the last room: drawn on its level
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            return PlanDraw.Room(DrawTarget.Current(), W(d, x0, z0), W(d, x1, z1), 0.2f, null, null, false);
        }

        static List<Vector2> Outline(BuildingData d, PartId room) =>
            PlanGeometry.RoomOutline(d.Plan, BuildingPlanOps.Room(d.Plan, room)).Select(p => p.position).ToList();

        // the wall edges on a line x = at (in the plan), from all walls
        static int EdgesOnX(BuildingPlan p, float at) =>
            p.walls.Sum(w => Enumerable.Range(0, w.EdgeCount).Count(e =>
            {
                Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                return Mathf.Abs(a.x - at) < 0.05f && Mathf.Abs(b.x - at) < 0.05f;
            }));

        [Test]
        public void RoomsSideBySide_ShareOneWall_EachItsOwnFace()
        {
            var d = Empty(0f);
            var first = Room(d, 0f, 0f, 5f, 4f);
            Assert.IsFalse(first.IsNone);
            var second = Room(d, 5f, 0f, 9f, 4f);
            Assert.IsFalse(second.IsNone, PlanDraw.Refusal);
            var p = d.Plan;
            Assert.AreEqual(2, p.rooms.Count);
            Assert.AreEqual(2, p.walls.Count, "the first room's closed wall and the second's open one");
            Assert.AreEqual(1, EdgesOnX(p, 4.9f), "one wall between them, not two");
            Assert.AreEqual(0, EdgesOnX(p, 5.1f));
            var own = p.walls[1];
            Assert.IsFalse(own.closed);
            Assert.AreEqual(3, own.EdgeCount, "its own walls stop at the shared one");
            var r2 = BuildingPlanOps.Room(p, second);
            Assert.AreEqual(1, r2.sides.Count(s => s.wall == p.walls[0].id), "it uses the first room's wall");
            // each room on its own face of it
            var o1 = Outline(d, first);
            var o2 = Outline(d, second);
            Assert.AreEqual(4.8f, o1.Max(v => v.x), 1e-3f);
            Assert.AreEqual(5.0f, o2.Min(v => v.x), 1e-3f);
            Assert.AreEqual(8.8f, o2.Max(v => v.x), 1e-3f);
            Assert.IsTrue(BuildingPlanOps.Validate(p));
        }

        [Test]
        public void ARoomOnlyPartlyAlongAWall_IsRefused_WithTheReason()
        {
            var d = Empty(40f);
            Room(d, 0f, 0f, 5f, 4f);
            string before = JsonUtility.ToJson(d.Plan);
            var id = Room(d, 5f, 0f, 9f, 7f);
            Assert.IsTrue(id.IsNone);
            StringAssert.Contains("partly along a wall", PlanDraw.Refusal);
            Assert.AreEqual(before, JsonUtility.ToJson(d.Plan), "nothing made, nothing on top");
        }

        [Test]
        public void DeletingOneRoom_KeepsTheWallTheOtherUses_AndMovingItMovesBoth()
        {
            var d = Empty(80f);
            var first = Room(d, 0f, 0f, 5f, 4f);
            var second = Room(d, 5f, 0f, 9f, 4f);
            var shared = d.Plan.walls[0];
            // the shared side of the first wall: corners 1 and 2 (x = 4.9)
            Assert.IsTrue(PlanEdits.Edit(d, "Move", q =>
                BuildingPlanOps.MoveCorner(q, shared.id, shared.corners[1].id, new Vector2(4.5f, shared.corners[1].position.y))
                && BuildingPlanOps.MoveCorner(q, shared.id, shared.corners[2].id, new Vector2(4.5f, shared.corners[2].position.y))));
            Assert.AreEqual(4.4f, Outline(d, first).Max(v => v.x), 1e-3f, "the first room shrinks");
            Assert.AreEqual(4.6f, Outline(d, second).Min(v => v.x), 1e-3f, "the second grows: the same wall");
            DirectEdit.SelectId(d, first);
            Assert.IsNull(DirectEdit.DeleteSelected());
            Assert.AreEqual(1, d.Plan.rooms.Count);
            Assert.AreEqual(2, d.Plan.walls.Count, "the wall stays: the other room uses it");
            Assert.AreEqual(4, Outline(d, second).Count);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void TheDrawingTool_EscLeavesNothing_AHundredTimes_AndFinishedDrawsUndoClean()
        {
            var d = Empty(120f);
            Room(d, 0f, 0f, 5f, 4f);
            PlanMeshes.Build(d);
            Selection.activeGameObject = d.gameObject;
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            var tool = ScriptableObject.CreateInstance<DrawTool>();
            made.Add(tool);
            var mode = DrawTool.CurrentMode;
            DrawTool.CurrentMode = DrawTool.Mode.Walls;
            try
            {
                string plan = JsonUtility.ToJson(d.Plan);
                int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length, objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                for (int i = 0; i < 100; i++)
                {
                    tool.Retarget();
                    tool.Corner(W(d, 0f, 8f));
                    tool.Corner(W(d, 4f, 8f + i * 0.01f));
                    tool.Escape();
                    Assert.AreEqual(0, tool.Corners);
                }
                Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan), "Esc: the plan as it was");
                Assert.AreEqual(group, Undo.GetCurrentGroup(), "no Undo step");
                Assert.AreEqual(meshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "no mesh");
                Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no object");

                for (int i = 0; i < 100; i++)
                {
                    Selection.activeGameObject = d.gameObject;
                    DirectEdit.ClearSelection();
                    BuilderContext.Refresh();
                    tool.Retarget();
                    tool.Corner(W(d, 0f, 8f));
                    tool.Corner(W(d, 4f, 8f + i * 0.01f));
                    tool.Finish(false);
                    Assert.AreEqual(2, d.Plan.walls.Count, "the wall drawn");
                    Undo.PerformUndo();
                }
                PlanMeshes.Build(d);
                Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan));
                Assert.AreEqual(meshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "no mesh left after 100 draws undone");
            }
            finally { DrawTool.CurrentMode = mode; }
        }

        [Test]
        public void AnotherBuildingOrLevel_WhileDrawing_DropsTheDrawing()
        {
            var d = Empty(160f);
            var e = Empty(200f);
            var tool = ScriptableObject.CreateInstance<DrawTool>();
            made.Add(tool);
            var mode = DrawTool.CurrentMode;
            DrawTool.CurrentMode = DrawTool.Mode.Walls;
            try
            {
                Selection.activeGameObject = d.gameObject;
                BuilderContext.Refresh();
                tool.Retarget();
                tool.Corner(W(d, 0f, 0f));
                tool.Corner(W(d, 3f, 0f));
                Selection.activeGameObject = e.gameObject; // another building
                BuilderContext.Refresh();
                tool.Retarget();
                Assert.AreEqual(0, tool.Corners, "dropped");
                StringAssert.Contains("changed while drawing", BuilderToolRouter.LastRefusal);
                tool.Finish(false);
                Assert.AreEqual(0, d.Plan.walls.Count + e.Plan.walls.Count, "nothing made in either");

                // another level of the same building
                PlanEdits.Edit(e, "Level", q => !BuildingPlanOps.AddLevel(q, 1, 3f).IsNone);
                DirectEdit.SelectId(e, e.Plan.levels[0].id);
                tool.Retarget();
                tool.Corner(W(e, 0f, 0f));
                DirectEdit.SelectId(e, e.Plan.levels[1].id);
                tool.Retarget();
                Assert.AreEqual(0, tool.Corners);
            }
            finally { DrawTool.CurrentMode = mode; }
        }
    }
}
