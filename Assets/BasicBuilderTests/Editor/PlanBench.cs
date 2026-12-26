using System.Collections;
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
using UnityEngine.TestTools;
using Unity.Profiling;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A2 measurements (run by name): mesh sharing, build and preview times, against 2.43.1's parts.</summary>
    [Explicit]
    public class PlanBench
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/alpha-a2-bench.md";

        // a 10 x 6 house: closed outer wall with four windows and a door, a partition joined to it (a T at each end)
        static BuildingPlan House(float width = 10f)
        {
            var p = BuildingPlanOps.New();
            var outer = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(0, 0), new Vector2(width, 0), new Vector2(width, 6), new Vector2(0, 6) }, true);
            var w = BuildingPlanOps.Wall(p, outer);
            BuildingPlanOps.AddOpening(p, outer, w.corners[0].edge, 2f, 1.2f, 1.4f, 0.9f);
            BuildingPlanOps.AddOpening(p, outer, w.corners[0].edge, width - 2f, 1.2f, 1.4f, 0.9f);
            BuildingPlanOps.AddOpening(p, outer, w.corners[2].edge, 2f, 1.2f, 1.4f, 0.9f);
            BuildingPlanOps.AddOpening(p, outer, w.corners[2].edge, width - 2f, 1.2f, 1.4f, 0.9f);
            BuildingPlanOps.AddOpening(p, outer, w.corners[1].edge, 3f, 0.9f, 2.1f, 0f, OpeningKind.Door);
            var part = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(width * 0.5f, 0), new Vector2(width * 0.5f, 6) }, false, 0.12f);
            BuildingPlanOps.AddOpening(p, part, BuildingPlanOps.Wall(p, part).corners[0].edge, 3f, 0.9f, 2.1f, 0f, OpeningKind.Door);
            return p;
        }

        static string Ms(double v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        static double Pct(List<double> s, double q) { var x = s.OrderBy(v => v).ToList(); return x[Mathf.Clamp(Mathf.CeilToInt((float)(q * x.Count)) - 1, 0, x.Count - 1)]; }

        [Test]
        public void MeasureA2()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder("# 3.0 alpha A2 bench\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}. Editor batch mode, CPU times. Lightmap UVs: {(BuilderSettings.instance.lightmapUvs ? "on" : "off")}.\n\n");

            // 1. same houses share one mesh
            sb.Append("## Same houses\n\n| houses | build all (ms) | first (ms) | others, each (ms) | meshes | mesh memory (KB) | GameObjects | renderers |\n|---|---|---|---|---|---|---|---|\n");
            foreach (int n in new[] { 100, 1000, 3000 })
            {
                var json = JsonUtility.ToJson(House());
                var all = new List<BuildingData>();
                for (int i = 0; i < n; i++)
                {
                    var d = new GameObject("House " + i).AddComponent<BuildingData>();
                    d.transform.position = new Vector3(i % 60 * 15f, 0, i / 60 * 12f);
                    d.SetPlan(JsonUtility.FromJson<BuildingPlan>(json));
                    all.Add(d);
                }
                var total = Stopwatch.StartNew();
                var one = Stopwatch.StartNew();
                PlanMeshes.Build(all[0]);
                double first = one.Elapsed.TotalMilliseconds;
                for (int i = 1; i < n; i++) PlanMeshes.Build(all[i]);
                double ms = total.Elapsed.TotalMilliseconds;
                var meshes = all.Select(d => d.GetComponent<MeshFilter>().sharedMesh).Distinct().ToList();
                long bytes = meshes.Sum(m => Profiler.GetRuntimeMemorySizeLong(m));
                int gos = all.Sum(d => d.GetComponentsInChildren<Transform>(true).Length);
                int rs = all.Sum(d => d.GetComponentsInChildren<Renderer>(true).Length);
                sb.Append($"| {n} | {Ms(ms)} | {Ms(first)} | {Ms((ms - first) / (n - 1))} | {meshes.Count} | {bytes / 1024} | {gos} | {rs} |\n");
                foreach (var d in all) Object.DestroyImmediate(d.gameObject);
            }

            // 2. different houses: every one meshed
            {
                var all = new List<BuildingData>();
                for (int i = 0; i < 100; i++)
                {
                    var d = new GameObject("Other " + i).AddComponent<BuildingData>();
                    d.SetPlan(House(8f + i * 0.05f));
                    all.Add(d);
                }
                var times = new List<double>();
                foreach (var d in all) { var sw = Stopwatch.StartNew(); PlanMeshes.Build(d); times.Add(sw.Elapsed.TotalMilliseconds); }
                var m = all[50].GetComponent<MeshFilter>().sharedMesh;
                sb.Append($"\n## 100 different houses\n\nBuild each: median {Ms(Pct(times, 0.5))} ms, P95 {Ms(Pct(times, 0.95))} ms, max {Ms(times.Max())} ms. One house: {m.vertexCount} vertices, {m.triangles.Length / 3} triangles, {m.subMeshCount} submesh, {Profiler.GetRuntimeMemorySizeLong(m) / 1024} KB.\n");
                foreach (var d in all) Object.DestroyImmediate(d.gameObject);
            }

            // 3. dragging the partition: the building's own mesh, made again in place
            {
                var d = new GameObject("Dragged").AddComponent<BuildingData>();
                d.SetPlan(House());
                var twin = new GameObject("Twin").AddComponent<BuildingData>();
                twin.SetPlan(House());
                PlanMeshes.Build(d); PlanMeshes.Build(twin);
                var part = d.Plan.walls[1];
                var preview = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
                var pw = preview.walls[1];
                var times = new List<double>();
                var allocs = new List<long>();
                int meshedBefore = PlanMeshes.WallsMeshed;
                for (int i = 0; i < 230; i++)
                {
                    float x = 5f + Mathf.Sin(i * 0.1f) * 1.5f;
                    for (int k = 0; k < 2; k++) { var c = pw.corners[k]; c.position.x = x; pw.corners[k] = c; }
                    long a0 = Profiler.GetMonoUsedSizeLong();
                    var sw = Stopwatch.StartNew();
                    PlanMeshes.Preview(d, preview);
                    double t = sw.Elapsed.TotalMilliseconds;
                    long a = Profiler.GetMonoUsedSizeLong() - a0;
                    if (i >= 30) { times.Add(t); if (a >= 0) allocs.Add(a); } // the first 30: warm-up
                }
                int meshed = PlanMeshes.WallsMeshed - meshedBefore;
                bool sharedSafe = twin.GetComponent<MeshFilter>().sharedMesh != d.GetComponent<MeshFilter>().sharedMesh;
                PlanMeshes.EndPreview(d);
                sb.Append($"\n## Dragging the partition (warm, 200 moves)\n\nPreview each: median {Ms(Pct(times, 0.5))} ms, P95 {Ms(Pct(times, 0.95))} ms, max {Ms(times.Max())} ms. Managed heap growth per move (Mono used size; moves with a collection in between left out, {allocs.Count} kept): median {Pct(allocs.ConvertAll(x => (double)x), 0.5):0} B, max {allocs.Max()} B (A3 target 0 B). Walls meshed: {meshed} in 230 moves (only the moved partition: the closed outer wall does not change). Shared mesh left alone: {sharedSafe}.\n");
                Object.DestroyImmediate(d.gameObject); Object.DestroyImmediate(twin.gameObject);
            }

            // 4. the same house in 2.43.1: parts as GameObjects
            {
                var sw = Stopwatch.StartNew();
                var b = LevelOps.CreateBuilding("Old house", Vector3.zero);
                var level = b.GetLevels()[0];
                var outer = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(10, 0), new PlanPoint(10, 6), new PlanPoint(0, 6) }, true, level.transform, 0.2f);
                var part = PartOps.CreateWall(new[] { new PlanPoint(5, 0), new PlanPoint(5, 6) }, false, level.transform, 0.12f);
                void Add(BuilderWall w, Vector3 at, OpeningKind kind)
                {
                    var go = new GameObject(kind.ToString()); go.transform.SetParent(w.transform, false); go.transform.localPosition = at;
                    var o = go.AddComponent<BuilderOpening>(); o.kind = kind; if (kind == OpeningKind.Door) { o.width = 0.9f; o.height = 2.1f; }
                }
                Add(outer, new Vector3(2, 0.9f, 0), OpeningKind.Window); Add(outer, new Vector3(8, 0.9f, 0), OpeningKind.Window);
                Add(outer, new Vector3(8, 0.9f, 6), OpeningKind.Window); Add(outer, new Vector3(2, 0.9f, 6), OpeningKind.Window);
                Add(outer, new Vector3(10, 0, 3), OpeningKind.Door); Add(part, new Vector3(5, 0, 3), OpeningKind.Door);
                BuilderSystem.Refresh(outer, true); BuilderSystem.Refresh(part, true);
                double ms = sw.Elapsed.TotalMilliseconds;
                int gos = b.GetComponentsInChildren<Transform>(true).Length;
                int rs = b.GetComponentsInChildren<Renderer>(true).Length;
                int cols = b.GetComponentsInChildren<Collider>(true).Length;
                sb.Append($"\n## The same walls in 2.43.1\n\nMade and refreshed in {Ms(ms)} ms. {gos} GameObjects, {rs} renderers, {cols} colliders (3.0 alpha: 1 GameObject, 1 renderer, colliders come in A4).\n");
                Object.DestroyImmediate(b.gameObject);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Out)));
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }

        static List<double> Stats(List<double> v, StringBuilder sb, string what, string unit = "ms")
        {
            sb.Append($"| {what} | {v.Count} | {Ms(Pct(v, 0.5))} | {Ms(Pct(v, 0.95))} | {Ms(v.Max())} | {unit} |\n");
            return v;
        }

        // Real GC allocation per call, by stage of a warm partition drag: Unity's own "GC Allocated In Frame" counter, read over
        // frames that each make the stage `Per` times, less frames that make nothing. A calibration stage of known size first.
        const int Per = 50, Frames = 24;

        [UnityTest]
        public IEnumerator MeasureGc()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = DirectEdit.CreateSample();
            PlanMeshes.Build(d);
            var target = new PlanTarget { kind = DragKind.Edge, wall = 1, edge = 0, corner = -1, opening = -1, local = new Vector3(0.8f, 1f, -1f) };
            var drag = new PlanDrag(d, target);
            drag.Move(new Vector2(0.3f, 0f), false); drag.Show();
            var spec = PlanGeometry.Spec(drag.preview, 1);
            var mb = new MeshBuilder { keepPrimitives = false };
            int step = 0;
            Vector2 Next() => new Vector2(0.3f + Mathf.Sin(++step * 0.37f) * 1.2f, 0f);
            byte[] keep = null;
            var stages = new (string name, System.Action run)[]
            {
                ("nothing (frames of the test runner alone)", () => { }),
                ("calibration: new byte[10000]", () => keep = new byte[10000]),
                ("PlanDrag.Move (fit checks, no mesh)", () => drag.Move(Next(), false)),
                ("PlanGeometry.Spec (dragged wall)", () => PlanGeometry.Spec(drag.preview, 1)),
                ("PlanGeometry.Materials (dragged wall)", () => PlanGeometry.Materials(drag.preview, drag.preview.walls[1])),
                ("WallMesher.Build (dragged wall)", () => { mb.Clear(); WallMesher.Build(mb, spec); }),
                ("PlanDrag.Show (walls reached, combine, upload)", () => drag.Show()),
                ("warm move: Move + Show", () => { if (drag.Move(Next(), false)) drag.Show(); }),
            };
            var sb = new StringBuilder("# 3.0 alpha A3.0.1: GC allocation per call, by stage\n\n");
            sb.Append($"Unity {Application.unityVersion}, editor batch mode. Unity's \"GC Allocated In Frame\" counter over {Frames} frames per stage, " +
                $"{Per} calls per frame, median frame less the median frame that makes nothing.\n\n| stage | B per call | allocations per call |\n|---|---|---|\n");
            double baseBytes = 0, baseCount = 0;
            using (var bytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame"))
            using (var count = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count"))
            {
                foreach (var (name, run) in stages)
                {
                    var b = new List<double>(); var c = new List<double>();
                    for (int f = 0; f < Frames + 4; f++)
                    {
                        for (int k = 0; k < Per; k++) run();
                        yield return null;
                        if (f >= 4) { b.Add(bytes.LastValue); c.Add(count.LastValue); }
                    }
                    b.Sort(); c.Sort();
                    double mb0 = b[b.Count / 2], mc0 = c[c.Count / 2];
                    if (name.StartsWith("nothing")) { baseBytes = mb0; baseCount = mc0; sb.Append($"| {name} | frame: {mb0:0} B | frame: {mc0:0} |\n"); continue; }
                    sb.Append($"| {name} | {(mb0 - baseBytes) / Per:0.#} | {(mc0 - baseCount) / Per:0.##} |\n");
                }
            }
            drag.Cancel();
            Object.DestroyImmediate(d.gameObject);
            Undo.ClearAll();
            sb.Append($"\n(kept {keep?.Length})\n");
            File.AppendAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }

        // the full A3.1 house: House() plus a floor under the outer wall with a stair hole and a gable roof with gutters, downpipes and ridge tiles
        internal static BuildingPlan FullHouse(float width = 10f)
        {
            var p = House(width);
            var outer = p.walls[0].id;
            var floor = BuildingPlanOps.AddFloorUnder(p, outer);
            BuildingPlanOps.AddHole(p, floor, new[] { new Vector2(2f, 2f), new Vector2(3.2f, 2f), new Vector2(3.2f, 4f), new Vector2(2f, 4f) });
            var r = BuildingPlanOps.Roof(p, BuildingPlanOps.AddRoofOn(p, outer, RoofType.Gable));
            r.gutters = true; r.downpipes = true; r.ridgeTiles = true;
            return p;
        }

        // the same house in 2.43.1: a building with its level, walls, openings, floor, hole and roof as GameObjects
        static (Building b, BuilderWall outer, BuilderRoof roof) OldHouse(float width, Vector3 at)
        {
            var b = LevelOps.CreateBuilding("Old house", at);
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            var outer = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(width, 0), new PlanPoint(width, 6), new PlanPoint(0, 6) }, true, level.transform, 0.2f);
            var part = PartOps.CreateWall(new[] { new PlanPoint(width * 0.5f, 0), new PlanPoint(width * 0.5f, 6) }, false, level.transform, 0.12f);
            void Add(BuilderWall w, Vector3 pos, OpeningKind kind)
            {
                var go = new GameObject(kind.ToString()); go.transform.SetParent(w.transform, false); go.transform.localPosition = pos;
                var o = go.AddComponent<BuilderOpening>(); o.kind = kind; if (kind == OpeningKind.Door) { o.width = 0.9f; o.height = 2.1f; }
            }
            Add(outer, new Vector3(2, 0.9f, 0), OpeningKind.Window); Add(outer, new Vector3(width - 2, 0.9f, 0), OpeningKind.Window);
            Add(outer, new Vector3(width - 2, 0.9f, 6), OpeningKind.Window); Add(outer, new Vector3(2, 0.9f, 6), OpeningKind.Window);
            Add(outer, new Vector3(width, 0, 3), OpeningKind.Door); Add(part, new Vector3(width * 0.5f, 0, 3), OpeningKind.Door);
            BuilderSystem.Refresh(outer, true); BuilderSystem.Refresh(part, true);
            var f = PartOps.FloorFromWall(outer);
            var hole = new GameObject("Hole").AddComponent<BuilderFloorHole>();
            hole.transform.SetParent(f.transform, false);
            hole.transform.localPosition = new Vector3(2.6f, 0f, 3f);
            hole.width = 1.2f; hole.depth = 2f;
            BuilderSystem.Refresh(f, true);
            var r = RoofOps.OnWall(outer);
            r.gutters = true; r.downpipes = true; r.ridgeTiles = true;
            BuilderSystem.Refresh(r, true);
            return (b, outer, r);
        }

        static long MeshBytes(IEnumerable<MeshFilter> fs) => fs.Select(f => f.sharedMesh).Where(m => m != null).Distinct().Sum(m => Profiler.GetRuntimeMemorySizeLong(m));

        [Test]
        public void MeasureA31()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder("# 3.0 alpha A3.1: full house, 2.43.1 vs 3.0 (CPU, editor batch mode)\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}. The house: a 10 x 6 closed wall with 4 windows and a door, a partition with a door, a floor under the outer wall with a 1.2 x 2 m hole, a gable roof on the outer wall with gutters, downpipes and ridge tiles. 2.43.1 builds it as its parts (GameObjects); 3.0 as one plan and one mesh.\n\n");

            // one house
            var (ob, oouter, oroof) = OldHouse(10f, Vector3.zero);
            var nd = new GameObject("New house").AddComponent<BuildingData>();
            nd.SetPlan(FullHouse());
            PlanMeshes.Build(nd);
            sb.Append("## One house\n\n| | GameObjects | renderers | colliders | meshes | mesh memory (KB) | vertices | triangles |\n|---|---|---|---|---|---|---|---|\n");
            void Row(string what, GameObject root)
            {
                var fs = root.GetComponentsInChildren<MeshFilter>(true);
                var ms = fs.Select(f => f.sharedMesh).Where(m => m != null).Distinct().ToList();
                sb.Append($"| {what} | {root.GetComponentsInChildren<Transform>(true).Length} | {root.GetComponentsInChildren<Renderer>(true).Length} | {root.GetComponentsInChildren<Collider>(true).Length} | {ms.Count} | {MeshBytes(fs) / 1024} | {ms.Sum(m => m.vertexCount)} | {ms.Sum(m => m.triangles.Length / 3)} |\n");
            }
            Row("2.43.1", ob.gameObject);
            Row("3.0 alpha", nd.gameObject);

            // build time from nothing, each house a little different (no shared mesh to reuse)
            var oldBuild = new List<double>(); var newBuild = new List<double>();
            for (int i = 0; i < 25; i++)
            {
                var sw = Stopwatch.StartNew();
                var (b, _, _) = OldHouse(9f + i * 0.04f, new Vector3(0, 0, 40));
                double t = sw.Elapsed.TotalMilliseconds;
                Object.DestroyImmediate(b.gameObject);
                var d = new GameObject("Built").AddComponent<BuildingData>();
                sw.Restart();
                d.SetPlan(FullHouse(9f + i * 0.04f));
                PlanMeshes.Build(d);
                double u = sw.Elapsed.TotalMilliseconds;
                Object.DestroyImmediate(d.gameObject);
                if (i >= 5) { oldBuild.Add(t); newBuild.Add(u); }
            }
            sb.Append("\n## Times\n\n| measure | n | median | P95 | max | unit |\n|---|---|---|---|---|---|\n");
            Stats(oldBuild, sb, "2.43.1: make and build a house (different sizes)");
            Stats(newBuild, sb, "3.0: make and build a house (different sizes)");

            // dragging the outer wall's east edge: wall, floor and roof change
            var oldDrag = new List<double>();
            for (int i = 0; i < 80; i++)
            {
                float x = 10f + Mathf.Sin(i * 0.2f) * 1.2f;
                var sw = Stopwatch.StartNew();
                var q = new List<PlanPoint>(oouter.points);
                for (int k = 1; k <= 2; k++) { var c = q[k]; c.position.x = x; q[k] = c; }
                oouter.points = q;
                BuilderSystem.Refresh(oouter);
                BuilderSystem.Refresh(oroof); // follows the wall; 2.43.1's floor made from a wall does not follow it
                if (i >= 20) oldDrag.Add(sw.Elapsed.TotalMilliseconds);
            }
            Stats(oldDrag, sb, "2.43.1: east wall moved, wall and roof refreshed (floor does not follow), each move");
            var target = new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(10f, 1f, 3f) };
            var first = new List<double>(); var warm = new List<double>(); var up = new List<double>();
            for (int g = 0; g < 15; g++)
            {
                var drag = new PlanDrag(nd, target);
                var sw = Stopwatch.StartNew();
                drag.Move(new Vector2(0.3f, 0f), false); drag.Show();
                if (g >= 3) first.Add(sw.Elapsed.TotalMilliseconds);
                for (int i = 0; i < 60; i++)
                {
                    sw.Restart();
                    if (drag.Move(new Vector2(Mathf.Sin(i * 0.2f) * 1.2f, 0f), false)) drag.Show();
                    if (g >= 3) warm.Add(sw.Elapsed.TotalMilliseconds);
                }
                sw.Restart();
                drag.Commit();
                up.Add(sw.Elapsed.TotalMilliseconds);
                Undo.PerformUndo();
                PlanMeshes.Build(nd);
            }
            Stats(first, sb, "3.0: first move of a gesture (east wall; wall, floor, roof)");
            Stats(warm, sb, "3.0: warm move: Move + mesh shown (east wall; wall, floor, roof)");
            Stats(up, sb, "3.0: MouseUp (one Undo, share a mesh again)");
            Object.DestroyImmediate(ob.gameObject); Object.DestroyImmediate(nd.gameObject);
            Undo.ClearAll();

            // 100 same houses
            sb.Append("\n## 100 same houses\n\n| | build all (ms) | GameObjects | renderers | colliders | meshes | mesh memory (KB) |\n|---|---|---|---|---|---|---|\n");
            {
                var roots = new List<GameObject>();
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 100; i++) roots.Add(OldHouse(10f, new Vector3(i % 10 * 15f, 0, i / 10 * 12f)).b.gameObject);
                double ms = sw.Elapsed.TotalMilliseconds;
                var fs = roots.SelectMany(r => r.GetComponentsInChildren<MeshFilter>(true)).ToList();
                sb.Append($"| 2.43.1 | {Ms(ms)} | {roots.Sum(r => r.GetComponentsInChildren<Transform>(true).Length)} | {roots.Sum(r => r.GetComponentsInChildren<Renderer>(true).Length)} | {roots.Sum(r => r.GetComponentsInChildren<Collider>(true).Length)} | {fs.Select(f => f.sharedMesh).Distinct().Count()} | {MeshBytes(fs) / 1024} |\n");
                foreach (var r in roots) Object.DestroyImmediate(r);
            }
            {
                var json = JsonUtility.ToJson(FullHouse());
                var all = new List<BuildingData>();
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 100; i++)
                {
                    var d = new GameObject("House " + i).AddComponent<BuildingData>();
                    d.transform.position = new Vector3(i % 10 * 15f, 0, i / 10 * 12f);
                    d.SetPlan(JsonUtility.FromJson<BuildingPlan>(json));
                    PlanMeshes.Build(d);
                    all.Add(d);
                }
                double ms = sw.Elapsed.TotalMilliseconds;
                var fs = all.Select(d => d.GetComponent<MeshFilter>()).ToList();
                sb.Append($"| 3.0 alpha | {Ms(ms)} | {all.Sum(d => d.GetComponentsInChildren<Transform>(true).Length)} | {all.Count} | 0 | {fs.Select(f => f.sharedMesh).Distinct().Count()} | {MeshBytes(fs) / 1024} |\n");
                foreach (var d in all) Object.DestroyImmediate(d.gameObject);
            }
            sb.Append("\n3.0 alpha has no colliders yet (A4). 2.43.1's drag row is a lower bound: it leaves out its Scene View handles and Undo recording.\n");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Out)));
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }

        // FullHouse() with a trim round every window and door and a sill under every window, in the given theme
        static BuildingPlan DressedHouse(BuildingTheme theme)
        {
            var p = FullHouse();
            p.theme = theme;
            for (int i = 0; i < p.openings.Count; i++)
            {
                var o = p.openings[i];
                o.trim = true; o.trimSides = TrimSides.Both; o.sill = o.kind == OpeningKind.Window;
                p.openings[i] = o;
            }
            return p;
        }

        [Test]
        public void MeasureA32()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var made = new List<Object>();
            Material Mat(string name, Texture tex = null)
            {
                var m = new Material(BuilderSystem.DefaultMaterial(null)) { name = name };
                if (tex != null) m.mainTexture = tex;
                made.Add(m);
                return m;
            }
            BuildingTheme Theme(string name, Texture tex = null)
            {
                var t = ScriptableObject.CreateInstance<BuildingTheme>();
                made.Add(t);
                t.wallOutside = Mat(name + " outside", tex); t.wallInside = Mat(name + " inside"); t.wallEdge = Mat(name + " edge");
                t.reveal = Mat(name + " reveal"); t.trim = Mat(name + " trim");
                t.floor = Mat(name + " floor"); t.floorEdge = Mat(name + " floor edge"); t.ceiling = Mat(name + " ceiling");
                t.roof = Mat(name + " roof"); t.eaves = Mat(name + " eaves");
                return t;
            }

            var sb = new StringBuilder("# 3.0 alpha A3.2: mesh sharing with themes and materials (CPU, editor batch mode)\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}. Each house: the A3.1 house (a 10 x 6 closed wall with 4 windows and a door, a partition with a door, a floor with a hole, a gable roof with gutters, downpipes and ridge tiles), with a trim round every opening (both faces) and a sill under every window, and a theme of 10 materials. Materials are copies of the default material, so they map UVs the same way, unless the row says they have a texture of another size.\n\n");
            sb.Append("A3.1's rule put each material's identity in the mesh key: its mesh count is the number of different material sets. A3.2 keeps only what changes the mesh in the key: how each slot maps its UVs and which slots share a material (the submesh layout).\n\n");
            sb.Append("| 100 houses | build all (ms) | renderers | meshes (A3.2) | meshes by A3.1's rule | mesh memory (KB) | materials in use |\n|---|---|---|---|---|---|---|\n");

            var tex512 = new Texture2D(512, 256); made.Add(tex512);
            var theme4 = Enumerable.Range(0, 4).Select(i => Theme("Theme " + i)).ToArray();
            var theme100 = Enumerable.Range(0, 100).Select(i => Theme("Own " + i)).ToArray();
            var uvTheme = Theme("Other UV", tex512);
            var mine = Mat("Own front");
            var cases = new (string what, System.Func<int, BuildingTheme> theme, System.Action<int, BuildingPlan> more)[]
            {
                ("one theme for all", i => theme4[0], null),
                ("4 themes", i => theme4[i % 4], null),
                ("100 themes (one each)", i => theme100[i], null),
                ("100 themes, every 10th with its own front wall material", i => theme100[i], (i, p) => { if (i % 10 == 0) p.walls[0].frontMaterial = mine; }),
                ("4 themes, every 10th with an outside material of another texture size", i => i % 10 == 0 ? uvTheme : theme4[i % 4], null),
            };
            foreach (var (what, theme, more) in cases)
            {
                var all = new List<BuildingData>();
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 100; i++)
                {
                    var d = new GameObject("House " + i).AddComponent<BuildingData>();
                    d.transform.position = new Vector3(i % 10 * 15f, 0, i / 10 * 12f);
                    var p = DressedHouse(theme(i));
                    more?.Invoke(i, p);
                    d.SetPlan(p);
                    PlanMeshes.Build(d);
                    all.Add(d);
                }
                double ms = sw.Elapsed.TotalMilliseconds;
                var fs = all.Select(d => d.GetComponent<MeshFilter>()).ToList();
                var sets = all.Select(d => string.Join(",", d.GetComponent<MeshRenderer>().sharedMaterials.Select(m => m.GetInstanceID()))).Distinct().Count();
                int mats = all.SelectMany(d => d.GetComponent<MeshRenderer>().sharedMaterials).Distinct().Count();
                sb.Append($"| {what} | {Ms(ms)} | {all.Count} | {fs.Select(f => f.sharedMesh).Distinct().Count()} | {sets} | {MeshBytes(fs) / 1024} | {mats} |\n");
                foreach (var d in all) Object.DestroyImmediate(d.gameObject);
            }

            // changing the theme of a house that shares its mesh: does it make a mesh?
            {
                var a = new GameObject("A").AddComponent<BuildingData>(); a.SetPlan(DressedHouse(theme4[0])); PlanMeshes.Build(a);
                var b = new GameObject("B").AddComponent<BuildingData>(); b.SetPlan(DressedHouse(theme4[0])); PlanMeshes.Build(b);
                var times = new List<double>();
                for (int i = 0; i < 40; i++)
                {
                    a.Plan.theme = theme4[(i + 1) % 4];
                    var sw = Stopwatch.StartNew();
                    PlanMeshes.Build(a);
                    if (i >= 10) times.Add(sw.Elapsed.TotalMilliseconds);
                }
                bool same = a.GetComponent<MeshFilter>().sharedMesh == b.GetComponent<MeshFilter>().sharedMesh;
                sb.Append($"\nAnother theme on one of two houses sharing a mesh: they still share it: {(same ? "yes" : "no")}; the build takes median {Ms(times.OrderBy(v => v).ElementAt(times.Count / 2))} ms, P95 {Ms(Pct(times, 0.95))} ms (n {times.Count}, every part kept, only the renderer's materials set).\n");
                Object.DestroyImmediate(a.gameObject); Object.DestroyImmediate(b.gameObject);
            }

            foreach (var o in made) Object.DestroyImmediate(o);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Out)));
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }

        [Test]
        public void MeasureA3()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder("# 3.0 alpha A3 bench (CPU, editor batch mode, no Scene View)\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}. Allocation is read as growth of Mono's used heap (GC.GetAllocatedBytesForCurrentThread reads 0 B in this Mono, even for a 100000 byte array).\n\n");

            var d = DirectEdit.CreateSample();
            var twin = DirectEdit.CreateSample();
            twin.transform.position = new Vector3(30, 0, 0);
            PlanMeshes.Build(d); PlanMeshes.Build(twin);
            sb.Append("| measure | n | median | P95 | max | unit |\n|---|---|---|---|---|---|\n");

            // picking: rays at the house from around it
            var pick = new List<double>();
            var rnd = new System.Random(1);
            for (int i = 0; i < 600; i++)
            {
                float a = (float)rnd.NextDouble() * Mathf.PI * 2f;
                var from = new Vector3(Mathf.Cos(a) * 15f, 1f + (float)rnd.NextDouble() * 6f, Mathf.Sin(a) * 15f);
                var to = new Vector3((float)rnd.NextDouble() * 8f - 4f, (float)rnd.NextDouble() * 2.5f, (float)rnd.NextDouble() * 5f - 2.5f);
                var sw = Stopwatch.StartNew();
                PlanPicking.Pick(new Ray(from, (to - from).normalized), null, out _, out _, out _);
                if (i >= 100) pick.Add(sw.Elapsed.TotalMilliseconds);
            }
            Stats(pick, sb, "pick: ray to part (2 houses in the scene)");

            var target = new PlanTarget { kind = DragKind.Edge, wall = 1, edge = 0, corner = -1, opening = -1, local = new Vector3(0.8f, 1f, -1f) };
            var first = new List<double>(); var up = new List<double>();
            var warm = new List<double>(); var heap = new List<double>();
            int meshesBefore = Resources.FindObjectsOfTypeAll<Mesh>().Length, meshesDuring = 0;
            var sharedBefore = twin.GetComponent<MeshFilter>().sharedMesh.vertices;
            for (int g = 0; g < 25; g++)
            {
                var drag = new PlanDrag(d, target);
                var sw = Stopwatch.StartNew();
                drag.Move(new Vector2(0.37f, 0f), false); drag.Show();
                if (g >= 5) first.Add(sw.Elapsed.TotalMilliseconds);
                for (int i = 0; i < 60; i++)
                {
                    var want = new Vector2(0.37f + Mathf.Sin(i * 0.2f) * 1.2f, 0f);
                    long h0 = Profiler.GetMonoUsedSizeLong();
                    sw.Restart();
                    if (drag.Move(want, false)) drag.Show();
                    double t = sw.Elapsed.TotalMilliseconds;
                    long h = Profiler.GetMonoUsedSizeLong() - h0;
                    if (g >= 5) { warm.Add(t); if (h >= 0) heap.Add(h); }
                }
                if (g == 24) meshesDuring = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                sw.Restart();
                drag.Commit();
                up.Add(sw.Elapsed.TotalMilliseconds);
                Undo.PerformUndo();
                PlanMeshes.Build(d);
            }
            Stats(first, sb, "first move of a gesture (copy of the plan made at the press, then move + mesh)");
            Stats(warm, sb, "warm move: Move + mesh shown (partition, free, 1000 moves)");
            Stats(up, sb, "MouseUp: write the plan (one Undo), share a mesh again");
            Stats(heap, sb, "managed heap growth per warm move (Mono used size)", "B");
            bool sharedSame = twin.GetComponent<MeshFilter>().sharedMesh.vertices.SequenceEqual(sharedBefore);
            sb.Append($"\nMeshes alive before the drags: {meshesBefore}; during the last drag: {meshesDuring} (one own mesh for the dragged house, made at its first move). Shared mesh of the other house unchanged: {sharedSame}.\n");
            Object.DestroyImmediate(d.gameObject); Object.DestroyImmediate(twin.gameObject); // nothing left for the tests after
            Undo.ClearAll();

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Out)));
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
