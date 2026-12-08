using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class LevelTests
    {
        Building b;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Test Building", Vector3.zero);
            b.defaultLevelHeight = 3f;
            b.defaultSlabThickness = 0.2f;
            var g = b.GetLevels()[0];
            g.height = 3f;
            g.slabThickness = 0.2f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
        }

        [Test]
        public void NewBuilding_HasAGroundFloor()
        {
            var levels = b.GetLevels();
            Assert.AreEqual(1, levels.Count);
            Assert.AreEqual(0, levels[0].Index);
            Assert.AreEqual("Ground Floor", levels[0].name);
            Assert.AreEqual(levels[0], b.ActiveLevel);
        }

        [Test]
        public void Levels_StackAboveAndBelow()
        {
            var l1 = LevelOps.AddLevel(b, true);
            var l2 = LevelOps.AddLevel(b, true);
            var bm = LevelOps.AddLevel(b, false);
            Assert.AreEqual(new[] { -1, 0, 1, 2 }, b.GetLevels().ConvertAll(l => l.Index).ToArray());
            Assert.AreEqual(3f, l1.Elevation, 1e-5f);
            Assert.AreEqual(6f, l2.Elevation, 1e-5f);
            Assert.AreEqual(-3f, bm.Elevation, 1e-5f);
            Assert.AreEqual(6f, l2.transform.localPosition.y, 1e-5f);
            Assert.AreEqual("Level 2", l2.name);
            Assert.AreEqual("Basement 1", bm.name);
        }

        [Test]
        public void ChangingAHeight_MovesTheLevelsAboveWithTheirParts()
        {
            var l1 = LevelOps.AddLevel(b, true);
            var l2 = LevelOps.AddLevel(b, true);
            var part = new GameObject("Part").transform;
            part.SetParent(l2.transform, false);
            part.localPosition = new Vector3(1f, 0.5f, 2f);

            l1.height = 4f;
            LevelOps.Restack(b);
            Assert.AreEqual(7f, l2.Elevation, 1e-5f);
            Assert.AreEqual(7.5f, part.position.y, 1e-5f);
        }

        [Test]
        public void RemovingALevel_ClosesTheGap()
        {
            var l1 = LevelOps.AddLevel(b, true);
            var l2 = LevelOps.AddLevel(b, true);
            LevelOps.RemoveLevel(l1);
            var levels = b.GetLevels();
            Assert.AreEqual(2, levels.Count);
            Assert.AreEqual(l2, levels[1]);
            Assert.AreEqual(1, l2.Index);
            Assert.AreEqual("Level 1", l2.name);
            Assert.AreEqual(3f, l2.Elevation, 1e-5f);
        }

        [Test]
        public void ManualElevation_IsKept_AndLevelsAboveFollowIt()
        {
            var l1 = LevelOps.AddLevel(b, true);
            var l2 = LevelOps.AddLevel(b, true);
            l1.autoElevation = false;
            l1.elevation = 10f;
            LevelOps.Restack(b);
            Assert.AreEqual(10f, l1.Elevation, 1e-5f);
            Assert.AreEqual(13f, l2.Elevation, 1e-5f);
        }

        [Test]
        public void ClearHeight_StopsUnderTheNextSlab()
        {
            var g = b.GetLevels()[0];
            var l1 = LevelOps.AddLevel(b, true);
            l1.slabThickness = 0.3f;
            Assert.AreEqual(2.7f, LevelOps.ClearHeight(g), 1e-5f);
            Assert.AreEqual(l1.Height, LevelOps.ClearHeight(l1), 1e-5f, "the top level has no slab above");
        }

        [Test]
        public void MoveToLevel_KeepsTheHeightAboveTheFloor()
        {
            var g = b.GetLevels()[0];
            var l1 = LevelOps.AddLevel(b, true);
            var part = new GameObject("Part").transform;
            part.SetParent(g.transform, false);
            part.localPosition = new Vector3(2f, 1f, 0f);
            Assert.AreEqual(1, LevelOps.MoveToLevel(new[] { part }, l1));
            Assert.AreEqual(l1.transform, part.parent);
            Assert.AreEqual(4f, part.position.y, 1e-5f);
            Assert.AreEqual(2f, part.position.x, 1e-5f);
        }

        [Test]
        public void ActiveLevel_CanBeChanged()
        {
            var l1 = LevelOps.AddLevel(b, true);
            LevelOps.SetActive(b, l1);
            Assert.AreEqual(l1, b.ActiveLevel);
            LevelOps.ApplyVisibility(b, LevelVisibility.All);
        }
    }
}
