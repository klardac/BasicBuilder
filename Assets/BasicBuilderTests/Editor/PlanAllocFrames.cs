using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.4d (run by name): the managed memory editing steps allocate, by Unity's own counters ("GC Allocated In Frame",
    /// "GC Allocation In Frame Count"): one step a frame, less what an idle frame of the test runner allocates.
    /// </summary>
    [Explicit]
    public class PlanAllocFrames
    {
        [UnityTest]
        public IEnumerator WhatEditingAllocates()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var houses = new List<BuildingData>();
            for (int i = 0; i < 100; i++)
            {
                var d = PlanHouse.Create(new Vector3(i % 10 * 18f, 0f, i / 10 * 16f), HouseOptions.Box(11f, 9f, 2, null, HouseSide.MinusZ), "House " + i);
                PlanMeshes.Build(d);
                houses.Add(d);
            }
            var h = houses[55];
            var bytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            var count = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count");
            var sb = new StringBuilder("# M9.4d: what editing allocates (Unity's GC Allocated In Frame counter)\n\n");
            sb.Append($"Unity {Application.unityVersion}, editor batch mode, 100 houses. One step a frame; the median of its frames less the median of idle frames (the test runner's own). Counter valid: {bytes.Valid && count.Valid}.\n\n");
            sb.Append("| Step | Frames | KB a step | Allocations a step |\n|---|---:|---:|---:|\n");
            double idleKb = 0, idleN = 0;
            var kb = new List<double>(); var n = new List<double>();
            IEnumerator Frames(string name, int frames, Action step)
            {
                kb.Clear(); n.Clear();
                for (int f = 0; f < frames + 2; f++)
                {
                    step?.Invoke();
                    yield return null;
                    if (f >= 2) { kb.Add(bytes.LastValue / 1024.0); n.Add(count.LastValue); }
                }
                double mk = kb.OrderBy(x => x).ElementAt(kb.Count / 2), mn = n.OrderBy(x => x).ElementAt(n.Count / 2);
                if (step == null) { idleKb = mk; idleN = mn; sb.Append($"| idle frame (subtracted below) | {frames} | {mk:0.0} | {mn:0} |\n"); }
                else sb.Append($"| {name} | {frames} | {Math.Max(0, mk - idleKb):0.0} | {Math.Max(0, mn - idleN):0} |\n");
            }
            yield return Frames("idle", 60, null);

            var ray = new Ray(h.GetComponent<MeshRenderer>().bounds.center + new Vector3(0f, 1f, -20f), Vector3.forward);
            yield return Frames("Picking", 60, () => PlanPicking.Pick(ray, null, out _, out _, out _));

            int oi = h.Plan.openings.FindIndex(o => true);
            int ow = h.Plan.walls.FindIndex(w => w.id == h.Plan.openings[oi].wall);
            var pd = new PlanDrag(h, new PlanTarget { kind = DragKind.Opening, wall = ow, edge = 0, corner = -1, opening = oi, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
            int k = 0;
            yield return Frames("Opening drag: each move", 60, () => { k++; pd.Move(new Vector2(0.005f * (k % 40 < 20 ? k % 20 : 20 - k % 20), 0f), false); pd.Show(); });
            pd.Cancel();

            var wd = new PlanDrag(h, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
            k = 0;
            yield return Frames("Wall drag: each move", 60, () => { k++; wd.Move(new Vector2(0f, 0.005f * (k % 40 < 20 ? k % 20 : 20 - k % 20)), false); wd.Show(); });
            wd.Cancel();

            var wid = h.Plan.walls[0].id;
            float was = h.Plan.walls[0].thickness;
            k = 0;
            GUIUtility.hotControl = 4242; // the slider held, as in a real drag (else PlanFields.Drag.Poll lets go between frames)
            yield return Frames("Inspector slider: each step", 60, () => { k++; float v = was + 0.002f * (k % 20); PlanFields.Drag.Move(h, "Thickness", q => q.walls[0].thickness = v, PartKind.Wall, 0, wid); });
            GUIUtility.hotControl = 0;
            PlanFields.Drag.Cancel();

            // the parts of a step, one a frame
            var plan = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(h.Plan));
            yield return Frames("- preview, nothing made again (combine, show)", 60, () => PlanMeshes.Preview(h, plan, PartKind.Floor, -1));
            PlanMeshes.EndPreview(h);
            var mb = new MeshBuilder { keepPrimitives = false };
            yield return Frames("- PlanGeometry.Spec (wall 0)", 60, () => PlanGeometry.Spec(plan, 0));
            var spec = PlanGeometry.Spec(plan, 0);
            yield return Frames("- WallMesher.Build (wall 0)", 60, () => { mb.Clear(); WallMesher.Build(mb, spec); });
            var o0 = plan.openings[oi];
            yield return Frames("- opening model (spec and mesh)", 60, () => { mb.Clear(); if (PlanGeometry.OpeningModel(plan, o0, out var at, out var turn) is OpeningModelSpec os) PlanGeometry.MeshOpeningModel(mb, os, at, turn); });
            yield return Frames("- BuildingPlanOps.Fits (wall 0)", 60, () => BuildingPlanOps.Fits(plan, 0, plan.walls[0].height, new List<int>()));
            yield return Frames("- BuildingPlanOps.Validate", 60, () => BuildingPlanOps.Validate(plan));
            yield return Frames("- the plan copied (JSON)", 60, () => JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(plan)));

            bytes.Dispose(); count.Dispose();
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94d-alloc.md", sb.ToString());
            Debug.Log(sb.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
