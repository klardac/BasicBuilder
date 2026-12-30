using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.8 item 6 (run by name, minutes): ten rounds of a furnished town of 200 houses (new models each round), opened, its
    /// furniture shown, closed: what each round leaves (managed heap, meshes, the furniture's mesh cache) to BB_BENCH_OUT.
    /// </summary>
    [Explicit]
    public class PlanFurnitureMemoryBench
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m98-memory.md";

        // every static collection of the Basic Builder assemblies, by type and field, with its count
        static System.Collections.Generic.Dictionary<string, int> Statics()
        {
            var r = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!asm.GetName().Name.StartsWith("BasicBuilder")) continue;
                System.Type[] types;
                try { types = asm.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types)
                {
                    if (t.ContainsGenericParameters) continue;
                    foreach (var f in t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    {
                        object v;
                        try { v = f.GetValue(null); } catch { continue; }
                        if (v is System.Collections.ICollection c) { r[t.FullName + "." + f.Name] = c.Count; continue; }
                        if (v == null || v is string || v is Object || v.GetType().IsPrimitive) continue;
                        // a static object's own collections (a cache, a builder)
                        foreach (var g in v.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                            if (g.GetValue(v) is System.Collections.ICollection gc) r[t.FullName + "." + f.Name + "." + g.Name] = gc.Count;
                    }
                }
            }
            return r;
        }

        [Test, Timeout(3600000)]
        public void TenRounds_OfAFurnishedTown_LeaveNothingBehind()
        {
            var sb = new StringBuilder("# M9.8 long memory: ten rounds of a furnished town (200 houses, 4 pieces a room)\n\n| round | pieces | managed MB | meshes | cached models | let go |\n|---|---|---|---|---|---|\n");
            var meshes = new int[10];
            var managed = new double[10];
            bool bare = System.Environment.GetEnvironmentVariable("BB_MEMORY_BARE") == "1"; // no furniture: what the houses leave
            System.Collections.Generic.Dictionary<string, int> first = null, last = null;
            var theme = AssetDatabase.FindAssets("t:BuildingTheme").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<BuildingTheme>).FirstOrDefault();
            int cap = PlanFurnitureDraw.MeshCap;
            PlanFurnitureDraw.MeshCap = 256; // rounds of new models go past it
            try
            {
                for (int round = 0; round < 10; round++)
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    int pieces = 0;
                    for (int i = 0; i < 200; i++)
                    {
                        var d = PlanHouse.Create(new Vector3(i % 15 * 18f, 0f, i / 15 * 16f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, theme, HouseSide.MinusZ, i), "House " + i);
                        if (!bare) PlanPlayerM93.Furnish(d, i, 1f + round * 0.01f);
                        PlanMeshes.Build(d);
                        pieces += PlanFurnitureDraw.Items(d).Count;
                    }
                    PlanMeshes.Update();
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    if (System.Environment.GetEnvironmentVariable("BB_MEMORY_KEEP_UNDO") != "1") Undo.ClearAll(); // the houses' Undo history (Unity's) is not ours to count
                    EditorUtility.UnloadUnusedAssetsImmediate();
                    System.GC.Collect();
                    System.GC.WaitForPendingFinalizers();
                    meshes[round] = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                    managed[round] = Profiler.GetMonoUsedSizeLong() / 1048576.0;
                    if (round == 1) first = Statics();
                    if (round == 9) last = Statics();
                    sb.Append($"| {round + 1} | {pieces} | {Profiler.GetMonoUsedSizeLong() / 1048576.0:0.0} | {meshes[round]} | {PlanFurnitureDraw.MeshCount} | {PlanFurnitureDraw.MeshesLetGo} |\n");
                }
            }
            finally { PlanFurnitureDraw.MeshCap = cap; }
            sb.Append("\nStatic collections of Basic Builder that grew from round 2 to 10:\n\n");
            foreach (var kv in last) if (first.TryGetValue(kv.Key, out int was) && kv.Value > was) sb.Append($"- {kv.Key}: {was} to {kv.Value}\n");
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
            Assert.LessOrEqual(meshes[9], meshes[2] + 300, "no more meshes round after round than the cache's cap");
            Assert.Less(managed[9] - managed[1], 8.0, "nothing kept of the houses that went (M9.8: the pick index and the furniture's caches held them, +10 MB a round)");
        }
    }
}
