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
        }
    }
}
