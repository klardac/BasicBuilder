using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The settings that decide how quickly a scene of many buildings draws, read from the project (nothing is changed):
    /// the render pipeline, its rendering path, the GPU Resident Drawer and what it needs, and objects hidden in the Scene View.
    /// </summary>
    internal static class PerformanceDiagnostics
    {
        static bool open;
        static string hiddenReport;

        internal static void OnGUI()
        {
            open = EditorGUILayout.Foldout(open, "Performance Diagnostics", true);
            if (!open) return;
            EditorGUI.indentLevel++;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline == null)
            {
                EditorGUILayout.HelpBox("Built-in render pipeline: the GPU Resident Drawer needs URP. With many buildings the Scene View draws much slower.", MessageType.Warning);
                EditorGUI.indentLevel--;
                return;
            }
            var p = new SerializedObject(pipeline);
            var mode = p.FindProperty("m_GPUResidentDrawerMode");
            var occlusion = p.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras");
            var batcher = p.FindProperty("m_UseSRPBatcher");
            Object renderer = null;
            var list = p.FindProperty("m_RendererDataList");
            var index = p.FindProperty("m_DefaultRendererIndex");
            if (list != null && list.arraySize > 0)
                renderer = list.GetArrayElementAtIndex(Mathf.Clamp(index != null ? index.intValue : 0, 0, list.arraySize - 1)).objectReferenceValue;
            var path = renderer != null ? new SerializedObject(renderer).FindProperty("m_RenderingMode") : null;
            var brg = new SerializedObject(GraphicsSettings.GetGraphicsSettings()).FindProperty("m_BrgStripping");

            Line("Render pipeline asset", pipeline.name, true);
            // URP's rendering paths: 0 Forward, 1 Deferred, 2 Forward+, 3 Deferred+ (the drawer needs one of the "+" ones)
            string[] paths = { "Forward", "Deferred", "Forward+", "Deferred+" };
            bool plus = path != null && (path.intValue == 2 || path.intValue == 3);
            Line("Rendering path", path == null ? "N/A" : path.intValue >= 0 && path.intValue < paths.Length ? paths[path.intValue] : path.intValue.ToString(), plus);
            Line("GPU Resident Drawer (asked for)", mode == null ? "N/A" : mode.intValue != 0 ? "Instanced Drawing" : "Disabled", mode != null && mode.intValue != 0);
            Line("BatchRendererGroup variants", brg == null ? "N/A" : brg.intValue == (int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll ? "Keep All" : "stripped", brg != null && brg.intValue == (int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll);
            var drawer = RenderingInfo.ResidentDrawer(mode != null && mode.intValue != 0);
            Line("GPU Resident Drawer (drawing now)", drawer switch
            {
                RenderingInfo.Drawer.Active => "active",
                RenderingInfo.Drawer.ConfiguredNotActive => "asked for, but not drawing (check the rendering path and the variants)",
                RenderingInfo.Drawer.Off => "off",
                _ => "unknown (cannot be told in this Unity)",
            }, drawer == RenderingInfo.Drawer.Active);
            Line("GPU occlusion culling", occlusion == null ? "N/A" : occlusion.boolValue ? "on" : "off", occlusion == null || !occlusion.boolValue);
            Line("SRP Batcher", batcher == null ? "N/A" : batcher.boolValue ? "on" : "off", batcher == null || batcher.boolValue);
            if (!RenderingInfo.ResidentDrawerOn)
                EditorGUILayout.HelpBox("Recommended for many buildings: Rendering Path Forward+, GPU Resident Drawer Instanced Drawing, BatchRendererGroup Variants Keep All (Project Settings > Graphics), GPU occlusion culling off. With 3000 houses the whole town drew at 60 FPS instead of 10.", MessageType.Info);

            string paused = DetailSimulation.PausedBecause;
            if (BuilderSettings.instance.performanceMode)
                EditorGUILayout.HelpBox(paused != null ? $"Performance Mode is waiting: {paused}." : $"Performance Mode: the insides of {InsideVisibility.HiddenBuildings:N0} buildings are not drawn ({InsideVisibility.HiddenCount:N0} renderers).", MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUI.indentLevel * 15f);
                if (GUILayout.Button("Select Pipeline Asset")) { Selection.activeObject = pipeline; EditorGUIUtility.PingObject(pipeline); }
                using (new EditorGUI.DisabledScope(renderer == null))
                    if (GUILayout.Button("Select Renderer")) { Selection.activeObject = renderer; EditorGUIUtility.PingObject(renderer); }
                if (GUILayout.Button("Graphics Settings")) SettingsService.OpenProjectSettings("Project/Graphics");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUI.indentLevel * 15f);
                if (GUILayout.Button("Count Hidden Objects")) hiddenReport = CountHidden();
            }
            if (hiddenReport != null) EditorGUILayout.HelpBox(hiddenReport, MessageType.None);
            else if (AnyHidden() && RenderingInfo.ResidentDrawerOn)
                EditorGUILayout.HelpBox("Objects are hidden in the Scene View (the eye in the Hierarchy): with the GPU Resident Drawer on this makes the Scene View draw much slower.", MessageType.Warning);

            // what Basic Builder keeps in the Library (safe to delete: made again when needed)
            var (meshFiles, meshBytes) = MeshCache.Size();
            var (proxyFiles, proxyBytes) = FolderSize(ProxyCache.Folder);
            EditorGUILayout.LabelField("Library cache", $"meshes {meshFiles:N0} files, {meshBytes / 1048576.0:N1} MB; proxies {proxyFiles:N0} files, {proxyBytes / 1048576.0:N1} MB");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUI.indentLevel * 15f);
                if (GUILayout.Button("Clear Mesh Cache")) MeshCache.ClearAll();
                if (GUILayout.Button("Clear Proxy Cache")) ProxyCache.ClearAll();
            }
            EditorGUI.indentLevel--;
        }

        static (int, long) FolderSize(string folder)
        {
            if (!System.IO.Directory.Exists(folder)) return (0, 0);
            var fs = new System.IO.DirectoryInfo(folder).GetFiles();
            return (fs.Length, System.Linq.Enumerable.Sum(fs, f => f.Length));
        }

        /// <summary>Whether anything is hidden in the Scene View in the open scenes (Unity's own quick answer).</summary>
        internal static bool AnyHidden()
        {
            var svm = SceneVisibilityManager.instance;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && svm.AreAnyDescendantsHidden(scene)) return true;
            }
            return false;
        }

        static void Line(string label, string value, bool good)
        {
            var c = GUI.color;
            if (!good) GUI.color = new Color(1f, 0.8f, 0.4f);
            EditorGUILayout.LabelField(label, value);
            GUI.color = c;
        }

        /// <summary>The objects hidden in the Scene View in the open scenes, and how many of them Performance Mode hid.</summary>
        internal static string CountHidden()
        {
            var sw = Stopwatch.StartNew();
            var svm = SceneVisibilityManager.instance;
            int all = 0, hiddenCount = 0;
            var stack = new Stack<Transform>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects()) stack.Push(root.transform);
            }
            while (stack.Count > 0)
            {
                var t = stack.Pop();
                all++;
                if (svm.IsHidden(t.gameObject, false)) hiddenCount++;
                for (int c = 0; c < t.childCount; c++) stack.Push(t.GetChild(c));
            }
            string warn = hiddenCount > 0 && RenderingInfo.ResidentDrawerOn ? " With the GPU Resident Drawer on, hidden objects make the Scene View draw much slower (with 3000 houses: 60 to 26 FPS for one hidden object): show them (the eye in the Hierarchy) when you do not need them hidden." : "";
            return $"{hiddenCount:N0} of {all:N0} objects are hidden in the Scene View; {RenderingOff.Count:N0} renderers are switched off by Performance Mode and Insides Of Selected Buildings Only; counted in {sw.ElapsedMilliseconds:N0} ms.{warn}";
        }
    }
}
