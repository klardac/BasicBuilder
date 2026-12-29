using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.4f (run by name): a scene of 3000 varied 3.0 houses saved and opened again: the time, the file's size, and the time
    /// until every house is built again (each drawn first as its box, built over the next frames).
    /// </summary>
    [Explicit]
    public class PlanSceneSaveM94f
    {
        const string Folder = "Assets/__BBSaveTest", Path3000 = Folder + "/houses_3000.unity";

        [UnityTest, Timeout(3600000)]
        public IEnumerator Save3000_AndOpenAgain()
        {
            var sb = new StringBuilder("# M9.4f: a scene of 3000 varied houses saved and opened again\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode.\n\n");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "__BBSaveTest");
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 3000; i++)
                {
                    var d = PlanHouse.Create(new Vector3(i % 55 * 25f, 0f, i / 55 * 25f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                    PlanMeshes.Build(d);
                }
                sb.Append($"- Made and built: {sw.Elapsed.TotalSeconds:0.0} s.\n");
                sw.Restart();
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, Path3000));
                sb.Append($"- Saved: {sw.Elapsed.TotalSeconds:0.00} s, {new FileInfo(Path3000).Length / 1048576.0:0.0} MB.\n");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GC.Collect();
                yield return null;

                sw.Restart();
                EditorSceneManager.OpenScene(Path3000, OpenSceneMode.Single);
                double opened = sw.Elapsed.TotalSeconds;
                int frames = 0;
                double firstFrame = -1;
                while (true)
                {
                    yield return null;
                    frames++;
                    if (firstFrame < 0) firstFrame = sw.Elapsed.TotalSeconds;
                    PlanMeshes.Update();
                    if (PlanMeshes.Waiting == 0 && frames > 2) break;
                    if (sw.Elapsed.TotalSeconds > 1800) Assert.Fail("not built after 30 min");
                }
                int built = 0;
                foreach (var d in PlanMeshes.Buildings) if (d != null && !PlanMeshes.ShowsProxy(d)) built++;
                sb.Append($"- Opened: {opened:0.00} s (OpenScene); first frame after it at {firstFrame:0.00} s; every house built at {sw.Elapsed.TotalSeconds:0.0} s, over {frames} frames ({built} built of {System.Linq.Enumerable.Count(PlanMeshes.Buildings)}).\n");
                sb.Append($"- Distinct meshes now: {PlanMeshes.SharedMeshes}.\n");
                Assert.AreEqual(3000, built);
            }
            finally
            {
                File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94f-save.md", sb.ToString());
                UnityEngine.Debug.Log(sb.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }
    }
}
