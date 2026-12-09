using System.IO;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Close-ups of trims, column rings and stair railings with library materials (Logs/bugs), to check
    /// how textures sit on them.</summary>
    public static class BugSnapshot
    {
        const string Folder = "Assets/BBBugPreview";

        public static void Render()
        {
            Library.Install(Folder);
            Directory.CreateDirectory("Logs/bugs");
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.3f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.66f, 0.74f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.3f, 0.28f);
            Material M(string n) => AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Materials/{n}.mat");

            var b = LevelOps.CreateBuilding("Bugs", Vector3.zero);
            var g = b.GetLevels()[0];
            g.height = 3f;
            LevelOps.Restack(b);

            // a window with a tiled trim and a sill on a plank wall
            var w1 = PartOps.CreateWall(new[] { P(0f, 0f), P(4f, 0f) }, false, g.transform, 0.25f, "Trim Wall");
            w1.frontMaterial = w1.backMaterial = w1.edgeMaterial = w1.jambMaterial = M("Walnut Planks");
            var win = Open(w1, new Vector3(2f, 1f, 0f), OpeningKind.Window, 1.1f, 1.3f);
            win.trim = true; win.sill = true; win.trimWidth = 0.1f; win.trimMaterial = M("Wall Tiles White");
            win.trimSides = TrimSides.Both;
            // a door with a wooden trim on a marble wall
            var w2 = PartOps.CreateWall(new[] { P(0f, 10f), P(4f, 10f) }, false, g.transform, 0.25f, "Door Wall");
            w2.frontMaterial = w2.backMaterial = w2.edgeMaterial = M("White Marble");
            w2.jambMaterial = M("Drywall");
            var door = Open(w2, new Vector3(2f, 0f, 10f), OpeningKind.Door, 1.0f, 2.1f);
            door.trim = true; door.trimWidth = 0.12f; door.trimMaterial = M("Walnut Planks"); door.trimSides = TrimSides.Both;
            // columns with rings
            var c1 = ColumnOps.Create(ColumnSection.Polygon, ColumnPreset.Classical, g.transform, new Vector3(20f, 0f, 0f));
            var c2 = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Classical, g.transform, new Vector3(22f, 0f, 0f));
            var c3 = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, g.transform, new Vector3(24f, 0f, 0f));
            foreach (var c in new[] { c1, c2, c3 }) c.material = c.trimMaterial = c.capMaterial = M("Oak Planks");
            // a U stair with the default railings, an L stair with marble panels
            var u = StairOps.Create(StairPreset.UShape, g.transform, new Vector3(30f, 0f, 0f));
            RailingOps.ForStairs(u, RailingSide.Right);
            RailingOps.ForStairs(u, RailingSide.Left);
            var l = StairOps.Create(StairPreset.LShape, g.transform, new Vector3(45f, 0f, 0f));
            foreach (var side in new[] { RailingSide.Right, RailingSide.Left })
            {
                var r = RailingOps.ForStairs(l, side);
                r.infill = RailingInfill.Panel; r.infillMaterial = M("Black Marble");
                r.railMaterial = r.postMaterial = M("Oak Planks"); r.railShape = RailingShape.Round;
            }
            for (int i = 0; i < 3; i++) BuilderSystem.RefreshAll();

            Shot("trim_window_a", new Vector3(2f, 1.6f, -2.2f), new Vector3(2f, 1.6f, 0f), 45f);
            Shot("trim_window_b", new Vector3(2f, 1.6f, 2.2f), new Vector3(2f, 1.6f, 0f), 45f);
            Shot("trim_door_a", new Vector3(2f, 1.3f, 7.4f), new Vector3(2f, 1.2f, 10f), 50f);
            Shot("trim_door_b", new Vector3(2f, 1.3f, 12.6f), new Vector3(2f, 1.2f, 10f), 50f);
            Shot("columns", new Vector3(22f, 0.9f, -3.2f), new Vector3(22f, 0.5f, 0f), 45f);
            Shot("column_ring", new Vector3(20f, 0.15f, -0.9f), new Vector3(20f, 0.35f, 0f), 40f);
            Look("rail_u", u.transform, new Vector3(1f, 0.8f, -1f), 1.0f);
            Look("rail_u2", u.transform, new Vector3(-1f, 0.9f, 1f), 1.0f);
            Look("rail_u3", u.transform, new Vector3(0.3f, 0.5f, -1f), 0.55f);
            Near("rail_u_turn_a", u.transform, new Vector3(1f, 0.6f, 0.6f));
            Near("rail_u_turn_b", u.transform, new Vector3(-1f, 0.6f, 0.6f));
            Near("rail_u_turn_c", u.transform, new Vector3(0f, 0.5f, -1f));
            Near("rail_u_start", u.transform, new Vector3(0.6f, 0.4f, -1f), true);
            Look("rail_l", l.transform, new Vector3(1f, 0.8f, -1f), 1.0f);
            Look("rail_l2", l.transform, new Vector3(-1f, 0.9f, 1f), 1.0f);
            Look("rail_l3", l.transform, new Vector3(-0.3f, 0.5f, -1f), 0.55f);
            Shot("column_cap", new Vector3(22f, 2.0f, -0.9f), new Vector3(22f, 2.6f, 0f), 45f);
            Shot("column_cap_poly", new Vector3(20f, 2.0f, -0.9f), new Vector3(20f, 2.6f, 0f), 45f);
            AssetDatabase.DeleteAsset(Folder);
            EditorApplication.Exit(0);
        }

        /// <summary>A shot of everything under <paramref name="root"/> from direction <paramref name="dir"/>.</summary>
        static void Look(string name, Transform root, Vector3 dir, float zoom)
        {
            var bounds = new Bounds(root.position, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            foreach (var r in Object.FindObjectsByType<BuilderRailing>(FindObjectsSortMode.None))
                if (r.stairs != null && r.stairs.transform == root) foreach (var rr in r.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(rr.bounds);
            float d = bounds.extents.magnitude * 2.2f * zoom;
            Shot(name, bounds.center + dir.normalized * d, bounds.center, 50f);
        }

        /// <summary>A close shot of the far end (the landing), or of the start.</summary>
        static void Near(string name, Transform root, Vector3 dir, bool start = false)
        {
            var bounds = new Bounds(root.position, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            Vector3 f = root.forward;
            Vector3 c = start ? root.position + Vector3.up * 0.8f
                : bounds.center + f * (Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(f.x), Mathf.Abs(f.y), Mathf.Abs(f.z))) - 0.6f);
            if (!start) c.y = bounds.center.y + 0.6f;
            Shot(name, c + dir.normalized * 2.6f, c, 55f);
        }

        static BuilderOpening Open(BuilderWall w, Vector3 pos, OpeningKind kind, float width, float height)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = pos;
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind; o.width = width; o.height = height;
            return o;
        }

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        static void Shot(string name, Vector3 pos, Vector3 target, float fov)
        {
            var go = new GameObject("Cam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos; cam.transform.LookAt(target);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.36f, 0.4f, 0.46f);
            var rt = new RenderTexture(1200, 800, 24) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1200, 800, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1200, 800), 0, 0); tex.Apply();
            File.WriteAllBytes($"Logs/bugs/{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }
    }
}
