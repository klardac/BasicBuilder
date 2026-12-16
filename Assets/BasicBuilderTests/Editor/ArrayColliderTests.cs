using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>The copies of an array of a part with box colliders have the boxes the original has, refresh after refresh.</summary>
    public class ArrayColliderTests
    {
        Building h;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            h = LevelOps.CreateBuilding("Array Boxes", new Vector3(1700f, 0f, 0f));
            RoomLayout.Create(h.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            BuilderSystem.RefreshAll();
        }

        [TearDown]
        public void TearDown()
        {
            if (h != null) Object.DestroyImmediate(h.gameObject);
            Undo.ClearAll();
        }

        static int Boxes(Component c) => c.GetComponentsInChildren<BoxCollider>(true).Length;

        [Test]
        public void CopiesOfAWallWithBoxes_KeepTheOriginalsBoxes_RefreshAfterRefresh()
        {
            var wall = h.GetComponentsInChildren<BuilderWall>().First();
            wall.colliderType = PartCollider.Simple;
            BuilderSystem.Refresh(wall, true);
            int own = Boxes(wall);
            Assert.Greater(own, 0);
            var array = ArrayOps.Add(wall.gameObject);
            var log = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 4; i++)
            {
                if (i == 3) BuilderSystem.RefreshAll(true); else BuilderSystem.RefreshAll();
                var copies = h.GetComponentsInChildren<BuilderArrayCopy>(true);
                log.Add($"refresh {i}: original {Boxes(wall)}, copies {copies.Length}: {string.Join(",", copies.Select(c => $"{c.name}/{c.transform.parent.name}={Boxes(c)} holders {c.GetComponentsInChildren<Transform>(true).Count(t => t.name == SimpleColliders.Name)}"))}");
            }
            var all = h.GetComponentsInChildren<BuilderArrayCopy>(true);
            Assert.AreEqual(array.Count - 1, all.Length, string.Join("\n", log));
            foreach (var c in all) Assert.AreEqual(Boxes(wall), Boxes(c), string.Join("\n", log));
            Assert.AreEqual(own, Boxes(wall), string.Join("\n", log));
        }
    }
}
