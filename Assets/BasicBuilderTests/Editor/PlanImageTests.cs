using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.5: plan images (2.43's) on a 3.0 building's level: an editor-only reference beside it, following the level.</summary>
    public class PlanImageTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        [Test]
        public void OnALevel_ItLiesOnItsFloor_BesideTheBuilding_EditorOnly_AndFollowsTheLevel()
        {
            var d = PlanStairsTests.House(made, 540f, 6f, 4f, 2);
            d.transform.position = new Vector3(540f, 2f, 0f);
            PlanMeshes.Build(d);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var upper = d.Plan.levels[1].id;
            var img = PlanImageOps.Create(d, upper);
            made.Add(img.gameObject);
            Assert.AreEqual("EditorOnly", img.tag, "left out of builds");
            Assert.IsFalse(img.transform.IsChildOf(d.transform), "beside the building: not in its bakes or exports");
            Assert.IsTrue(SceneVisibilityManager.instance.IsPickingDisabled(img.gameObject, false), "not picked in the Scene view");
            Assert.AreEqual(2f + 3f, img.transform.position.y, 1e-4f, "on the upper level's floor");
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount, "not in the building's mesh");

            var lower = d.Plan.levels[0].id;
            Assert.IsTrue(PlanFields.Commit(d, "Taller", q => BuildingPlanOps.SetLevelHeight(q, lower, 3.6f)));
            Assert.AreEqual(2f + 3.6f, img.transform.position.y, 1e-4f, "moved with the level");
        }

        [Test]
        public void A243PlanImage_OnTheConvertedBuildingsLevel_LiesOnIts3_0Level()
        {
            var b = LevelOps.CreateBuilding("Image", new Vector3(560f, 0f, 0f));
            made.Add(b.gameObject);
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            PartOps.CreateWall(new[] { new PlanPoint(0f, 0f), new PlanPoint(5f, 0f), new PlanPoint(5f, 4f), new PlanPoint(0f, 4f) }, true, level.transform, 0.2f);
            var img = PlanImageOps.Create(level);
            made.Add(img.gameObject);
            Assert.IsTrue(PlanConvert.Analyze(b).Supported, PlanConvert.Analyze(b).ToMarkdown());
            var d = PlanConvert.Convert(b, out var r);
            Assert.IsNotNull(d, r.ToMarkdown());
            if (r.backup != null) AssetDatabase.DeleteAsset(r.backup);
            Assert.IsNull(img.level);
            Assert.AreEqual(d, img.building);
            Assert.AreEqual(d.Plan.levels[0].id, img.planLevel);

            // one under the building blocks, with why
            var b2 = LevelOps.CreateBuilding("Image Inside", new Vector3(580f, 0f, 0f));
            made.Add(b2.gameObject);
            var inside = PlanImageOps.Create(b2.GetLevels()[0]);
            inside.transform.SetParent(b2.transform, true);
            var report = PlanConvert.Analyze(b2);
            Assert.IsFalse(report.Supported);
            StringAssert.Contains("move it out", string.Join("\n", report.blockers));
        }
    }
}
