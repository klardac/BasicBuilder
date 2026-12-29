using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.3: a 3.0 building's cutters in the Scene view (they are not objects): drawn as wires while the building or one of
    /// its parts is selected, a click on a cutter's dot selects it, a selected cutter is moved with a position handle and
    /// turned with a rotation handle. M7.3b: selected, the others' cut of what it cuts is made on a worker thread; dragged, it
    /// is previewed (the plan unchanged) and committed on letting go (one Undo step); Esc ends the drag as it was (no Undo).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanCutterGizmos
    {
        static readonly Color Wire = new Color(1f, 0.45f, 0.15f, 0.9f);
        static readonly Color Chosen = new Color(1f, 0.85f, 0.2f, 1f);
        static PlanCutter dragged; // a copy of the cutter while it is dragged
        static BuildingData draggedOn;

        static PlanCutterGizmos()
        {
            SceneView.duringSceneGui += OnScene;
            Undo.undoRedoPerformed += Drop; // an Undo mid-drag ends it: the plan undone shown, never the drag on it
        }

        static void OnScene(SceneView view)
        {
            if (!(BuilderContext.ActiveBuilding is BuildingData d) || d == null || !d.Usable) { Drop(); return; }
            var p = d.Plan;
            if (p.cutters == null || p.cutters.Count == 0) { Drop(); return; }
            DirectEdit.SelectedPart(out var sd, out var selected);
            if (sd != d) selected = PartId.None;
            if (dragged != null && (draggedOn != d || dragged.id != selected)) Drop();
            PlanMeshes.Prepare(d, BuildingPlanOps.Cutter(p, selected) != null ? selected : PartId.None);
            var e = Event.current;
            using (new Handles.DrawingScope(d.transform.localToWorldMatrix))
            {
                foreach (var c0 in p.cutters)
                {
                    var c = dragged != null && dragged.id == c0.id ? dragged : c0;
                    bool chosen = c.id == selected;
                    Handles.color = chosen ? Chosen : Wire;
                    Draw(p, c);
                    var m = PlanCutters.Centre(p, c);
                    float size = HandleUtility.GetHandleSize(d.transform.TransformPoint(m)) * 0.06f;
                    if (!chosen && Handles.Button(m, Quaternion.identity, size, size * 1.4f, Handles.DotHandleCap)) { DirectEdit.SelectId(d, c.id); e.Use(); }
                }
                var sel = BuildingPlanOps.Cutter(p, selected);
                if (sel == null) return;
                if (dragged != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    // as it was: the plan never changed
                    Drop();
                    GUIUtility.hotControl = 0;
                    e.Use();
                    return;
                }
                var shown = dragged ?? sel;
                var at = PlanCutters.Centre(p, shown);
                var turn = Quaternion.Euler(0f, shown.rotation, 0f);
                EditorGUI.BeginChangeCheck();
                var to = Handles.PositionHandle(at, Tools.pivotRotation == PivotRotation.Local ? turn : Quaternion.identity);
                var turned = Handles.Disc(turn, at, Vector3.up, HandleUtility.GetHandleSize(d.transform.TransformPoint(at)) * 0.9f, false, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    if (dragged == null) { dragged = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(sel)); draggedOn = d; }
                    var by = to - at;
                    if (dragged.heightMode == CutterHeight.SpanLevels) by.y = 0f; // M7.9d: its height follows its levels
                    dragged.position += by;
                    dragged.rotation = Mathf.DeltaAngle(0f, turned.eulerAngles.y);
                    PlanMeshes.PreviewCutter(d, dragged);
                }
                else if (dragged != null && GUIUtility.hotControl == 0) Commit(d); // let go
            }
        }

        // the drag's cutter into the plan: one Undo step; the preview ended
        static void Commit(BuildingData d)
        {
            var c = dragged;
            dragged = null;
            draggedOn = null;
            Undo.IncrementCurrentGroup();
            PlanFields.Commit(d, "Move Cutter", q =>
            {
                var x = BuildingPlanOps.Cutter(q, c.id);
                if (x == null) return;
                x.position = c.position;
                x.rotation = c.rotation;
            });
            PlanMeshes.EndPreview(d);
        }

        static void Drop()
        {
            if (dragged == null) return;
            var d = draggedOn;
            dragged = null;
            draggedOn = null;
            if (d != null) PlanMeshes.EndPreview(d);
        }

        static void Draw(BuildingPlan p, PlanCutter c)
        {
            var m = PlanCutters.Centre(p, c);
            PlanCutters.Span(p, c, out float y0, out float y1);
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
