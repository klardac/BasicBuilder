using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.3 bench (Explicit): a building with a 40 x 25 grid array of one column (1000 columns) and one with 100 box cutters
    /// in its walls; what a local change costs: an edit committed and the building made again (Commit + Build), its P50 / P95
    /// over repeats, the cuts made, the GameObjects.
    /// </summary>
    [Explicit]
    public class PlanBenchM73
    {
        static readonly string Out = Path.GetFullPath(Path.Combine(Application.dataPath, "../../BB3-results/m73-bench.md"));
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        static (double p50, double p95) Time(int n, System.Action act)
        {
            var l = new List<double>();
            var sw = new Stopwatch();
            for (int i = 0; i < n; i++) { sw.Restart(); act(); sw.Stop(); l.Add(sw.Elapsed.TotalMilliseconds); }
            l.Sort();
            return (l[l.Count / 2], l[Mathf.Clamp(Mathf.CeilToInt(l.Count * 0.95f) - 1, 0, l.Count - 1)]);
        }

        static int Objects() => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        [Test]
        public void ArraysAndCutters_LocalEdits()
        {
            var sb = new StringBuilder("# M7.3 bench: 1000-column array, 100 cutters (batch, warm)\n\n| Case | P50 ms | P95 ms | Note |\n|---|---|---|---|\n");
            void Row(string what, (double p50, double p95) t, string note = "") => sb.Append($"| {what} | {t.p50:0.00} | {t.p95:0.00} | {note} |\n");

            // ---- 1000 columns: one source, a 40 x 25 grid array
            int objects0 = Objects();
            var a = PlanStairsTests.House(made, 0f, 40f, 30f, 1);
            var col = PartId.None;
            PlanEdits.Edit(a, "Column", q => !(col = BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(1f, 1f), ColumnOps.Settings(ColumnSection.Round, ColumnPreset.Classical))).IsNone);
            var arr = PartId.None;
            var sw = Stopwatch.StartNew();
            PlanFields.Commit(a, "Array", q =>
            {
                arr = BuildingPlanOps.AddArray(q, new[] { col }, 40, new Vector3(0.95f, 0f, 0f));
                var x = BuildingPlanOps.Array(q, arr); x.type = ArrayType.Grid; x.countY = 25; x.secondStep = new Vector3(0f, 0f, 1.1f);
            });
            sw.Stop();
            int columns = PlanArrays.Resolved(a).columns.Count;
            sb.Append($"Array made ({columns} columns): {sw.Elapsed.TotalMilliseconds:0.0} ms; GameObjects added for the whole building: {Objects() - objects0}; vertices {a.GetComponent<MeshFilter>().sharedMesh.vertexCount}.\n\n");
            float w = 0.4f;
            Row("1000 columns: the source's width (all 1000 made again)", Time(6, () => { w = w == 0.4f ? 0.42f : 0.4f; float v = w; PlanFields.Commit(a, "Width", q => BuildingPlanOps.Column(q, col).width = v); }));
            int wall = 0;
            float t = 0.2f;
            PlanTiming.Ms.Clear(); PlanTiming.On = true;
            Row("1000 columns: a wall's thickness (copies kept)", Time(10, () => { t += 0.001f; float v = t; PlanFields.Commit(a, "Thickness", q => q.walls[wall].thickness = v); }));
            PlanTiming.On = false;
            sb.Append("\nWhere a wall's edit goes (10 edits, ms in all): ").Append(string.Join(", ", PlanTiming.Ms.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value:0}"))).Append("\n\n");
            int count = 25;
            Row("1000 columns: one more row (25 to 26)", Time(6, () => { count = count == 25 ? 26 : 25; int v = count; PlanFields.Commit(a, "Rows", q => BuildingPlanOps.Array(q, arr).countY = v); }));
            // the source dragged: a preview a frame (the copies as they were), then let go (its edit and the building made)
            var preview = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(a.Plan));
            Row("1000 columns: the source dragged (a frame)", Time(20, () => { BuildingPlanOps.Column(preview, col).position.x += 0.01f; PlanMeshes.Preview(a, preview, PartKind.Column, -1, col); }));
            float px = BuildingPlanOps.Column(a.Plan, col).position.x;
            Row("1000 columns: the source let go (mouse up)", Time(5, () =>
            {
                px += 0.01f; float v = px;
                PlanEdits.Edit(a, "Move", q => { BuildingPlanOps.Column(q, col).position.x = v; return true; });
                PlanMeshes.EndPreview(a);
            }));
            sb.Append($"\nCells shown: {PlanMeshes.CellsOf(a).Count}, meshes: {PlanMeshes.CellsOf(a).Select(u => u.cell.mesh).Distinct().Count()}; the building's own mesh: {a.GetComponent<MeshFilter>().sharedMesh.vertexCount} vertices; GameObjects added: {Objects() - objects0}.\n\n");

            // ---- 100 cutters in the walls of a 100 x 10 room: a 1 m box every 2 m, each cutting its wall
            var b = PlanStairsTests.House(made, 0f, 100f, 10f, 1);
            sw.Restart();
            PlanFields.Commit(b, "Cutters", q =>
            {
                var lid = q.levels[0].id;
                for (int k = 0; k < 50; k++)
                {
                    BuildingPlanOps.AddCutter(q, lid, new PlanCutter { position = new Vector3(1f + 2f * k, 1.2f, 0f), size = new Vector3(0.8f, 1f, 0.6f), targetMode = CutTargetMode.AllWalls });
                    BuildingPlanOps.AddCutter(q, lid, new PlanCutter { position = new Vector3(1f + 2f * k, 1.2f, 10f), size = new Vector3(0.8f, 1f, 0.6f), targetMode = CutTargetMode.AllWalls });
                }
            });
            sw.Stop();
            sb.Append($"\n100 cutters made and cut: {sw.Elapsed.TotalMilliseconds:0.0} ms (cuts made {PlanCutters.Made}).\n\n");
            var first = b.Plan.cutters[0].id;
            float x0 = 1f;
            int cuts = PlanCutters.Made;
            // a new place every time (no cut found made already), not selected: the whole wall cut again
            var move = Time(5, () => { x0 += 0.01f; float v = x0; PlanFields.Commit(b, "Move Cutter", q => BuildingPlanOps.Cutter(q, first).position.x = v); });
            Row("100 cutters in one closed wall: one moved, not selected (whole cut)", move, $"cuts per move: {(PlanCutters.Made - cuts) / 5.0:0.0}");

            // M7.3b: selected (the others' cut made on a worker thread), dragged (a preview a frame), let go (its edit)
            sw.Restart();
            PlanMeshes.Prepare(b, first);
            double main = sw.Elapsed.TotalMilliseconds;
            PlanMeshes.WaitPrepared();
            sw.Stop();
            sb.Append($"\nSelected: {main:0.0} ms on the main thread, the others' cut ready after {sw.Elapsed.TotalMilliseconds:0.0} ms (worker thread).\n\n");
            var dragged = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(BuildingPlanOps.Cutter(b.Plan, first)));
            cuts = PlanCutters.Made;
            PlanTiming.Ms.Clear(); PlanTiming.On = true;
            Row("100 cutters in one closed wall: dragged (a frame)", Time(20, () => { dragged.position.x += 0.01f; PlanMeshes.PreviewCutter(b, dragged); }), $"cuts a frame: {(PlanCutters.Made - cuts) / 20.0:0.0}");
            PlanTiming.On = false;
            sb.Append("\nWhere a drag frame goes (20 frames, ms in all): ").Append(string.Join(", ", PlanTiming.Ms.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value:0}"))).Append($"; the wall: {b.GetComponent<MeshFilter>().sharedMesh.vertexCount} vertices.\n\n");
            // how long a frame's cut takes to show (made on the worker thread, then the preview shown again)
            var late = new List<double>();
            for (int k = 0; k < 10; k++)
            {
                PlanMeshes.WaitPrepared();
                dragged.position.x += 0.01f;
                var watch0 = Stopwatch.StartNew();
                PlanMeshes.PreviewCutter(b, dragged);
                PlanMeshes.WaitPrepared();
                late.Add(watch0.Elapsed.TotalMilliseconds);
            }
            late.Sort();
            Row("100 cutters in one closed wall: a frame's cut shown after", (late[5], late[9]), "worker thread, the frames meanwhile show the last cut");
            cuts = PlanCutters.Made;
            Row("100 cutters in one closed wall: let go (mouse up)", Time(10, () =>
            {
                dragged.position.x += 0.01f;
                PlanMeshes.PreviewCutter(b, dragged);
                var at = dragged.position;
                // the edit and the preview ended, the last frame's cut maybe still in flight (then made here)
                PlanFields.Commit(b, "Move Cutter", q => BuildingPlanOps.Cutter(q, first).position = at);
                PlanMeshes.EndPreview(b);
            }), $"cuts: {(PlanCutters.Made - cuts) / 10.0:0.0} a drag (its last frame's)");
            var up = new List<double>();
            for (int k = 0; k < 10; k++)
            {
                dragged.position.x += 0.01f;
                PlanMeshes.PreviewCutter(b, dragged);
                PlanMeshes.WaitPrepared();
                var at = dragged.position;
                var watch = Stopwatch.StartNew();
                PlanFields.Commit(b, "Move Cutter", q => BuildingPlanOps.Cutter(q, first).position = at);
                PlanMeshes.EndPreview(b);
                up.Add(watch.Elapsed.TotalMilliseconds);
            }
            up.Sort();
            Row("100 cutters in one closed wall: mouse up alone (the last frame's cut made)", (up[5], up[9]));
            // let go within the first ~500 ms of selecting (the others' cut still on the worker thread): what the editor waits,
            // and nothing changed by the cuts landing after
            var early = new List<double>();
            bool same = true;
            for (int k = 0; k < 5; k++)
            {
                var id = b.Plan.cutters[20 + 7 * k].id; // another cutter each time: its others' cut not made before
                PlanMeshes.Prepare(b, id);
                var moved = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(BuildingPlanOps.Cutter(b.Plan, id)));
                moved.position.x += 0.01f;
                var watch = Stopwatch.StartNew();
                PlanMeshes.PreviewCutter(b, moved);
                var at = moved.position;
                PlanFields.Commit(b, "Move Cutter", q => BuildingPlanOps.Cutter(q, id).position = at);
                PlanMeshes.EndPreview(b);
                early.Add(watch.Elapsed.TotalMilliseconds);
                var shown = b.GetComponent<MeshFilter>().sharedMesh;
                int rev = b.Revision;
                PlanMeshes.WaitPrepared();
                same &= shown == b.GetComponent<MeshFilter>().sharedMesh && rev == b.Revision;
            }
            early.Sort();
            Row("100 cutters in one closed wall: drag let go before the others' cut is ready", (early[2], early[4]), $"the others' cut waited for at mouse up, it alone cut on it; the cuts landing later changed nothing: {same}");
            PlanMeshes.Prepare(b, PartId.None);

            // ---- 100 cutters over 10 walls of their own (10 each)
            var c = PlanStairsTests.House(made, 0f, 4f, 4f, 1);
            PlanFields.Commit(c, "Walls and cutters", q =>
            {
                var lid = q.levels[0].id;
                for (int k = 0; k < 10; k++)
                {
                    var wid = BuildingPlanOps.AddWall(q, lid, new[] { new Vector2(10f, 3f * k), new Vector2(30f, 3f * k) }, false, 0.2f);
                    for (int j = 0; j < 10; j++)
                        BuildingPlanOps.AddCutter(q, lid, new PlanCutter { position = new Vector3(11f + 2f * j, 1.2f, 3f * k), size = new Vector3(0.8f, 1f, 0.6f), targets = new List<PartId> { wid } });
                }
            });
            var one = c.Plan.cutters[0].id;
            float x1 = 11f;
            cuts = PlanCutters.Made;
            var move2 = Time(10, () => { x1 += 0.01f; float v = x1; PlanFields.Commit(c, "Move Cutter", q => BuildingPlanOps.Cutter(q, one).position.x = v); });
            Row("100 cutters over 10 walls: one moved", move2, $"cuts per move: {(PlanCutters.Made - cuts) / 10.0:0.0} (its wall with its 10 cutters)");
            cuts = PlanCutters.Made;
            float h = 0.2f;
            Row("100 cutters: the floor's thickness (no wall cut again)", Time(10, () => { h = h == 0.2f ? 0.21f : 0.2f; float v = h; PlanFields.Commit(b, "Floor", q => q.floors[0].thickness = v); }), $"cuts made: {PlanCutters.Made - cuts}");
            Row("100 cutters: build with nothing changed", Time(10, () => { b.Changed(); PlanMeshes.Build(b); }));
            File.WriteAllText(Out, sb.ToString());
            UnityEngine.Debug.Log(sb.ToString());
            Assert.AreEqual(1000, columns);
        }
    }
}
