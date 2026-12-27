using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.3: a 3.0 building's cutters in the Scene view (they are not objects): drawn as wires while the building or one of
    /// its parts is selected, a click on a cutter's dot selects it, a selected cutter is moved with a position handle and
    /// turned with a rotation handle (one Undo step per drag).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanCutterGizmos
    {
        static readonly Color Wire = new Color(1f, 0.45f, 0.15f, 0.9f);
        static readonly Color Chosen = new Color(1f, 0.85f, 0.2f, 1f);
        static int dragGroup = -1;

        static PlanCutterGizmos() => SceneView.duringSceneGui += OnScene;

        static void OnScene(SceneView view)
        {
            if (!(BuilderContext.ActiveBuilding is BuildingData d) || d == null || !d.Usable) return;
            var p = d.Plan;
            if (p.cutters == null || p.cutters.Count == 0) return;
            DirectEdit.SelectedPart(out var sd, out var selected);
            if (sd != d) selected = PartId.None;
            var e = Event.current;
            using (new Handles.DrawingScope(d.transform.localToWorldMatrix))
            {
                foreach (var c in p.cutters)
                {
                    bool chosen = c.id == selected;
                    Handles.color = chosen ? Chosen : Wire;
                    Draw(p, c);
                    var m = PlanCutters.Centre(p, c);
                    float size = HandleUtility.GetHandleSize(d.transform.TransformPoint(m)) * 0.06f;
                    if (!chosen && Handles.Button(m, Quaternion.identity, size, size * 1.4f, Handles.DotHandleCap)) { DirectEdit.SelectId(d, c.id); e.Use(); }
                }
                var sel = BuildingPlanOps.Cutter(p, selected);
                if (sel == null) return;
                var at = PlanCutters.Centre(p, sel);
                var turn = Quaternion.Euler(0f, sel.rotation, 0f);
                EditorGUI.BeginChangeCheck();
                var to = Handles.PositionHandle(at, Tools.pivotRotation == PivotRotation.Local ? turn : Quaternion.identity);
                var turned = Handles.Disc(turn, at, Vector3.up, HandleUtility.GetHandleSize(d.transform.TransformPoint(at)) * 0.9f, false, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    // the drag's edits one Undo step
                    if (dragGroup < 0 || GUIUtility.hotControl == 0) { Undo.IncrementCurrentGroup(); dragGroup = Undo.GetCurrentGroup(); }
                    var id = sel.id;
                    var move = to - at;
                    float yaw = turned.eulerAngles.y;
                    PlanFields.Commit(d, "Move Cutter", q =>
                    {
                        var x = BuildingPlanOps.Cutter(q, id);
                        x.position += move;
                        x.rotation = Mathf.DeltaAngle(0f, yaw);
                    });
                    Undo.CollapseUndoOperations(dragGroup);
                }
                if (e.type == EventType.MouseUp) dragGroup = -1;
            }
        }

        static void Draw(BuildingPlan p, PlanCutter c)
        {
            var m = PlanCutters.Centre(p, c);
            float y0 = m.y - c.size.y * 0.5f, y1 = m.y + c.size.y * 0.5f;
            var o = PlanCutters.Outline(c);
            for (int i = 0; i < o.Count; i++)
            {
                var a = o[i]; var b = o[(i + 1) % o.Count];
                Vector3 a0 = new Vector3(m.x + a.x, y0, m.z + a.y), b0 = new Vector3(m.x + b.x, y0, m.z + b.y);
                Vector3 a1 = new Vector3(a0.x, y1, a0.z), b1 = new Vector3(b0.x, y1, b0.z);
                Handles.DrawLine(a0, b0, 1.5f);
                Handles.DrawLine(a1, b1, 1.5f);
                if (c.shape != PlanCutterShape.Cylinder || i % Mathf.Max(1, o.Count / 8) == 0) Handles.DrawLine(a0, a1, 1.5f);
            }
        }
    }
}
