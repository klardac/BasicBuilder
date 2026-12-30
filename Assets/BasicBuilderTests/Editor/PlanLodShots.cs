using System;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.4e (run by name): the same views rendered with the LOD prototype off and on, as PNGs (BB_BENCH_OUT's folder).</summary>
    [Explicit]
    public class PlanLodShots
    {
        [Test]
        public void ViewsOffAndOn()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string folder = Path.GetDirectoryName(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/x.md");
            for (int i = 0; i < 400; i++)
            {
                var d = PlanHouse.Create(new Vector3(i % 20 * 25f, 0f, i / 20 * 25f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, null, HouseSide.MinusZ, i), "House " + i);
                PlanMeshes.Build(d);
            }
            var cam = Camera.main;
            cam.farClipPlane = 3000f;
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            var views = new[] { ("far", new Vector3(240f, 260f, -220f), new Vector3(240f, 0f, 240f)), ("near", new Vector3(30f, 8f, -18f), new Vector3(60f, 3f, 40f)) };
            void Shot(string name)
            {
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, "m95-" + name + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            foreach (var (name, at, look) in views)
            {
                cam.transform.position = at;
                cam.transform.LookAt(look);
                PlanLod.On = false;
                Shot(name + "-off");
                PlanLod.On = true;
                PlanLod.Flush(one: true); // as a camera asks for LOD1 where it is seen
                Shot(name + "-on");
            }
            PlanLod.On = false;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
