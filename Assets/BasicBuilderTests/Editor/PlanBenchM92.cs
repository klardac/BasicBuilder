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
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.2 (run by name): editing one 3.0 house in a scene of 3000 (generated 11 x 9 m, 2 storeys, themed): picking, the
    /// first press and a wall drag, an opening drag, an Inspector slider, MouseUp, Undo/Redo, array and cutter edits; each
    /// step's managed memory and garbage collections. Targets P95: picking 1 ms, drag 5 ms, MouseUp 16.7 ms, Undo/Redo 100 ms.
    /// </summary>
    [Explicit]
    public class PlanBenchM92
    {
        static string Out => Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m92-bench.md";
        static string Ms(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
        static double P(List<double> l, double q) { var s = l.OrderBy(x => x).ToList(); return s.Count == 0 ? 0 : s[Mathf.Clamp(Mathf.CeilToInt((float)(s.Count * q)) - 1, 0, s.Count - 1)]; }

        /// <summary>One operation's timings, with the garbage collections and managed memory taken in its steps.</summary>
        sealed class Op
        {
            public readonly string name; public readonly double target;
            public readonly List<double> ms = new List<double>();
            public int collections; public long bytes; public int clean;
            // M9.4d: where its time goes (PlanTiming's steps, summed over its timed steps)
            public readonly Dictionary<string, double> split = new Dictionary<string, double>();
            public Op(string name, double target) { this.name = name; this.target = target; }
            public void Time(Action a)
            {
                int gc = GC.CollectionCount(0);
                PlanTiming.Ms.Clear(); PlanTiming.On = true;
                long before = Profiler.GetMonoUsedSizeLong();
                var sw = Stopwatch.StartNew();
                try { a(); }
                finally { sw.Stop(); PlanTiming.On = false; }
                ms.Add(sw.Elapsed.TotalMilliseconds);
                if (GC.CollectionCount(0) != gc) collections++;
                else { bytes += Math.Max(0, Profiler.GetMonoUsedSizeLong() - before); clean++; }
                foreach (var kv in PlanTiming.Ms) { split.TryGetValue(kv.Key, out var had); split[kv.Key] = had + kv.Value; }
            }
            public string Row() => $"| {name} | {ms.Count} | {Ms(P(ms, 0.5))} | {Ms(P(ms, 0.95))} | {Ms(P(ms, 0.99))} | {Ms(ms.Max())} | {(target > 0 ? (P(ms, 0.95) <= target ? "yes" : "**no**") + $" ({target} ms)" : "-")} | {collections} | {(clean > 0 ? bytes / clean / 1024.0 : 0):0.0} |";
            public string Split() => split.Count == 0 ? null : $"- {name}: " + string.Join(", ", split.OrderByDescending(kv => kv.Value).Take(10).Select(kv => $"{kv.Key} {kv.Value / ms.Count:0.00} ms"));
        }

        [Test, Timeout(14400000)]
        public void Editing3000Houses()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Undo.ClearAll();
            const int n = 3000;
            var theme = AssetDatabase.FindAssets("t:BuildingTheme").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<BuildingTheme>).FirstOrDefault();
            var houses = new List<BuildingData>();
            int side = Mathf.CeilToInt(Mathf.Sqrt(n));
            var made = Stopwatch.StartNew();
            for (int i = 0; i < n; i++)
            {
                var d = PlanHouse.Create(new Vector3(i % side * 18f, 0f, i / side * 16f), HouseOptions.Box(11f, 9f, 2, theme, HouseSide.MinusZ), "House " + i);
                PlanMeshes.Build(d);
                houses.Add(d);
            }
            double built = made.Elapsed.TotalSeconds;
            Undo.ClearAll();
            var h = houses[n / 2 + side / 2]; // in the middle
            var ops = new List<Op>();

            // picking: a ray at a random point of a random wall's outer face, from 20 m out
            var pick = new Op("Picking (3000 houses, ray from 20 m)", 1.0);
            var rnd = new System.Random(1);
            int hits = 0;
            var misses = new List<string>();
            for (int k = 0; k < 400; k++)
            {
                var d = houses[rnd.Next(n)];
                var r = d.GetComponent<MeshRenderer>().bounds;
                var at = new Vector3(Mathf.Lerp(r.min.x, r.max.x, (float)rnd.NextDouble()), 1.5f, r.min.z - 0.01f);
                var ray = new Ray(at + new Vector3(0f, 8f, -20f), (at - (at + new Vector3(0f, 8f, -20f))).normalized);
                bool hit = false;
                pick.Time(() => hit = PlanPicking.Pick(ray, null, out _, out _, out _));
                if (hit) hits++;
                else
                {
                    // M9.4c: a miss checked against every house, by its own geometry and its holes
                    var by = houses.Find(x => PlanPicking.Raycast(x, ray, out _, out _, out _, out _) || PlanPicking.Hole(x, ray, out _, out _, out _));
                    misses.Add(by != null ? $"MISSED {by.name} (a surface is there)" : $"nothing there: the ray passes {(at.x < r.min.x + 0.6f || at.x > r.max.x - 0.6f ? "beside the walls, under the roof's overhang" : "through the house")} (x {at.x - r.min.x:0.00} m of {r.size.x:0.00})");
                }
            }
            ops.Add(pick);

            // a wall: the first press (a new drag, its first move) and then the moves of 60 drags of 30 moves, and MouseUp
            int wi = h.Plan.walls.FindIndex(w => !w.closed && w.level == h.Plan.levels[0].id);
            if (wi < 0) wi = 0;
            var first = new Op("Wall: first press + first move", 5.0);
            var move = new Op("Wall drag: each move (with preview)", 5.0);
            var up = new Op("Wall: MouseUp", 16.7);
            for (int drag = 0; drag < 70; drag++)
            {
                PlanDrag pd = null;
                float sign = drag % 2 == 0 ? 1f : -1f;
                var target = new PlanTarget { kind = DragKind.Edge, wall = wi, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = new Vector3(0f, 1f, 0f) };
                Action press = () => { pd = new PlanDrag(h, target); pd.Move(new Vector2(0.01f * sign, 0.01f * sign), false); pd.Show(); };
                if (drag >= 10) first.Time(press); else press();
                for (int k = 2; k <= 30; k++)
                {
                    var to = new Vector2(0.01f * k * sign, 0.01f * k * sign);
                    if (drag >= 10) move.Time(() => { pd.Move(to, false); pd.Show(); }); else { pd.Move(to, false); pd.Show(); }
                }
                Undo.IncrementCurrentGroup();
                if (drag >= 10) up.Time(() => pd.Commit()); else pd.Commit();
            }
            ops.Add(first); ops.Add(move); ops.Add(up);

            // Undo / Redo of those drags
            var undo = new Op("Undo (a wall drag)", 100.0);
            var redo = new Op("Redo (a wall drag)", 100.0);
            for (int k = 0; k < 20; k++) undo.Time(() => Undo.PerformUndo());
            for (int k = 0; k < 20; k++) redo.Time(() => Undo.PerformRedo());
            ops.Add(undo); ops.Add(redo);

            // an opening slid along its wall
            int oi = h.Plan.openings.FindIndex(o => true);
            if (oi >= 0)
            {
                var o = h.Plan.openings[oi];
                int ow = h.Plan.walls.FindIndex(w => w.id == o.wall);
                var omove = new Op("Opening drag: each move", 5.0);
                var oup = new Op("Opening: MouseUp", 16.7);
                for (int drag = 0; drag < 40; drag++)
                {
                    float sign = drag % 2 == 0 ? 1f : -1f;
                    var pd = new PlanDrag(h, new PlanTarget { kind = DragKind.Opening, wall = ow, edge = 0, corner = -1, opening = oi, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
                    for (int k = 1; k <= 20; k++)
                    {
                        var to = new Vector2(0.005f * k * sign, 0f);
                        if (drag >= 5) omove.Time(() => { pd.Move(to, false); pd.Show(); }); else { pd.Move(to, false); pd.Show(); }
                    }
                    Undo.IncrementCurrentGroup();
                    if (drag >= 5) oup.Time(() => pd.Commit()); else pd.Commit();
                }
                ops.Add(omove); ops.Add(oup);
            }

            // an Inspector slider: wall thickness dragged (a preview each step), then let go
            var slide = new Op("Inspector slider: each step", 5.0);
            var slideUp = new Op("Inspector slider: let go", 16.7);
            var wid = h.Plan.walls[0].id;
            float was = h.Plan.walls[0].thickness;
            for (int drag = 0; drag < 30; drag++)
            {
                for (int k = 1; k <= 20; k++)
                {
                    float v = was + k * 0.002f * (drag % 2 == 0 ? 1 : -1);
                    Action step = () => PlanFields.Drag.Move(h, "Thickness", q => q.walls[0].thickness = v, PartKind.Wall, 0, wid);
                    if (drag >= 5) slide.Time(step); else step();
                }
                Undo.IncrementCurrentGroup();
                if (drag >= 5) slideUp.Time(() => PlanFields.Drag.Commit()); else PlanFields.Drag.Commit();
            }
            ops.Add(slide); ops.Add(slideUp);

            // an array: a Linear row of one of the house's openings, its count changed
            if (oi >= 0)
            {
                Undo.IncrementCurrentGroup();
                var arr = PlanInspector.MakeArray(h, h.Plan.openings[oi].id, ArrayType.Linear);
                if (!arr.IsNone)
                {
                    var count = new Op("Array: count changed (commit)", 16.7);
                    for (int k = 0; k < 30; k++)
                    {
                        int c = 2 + k % 2;
                        Undo.IncrementCurrentGroup();
                        count.Time(() => PlanFields.Commit(h, "Count", q => q.arrays.First(a => a.id == arr).countX = c));
                    }
                    ops.Add(count);
                }
            }

            // a cutter: dragged by its handle (a preview each move), then let go
            var cid = PartId.None;
            Undo.IncrementCurrentGroup();
            var hb = h.GetComponent<MeshRenderer>().bounds;
            PlanFields.Commit(h, "Cutter", q => cid = BuildingPlanOps.AddCutter(q, q.levels[0].id, new PlanCutter
            {
                position = h.transform.InverseTransformPoint(new Vector3(hb.center.x, 1.5f, hb.min.z + 0.1f)), size = new Vector3(0.8f, 0.8f, 1f),
            }));
            if (!cid.IsNone)
            {
                var cmove = new Op("Cutter drag: each move (preview)", 5.0);
                var cup = new Op("Cutter: let go", 16.7);
                for (int drag = 0; drag < 30; drag++)
                {
                    var c = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(BuildingPlanOps.Cutter(h.Plan, cid)));
                    float sign = drag % 2 == 0 ? 1f : -1f;
                    for (int k = 1; k <= 20; k++)
                    {
                        c.position += new Vector3(0.01f * sign, 0f, 0f);
                        if (drag >= 5) cmove.Time(() => PlanMeshes.PreviewCutter(h, c)); else PlanMeshes.PreviewCutter(h, c);
                    }
                    Undo.IncrementCurrentGroup();
                    var to = c.position;
                    Action commit = () => { PlanFields.Commit(h, "Move Cutter", q => BuildingPlanOps.Cutter(q, cid).position = to); PlanMeshes.EndPreview(h); };
                    if (drag >= 5) cup.Time(commit); else commit();
                }
                ops.Add(cmove); ops.Add(cup);
            }

            var sb = new StringBuilder("# M9.2 editing in a scene of 3000 houses\n\n");
            sb.Append($"Unity {Application.unityVersion}, {SystemInfo.processorType}, editor batch mode (EditMode test; no Scene View drawing, so each figure is the editing code alone). ");
            sb.Append($"{n} generated 3.0 houses, 11 x 9 m, 2 storeys, theme {(theme != null ? theme.name : "none")}, built in {built:0.0} s; one in the middle edited. Picking hit {hits} of 400 rays{(misses.Count > 0 ? ": " + string.Join("; ", misses) : "")}.\n\n");
            sb.Append("Heap KB: the managed heap's growth a step, mean over the steps with no collection (Profiler.GetMonoUsedSizeLong; approximate: Unity's Mono gives no exact count per thread, GC.GetAllocatedBytesForCurrentThread reads 0). The exact allocation is in m94d-alloc.md (Unity's GC Allocated In Frame counter). GC: steps a collection ran in.\n\n");
            sb.Append("| Operation | Steps | Median ms | P95 ms | P99 ms | Max ms | P95 within target | GC | Heap KB a step |\n|---|---:|---:|---:|---:|---:|---|---:|---:|\n");
            foreach (var op in ops) sb.Append(op.Row()).Append('\n');
            sb.Append("\nWhere a step goes (PlanTiming's scopes, a step's mean; nested scopes are inside their parents, so they do not add up):\n\n");
            foreach (var op in ops) if (op.Split() is string s) sb.Append(s).Append('\n');
            sb.Append("\nNot measured here: the Scene View's FPS with the Building Manager open (it needs the windowed editor).\n");
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
            Undo.ClearAll();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
