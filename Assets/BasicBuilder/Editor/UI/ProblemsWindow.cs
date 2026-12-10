using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Every problem in the open scene in one list: openings a wall had to leave out, holes and cutters a floor or
    /// wall could not take, uncomfortable stairs, and the other warnings the parts show in their inspectors. Click a
    /// row to select the part and frame it.
    /// </summary>
    internal sealed class ProblemsWindow : EditorWindow
    {
        internal struct Problem
        {
            public Object part;
            public string message;
        }

        List<Problem> problems = new List<Problem>();
        Vector2 scroll;
        bool dirty = true;

        [MenuItem("Tools/Basic Builder/Problems", false, 60)]
        public static void Open()
        {
            var w = GetWindow<ProblemsWindow>("Basic Builder Problems");
            w.minSize = new Vector2(360, 160);
            w.dirty = true;
        }

        void OnEnable()
        {
            EditorApplication.hierarchyChanged += Dirty;
            Undo.undoRedoPerformed += Dirty;
        }

        void OnDisable()
        {
            EditorApplication.hierarchyChanged -= Dirty;
            Undo.undoRedoPerformed -= Dirty;
        }

        void Dirty() { dirty = true; Repaint(); }

        // parts rebuild after a change: look again now and then while the window is open
        void OnInspectorUpdate()
        {
            if (EditorApplication.timeSinceStartup - lastScan > 1.0) Dirty();
        }

        double lastScan;

        /// <summary>The problems of the parts in the current stage (scene or prefab).</summary>
        internal static List<Problem> Collect()
        {
            var list = new List<Problem>();
            var stage = StageUtility.GetCurrentStageHandle();
            void Add(Object part, IEnumerable<string> messages)
            {
                foreach (var m in messages) if (!string.IsNullOrEmpty(m)) list.Add(new Problem { part = part, message = m });
            }
            foreach (var o in stage.FindComponentsOfType<BuilderOpening>())
                if (BuilderSystem.OpeningIssues.TryGetValue(o.GetInstanceID(), out string reason))
                    list.Add(new Problem { part = o, message = "Left out: " + reason });
            foreach (var w in stage.FindComponentsOfType<BuilderWall>()) Add(w, BuilderSystem.Warnings(w));
            foreach (var f in stage.FindComponentsOfType<BuilderFloor>()) Add(f, BuilderSystem.Warnings(f));
            foreach (var r in stage.FindComponentsOfType<BuilderRoof>()) Add(r, BuilderSystem.Warnings(r));
            foreach (var w in stage.FindComponentsOfType<BuilderRoofWindow>()) Add(w, BuilderSystem.Warnings(w));
            foreach (var c in stage.FindComponentsOfType<BuilderChimney>()) Add(c, BuilderSystem.Warnings(c));
            foreach (var st in stage.FindComponentsOfType<BuilderStairs>())
            {
                if (!st.modules.Exists(m => m.kind == StairModuleKind.Flight)) { list.Add(new Problem { part = st, message = "Stairs need at least one flight." }); continue; }
                var spec = BuilderSystem.Describe(st);
                var lay = StairMesher.Plan(spec);
                string comfort = StairOps.Comfort(lay.riser, spec.going);
                if (comfort != null) list.Add(new Problem { part = st, message = comfort });
            }
            return list;
        }

        void OnGUI()
        {
            if (dirty)
            {
                problems = Collect();
                dirty = false;
                lastScan = EditorApplication.timeSinceStartup;
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(problems.Count == 0 ? "No problems" : $"{problems.Count} problem(s)", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Refresh", "Look through the scene again."), EditorStyles.toolbarButton)) Dirty();
            }
            if (problems.Count == 0)
            {
                EditorGUILayout.HelpBox("Nothing to fix: every opening fits, and no part reports a warning.", MessageType.Info);
                return;
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var warn = EditorGUIUtility.IconContent("console.warnicon.sml").image;
            for (int i = 0; i < problems.Count; i++)
            {
                var p = problems[i];
                if (p.part == null) continue;
                var rect = EditorGUILayout.GetControlRect(false, 34f);
                if (i % 2 == 1) EditorGUI.DrawRect(rect, new Color(1f, 1f, 1f, 0.03f));
                GUI.DrawTexture(new Rect(rect.x + 2, rect.y + 9, 16, 16), warn);
                var go = (p.part as Component) != null ? ((Component)p.part).gameObject : p.part as GameObject;
                string path = go != null ? Path(go.transform) : p.part.name;
                GUI.Label(new Rect(rect.x + 22, rect.y, rect.width - 22, 16), path, EditorStyles.boldLabel);
                GUI.Label(new Rect(rect.x + 22, rect.y + 16, rect.width - 22, 16), new GUIContent(p.message, p.message), EditorStyles.miniLabel);
                if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
                {
                    if (go != null) Selection.activeGameObject = go;
                    SceneView.lastActiveSceneView?.FrameSelected();
                    Event.current.Use();
                }
            }
            EditorGUILayout.EndScrollView();
        }

        static string Path(Transform t)
        {
            // building / level / part
            var parts = new List<string>();
            for (int i = 0; t != null && i < 3; i++, t = t.parent) parts.Insert(0, t.name);
            return string.Join(" / ", parts);
        }
    }
}
