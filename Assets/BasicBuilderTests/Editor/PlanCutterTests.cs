using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.3: boolean cutters on 3.0 buildings. Not objects; cutting only the parts they target (none listed: nothing), after
    /// the arrays are made (a single copy too); only the parts they touch are cut again when they move; the colliders follow
    /// the cut (no invisible wall); the cut faces take the cutter's material; Undo and a real scene.
    /// </summary>
    public class PlanCutterTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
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
            made.Clear();
            BuilderContext.Refresh();
        }

        static int Vertices(BuildingData d) => d.GetComponent<MeshFilter>().sharedMesh.vertexCount;

        // a world point at (x, up, z) of the building's plan
        static Vector3 At(BuildingData d, float x, float up, float z) => d.transform.TransformPoint(new Vector3(x, up, z));

        // in a box collider, or between two faces of a mesh collider (rays both ways, back faces counted)
        static bool Solid(BuildingData d, Vector3 world)
        {
            Physics.SyncTransforms();
            if (Physics.CheckSphere(world, 0.05f)) return true;
            bool was = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                bool Hit(Vector3 dir) => Physics.Raycast(world, dir, 0.35f);
                return Hit(Vector3.right) && Hit(Vector3.left) || Hit(Vector3.forward) && Hit(Vector3.back);
            }
            finally { Physics.queriesHitBackfaces = was; }
        }

        // the first wall of a 6 x 4 room runs (0,0)-(6,0): a cutter through its middle at 1.2 m
        static PartId Cutter(BuildingData d, PartId wall)
        {
            Undo.IncrementCurrentGroup();
            var id = PlanInspector.AddCutter(d, wall);
            Assert.IsFalse(id.IsNone);
            return id;
        }

        [Test]
        public void ABoxCutter_CutsItsWallOnly_ItsCollidersToo_UndoneInOneStep()
        {
            var d = PlanStairsTests.House(made, 0f, 6f, 4f, 1);
            var wall = d.Plan.walls[0].id;
            int vertices = Vertices(d);
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            var mid = At(d, 3f, 1.2f, 0f);
            Assert.IsTrue(Solid(d, mid), "a wall there");
            var c = Cutter(d, wall);
            var cutter = BuildingPlanOps.Cutter(d.Plan, c);
            Assert.AreEqual(CutTargetMode.SelectedParts, cutter.targetMode);
            Assert.AreNotEqual(vertices, Vertices(d), "its wall cut");
            Assert.IsFalse(Solid(d, mid), "no invisible wall where the cut is");
            Assert.IsTrue(Solid(d, At(d, 1f, 1.2f, 0f)), "the wall beside it as it was");
            Assert.IsTrue(Solid(d, At(d, 0f, 1.2f, 2f)), "the other walls as they were");
            Assert.IsFalse(PlanPicking.Raycast(d, new Ray(At(d, 3f, 1.2f, -2f), Vector3.forward), out float t, out _, out _, out _) && t < 2.2f, "a ray goes through");
            int extra = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length - objects;
            Assert.LessOrEqual(extra, 1, "no object for the cutter (one for the cut part's collider at most)");
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));

            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.IsNull(BuildingPlanOps.Cutter(d.Plan, c));
            Assert.AreEqual(vertices, Vertices(d));
            Assert.IsTrue(Solid(d, mid));
        }

        [Test]
        public void NoPartListed_CutsNothing_AllWallsCutsEveryWallItMeets()
        {
            var d = PlanStairsTests.House(made, 40f, 6f, 4f, 1);
            int vertices = Vertices(d);
            var c = Cutter(d, d.Plan.walls[0].id);
            Assert.IsTrue(PlanFields.Commit(d, "Targets", q => BuildingPlanOps.Cutter(q, c).targets.Clear()));
            Assert.AreEqual(vertices, Vertices(d), "none listed: nothing cut");
            Assert.IsTrue(Solid(d, At(d, 3f, 1.2f, 0f)));
            // across the corner: both walls there
            Assert.IsTrue(PlanFields.Commit(d, "Mode", q => { var x = BuildingPlanOps.Cutter(q, c); x.targetMode = CutTargetMode.AllWalls; x.position = new Vector3(0f, 1.2f, 0f); x.rotation = 0f; x.size = new Vector3(1.2f, 1f, 1.2f); }));
            Assert.IsFalse(Solid(d, At(d, 0.3f, 1.2f, 0f)));
            Assert.IsFalse(Solid(d, At(d, 0f, 1.2f, 0.3f)));
            Assert.IsTrue(Solid(d, At(d, 3f, 1.2f, 0f)));
        }

        [Test]
        public void AMovedCutter_CutsAgainOnlyThePartsItLeavesAndMeets_TheOldOneComesBack()
        {
            var d = PlanStairsTests.House(made, 80f, 6f, 4f, 1);
            int vertices = Vertices(d);
            var c = Cutter(d, d.Plan.walls[0].id);
            Assert.IsTrue(PlanFields.Commit(d, "Mode", q => BuildingPlanOps.Cutter(q, c).targetMode = CutTargetMode.EntireLevel));
            int made0 = PlanCutters.Made;
            Assert.IsTrue(PlanFields.Commit(d, "Move", q => BuildingPlanOps.Cutter(q, c).position.x = 4f));
            Assert.LessOrEqual(PlanCutters.Made - made0, 2, "the wall it is in (and the floor it may touch), nothing else");
            Assert.IsTrue(Solid(d, At(d, 3f + 0.4f - 1f, 1.2f, 0f)) || Solid(d, At(d, 2.2f, 1.2f, 0f)), "where it was is wall again");
            Assert.IsFalse(Solid(d, At(d, 4f, 1.2f, 0f)));
            // away from every part: the building as it was
            Assert.IsTrue(PlanFields.Commit(d, "Move", q => BuildingPlanOps.Cutter(q, c).position = new Vector3(3f, 1.2f, 2f)));
            Assert.AreEqual(vertices, Vertices(d), "its old and new places both looked at");
        }

        [Test]
        public void ACutter_CanCutOneCopyOfAnArray_AndItsFacesTakeItsMaterial()
        {
            var d = PlanStairsTests.House(made, 120f, 12f, 6f, 1);
            var col = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Column", q => !(col = BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(2f, 3f), ColumnOps.Settings(ColumnSection.Rectangle, ColumnPreset.Plain))).IsNone));
            PlanMeshes.Build(d);
            Undo.IncrementCurrentGroup();
            var arr = PlanInspector.MakeArray(d, col, ArrayType.Linear);
            var copy = PartId.Derive(arr, col, 1, 0);
            var cx = PlanArrays.Resolved(d).columns.Single(x => x.id == copy).position;
            var red = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Cut Red" };
            try
            {
                var c = PartId.None;
                Assert.IsTrue(PlanFields.Commit(d, "Cutter", q => c = BuildingPlanOps.AddCutter(q, q.levels[0].id, new PlanCutter
                {
                    position = new Vector3(cx.x, 1.5f, cx.y), size = new Vector3(1f, 0.5f, 1f), targets = new List<PartId> { copy }, material = red,
                })));
                Assert.IsFalse(Solid(d, At(d, cx.x, 1.5f, cx.y)), "the copy cut");
                Assert.IsTrue(Solid(d, At(d, 2f, 1.5f, 3f)), "its source not");
                Assert.IsTrue(Solid(d, At(d, cx.x, 0.5f, cx.y)), "the copy below the cut");
                Assert.Contains(red, d.GetComponent<MeshRenderer>().sharedMaterials, "the cut faces in the cutter's material");
            }
            finally { Object.DestroyImmediate(red); }
        }

        [Test]
        public void Cutters_SurviveARealSceneSavedClosedAndOpened()
        {
            const string path = "Assets/BasicBuilderTests/Cutter3Scene.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var d = PlanStairsTests.House(new List<GameObject>(), 0f, 6f, 4f, 1);
                Cutter(d, d.Plan.walls[0].id);
                string plan = JsonUtility.ToJson(d.Plan);
                int vertices = Vertices(d);
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan));
                PlanMeshes.Build(back);
                Assert.AreEqual(vertices, Vertices(back));
                Assert.IsFalse(Solid(back, At(back, 3f, 1.2f, 0f)));
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
