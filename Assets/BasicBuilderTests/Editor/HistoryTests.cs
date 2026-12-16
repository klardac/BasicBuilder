using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Backups before large operations, undoing a bake, restoring a backup.</summary>
    public class HistoryTests
    {
        Building b;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("History Test", Vector3.zero);
            PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, true, b.GetLevels()[0].transform, 0.2f);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var x in Object.FindObjectsByType<Building>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(x => x.name == "History Test")) Object.DestroyImmediate(x.gameObject);
            AssetDatabase.DeleteAsset(HistoryOps.Root);
        }

        [Test]
        public void ABake_IsBackedUp_AndUndone()
        {
            BakeOps.Bake(new[] { b.gameObject });
            Assert.IsNull(b.GetComponentInChildren<BuilderWall>(true));
            Assert.AreEqual(1, HistoryOps.BackupsOf(b.gameObject).Count);
            Assert.IsTrue(HistoryOps.Of(b.gameObject.scene, false).entries.Any(e => e.name == "Bake" && e.target == b.name));
            Undo.PerformUndo();
            Assert.IsNotNull(b.GetComponentInChildren<BuilderWall>(true), "Ctrl+Z brings the wall back");
        }

        [Test]
        public void ABackup_IsRestoredInPlace()
        {
            string path = HistoryOps.Backup(b.gameObject, "Checkpoint", true);
            Object.DestroyImmediate(b.GetComponentInChildren<BuilderWall>().gameObject);
            var back = HistoryOps.Restore(path, b.gameObject);
            Assert.IsTrue(b == null, "the building now is replaced");
            Assert.AreEqual("History Test", back.name);
            Assert.IsNotNull(back.GetComponentInChildren<BuilderWall>());
            Assert.IsFalse(PrefabUtility.IsPartOfAnyPrefab(back), "not tied to the backup");
            b = back.GetComponent<Building>();
            Assert.AreEqual(2, HistoryOps.BackupsOf(back).Count, "the building as it was is backed up first");
        }

        [Test]
        public void OnlyTheNewestBackups_AreKept_ButCheckpointsStay()
        {
            int keep = BuilderSettings.instance.backupsToKeep;
            BuilderSettings.instance.backupsToKeep = 2;
            try
            {
                HistoryOps.Backup(b.gameObject, "Mine", true);
                for (int i = 0; i < 4; i++) HistoryOps.Backup(b.gameObject, "Auto " + i, false);
                var left = HistoryOps.BackupsOf(b.gameObject);
                Assert.AreEqual(3, left.Count);
                Assert.IsTrue(left.Any(p => p.Contains("checkpoint")));
            }
            finally { BuilderSettings.instance.backupsToKeep = keep; }
        }

        [Test]
        public void TwoBuildingsOfOneName_KeepTheirOwnBackups_InABakeOfBoth()
        {
            int keep = BuilderSettings.instance.backupsToKeep;
            BuilderSettings.instance.backupsToKeep = 2;
            var other = LevelOps.CreateBuilding(b.name, new Vector3(60f, 0f, 0f));
            try
            {
                for (int i = 0; i < 3; i++) HistoryOps.Record("Step " + i, new[] { b.gameObject, other.gameObject }, true);
                Assert.AreEqual(2, HistoryOps.BackupsOf(b.gameObject).Count, "its own two newest");
                Assert.AreEqual(2, HistoryOps.BackupsOf(other.gameObject).Count, "and the other's, not thrown away for the first");
                Assert.IsEmpty(HistoryOps.BackupsOf(b.gameObject).Intersect(HistoryOps.BackupsOf(other.gameObject)));
                foreach (var p in HistoryOps.BackupsOf(other.gameObject)) Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(p), p);
            }
            finally
            {
                BuilderSettings.instance.backupsToKeep = keep;
                Object.DestroyImmediate(other.gameObject);
            }
        }

        [Test]
        public void BakeUndoRedoUndo_EndsAsItWas()
        {
            RoomLayout.Create(b.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            BuilderSystem.RefreshAll();
            Assert.IsNotNull(b.GetComponentInChildren<BuilderWall>(), "a building with parts");
            int parts = b.GetComponentsInChildren<BuilderWall>(true).Length + b.GetComponentsInChildren<BuilderFloor>(true).Length;
            Undo.IncrementCurrentGroup();
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Undo.IncrementCurrentGroup();
            Assert.AreEqual(0, b.GetComponentsInChildren<BuilderWall>(true).Length);
            Undo.PerformUndo();
            Assert.AreEqual(parts, b.GetComponentsInChildren<BuilderWall>(true).Length + b.GetComponentsInChildren<BuilderFloor>(true).Length, "undone");
            Undo.PerformRedo();
            Assert.AreEqual(0, b.GetComponentsInChildren<BuilderWall>(true).Length, "redone: baked again");
            Assert.IsTrue(b.GetComponentsInChildren<MeshFilter>(true).All(m => m.sharedMesh != null), "with its meshes");
            Undo.PerformUndo();
            Assert.AreEqual(parts, b.GetComponentsInChildren<BuilderWall>(true).Length + b.GetComponentsInChildren<BuilderFloor>(true).Length, "and undone again");
            BuilderSystem.RefreshAll(true);
            Assert.IsTrue(b.GetComponentsInChildren<BuilderWall>(true).All(w => w.GetComponent<MeshFilter>().sharedMesh != null), "and builds");
        }
    }

    /// <summary>Removes the backups the tests' bakes leave.</summary>
    [SetUpFixture]
    public class BackupCleanup
    {
        bool had;

        [OneTimeSetUp] public void Before() => had = AssetDatabase.IsValidFolder(HistoryOps.Root);

        [OneTimeTearDown]
        public void After()
        {
            if (!had) AssetDatabase.DeleteAsset(HistoryOps.Root);
        }
    }
}
