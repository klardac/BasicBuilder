using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A3.1a: floors with holes, of their own or following a closed wall, in schema 2.</summary>
    public class PlanFloorTests
    {
        readonly List<Object> made = new List<Object>();
        string path;

        [SetUp]
        public void SetUp() => Undo.ClearAll();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
            if (path != null)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
                path = null;
            }
        }

        T Keep<T>(T o) where T : Object { made.Add(o is Component c ? c.gameObject : o); return o; }

        BuildingData NewPlan()
        {
            var d = Keep(new GameObject("Floors").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            return d;
        }

        // the sample house: a closed 10 x 6 wall (-5,-3 .. 5,3), a partition, a floor following the outer wall with a hole
        BuildingData House()
        {
            var d = DirectEdit.CreateSample();
            Keep(d);
            d.transform.position = Vector3.zero;
            PlanMeshes.Build(d);
            return d;
        }

        static string Json(BuildingData d) => JsonUtility.ToJson(d.Plan);

        static List<Vector2> Outline(BuildingData d, int floor = 0) =>
            PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[floor]).ConvertAll(q => q.position);

        static (Vector3[] v, int[] t) MeshOf(BuildingData d)
        {
            PlanMeshes.Build(d);
            var m = d.GetComponent<MeshFilter>().sharedMesh;
            return (m.vertices, m.triangles);
        }

        [Test]
        public void ASchema1Plan_IsReadAsSchema2_KeepingEveryId()
        {
            var d = House();
            PlanEdits.Edit(d, "No floor", p => { p.floors.Clear(); return true; });
            string json = Json(d).Replace("\"schema\":2", "\"schema\":1").Replace(",\"floors\":[]", "");
            StringAssert.DoesNotContain("floors", json);
            var old = JsonUtility.FromJson<BuildingPlan>(json);
            Assert.AreEqual(1, old.schema);
            var back = NewPlan();
            back.SetPlan(old);
            Assert.IsTrue(back.Usable);
            Assert.AreEqual(2, back.Plan.schema);
            Assert.AreEqual(Json(d), Json(back), "every part and id as it was");
        }

        [Test]
        public void AFloorWithAHole_IsTheSameAs243()
        {
            var edge = Keep(new Material(BuilderSystem.DefaultMaterial(null)) { name = "Floor edge" });
            var pts = new[] { new Vector2(0, 0), new Vector2(8, 0), new Vector2(8, 5), new Vector2(0, 5) };

            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            var f = PartOps.CreateFloor(System.Array.ConvertAll(pts, q => new PlanPoint(q.x, q.y)), level.transform);
            f.edgeMaterial = edge;
            f.autoThickness = false;
            f.thickness = 0.25f;
            var hole = new GameObject("Hole").AddComponent<BuilderFloorHole>();
            hole.transform.SetParent(f.transform, false);
            hole.transform.localPosition = new Vector3(3f, 0f, 2f);
            hole.width = 1.2f; hole.depth = 2f;
            BuilderSystem.Refresh(f, true);

            var d = NewPlan();
            PartId floor = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Floor", p =>
            {
                floor = BuildingPlanOps.AddFloor(p, p.levels[0].id, pts);
                var x = BuildingPlanOps.Floor(p, floor);
                x.edgeMaterial = edge; x.autoThickness = false; x.thickness = 0.25f;
                // the same corner order as 2.43's hole rectangle
                return !BuildingPlanOps.AddHole(p, floor, new[] { new Vector2(3.6f, 1f), new Vector2(3.6f, 3f), new Vector2(2.4f, 3f), new Vector2(2.4f, 1f) }).IsNone;
            }));
            PlanMeshes.Build(d);
            var mesh = d.GetComponent<MeshFilter>().sharedMesh;
            var mats = d.GetComponent<MeshRenderer>().sharedMaterials;
            PlanMeshTests.SameGeometry(new[] { (f.GetComponent<MeshFilter>().sharedMesh, f.transform.localToWorldMatrix, f.GetComponent<MeshRenderer>().sharedMaterials) }, mesh, mats);
        }

        [Test]
        public void AFloorUnderAWall_IsTheSameAs243_AndMovesWithTheWallInOneUndo()
        {
            var pts = new[] { new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4) };
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            var w = PartOps.CreateWall(System.Array.ConvertAll(pts, q => new PlanPoint(q.x, q.y)), true, level.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var f = PartOps.FloorFromWall(w);
            f.edgeMaterial = f.topMaterial != null ? f.topMaterial : BuilderSystem.DefaultMaterial(BuilderSettings.instance.floorMaterial);
            BuilderSystem.Refresh(f, true);

            var d = NewPlan();
            PartId wall = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Wall", p => !(wall = BuildingPlanOps.AddWall(p, p.levels[0].id, pts, true)).IsNone));
            Assert.IsFalse(DirectEdit.AddFloorUnder(d, wall).IsNone);
            PlanMeshes.Build(d);
            PlanMeshTests.SameGeometry(new[]
            {
                (w.GetComponent<MeshFilter>().sharedMesh, w.transform.localToWorldMatrix, w.GetComponent<MeshRenderer>().sharedMaterials),
                (f.GetComponent<MeshFilter>().sharedMesh, f.transform.localToWorldMatrix, f.GetComponent<MeshRenderer>().sharedMaterials),
            }, d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials);

            // drag the east edge out 1 m: the floor follows, in the same Undo step
            Undo.ClearAll();
            var before = Json(d);
            var outline = Outline(d);
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(6, 1, 2) });
            Assert.IsTrue(drag.Move(new Vector2(1f, 0f), true));
            Assert.IsTrue(drag.Commit());
            var moved = Outline(d);
            float maxX = float.MinValue; foreach (var q in moved) maxX = Mathf.Max(maxX, q.x);
            Assert.AreEqual(7.1f, maxX, 1e-4f, "the floor reaches the moved wall's outer face");
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d));
            CollectionAssert.AreEqual(outline, Outline(d));
        }

        [Test]
        public void Unlinking_KeepsTheGeometry_AndTheFloorStaysWhenTheWallMoves()
        {
            var d = House();
            var (v0, t0) = MeshOf(d);
            var outline = Outline(d);
            Assert.IsTrue(DirectEdit.UnlinkFloor(d, d.Plan.floors[0].id));
            Assert.AreEqual(OutlineSource.Independent, d.Plan.floors[0].source);
            Assert.AreEqual(1, d.Plan.floors[0].holes.Count, "the hole is kept");
            var (v1, t1) = MeshOf(d);
            Assert.AreEqual(t0.Length, t1.Length);
            Assert.AreEqual(v0.Length, v1.Length);
            for (int i = 0; i < v0.Length; i++) Assert.That((v0[i] - v1[i]).sqrMagnitude, Is.LessThan(1e-10f), "nothing visible changes");

            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(5, 1, 0) });
            drag.Move(new Vector2(1f, 0f), true);
            Assert.IsTrue(drag.Commit());
            CollectionAssert.AreEqual(outline, Outline(d), "an unlinked floor does not follow the wall");
        }

        [Test]
        public void DeletingAFollowedWall_IsRefused_UnlessItsFloorIsUnlinked()
        {
            var d = House();
            var wall = d.Plan.walls[0].id;
            var outline = Outline(d);
            string before = Json(d);
            Assert.IsFalse(DirectEdit.DeleteWall(d, wall, false));
            Assert.AreEqual(before, Json(d), "nothing deleted");

            // the plan's own check refuses a floor left following nothing
            Assert.IsFalse(PlanEdits.Edit(d, "Wall only", p => BuildingPlanOps.RemoveWall(p, wall)));
            Assert.AreEqual(before, Json(d));

            int undo = Undo.GetCurrentGroup();
            Assert.IsTrue(DirectEdit.DeleteWall(d, wall, true));
            Assert.IsNull(BuildingPlanOps.Wall(d.Plan, wall));
            Assert.AreEqual(OutlineSource.Independent, d.Plan.floors[0].source);
            CollectionAssert.AreEqual(outline, Outline(d), "the floor keeps its shape");
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d), "one Undo step brings both back");
        }

        [Test]
        public void AHole_KeepsItsId_DragsWithinItsFloor_AndAWallStopsBeforeCuttingIt()
        {
            var d = House();
            var f = d.Plan.floors[0];
            var hole = f.holes[0].id;
            var target = new PlanTarget { kind = DragKind.Hole, wall = -1, edge = -1, corner = -1, opening = -1, floor = 0, floorHole = 0, local = new Vector3(3, 0, 1.4f) };
            var drag = new PlanDrag(d, target);
            Assert.IsTrue(drag.Move(new Vector2(-0.5f, 0.3f), true));
            Assert.IsFalse(drag.Stopped);
            drag.Move(new Vector2(4f, 0f), true); // past the floor's east edge (x 5.1): it stops inside
            Assert.IsTrue(drag.Stopped);
            float maxX = float.MinValue; foreach (var c in drag.preview.floors[0].holes[0].corners) maxX = Mathf.Max(maxX, c.position.x);
            Assert.That(maxX, Is.LessThan(5.1f));
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(hole, d.Plan.floors[0].holes[0].id, "same id after the move");
            Undo.PerformUndo();
            Assert.AreEqual(hole, d.Plan.floors[0].holes[0].id, "and after Undo");
            Assert.AreEqual(2.4f, d.Plan.floors[0].holes[0].corners[0].position.x, 1e-4f);

            // the east wall pulled in over the hole: it stops where the hole still fits in the floor that follows it
            var wallDrag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(5, 1, 0) });
            wallDrag.Move(new Vector2(-3f, 0f), true);
            Assert.IsTrue(wallDrag.Stopped);
            Assert.IsTrue(PlanGeometry.FloorFits(wallDrag.preview, 0));
            wallDrag.Cancel();
        }

        [Test]
        public void AnIndependentFloorsEdge_DragsIn10cmSteps_AsOneUndo()
        {
            var d = NewPlan();
            PartId floor = default;
            PlanEdits.Edit(d, "Floor", p => !(floor = BuildingPlanOps.AddFloor(p, p.levels[0].id, new[] { new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 3), new Vector2(0, 3) })).IsNone);
            PlanMeshes.Build(d);
            Undo.ClearAll();
            string before = Json(d);
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(3.95f, 5f, 1.5f), Vector3.down), null, out var hit, out var t, out _));
            Assert.AreSame(d, hit);
            Assert.AreEqual(DragKind.FloorEdge, t.kind); Assert.AreEqual(1, t.edge, "the east edge");
            var drag = new PlanDrag(d, t);
            Assert.IsTrue(drag.Move(new Vector2(0.73f, 0f), true));
            drag.Show();
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(4.7f, d.Plan.floors[0].corners[1].position.x, 1e-4f);
            Assert.AreEqual(4.7f, d.Plan.floors[0].corners[2].position.x, 1e-4f);
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d));
            PlanMeshes.Build(d); // as the editor's update does after an Undo

            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(0.1f, 5f, 0.1f), Vector3.down), null, out _, out t, out _));
            Assert.AreEqual(DragKind.FloorCorner, t.kind); Assert.AreEqual(0, t.corner);
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(2f, 5f, 1.5f), Vector3.down), null, out _, out t, out _));
            Assert.AreEqual(DragKind.Floor, t.kind, "the middle selects the floor");
        }

        [Test]
        public void APressInsideAHole_FindsTheHole_NotTheGroundSeenThroughIt()
        {
            var d = House(); // hole (2.4, 0.4) .. (3.6, 2.4)
            foreach (var ray in new[] { new Ray(new Vector3(3f, 5f, 1.4f), Vector3.down), new Ray(new Vector3(-2f, 8f, -8f), (new Vector3(3f, 0f, 1.4f) - new Vector3(-2f, 8f, -8f)).normalized) })
            {
                Assert.IsTrue(PlanPicking.Pick(ray, null, out var hit, out var t, out _), "the middle of the hole");
                Assert.AreSame(d, hit);
                Assert.AreEqual(DragKind.Hole, t.kind);
                Assert.AreEqual(0, t.floorHole);
            }
        }

        [Test]
        public void Picking_TheFloor_ItsHole_AndAWindowAboveIt()
        {
            var d = House();
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(-2f, 5f, 0f), Vector3.down), null, out var hit, out var t, out _));
            Assert.AreSame(d, hit);
            Assert.AreEqual(DragKind.Floor, t.kind, "a floor following a wall is selected, not dragged");
            Assert.AreEqual(0, t.floor);
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(3f, 5f, 0.25f), Vector3.down), null, out _, out t, out _));
            Assert.AreEqual(DragKind.Hole, t.kind); Assert.AreEqual(0, t.floorHole);
            // through the south window, aimed down at the floor inside: the window, not the floor behind it
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(-2.5f, 3.2f, -6f), (new Vector3(-2.5f, 0f, 0f) - new Vector3(-2.5f, 3.2f, -6f)).normalized), null, out _, out t, out _));
            Assert.AreEqual(DragKind.Opening, t.kind); Assert.IsTrue(t.hole);
        }

        [Test]
        public void SameHousesWithFloors_ShareOneMesh_AndTheSceneKeepsThePlanOnly()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var a = DirectEdit.CreateSample();
            var b = DirectEdit.CreateSample();
            PlanMeshes.Build(a); PlanMeshes.Build(b);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            var ids = Json(a);
            int verts = a.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            path = AssetDatabase.GenerateUniqueAssetPath("Assets/PlanFloor_" + System.Guid.NewGuid().ToString("N") + ".unity");
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            StringAssert.DoesNotContain("--- !u!43 ", File.ReadAllText(path), "no Mesh object in the scene file");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            BuildingData back = null;
            foreach (var go in scene.GetRootGameObjects()) if (go.TryGetComponent(out BuildingData x) && Json(x) == ids) back = x;
            Assert.IsNotNull(back, "the plan, ids and all, as it was saved");
            PlanMeshes.Build(back);
            Assert.AreEqual(verts, back.GetComponent<MeshFilter>().sharedMesh.vertexCount);
        }
    }
}
