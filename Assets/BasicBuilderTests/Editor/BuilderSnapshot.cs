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
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        bool quad = i + 5 < t.Length && t[i + 3] == t[i] && t[i + 4] == t[i + 2];
                        if (quad)
                        {
                            Line(t[i], t[i + 1]); Line(t[i + 1], t[i + 2]); Line(t[i + 2], t[i + 5]); Line(t[i + 5], t[i]);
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
