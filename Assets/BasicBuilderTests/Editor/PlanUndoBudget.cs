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
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.4a (run by name): does a big bake overflow Unity's undo stack, does one Undo take it back, and is the user's undo
    /// before it kept? Varied (seeded) and identical generated houses, As Copy and In Place, lightmap UVs off (time only).
    /// </summary>
    [Explicit]
    public class PlanUndoBudget
    {
        /// <summary>What one generated house's bake puts in the Undo: objects, components and their serialized size.</summary>
        [Test]
        public void OneHouse_WhatItsBakeRecords()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string Size(GameObject g)
            {
                var cs = g.GetComponentsInChildren<Component>(true);
                long bytes = cs.Sum(c => (long)EditorJsonUtility.ToJson(c).Length);
                return $"{g.GetComponentsInChildren<Transform>(true).Length} objects, {cs.Length} components, {bytes / 1024.0:0.0} KB as JSON";
            }
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            string house = Size(d.gameObject);
            string plan = $"plan {JsonUtility.ToJson(d.Plan).Length / 1024.0:0.0} KB";
            var baked = PlanBake.Bake(new[] { d }, BakeMode.Copy, BakeUv2.Disabled, "Assets/__BBUndoBudget")[0];
            string line = $"Generated house: {house} ({plan}). Its baked copy: {Size(baked)}.";
            Debug.Log(line);
            File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94a-one.md", line + "\n");
            AssetDatabase.DeleteAsset("Assets/__BBUndoBudget");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test, Timeout(14400000)]
        public void BigBakes_UndoOnce_AndTheUsersUndoBeforeIt()
        {
            var sb = new StringBuilder("# M9.4a undo of big bakes\n\n| Houses | Kind | Mode | Bake (s) | Overflow | Undo (s) | Undo takes it back | The user's undo before it kept |\n|---|---|---|---:|---|---:|---|---|\n");
            var cases = (System.Environment.GetEnvironmentVariable("BB_UNDO_CASES") ?? "1000v,2000v,3000v,3000s").Split(',');
            foreach (var c in cases)
                foreach (var mode in new[] { BakeMode.Copy, BakeMode.InPlace })
                {
                    int n = int.Parse(c.TrimEnd('v', 's'));
                    bool varied = c.EndsWith("v");
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    Undo.ClearAll();
                    const string folder = "Assets/__BBUndoBudget";
                    var houses = new List<BuildingData>();
                    int side = Mathf.CeilToInt(Mathf.Sqrt(n));
                    for (int i = 0; i < n; i++)
                    {
                        var o = varied ? HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i) : HouseOptions.Box(11f, 9f, 2);
                        var d = PlanHouse.Create(new Vector3(i % side * 25f, 0f, i / side * 25f), o, "House " + i);
                        PlanMeshes.Build(d);
                        houses.Add(d);
                    }
                    Undo.ClearAll();
                    // the user's own step before the bake
                    var marker = new GameObject("Marker");
                    Undo.RegisterCreatedObjectUndo(marker, "User Step");
                    Undo.IncrementCurrentGroup();
                    Undo.RecordObject(marker.transform, "User Move");
                    marker.transform.position = new Vector3(1f, 2f, 3f);
                    Undo.IncrementCurrentGroup();
                    bool overflow = false;
                    void Log(string text, string stack, LogType type) { if (text.Contains("undo stack overflow")) overflow = true; }
                    Application.logMessageReceived += Log;
                    UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
                    var w = Stopwatch.StartNew();
                    // BB_UNDO_GROUP: baked that many at a time, each its own Undo step (undone one by one)
                    int group = int.TryParse(System.Environment.GetEnvironmentVariable("BB_UNDO_GROUP"), out int g) && g > 0 ? g : n;
                    var baked = new List<GameObject>();
                    int steps = 0;
                    for (int k = 0; k < n; k += group, steps++) baked.AddRange(PlanBake.Bake(houses.GetRange(k, Mathf.Min(group, n - k)), mode, BakeUv2.Disabled, folder));
                    double bake = w.Elapsed.TotalSeconds;
                    if (baked.Count == 0)
                    {
                        // refused (M9.4a): nothing changed, the user's undo the last step
                        int still = Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                        Undo.PerformUndo();
                        bool mine = marker != null && marker.transform.position == Vector3.zero;
                        Application.logMessageReceived -= Log;
                        sb.Append($"| {n} | {(varied ? "varied" : "identical")} | {mode} | {bake:0.0} | refused: cost {PlanBake.UndoCost(houses, mode):N0} > {PlanBake.UndoBudget:N0} | - | {(still == n ? "nothing changed" : $"**{still} buildings**")} | {(mine ? "yes" : "**no**")} |\n");
                        File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94a-undo.md", sb.ToString());
                        Undo.ClearAll();
                        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                        continue;
                    }
                    Assert.AreEqual(n, baked.Count);
                    w.Restart();
                    for (int k = 0; k < steps; k++) Undo.PerformUndo();
                    double undo = w.Elapsed.TotalSeconds;
                    int buildings = Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
                    int left = baked.Count(b => b != null);
                    bool back = buildings == n && left == 0;
                    Undo.PerformUndo();
                    bool kept = marker != null && marker.transform.position == Vector3.zero;
                    Application.logMessageReceived -= Log;
                    sb.Append($"| {n} | {(varied ? "varied" : "identical")}{(group < n ? $", {steps} groups of {group}" : "")}, cost {PlanBake.UndoCost(houses.Where(h => h != null), mode):N0} | {mode} | {bake:0.0} | {(overflow ? "**yes**" : "no")} | {undo:0.0} | {(back ? "yes" : $"**no** ({buildings} buildings, {left} baked left)")} | {(kept ? "yes" : "**no**")} |\n");
                    Debug.Log(sb.ToString());
                    File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94a-undo.md", sb.ToString());
                    Undo.ClearAll();
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    AssetDatabase.DeleteAsset(folder);
                    AssetDatabase.DeleteAsset(HistoryOps.Root + "/Untitled");
                }
        }
    }
}
