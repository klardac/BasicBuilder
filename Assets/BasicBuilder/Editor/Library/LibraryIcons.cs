using System.IO;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Pictures of the library's windows and doors: each one in a piece of painted wall.</summary>
    internal static class LibraryIcons
    {
        public const int Width = 320, Height = 240;

        public static void Render(string folder, string name, GameObject prefab)
        {
            if (prefab == null) return;
            var pru = new PreviewRenderUtility();
            GameObject wallGo = null;
            try
            {
                var src = prefab.GetComponent<BuilderOpening>();
                float w = src.width, h = src.height, y0 = src.kind == OpeningKind.Door ? 0f : src.placeHeight;
                if (src.kind == OpeningKind.Niche) y0 = 0.6f;
                float half = Mathf.Max(1.4f, w * 0.5f + 0.9f), top = Mathf.Max(2.8f, y0 + h + 0.6f);

                wallGo = new GameObject("Icon Wall");
                pru.AddSingleGO(wallGo);
                var wall = wallGo.AddComponent<BuilderWall>();
                wall.points.Add(new PlanPoint(new Vector2(-half, 0f)));
                wall.points.Add(new PlanPoint(new Vector2(half, 0f)));
                wall.autoHeight = false;
                wall.height = top;
                wall.thickness = 0.25f;
                var paint = Library.Mat("Painted Wall");
                wall.frontMaterial = paint; wall.backMaterial = paint; wall.edgeMaterial = paint;
                wall.jambMaterial = Library.Mat("Painted Cream");

                var op = Object.Instantiate(prefab, wallGo.transform, false);
                op.transform.localPosition = new Vector3(0f, y0, 0f);
                // the outside (front) faces -Z in a wall drawn along +X
                BuilderSystem.Refresh(wall, true);
                var model = op.GetComponent<BuilderOpeningModel>();
                if (model != null) BuilderSystem.Refresh(model, true);

                var cam = pru.camera;
                cam.fieldOfView = 26f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 60f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.22f, 0.23f, 0.25f);
                Vector3 target = new Vector3(0f, y0 + h * 0.5f, 0f);
                float size = Mathf.Max(w * 1.45f, h * 1.25f, 1.6f);
                float dist = size * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
                var dir = Quaternion.Euler(8f, -24f, 0f) * Vector3.back;
                cam.transform.position = target + dir * dist;
                cam.transform.LookAt(target);
                pru.lights[0].intensity = 0.95f;
                pru.lights[0].transform.rotation = Quaternion.Euler(35f, -30f, 0f);
                pru.lights[1].intensity = 0.35f;
                pru.ambientColor = new Color(0.3f, 0.31f, 0.34f);

                pru.BeginStaticPreview(new Rect(0, 0, Width, Height));
                pru.Render(true);
                var tex = pru.EndStaticPreview();
                var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false);
                copy.SetPixels(tex.GetPixels());
                copy.Apply();
                string path = $"{folder}/Icons/{name}.png";
                File.WriteAllBytes(path, copy.EncodeToPNG());
                Object.DestroyImmediate(copy);
                AssetDatabase.ImportAsset(path);
                if (AssetImporter.GetAtPath(path) is TextureImporter ti)
                {
                    ti.textureType = TextureImporterType.GUI;
                    ti.mipmapEnabled = false;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.SaveAndReimport();
                }
            }
            finally
            {
                if (wallGo != null) Object.DestroyImmediate(wallGo);
                pru.Cleanup();
            }
        }
    }
}
