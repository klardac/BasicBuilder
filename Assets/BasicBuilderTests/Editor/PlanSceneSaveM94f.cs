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
                double firstFrame = -1, firstHouse = -1, last = sw.Elapsed.TotalMilliseconds;
                var frameMs = new System.Collections.Generic.List<double>();
                // M9.5: where the time goes while the houses are built, and when the first one (nearest the camera) can be edited
                PlanTiming.Ms.Clear();
                PlanMeshes.AheadWalls = 0;
                System.Threading.ThreadPool.GetMinThreads(out int minWorkers, out _);
                sb.Append($"- Worker threads: {System.Environment.ProcessorCount} processors, thread pool min {minWorkers}.\n");
                PlanTiming.On = true;
                BuildingData first = null;
                while (true)
                {
                    yield return null;
                    frames++;
                    double now = sw.Elapsed.TotalMilliseconds;
                    frameMs.Add(now - last); last = now;
                    if (firstFrame < 0) firstFrame = sw.Elapsed.TotalSeconds;
                    PlanMeshes.Update();
                    if (first == null) foreach (var d in PlanMeshes.Buildings) if (d != null && d.name == "House 0") { first = d; break; }
                    if (firstHouse < 0 && first != null && !PlanMeshes.ShowsProxy(first) && first.GetComponent<MeshFilter>().sharedMesh != null) firstHouse = sw.Elapsed.TotalSeconds;
                    if (PlanMeshes.Waiting == 0 && frames > 2) break;
                    if (sw.Elapsed.TotalSeconds > 1800) Assert.Fail("not built after 30 min");
                }
                PlanTiming.On = false;
                frameMs.Sort();
                sb.Append($"- The first house (nearest the camera) built at {firstHouse:0.00} s; frames while building: median {frameMs[frameMs.Count / 2]:0.0} ms, P95 {frameMs[(int)(frameMs.Count * 0.95)]:0.0} ms, max {frameMs[frameMs.Count - 1]:0.0} ms.\n");
                sb.Append($"- Walls meshed ahead: {PlanMeshes.AheadWalls}.\n");
                sb.Append("- Time in the build's steps (all houses): ");
                foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(PlanTiming.Ms, k => k.Value), 12)) sb.Append($"{kv.Key} {kv.Value / 1000.0:0.0} s, ");
                sb.Append("\n");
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
