using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Draws ghost levels (hidden ones marked G in the building's inspector) as outlines of their walls and floors.</summary>
    [InitializeOnLoad]
    internal static class LevelGhosts
    {
        static readonly Color Line = new Color(0.6f, 0.75f, 1f, 0.35f);

        static LevelGhosts()
        {
            SceneView.duringSceneGui += Draw;
        }

        static void Draw(SceneView view)
        {
            if (Event.current.type != EventType.Repaint) return;
            foreach (var l in UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuildingLevel>())
            {
                if (!LevelOps.IsGhost(l)) continue;
                Handles.color = Line;
                foreach (var w in l.GetComponentsInChildren<BuilderWall>())
                {
                    // the wall's own line (no joint or opening work: this runs every repaint)
                    float bottom = w.baseOffset, top = bottom + BuilderSystem.WallHeight(w);
                    using (new Handles.DrawingScope(Line, w.transform.localToWorldMatrix))
                        foreach (float y in new[] { bottom, top })
                        {
                            var pts = new System.Collections.Generic.List<Vector3>();
                            foreach (var p in w.points) pts.Add(new Vector3(p.position.x, y, p.position.y));
                            if (w.closed && pts.Count > 0) pts.Add(pts[0]);
                            Handles.DrawAAPolyLine(2f, pts.ToArray());
                        }
                }
                foreach (var f in l.GetComponentsInChildren<BuilderFloor>())
                {
                    var pts = new System.Collections.Generic.List<Vector3>();
                    foreach (var p in f.points) pts.Add(new Vector3(p.position.x, f.topOffset, p.position.y));
                    if (pts.Count > 0) pts.Add(pts[0]);
                    using (new Handles.DrawingScope(Line, f.transform.localToWorldMatrix)) Handles.DrawAAPolyLine(2f, pts.ToArray());
                }
            }
        }
    }
}
