using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M8.1: 3.0 buildings' backups and history, by their building id: restored in one Undo step, materials, prefabs and anchors with them.</summary>
    public class PlanBackupTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Material> mats = new List<Material>();
        bool had;

        [OneTimeSetUp] public void Before() => had = AssetDatabase.IsValidFolder(HistoryOps.Root);

        [OneTimeTearDown]
        public void After()
        {
            if (!had) AssetDatabase.DeleteAsset(HistoryOps.Root);
        }

        [TearDown]
        public void TearDown()
        {
            HistoryOps.FailForTests = null;
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(x => x.name.StartsWith("Backup Test"))) Object.DestroyImmediate(d.gameObject);
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            foreach (var m in mats) if (m != null && !EditorUtility.IsPersistent(m)) Object.DestroyImmediate(m);
            mats.Clear();
        }

        BuildingData House(float x, string name = "Backup Test")
        {
            var d = PlanStairsTests.House(made, x, 6f, 4f, 1);
            d.name = name;
            return d;
        }

        static BuildingData Find(PartId id) => Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).SingleOrDefault(x => x.Id == id);

        [Test]
        public void ABackup_IsRestoredInPlace_InOneUndoStep_WithItsMaterialsAndAnchoredObjects_TheBuildingBackedUpFirst()
        {
            var d = House(2000f);
            var id = d.Id;
            var asset = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GetAssetPath(BuilderSystem.DefaultMaterial(null)));
            var scene = new Material(asset) { name = "Scene Only" }; mats.Add(scene);
            Assert.IsTrue(PlanFields.Commit(d, "Paint", q => { q.walls[0].frontMaterial = asset; q.walls[0].backMaterial = scene; q.walls[0].thickness = 0.3f; }));
            Assert.IsTrue(PlanFields.Commit(d, "Door", q => BuildingPlanOps.AddOpening(q, q.walls[0].id, q.walls[0].corners[0].edge, 2f, 0.9f, 2.1f, 0f, OpeningKind.Door)));
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube); lamp.name = "Lamp";
            Assert.IsNotNull(Anchors.Attach(lamp, d, d.Plan.openings[0].id, false));

            string path = HistoryOps.Backup(d.gameObject, "Mine", true);
            Assert.IsTrue(System.IO.File.Exists(path));
            StringAssert.Contains(id.ToString(), path, "kept under its building id");
            Assert.IsFalse(EditorUtility.IsPersistent(scene), "the scene's material stays the scene's");
            Assert.AreSame(scene, d.Plan.walls[0].backMaterial, "and the building keeps it");

            Assert.IsTrue(PlanFields.Commit(d, "Thin", q => q.walls[0].thickness = 0.1f));
            Undo.IncrementCurrentGroup();
            var back = HistoryOps.Restore(path, d.gameObject);
            Assert.IsTrue(d == null, "replaced");
            var r = back.GetComponent<BuildingData>();
            Assert.AreEqual(id, r.Id, "its building id");
            Assert.IsTrue(r.Usable);
            Assert.AreEqual(0.3f, r.Plan.walls[0].thickness, 1e-5f);
            Assert.AreSame(asset, r.Plan.walls[0].frontMaterial);
            Assert.IsNotNull(r.Plan.walls[0].backMaterial, "the scene's material came back, saved with the backup");
            Assert.IsTrue(EditorUtility.IsPersistent(r.Plan.walls[0].backMaterial));
            Assert.IsNotNull(back.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Lamp"), "the anchored object with it");
            Assert.AreEqual(1, back.GetComponentsInChildren<Transform>(true).Count(t => t.name == PlanColliders.HolderName && t.parent == back.transform), "one collider holder");
            Assert.IsNotNull(back.GetComponent<MeshFilter>().sharedMesh, "its mesh made again from its plan");
            Assert.AreEqual(2, HistoryOps.BackupsOf(back).Count, "the building as it was is backed up first");

            Undo.PerformUndo();
            var again = Find(id);
            Assert.IsNotNull(again, "one Undo step brings it back");
            Assert.AreEqual(0.1f, again.Plan.walls[0].thickness, 1e-5f);
            Object.DestroyImmediate(lamp);
        }

        [Test]
        public void TheSameBackup_RestoredTwice_LeavesOneBuilding()
        {
            var d = House(2020f);
            var id = d.Id;
            string path = HistoryOps.Backup(d.gameObject, "Mine", true);
            var a = HistoryOps.Restore(path, HistoryOps.TargetOf(path, d.name, d.gameObject.scene));
            var b = HistoryOps.Restore(path, HistoryOps.TargetOf(path, a.name, a.scene));
            Assert.IsTrue(a == null, "the first restored one replaced by the second");
            Assert.IsNotNull(Find(id));
            Assert.AreEqual(1, Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Count(x => x.Id == id));
            Object.DestroyImmediate(b);
        }

        [Test]
        public void TwoOfOneName_AndACopy_KeepTheirOwnBackups()
        {
            int keep = BuilderSettings.instance.backupsToKeep;
            BuilderSettings.instance.backupsToKeep = 2;
            var a = House(2040f);
            var b = House(2060f);
            try
            {
                for (int i = 0; i < 3; i++) Assert.IsTrue(HistoryOps.Record("Step " + i, new[] { a.gameObject, b.gameObject }, true));
                Assert.AreEqual(2, HistoryOps.BackupsOf(a.gameObject).Count);
                Assert.AreEqual(2, HistoryOps.BackupsOf(b.gameObject).Count, "not thrown away for the other");
                Assert.IsEmpty(HistoryOps.BackupsOf(a.gameObject).Intersect(HistoryOps.BackupsOf(b.gameObject)));

                // a copy (Ctrl+D, copy and paste) has the same building id: it gets one of its own, the first keeps its backups
                var mine = HistoryOps.BackupsOf(a.gameObject);
                var copy = Object.Instantiate(a.gameObject);
                copy.name = "Backup Test Copy";
                made.Add(copy);
                Assert.IsTrue(HistoryOps.Record("Step", new[] { copy }, true));
                Assert.AreNotEqual(a.Id, copy.GetComponent<BuildingData>().Id);
                CollectionAssert.AreEqual(mine, HistoryOps.BackupsOf(a.gameObject));
                Assert.AreEqual(1, HistoryOps.BackupsOf(copy).Count);

                // placed from a building preset: a building id of its own, no backups of another
                string was = PlanPresets.Folder;
                PlanPresets.Folder = "Assets/__BBBackupPreset";
                try
                {
                    var preset = PlanPresets.SaveBuilding(a, "Backup Test Preset");
                    var placed = PlanPresets.Place(preset, new Vector3(2200f, 0f, 0f));
                    made.Add(placed.gameObject);
                    Assert.AreNotEqual(a.Id, placed.Id);
                    Assert.AreEqual(0, HistoryOps.BackupsOf(placed.gameObject).Count);
                }
                finally { AssetDatabase.DeleteAsset(PlanPresets.Folder); PlanPresets.Folder = was; }

                // renamed: still its own
                a.name = "Backup Test Renamed";
                Assert.AreEqual(2, HistoryOps.BackupsOf(a.gameObject).Count);
            }
            finally { BuilderSettings.instance.backupsToKeep = keep; }
        }

        [Test]
        public void ABake_IsBackedUpFirst_AndNotStartedWhenTheBackupFails()
        {
            var d = House(2080f);
            const string folder = "Assets/__BBBackupBake";
            try
            {
                HistoryOps.FailForTests = go => true;
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                Assert.IsNull(PlanBake.Bake(d, folder, BakeMode.InPlace), "no bake in place without its backup");
                Assert.IsTrue(d.gameObject.activeSelf, "the building as it was");
                StringAssert.Contains("backed up", BuilderToolRouter.LastRefusal);
                HistoryOps.FailForTests = null;
                var scene = d.gameObject.scene;
                string name = d.name;
                Assert.AreEqual(0, HistoryOps.BackupsOf(d.gameObject).Count);
                var baked = PlanBake.Bake(d, folder, BakeMode.InPlace);
                Assert.IsNotNull(baked);
                made.Add(baked);
                Assert.IsTrue(HistoryOps.Of(scene, false).entries.Any(e => e.name == "Bake" && e.target == name));
            }
            finally { AssetDatabase.DeleteAsset(folder); }
        }

        [Test]
        public void AnOldSchemasBackup_IsUpgraded_ANewerOnesIsLeftAsItWas()
        {
            var d = House(2100f);
            d.Plan.schema = 1;
            string old = HistoryOps.Backup(d.gameObject, "Schema 1", true);
            d.Plan.schema = BuildingPlan.Current + 1;
            string newer = HistoryOps.Backup(d.gameObject, "Schema next", true);
            d.Plan.schema = BuildingPlan.Current;

            var r = HistoryOps.Restore(old, d.gameObject).GetComponent<BuildingData>();
            Assert.IsTrue(r.Usable, "read");
            Assert.AreEqual(BuildingPlan.Current, r.Plan.schema, "brought up to now");
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var n = HistoryOps.Restore(newer, r.gameObject).GetComponent<BuildingData>();
            Assert.IsFalse(n.Usable, "a newer plan is not read");
            Assert.AreEqual(BuildingPlan.Current + 1, n.Plan.schema, "and not changed");
        }
    }
}
