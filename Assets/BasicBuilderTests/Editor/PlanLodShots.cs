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

        /// <summary>
        /// M9.6: the jump a house makes when it switches from LOD0 to LOD1: the same view at the switch distance drawn at each,
        /// from the front and at an angle; the pixels that change (by more than a tenth) of the house's pixels.
        /// </summary>
        [Test]
        public void SwitchDistance_Lod0AgainstLod1()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string folder = Path.GetDirectoryName(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/x.md");
            var sb = new System.Text.StringBuilder("# M9.6: LOD0 against LOD1 at the switch distance\n\n");
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2, null, HouseSide.MinusZ, 3), "House");
            PlanMeshes.Build(d);
            PlanLod.On = true;
            PlanLod.Flush(one: true);
            var g = d.transform.Find(PlanLod.HolderName).GetComponent<LODGroup>();
            var b = d.GetComponent<MeshRenderer>().bounds;
            var cam = Camera.main;
            cam.farClipPlane = 3000f;
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt;
            float k = 1f / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
            float at = b.size.magnitude * k / PlanLod.Lod1;
            sb.Append($"House {b.size.x:0.0} x {b.size.y:0.0} x {b.size.z:0.0} m; LOD1 at {PlanLod.Lod1} of the screen's height, {at:0} m away; 1920 x 1080.\n\n");
            Color32[] Shot(string name, int level)
            {
                g.ForceLOD(level);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine(folder, "m96-switch-" + name + ".png"), tex.EncodeToPNG());
                var px = tex.GetPixels32();
                UnityEngine.Object.DestroyImmediate(tex);
                return px;
            }
            foreach (var (name, dir) in new[] { ("front", new Vector3(0f, 0.25f, -1f)), ("angle", new Vector3(-0.7f, 0.45f, -1f)) })
            {
                cam.transform.position = b.center + dir.normalized * at;
                cam.transform.LookAt(b.center);
                // the house's pixels: those that differ from the empty background
                d.GetComponent<MeshRenderer>().enabled = false;
                g.gameObject.SetActive(false);
                var empty = Shot(name + "-empty", -1);
                d.GetComponent<MeshRenderer>().enabled = true;
                g.gameObject.SetActive(true);
                var zero = Shot(name + "-lod0", 0);
                var one = Shot(name + "-lod1", 1);
                int house = 0, changed = 0;
                Vector3 sum0 = Vector3.zero, sum1 = Vector3.zero;
                double diff = 0;
                for (int i = 0; i < zero.Length; i++)
                {
                    if (Far(zero[i], empty[i]) || Far(one[i], empty[i])) house++; else continue;
                    diff += Mathf.Abs(zero[i].r - one[i].r) + Mathf.Abs(zero[i].g - one[i].g) + Mathf.Abs(zero[i].b - one[i].b);
                    if (!Far(zero[i], one[i])) continue;
                    changed++;
                    sum0 += new Vector3(zero[i].r, zero[i].g, zero[i].b);
                    sum1 += new Vector3(one[i].r, one[i].g, one[i].b);
                }
                var m0 = sum0 / Math.Max(1, changed);
                var m1 = sum1 / Math.Max(1, changed);
                sb.Append($"- {name}: the house covers {house:N0} px; {changed:N0} change at the switch ({100.0 * changed / Math.Max(1, house):0.0}%); "
                    + $"mean difference over the house {diff / Math.Max(1, house) / 3:0.0} of 255 a channel; where they change, LOD0 averages ({m0.x:0}, {m0.y:0}, {m0.z:0}), LOD1 ({m1.x:0}, {m1.y:0}, {m1.z:0}).\n");
            }
            g.ForceLOD(-1);
            PlanLod.On = false;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m96-switch.md", sb.ToString());
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static bool Far(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 76; // a tenth of 3 x 255
    }
}
