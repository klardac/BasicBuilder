using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>The Quick Actions for a selection, the toolbar's order and the building's counts.</summary>
    public class QuickActionTests
    {
        Building b;

        [SetUp]
        public void SetUp() => b = LevelOps.CreateBuilding("Quick Test", Vector3.zero);

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            var s = BuilderSettings.instance;
            s.toolbarOrder.Clear(); s.toolbarHidden.Clear(); s.toolbarIconsOnly = false;
        }

        [Test]
        public void AWall_GetsItsActions()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, true, b.GetLevels()[0].transform, 0.2f);
            var a = QuickActions.For(new[] { w.gameObject });
            CollectionAssert.AreEqual(new[] { "Add Opening", "Add Moulding", "Add Floor", "Materials", "Reverse", "Bake" }, a.Select(x => x.label));
            Assert.AreEqual("Wall Selected", QuickActions.Title(new[] { w.gameObject }));
            int floors = b.GetComponentsInChildren<BuilderFloor>().Length;
            a.Single(x => x.label == "Add Floor").run();
            Assert.AreEqual(floors + 1, b.GetComponentsInChildren<BuilderFloor>().Length, "Add Floor puts a floor under it");
            CollectionAssert.IsEmpty(QuickActions.For(new GameObject[0]));
        }

        [Test]
        public void TheToolbar_FollowsItsSettings()
        {
            var s = BuilderSettings.instance;
            Assert.AreEqual(ToolbarItems.All.Length, ToolbarItems.Ordered().Length);
            s.toolbarOrder.Add(Bake.Id);
            s.toolbarHidden.Add(MeasureButton.Id);
            var ids = ToolbarItems.Ordered();
            Assert.AreEqual(Bake.Id, ids[0], "a button moved to the front");
            CollectionAssert.DoesNotContain(ids, MeasureButton.Id, "a hidden button");
            Assert.AreEqual(ToolbarItems.All.Length - 1, ids.Length);
            s.toolbarIconsOnly = true;
            Assert.AreEqual(ToolbarItems.Icon(DrawWalls.Id) != null ? "" : "Walls", ToolbarItems.Text(DrawWalls.Id, "Walls"));
        }

        [Test]
        public void TheBuildingsCounts_AreItsMeshes()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, b.GetLevels()[0].transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var c = MeshStats.Of(b.gameObject);
            Assert.AreEqual(w.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3, c.tris);
            Assert.AreEqual(c.tris, c.quads * 2, "a plain wall is all quads");
            Assert.AreEqual(1, c.meshes);
        }
    }
}
