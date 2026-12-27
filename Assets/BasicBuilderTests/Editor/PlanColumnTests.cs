using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.1: columns on 3.0 buildings, as 2.43's: placed on a level, as high as the level (up to the next slab) unless set,
    /// in the building's one mesh and its colliders, moved, painted, kept in presets, through Undo and a real scene.
    /// </summary>
    public class PlanColumnTests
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

        PartId Place(BuildingData d, Vector2 at, ColumnSection section = ColumnSection.Round, ColumnPreset preset = ColumnPreset.Classical, int level = 0)
        {
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            Assume.That(t.IsPlan && t.data == d);
            var s = ColumnOps.Settings(section, preset);
            var lid = d.Plan.levels[level].id;
            var id = PlanDraw.Write(t, "Place Column", d.transform.position, (q, b, _) => BuildingPlanOps.AddColumn(q, lid, at, s));
            Assert.IsFalse(id.IsNone, PlanDraw.Refusal);
            return id;
        }

        static float Top(BuildingData d) => d.GetComponent<MeshFilter>().sharedMesh.bounds.max.y;

        [Test]
        public void APlacedColumn_IsInTheBuildingsMesh_AsHighAsItsLevel_FollowingIt_OneUndoStep()
        {
            var d = PlanStairsTests.House(made, 0f, 6f, 6f, 2);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var id = Place(d, new Vector2(3f, 3f));
            var p = d.Plan;
            var c = BuildingPlanOps.Column(p, id);
            Assert.IsNotNull(c);
            Assert.AreEqual(p.levels[0].id, c.level);
            Assert.Greater(c.rings.Count, 0, "the Classical base and capital");
            Assert.Greater(d.GetComponent<MeshFilter>().sharedMesh.vertexCount, vertices, "in the building's own mesh");
            Assert.AreEqual(1, d.GetComponentsInChildren<MeshFilter>().Length, "no object of its own");
            Assert.AreEqual(3f - 0.2f, PlanGeometry.Column(p, c).height, 1e-4f, "up to the slab of the level above");
            Assert.IsTrue(DirectEdit.SelectedPart(out var sd, out var sid) && sd == d && sid == id, "selected");

            // the level made higher: it follows, by its level's id (each edit an Undo step of its own, as in the inspector)
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => { var l = q.levels[0]; l.height = 3.5f; q.levels[0] = l; var u = q.levels[1]; u.elevation = 3.5f; q.levels[1] = u; }));
            Assert.AreEqual(3.5f - 0.2f, PlanGeometry.Column(d.Plan, BuildingPlanOps.Column(d.Plan, id)).height, 1e-4f);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => { var x = BuildingPlanOps.Column(q, id); x.autoHeight = false; x.height = 1.5f; }));
            Assert.AreEqual(1.5f, PlanGeometry.Column(d.Plan, BuildingPlanOps.Column(d.Plan, id)).height, 1e-4f);

            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            Assert.IsTrue(BuildingPlanOps.Column(d.Plan, id).autoHeight);
            Undo.PerformUndo();
            Assert.AreEqual(3f, d.Plan.levels[0].height, 1e-4f);
            Undo.PerformUndo();
            Assert.IsNull(BuildingPlanOps.Column(d.Plan, id), "placing was one Undo step");
            PlanMeshes.Build(d); // as the Undo callback does
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            Undo.PerformRedo();
            Assert.IsNotNull(BuildingPlanOps.Column(d.Plan, id));
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void AColumn_IsPicked_DraggedWhole_PaintedAndDeleted_WithItsLevel()
        {
            var d = PlanStairsTests.House(made, 40f, 6f, 6f, 2);
            var id = Place(d, new Vector2(3f, 3f), ColumnSection.Rectangle, ColumnPreset.Pillar);
            var mid = d.transform.TransformPoint(new Vector3(3f, 1.5f, 3f));
            var ray = new Ray(mid + new Vector3(0f, 0f, -2.5f), Vector3.forward);
            Assert.IsTrue(PlanPicking.Pick(ray, null, out var hit, out var target, out _), "picked");
            Assert.AreEqual(d, hit);
            Assert.AreEqual(DragKind.Part, target.kind);
            Assert.AreEqual(id, target.part);

            var drag = new PlanDrag(d, target);
            drag.Move(new Vector2(1f, 0.5f), false);
            drag.Show();
            drag.Commit();
            var c = BuildingPlanOps.Column(d.Plan, id);
            Assert.AreEqual(4f, c.position.x, 1e-3f);
            Assert.AreEqual(3.5f, c.position.y, 1e-3f);

            // painted as a part: its shaft, then its base and capital apart
            var red = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Red" };
            try
            {
                // the shaft painted where the ray hits it, then the rings in the inspector
                Assert.IsTrue(PlanPaint.Hit(d, new Ray(d.transform.TransformPoint(new Vector3(4f, 1.5f, 1f)), Vector3.forward), out var ph), "the shaft hit");
                Assert.AreEqual(PartKind.Column, ph.kind);
                Assert.AreEqual(0, ph.slot);
                var blue = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Blue" };
                Assert.IsTrue(PlanPaint.Paint(ph, blue, PaintScope.Part));
                Assert.AreSame(blue, BuildingPlanOps.Column(d.Plan, id).material);
                Object.DestroyImmediate(blue);
                Assert.IsTrue(PlanFields.Commit(d, "Paint", q => BuildingPlanOps.Column(q, id).trimMaterial = red));
                var mats = PlanGeometry.ColumnMaterials(d.Plan, BuildingPlanOps.Column(d.Plan, id));
                Assert.AreSame(red, mats[1]);
                Assert.AreSame(red, mats[2], "its top and bottom take the base and capital's");
                Assert.AreNotSame(red, mats[0], "its shaft as painted");
                Assert.IsTrue(PlanPaint.Overridden(d.Plan, PartKind.Column, d.Plan.columns.FindIndex(x => x.id == id)));
            }
            finally { Object.DestroyImmediate(red); }

            Assert.IsTrue(DirectEdit.RemovePart(d, id));
            Assert.IsNull(BuildingPlanOps.Column(d.Plan, id));
            Undo.PerformUndo();
            Assert.IsNotNull(BuildingPlanOps.Column(d.Plan, id));
            var level = d.Plan.levels[0].id;
            Assert.IsTrue(PlanEdits.Edit(d, "Remove Level", q => BuildingPlanOps.RemoveLevel(q, level, false)));
            Assert.IsNull(BuildingPlanOps.Column(d.Plan, id), "gone with its level");
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void ColumnColliders_AreABoxOrACapsule_AndAPresetCarriesItsSettings()
        {
            var d = PlanStairsTests.House(made, 80f, 8f, 6f, 1);
            var square = Place(d, new Vector2(2f, 3f), ColumnSection.Rectangle, ColumnPreset.Plain);
            var round = Place(d, new Vector2(6f, 3f), ColumnSection.Round, ColumnPreset.Classical);
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.CheckSphere(d.transform.TransformPoint(new Vector3(2f, 1.5f, 3f)), 0.05f), "the square one is solid");
            Assert.IsTrue(Physics.CheckSphere(d.transform.TransformPoint(new Vector3(6f, 1.5f, 3f)), 0.05f), "the round one too");
            Assert.IsFalse(Physics.CheckSphere(d.transform.TransformPoint(new Vector3(4f, 1.5f, 3f)), 0.05f), "not between them");
            Assert.AreEqual(1, d.GetComponentsInChildren<CapsuleCollider>().Length);

            string old = PlanPresets.Folder;
            PlanPresets.Folder = "Assets/BasicBuilderTests/ColumnPresets";
            try
            {
                int ri = d.Plan.columns.FindIndex(x => x.id == round);
                var preset = PlanPresets.Save(d.Plan, PartKind.Column, ri, "Classical");
                Assert.IsNotNull(preset);
                Assert.AreEqual(Vector2.zero, preset.column.position, "not where it was");
                int si = d.Plan.columns.FindIndex(x => x.id == square);
                Assert.IsTrue(PlanPresets.Apply(d, preset, PartKind.Column, si));
                var c = BuildingPlanOps.Column(d.Plan, square);
                Assert.AreEqual(ColumnSection.Round, c.section);
                Assert.AreEqual(BuildingPlanOps.Column(d.Plan, round).rings.Count, c.rings.Count);
                Assert.AreEqual(2f, c.position.x, 1e-4f, "where it was");
                Assert.AreEqual(square, c.id);
            }
            finally
            {
                AssetDatabase.DeleteAsset(PlanPresets.Folder);
                PlanPresets.Folder = old;
            }
        }

        [Test]
        public void Columns_SurviveARealSceneSavedClosedAndOpened()
        {
            const string path = "Assets/BasicBuilderTests/Column3Scene.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var d = PlanStairsTests.House(new List<GameObject>(), 0f, 6f, 6f, 2);
                Place(d, new Vector2(2f, 2f));
                Place(d, new Vector2(4f, 4f), ColumnSection.Polygon, ColumnPreset.Pillar, 1);
                string plan = JsonUtility.ToJson(d.Plan);
                int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan), "as saved");
                Assert.AreEqual(2, back.Plan.columns.Count);
                PlanMeshes.Build(back);
                Assert.AreEqual(vertices, back.GetComponent<MeshFilter>().sharedMesh.vertexCount);
                Assert.IsTrue(BuildingPlanOps.Validate(back.Plan));
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
