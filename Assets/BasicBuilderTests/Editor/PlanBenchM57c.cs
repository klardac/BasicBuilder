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
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M5.7c (run by name): the same 3000 houses with Standard (Simple boxes), Optimized (Simple, boxes merged) and None
    /// colliders: made in, colliders, scene file, save, open, memory, physics (queries, a step with falling bodies), MouseUp.
    /// </summary>
    [Explicit]
    public class PlanBenchM57c
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m57c-bench.md";
        static string Ms(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        static double P(List<double> l, float q) { var s = l.OrderBy(x => x).ToList(); return s[Mathf.Clamp(Mathf.CeilToInt(s.Count * q) - 1, 0, s.Count - 1)]; }
        static Vector3 At(int i) => new Vector3(i % 60 * 20f, 0f, i / 60 * 20f);

        static void Mode(BuildingPlan p, string mode)
        {
            p.colliders = mode == "None" ? PartCollider.None : PartCollider.Simple;
            p.mergeColliders = mode == "Optimized";
        }

        [Test, Timeout(14400000)]
        public void MeasureColliderModes()
        {
            int n = int.TryParse(System.Environment.GetEnvironmentVariable("BB_BENCH_HOUSES"), out int h) ? h : 3000;
            var sb = new StringBuilder("# M5.7c Collider modes\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode. {n} houses 11 x 9 m, 2 storeys (default theme), 20 m apart. Physics: 10000 rays down, 2000 capsule casts across, 300 falling spheres stepped 100 times (0.02 s).\n\n");
            sb.Append("| mode | made in (s) | colliders | boxes a house | scene file (MB) | save (s) | open + build (s) | memory after open (MB) | first sync (ms) | rays (ms) | capsules (ms) | step median (ms) | step P95 (ms) | MouseUp median (ms) | MouseUp P95 (ms) |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
            var mode0 = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                foreach (var mode in new[] { "Standard", "Optimized", "None" })
                {
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    System.GC.Collect();
                    var o = HouseOptions.Box(11f, 9f, 2);
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < n; i++)
                    {
                        var d = PlanHouse.Create(At(i), o);
                        Mode(d.Plan, mode);
                        PlanMeshes.Build(d);
                    }
                    double made = sw.Elapsed.TotalSeconds;
                    int colliders = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                    int boxes = Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                    string path = $"Assets/__BBBenchM57c_{mode}.unity";
                    sw.Restart();
                    EditorSceneManager.SaveScene(scene, path);
                    double save = sw.Elapsed.TotalSeconds;
                    double size = new FileInfo(path).Length / 1048576.0;
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    System.GC.Collect();
                    sw.Restart();
                    EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None)) PlanMeshes.Build(d);
                    double open = sw.Elapsed.TotalSeconds;
                    double ram = Profiler.GetTotalAllocatedMemoryLong() / 1048576.0;
                    sw.Restart();
                    Physics.SyncTransforms();
                    Physics.Simulate(0.02f);
                    double sync = sw.Elapsed.TotalMilliseconds;
                    // queries
                    var rnd = new System.Random(7);
                    float side = 60 * 20f, deep = (n + 59) / 60 * 20f;
                    sw.Restart();
                    int hits = 0;
                    for (int i = 0; i < 10000; i++)
                        if (Physics.Raycast(new Vector3((float)rnd.NextDouble() * side, 30f, (float)rnd.NextDouble() * deep), Vector3.down, out _, 40f)) hits++;
                    double rays = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    for (int i = 0; i < 2000; i++)
                    {
                        var from = new Vector3((float)rnd.NextDouble() * side, 0.5f, (float)rnd.NextDouble() * deep);
                        Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.3f, Vector3.right, out _, 15f);
                    }
                    double capsules = sw.Elapsed.TotalMilliseconds;
                    // bodies falling onto the houses
                    var bodies = new List<GameObject>();
                    for (int i = 0; i < 300; i++)
                    {
                        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        go.transform.position = new Vector3((float)rnd.NextDouble() * side, 12f + (float)rnd.NextDouble() * 5f, (float)rnd.NextDouble() * deep);
                        go.AddComponent<Rigidbody>();
                        bodies.Add(go);
                    }
                    Physics.SyncTransforms();
                    var steps = new List<double>();
                    for (int i = 0; i < 100; i++)
                    {
                        sw.Restart();
                        Physics.Simulate(0.02f);
                        steps.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    foreach (var go in bodies) Object.DestroyImmediate(go);
                    // MouseUp on one of them (a partition dragged by its side)
                    var ups = new List<double>();
                    var house = Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None).First();
                    int wi = house.Plan.walls.FindIndex(w => !w.closed && w.level == house.Plan.levels[0].id);
                    for (int drag = 0; drag < 120; drag++)
                    {
                        var pd = new PlanDrag(house, new PlanTarget { kind = DragKind.Edge, wall = wi, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = new Vector3(0f, 1f, 0f) });
                        float s = drag % 2 == 0 ? 1f : -1f;
                        for (int k = 1; k <= 10; k++) { pd.Move(new Vector2(0.03f * k * s, 0.03f * k * s), false); pd.Show(); }
                        sw.Restart();
                        pd.Commit();
                        if (drag >= 20) ups.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    sb.Append($"| {mode} | {Ms(made)} | {colliders} | {Ms(boxes / (double)n)} | {Ms(size)} | {Ms(save)} | {Ms(open)} | {Ms(ram)} | {Ms(sync)} | {Ms(rays)} ({hits} hits) | {Ms(capsules)} | {Ms(P(steps, 0.5f))} | {Ms(P(steps, 0.95f))} | {Ms(P(ups, 0.5f))} | {Ms(P(ups, 0.95f))} |\n");
                    File.WriteAllText(Out, sb.ToString());
                    Debug.Log("[M5.7c] " + mode + " done");
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    AssetDatabase.DeleteAsset(path);
                }
            }
            finally
            {
                Physics.simulationMode = mode0;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
