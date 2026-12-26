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
    /// <summary>3.0 alpha A7 evaluation (run by name): rooms found in converted houses, regions merged (HLOD), furniture as anchored objects.</summary>
    [Explicit]
    public class PlanBenchA7
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/alpha-a7-bench.md";
        static string Ms(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        [Test, Timeout(3600000)]
        public void MeasureA7()
        {
            var sb = new StringBuilder("# 3.0 alpha A7 evaluation\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, editor batch mode.\n\n");
            Rooms(sb);
            Regions(sb);
            Furniture(sb);
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }

        // the 2.43 generator's houses converted: rooms found on each level against the rooms the generator made
        static void Rooms(StringBuilder sb)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            sb.Append("## Rooms found in the 2.43 generator's houses, converted\n\n| house | level | 2.43 rooms (BuilderRoom) | rooms found | found ms |\n|---|---|---|---|---|\n");
            var shapes = new[]
            {
                ("rectangle", new List<Vector2> { new Vector2(-5, -4), new Vector2(5, -4), new Vector2(5, 4), new Vector2(-5, 4) }),
                ("L", new List<Vector2> { new Vector2(-5, -4), new Vector2(5, -4), new Vector2(5, 0), new Vector2(0, 0), new Vector2(0, 4), new Vector2(-5, 4) }),
            };
            int x = 0;
            foreach (var (shape, outline) in shapes)
                for (int floors = 1; floors <= 3; floors++)
                {
                    var h = HouseOps.Create(new Vector3(x++ * 30f, 0f, 0f), outline, floors, 0.2f, null, HouseSide.MinusZ);
                    var b = h.GetComponent<Building>();
                    var before = b.GetLevels().Select(l => l.GetComponentsInChildren<BuilderRoom>(true).Length).ToList();
                    var d = PlanConvert.Convert(b, out var r);
                    if (r.backup != null) AssetDatabase.DeleteAsset(r.backup);
                    if (d == null) { sb.Append($"| {shape}, {floors} | - | not converted | | |\n"); continue; }
                    for (int i = 0; i < d.Plan.levels.Count; i++)
                    {
                        var sw = Stopwatch.StartNew();
                        var found = RoomDiscovery.Find(d.Plan, d.Plan.levels[i].id);
                        double ms = sw.Elapsed.TotalMilliseconds;
                        sb.Append($"| {shape}, {floors} storey(s) | {i} | {(i < before.Count ? before[i] : 0)} | {found.Count} | {Ms(ms)} |\n");
                    }
                    Object.DestroyImmediate(d.gameObject);
                }
            sb.Append('\n');
        }

        // HLOD: the town's buildings merged into one mesh per 200 m region (as 2.43's CityRegions), against one renderer a house
        static void Regions(StringBuilder sb)
        {
            const int n = 3000;
            const float region = 200f;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var town = PlanBenchA6.Town(n);
            foreach (var d in town) PlanMeshes.Build(d);
            float extent = Mathf.CeilToInt(Mathf.Sqrt(n)) * 20f;
            var centre = new Vector3(extent * 0.5f, 0f, extent * 0.5f);
            long shared = town.Select(d => d.GetComponent<MeshFilter>().sharedMesh).Distinct().Sum(m => Profiler.GetRuntimeMemorySizeLong(m));
            double each = PlanBenchA6.Render(centre, extent);

            var sw = Stopwatch.StartNew();
            var merged = new List<GameObject>();
            foreach (var group in town.GroupBy(d => (Mathf.FloorToInt(d.transform.position.x / region), Mathf.FloorToInt(d.transform.position.z / region))))
            {
                // one submesh per material, every house's piece of it
                var byMaterial = new Dictionary<Material, List<CombineInstance>>();
                foreach (var d in group)
                {
                    var mesh = d.GetComponent<MeshFilter>().sharedMesh;
                    var mats = d.GetComponent<MeshRenderer>().sharedMaterials;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        if (!byMaterial.TryGetValue(mats[s], out var list)) byMaterial[mats[s]] = list = new List<CombineInstance>();
                        list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = d.transform.localToWorldMatrix });
                    }
                }
                var parts = new List<CombineInstance>();
                foreach (var kv in byMaterial)
                {
                    var sub = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    sub.CombineMeshes(kv.Value.ToArray(), true, true);
                    parts.Add(new CombineInstance { mesh = sub });
                }
                var all = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
                all.CombineMeshes(parts.ToArray(), false, false);
                foreach (var pt in parts) Object.DestroyImmediate(pt.mesh);
                var go = new GameObject("Region") { hideFlags = HideFlags.DontSave };
                go.AddComponent<MeshFilter>().sharedMesh = all;
                go.AddComponent<MeshRenderer>().sharedMaterials = byMaterial.Keys.ToArray();
                merged.Add(go);
            }
            double combine = sw.Elapsed.TotalMilliseconds;
            long regionBytes = merged.Sum(g => Profiler.GetRuntimeMemorySizeLong(g.GetComponent<MeshFilter>().sharedMesh));
            foreach (var d in town) d.GetComponent<MeshRenderer>().enabled = false;
            double regions = PlanBenchA6.Render(centre, extent);
            sb.Append($"## HLOD: {n} houses merged by {region} m region\n\n| | renderers | mesh memory (MB) | made in (ms) | offscreen frame (ms) |\n|---|---|---|---|---|\n");
            sb.Append($"| a renderer a house, meshes shared (3.0 alpha) | {n} | {Ms(shared / 1048576.0)} | - | {Ms(each)} |\n");
            sb.Append($"| one mesh a region | {merged.Count} | {Ms(regionBytes / 1048576.0)} | {Ms(combine)} | {Ms(regions)} |\n\n");
            sb.Append("A region's mesh is made again when any house in it changes (not measured: the merge above, per region, is the cost), and it cannot be shared or picked by part.\n\n");
            foreach (var g in merged) { Object.DestroyImmediate(g.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(g); }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // furniture as anchored GameObjects: what a house's 40 pieces cost an edit, and what a town of them would hold
        static void Furniture(StringBuilder sb)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = new GameObject("House").AddComponent<BuildingData>();
            d.SetPlan(PlanBench.FullHouse());
            PlanMeshes.Build(d);
            List<double> Edits()
            {
                var times = new List<double>();
                var wall = d.Plan.walls[0].id;
                for (int i = 0; i < 60; i++)
                {
                    var c = d.Plan.walls[0].corners[1];
                    var to = c.position + new Vector2(i % 2 == 0 ? 0.1f : -0.1f, 0f);
                    var sw = Stopwatch.StartNew();
                    PlanEdits.Edit(d, "Move", p => BuildingPlanOps.MoveCorner(p, wall, c.id, to));
                    PlanMeshes.Build(d);
                    if (i >= 10) times.Add(sw.Elapsed.TotalMilliseconds);
                }
                return times;
            }
            var bare = Edits();
            var rnd = new System.Random(7);
            int anchored = 0;
            for (int i = 0; i < 40; i++)
            {
                var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.transform.localScale = new Vector3(0.6f, 0.8f, 0.4f);
                bool onWall = i % 2 == 0;
                var at = onWall ? new Vector3((float)rnd.NextDouble() * 8f + 1f, 1f, 0.25f) : new Vector3((float)rnd.NextDouble() * 8f + 1f, 0.4f, (float)rnd.NextDouble() * 4f + 1f);
                piece.transform.position = at;
                if (Anchors.Nearest(d, at, out var part, out bool back) && Anchors.Attach(piece, d, part, back) != null) anchored++;
            }
            var with = Edits();
            int objects = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Length;
            sb.Append("## Furniture as anchored GameObjects\n\n");
            sb.Append($"One house with {anchored} of 40 pieces anchored (half on its front wall, half on its floor), its front wall's corner moved 50 times.\n\n");
            sb.Append($"| | GameObjects | wall edit median (ms) | wall edit P95 (ms) |\n|---|---|---|---|\n");
            sb.Append($"| no furniture | 4 | {Ms(bare.OrderBy(v => v).ElementAt(bare.Count / 2))} | {Ms(PlanBenchA6.Pct(bare, 0.95))} |\n");
            sb.Append($"| 40 pieces | {objects} | {Ms(with.OrderBy(v => v).ElementAt(with.Count / 2))} | {Ms(PlanBenchA6.Pct(with, 0.95))} |\n\n");
            sb.Append($"3000 such houses would hold {objects * 3000:N0} GameObjects, against Codex's target of < 30 000 for the town.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
