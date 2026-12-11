using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Shows problems where they are: an opening its wall had to leave out gets a red outline and the reason; a
    /// selected part with warnings shows them next to it, and what the mesh checks found in it is marked in red.
    /// </summary>
    [InitializeOnLoad]
    internal static class SceneWarnings
    {
        static readonly Color Red = new Color(1f, 0.25f, 0.2f, 1f);
        static GUIStyle style;

        static SceneWarnings()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        static void OnSceneGUI(SceneView view)
        {
            if (Event.current.type != EventType.Repaint) return;
            style ??= new GUIStyle(EditorStyles.whiteMiniLabel) { normal = { textColor = new Color(1f, 0.55f, 0.5f) }, wordWrap = false };
            foreach (var kv in BuilderSystem.OpeningIssues)
            {
#pragma warning disable CS0618 // instance ids are what the rest of the package keys on
                var o = EditorUtility.InstanceIDToObject(kv.Key) as BuilderOpening;
#pragma warning restore CS0618
                if (o == null || !o.isActiveAndEnabled) continue;
                var t = o.transform;
                using (new Handles.DrawingScope(Red, Matrix4x4.TRS(t.position, t.rotation, Vector3.one)))
                {
                    var outline = OpeningOps.Outline(o);
                    Handles.DrawAAPolyLine(4f, outline.ToArray());
                    Handles.DrawDottedLine(outline[0], outline[outline.Count / 2], 3f);
                    Handles.Label(outline[0] + Vector3.up * (o.height + 0.1f), " " + o.name + ": " + kv.Value, style);
                }
            }
            foreach (var go in Selection.gameObjects)
            {
                Component part = null;
                foreach (var c in go.GetComponents<MonoBehaviour>())
                    if (c != null && System.Array.IndexOf(BuilderSystem.PartTypes, c.GetType()) >= 0) { part = c; break; }
                if (part == null) continue;
                foreach (var issue in BuilderSystem.MeshIssues(part)) Mark(issue);
                var list = BuilderSystem.Warnings(part);
                if (list.Count == 0) continue;
                var r = go.GetComponent<Renderer>();
                Vector3 p = r != null ? r.bounds.center + Vector3.up * r.bounds.extents.y : go.transform.position;
                Handles.Label(p, " ! " + string.Join("\n ! ", list), style);
            }
            if (Marked != null) Mark(Marked.Value);
        }

        /// <summary>An issue picked in the Problems list: marked until another is picked.</summary>
        internal static BakeChecks.Issue? Marked;

        static void Mark(BakeChecks.Issue issue)
        {
            if (issue.marks == null) return;
            using (new Handles.DrawingScope(Red))
            {
                var pts = new Vector3[issue.marks.Count * 2];
                for (int i = 0; i < issue.marks.Count; i++) { pts[2 * i] = issue.marks[i].a; pts[2 * i + 1] = issue.marks[i].b; }
                var depth = Handles.zTest;
                Handles.zTest = UnityEngine.Rendering.CompareFunction.Always; // seen through what is in front
                Handles.DrawLines(pts);
                Handles.zTest = depth;
                Handles.DrawWireDisc(issue.at, SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera.transform.forward : Vector3.up, HandleUtility.GetHandleSize(issue.at) * 0.15f);
            }
        }
    }
}
