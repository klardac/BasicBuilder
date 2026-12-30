using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.8 item 1 (run by name): where the managed heap of 3000 varied, built houses is. The editor's own static collections
    /// counted, then what is held let go step by step, the heap after a full GC each time.
    /// </summary>
    [Explicit]
    public class PlanHeapBench
    {
        const BindingFlags All = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;

        static double GcMs()
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            double best = double.MaxValue;
            for (int i = 0; i < 3; i++) { w.Restart(); GC.Collect(); best = Math.Min(best, w.Elapsed.TotalMilliseconds); }
            return best;
        }

        static double Used() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return Profiler.GetMonoUsedSizeLong() / 1048576.0; }

        [Test, Timeout(3600000)]
        public void ThreeThousandHouses_WhereTheHeapIs()
        {
            var sb = new System.Text.StringBuilder("# M9.8: the managed heap of 3000 varied, built houses\n\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Undo.ClearAll();
            double baseline = Used();
            sb.Append($"- Empty scene: {baseline:0} MB used, a full GC {GcMs():0} ms.\n");
            var timing = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 3000; i++)
            {
                var d = PlanHouse.Create(new Vector3(i % 55 * 25f, 0f, i / 55 * 25f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                PlanMeshes.Build(d);
            }
            double built = Used();
            sb.Append($"- 3000 houses built: {built:0} MB (+{built - baseline:0}).\n");
            // M9.8: Unity's own Asset GC (every 256 MB the heap grows, ~200 ms) marks every loaded object: which they are
            var all = Resources.FindObjectsOfTypeAll<UnityEngine.Object>();
            sb.Append($"- Loaded objects: {all.Length:N0}; by type: {string.Join(", ", all.GroupBy(o => o.GetType().Name).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key} {g.Count():N0}"))}.\n");
            double collect = 0;
            for (int i = 0; i < 3; i++) { timing.Restart(); GC.Collect(); collect = Math.Max(collect, timing.Elapsed.TotalMilliseconds); }
            sb.Append($"- A full GC now: {collect:0} ms (incremental GC: {UnityEngine.Scripting.GarbageCollector.isIncremental}).\n");
            // M9.8: pieces kept for the last HeldCap buildings only
            timing.Restart();
            PlanMeshes.LetGo();
            sb.Append($"- Pieces let go down to {PlanMeshes.Held} of 3000 buildings ({timing.Elapsed.TotalMilliseconds:0.0} ms): {Used():0} MB used, a full GC {GcMs():0} ms.\n");
            var some = UnityEngine.Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None);
            int remade = PlanMeshes.PiecesRemade;
            timing.Restart();
            var lod = new Mesh();
            for (int i = 0; i < 100; i++) PlanMeshes.LodMesh(some[i * 7 % some.Length], 2, lod);
            UnityEngine.Object.DestroyImmediate(lod);
            sb.Append($"- LOD2 of 100 buildings let go: {timing.Elapsed.TotalMilliseconds / 100:0.00} ms each, {PlanMeshes.PiecesRemade - remade} made again.\n");
            remade = PlanMeshes.PiecesRemade;
            timing.Restart();
            for (int i = 0; i < 100; i++) { var b = some[(i * 13 + 5) % some.Length]; PlanMeshes.TryPicking(b, out _); }
            sb.Append($"- Picking data of 100 buildings: {timing.Elapsed.TotalMilliseconds / 100:0.00} ms each ({PlanMeshes.PiecesRemade - remade} pieces made again).\n");
            PlanMeshes.HeldCap = int.MaxValue;
            foreach (var b in some) PlanMeshes.ColliderMesh(b); // all held again, as before M9.8, for the steps below
            PlanMeshes.HeldCap = 500;
            sb.Append($"- Held again: {PlanMeshes.Held}, {Used():0} MB.\n");
            // what building a house leaves behind
            var probe = some.Take(200).ToArray();
            foreach (var b in probe) { b.Changed(); }
            PlanMeshes.HeldCap = 0; PlanMeshes.LetGo(); PlanMeshes.HeldCap = 500;
            ((IDictionary)typeof(PlanMeshes).GetField("geometry", All).GetValue(null)).Clear();
            Used();
            // in batches of 20 (a batch the GC ran in, the heap shrinking, is left out): the heap's growth is what it allocated
            var grew = new List<double>();
            for (int k = 0; k < 10; k++)
            {
                long before = Profiler.GetMonoUsedSizeLong();
                for (int i = 0; i < 20; i++) PlanMeshes.Build(probe[k * 20 + i]);
                long g = Profiler.GetMonoUsedSizeLong() - before;
                if (g > 0) grew.Add(g / 20.0 / 1024);
            }
            grew.Sort();
            // the same once more, step by step
            foreach (var b in probe) b.Changed();
            PlanMeshes.HeldCap = 0; PlanMeshes.LetGo(); PlanMeshes.HeldCap = 500;
            ((IDictionary)typeof(PlanMeshes).GetField("geometry", All).GetValue(null)).Clear();
            Used();
            PlanTiming.Ms.Clear(); PlanTiming.Allocated.Clear();
            PlanTiming.On = PlanTiming.Bytes = true;
            foreach (var b in probe) PlanMeshes.Build(b);
            PlanTiming.On = PlanTiming.Bytes = false;
            var steps = string.Join(", ", PlanTiming.Allocated.OrderByDescending(kv => kv.Value).Take(14).Select(kv => $"{kv.Key} {kv.Value / 200.0 / 1024:0}"));

            sb.Append($"- 200 houses built again with nothing kept (as when a scene opens), in batches of 20: the heap grew {(grew.Count > 0 ? grew[grew.Count / 2] : -1):0} KB a house (median of {grew.Count} batches without a GC); a full GC after: {GcMs():0} ms.\n- By step (KB a house, a step's own and its inner steps'): {steps}.\n\n## Static collections of Basic Builder's editor (the 25 largest by count)\n\n| field | count |\n|---|---:|\n");
            var census = new List<(string, int)>();
            foreach (var t in typeof(PlanMeshes).Assembly.GetTypes())
                foreach (var f in t.GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static))
                {
                    if (f.IsLiteral || t.ContainsGenericParameters) continue;
                    object v;
                    try { v = f.GetValue(null); } catch { continue; }
                    if (v is ICollection c) census.Add(($"{t.Name}.{f.Name}", c.Count));
                }
            foreach (var (n, c) in census.OrderByDescending(x => x.Item2).Take(25)) sb.Append($"| {n} | {c:N0} |\n");

            sb.Append("\n## Let go step by step (the heap after a full GC)\n\n| step | MB used | freed MB | full GC ms |\n|---|---:|---:|---:|\n");
            double last = built;
            void Step(string what, Action act)
            {
                act();
                double now = Used();
                sb.Append($"| {what} | {now:0} | {last - now:0} | {GcMs():0} |\n");
                last = now;
            }
            var live = (IDictionary)typeof(PlanMeshes).GetField("live", All).GetValue(null);
            Step("every building's pieces (order, parts, dragged, dynamic)", () =>
            {
                foreach (var l in live.Values)
                    foreach (var name in new[] { "order", "parts", "dragged", "dynamic" })
                        (l.GetType().GetField(name, All)?.GetValue(l) as IList)?.Clear();
                foreach (var l in live.Values)
                {
                    (l.GetType().GetField("parts", All)?.GetValue(l) as IDictionary)?.Clear();
                    (l.GetType().GetField("dragged", All)?.GetValue(l) as IDictionary)?.Clear();
                }
            });
            Step("every building's resolved plan copy", () => { foreach (var l in live.Values) l.GetType().GetField("resolved", All)?.SetValue(l, null); });
            // PlanMeshes' other static collections, one at a time
            foreach (var f in typeof(PlanMeshes).GetFields(BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (f.Name == "live" || f.IsLiteral) continue;
                var v = f.GetValue(null);
                var clear = v?.GetType().GetMethod("Clear", Type.EmptyTypes);
                if (clear == null || !(v is IEnumerable)) continue;
                int n = v is ICollection c ? c.Count : -1;
                Step($"PlanMeshes.{f.Name} ({n:N0})", () => clear.Invoke(v, null));
            }
            Step("every other static collection of Basic Builder's editor", () =>
            {
                foreach (var t in typeof(PlanMeshes).Assembly.GetTypes())
                {
                    if (t == typeof(PlanMeshes) || t.ContainsGenericParameters) continue;
                    foreach (var f in t.GetFields(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static))
                    {
                        if (f.IsLiteral) continue;
                        object v; try { v = f.GetValue(null); } catch { continue; }
                        if (v is IDictionary dd && dd.Count > 100) dd.Clear();
                        else if (v is IList ll && ll.Count > 100 && !ll.IsFixedSize && !ll.IsReadOnly) ll.Clear();
                    }
                }
            });
            Step("the scene (the buildings, their plans, Unity's objects)", () => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single));
            Step("Undo history", () => Undo.ClearAll());
            Step("Resources.UnloadUnusedAssets", () => EditorUtility.UnloadUnusedAssetsImmediate());
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m98-heap.md", sb.ToString());
            // the editor's statics were cleared by force: a domain reload puts them back before anything else runs
            EditorUtility.RequestScriptReload();
        }
    }
}
