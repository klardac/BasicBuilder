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
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A6 (run by name, minutes): towns of 100, 1000 and 3000 full houses.</summary>
    [Explicit]
    public class PlanBenchA6
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/alpha-a6-bench.md";
        static string Ms(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        internal static double Pct(List<double> s, double q) { var x = s.OrderBy(v => v).ToList(); return x[Mathf.Clamp(Mathf.CeilToInt((float)(q * x.Count)) - 1, 0, x.Count - 1)]; }
        const float Spacing = 20f;

        internal static List<BuildingData> Town(int n)
        {
            int side = Mathf.CeilToInt(Mathf.Sqrt(n));
            var all = new List<BuildingData>(n);
            for (int i = 0; i < n; i++)
            {
                var d = new GameObject("House " + i).AddComponent<BuildingData>();
                d.transform.position = new Vector3(i % side * Spacing, 0f, i / side * Spacing);
                d.SetPlan(PlanBench.FullHouse(9f + i % 4)); // four kinds of house
                all.Add(d);
            }
            return all;
        }

        static long Bytes(IEnumerable<Mesh> meshes) => meshes.Where(m => m != null).Distinct().Sum(m => Profiler.GetRuntimeMemorySizeLong(m));

        static int Count<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        // until every building has its geometry, a frame at a time as the editor gives it (the 2 ms budget)
        static double slowest;

        static (int frames, double first, double total, int proxies) Frames()
        {
            int frames = 0, proxies = 0; double first = 0, total = 0;
            slowest = 0;
            var sw = new Stopwatch();
            do
            {
                sw.Restart();
                PlanMeshes.Update();
                double t = sw.Elapsed.TotalMilliseconds;
                if (frames == 0)
                {
                    first = t;
                    foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None)) if (PlanMeshes.ShowsProxy(d)) proxies++;
                }
                else slowest = System.Math.Max(slowest, t);
                total += t;
                frames++;
            } while (PlanMeshes.Waiting > 0 && frames < 100000);
            return (frames, first, total, proxies);
        }

        static bool DrawerOn()
        {
            var t = System.AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Rendering.GPUResidentDrawer")).FirstOrDefault(x => x != null);
            var m = t?.GetMethod("IsEnabled", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            try { return m != null && (bool)m.Invoke(null, null); } catch { return false; }
        }

        // offscreen frames of the whole town from above, each waited for (a pixel read back), median of 20
        internal static double Render(Vector3 centre, float extent)
        {
            var go = new GameObject("Bench camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = centre + new Vector3(0f, extent * 0.6f, -extent * 0.8f);
            cam.transform.LookAt(centre);
            cam.farClipPlane = extent * 4f;
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt;
            var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var times = new List<double>();
            var sw = new Stopwatch();
            for (int i = 0; i < 25; i++)
            {
                sw.Restart();
                cam.Render();
                RenderTexture.active = rt;
                px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                RenderTexture.active = null;
                if (i >= 5) times.Add(sw.Elapsed.TotalMilliseconds);
            }
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(px);
            Object.DestroyImmediate(go);
            times.Sort();
            return times[times.Count / 2];
        }

        [Test, Timeout(3600000)]
        public void MeasureA6()
        {
            var sb = new StringBuilder("# 3.0 alpha A6: towns of full houses\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), editor batch mode. ");
            sb.Append($"A house: {nameof(PlanBench.FullHouse)} (a closed wall with 4 windows and a door, a partition with a door, a floor with a hole, a gable roof with gutters, downpipes and ridge tiles, Simple colliders); four kinds (9 to 12 m wide), {Spacing} m apart. ");
            sb.Append("Cold: the editor's caches empty (as after it starts). Frames: as the editor makes them, 2 ms a frame, those not made yet showing a box proxy. Render: offscreen 1920 x 1080 frames of the whole town from above, each waited for; not the Scene view's FPS.\n\n");
            sb.Append("2.43.1 (Codex's figures for its 3000-house town): 384k+ GameObjects, ~171k renderers, scene 1.113 MB, open 21–25 s, save 22–25 s, overview ~10 FPS with the GPU Resident Drawer off, ~60 with it on.\n\n");
            sb.Append("| houses | GameObjects | renderers | colliders | box colliders on their own object before A6 | shared meshes | mesh memory (MB) | cold build all (ms) | parts meshed | scene file (MB) | save (ms) | open (ms) | frames to all made | first frame (ms) | slowest later frame (ms) | proxies in first frame | made by frames (ms) | pick P95 (ms) | wall edit P95 (ms) | drag move P95 (ms) | render, drawer off (ms) | render, drawer on (ms) |\n");
            sb.Append("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
            var pipeline = GraphicsSettings.currentRenderPipeline;
            var so = pipeline != null ? new SerializedObject(pipeline) : null;
            var mode = so?.FindProperty("m_GPUResidentDrawerMode");
            int wasMode = mode != null ? mode.intValue : 0;
            string drawer = "no URP asset";
            double before = 0; int beforeMade = 0;
            try
            {
                foreach (int n in new[] { 100, 1000, 3000 })
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    var town = Town(n);
                    PlanMeshes.Clear();
                    int made0 = PlanMeshes.GeometryMade;
                    var sw = Stopwatch.StartNew();
                    foreach (var d in town) PlanMeshes.Build(d);
                    double build = sw.Elapsed.TotalMilliseconds;
                    int meshed = PlanMeshes.GeometryMade - made0;

                    if (n == 1000)
                    {
                        // as before A6: each building's parts made again
                        PlanMeshes.Clear();
                        PlanMeshes.ShareGeometry = false;
                        int m0 = PlanMeshes.GeometryMade;
                        sw.Restart();
                        foreach (var d in town) PlanMeshes.Build(d);
                        before = sw.Elapsed.TotalMilliseconds;
                        beforeMade = PlanMeshes.GeometryMade - m0;
                        PlanMeshes.ShareGeometry = true;
                        PlanMeshes.Clear();
                        foreach (var d in town) PlanMeshes.Build(d);
                    }

                    int objects = Count<Transform>(), renderers = Count<MeshRenderer>(), colliders = Count<Collider>(), boxes = Count<BoxCollider>();
                    var meshes = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Select(f => f.sharedMesh)
                        .Concat(Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Select(c => c.sharedMesh));
                    long bytes = Bytes(meshes);
                    int sharedMeshes = PlanMeshes.SharedMeshes;

                    // picking: rays at houses from a view above and beside them
                    var rnd = new System.Random(6);
                    var picks = new List<double>();
                    for (int i = 0; i < 300; i++)
                    {
                        var at = town[rnd.Next(town.Count)].transform.position + new Vector3(5f, 2f, 3f);
                        var ray = new Ray(at + new Vector3(-14f, 10f, -14f), (at + new Vector3((float)rnd.NextDouble() * 4f - 2f, (float)rnd.NextDouble() * 2f, 0f) - (at + new Vector3(-14f, 10f, -14f))).normalized);
                        sw.Restart();
                        PlanPicking.Pick(ray, null, out _, out _, out _);
                        if (i >= 20) picks.Add(sw.Elapsed.TotalMilliseconds);
                    }

                    // a wall moved on one house, back and forth, each time its edit and its mesh
                    var house = town[n / 2];
                    var edits = new List<double>();
                    var wall = house.Plan.walls[0].id;
                    for (int i = 0; i < 60; i++)
                    {
                        var c = house.Plan.walls[0].corners[1];
                        var to = c.position + new Vector2(i % 2 == 0 ? 0.1f : -0.1f, 0f);
                        sw.Restart();
                        PlanEdits.Edit(house, "Move", p => BuildingPlanOps.MoveCorner(p, wall, c.id, to));
                        PlanMeshes.Build(house);
                        if (i >= 10) edits.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    var drag = new PlanDrag(house, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, local = new Vector3(house.Plan.walls[0].corners[1].position.x, 1f, 3f) });
                    var drags = new List<double>();
                    for (int i = 0; i < 80; i++)
                    {
                        sw.Restart();
                        if (drag.Move(new Vector2(0.3f + Mathf.Sin(i * 0.37f) * 0.8f, 0f), false)) drag.Show();
                        if (i >= 10) drags.Add(sw.Elapsed.TotalMilliseconds);
                    }
                    drag.Cancel();

                    // render with the GPU Resident Drawer off, then on
                    float extent = Mathf.CeilToInt(Mathf.Sqrt(n)) * Spacing;
                    var centre = new Vector3(extent * 0.5f, 0f, extent * 0.5f);
                    double off = -1, on = -1;
                    if (mode != null)
                    {
                        mode.intValue = 0; so.ApplyModifiedPropertiesWithoutUndo();
                        off = Render(centre, extent);
                        mode.intValue = 1; so.ApplyModifiedPropertiesWithoutUndo();
                        Render(centre, extent); // the drawer takes the renderers in
                        on = Render(centre, extent);
                        drawer = DrawerOn() ? "drawing" : "asked for, not drawing (Unity's own check)";
                        mode.intValue = wasMode; so.ApplyModifiedPropertiesWithoutUndo();
                    }

                    // save, then open cold
                    string path = $"Assets/PlanBenchA6_{n}.unity";
                    sw.Restart();
                    Assert.IsTrue(EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), path));
                    double save = sw.Elapsed.TotalMilliseconds;
                    double size = new FileInfo(path).Length / 1048576.0;
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    PlanMeshes.Clear();
                    System.GC.Collect();
                    sw.Restart();
                    EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    double open = sw.Elapsed.TotalMilliseconds;
                    var (frames, first, total, proxies) = Frames();
                    Assert.AreEqual(0, PlanMeshes.Waiting);
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    AssetDatabase.DeleteAsset(path);

                    sb.Append($"| {n} | {objects} | {renderers} | {colliders} | {boxes} | {sharedMeshes} | {Ms(bytes / 1048576.0)} | {Ms(build)} | {meshed} | {Ms(size)} | {Ms(save)} | {Ms(open)} | {frames} | {Ms(first)} | {Ms(slowest)} | {proxies} | {Ms(total)} | {Ms(Pct(picks, 0.95))} | {Ms(Pct(edits, 0.95))} | {Ms(Pct(drags, 0.95))} | {Ms(off)} | {Ms(on)} |\n");
                    File.WriteAllText(Out, sb.ToString()); // what is measured so far
                }
            }
            finally
            {
                PlanMeshes.ShareGeometry = true;
                if (mode != null) { mode.intValue = wasMode; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
            sb.Append($"\nThe GPU Resident Drawer: {drawer}.\n");
            sb.Append($"\nBefore A6 (each building's parts meshed again), 1000 houses: build all {Ms(before)} ms, {beforeMade} parts meshed.\n");
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
