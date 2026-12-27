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
    /// M5.6 (run by name): 2.43's House Generator against 3.0's on the same houses. One house (median, P95), the same house
    /// 100 / 1000 / 3000 times (time, objects, renderers, colliders, meshes), 3.0 with other seeds, a 3000-house scene's
    /// size, memory, save and open, and dragging a wall of a full house (each move, MouseUp).
    /// </summary>
    [Explicit]
    public class PlanBenchM5
    {
        const string Folder = "Assets/__BBBenchM5";
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m5-bench.md";
        static string Ms(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        static double P(List<double> l, float q) { var s = l.OrderBy(x => x).ToList(); return s[Mathf.Clamp(Mathf.CeilToInt(s.Count * q) - 1, 0, s.Count - 1)]; }
        static BuildingTheme Theme => AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");

        [Test, Timeout(14400000)]
        public void MeasureM5()
        {
            Library.Install(Folder, false);
            HouseOps.LibraryFolder = Folder;
            LogAssertIgnore();
            var sb = new StringBuilder("# M5.6 House Generator: 2.43.1 against 3.0\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, editor batch mode. House: 11 x 9 m, 2 storeys, Brick, front -Z.\n\n");
            try
            {
                One(sb);
                Flush(sb);
                foreach (int n in new[] { 100, 1000, 3000 }) { Many(sb, n); Flush(sb); }
                Seeds(sb);
                Flush(sb);
                Drag(sb);
                Flush(sb);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                HouseOps.LibraryFolder = Library.Folder;
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        static void LogAssertIgnore() => UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        static void Flush(StringBuilder sb) { File.WriteAllText(Out, sb.ToString()); Debug.Log("[M5 bench] " + sb.ToString().Split('\n').Reverse().Skip(1).FirstOrDefault()); }

        static HouseOptions Options(int seed = 0) => HouseOptions.Box(11f, 9f, 2, Theme, HouseSide.MinusZ, seed);

        static void One(StringBuilder sb)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var old = new List<double>();
            var gen = new List<double>();
            var made = new List<double>();
            var sw = new Stopwatch();
            for (int i = 0; i < 101; i++)
            {
                sw.Restart();
                var h = HouseOps.Create(new Vector3(0f, 0f, 0f), 11f, 9f, 2, 0.2f, Theme, HouseSide.MinusZ);
                sw.Stop();
                if (i > 0) old.Add(sw.Elapsed.TotalMilliseconds);
                if (h != null) Object.DestroyImmediate(h.gameObject);
                sw.Restart();
                var p = PlanHouse.Generate(Options());
                sw.Stop();
                if (i > 0) gen.Add(sw.Elapsed.TotalMilliseconds);
                sw.Restart();
                var d = PlanHouse.Create(new Vector3(0f, 0f, 0f), Options());
                sw.Stop();
                if (i > 0) made.Add(sw.Elapsed.TotalMilliseconds);
                if (d != null) Object.DestroyImmediate(d.gameObject);
            }
            sb.Append("## One house, 100 times\n\n| | median (ms) | P95 (ms) |\n|---|---|---|\n");
            sb.Append($"| 2.43.1 HouseOps.Create (objects, meshes) | {Ms(P(old, 0.5f))} | {Ms(P(old, 0.95f))} |\n");
            sb.Append($"| 3.0 plan only (PlanHouse.Generate: layout, plan, check) | {Ms(P(gen, 0.5f))} | {Ms(P(gen, 0.95f))} |\n");
            sb.Append($"| 3.0 into the scene (PlanHouse.Create: plan, object, mesh, colliders) | {Ms(P(made, 0.5f))} | {Ms(P(made, 0.95f))} |\n\n");
        }

        static (int objects, int renderers, int colliders, int meshes, long meshBytes) Count()
        {
            var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var mc = Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var meshes = new HashSet<Mesh>(filters.Select(f => f.sharedMesh).Concat(mc.Select(c => c.sharedMesh)).Where(m => m != null));
            return (Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                meshes.Count, meshes.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)));
        }

        static Vector3 At(int i) { int side = 60; return new Vector3(i % side * 20f, 0f, i / side * 20f); }

        static double oldPerHouse = -1;

        static void Many(StringBuilder sb, int n)
        {
            if (n == 100) sb.Append("## The same house many times\n\n| system | houses | made in (s) | per house (ms) | objects | renderers | colliders | meshes | mesh memory (MB) | scene file (MB) | save (s) | open (s) | memory after open (MB) |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
            Row(sb, "3.0", n, i => { var d = PlanHouse.Create(At(i), Options()); return d != null; });
            // 2.43 at 3000 only if 1000 took less than 10 min
            if (n < 3000 || oldPerHouse > 0 && oldPerHouse * n < 1200000)
                Row(sb, "2.43.1", n, i => HouseOps.Create(At(i), 11f, 9f, 2, 0.2f, Theme, HouseSide.MinusZ) != null, old: true);
            else sb.Append($"| 2.43.1 | {n} | not run (would take over 20 min: {Ms(oldPerHouse)} ms a house) | | | | | | | | | | |\n");
        }

        static void Row(StringBuilder sb, string system, int n, System.Func<int, bool> make, bool old = false)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.GC.Collect();
            var sw = Stopwatch.StartNew();
            int ok = 0;
            for (int i = 0; i < n; i++) if (make(i)) ok++;
            double s = sw.Elapsed.TotalSeconds;
            if (old) oldPerHouse = s * 1000.0 / n;
            var (objects, renderers, colliders, meshes, bytes) = Count();
            string path = $"Assets/__BBBenchM5_{system}_{n}.unity";
            sw.Restart();
            EditorSceneManager.SaveScene(scene, path);
            double save = sw.Elapsed.TotalSeconds;
            double size = new FileInfo(path).Length / 1048576.0;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            System.GC.Collect();
            sw.Restart();
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            // a 3.0 building makes its mesh when it is first shown or built: build them all, as opening and looking does
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None)) PlanMeshes.Build(d);
            double open = sw.Elapsed.TotalSeconds;
            double ram = Profiler.GetTotalAllocatedMemoryLong() / 1048576.0;
            sb.Append($"| {system} | {ok}/{n} | {Ms(s)} | {Ms(s * 1000.0 / n)} | {objects} | {renderers} | {colliders} | {meshes} | {Ms(bytes / 1048576.0)} | {Ms(size)} | {Ms(save)} | {Ms(open)} | {Ms(ram)} |\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(path);
        }

        static void Seeds(StringBuilder sb)
        {
            sb.Append("\n## 3.0 with another seed each\n\n| houses | made in (s) | per house (ms) | layouts | objects | meshes | mesh memory (MB) |\n|---|---|---|---|---|---|---|\n");
            foreach (int n in new[] { 100, 1000 })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var layouts = new HashSet<string>();
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < n; i++)
                {
                    var d = PlanHouse.Create(At(i), Options(i + 1));
                    if (d != null && i < 200) layouts.Add(PlanHouseTests.Geometry(d.Plan));
                }
                double s = sw.Elapsed.TotalSeconds;
                var (objects, _, _, meshes, bytes) = Count();
                sb.Append($"| {n} | {Ms(s)} | {Ms(s * 1000.0 / n)} | {layouts.Count} of the first {Mathf.Min(n, 200)} | {objects} | {meshes} | {Ms(bytes / 1048576.0)} |\n");
            }
        }

        static void Drag(StringBuilder sb)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var o = HouseOptions.Box(14f, 10f, 2, Theme);
            var d = PlanHouse.Create(Vector3.zero, o);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            int wi = d.Plan.walls.FindIndex(w => !w.closed && w.level == d.Plan.levels[0].id);
            var moves = new List<double>();
            var ups = new List<double>();
            var sw = new Stopwatch();
            for (int drag = 0; drag < 13; drag++)
            {
                var pd = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = wi, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = new Vector3(0f, 1f, 0f) });
                float sign = drag % 2 == 0 ? 1f : -1f;
                for (int k = 1; k <= 30; k++)
                {
                    sw.Restart();
                    pd.Move(new Vector2(0.01f * k * sign, 0.01f * k * sign), false);
                    pd.Show();
                    sw.Stop();
                    if (drag > 0) moves.Add(sw.Elapsed.TotalMilliseconds);
                }
                sw.Restart();
                pd.Commit();
                sw.Stop();
                if (drag > 0) ups.Add(sw.Elapsed.TotalMilliseconds);
            }
            // 2.43: the same wall moved and its house made again where it changed
            var h = HouseOps.Create(new Vector3(100f, 0f, 0f), 14f, 9.9f, 2, 0.2f, Theme, HouseSide.MinusZ);
            var oldUps = new List<double>();
            var wall = h.GetComponentsInChildren<BuilderWall>().First();
            for (int i = 0; i < 13; i++)
            {
                Undo.RecordObject(wall, "Move");
                var pts = wall.points;
                var q = pts[0];
                q.position += new Vector2(i % 2 == 0 ? 0.1f : -0.1f, 0f);
                pts[0] = q;
                sw.Restart();
                BuilderSystem.Refresh(wall, true);
                sw.Stop();
                if (i > 0) oldUps.Add(sw.Elapsed.TotalMilliseconds);
            }
            sb.Append("\n## Dragging a wall of a full house (14 x 10 m, 2 storeys)\n\n| | each move P95 (ms) | MouseUp median (ms) | MouseUp P95 (ms) |\n|---|---|---|---|\n");
            sb.Append($"| 3.0 (a partition by its side: preview each move, plan, mesh and colliders on MouseUp) | {Ms(P(moves, 0.95f))} | {Ms(P(ups, 0.5f))} | {Ms(P(ups, 0.95f))} |\n");
            sb.Append($"| 2.43.1 (a wall's corner moved, the wall made again) | - | {Ms(P(oldUps, 0.5f))} | {Ms(P(oldUps, 0.95f))} |\n\n");
            sb.Append("Scene View FPS at 3000 houses, GRD on and off: to be measured with the window (GUI), as decided.\n");
        }
    }
}
