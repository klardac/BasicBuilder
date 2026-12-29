using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Exports the selection's meshes: OBJ (with its .mtl and textures, quads kept as quads) by itself, FBX through
    /// Unity's FBX Exporter package when it is installed.
    /// </summary>
    internal static class ExportOps
    {
        const string FbxPackage = "com.unity.formats.fbx";

        [MenuItem("Tools/Basic Builder/Export Selection As OBJ...", false, 53)]
        static void ExportObjMenu()
        {
            var roots = Selection.gameObjects;
            if (roots.Length == 0) { EditorUtility.DisplayDialog("Export OBJ", "Select the objects to export (a building, a level, parts).", "OK"); return; }
            string path = EditorUtility.SaveFilePanel("Export OBJ", "", roots[0].name + ".obj", "obj");
            if (string.IsNullOrEmpty(path)) return;
            BuilderSystem.Settle();
            RenderingOff.DrawEverything();
            int n = WriteObj(path, roots);
            EditorUtility.RevealInFinder(path);
            Debug.Log($"[Basic Builder] Exported {n} mesh(es) to {path}");
        }

        [MenuItem("Tools/Basic Builder/Export Selection As FBX...", false, 54)]
        static void ExportFbxMenu()
        {
            var roots = Selection.gameObjects;
            if (roots.Length == 0) { EditorUtility.DisplayDialog("Export FBX", "Select the objects to export.", "OK"); return; }
            var exporter = Type.GetType("UnityEditor.Formats.Fbx.Exporter.ModelExporter, Unity.Formats.Fbx.Editor");
            var method = exporter?.GetMethod("ExportObjects", new[] { typeof(string), typeof(UnityEngine.Object[]) });
            if (method == null)
            {
                if (EditorUtility.DisplayDialog("Export FBX", "FBX export needs Unity's FBX Exporter package (" + FbxPackage + "). Add it to this project now?", "Add Package", "Cancel"))
                    UnityEditor.PackageManager.Client.Add(FbxPackage);
                return;
            }
            string path = EditorUtility.SaveFilePanel("Export FBX", "", roots[0].name + ".fbx", "fbx");
            if (string.IsNullOrEmpty(path)) return;
            LightmapUvs.Finish();
            method.Invoke(null, new object[] { path, roots.Cast<UnityEngine.Object>().ToArray() });
            EditorUtility.RevealInFinder(path);
        }

        static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);

        /// <summary>
        /// Writes the meshes under the roots (world space, metres) as an OBJ with its .mtl. Returns how many meshes. 3.0
        /// buildings (M8.3) are made whole first (roofs hidden for editing too): their mesh, array cells, Interactive doors where
        /// they are, the objects anchored to them; the scene is not changed. Editor-only objects are left out.
        /// </summary>
        public static int WriteObj(string path, IEnumerable<GameObject> roots)
        {
            var list = roots.Where(r => r != null).ToList();
            var plans = list.SelectMany(r => r.GetComponentsInChildren<BuildingData>()).Distinct().ToList();
            int written = 0;
            PlanMeshes.Whole(plans, () => written = Write(path, list));
            return written;
        }

        static bool EditorOnly(Transform t)
        {
            for (; t != null; t = t.parent) if (t.CompareTag("EditorOnly")) return true;
            return false;
        }

        static int Write(string path, List<GameObject> roots)
        {
            LightmapUvs.Finish();
            string dir = Path.GetDirectoryName(path), mtlName = Path.GetFileNameWithoutExtension(path) + ".mtl";
            var obj = new StringBuilder("# Basic Builder\nmtllib " + mtlName + "\n");
            var materials = new Dictionary<string, Material>();
            int offset = 1, count = 0;
            foreach (var mf in roots.SelectMany(r => r.GetComponentsInChildren<MeshFilter>()).Distinct())
            {
                var mesh = mf.sharedMesh;
                var r = mf.GetComponent<MeshRenderer>();
                if (mesh == null || r == null || !r.enabled || EditorOnly(mf.transform)) continue;
                var t = mf.transform;
                var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
                obj.Append("o ").Append(mf.name.Replace(' ', '_')).Append('\n');
                // Unity is left-handed, OBJ right-handed: mirror X (and turn the faces round below)
                foreach (var p in v) { var w = t.TransformPoint(p); obj.Append("v ").Append(F(-w.x)).Append(' ').Append(F(w.y)).Append(' ').Append(F(w.z)).Append('\n'); }
                bool hasN = n != null && n.Length == v.Length, hasUv = uv != null && uv.Length == v.Length;
                if (hasN) foreach (var q in n) { var w = t.TransformDirection(q).normalized; obj.Append("vn ").Append(F(-w.x)).Append(' ').Append(F(w.y)).Append(' ').Append(F(w.z)).Append('\n'); }
                if (hasUv) foreach (var q in uv) obj.Append("vt ").Append(F(q.x)).Append(' ').Append(F(q.y)).Append('\n');
                string I(int i) { int k = i + offset; return hasUv && hasN ? $"{k}/{k}/{k}" : hasUv ? $"{k}/{k}" : hasN ? $"{k}//{k}" : k.ToString(); }
                var mats = r.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var m = s < mats.Length ? mats[s] : null;
                    string mname = m != null ? m.name.Replace(' ', '_') : "None";
                    materials[mname] = m;
                    obj.Append("usemtl ").Append(mname).Append('\n');
                    var tri = mesh.GetTriangles(s);
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        // a quad written as two triangles sharing a-c: written back as one quad
                        if (i + 5 < tri.Length && tri[i + 3] == tri[i] && tri[i + 4] == tri[i + 2])
                        {
                            obj.Append("f ").Append(I(tri[i + 5])).Append(' ').Append(I(tri[i + 2])).Append(' ').Append(I(tri[i + 1])).Append(' ').Append(I(tri[i])).Append('\n');
                            i += 3;
                        }
                        else obj.Append("f ").Append(I(tri[i + 2])).Append(' ').Append(I(tri[i + 1])).Append(' ').Append(I(tri[i])).Append('\n');
                    }
                }
                offset += v.Length;
                count++;
            }
            File.WriteAllText(path, obj.ToString());
            var mtl = new StringBuilder("# Basic Builder\n");
            // the textures go in a folder of their own: a picture of yours beside the model is never replaced
            string texFolder = Path.GetFileNameWithoutExtension(path) + "_textures";
            var copied = new Dictionary<string, string>(); // source -> name in the folder
            foreach (var kv in materials)
            {
                mtl.Append("newmtl ").Append(kv.Key).Append('\n');
                var m = kv.Value;
                var c = m != null && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m != null && m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                mtl.Append("Kd ").Append(F(c.r)).Append(' ').Append(F(c.g)).Append(' ').Append(F(c.b)).Append('\n');
                if (c.a < 0.999f) mtl.Append("d ").Append(F(c.a)).Append('\n');
                var tex = m != null ? m.mainTexture : null;
                string src = tex != null ? AssetDatabase.GetAssetPath(tex) : null;
                if (!string.IsNullOrEmpty(src) && File.Exists(src))
                {
                    if (!copied.TryGetValue(src, out string file))
                    {
                        // two textures of one name from different folders both stay
                        string name = Path.GetFileNameWithoutExtension(src), ext = Path.GetExtension(src);
                        file = name + ext;
                        for (int k = 2; copied.ContainsValue(file); k++) file = $"{name}_{k}{ext}";
                        copied[src] = file;
                        Directory.CreateDirectory(Path.Combine(dir, texFolder));
                        File.Copy(src, Path.Combine(dir, texFolder, file), true);
                    }
                    mtl.Append("map_Kd ").Append(texFolder).Append('/').Append(file).Append('\n');
                }
            }
            File.WriteAllText(Path.Combine(dir, mtlName), mtl.ToString());
            return count;
        }
    }
}
