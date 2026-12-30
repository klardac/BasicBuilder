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
                // M9.6: the slowest frames, each with its time in PlanMeshes.Update, the collections in it and its biggest steps
                var slow = new System.Collections.Generic.List<(double ms, double update, int gcs, int frame, string steps, double heap)>();
                long heapBefore = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                var stepsBefore = new System.Collections.Generic.Dictionary<string, double>();
                int gcBefore = GC.CollectionCount(0);
                // M9.5: where the time goes while the houses are built, and when the first one (nearest the camera) can be edited
                PlanTiming.Ms.Clear();
                PlanMeshes.AheadWalls = 0;
                System.Threading.ThreadPool.GetMinThreads(out int minWorkers, out _);
                sb.Append($"- Worker threads: {System.Environment.ProcessorCount} processors, thread pool min {minWorkers}.\n");
                PlanTiming.On = true;
                // M9.6: BB_BENCH_PROFILE=1: each frame over 150 ms looked up in the Profiler (main thread, the biggest samples)
                bool profile = Environment.GetEnvironmentVariable("BB_BENCH_PROFILE") == "1";
                var spikes = new System.Text.StringBuilder();
                if (profile) { UnityEditorInternal.ProfilerDriver.ClearAllFrames(); UnityEditorInternal.ProfilerDriver.profileEditor = true; UnityEditorInternal.ProfilerDriver.enabled = true; }
                BuildingData first = null;
                double lastUpdate = 0;
                while (true)
                {
                    yield return null;
                    frames++;
                    double now = sw.Elapsed.TotalMilliseconds;
                    double frame = now - last;
                    frameMs.Add(frame); last = now;
                    if (firstFrame < 0) firstFrame = sw.Elapsed.TotalSeconds;
                    var steps = new System.Text.StringBuilder();
                    foreach (var kv in System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(PlanTiming.Ms, k => k.Value - (stepsBefore.TryGetValue(k.Key, out var b) ? b : 0)), 3))
                        steps.Append($"{kv.Key} {kv.Value - (stepsBefore.TryGetValue(kv.Key, out var b2) ? b2 : 0):0} ms, ");
                    int gcs = GC.CollectionCount(0) - gcBefore;
                    if (profile && frame > 150) spikes.Append($"  - frame {frames} ({frame:0} ms): {Spike()}\n");
                    long heapNow = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                    slow.Add((frame, lastUpdate, gcs, frames, steps.ToString(), (heapNow - heapBefore) / 1048576.0));
                    heapBefore = heapNow;
                    slow.Sort((x, y) => y.ms.CompareTo(x.ms));
                    if (slow.Count > 5) slow.RemoveAt(5);
                    stepsBefore = new System.Collections.Generic.Dictionary<string, double>(PlanTiming.Ms);
                    gcBefore = GC.CollectionCount(0);
                    var u = Stopwatch.StartNew();
                    PlanMeshes.Update();
                    lastUpdate = u.Elapsed.TotalMilliseconds;
                    if (first == null) foreach (var d in PlanMeshes.Buildings) if (d != null && d.name == "House 0") { first = d; break; }
                    if (firstHouse < 0 && first != null && !PlanMeshes.ShowsProxy(first) && first.GetComponent<MeshFilter>().sharedMesh != null) firstHouse = sw.Elapsed.TotalSeconds;
                    if (PlanMeshes.Waiting == 0 && frames > 2) break;
                    if (sw.Elapsed.TotalSeconds > 1800) Assert.Fail("not built after 30 min");
                }
                PlanTiming.On = false;
                if (profile) UnityEditorInternal.ProfilerDriver.enabled = false;
                // M9.6: as many frames again with nothing to build (do the long frames come from the building?)
                var idle = new System.Collections.Generic.List<double>();
                last = sw.Elapsed.TotalMilliseconds;
                for (int i = 0; i < 600; i++)
                {
                    yield return null;
                    double now = sw.Elapsed.TotalMilliseconds;
                    idle.Add(now - last); last = now;
                }
                idle.Sort();
                var gcTime = Stopwatch.StartNew();
                GC.Collect();
                double collect = gcTime.Elapsed.TotalMilliseconds;
                frameMs.Sort();
                sb.Append($"- The first house (nearest the camera) built at {firstHouse:0.00} s; frames while building: median {frameMs[frameMs.Count / 2]:0.0} ms, P95 {frameMs[(int)(frameMs.Count * 0.95)]:0.0} ms, max {frameMs[frameMs.Count - 1]:0.0} ms.\n");
                sb.Append($"- Walls meshed ahead: {PlanMeshes.AheadWalls}.\n");
                sb.Append($"- Then 600 frames with nothing to build: median {idle[idle.Count / 2]:0.0} ms, P95 {idle[(int)(idle.Count * 0.95)]:0.0} ms, max {idle[idle.Count - 1]:0.0} ms, {idle.FindAll(x => x > 150).Count} over 150 ms (while building: {frameMs.FindAll(x => x > 150).Count} of {frameMs.Count}).\n");
                sb.Append("- The slowest frames (the frame's time; PlanMeshes.Update's in the frame before it ends; GC collections; steps):\n");
                foreach (var f in slow) sb.Append($"  - frame {f.frame}: {f.ms:0.0} ms, Update {f.update:0.0} ms, {f.gcs} GC, managed heap used {f.heap:+0;-0} MB, {f.steps}\n");
                sb.Append($"- One GC.Collect() with every house built: {collect:0} ms.\n");
                sb.Append($"- {Held()}\n");
                sb.Append($"- Managed heap at the end: {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576.0:0} MB used of {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() / 1048576.0:0} MB.\n");
                if (profile) sb.Append("- Frames over 150 ms in the Profiler (Profiler on; main thread; the biggest samples, level by level):\n").Append(spikes);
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

        // the slowest of the Profiler's last frames: its biggest samples, level by level (the three biggest at each)
        static string Spike()
        {
            int best = -1; float ms = 0;
            for (int f = UnityEditorInternal.ProfilerDriver.lastFrameIndex; f >= System.Math.Max(UnityEditorInternal.ProfilerDriver.firstFrameIndex, UnityEditorInternal.ProfilerDriver.lastFrameIndex - 2); f--)
                using (var v = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(f, 0, UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime, false))
                    if (v.valid && v.frameTimeMs > ms) { ms = v.frameTimeMs; best = f; }
            if (best < 0) return "not recorded";
            int total = UnityEditor.Profiling.HierarchyFrameDataView.columnTotalTime;
            using var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(best, 0, UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, total, false);
            var sb = new System.Text.StringBuilder($"profiler frame {ms:0} ms");
            int id = view.GetRootItemID();
            var kids = new System.Collections.Generic.List<int>();
            for (int depth = 0; depth < 10; depth++)
            {
                view.GetItemChildren(id, kids);
                if (kids.Count == 0) break;
                kids.Sort((a, b) => view.GetItemColumnDataAsFloat(b, total).CompareTo(view.GetItemColumnDataAsFloat(a, total)));
                sb.Append(" > ");
                for (int i = 0; i < System.Math.Min(3, kids.Count); i++) sb.Append($"{view.GetItemName(kids[i])} {view.GetItemColumnDataAsFloat(kids[i], total):0}{(i < 2 ? "; " : "")}");
                id = kids[0];
                if (view.GetItemColumnDataAsFloat(id, total) < ms * 0.25f) break;
            }
            return sb.ToString();
        }

        // M9.6: what PlanMeshes keeps for every building's parts (read by reflection): distinct MeshBuilders, their
        // vertices and their kept primitives (an int[] each, for picking)
        static string Held()
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
            var live = (System.Collections.IDictionary)typeof(PlanMeshes).GetField("live", flags).GetValue(null);
            var seen = new System.Collections.Generic.HashSet<object>();
            long vertices = 0, primitives = 0, pieces = 0;
            foreach (var l in live.Values)
            {
                var order = (System.Collections.IList)l.GetType().GetField("order", flags).GetValue(l);
                foreach (var piece in order)
                {
                    pieces++;
                    var mb = piece.GetType().GetField("mb", flags).GetValue(piece);
                    if (mb == null || !seen.Add(mb)) continue;
                    vertices += ((System.Collections.IList)mb.GetType().GetField("positions", flags).GetValue(mb)).Count;
                    primitives += ((System.Collections.IList)mb.GetType().GetField("primitives", flags).GetValue(mb)).Count;
                }
            }
            double mb2 = (vertices * 32.0 + primitives * (16 + 40)) / 1048576.0; // position + normal + uv; a tuple and its int[]
            return $"Kept for the parts: {pieces:N0} pieces, {seen.Count:N0} distinct MeshBuilders, {vertices:N0} vertices, {primitives:N0} primitives (an int[] each): about {mb2:0} MB.";
        }
    }
}
