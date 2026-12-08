using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view overlay that shows UVs as a checker (one cell = 64 texels of the material's texture) on every
    /// mesh of the buildings and on the selection, plus the selection's measured texel density.
    /// Nothing in the scene is changed.
    /// </summary>
    [InitializeOnLoad]
    internal static class TexelChecker
    {
        const string PrefKey = "BasicBuilder.TexelChecker";
        const float TexelsPerCell = 64f;

        static Material material;
        static readonly List<MeshFilter> filters = new List<MeshFilter>();
        static bool dirty = true;
        static string selectionInfo;
        static Object infoFor;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                EditorPrefs.SetBool(PrefKey, value);
                dirty = true;
                SceneView.RepaintAll();
            }
        }

        static TexelChecker()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            EditorApplication.hierarchyChanged += () => dirty = true;
            Selection.selectionChanged += () => { dirty = true; infoFor = null; };
            BuilderSettings.Changed += () => infoFor = null;
        }

        static void Collect()
        {
            filters.Clear();
            var seen = new HashSet<MeshFilter>();
            foreach (var b in Object.FindObjectsByType<Building>(FindObjectsSortMode.None))
                foreach (var f in b.GetComponentsInChildren<MeshFilter>())
                    if (seen.Add(f)) filters.Add(f);
            foreach (var go in Selection.gameObjects)
                foreach (var f in go.GetComponentsInChildren<MeshFilter>())
                    if (seen.Add(f)) filters.Add(f);
            dirty = false;
        }

        static void OnSceneGUI(SceneView view)
        {
            if (!Enabled) return;
            if (Event.current.type == EventType.Repaint) Draw();
            DrawInfo();
        }

        static void Draw()
        {
            if (material == null)
            {
                var shader = Shader.Find("Hidden/BasicBuilder/TexelChecker");
                if (shader == null) return;
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (dirty) Collect();
            var svm = SceneVisibilityManager.instance;
            foreach (var f in filters)
            {
                if (f == null || !f.gameObject.activeInHierarchy) continue;
                var mesh = f.sharedMesh;
                var r = f.GetComponent<MeshRenderer>();
                if (mesh == null || r == null || !r.enabled || svm.IsHidden(f.gameObject)) continue;
                var mats = r.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var m = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                    var tex = SurfaceUv.For(m).textureSize;
                    material.SetVector("_Cells", new Vector4(tex.x / TexelsPerCell, tex.y / TexelsPerCell, 0, 0));
                    material.SetPass(0);
                    Graphics.DrawMeshNow(mesh, f.transform.localToWorldMatrix, s);
                }
            }
        }

        static void DrawInfo()
        {
            var go = Selection.activeGameObject;
            if (go == null) return;
            if (infoFor != go)
            {
                infoFor = go;
                selectionInfo = Describe(go);
            }
            if (string.IsNullOrEmpty(selectionInfo)) return;
            Handles.BeginGUI();
            var content = new GUIContent(selectionInfo);
            var style = EditorStyles.helpBox;
            var size = style.CalcSize(content);
            GUI.Label(new Rect(10, 10, size.x + 8, size.y + 4), content, style);
            Handles.EndGUI();
        }

        static string Describe(GameObject go)
        {
            var f = go.GetComponent<MeshFilter>();
            var r = go.GetComponent<MeshRenderer>();
            if (f == null || f.sharedMesh == null || r == null) return null;
            if (!f.sharedMesh.isReadable) return go.name + ": enable Read/Write on the model to measure its texel density.";
            var lines = new List<string> { "Texel density of " + go.name + ":" };
            var mats = r.sharedMaterials;
            for (int s = 0; s < f.sharedMesh.subMeshCount; s++)
            {
                var m = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                var map = SurfaceUv.For(m);
                var st = TexelDensity.Measure(f.sharedMesh, s, map.textureSize, go.transform.lossyScale);
                lines.Add($"  {(m != null ? m.name : "(no material)")}: {st}  [{map.textureSize.x} px texture]");
            }
            lines.Add($"  Target: {BuilderSettings.instance.texelDensity:0} px/m");
            return string.Join("\n", lines);
        }
    }
}
