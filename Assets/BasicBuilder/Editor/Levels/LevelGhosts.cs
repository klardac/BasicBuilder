using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Draws ghost levels (hidden ones marked G in the building's inspector) as outlines of their walls and floors.</summary>
    [InitializeOnLoad]
    internal static class LevelGhosts
    {
        static readonly Color Line = new Color(0.6f, 0.75f, 1f, 0.35f);

        // the ghost levels, found again only when the hierarchy, the stage or a level's ghost mark changes: not every repaint
        static readonly System.Collections.Generic.List<BuildingLevel> ghosts = new System.Collections.Generic.List<BuildingLevel>();
        static bool stale = true;

        internal static void Stale() => stale = true;

        static LevelGhosts()
        {
            SceneView.duringSceneGui += Draw;
            EditorApplication.hierarchyChanged += Stale;
            UnityEditor.SceneManagement.PrefabStage.prefabStageOpened += _ => Stale();
            UnityEditor.SceneManagement.PrefabStage.prefabStageClosing += _ => Stale();
        }

        static void Draw(SceneView view)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (stale)
            {
                stale = false;
                ghosts.Clear();
                foreach (var g in UnityEditor.SceneManagement.StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuildingLevel>())
                    if (LevelOps.IsGhost(g)) ghosts.Add(g);
            }
            foreach (var l in ghosts)
            {
                if (l == null) continue;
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
