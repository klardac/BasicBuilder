using System;
using System.IO;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.4c (run by name): managed memory each step of a pick takes, 1000 calls each.</summary>
    [Explicit]
    public class PlanPickAllocProbe
    {
        struct NoVisit : IRayVisitor<BuildingData> { public bool Before(float e) => true; public bool Visit(BuildingData d) => true; }

        [Test]
        public void WhatAPickAllocates()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var b = d.GetComponent<MeshRenderer>().bounds;
            var ray = new Ray(new Vector3(b.center.x, 1.5f, b.min.z - 20f), Vector3.forward);
            var sb = new StringBuilder("# What a pick allocates (bytes a call, 1000 calls)\n\n");
            void M(string name, Action a)
            {
                for (int i = 0; i < 20; i++) a();
                GC.Collect();
                long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                int gc = GC.CollectionCount(0);
                for (int i = 0; i < 1000; i++) a();
                long used = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before;
                sb.Append($"- {name}: {(GC.CollectionCount(0) == gc ? (used / 1000.0).ToString("0") : "GC ran")}\n");
            }
            PlanPicking.Pick(ray, null, out _, out var target, out _);
            sb.Append($"(the ray hits {target.kind}, opening {target.opening})\n\n");
            M("Pick", () => PlanPicking.Pick(ray, null, out _, out _, out _));
            M("PickIndex walk", () => { var w = new NoVisit(); PlanPickIndex.Walk(ray, ref w); });
            M("Raycast", () => PlanPicking.Raycast(d, ray, out _, out _, out _, out _));
            M("Hole", () => PlanPicking.Hole(d, ray, out _, out _, out _));
            M("FloorHole", () => PlanPicking.FloorHole(d, ray, out _, out _, out _));
            M("StageHandle", () => UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle());
            M("stage.Contains", () => UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle().Contains(d.gameObject));
            M("IsHidden", () => SceneVisibilityManager.instance.IsHidden(d.gameObject, false));
            M("IsPickingDisabled", () => SceneVisibilityManager.instance.IsPickingDisabled(d.gameObject, false));
            M("renderer bounds", () => d.GetComponent<MeshRenderer>().bounds.IntersectRay(ray));
            M("CellsMeet", () => PlanMeshes.CellsMeet(d, ray));
            PlanPicking.Raycast(d, ray, out _, out var kind, out int index, out var local);
            M("SourceIndex", () => PlanArrays.SourceIndex(d, kind, index));
            M("Classify", () => PlanPicking.Classify(d.Plan, index, local));
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94c-alloc.md", sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
