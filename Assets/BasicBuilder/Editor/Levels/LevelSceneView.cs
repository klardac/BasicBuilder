using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>Draws the selected building's level labels and the active level's grid in the Scene view.</summary>
    [InitializeOnLoad]
    internal static class LevelSceneView
    {
        static readonly List<Vector3> minor = new List<Vector3>();
        static readonly List<Vector3> major = new List<Vector3>();
        static GUIStyle labelStyle;

        static LevelSceneView()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        static void OnSceneGUI(SceneView view)
        {
            if (Event.current.type != EventType.Repaint) return;
            var b = LevelOps.SelectedBuilding();
            if (b == null) return;
            var s = BuilderSettings.instance;
            var levels = b.GetLevels();
            var active = b.ActiveLevel;
            Rect area = PlanArea(b);

            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = Color.white } };
            }
            var oldMatrix = Handles.matrix;
            var oldZ = Handles.zTest;
            foreach (var l in levels)
            {
                Handles.matrix = l.transform.localToWorldMatrix;
                bool isActive = l == active;
                Handles.zTest = CompareFunction.Always;
                Handles.color = isActive ? new Color(1f, 0.75f, 0.2f, 0.9f) : new Color(1f, 1f, 1f, 0.25f);
                // outline of the level's plan area
                var c0 = new Vector3(area.xMin, 0, area.yMin);
                var c1 = new Vector3(area.xMax, 0, area.yMin);
                var c2 = new Vector3(area.xMax, 0, area.yMax);
                var c3 = new Vector3(area.xMin, 0, area.yMax);
                Handles.DrawPolyLine(c0, c1, c2, c3, c0);
                labelStyle.normal.textColor = Handles.color;
                Handles.Label(c3, $" {l.name}  {l.elevation:+0.00;-0.00;0.00} m", labelStyle);
            }

            if (s.showLevelGrid && active != null)
            {
                Handles.matrix = active.transform.localToWorldMatrix;
                BuildGrid(area, s.SafeGrid);
                Handles.zTest = CompareFunction.LessEqual;
                Handles.color = new Color(1f, 1f, 1f, 0.07f);
                if (minor.Count > 0) Handles.DrawLines(minor.ToArray());
                Handles.color = new Color(1f, 1f, 1f, 0.2f);
                if (major.Count > 0) Handles.DrawLines(major.ToArray());
            }
            Handles.matrix = oldMatrix;
            Handles.zTest = oldZ;
        }

        /// <summary>Plan rectangle (building space x / z) around everything in the building, at least 20 x 20 m.</summary>
        static Rect PlanArea(Building b)
        {
            var inv = b.transform.worldToLocalMatrix;
            bool any = false;
            Vector2 min = Vector2.zero, max = Vector2.zero;
            foreach (var r in b.GetComponentsInChildren<Renderer>())
            {
                var bb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = inv.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? bb.min.x : bb.max.x, (i & 2) == 0 ? bb.min.y : bb.max.y, (i & 4) == 0 ? bb.min.z : bb.max.z));
                    var q = new Vector2(p.x, p.z);
                    if (!any) { min = max = q; any = true; }
                    else { min = Vector2.Min(min, q); max = Vector2.Max(max, q); }
                }
            }
            if (!any) { min = max = Vector2.zero; }
            min -= Vector2.one * 2f;
            max += Vector2.one * 2f;
            Vector2 c = (min + max) * 0.5f, size = Vector2.Max(max - min, new Vector2(20f, 20f));
            min = c - size * 0.5f;
            max = c + size * 0.5f;
            min = new Vector2(Mathf.Floor(min.x), Mathf.Floor(min.y));
            max = new Vector2(Mathf.Ceil(max.x), Mathf.Ceil(max.y));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        static void BuildGrid(Rect area, float step)
        {
            minor.Clear();
            major.Clear();
            int nx = Mathf.RoundToInt(area.width / step), nz = Mathf.RoundToInt(area.height / step);
            bool drawMinor = nx <= 600 && nz <= 600 && step < 0.999f;
            for (int i = 0; i <= nx; i++)
            {
                float x = area.xMin + i * step;
                bool isMajor = Mathf.Abs(x - Mathf.Round(x)) < 1e-3f;
                if (!isMajor && !drawMinor) continue;
                var list = isMajor ? major : minor;
                list.Add(new Vector3(x, 0, area.yMin));
                list.Add(new Vector3(x, 0, area.yMax));
            }
            for (int i = 0; i <= nz; i++)
            {
                float z = area.yMin + i * step;
                bool isMajor = Mathf.Abs(z - Mathf.Round(z)) < 1e-3f;
                if (!isMajor && !drawMinor) continue;
                var list = isMajor ? major : minor;
                list.Add(new Vector3(area.xMin, 0, z));
                list.Add(new Vector3(area.xMax, 0, z));
            }
        }
    }
}
