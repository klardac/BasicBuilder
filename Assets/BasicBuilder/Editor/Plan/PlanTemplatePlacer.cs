using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.9c: a room template placed on the active level of the selected 3.0 building: it follows the mouse (10 cm steps),
    /// R turns it a quarter, X and Z mirror it, a click places it (one Undo step), Esc stops. Drawn green where it goes, red
    /// (with why) where it does not.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanTemplatePlacer
    {
        static PlanRoomTemplate placing;
        static int turns;
        static bool mirrorX, mirrorZ, checkedOnce;
        static Vector2 lastAt;
        static string why;

        static PlanTemplatePlacer() => SceneView.duringSceneGui += OnScene;

        public static bool Active => placing != null;

        public static void Start(PlanRoomTemplate t)
        {
            placing = t; turns = 0; mirrorX = mirrorZ = false; checkedOnce = false;
            SceneView.lastActiveSceneView?.Focus();
        }

        public static void Stop() { placing = null; SceneView.RepaintAll(); }

        static void OnScene(SceneView view)
        {
            if (placing == null) return;
            var e = Event.current;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(control);
            if (e.type == EventType.KeyDown)
            {
                bool used = true;
                if (e.keyCode == KeyCode.Escape) Stop();
                else if (e.keyCode == KeyCode.R) turns++;
                else if (e.keyCode == KeyCode.X) mirrorX = !mirrorX;
                else if (e.keyCode == KeyCode.Z) mirrorZ = !mirrorZ;
                else used = false;
                if (used) { checkedOnce = false; e.Use(); view.Repaint(); if (placing == null) return; }
            }
            if (!(BuilderContext.ActiveBuilding is BuildingData d) || d == null || !d.Usable)
            {
                Handles.BeginGUI();
                GUI.Label(new Rect(10f, 10f, 420f, 20f), $"Placing {placing.name}: select a 3.0 building (Esc stops).", EditorStyles.whiteLabel);
                Handles.EndGUI();
                return;
            }
            var level = BuilderContext.ActiveLevelId;
            int li = d.Plan.levels.FindIndex(l => l.id == level);
            float y = li >= 0 ? d.Plan.levels[li].elevation : 0f;
            var plane = new Plane(d.transform.up, d.transform.TransformPoint(new Vector3(0f, y, 0f)));
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (!plane.Raycast(ray, out float hit)) return;
            var local = d.transform.InverseTransformPoint(ray.GetPoint(hit));
            var at = new Vector2(Mathf.Round(local.x * 10f) / 10f, Mathf.Round(local.z * 10f) / 10f);
            if (!checkedOnce || at != lastAt)
            {
                why = PlanRoomTemplates.Check(d, level, placing, at, turns, mirrorX, mirrorZ);
                lastAt = at;
                checkedOnce = true;
                view.Repaint();
            }
            if (e.type == EventType.Repaint)
            {
                using (new Handles.DrawingScope(d.transform.localToWorldMatrix))
                {
                    Handles.color = why == null ? new Color(0.3f, 1f, 0.45f, 1f) : new Color(1f, 0.3f, 0.25f, 1f);
                    foreach (var w in placing.walls)
                    {
                        var pts = new Vector3[w.corners.Count + (w.closed ? 1 : 0)];
                        for (int k = 0; k < pts.Length; k++)
                        {
                            var q = PlanRoomTemplates.Move(w.corners[k % w.corners.Count].position, at, turns, mirrorX, mirrorZ);
                            pts[k] = new Vector3(q.x, y + 0.05f, q.y);
                        }
                        Handles.DrawAAPolyLine(4f, pts);
                    }
                    Handles.Label(new Vector3(at.x, y + 0.3f, at.y), (why == null ? placing.name : why) + "\nClick: place · R: turn · X / Z: mirror · Esc: stop", EditorStyles.whiteMiniLabel);
                }
            }
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                GUIUtility.hotControl = 0;
                e.Use();
                if (why != null) { BuilderToolRouter.Refuse(why); return; }
                if (!BuilderToolRouter.Confirm(d, Capability.CreateRoom, "Rooms")) return;
                PlanRoomTemplates.Place(d, level, placing, at, turns, mirrorX, mirrorZ, out var refused);
                if (refused != null) BuilderToolRouter.Refuse(refused);
                else if (!e.shift) Stop(); // Shift: place more
            }
        }
    }
}
