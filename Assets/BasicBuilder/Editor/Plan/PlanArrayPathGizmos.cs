using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.9a: a selected Path array's corners in the Scene view: its line drawn, each corner dragged on its source's level
    /// (committed on letting go, one Undo step; Esc ends the drag as it was), Shift+click on a side's middle adds a corner
    /// there, Ctrl+click on a corner removes it (an open path keeps two, a closed one three).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanArrayPathGizmos
    {
        static readonly Color Line = new Color(0.35f, 0.8f, 1f, 0.9f);
        static List<Vector2> dragged; // the path while a corner is dragged
        static PartId draggedArray;

        static PlanArrayPathGizmos()
        {
            SceneView.duringSceneGui += OnScene;
            Undo.undoRedoPerformed += () => dragged = null;
        }

        static void OnScene(SceneView view)
        {
            if (!(BuilderContext.ActiveBuilding is BuildingData d) || d == null || !d.Usable) { dragged = null; return; }
            DirectEdit.SelectedPart(out var sd, out var selected);
            var a = sd == d ? BuildingPlanOps.Array(d.Plan, selected) : null;
            if (a == null || a.type != ArrayType.Path || a.path == null) { dragged = null; return; }
            if (dragged != null && draggedArray != a.id) dragged = null;
            var pts = dragged ?? a.path;
            float y = Floor(d, a);
            var e = Event.current;
            using (new Handles.DrawingScope(d.transform.localToWorldMatrix))
            {
                Vector3 W(Vector2 q) => new Vector3(q.x, y, q.y);
                Handles.color = Line;
                var line = new List<Vector3>();
                foreach (var q in pts) line.Add(W(q));
                if (a.closed && pts.Count > 2) line.Add(W(pts[0]));
                Handles.DrawAAPolyLine(3f, line.ToArray());
                if (dragged != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { dragged = null; GUIUtility.hotControl = 0; e.Use(); return; }
                int min = a.closed ? 3 : 2;
                for (int k = 0; k < pts.Count; k++)
                {
                    var at = W(pts[k]);
                    float size = HandleUtility.GetHandleSize(d.transform.TransformPoint(at)) * 0.08f;
                    if ((e.control || e.command) && pts.Count > min)
                    {
                        if (Handles.Button(at, Quaternion.identity, size, size * 1.4f, Handles.DotHandleCap))
                        {
                            int i = k, n = pts.Count;
                            PlanFields.Commit(d, "Remove Path Corner", q => { var ap = BuildingPlanOps.Array(q, a.id); if (ap != null && ap.path.Count == n) ap.path.RemoveAt(i); });
                            e.Use();
                            return;
                        }
                        continue;
                    }
                    EditorGUI.BeginChangeCheck();
                    var to = Handles.FreeMoveHandle(at, size, Vector3.zero, Handles.DotHandleCap);
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (dragged == null) { dragged = new List<Vector2>(a.path); draggedArray = a.id; }
                        dragged[k] = new Vector2(to.x, to.z);
                    }
                }
                // Shift: a dot on each side's middle adds a corner there
                if (e.shift)
                {
                    int segs = a.closed ? pts.Count : pts.Count - 1;
                    for (int k = 0; k < segs; k++)
                    {
                        var mid = (pts[k] + pts[(k + 1) % pts.Count]) * 0.5f;
                        var at = W(mid);
                        float size = HandleUtility.GetHandleSize(d.transform.TransformPoint(at)) * 0.06f;
                        if (Handles.Button(at, Quaternion.identity, size, size * 1.4f, Handles.CircleHandleCap))
                        {
                            int i = k + 1, n = pts.Count;
                            PlanFields.Commit(d, "Add Path Corner", q => { var ap = BuildingPlanOps.Array(q, a.id); if (ap != null && ap.path.Count == n) ap.path.Insert(i, mid); });
                            e.Use();
                            return;
                        }
                    }
                }
            }
            if (dragged != null && GUIUtility.hotControl == 0)
            {
                // let go: the moved path into the plan
                var path = dragged;
                dragged = null;
                PlanFields.Commit(d, "Move Path Corner", q => { var ap = BuildingPlanOps.Array(q, a.id); if (ap != null) ap.path = new List<Vector2>(path); });
            }
        }

        // the floor of the level its first source is on (the building's ground else)
        static float Floor(BuildingData d, PlanArray a)
        {
            var p = d.Plan;
            foreach (var s in a.sources)
            {
                PartId level = BuildingPlanOps.Column(p, s)?.level ?? BuildingPlanOps.Stairs(p, s)?.level ?? BuildingPlanOps.Wall(p, s)?.level ?? BuildingPlanOps.Railing(p, s)?.level ?? PartId.None;
                int i = p.levels.FindIndex(l => l.id == level);
                if (i >= 0) return p.levels[i].elevation + 0.05f;
            }
            return 0.05f;
        }
    }
}
