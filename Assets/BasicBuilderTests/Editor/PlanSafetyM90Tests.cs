using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>M9.0: data safety: Save As keeps two scenes' backups apart; a backup failing in a batch bake in place loses nothing.</summary>
    public class PlanSafetyM90Tests
    {
        readonly List<string> scenes = new List<string>();
        readonly List<GameObject> made = new List<GameObject>();
        const string Folder = "Assets/__BBM90";

        [TearDown]
        public void TearDown()
        {
            HistoryOps.FailForTests = null;
            foreach (var g in made) if (g) Object.DestroyImmediate(g);
            made.Clear();
            AssetDatabase.DeleteAsset(Folder);
            if (scenes.Count > 0)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                foreach (var s in scenes)
                {
                    AssetDatabase.DeleteAsset(HistoryOps.Root + "/" + Path.GetFileNameWithoutExtension(s));
                    AssetDatabase.DeleteAsset(s);
                }
                scenes.Clear();
            }
        }

        string NewPath(string tag)
        {
            var p = AssetDatabase.GenerateUniqueAssetPath($"Assets/BBM90{tag}_{System.Guid.NewGuid().ToString("N").Substring(0, 6)}.unity");
            scenes.Add(p);
            return p;
        }

        [Test]
        public void SaveAs_TheTwoScenesBackups_DoNotThrowEachOtherAway()
        {
            int keep = BuilderSettings.instance.backupsToKeep;
            BuilderSettings.instance.backupsToKeep = 2;
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var d = DirectEdit.CreateSample();
                string a = NewPath("A");
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, a));
                for (int i = 0; i < 3; i++) Assert.IsTrue(HistoryOps.Record("A" + i, new[] { d.gameObject }, true));
                var inA = HistoryOps.BackupsOf(d.gameObject);
                Assert.AreEqual(2, inA.Count, "two kept in A");

                // Save As: the open scene is B now, the same building in it
                string b = NewPath("B");
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, b));
                Assert.AreEqual(b, scene.path);
                for (int i = 0; i < 3; i++) Assert.IsTrue(HistoryOps.Record("B" + i, new[] { d.gameObject }, true));
                var inB = HistoryOps.BackupsOf(d.gameObject);
                Assert.AreEqual(2, inB.Count, "two kept in B");
                Assert.IsTrue(inB.All(x => x.StartsWith(HistoryOps.Root + "/" + Path.GetFileNameWithoutExtension(b) + "/")), "B's in B's folder");
                foreach (var x in inA) Assert.IsTrue(File.Exists(x), "A's backups kept: " + x);

                // A opened again: its own two, its building restorable from them
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var opened = EditorSceneManager.OpenScene(a, OpenSceneMode.Single);
                var back = opened.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                CollectionAssert.AreEqual(inA, HistoryOps.BackupsOf(back.gameObject));
                Assert.IsNotNull(HistoryOps.Restore(HistoryOps.Latest(back.gameObject), back.gameObject));
            }
            finally { BuilderSettings.instance.backupsToKeep = keep; }
        }

        [Test]
        public void ABackupFailing_InTheMiddleOfABatchBakeInPlace_BakesNoneAndLosesNothing()
        {
            var ds = new List<BuildingData>();
            for (int i = 0; i < 3; i++)
            {
                var d = DirectEdit.CreateSample();
                d.transform.position = new Vector3(11000f + 25f * i, 0f, 0f);
                d.name = "Batch " + i;
                made.Add(d.gameObject);
                ds.Add(d);
            }
            var plans = ds.Select(d => JsonUtility.ToJson(d.Plan)).ToList();
            HistoryOps.Of(ds[0].gameObject.scene, true);
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            HistoryOps.FailForTests = go => go == ds[1].gameObject;
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var baked = PlanBake.Bake(ds, BakeMode.InPlace, Folder);
            HistoryOps.FailForTests = null;
            Assert.AreEqual(0, baked.Count, "none baked: one could not be backed up");
            StringAssert.Contains("none was baked", BuilderToolRouter.LastRefusal);
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(ds[i] != null && ds[i].gameObject.activeSelf, "building " + i + " as it was");
                Assert.AreEqual(plans[i], JsonUtility.ToJson(ds[i].Plan));
                Assert.IsNotNull(ds[i].GetComponent<MeshFilter>().sharedMesh);
            }
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no object left");
            Assert.IsFalse(AssetDatabase.IsValidFolder(Folder) && AssetDatabase.FindAssets("", new[] { Folder }).Length > 0, "no asset left");
            // then it works for all three
            baked = PlanBake.Bake(ds, BakeMode.InPlace, Folder);
            made.AddRange(baked);
            Assert.AreEqual(3, baked.Count);
        }
    }

    /// <summary>M9.0 (run by name): where a baked mesh's time goes, lightmap UVs or the asset write, over 30 varied houses.</summary>
    [Explicit]
    public class PlanBakeCostSplit
    {
        [Test]
        public void LightmapUvs_Versus_AssetWrite()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            const string folder = "Assets/__BBBakeSplit";
            System.IO.Directory.CreateDirectory(folder);
            var meshes = new List<Mesh>();
            for (int i = 0; i < 30; i++)
            {
                var d = PlanHouse.Create(new Vector3(i * 25f, 0f, 0f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                PlanMeshes.Build(d);
                meshes.Add(d.GetComponent<MeshFilter>().sharedMesh);
            }
            var copies = meshes.Select(m => { var c = Object.Instantiate(m); c.hideFlags = HideFlags.None; return c; }).ToList();
            var w = Stopwatch.StartNew();
            foreach (var c in copies) Unwrapping.GenerateSecondaryUVSet(c);
            double uv = w.Elapsed.TotalMilliseconds;
            w.Restart();
            for (int i = 0; i < copies.Count; i++) AssetDatabase.CreateAsset(copies[i], $"{folder}/m{i}.asset");
            double write = w.Elapsed.TotalMilliseconds;
            w.Restart();
            AssetDatabase.SaveAssets();
            double save = w.Elapsed.TotalMilliseconds;
            int verts = meshes.Sum(m => m.vertexCount), tris = meshes.Sum(m => m.triangles.Length / 3);
            string line = $"30 varied houses ({verts / 30} vertices, {tris / 30} triangles a mesh on average): lightmap UVs {uv / 30:0} ms a mesh, CreateAsset {write / 30:0} ms, SaveAssets {save / 30:0} ms.";
            Debug.Log(line);
            File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m90-bake-split.md", "# M9.0 bake cost split\n\n" + line + "\n");
            AssetDatabase.DeleteAsset(folder);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }

    /// <summary>M9.0 bench (run by name): baking 100, 1000 and 3000 generated houses of different sizes and seeds.</summary>
    [Explicit]
    public class PlanBakeBenchVaried
    {
        [Test, Timeout(14400000)]
        public void Bake100_1000_3000VariedHouses()
        {
            var sb = new System.Text.StringBuilder("# M9.0 bake bench, varied houses\n\nGenerated houses: width 8-14 m, depth 7-11 m, 1-2 storeys, seed = index (70 sizes x 2 storeys, each its own seed).\n\n| Houses | Made (s) | Distinct meshes | Bake As Copy (s) | Mesh assets | Undo (s) | Bake In Place (s) |\n|---|---|---|---|---|---|---|\n");
            foreach (int n in new[] { 100, 1000, 3000 })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Undo.ClearAll();
                const string folder = "Assets/__BBBakeBenchVaried";
                var watch = Stopwatch.StartNew();
                var houses = new List<BuildingData>();
                int side = Mathf.CeilToInt(Mathf.Sqrt(n));
                for (int i = 0; i < n; i++)
                {
                    var o = HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i);
                    var d = PlanHouse.Create(new Vector3(i % side * 25f, 0f, i / side * 25f), o, "House " + i);
                    if (d != null) houses.Add(d);
                }
                foreach (var d in houses) PlanMeshes.Build(d);
                double built = watch.Elapsed.TotalSeconds;
                int distinct = houses.Select(d => d.GetComponent<MeshFilter>().sharedMesh).Distinct().Count();
                Undo.ClearAll();
                watch.Restart();
                var copies = PlanBake.Bake(houses, BakeMode.Copy, folder);
                double copy = watch.Elapsed.TotalSeconds;
                Assert.AreEqual(houses.Count, copies.Count);
                int assets = AssetDatabase.FindAssets("t:Mesh", new[] { folder }).Length;
                watch.Restart();
                Undo.PerformUndo();
                double undo = watch.Elapsed.TotalSeconds;
                AssetDatabase.DeleteAsset(folder);
                watch.Restart();
                UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; // 3000 varied: Unity's undo stack overflows (reported)
                var placed = PlanBake.Bake(houses, BakeMode.InPlace, folder);
                double inPlace = watch.Elapsed.TotalSeconds;
                Assert.AreEqual(houses.Count, placed.Count);
                sb.Append($"| {houses.Count} | {built:0.0} | {distinct} | {copy:0.0} | {assets} | {undo:0.0} | {inPlace:0.0} |\n");
                Debug.Log(sb.ToString());
                AssetDatabase.DeleteAsset(folder);
                AssetDatabase.DeleteAsset(HistoryOps.Root + "/Untitled");
                Undo.ClearAll();
            }
            sb.Append("\nIn Place includes its backups (one prefab per house). 2.43.1: 3000 houses baked in 197 s (default options).\n");
            File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m90-bake-bench.md", sb.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
