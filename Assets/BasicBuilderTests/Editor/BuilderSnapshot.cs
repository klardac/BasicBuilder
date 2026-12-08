using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Renders the UV test scene to PNG files (run with -executeMethod for a visual check).</summary>
    public static class BuilderSnapshot
    {
        public static void Render()
        {
            var building = UvTestScene.Build(UvTestScene.Folder);
            BuilderSystem.RefreshAll();
            Directory.CreateDirectory("Logs");
            foreach (var w in building.GetComponentsInChildren<BuilderWall>())
                foreach (var msg in BuilderSystem.Warnings(w)) Debug.LogWarning("[Snapshot] " + w.name + ": " + msg);
            foreach (var mf in building.GetComponentsInChildren<MeshFilter>())
                Debug.Log($"[Snapshot] {mf.name}: world {mf.transform.position}, bounds {mf.sharedMesh?.bounds}, verts {mf.sharedMesh?.vertexCount}, mesh {mf.sharedMesh?.name}");
            foreach (var o in building.GetComponentsInChildren<BuilderOpening>())
                Debug.Log($"[Snapshot] opening {o.name}: local {o.transform.localPosition} fwd {o.transform.forward}");

            Shot(new Vector3(-9f, 3.5f, -8f), new Vector3(-2f, 1.2f, -1.5f), "Logs/bb_warmup.png");
            Shot(new Vector3(-9f, 3.5f, -8f), new Vector3(-2f, 1.2f, -1.5f), "Logs/bb_outside.png");
            Shot(new Vector3(2.5f, 2.6f, 3f), new Vector3(-3f, 1f, -2f), "Logs/bb_inside.png");
            Shot(new Vector3(-1.2f, 1.5f, -5.2f), new Vector3(-1.2f, 1.2f, -3f), "Logs/bb_door_closeup.png");
            Shot(new Vector3(-7f, 1.6f, 0.2f), new Vector3(-4.5f, 1.4f, 0.2f), "Logs/bb_window_niche.png");
            Shot(new Vector3(-0.2f, 1.2f, -4.1f), new Vector3(0.6f, 1.85f, -3f), "Logs/bb_round_closeup.png");
            Shot(new Vector3(-6f, 7f, 6.5f), new Vector3(-1.5f, 3.4f, 0f), "Logs/bb_room.png");
            Shot(new Vector3(-1.5f, 5f, 4.5f), new Vector3(-1.5f, 4.5f, 2f), "Logs/bb_room_window.png");
            Shot(new Vector3(5.2f, 1.6f, -1.2f), new Vector3(3f, 1.3f, 0.6f), "Logs/bb_columns.png");
            Shot(new Vector3(3.9f, 0.45f, 0.4f), new Vector3(3f, 0.2f, 1.5f), "Logs/bb_column_base.png");
            Shot(new Vector3(3.9f, 2.45f, 0.4f), new Vector3(3f, 2.6f, 1.5f), "Logs/bb_column_capital.png");
            Shot(new Vector3(-0.1f, 0.6f, 0.4f), new Vector3(-1f, 0.4f, 1.5f), "Logs/bb_pillar_base.png");
            Shot(new Vector3(11f, 3.2f, -6.5f), new Vector3(8.5f, 1.2f, -0.5f), "Logs/bb_stairs.png");
            Shot(new Vector3(5.2f, 1.1f, -3.4f), new Vector3(6.5f, 0.5f, -1.3f), "Logs/bb_stairs_nosing.png");
            Shot(new Vector3(13.5f, 1.2f, 3.5f), new Vector3(10.5f, 1.2f, 0f), "Logs/bb_stairs_slab_under.png");
            Shot(new Vector3(7.8f, 1.8f, -5f), new Vector3(4.2f, 0.6f, -1.2f), "Logs/bb_railing_bars.png");
            Shot(new Vector3(9.2f, 2.4f, -3.6f), new Vector3(7.2f, 1.6f, -0.6f), "Logs/bb_railing_stairs.png");
            Shot(new Vector3(-9f, 8f, 8f), new Vector3(-1.5f, 4.5f, 0f), "Logs/bb_roof.png");
            Shot(new Vector3(-0.5f, 4.2f, 1.2f), new Vector3(-3.8f, 3.6f, -1.8f), "Logs/bb_mouldings.png");
            Shot(new Vector3(-10f, 3f, -4.5f), new Vector3(-7f, 1.4f, -1f), "Logs/bb_spiral.png");
            Shot(new Vector3(2.5f, 2f, -9.5f), new Vector3(0f, 1.5f, -6f), "Logs/bb_imported_cut.png");
            Shot(new Vector3(-7.2f, 1.7f, 1.8f), new Vector3(-4.5f, 1.4f, 1.2f), "Logs/bb_window_model.png");
            AddWireframes(building.gameObject);
            Shot(new Vector3(11f, 3.2f, -6.5f), new Vector3(8.5f, 1.2f, -0.5f), "Logs/bb_stairs_wire.png");
            Shot(new Vector3(-9f, 8f, 8f), new Vector3(-1.5f, 4.5f, 0f), "Logs/bb_roof_wire.png");
            Shot(new Vector3(9.2f, 2.4f, -3.6f), new Vector3(7.2f, 1.6f, -0.6f), "Logs/bb_railing_stairs_wire.png");
            Shot(new Vector3(5.2f, 1.6f, -1.2f), new Vector3(3f, 1.3f, 0.6f), "Logs/bb_columns_wire.png");
            Shot(new Vector3(3.9f, 0.45f, 0.4f), new Vector3(3f, 0.2f, 1.5f), "Logs/bb_column_base_wire.png");
            Shot(new Vector3(-9f, 3.5f, -8f), new Vector3(-2f, 1.2f, -1.5f), "Logs/bb_outside_wire.png");
            Shot(new Vector3(-1.2f, 1.5f, -5.2f), new Vector3(-1.2f, 1.2f, -3f), "Logs/bb_door_wire.png");
            Shot(new Vector3(-1.5f, 5f, 4.5f), new Vector3(-1.5f, 4.5f, 2f), "Logs/bb_room_window_wire.png");
            EditorApplication.Exit(0);
        }

        /// <summary>Renders boolean cutters in a wall, a floor and a roof (woven and boolean), with and without wireframes.</summary>
        public static void RenderCutters()
        {
            var b = LevelOps.CreateBuilding("Cutter Snapshot", Vector3.zero);
            var g = b.GetLevels()[0];
            g.height = 3f; g.slabThickness = 0.2f;
            LevelOps.Restack(b);
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(10, 0) }, false, g.transform, 0.3f);
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0.15f), new PlanPoint(10, 0.15f), new PlanPoint(10, 5), new PlanPoint(0, 5) }, g.transform);
            var r = RoofOps.Create(new[] { new PlanPoint(11, 0), new PlanPoint(17, 0), new PlanPoint(17, 5), new PlanPoint(11, 5) }, g.transform, new Vector3(0f, 3f, 0f));
            BuilderSystem.RefreshAll();
            void Cut(PrimitiveType shape, Vector3 p, Vector3 scale, Vector3 euler, CutterMode mode = CutterMode.Auto)
            {
                var go = GameObject.CreatePrimitive(shape);
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(euler));
                go.transform.localScale = scale;
                go.AddComponent<BuilderBooleanCutter>().mode = mode;
            }
            Cut(PrimitiveType.Cube, new Vector3(1.2f, 1.5f, 0f), new Vector3(1f, 1.4f, 1f), Vector3.zero);           // window
            Cut(PrimitiveType.Cube, new Vector3(3f, 1.6f, 0f), new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 0f, 45f)); // diamond
            Cut(PrimitiveType.Cylinder, new Vector3(4.8f, 1.6f, 0f), new Vector3(1f, 0.5f, 1f), new Vector3(90f, 0f, 0f)); // round
            Cut(PrimitiveType.Cube, new Vector3(6.4f, 1.5f, -0.25f), new Vector3(0.9f, 1.2f, 0.4f), Vector3.zero);   // niche
            Cut(PrimitiveType.Sphere, new Vector3(8.3f, 1.6f, -0.15f), Vector3.one * 1.1f, Vector3.zero);            // boolean
            Cut(PrimitiveType.Cube, new Vector3(9.4f, 1f, 0f), new Vector3(0.6f, 2.4f, 1f), Vector3.zero);          // door
            Cut(PrimitiveType.Cylinder, new Vector3(5f, 0f, 3f), new Vector3(1.4f, 1f, 1.4f), Vector3.zero);       // floor hole
            Cut(PrimitiveType.Sphere, new Vector3(2.5f, 0.1f, 3f), Vector3.one * 1.2f, Vector3.zero);              // floor pocket
            Cut(PrimitiveType.Cube, new Vector3(13f, 4f, 2.5f), new Vector3(0.9f, 4f, 0.9f), Vector3.zero);        // skylight
            BuilderSystem.RefreshAll();
            BuilderSystem.RefreshAll();
            Directory.CreateDirectory("Logs");
            foreach (var part in new Component[] { w, f, r })
                foreach (var msg in BuilderSystem.Warnings(part)) Debug.LogWarning("[Snapshot] " + part.name + ": " + msg);
            foreach (var c in Object.FindObjectsByType<BuilderBooleanCutter>(FindObjectsSortMode.None))
                foreach (var (part, how) in BuilderSystem.ReportOf(c)) Debug.Log($"[Snapshot] cutter {c.name} at {c.transform.position}: {part.name} {how}");
            Shot(new Vector3(5f, 2f, -9f), new Vector3(5f, 1.5f, 0f), "Logs/bc_warmup.png");
            Shot(new Vector3(5f, 2f, -9f), new Vector3(5f, 1.5f, 0f), "Logs/bc_wall_front.png");
            Shot(new Vector3(5f, 2.5f, 7f), new Vector3(5f, 1f, 0f), "Logs/bc_wall_back.png");
            Shot(new Vector3(7.5f, 1.8f, -3.2f), new Vector3(8.3f, 1.6f, 0f), "Logs/bc_sphere.png");
            Shot(new Vector3(4f, 4f, 7f), new Vector3(4f, 0f, 3f), "Logs/bc_floor.png");
            Shot(new Vector3(14f, 8f, -5f), new Vector3(14f, 2f, 2.5f), "Logs/bc_roof.png");
            AddWireframes(b.gameObject);
            Shot(new Vector3(5f, 2f, -9f), new Vector3(5f, 1.5f, 0f), "Logs/bc_wall_front_wire.png");
            Shot(new Vector3(7.5f, 1.8f, -3.2f), new Vector3(8.3f, 1.6f, 0f), "Logs/bc_sphere_wire.png");
            Shot(new Vector3(4f, 4f, 7f), new Vector3(4f, 0f, 3f), "Logs/bc_floor_wire.png");
            Shot(new Vector3(14f, 8f, -5f), new Vector3(14f, 2f, 2.5f), "Logs/bc_roof_wire.png");
            EditorApplication.Exit(0);
        }

        /// <summary>Overlays the quad edges of every builder mesh (diagonals of paired triangles are left out).</summary>
        static void AddWireframes(GameObject root)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.black);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.black);
            var filters = new List<MeshFilter>();
            foreach (var w in root.GetComponentsInChildren<BuilderWall>()) filters.Add(w.GetComponent<MeshFilter>());
            foreach (var f in root.GetComponentsInChildren<BuilderFloor>()) filters.Add(f.GetComponent<MeshFilter>());
            foreach (var c in root.GetComponentsInChildren<BuilderColumn>()) filters.Add(c.GetComponent<MeshFilter>());
            foreach (var st in root.GetComponentsInChildren<BuilderStairs>()) filters.Add(st.GetComponent<MeshFilter>());
            foreach (var rl in root.GetComponentsInChildren<BuilderRailing>()) filters.Add(rl.GetComponent<MeshFilter>());
            foreach (var rf in root.GetComponentsInChildren<BuilderRoof>()) filters.Add(rf.GetComponent<MeshFilter>());
            foreach (var sp in root.GetComponentsInChildren<BuilderSpiralStairs>()) filters.Add(sp.GetComponent<MeshFilter>());
            foreach (var mf in filters)
            {
                var src = mf.sharedMesh;
                var v = src.vertices; var n = src.normals;
                var lv = new List<Vector3>();
                var li = new List<int>();
                void Line(int a, int b)
                {
                    li.Add(lv.Count); lv.Add(v[a] + n[a] * 0.003f);
                    li.Add(lv.Count); lv.Add(v[b] + n[b] * 0.003f);
                }
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var t = src.GetTriangles(s);
                    bool Same(int a, int b) => (v[a] - v[b]).sqrMagnitude < 1e-10f;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        // a quad: this triangle and the next share one edge and lie in one plane (any vertex order)
                        int shared = -1;
                        if (i + 5 < t.Length)
                        {
                            Vector3 na = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                            Vector3 nb = Vector3.Cross(v[t[i + 4]] - v[t[i + 3]], v[t[i + 5]] - v[t[i + 3]]).normalized;
                            if (Vector3.Dot(na, nb) > 0.999f)
                                for (int e = 0; e < 3 && shared < 0; e++)
                                {
                                    int a = t[i + e], b = t[i + (e + 1) % 3];
                                    for (int f = 0; f < 3; f++)
                                        if (Same(a, t[i + 3 + (f + 1) % 3]) && Same(b, t[i + 3 + f])) { shared = e * 3 + f; break; }
                                }
                        }
                        if (shared >= 0)
                        {
                            int e = shared / 3, f = shared % 3;
                            for (int k = 0; k < 3; k++) if (k != e) Line(t[i + k], t[i + (k + 1) % 3]);
                            for (int k = 0; k < 3; k++) if (k != f) Line(t[i + 3 + k], t[i + 3 + (k + 1) % 3]);
                            i += 3;
                        }
                        else { Line(t[i], t[i + 1]); Line(t[i + 1], t[i + 2]); Line(t[i + 2], t[i]); }
                    }
                }
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(lv);
                m.SetIndices(li, MeshTopology.Lines, 0);
                var go = new GameObject(mf.name + " Wire");
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }
        }

        static void Shot(Vector3 pos, Vector3 target, string path)
        {
            var go = new GameObject("Snapshot Camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(target);
            cam.fieldOfView = 55;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.82f);
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
        }
    }
}
