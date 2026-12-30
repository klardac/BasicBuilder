using System;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.4: handles on the selected part only: a wall face's height (the arrow on its top); an opening's sides (its width,
    /// the other side kept), its top (its height) and a window's bottom (its sill, the top kept). Shown while it is selected and
    /// nothing is dragged; a handle drags a preview of the part and is one Undo step when let go; steps of the Grid, Ctrl free.
    /// </summary>
    [InitializeOnLoad]
    internal static class SmartHandles
    {
        static readonly Color Colour = new Color(0.05f, 0.88f, 0.68f);

        static SmartHandles() => SceneView.duringSceneGui += OnGUI;

        internal enum Grip { WallHeight, OpeningLeft, OpeningRight, OpeningTop, OpeningSill }

        internal struct Handle
        {
            public Grip grip;
            public Vector3 at, along; // in the building's space: where, and the way it moves
        }

        static float Elevation(BuildingPlan p, PartId level)
        {
            int i = p.levels.FindIndex(l => l.id == level);
            return i >= 0 ? p.levels[i].elevation : 0f;
        }

        /// <summary>The selected part's handles (none for a part that has none).</summary>
        internal static System.Collections.Generic.List<Handle> Of(BuildingData d, PlanPart part)
        {
            var list = new System.Collections.Generic.List<Handle>();
            var p = d.Plan;
            switch (part.kind)
            {
                case PartKind.Edge:
                {
                    var w = p.walls[part.wall];
                    if (part.index >= w.EdgeCount) break;
                    var a = w.corners[part.index].position;
                    var b = w.corners[(part.index + 1) % w.corners.Count].position;
                    var m = (a + b) * 0.5f;
                    float top = Elevation(p, w.level) + w.baseOffset + PlanGeometry.WallHeight(p, w);
                    list.Add(new Handle { grip = Grip.WallHeight, at = new Vector3(m.x, top, m.y), along = Vector3.up });
                    break;
                }
                case PartKind.Opening:
                {
                    var o = p.openings[part.index];
                    var w = BuildingPlanOps.Wall(p, o.wall);
                    int k = w != null ? BuildingPlanOps.EdgeStart(w, o.edge) : -1;
                    if (k < 0) break;
                    var a = w.corners[k].position;
                    var dir2 = (w.corners[(k + 1) % w.corners.Count].position - a).normalized;
                    var dir = new Vector3(dir2.x, 0f, dir2.y);
                    var c2 = a + dir2 * o.along;
                    float y0 = Elevation(p, w.level) + o.bottom;
                    var c = new Vector3(c2.x, y0 + o.height * 0.5f, c2.y);
                    list.Add(new Handle { grip = Grip.OpeningLeft, at = c - dir * (o.width * 0.5f), along = -dir });
                    list.Add(new Handle { grip = Grip.OpeningRight, at = c + dir * (o.width * 0.5f), along = dir });
                    list.Add(new Handle { grip = Grip.OpeningTop, at = new Vector3(c.x, y0 + o.height, c.z), along = Vector3.up });
                    if (o.kind == OpeningKind.Window) list.Add(new Handle { grip = Grip.OpeningSill, at = new Vector3(c.x, y0, c.z), along = Vector3.down });
                    break;
                }
            }
            return list;
        }

        /// <summary>The change a handle moved by <paramref name="by"/> (metres along its way) makes, on a plan as the drag began.</summary>
        internal static Action<BuildingPlan> Change(BuildingData d, PlanPart part, Grip grip, float by)
        {
            var p = d.Plan;
            switch (grip)
            {
                case Grip.WallHeight:
                {
                    var w = p.walls[part.wall];
                    float h = Mathf.Max(0.05f, PlanGeometry.WallHeight(p, w) + by);
                    int wi = part.wall;
                    return q => { q.walls[wi].height = h; q.walls[wi].autoHeight = false; };
                }
                default:
                {
                    int i = part.index;
                    var o = p.openings[i];
                    float min = PlanDrag.MinOpening;
                    float width = o.width, along = o.along, bottom = o.bottom, height = o.height;
                    switch (grip)
                    {
                        case Grip.OpeningRight: width = Mathf.Max(min, o.width + by); along = o.along + (width - o.width) * 0.5f; break;
                        case Grip.OpeningLeft: width = Mathf.Max(min, o.width + by); along = o.along - (width - o.width) * 0.5f; break;
                        case Grip.OpeningTop: height = Mathf.Max(min, o.height + by); break;
                        case Grip.OpeningSill: height = Mathf.Max(min, o.height + by); bottom = Mathf.Max(0f, o.bottom - (height - o.height)); height = o.height + (o.bottom - bottom); break;
                    }
                    return q => { var x = q.openings[i]; x.width = width; x.along = along; x.bottom = bottom; x.height = height; q.openings[i] = x; };
                }
            }
        }

        static string Name(Grip g) => g == Grip.WallHeight ? "Wall Height" : g == Grip.OpeningTop ? "Opening Height" : g == Grip.OpeningSill ? "Sill Height" : "Opening Width";

        static void OnGUI(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || DirectEdit.Busy || Tools.current == Tool.Custom) return;
            if (!DirectEdit.SelectedPart(out var d, out var id) || d == null || !d.Usable || !d.TryFind(id, out var part)) return;
            var handles = Of(d, part);
            if (handles.Count == 0) return;
            var e = Event.current;
            var t = d.transform;
            using (new Handles.DrawingScope(Colour, t.localToWorldMatrix))
                foreach (var h in handles)
                {
                    float size = HandleUtility.GetHandleSize(t.TransformPoint(h.at)) * 0.09f;
                    EditorGUI.BeginChangeCheck();
                    var to = Handles.Slider(h.at, h.along, size, Handles.CubeHandleCap, 0f);
                    if (!EditorGUI.EndChangeCheck()) continue;
                    float by = Vector3.Dot(to - h.at, h.along);
                    if (!(e.control || e.command)) by = PlanDrag.Snap(by); // the Grid's steps (Ctrl: free)
                    PlanFields.Drag.Move(d, Name(h.grip), Change(d, part, h.grip, by), part.kind == PartKind.Edge ? PartKind.Wall : part.kind, part.kind == PartKind.Edge ? part.wall : part.index, id);
                }
        }
    }
}
