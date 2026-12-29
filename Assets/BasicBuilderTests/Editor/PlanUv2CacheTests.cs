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

namespace BasicBuilder.Tests
{
    /// <summary>M9.4b: lightmap UVs kept in the Library's cache; the same geometry unwrapped once.</summary>
    public class PlanUv2CacheTests
    {
        string was;

        [SetUp] public void SetUp() { was = LightmapUvs.CacheFolder; LightmapUvs.CacheFolder = "Temp/BBUv2CacheTest"; if (Directory.Exists(LightmapUvs.CacheFolder)) Directory.Delete(LightmapUvs.CacheFolder, true); }
        [TearDown] public void TearDown() { if (Directory.Exists(LightmapUvs.CacheFolder)) Directory.Delete(LightmapUvs.CacheFolder, true); LightmapUvs.CacheFolder = was; }

        static Mesh Copy(Mesh m) { var c = Object.Instantiate(m); c.uv2 = null; return c; }

        [Test]
        public void TheSameGeometry_IsUnwrappedOnce_AndReadBackTheSame_ADifferentOneIsNot()
        {
            var d = DirectEdit.CreateSample();
            try
            {
                PlanMeshes.Build(d);
                var source = d.GetComponent<MeshFilter>().sharedMesh;
                var a = Copy(source);
                var b = Copy(source);
                int hits = LightmapUvs.Hits, unwraps = LightmapUvs.Unwraps;
                LightmapUvs.UnwrapCached(a);
                Assert.AreEqual(unwraps + 1, LightmapUvs.Unwraps, "unwrapped the first time");
                Assert.AreEqual(a.vertexCount, a.uv2.Length);
                Assert.AreEqual(1, Directory.GetFiles(LightmapUvs.CacheFolder).Length, "kept in the cache");
                LightmapUvs.UnwrapCached(b);
                Assert.AreEqual(hits + 1, LightmapUvs.Hits, "read from the cache the second time");
                Assert.AreEqual(unwraps + 1, LightmapUvs.Unwraps);
                CollectionAssert.AreEqual(a.uv2, b.uv2, "the same lightmap UVs");
                CollectionAssert.AreEqual(a.vertices, b.vertices, "the same vertices (the unwrap may weld some)");
                CollectionAssert.AreEqual(a.triangles, b.triangles);
                Assert.AreEqual(a.subMeshCount, b.subMeshCount);
                Assert.AreEqual(a.bounds, b.bounds);

                // another shape: its own key
                var c = Copy(source);
                var v = c.vertices;
                v[0] += new Vector3(0.3f, 0f, 0f);
                c.vertices = v;
                LightmapUvs.UnwrapCached(c);
                Assert.AreEqual(unwraps + 2, LightmapUvs.Unwraps, "a different geometry is unwrapped");

                // a broken file is not used
                foreach (var f in Directory.GetFiles(LightmapUvs.CacheFolder)) File.WriteAllBytes(f, new byte[] { 1, 2, 3 });
                var e = Copy(source);
                LightmapUvs.UnwrapCached(e);
                Assert.AreEqual(unwraps + 3, LightmapUvs.Unwraps, "unwrapped again over a broken file");
                CollectionAssert.AreEqual(a.uv2, e.uv2);
                Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(c); Object.DestroyImmediate(e);
            }
            finally { Object.DestroyImmediate(d.gameObject); }
        }
    }

    /// <summary>M9.4b (run by name): baking 3000 varied houses As Copy with lightmap UVs Disabled, Always cold, Always hot (cached).</summary>
    [Explicit]
    public class PlanBakeUv2Bench
    {
        [Test, Timeout(14400000)]
        public void Bake3000Varied_Uv2Modes()
        {
            const string folder = "Assets/__BBUv2Bench";
            int budget = PlanBake.UndoBudget;
            string cacheWas = LightmapUvs.CacheFolder;
            LightmapUvs.CacheFolder = "Temp/BBUv2Bench";
            if (Directory.Exists(LightmapUvs.CacheFolder)) Directory.Delete(LightmapUvs.CacheFolder, true);
            PlanBake.UndoBudget = int.MaxValue; // the time alone (one Undo of 3000 is refused in use)
            var sb = new StringBuilder("# M9.4b bake, lightmap UV modes, 3000 varied houses (As Copy)\n\nHouses: 8-14 x 7-11 m, 1-2 storeys, seed = index, all Contribute GI; Lightmap UVs (Project Settings) off so the editor makes none itself. With it on, a Contribute GI building already has its lightmap UVs from the editor and Auto bakes them as they are.\n\n| Mode | Bake (s) | Unwraps | Cache reads | Editor meshes with UV2 before |\n|---|---:|---:|---:|---:|\n");
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                // Lightmap UVs off the whole time: the editor's meshes have none (it would make them itself on a rebuild),
                // so every unwrap counted is the bake's (Always ignores the setting; Auto then makes none)
                bool lit = BuilderSettings.instance.lightmapUvs;
                BuilderSettings.instance.lightmapUvs = false;
                var houses = new List<BuildingData>();
                for (int i = 0; i < 3000; i++)
                {
                    var d = PlanHouse.Create(new Vector3(i % 55 * 25f, 0f, i / 55 * 25f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                    GameObjectUtility.SetStaticEditorFlags(d.gameObject, StaticEditorFlags.ContributeGI);
                    houses.Add(d);
                }
                foreach (var d in houses) PlanMeshes.Build(d);
                void Run(string name, BakeUv2 mode)
                {
                    Undo.ClearAll();
                    int h = LightmapUvs.Hits, u = LightmapUvs.Unwraps;
                    var meshes = new HashSet<Mesh>();
                    foreach (var d in houses) meshes.Add(d.GetComponent<MeshFilter>().sharedMesh);
                    int with = 0;
                    foreach (var m in meshes) if (m != null && m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)) with++;
                    var w = Stopwatch.StartNew();
                    var baked = PlanBake.Bake(houses, BakeMode.Copy, mode, folder);
                    double s = w.Elapsed.TotalSeconds;
                    Assert.AreEqual(houses.Count, baked.Count);
                    sb.Append($"| {name} | {s:0.0} | {LightmapUvs.Unwraps - u} | {LightmapUvs.Hits - h} | {with} of {meshes.Count} |\n");
                    foreach (var g in baked) Object.DestroyImmediate(g);
                    AssetDatabase.DeleteAsset(folder);
                    File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m94b-uv2.md", sb.ToString());
                }
                Run("Disabled", BakeUv2.Disabled);
                Run("Always, cache empty", BakeUv2.Always);
                Run("Always, cache warm", BakeUv2.Always);
                Run("Auto, Lightmap UVs off", BakeUv2.Auto);
                BuilderSettings.instance.lightmapUvs = lit;
            }
            finally
            {
                PlanBake.UndoBudget = budget;
                if (Directory.Exists(LightmapUvs.CacheFolder)) Directory.Delete(LightmapUvs.CacheFolder, true);
                LightmapUvs.CacheFolder = cacheWas;
                Undo.ClearAll();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
