using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>M8.5: acceptance of Backup / Restore / Bake / Export on 3.0 buildings (Bake, Undo, Redo, Undo is in PlanBakeTests).</summary>
    public class PlanAcceptanceTests
    {
        const string Folder = "Assets/__BBAcceptance";
        readonly List<GameObject> made = new List<GameObject>();
        string scenePath;

        [SetUp] public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            HistoryOps.FailForTests = null;
            foreach (var g in made) if (g) Object.DestroyImmediate(g);
            made.Clear();
            Undo.ClearAll();
            AssetDatabase.DeleteAsset(Folder);
            if (scenePath != null)
            {
                AssetDatabase.DeleteAsset(HistoryOps.Root + "/" + Path.GetFileNameWithoutExtension(scenePath));
                AssetDatabase.DeleteAsset(scenePath);
                scenePath = null;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        static BuildingData House(Vector3 at)
        {
            var d = DirectEdit.CreateSample();
            d.transform.position = at;
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1.2f, up = 1f };
            PlanOpeningPlace.Place(h, OpeningKind.Door, 1.2f, 0.9f, 2.1f, 0f, o =>
            {
                o.fill = OpeningFill.Generated;
                o.model = PlanOpeningModel.For(OpeningKind.Door);
                o.model.doorMode = DoorMode.Interactive;
                return o;
            });
            PlanMeshes.Build(d);
            return d;
        }

        [Test]
        public void BackupRestore_ThenSaveCloseOpen_TheBuildingIsTheBackedUpOne()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scenePath = AssetDatabase.GenerateUniqueAssetPath("Assets/BBAccept_" + System.Guid.NewGuid().ToString("N").Substring(0, 8) + ".unity");
            var d = House(Vector3.zero);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, scenePath));
            string kept = JsonUtility.ToJson(d.Plan);
            Assert.IsTrue(HistoryOps.Record("Before", new[] { d.gameObject }, true));
            Assert.IsTrue(PlanFields.Commit(d, "Thicker", q => q.walls[0].thickness = 0.4f));
            var back = HistoryOps.Restore(HistoryOps.Latest(d.gameObject), d.gameObject);
            Assert.IsNotNull(back);
            var restored = back.GetComponent<BuildingData>();
            Assert.AreEqual(0.2f, restored.Plan.walls[0].thickness, 1e-5f);
            Assert.IsTrue(EditorSceneManager.SaveScene(back.scene, scenePath));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var open = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
            Assert.AreEqual(kept, JsonUtility.ToJson(open.Plan), "the backed up plan, saved and opened");
            PlanMeshes.Build(open);
            Assert.IsNotNull(open.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsNotNull(open.transform.Find(PlanDoors.Holder), "its Interactive door");
            Assert.GreaterOrEqual(HistoryOps.BackupsOf(open.gameObject).Count, 1, "its backups found again");
        }

        [Test]
        public void ABakedBuildingsInteractiveDoor_StillOpens()
        {
            var d = House(new Vector3(10000f, 0f, 0f));
            made.Add(d.gameObject);
            var baked = PlanBake.Bake(d, Folder);
            made.Add(baked);
            var door = baked.GetComponentInChildren<BuilderDoor>(true);
            Assert.IsNotNull(door);
            typeof(BuilderDoor).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(door, null);
            var turn = door.transform.localRotation;
            door.SetOpen(true);
            float t = 0f;
            for (int k = 0; k < 10; k++) door.Step(0.2f, t += 0.2f);
            Assert.IsTrue(door.IsOpen);
            Assert.Greater(Quaternion.Angle(turn, door.transform.localRotation), 45f, "it turned");
            Assert.IsNull(baked.GetComponentInChildren<BuildingData>(true), "with no building in it");
        }

        [Test]
        public void AFailedBakeOrExport_LeavesNothingBehind_AndLosesNothing()
        {
            var d = House(new Vector3(10040f, 0f, 0f));
            made.Add(d.gameObject);
            string plan = JsonUtility.ToJson(d.Plan);
            HistoryOps.Of(d.gameObject.scene, true); // the scene's history (where backups are listed) is not left over
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            HistoryOps.FailForTests = go => true;
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsNull(PlanBake.Bake(d, Folder, BakeMode.InPlace));
            HistoryOps.FailForTests = null;
            Assert.IsTrue(d != null && d.gameObject.activeSelf);
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no object left");
            Assert.IsFalse(AssetDatabase.IsValidFolder(Folder) && AssetDatabase.FindAssets("", new[] { Folder }).Length > 0, "no asset left");
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan));
            // an export to where it cannot write: an error, the scene as it was
            Assert.Catch(() => ExportOps.WriteObj(Path.Combine(Path.GetTempPath(), "no such folder " + System.Guid.NewGuid().ToString("N"), "x.obj"), new[] { d.gameObject }));
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan));
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            Assert.IsNotNull(d.GetComponent<MeshFilter>().sharedMesh);
        }
    }

    /// <summary>M8.5 bench (run by name): baking 100, 1000 and 3000 3.0 houses (2.43.1: 3000 houses in 197 s).</summary>
    [Explicit]
    public class PlanBakeBench
    {
        [Test]
        public void Bake100_1000_3000Houses()
        {
            var sb = new System.Text.StringBuilder("# M8.5 bake bench\n\n| Houses | Made (s) | Bake As Copy (s) | Undo (s) | Bake In Place (s) | Mesh assets |\n|---|---|---|---|---|---|\n");
            foreach (int n in new[] { 100, 1000, 3000 })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Undo.ClearAll();
                const string folder = "Assets/__BBBakeBench";
                var watch = Stopwatch.StartNew();
                var houses = new List<BuildingData>();
                int side = Mathf.CeilToInt(Mathf.Sqrt(n));
                for (int i = 0; i < n; i++)
                {
                    var d = DirectEdit.CreateSample();
                    d.transform.position = new Vector3(i % side * 20f, 0f, i / side * 20f);
                    houses.Add(d);
                }
                foreach (var d in houses) PlanMeshes.Build(d);
                double built = watch.Elapsed.TotalSeconds;
                watch.Restart();
                var copies = PlanBake.Bake(houses, BakeMode.Copy, folder);
                double copy = watch.Elapsed.TotalSeconds;
                Assert.AreEqual(n, copies.Count);
                int assets = AssetDatabase.FindAssets("t:Mesh", new[] { folder }).Length;
                watch.Restart();
                Undo.PerformUndo();
                double undo = watch.Elapsed.TotalSeconds;
                AssetDatabase.DeleteAsset(folder);
                watch.Restart();
                var placed = PlanBake.Bake(houses, BakeMode.InPlace, folder);
                double inPlace = watch.Elapsed.TotalSeconds;
                Assert.AreEqual(n, placed.Count);
                sb.Append($"| {n} | {built:0.0} | {copy:0.0} | {undo:0.0} | {inPlace:0.0} | {assets} |\n");
                Debug.Log(sb.ToString());
                AssetDatabase.DeleteAsset(folder);
                AssetDatabase.DeleteAsset(HistoryOps.Root + "/Untitled");
                Undo.ClearAll();
            }
            sb.Append("\nIn Place includes its backups (one prefab per house). 2.43.1: 3000 houses baked in 197 s (default options).\n");
            File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m85-bake-bench.md", sb.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
