using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.4f (run by name): an array benchmark building, 6 storeys of 30 x 12 m, every side of every storey a FillWall row of
    /// windows (one window and its array a side): its build, the arrays' spacing changed (commit), a window of a row dragged,
    /// picking on it, Undo and Redo.
    /// </summary>
    [Explicit]
    public class PlanArrayBenchM94f
    {
        static string Ms(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
        static double P(List<double> l, double q) { var s = l.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[Mathf.Clamp(Mathf.CeilToInt((float)(s.Count * q)) - 1, 0, s.Count - 1)]; }

        [Test, Timeout(3600000)]
        public void ArrayBuilding()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Undo.ClearAll();
            var made = new List<GameObject>();
            var sb = new StringBuilder("# M9.4f: an array benchmark building\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode. 6 storeys of 30 x 12 m; each side of each storey one window (1.2 x 1.2 m) and a FillWall array of it, 2 m spacing, 1 m margins.\n\n");
            var d = PlanStairsTests.House(made, 0f, 30f, 12f, 6);
            var windows = new List<PartId>();
            var arrays = new List<PartId>();
            var sw = Stopwatch.StartNew();
            Assert.IsTrue(PlanFields.Commit(d, "Windows", q =>
            {
                foreach (var w in q.walls)
                    for (int k = 0; k < w.corners.Count; k++)
                    {
                        var win = BuildingPlanOps.AddOpening(q, w.id, w.corners[k].edge, 2f, 1.2f, 1.2f, 0.9f, OpeningKind.Window);
                        windows.Add(win);
                        var arr = BuildingPlanOps.AddArray(q, new[] { win }, 4, Vector3.zero);
                        var a = BuildingPlanOps.Array(q, arr);
                        a.type = ArrayType.FillWall; a.fitByCount = false; a.startMargin = a.endMargin = 1f; a.spacing = 2f;
                        arrays.Add(arr);
                    }
            }));
            PlanMeshes.Build(d);
            double first = sw.Elapsed.TotalMilliseconds;
            var resolved = PlanArrays.Resolved(d);
            var mesh = d.GetComponent<MeshFilter>().sharedMesh;
            int cells = PlanMeshes.CellsOf(d).Count;
            sb.Append($"- Made and built: {first:0} ms; {windows.Count} windows set, {resolved.openings.Count} openings after the arrays; the building's mesh {mesh.vertexCount:N0} vertices, {cells} array cells.\n");

            var rows = new List<(string name, List<double> ms, double target)>();
            List<double> Run(string name, double target, int n, Action<int> step)
            {
                var l = new List<double>();
                for (int i = 0; i < n + 3; i++) { var t = Stopwatch.StartNew(); step(i); if (i >= 3) l.Add(t.Elapsed.TotalMilliseconds); }
                rows.Add((name, l, target));
                return l;
            }
            Run("Spacing changed, all 24 arrays (commit)", 100.0, 20, i =>
            {
                float s = 2f + (i % 2 == 0 ? 0.25f : 0f);
                Undo.IncrementCurrentGroup();
                PlanFields.Commit(d, "Spacing", q => { foreach (var arr in arrays) BuildingPlanOps.Array(q, arr).spacing = s; });
            });
            Run("Spacing changed, one array (commit)", 16.7, 20, i =>
            {
                float s = 2f + (i % 2 == 0 ? 0.25f : 0f);
                Undo.IncrementCurrentGroup();
                PlanFields.Commit(d, "Spacing", q => { BuildingPlanOps.Array(q, arrays[0]).spacing = s; });
            });
            int oi = d.Plan.openings.FindIndex(o => o.id == windows[0]);
            int ow = d.Plan.walls.FindIndex(w => w.id == d.Plan.openings[oi].wall);
            var moves = new List<double>();
            var ups = new List<double>();
            for (int drag = 0; drag < 10; drag++)
            {
                var pd = new PlanDrag(d, new PlanTarget { kind = DragKind.Opening, wall = ow, edge = 0, corner = -1, opening = oi, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
                float sign = drag % 2 == 0 ? 1f : -1f;
                for (int k = 1; k <= 20; k++) { var t = Stopwatch.StartNew(); pd.Move(new Vector2(0.005f * k * sign, 0f), false); pd.Show(); moves.Add(t.Elapsed.TotalMilliseconds); }
                Undo.IncrementCurrentGroup();
                var u = Stopwatch.StartNew(); pd.Commit(); ups.Add(u.Elapsed.TotalMilliseconds);
            }
            rows.Add(("A row's window dragged: each move", moves, 5.0));
            rows.Add(("A row's window dragged: MouseUp", ups, 16.7));
            var b = d.GetComponent<MeshRenderer>().bounds;
            var rnd = new System.Random(7);
            int hits = 0;
            Run("Picking (rays at the building)", 1.0, 400, i =>
            {
                var at = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (float)rnd.NextDouble()), Mathf.Lerp(b.min.y, b.max.y, (float)rnd.NextDouble()), b.min.z - 20f);
                if (PlanPicking.Pick(new Ray(at, Vector3.forward), null, out _, out _, out _)) hits++;
            });
            Run("Undo (a commit)", 100.0, 10, i => Undo.PerformUndo());
            Run("Redo (a commit)", 100.0, 10, i => Undo.PerformRedo());

            sb.Append($"- Picking hit {hits} of 403 rays (some pass through the windows' holes or beside the building).\n\n");
            sb.Append("| Operation | Steps | Median ms | P95 ms | Max ms | P95 within target |\n|---|---:|---:|---:|---:|---|\n");
            foreach (var (name, ms, target) in rows)
                sb.Append($"| {name} | {ms.Count} | {Ms(P(ms, 0.5))} | {Ms(P(ms, 0.95))} | {Ms(ms.Max())} | {(P(ms, 0.95) <= target ? "yes" : "**no**")} ({target} ms) |\n");
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94f-array.md", sb.ToString());
            UnityEngine.Debug.Log(sb.ToString());
            foreach (var g in made) if (g) UnityEngine.Object.DestroyImmediate(g);
            Undo.ClearAll();
        }
    }
}
