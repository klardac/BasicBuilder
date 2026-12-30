using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// G20 (M9.5): a 3.0 part preset dragged from the Library (or the Project window) onto a part of a 3.0 building in the
    /// Scene view: applied to that part when it fits (its kind; a door's on a door), one Undo step; its place and shape kept.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanPresetDrop
    {
        static string label;
        static Vector2 at;

        static PlanPresetDrop() { SceneView.duringSceneGui += OnSceneGUI; }

        static void OnSceneGUI(SceneView view)
        {
            var e = Event.current;
            if (e.type == EventType.DragExited) { label = null; return; }
            var preset = DragAndDrop.objectReferences.OfType<PlanPartPreset>().FirstOrDefault();
            if (preset == null) return;
            if (e.type == EventType.Repaint && label != null)
            {
                Handles.BeginGUI();
                GUI.Label(new Rect(at + new Vector2(16f, 8f), EditorStyles.helpBox.CalcSize(new GUIContent(label)) + new Vector2(8f, 4f)), label, EditorStyles.helpBox);
                Handles.EndGUI();
                return;
            }
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            at = e.mousePosition;
            if (!PaintTool.PlanHit(e.mousePosition, out var hit)) { label = null; DragAndDrop.visualMode = DragAndDropVisualMode.Rejected; e.Use(); return; }
            bool fits = PlanPresets.Fits(preset, hit.data.Plan, hit.kind, hit.index);
            label = fits ? $"{preset.name} on {hit.data.name}: {hit.kind}" : $"{preset.name} is a {preset.kind} preset{(preset.kind == PartKind.Opening ? " (" + preset.opening.kind + ")" : "")}: not for this {hit.kind}";
            DragAndDrop.visualMode = fits ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
            if (e.type == EventType.DragPerform && fits)
            {
                DragAndDrop.AcceptDrag();
                Drop(hit, preset);
                label = null;
            }
            e.Use();
            view.Repaint();
        }

        /// <summary>The preset applied to the part hit, when it fits; whether it was.</summary>
        internal static bool Drop(PaintHit hit, PlanPartPreset preset) =>
            hit.data != null && PlanPresets.Fits(preset, hit.data.Plan, hit.kind, hit.index) && PlanPresets.Apply(hit.data, preset, hit.kind, hit.index);
    }
}
