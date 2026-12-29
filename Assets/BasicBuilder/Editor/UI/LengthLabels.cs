using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Every wall's side lengths in the Scene view, when turned on (toolbar: Lengths). Hidden levels are skipped.</summary>
    [InitializeOnLoad]
    internal static class LengthLabels
    {
        const string Pref = "BasicBuilder.ShowLengths";
        public static bool Show { get => EditorPrefs.GetBool(Pref, false); set => EditorPrefs.SetBool(Pref, value); }

        static LengthLabels()
        {
            SceneView.duringSceneGui += Draw;
        }

        static void Draw(SceneView view)
        {
            if (!Show || Event.current.type != EventType.Repaint) return;
            var svm = SceneVisibilityManager.instance;
            foreach (var w in StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuilderWall>())
            {
                if (!w.isActiveAndEnabled || svm.IsHidden(w.gameObject, false)) continue;
                var t = w.transform;
                float y = w.baseOffset + BuilderSystem.WallHeight(w) + 0.15f;
                int n = w.points.Count, segs = w.closed && n >= 3 ? n : n - 1;
                for (int i = 0; i < segs; i++)
                {
                    Vector2 a = w.points[i].position, b = w.points[(i + 1) % n].position;
                    Handles.Label(t.TransformPoint(new Vector3((a.x + b.x) * 0.5f, y, (a.y + b.y) * 0.5f)), Units.Length((b - a).magnitude), EditorStyles.whiteMiniLabel);
                }
            }
            // M7.7: a 3.0 building's walls
            foreach (var d in StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuildingData>())
            {
                if (!d.isActiveAndEnabled || d.Plan == null || svm.IsHidden(d.gameObject, false)) continue;
                foreach (var (at, text) in Of(d)) Handles.Label(d.transform.TransformPoint(at), text, EditorStyles.whiteMiniLabel);
            }
        }

        static readonly System.Collections.Generic.Dictionary<BuildingData, (int revision, System.Collections.Generic.List<(Vector3, string)> labels)> cache =
            new System.Collections.Generic.Dictionary<BuildingData, (int, System.Collections.Generic.List<(Vector3, string)>)>();

        /// <summary>A 3.0 building's edge lengths, each over the middle of its edge (in the building's space).</summary>
        internal static System.Collections.Generic.List<(Vector3, string)> Of(BuildingData d)
        {
            if (cache.TryGetValue(d, out var c) && c.revision == d.Revision) return c.labels;
            var l = new System.Collections.Generic.List<(Vector3, string)>();
            var p = d.Plan;
            for (int wi = 0; wi < p.walls.Count; wi++)
            {
                var w = p.walls[wi];
                float y = PlanGeometry.Spec(p, wi).top + 0.15f;
                for (int i = 0; i < w.EdgeCount; i++)
                {
                    Vector2 a = w.corners[i].position, b = w.corners[(i + 1) % w.corners.Count].position;
                    l.Add((new Vector3((a.x + b.x) * 0.5f, y, (a.y + b.y) * 0.5f), Units.Length((b - a).magnitude)));
                }
            }
            if (cache.Count > 256) cache.Clear();
            cache[d] = (d.Revision, l);
            return l;
        }
    }
}
