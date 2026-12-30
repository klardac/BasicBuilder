using System.Diagnostics;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.5 (run by name): Bake To New Scene with 3000 varied houses, each collider mode's time and size.</summary>
    [Explicit]
    public class PlanBakeNewSceneM95
    {
        const string Folder = "Assets/__BBNewSceneBench";

        [Test, Timeout(7200000)]
        public void BakeToNewScene_3000VariedHouses()
        {
            var sb = new System.Text.StringBuilder("# M9.5: Bake To New Scene, 3000 varied houses\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode. As Copy meshes saved in {Folder}.\n\n");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "__BBNewSceneBench");
            var was = PlanBake.Override;
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                for (int i = 0; i < 3000; i++)
                {
                    var d = PlanHouse.Create(new Vector3(i % 55 * 25f, 0f, i / 55 * 25f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                    PlanMeshes.Build(d);
                }
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, Folder + "/Town.unity"));
                Undo.ClearAll();
                foreach (var mode in new[] { BakeColliders.Preserve, BakeColliders.StaticMesh })
                {
                    PlanBake.Override = new BakeOptions { uv2 = BakeUv2.Disabled, colliders = mode };
                    string path = $"{Folder}/Town {mode}.unity";
                    var sw = Stopwatch.StartNew();
                    int n = PlanBake.BakeToNewScene(scene, path, Folder + "/" + mode);
                    double s = sw.Elapsed.TotalSeconds;
                    long size = new FileInfo(path).Length;
                    sb.Append($"- {mode}: {n} baked in {s:0.0} s; the new scene {size / 1048576.0:0.0} MB.\n");
                    Assert.AreEqual(3000, n);
                }
                sb.Append($"- The open scene: still {Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None).Length} buildings.\n");
            }
            finally
            {
                PlanBake.Override = was;
                File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m95-newscene.md", sb.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }
    }
}
