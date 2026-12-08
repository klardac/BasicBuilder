using System.IO;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Installs the library into a scratch folder and renders every material on a part (Logs/lib).</summary>
    public static class LibrarySnapshot
    {
        public const string Folder = "Assets/BBLibPreview";

        public static void Render()
        {
            var t0 = System.DateTime.Now;
            Library.Install(Folder);
            Debug.Log($"[Lib] installed in {(System.DateTime.Now - t0).TotalSeconds:0.0} s");
            Directory.CreateDirectory("Logs/lib");
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.3f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.66f, 0.74f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.3f, 0.28f);

            var b = LevelOps.CreateBuilding("Lib", Vector3.zero);
            var g = b.GetLevels()[0];
            g.height = 3f;
            LevelOps.Restack(b);
            int fi = 0, wi = 0, ri = 0;
            foreach (var d in Library.Materials)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Materials/{d.name}.mat");
                if (d.category == "Floor")
                {
                    float x = (fi % 3) * 3.4f, z = (fi / 3) * 3.4f + 100f;
                    var f = PartOps.CreateFloor(new[] { P(x, z), P(x + 3f, z), P(x + 3f, z + 3f), P(x, z + 3f) }, g.transform, d.name);
                    f.topMaterial = m; f.edgeMaterial = m;
                    fi++;
                }
                else if (d.category == "Wall" || d.category == "Openings")
                {
                    float x = (wi % 6) * 3.4f, z = (wi / 6) * 4f + 200f;
                    var w = PartOps.CreateWall(new[] { P(x, z), P(x + 3f, z) }, false, g.transform, 0.25f, d.name);
                    w.frontMaterial = m; w.backMaterial = m; w.edgeMaterial = m; w.jambMaterial = m;
                    var go = new GameObject("Window");
                    go.transform.SetParent(w.transform, false);
                    go.transform.localPosition = new Vector3(x + 2.1f, 1f, z);
                    var o = go.AddComponent<BuilderOpening>();
                    o.width = 0.8f; o.height = 1.2f;
                    wi++;
                }
                else
                {
                    float x = (ri % 3) * 6f, z = (ri / 3) * 6f + 300f;
                    var r = RoofOps.Create(new[] { P(x, z), P(x + 4.5f, z), P(x + 4.5f, z + 4f), P(x, z + 4f) }, g.transform, Vector3.zero, d.name);
                    r.type = RoofType.Gable; r.pitch = 32f; r.roofMaterial = m; r.edgeMaterial = m;
                    ri++;
                }
            }
            for (int i = 0; i < 3; i++) BuilderSystem.RefreshAll();
            Shot("floors", new Vector3(5f, 7.5f, 93.5f), new Vector3(5f, 0f, 104.5f), 50f);
            Shot("floors_close", new Vector3(1.5f, 1.4f, 98.6f), new Vector3(4.6f, 0f, 102f), 50f);
            Shot("walls", new Vector3(10f, 4.5f, 189f), new Vector3(10f, 1.4f, 204f), 52f);
            Shot("walls_close", new Vector3(5f, 1.6f, 197.5f), new Vector3(5.2f, 1.4f, 200f), 55f);
            Shot("roofs", new Vector3(8f, 10f, 288f), new Vector3(8f, 1.5f, 304f), 48f);
            Shot("roofs_close", new Vector3(2.2f, 4.2f, 298f), new Vector3(2.2f, 1.5f, 301f), 50f);
            EditorApplication.Exit(0);
        }

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        static void Shot(string name, Vector3 pos, Vector3 target, float fov)
        {
            var go = new GameObject("Cam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos; cam.transform.LookAt(target);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.36f, 0.4f, 0.46f);
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
            File.WriteAllBytes($"Logs/lib/{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }
    }
}
