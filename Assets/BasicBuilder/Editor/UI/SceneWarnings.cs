using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Shows problems where they are: an opening its wall had to leave out gets a red outline and the reason; a
    /// selected part with warnings shows them next to it.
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
                Object part = null;
                if (go.TryGetComponent<BuilderWall>(out var w)) part = w;
                else if (go.TryGetComponent<BuilderFloor>(out var f)) part = f;
                else if (go.TryGetComponent<BuilderRoof>(out var rf)) part = rf;
                else if (go.TryGetComponent<BuilderRoofWindow>(out var rw)) part = rw;
                else if (go.TryGetComponent<BuilderChimney>(out var ch)) part = ch;
                else if (go.TryGetComponent<BuilderCutTarget>(out var ct)) part = ct;
                if (part == null) continue;
                var list = BuilderSystem.Warnings(part);
                if (list.Count == 0) continue;
                var r = go.GetComponent<Renderer>();
                Vector3 p = r != null ? r.bounds.center + Vector3.up * r.bounds.extents.y : go.transform.position;
                Handles.Label(p, " ! " + string.Join("\n ! ", list), style);
            }
        }
    }
}
