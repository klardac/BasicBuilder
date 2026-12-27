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

        // how much of the wall edges on a line overlap one another (walls on top of each other): 0
        static float OnTop(BuildingPlan p, bool alongX, float at)
        {
            var spans = new List<(float lo, float hi)>();
            foreach (var w in p.walls)
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    if (alongX ? Mathf.Abs(a.y - at) > 0.05f || Mathf.Abs(b.y - at) > 0.05f : Mathf.Abs(a.x - at) > 0.05f || Mathf.Abs(b.x - at) > 0.05f) continue;
                    spans.Add(alongX ? (Mathf.Min(a.x, b.x), Mathf.Max(a.x, b.x)) : (Mathf.Min(a.y, b.y), Mathf.Max(a.y, b.y)));
                }
            float over = 0f;
            for (int i = 0; i < spans.Count; i++)
                for (int j = 0; j < i; j++) over += Mathf.Max(0f, Mathf.Min(spans[i].hi, spans[j].hi) - Mathf.Max(spans[i].lo, spans[j].lo));
            return over;
        }

        static float Area(List<Vector2> o)
        {
            float a = 0f;
            for (int i = 0; i < o.Count; i++) a += o[i].x * o[(i + 1) % o.Count].y - o[(i + 1) % o.Count].x * o[i].y;
            return Mathf.Abs(a) * 0.5f;
        }

        [Test]
        public void ARoomPartlyAlongAWall_SharesThatPart_AndBuildsTheRest()
        {
            var d = Empty(40f);
            var a = Room(d, 0f, 0f, 5f, 4f);
            var b = Room(d, 5f, 0f, 9f, 7f);
            Assert.IsFalse(b.IsNone, PlanDraw.Refusal);
            var p = d.Plan;
            Assert.AreEqual(0f, OnTop(p, false, 4.9f), 1e-4f, "no wall on top of another");
            var rb = BuildingPlanOps.Room(p, b);
            Assert.AreEqual(1, rb.sides.Count(s => s.wall == p.walls[0].id), "it uses the first room's wall where they meet");
            var ob = Outline(d, b);
            Assert.AreEqual(5.0f, ob.Min(v => v.x), 1e-3f);
            Assert.AreEqual(8.8f, ob.Max(v => v.x), 1e-3f);
            Assert.AreEqual(6.8f, ob.Max(v => v.y), 1e-3f);
            Assert.AreEqual(3.8f * 6.6f, Area(ob), 0.05f, "its whole inside");
            Assert.AreEqual(4.6f * 3.6f, Area(Outline(d, a)), 0.05f, "the first room as it was");
            Assert.IsTrue(BuildingPlanOps.Validate(p));
        }

        [Test]
        public void ThreeSmallRooms_AlongOneLongWall_EachShareTheirPart()
        {
            var d = Empty(60f);
            var big = Room(d, 0f, 0f, 12f, 4f);
            var bigWall = d.Plan.walls[0].id;
            var bigEdge = d.Plan.walls[0].corners[0].edge;
            float bigArea = Area(Outline(d, big));
            var small = new[] { Room(d, 0f, -3f, 4f, 0f), Room(d, 4f, -3f, 8f, 0f), Room(d, 8f, -3f, 12f, 0f) };
            foreach (var s in small) Assert.IsFalse(s.IsNone, PlanDraw.Refusal);
            var p = d.Plan;
            var w = BuildingPlanOps.Wall(p, bigWall);
            Assert.AreEqual(6, w.EdgeCount, "the long side split into three at the small rooms' corners");
            Assert.AreEqual(0, w.corners.FindIndex(c => c.edge == bigEdge), "its first part keeps its id");
            Assert.AreEqual(0f, OnTop(p, true, 0.1f), 1e-4f, "one wall along it, not two");
            for (int i = 0; i < 3; i++)
            {
                var r = BuildingPlanOps.Room(p, small[i]);
                Assert.AreEqual(1, r.sides.Count(s => s.wall == bigWall), $"room {i + 1} on its own part of the long wall");
                Assert.AreEqual((i == 0 ? 3.6f : 3.8f) * 2.8f, Area(Outline(d, small[i])), 1e-3f, $"room {i + 1}: inside its walls and the ones it shares");
            }
            Assert.AreEqual(3, BuildingPlanOps.Room(p, big).sides.Count(s => s.wall == bigWall && w.corners.FindIndex(c => c.edge == s.edge) < 3), "the big room goes along all three parts");
            Assert.AreEqual(bigArea, Area(Outline(d, big)), 1e-3f, "and keeps its shape");
            // saved and opened: the same
            var copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            Assert.IsTrue(BuildingPlanOps.Validate(copy));
            foreach (var r in p.rooms)
                CollectionAssert.AreEqual(PlanGeometry.RoomOutline(p, r).Select(x => x.position), PlanGeometry.RoomOutline(copy, copy.rooms.Find(x => x.id == r.id)).Select(x => x.position));
            // undo and redo the last room (it split nothing: both its corners were there)
            Undo.PerformUndo();
            Assert.AreEqual(3, d.Plan.rooms.Count);
            Assert.AreEqual(6, BuildingPlanOps.Wall(d.Plan, bigWall).EdgeCount);
            Undo.PerformUndo();
            Assert.AreEqual(5, BuildingPlanOps.Wall(d.Plan, bigWall).EdgeCount, "the middle room's split went with it");
            Undo.PerformRedo();
            Undo.PerformRedo();
            Assert.AreEqual(4, d.Plan.rooms.Count);
            Assert.AreEqual(6, BuildingPlanOps.Wall(d.Plan, bigWall).EdgeCount);
            // the middle one goes: the others keep their shape
            var before = small.Where((_, i) => i != 1).Select(s => Area(Outline(d, s))).ToList();
            DirectEdit.SelectId(d, small[1]);
            Assert.IsNull(DirectEdit.DeleteSelected());
            CollectionAssert.AreEqual(before, small.Where((_, i) => i != 1).Select(s => Area(Outline(d, s))).ToList());
            Assert.AreEqual(bigArea, Area(Outline(d, big)), 1e-3f);
        }

        [Test]
        public void SharedWalls_SurviveARealSceneSavedClosedAndOpened()
        {
            const string path = "Assets/BasicBuilderTests/SharedWallsScene.unity";
            // the Test Runner's own scene is an untitled one: this test works in a scene of its own, and leaves an empty one
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var go = new GameObject("Shared Walls House");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
                var d = go.AddComponent<BuildingData>();
                Selection.activeGameObject = go;
                BuilderContext.Refresh();
                Room(d, 0f, 0f, 12f, 4f);
                Room(d, 0f, -3f, 4f, 0f);
                Room(d, 4f, -3f, 8f, 0f);
                var h = new PlanHover { valid = true, data = d, wall = 0, edge = 1, along = 2f, up = 1f };
                Assert.IsFalse(PlanOpeningPlace.Place(h, OpeningKind.Door, 2f, 0.9f, 2.1f, 0f).IsNone);
                PlanMeshes.Build(d);
                var outlines = d.Plan.rooms.ToDictionary(r => r.id, r => PlanGeometry.RoomOutline(d.Plan, r).Select(x => x.position).ToList());
                string plan = JsonUtility.ToJson(d.Plan);
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single); // closed
                Assert.IsNull(Object.FindAnyObjectByType<BuildingData>(), "closed");
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan), "the plan as saved: ids, splits, rooms, the door");
                foreach (var r in back.Plan.rooms)
                    CollectionAssert.AreEqual(outlines[r.id], PlanGeometry.RoomOutline(back.Plan, r).Select(x => x.position).ToList());
                PlanMeshes.Build(back);
                Assert.Greater(back.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0, "built again after opening");
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void ADoorOnAPartlySharedWall_IsAWayThrough_AndACornerThroughADoorIsRefused()
        {
            var d = Empty(100f);
            Room(d, 0f, 0f, 10f, 4f);
            var bigWall = d.Plan.walls[0];
            // a door on the long side at 6 m
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 5.9f, up = 1f };
            Assert.IsFalse(PlanOpeningPlace.Place(h, OpeningKind.Door, 5.9f, 0.9f, 2.1f, 0f).IsNone);
            string plan = JsonUtility.ToJson(d.Plan);
            Assert.IsTrue(Room(d, 3f, -3f, 6f, 0f).IsNone, "its corner would split the wall through the door");
            StringAssert.Contains("through a door", PlanDraw.Refusal);
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan), "nothing changed");
            // drawn round the door: the door is on the part it shares, and it is a way through
            var r = Room(d, 4f, -3f, 8f, 0f);
            Assert.IsFalse(r.IsNone, PlanDraw.Refusal);
            var door = d.Plan.openings.Single();
            var shared = BuildingPlanOps.Room(d.Plan, r).sides.First(s => s.wall == bigWall.id);
            Assert.AreEqual(shared.edge, door.edge, "the door is on the shared part");
            Assert.AreEqual(6f, BuildingPlanOps.OpeningPoint(BuildingPlanOps.Wall(d.Plan, bigWall.id), door).x, 1e-3f, "where it was");
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            Vector3 from = W(d, 6f, 2f) + Vector3.up * 0.4f, to = W(d, 6f, -2f) + Vector3.up * 0.4f;
            Assert.IsFalse(Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, out var hit, (to - from).magnitude), "through the door: " + hit.collider?.name);
        }

        [Test]
        public void ARoomAndItsWallsDeleted_TheEdgeIsOneAgain_WhereThatIsSafe()
        {
            var d = Empty(140f);
            var big = Room(d, 0f, 0f, 10f, 4f);
            float area = Area(Outline(d, big));
            var small = Room(d, 0f, -3f, 4f, 0f);
            var bigWall = d.Plan.walls[0].id;
            Assert.AreEqual(5, BuildingPlanOps.Wall(d.Plan, bigWall).EdgeCount);
            var own = d.Plan.walls[1].id;
            Assert.IsTrue(DirectEdit.DeleteWall(d, own, true));
            Assert.AreEqual(4, BuildingPlanOps.Wall(d.Plan, bigWall).EdgeCount, "no wall meets it there any more: one edge again");
            Assert.AreEqual(area, Area(Outline(d, big)), 1e-3f);
            Assert.AreEqual(4, BuildingPlanOps.Room(d.Plan, big).sides.Count);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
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
