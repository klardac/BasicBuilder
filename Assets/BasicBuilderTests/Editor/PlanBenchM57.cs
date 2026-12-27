using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>M5.7a (run by name): a partition of a generated 14 x 10 m, 2-storey house dragged 200 times warm; MouseUp by step.</summary>
    [Explicit]
    public class PlanBenchM57
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m57-bench.md";
        static string Ms(double v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        static double P(List<double> l, float q) { var s = l.OrderBy(x => x).ToList(); return s[Mathf.Clamp(Mathf.CeilToInt(s.Count * q) - 1, 0, s.Count - 1)]; }

        [Test, Timeout(3600000)]
        public void MeasureMouseUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder("# M5.7a MouseUp, by step\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode. A generated 14 x 10 m house, 2 storeys, Simple colliders; a ground-floor partition dragged by its side, 30 moves a drag, 200 warm drags.\n\n");
            foreach (var colliders in new[] { PartCollider.Simple, PartCollider.None })
            {
                var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(14f, 10f, 2));
                d.Plan.colliders = colliders;
                PlanMeshes.Build(d);
                int wi = d.Plan.walls.FindIndex(w => !w.closed && w.level == d.Plan.levels[0].id);
                var ups = new List<double>();
                var moves = new List<double>();
                var steps = new Dictionary<string, List<double>>();
                var gcs = new List<int>();
                var bytes = new List<long>();
                var sw = new Stopwatch();
                for (int drag = 0; drag < 220; drag++)
                {
                    var pd = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = wi, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = new Vector3(0f, 1f, 0f) });
                    float sign = drag % 2 == 0 ? 1f : -1f;
                    for (int k = 1; k <= 30; k++)
                    {
                        sw.Restart();
                        pd.Move(new Vector2(0.01f * k * sign, 0.01f * k * sign), false);
                        pd.Show();
                        sw.Stop();
                        if (drag >= 20) moves.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    PlanTiming.Ms.Clear();
                    PlanTiming.On = true;
                    int gc0 = System.GC.CollectionCount(0);
                    long b0 = System.GC.GetAllocatedBytesForCurrentThread();
                    sw.Restart();
                    pd.Commit();
                    sw.Stop();
                    PlanTiming.On = false;
                    if (drag < 20) continue;
                    ups.Add(sw.Elapsed.TotalMilliseconds);
                    gcs.Add(System.GC.CollectionCount(0) - gc0);
                    bytes.Add(System.GC.GetAllocatedBytesForCurrentThread() - b0);
                    foreach (var kv in PlanTiming.Ms) { if (!steps.TryGetValue(kv.Key, out var l)) steps[kv.Key] = l = new List<double>(); l.Add(kv.Value); }
                }
                sb.Append($"## Colliders: {colliders}\n\nEach move P95 {Ms(P(moves, 0.95f))} ms. MouseUp: median {Ms(P(ups, 0.5f))}, P95 {Ms(P(ups, 0.95f))}, P99 {Ms(P(ups, 0.99f))}, max {Ms(ups.Max())} ms over {ups.Count}. GC collections during MouseUp: {gcs.Sum()} (in {gcs.Count(g => g > 0)} of them); allocated per MouseUp median {P(bytes.Select(x => (double)x).ToList(), 0.5f) / 1024.0:0} KB.\n\n");
                // the slowest MouseUps: did a collection fall in them
                var slow = Enumerable.Range(0, ups.Count).OrderByDescending(i => ups[i]).Take(10).ToList();
                sb.Append("Slowest 10 MouseUps (ms, GC): " + string.Join(", ", slow.Select(i => $"{Ms(ups[i])} ({gcs[i]})")) + "\n\n");
                sb.Append("| step | median (ms) | P95 (ms) | max (ms) |\n|---|---|---|---|\n");
                foreach (var kv in steps.OrderByDescending(x => P(x.Value, 0.95f)))
                {
                    var l = kv.Value;
                    while (l.Count < ups.Count) l.Add(0);
                    sb.Append($"| {kv.Key} | {Ms(P(l, 0.5f))} | {Ms(P(l, 0.95f))} | {Ms(l.Max())} |\n");
                }
                sb.Append('\n');
                Object.DestroyImmediate(d.gameObject);
            }
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
