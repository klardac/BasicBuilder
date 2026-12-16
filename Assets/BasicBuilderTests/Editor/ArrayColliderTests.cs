using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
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

        BuilderWall ArrayOfAWall(out BuilderArray array)
        {
            var wall = h.GetComponentsInChildren<BuilderWall>().First();
            wall.colliderType = PartCollider.Simple;
            BuilderSystem.Refresh(wall, true);
            array = ArrayOps.Add(wall.gameObject);
            BuilderSystem.RefreshAll();
            return wall;
        }

        int AllBoxes() => h.GetComponentsInChildren<Collider>(true).Length;

        [Test]
        public void ManyRefreshesAndRebuilds_KeepTheBoxes_StandardAndOptimized([Values(false, true)] bool optimized)
        {
            var s = BuilderSettings.instance;
            var was = s.colliderMerge;
            s.colliderMerge = optimized ? ColliderMerge.Optimized : ColliderMerge.Standard;
            try
            {
                var wall = ArrayOfAWall(out var array);
                BuilderSystem.RefreshAll(true);
                int boxes = AllBoxes();
                for (int i = 0; i < 100; i++) BuilderSystem.RefreshAll();
                Assert.AreEqual(boxes, AllBoxes(), "100 refreshes");
                for (int i = 0; i < 20; i++) BuilderSystem.RefreshAll(true);
                Assert.AreEqual(boxes, AllBoxes(), "20 rebuilds");
                foreach (var c in h.GetComponentsInChildren<BuilderArrayCopy>(true)) Assert.AreEqual(Boxes(wall), Boxes(c));
            }
            finally { s.colliderMerge = was; }
        }

        [Test]
        public void MoreAndFewerCopies_AndTheirUndo_GiveTheRightBoxes()
        {
            var wall = ArrayOfAWall(out var array);
            int each = Boxes(wall);
            int others = AllBoxes() - each * array.Count;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(array, "More");
            array.count = 6;
            Undo.IncrementCurrentGroup();
            BuilderSystem.RefreshAll();
            BuilderSystem.RefreshAll();
            Assert.AreEqual(5, h.GetComponentsInChildren<BuilderArrayCopy>(true).Length);
            Assert.AreEqual(others + each * 6, AllBoxes(), "six of them");
            Undo.PerformUndo();
            BuilderSystem.RefreshAll();
            BuilderSystem.RefreshAll();
            Assert.AreEqual(4, array.count);
            Assert.AreEqual(3, h.GetComponentsInChildren<BuilderArrayCopy>(true).Length);
            Assert.AreEqual(others + each * 4, AllBoxes(), "four again");
            Undo.PerformRedo();
            BuilderSystem.RefreshAll();
            BuilderSystem.RefreshAll();
            Assert.AreEqual(others + each * 6, AllBoxes(), "six again");
        }

        [Test]
        public void ExtraHoldersLeftByOlderVersions_GoOnTheNextBuild_TheUsersCollidersStay()
        {
            var wall = h.GetComponentsInChildren<BuilderWall>().First();
            wall.colliderType = PartCollider.Simple;
            BuilderSystem.Refresh(wall, true);
            int own = Boxes(wall);
            // as 2.40.0 left them: the holders of copies taken apart, on the original
            for (int i = 0; i < 3; i++) Object.Instantiate(wall.transform.Find(SimpleColliders.Name).gameObject, wall.transform).name = SimpleColliders.Name;
            var mine = new GameObject("My Trigger");
            mine.transform.SetParent(wall.transform, false);
            mine.AddComponent<BoxCollider>().isTrigger = true;
            Assert.AreEqual(own * 4 + 1, Boxes(wall));
            BuilderSystem.Refresh(wall, true);
            Assert.AreEqual(own + 1, Boxes(wall), "one holder left, and the user's collider");
            Assert.IsNotNull(mine.GetComponent<BoxCollider>());
            // one of the user's own, named like ours but with something else in it: never deleted
            var theirs = new GameObject(SimpleColliders.Name);
            theirs.transform.SetParent(wall.transform, false);
            var trigger = new GameObject("Door Trigger");
            trigger.transform.SetParent(theirs.transform, false);
            trigger.AddComponent<BoxCollider>().isTrigger = true;
            trigger.AddComponent<AudioSource>();
            BuilderSystem.Refresh(wall, true);
            Assert.IsTrue(theirs != null && trigger != null, "a holder with something not ours in it stays");
        }

        [Test]
        public void SavedAndOpenedAgain_TheBoxesDoNotGrow()
        {
            const string path = "Assets/__BBArrayColliderTest.unity";
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                h = LevelOps.CreateBuilding("Array Boxes", new Vector3(1700f, 0f, 0f));
                RoomLayout.Create(h.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
                BuilderSystem.RefreshAll();
                ArrayOfAWall(out _);
                int boxes = AllBoxes();
                EditorSceneManager.SaveScene(scene, path);
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                h = Object.FindAnyObjectByType<Building>();
                for (int i = 0; i < 3; i++) BuilderSystem.RefreshAll();
                Assert.AreEqual(boxes, AllBoxes());
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                h = null;
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void ABakeUndone_BringsBackEveryPartOpeningArrayAndCopy()
        {
            var wall = ArrayOfAWall(out var array);
            var door = new GameObject("Door");
            door.transform.SetParent(wall.transform, false);
            door.transform.localPosition = new Vector3(2f, 0f, 0f);
            var o = door.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = 0.9f; o.height = 2f;
            BuilderSystem.RefreshAll();
            BuilderSystem.RefreshAll();
            string Count() => $"walls {h.GetComponentsInChildren<BuilderWall>(true).Length}, floors {h.GetComponentsInChildren<BuilderFloor>(true).Length}, openings {h.GetComponentsInChildren<BuilderOpening>(true).Length}, arrays {h.GetComponentsInChildren<BuilderArray>(true).Length}, copies {h.GetComponentsInChildren<BuilderArrayCopy>(true).Length}, boxes {AllBoxes()}";
            string before = Count();
            Undo.IncrementCurrentGroup();
            BakeOps.Bake(new[] { h.gameObject }, new BakeOptions());
            Assert.AreEqual(0, h.GetComponentsInChildren<BuilderWall>(true).Length, "baked");
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            Assert.AreEqual(before, Count());
        }

        [Test]
        public void ABake_HasNoExtraBoxes()
        {
            var wall = ArrayOfAWall(out var array);
            BuilderSystem.RefreshAll();
            int boxes = AllBoxes();
            BakeOps.Bake(new[] { h.gameObject }, new BakeOptions());
            Assert.AreEqual(boxes, AllBoxes());
        }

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
