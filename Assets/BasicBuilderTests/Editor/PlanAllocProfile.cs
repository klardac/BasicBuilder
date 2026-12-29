using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.4d (run by name): a step recorded by the editor's Profiler, one a frame; each "BB ..." marker's time and GC.Alloc
    /// (with what is under it) and the biggest allocating samples under it, from the Profiler's hierarchy.
    /// </summary>
    [Explicit]
    public class PlanAllocProfile
    {
        readonly StringBuilder sb = new StringBuilder("# M9.4d: where editing allocates (the editor's Profiler, markers)\n\n");

        IEnumerator Record(string name, int frames, Action step)
        {
            for (int i = 0; i < 3; i++) { step(); yield return null; }
            ProfilerDriver.ClearAllFrames();
            ProfilerDriver.profileEditor = true;
            ProfilerDriver.enabled = true;
            yield return null;
            int first = -1;
            for (int i = 0; i < frames; i++) { step(); yield return null; }
            yield return null;
            ProfilerDriver.enabled = false;
            first = ProfilerDriver.firstFrameIndex;
            int last = ProfilerDriver.lastFrameIndex;
            var gc = new Dictionary<string, double>();
            var ms = new Dictionary<string, double>();
            var calls = new Dictionary<string, double>();
            int counted = 0;
            var kids = new List<int>();
            for (int f = first; f <= last && f >= 0; f++)
            {
                using (var v = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnGcMemory, false))
                {
                    if (v == null || !v.valid) continue;
                    bool any = false;
                    void Walk(int id, string under)
                    {
                        var children = new List<int>();
                        v.GetItemChildren(id, children);
                        foreach (int c in children)
                        {
                            string n = v.GetItemName(c);
                            string at = n.StartsWith("BB ") ? n : under;
                            if (n.StartsWith("BB ") || under != null)
                            {
                                string key = n.StartsWith("BB ") ? n : under + " > " + n;
                                if (n.StartsWith("BB ")) any = true;
                                gc.TryGetValue(key, out double g); gc[key] = g + v.GetItemColumnDataAsFloat(c, HierarchyFrameDataView.columnGcMemory);
                                ms.TryGetValue(key, out double t); ms[key] = t + v.GetItemColumnDataAsFloat(c, HierarchyFrameDataView.columnTotalTime);
                                calls.TryGetValue(key, out double k); calls[key] = k + v.GetItemColumnDataAsFloat(c, HierarchyFrameDataView.columnCalls);
                            }
                            Walk(c, at);
                        }
                    }
                    Walk(v.GetRootItemID(), null);
                    if (any) counted++;
                }
            }
            sb.Append($"## {name}\n\n{counted} frames with the step (of {last - first + 1} recorded). A frame's mean; a marker's GC includes what is under it.\n\n| Sample | ms | KB | calls |\n|---|---:|---:|---:|\n");
            foreach (var kv in gc.OrderByDescending(x => x.Value).Take(40))
                if (counted > 0) sb.Append($"| {kv.Key} | {ms[kv.Key] / counted:0.000} | {kv.Value / counted / 1024.0:0.0} | {calls[kv.Key] / counted:0} |\n");
            sb.Append('\n');
        }

        [UnityTest]
        public IEnumerator WhereEditingAllocates()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var h = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2, null, HouseSide.MinusZ), "House");
            PlanMeshes.Build(h);
            var plan = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(h.Plan));
            var mb = new MeshBuilder { keepPrimitives = false };
            var spec = PlanGeometry.Spec(plan, 0);
            yield return Record("WallMesher.Build (wall 0)", 30, () => { mb.Clear(); WallMesher.Build(mb, spec); });

            int oi = h.Plan.openings.FindIndex(o => true);
            int ow = h.Plan.walls.FindIndex(w => w.id == h.Plan.openings[oi].wall);
            var pd = new PlanDrag(h, new PlanTarget { kind = DragKind.Opening, wall = ow, edge = 0, corner = -1, opening = oi, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
            int k = 0;
            yield return Record("Opening drag: each move", 30, () => { k++; pd.Move(new Vector2(0.005f * (k % 40 < 20 ? k % 20 : 20 - k % 20), 0f), false); pd.Show(); });
            pd.Cancel();

            var wd = new PlanDrag(h, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
            k = 0;
            yield return Record("Wall drag: each move", 30, () => { using (PlanTiming.Mark("step")) { k++; wd.Move(new Vector2(0f, 0.005f * (k % 40 < 20 ? k % 20 : 20 - k % 20)), false); wd.Show(); } });
            wd.Cancel();

            var wid = h.Plan.walls[0].id;
            float was = h.Plan.walls[0].thickness;
            k = 0;
            GUIUtility.hotControl = 4242; // the slider held, as in a real drag (else PlanFields.Drag.Poll lets go between frames)
            yield return Record("Inspector slider: each step", 30, () => { using (PlanTiming.Mark("step")) { k++; float v = was + 0.002f * (k % 20); PlanFields.Drag.Move(h, "Thickness", q => q.walls[0].thickness = v, PartKind.Wall, 0, wid); } });
            GUIUtility.hotControl = 0;
            PlanFields.Drag.Cancel();

            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94d-profile.md", sb.ToString());
            Debug.Log(sb.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
