using System;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.7b (M9.8: three styles) (run by name): each generated model in each style, as one PNG sheet (BB_BENCH_OUT's folder, a column a model, a row a style), and its triangles.</summary>
    [Explicit]
    public class PlanFurnitureShots
    {
        [Test]
        public void SixModels_Sheet()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string folder = Path.GetDirectoryName(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/x.md");
            var sb = new System.Text.StringBuilder("# M9.8: the catalogue's 27 generated models in three styles\n\n| model | style | triangles | size (m) |\n|---|---|---:|---|\n");
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.82f, 0.84f, 0.86f);
            cam.fieldOfView = 30f;
            var light = UnityEngine.Object.FindFirstObjectByType<Light>();
            if (light != null) light.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = Vector3.one * 2f;
            const int cell = 400;
            var all = (FurnitureType[])Enum.GetValues(typeof(FurnitureType));
            var rt = new RenderTexture(cell, cell, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var go = new GameObject("model");
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var mb = new MeshBuilder { keepPrimitives = false };
            // M9.8: a sheet a category: a column a type, a row a style (Modern, Classic, Scandinavian from the top)
            for (int category = 0; category < FurnitureMesher.Categories.Length; category++)
            {
            var types = Array.FindAll(all, t => FurnitureMesher.Category(t) == category);
            var sheet = new Texture2D(cell * types.Length, cell * FurnitureMesher.Styles, TextureFormat.RGB24, false);
            for (int k = 0; k < types.Length; k++)
                for (int style = 0; style < FurnitureMesher.Styles; style++)
                {
                    var model = new PlanFurnitureModel { type = types[k], size = FurnitureMesher.DefaultSize(types[k]), style = style, seed = 5 };
                    FurnitureMesher.Build(mb, model);
                    var mesh = mb.ToMesh(types[k].ToString(), null, false);
                    mf.sharedMesh = mesh;
                    mr.sharedMaterials = PlanFurnitureDraw.DefaultMaterials(style);
                    var s = model.size;
                    float r = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                    cam.transform.position = new Vector3(r * 1.5f, s.y * 0.5f + r * 1.1f, r * 2.6f);
                    cam.transform.LookAt(new Vector3(0f, s.y * 0.45f, 0f));
                    cam.Render();
                    RenderTexture.active = rt;
                    sheet.ReadPixels(new Rect(0, 0, cell, cell), k * cell, (FurnitureMesher.Styles - 1 - style) * cell);
                    RenderTexture.active = null;
                    sb.Append($"| {types[k]} | {FurnitureMesher.StyleNames[style]} | {mesh.triangles.Length / 3} | {s.x:0.00} x {s.y:0.00} x {s.z:0.00} |\n");
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(folder, $"m98-catalogue-{category + 1}-{FurnitureMesher.Categories[category].Replace(" ", "")}.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            }
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m97-furniture.md", sb.ToString());
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
