using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.7e (run by name): 3000 varied houses, 20 pieces of furniture each (60,000), against the same houses without: build,
    /// save and open, scene size, memory, the editor objects made, LOD triangles, a furniture drag's P95, Undo steps, the
    /// meshes shared.
    /// </summary>
    [Explicit]
    public class PlanFurnitureBench
    {
        const string Folder = "Assets/__BBFurnitureBench";

        /// <summary><paramref name="count"/> pieces in the house's rooms, round them in turn: the six models, a grid in each room.</summary>
        internal static void Furnish(BuildingData d, int count, int seed)
        {
            var p = d.Plan;
            if (p.rooms.Count == 0) return;
            var outlines = p.rooms.Select(r => PlanGeometry.RoomOutline(p, r).Select(q => q.position).ToList()).ToList();
            var types = (FurnitureType[])System.Enum.GetValues(typeof(FurnitureType));
            var placed = new int[p.rooms.Count];
            for (int k = 0; k < count; k++)
            {
                int r = k % p.rooms.Count;
                var o = outlines[r];
                if (o.Count < 3) continue;
                Vector2 lo = o[0], hi = o[0];
                foreach (var q in o) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                int n = placed[r]++;
                var at = new Vector2(Mathf.Lerp(lo.x, hi.x, 0.25f + 0.5f * (n % 3) / 2f), Mathf.Lerp(lo.y, hi.y, 0.25f + 0.5f * (n / 3 % 3) / 2f));
                var t = types[(k + seed) % types.Length];
                var id = BuildingPlanOps.AddFurniture(p, p.rooms[r].level, at, new PlanFurnitureModel { type = t, size = FurnitureMesher.DefaultSize(t), seed = (seed + k) % 4, style = k % FurnitureMesher.Styles });
                var f = BuildingPlanOps.Furniture(p, id);
                f.room = p.rooms[r].id;
                f.rotation = k % 4 * 90f;
            }
            d.SetPlan(p);
        }

        [Test, Timeout(7200000)]
        public void SixtyThousand_AgainstNone()
        {
            var sb = new System.Text.StringBuilder("# M9.7e: 3000 varied houses, 20 pieces of furniture each (60,000), against none\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode.\n\n| | no furniture | 60,000 pieces |\n|---|---:|---:|\n");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "__BBFurnitureBench");
            var rows = new List<(string what, string none, string some)>();
            var results = new Dictionary<int, Dictionary<string, string>>();
            try
            {
                foreach (int per in new[] { 0, 20 })
                {
                    var v = results[per] = new Dictionary<string, string>();
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    Undo.ClearAll();
                    System.GC.Collect();
                    long heap0 = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                    int objects0 = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                    var sw = Stopwatch.StartNew();
                    var list = new List<BuildingData>();
                    for (int i = 0; i < 3000; i++)
                    {
                        var d = PlanHouse.Create(new Vector3(i % 55 * 25f, 0f, i / 55 * 25f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                        if (per > 0) Furnish(d, per, i);
                        PlanMeshes.Build(d);
                        list.Add(d);
                    }
                    v["made and built (s)"] = sw.Elapsed.TotalSeconds.ToString("0.0");
                    v["pieces of furniture"] = list.Sum(d => d.Plan.furniture.Count).ToString("N0");
                    v["editor objects (Transforms) made"] = (Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length - objects0).ToString("N0");
                    // every building's furniture as the drawer keeps it: the distinct meshes, their triangles
                    var meshes = new HashSet<Mesh>();
                    long items = 0;
                    foreach (var d in list) foreach (var it in PlanFurnitureDraw.Items(d)) { items++; if (it.mesh != null) meshes.Add(it.mesh); }
                    v["distinct furniture meshes"] = meshes.Count.ToString("N0");
                    v["furniture triangles (distinct meshes)"] = meshes.Sum(m => (long)m.triangles.Length / 3).ToString("N0");
                    // LOD1 and LOD2 of a house with furniture: as without
                    long lod = 0;
                    foreach (var d in list.Take(50))
                        for (int level = 1; level <= 2; level++)
                        {
                            var m = new Mesh();
                            if (PlanMeshes.LodMesh(d, level, m) != null) lod += m.triangles.Length / 3;
                            Object.DestroyImmediate(m);
                        }
                    v["LOD1 + LOD2 triangles (first 50 houses)"] = lod.ToString("N0");
                    System.GC.Collect();
                    v["managed heap used (MB)"] = ((UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - heap0) / 1048576.0).ToString("0");
                    // a furniture drag in a house: 200 moves, each a frame's work (Move, Show); then one Undo step
                    if (per > 0)
                    {
                        var d = list[1500];
                        var chair = d.Plan.furniture[0].id;
                        var mesh = d.GetComponent<MeshFilter>().sharedMesh;
                        var start = BuildingPlanOps.Furniture(d.Plan, chair).position;
                        var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Part, part = chair, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1 });
                        var ms = new List<double>();
                        for (int k = 1; k <= 200; k++)
                        {
                            var t = Stopwatch.StartNew();
                            drag.Move(new Vector2(Mathf.Sin(k * 0.05f), Mathf.Cos(k * 0.05f) - 1f) * 0.8f, false);
                            drag.Show();
                            ms.Add(t.Elapsed.TotalMilliseconds);
                        }
                        var c = Stopwatch.StartNew();
                        drag.Commit();
                        PlanMeshes.Build(d);
                        PlanMeshes.Update();
                        double commit = c.Elapsed.TotalMilliseconds;
                        ms.Sort();
                        v["furniture drag: a move P95 / max (ms)"] = $"{ms[(int)(ms.Count * 0.95)]:0.00} / {ms[ms.Count - 1]:0.00}";
                        v["furniture drag: let go, the house built (ms)"] = commit.ToString("0.0");
                        v["the house's mesh made again by the drag"] = d.GetComponent<MeshFilter>().sharedMesh == mesh ? "no" : "yes";
                        Undo.PerformUndo();
                        v["one Undo puts it back"] = Vector2.Distance(BuildingPlanOps.Furniture(d.Plan, chair).position, start) < 1e-4f ? "yes" : "no";
                        Undo.PerformRedo();
                    }
                    // saved and opened again
                    string path = $"{Folder}/Town{per}.unity";
                    sw.Restart();
                    Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
                    v["saved (s)"] = sw.Elapsed.TotalSeconds.ToString("0.00");
                    v["scene file (MB)"] = (new FileInfo(path).Length / 1048576.0).ToString("0.0");
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    sw.Restart();
                    EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    v["OpenScene (s)"] = sw.Elapsed.TotalSeconds.ToString("0.00");
                    sw.Restart();
                    foreach (var d in PlanMeshes.Buildings.ToList()) if (d != null) PlanMeshes.Build(d);
                    v["every house built after opening (s, all at once)"] = sw.Elapsed.TotalSeconds.ToString("0.0");
                    PlanTiming.Ms.Clear();
                }
                foreach (var key in results[20].Keys.Union(results[0].Keys))
                    sb.Append($"| {key} | {(results[0].TryGetValue(key, out var a) ? a : "")} | {(results[20].TryGetValue(key, out var b) ? b : "")} |\n");
            }
            finally
            {
                File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m97-bench.md", sb.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }
    }
}
