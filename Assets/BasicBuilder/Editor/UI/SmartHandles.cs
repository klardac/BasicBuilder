using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.4: handles on the selected part only. A wall face: its height (the arrow on its top; Auto Height goes off, and the
    /// view says so) and its thickness (on its face). An opening: its sides (its width, the other side kept), its top (its
    /// height) and a window's bottom (its sill, the top kept). A roof: its pitch (its middle's height) and its overhang (an
    /// edge). Stairs: their width and their length (the step's going); a spiral's radius. A column: its height and width. An
    /// array: its spacing and its count. Generated furniture: its width, depth and height. Shown while it is selected and
    /// nothing is dragged; a handle drags a preview of the part and is one Undo step when let go; steps of the Grid, Ctrl
    /// (or Snap off) free.
    /// </summary>
    [InitializeOnLoad]
    internal static class SmartHandles
    {
        static Color Colour => DirectEdit.Accent;

        static SmartHandles() => SceneView.duringSceneGui += OnGUI;

        internal enum Grip
        {
            WallHeight, OpeningLeft, OpeningRight, OpeningTop, OpeningSill, WallThickness, RoofPitch, RoofOverhang,
            StairsWidth, StairsLength, SpiralRadius, ColumnHeight, ColumnWidth, ArraySpacing, ArrayCount, ArraySpacing2, ArrayCount2,
            FurnitureWidth, FurnitureDepth, FurnitureHeight,
        }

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

        static Vector3 Flat(Vector2 v, float y) => new Vector3(v.x, y, v.y);

        // M10.6: where an array's source stands (a column's foot: PartPoint knows no columns, an array of columns had no handles)
        static bool SourcePoint(BuildingPlan p, PartId id, out Vector3 at)
        {
            var c = p.columns.Find(x => x.id == id);
            if (c != null) { at = Flat(c.position, Elevation(p, c.level) + c.baseOffset); return true; }
            return PlanGeometry.PartPoint(p, id, out at);
        }

        // a column's height as drawn (Auto Height: its level's clear height)
        static float ColumnHeight(BuildingPlan p, PlanColumn c)
        {
            if (!c.autoHeight) return Mathf.Max(0.05f, c.height);
            int li = p.levels.FindIndex(l => l.id == c.level);
            return li < 0 ? Mathf.Max(0.05f, c.height) : Mathf.Max(0.05f, PlanGeometry.ClearHeight(p, p.levels[li]) - c.baseOffset);
        }

        // a roof's outline, its middle and half its narrower side (what its pitch rises over)
        static bool RoofShape(BuildingPlan p, PlanRoof r, out List<Vector2> outline, out Vector2 mid, out float half)
        {
            outline = PlanGeometry.RoofOutline(p, r).ConvertAll(q => q.position);
            mid = Vector2.zero; half = 0f;
            if (outline.Count < 3) return false;
            Vector2 lo = outline[0], hi = outline[0];
            foreach (var q in outline) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            mid = (lo + hi) * 0.5f;
            half = Mathf.Max(0.1f, Mathf.Min(hi.x - lo.x, hi.y - lo.y) * 0.5f);
            return true;
        }

        /// <summary>The selected part's handles (none for a part that has none).</summary>
        internal static List<Handle> Of(BuildingData d, PlanPart part)
        {
            var list = new List<Handle>();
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
                    float y0 = Elevation(p, w.level) + w.baseOffset, h = PlanGeometry.WallHeight(p, w);
                    list.Add(new Handle { grip = Grip.WallHeight, at = Flat(m, y0 + h), along = Vector3.up });
                    var dir = (b - a).normalized;
                    var side = new Vector2(-dir.y, dir.x);
                    // on its face, a quarter along (its height's arrow and the labels keep the middle)
                    list.Add(new Handle { grip = Grip.WallThickness, at = Flat(Vector2.Lerp(a, b, 0.25f) + side * (w.thickness * 0.5f), y0 + h * 0.5f), along = Flat(side, 0f) });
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
                case PartKind.Roof:
                {
                    var r = p.roofs[part.index];
                    if (!RoofShape(p, r, out var outline, out var mid, out float half)) break;
                    float y = PlanGeometry.RoofBase(p, r);
                    if (r.type != RoofType.Flat) list.Add(new Handle { grip = Grip.RoofPitch, at = Flat(mid, y + half * Mathf.Tan(r.pitch * Mathf.Deg2Rad)), along = Vector3.up });
                    // the overhang on the first edge, out from the middle
                    Vector2 a = outline[0], b = outline[1], em = (a + b) * 0.5f, e = (b - a).normalized, n = new Vector2(-e.y, e.x);
                    if (Vector2.Dot(n, em - mid) < 0f) n = -n;
                    list.Add(new Handle { grip = Grip.RoofOverhang, at = Flat(em + n * r.overhang, y), along = Flat(n, 0f) });
                    break;
                }
                case PartKind.Stairs:
                {
                    var st = p.stairs[part.index];
                    var origin = PlanGeometry.StairsOrigin(p, st);
                    if (st.kind == StairsKind.Spiral)
                    {
                        var out2 = Quaternion.Euler(0f, st.rotation, 0f) * Vector3.forward;
                        list.Add(new Handle { grip = Grip.SpiralRadius, at = origin + out2 * st.spiral.outerRadius + Vector3.up * 0.1f, along = out2 });
                        break;
                    }
                    var lay = StairMesher.Plan(PlanGeometry.Stairs(p, st));
                    if (lay.modules.Count == 0) break;
                    var first = lay.modules[0];
                    var turn = PlanGeometry.StairsTurn(st);
                    Vector3 At(float along, float across, float y) => origin + turn * first.Point(along, across, y);
                    float mid = first.y0 + 0.05f;
                    list.Add(new Handle { grip = Grip.StairsWidth, at = At(first.length * 0.5f, first.acrossMax, mid), along = (turn * first.Right).normalized });
                    if (first.kind == StairModuleKind.Flight && first.length > 0.05f)
                        list.Add(new Handle { grip = Grip.StairsLength, at = At(first.length, 0f, first.y1 + 0.05f), along = (turn * first.dir).normalized });
                    break;
                }
                case PartKind.Column:
                {
                    var c = p.columns[part.index];
                    float y0 = Elevation(p, c.level) + c.baseOffset, h = ColumnHeight(p, c);
                    var x = Quaternion.Euler(0f, c.rotation, 0f) * Vector3.right;
                    list.Add(new Handle { grip = Grip.ColumnHeight, at = Flat(c.position, y0 + h), along = Vector3.up });
                    list.Add(new Handle { grip = Grip.ColumnWidth, at = Flat(c.position, y0 + h * 0.5f) + x * (c.width * 0.5f), along = x });
                    break;
                }
                case PartKind.Array:
                {
                    var a = p.arrays[part.index];
                    if (a.type != ArrayType.Linear && a.type != ArrayType.Grid || a.sources.Count == 0 || !SourcePoint(p, a.sources[0], out var o)) break;
                    void Axis(Vector3 step, int count, Grip spacing, Grip number)
                    {
                        if (step.sqrMagnitude < 1e-6f) return;
                        var dir = step.normalized;
                        list.Add(new Handle { grip = spacing, at = o + step + Vector3.up * 0.3f, along = dir });
                        list.Add(new Handle { grip = number, at = o + step * Mathf.Max(1, count - 1) + dir * 0.6f + Vector3.up * 0.3f, along = dir });
                    }
                    Axis(a.step, a.countX, Grip.ArraySpacing, Grip.ArrayCount);
                    if (a.type == ArrayType.Grid) Axis(a.secondStep, a.countY, Grip.ArraySpacing2, Grip.ArrayCount2);
                    break;
                }
                case PartKind.Furniture:
                {
                    var f = p.furniture[part.index];
                    if (f.source != FurnitureSource.Generated || f.model == null) break;
                    var pose = PlanFurnitureDraw.Pose(p, f);
                    var s = f.model.size;
                    var right = pose.MultiplyVector(Vector3.right).normalized;
                    var fwd = pose.MultiplyVector(Vector3.forward).normalized;
                    list.Add(new Handle { grip = Grip.FurnitureWidth, at = pose.MultiplyPoint3x4(new Vector3(s.x * 0.5f, s.y * 0.5f, 0f)), along = right });
                    list.Add(new Handle { grip = Grip.FurnitureDepth, at = pose.MultiplyPoint3x4(new Vector3(0f, s.y * 0.5f, s.z * 0.5f)), along = fwd });
                    list.Add(new Handle { grip = Grip.FurnitureHeight, at = pose.MultiplyPoint3x4(new Vector3(0f, s.y, 0f)), along = Vector3.up });
                    break;
                }
            }
            return list;
        }

        /// <summary>The change a handle moved by <paramref name="by"/> (metres along its way) makes, on a plan as the drag began.</summary>
        internal static Action<BuildingPlan> Change(BuildingData d, PlanPart part, Grip grip, float by)
        {
            var p = d.Plan;
            int i = part.index;
            switch (grip)
            {
                case Grip.WallHeight:
                {
                    var w = p.walls[part.wall];
                    float h = Mathf.Max(0.05f, PlanGeometry.WallHeight(p, w) + by);
                    int wi = part.wall;
                    return q => { q.walls[wi].height = h; q.walls[wi].autoHeight = false; };
                }
                case Grip.WallThickness:
                {
                    // both faces move (the wall stays on its line): the face under the mouse follows it
                    float t = Mathf.Max(0.02f, p.walls[part.wall].thickness + by * 2f);
                    int wi = part.wall;
                    return q => q.walls[wi].thickness = t;
                }
                case Grip.RoofPitch:
                {
                    var r = p.roofs[i];
                    RoofShape(p, r, out _, out _, out float half);
                    float rise = Mathf.Max(0.01f, half * Mathf.Tan(r.pitch * Mathf.Deg2Rad) + by);
                    float pitch = Mathf.Clamp(Mathf.Atan2(rise, half) * Mathf.Rad2Deg, 5f, 70f);
                    return q => q.roofs[i].pitch = pitch;
                }
                case Grip.RoofOverhang:
                {
                    float o = Mathf.Max(0f, p.roofs[i].overhang + by);
                    return q => q.roofs[i].overhang = o;
                }
                case Grip.StairsWidth:
                {
                    float w = Mathf.Max(0.3f, p.stairs[i].width + by * 2f);
                    return q => q.stairs[i].width = w;
                }
                case Grip.StairsLength:
                {
                    // its flights longer or shorter: the step's going (the steps' count is the rise's)
                    var st = p.stairs[i];
                    var first = StairMesher.Plan(PlanGeometry.Stairs(p, st)).modules[0];
                    float going = Mathf.Max(0.1f, st.going * Mathf.Max(0.05f, first.length + by) / Mathf.Max(0.05f, first.length));
                    return q => q.stairs[i].going = going;
                }
                case Grip.SpiralRadius:
                {
                    var sp = p.stairs[i].spiral;
                    float outer = Mathf.Max(Mathf.Max(0.4f, sp.innerRadius + 0.3f), sp.outerRadius + by);
                    return q => { var x = q.stairs[i].spiral; x.outerRadius = outer; q.stairs[i].spiral = x; };
                }
                case Grip.ColumnHeight:
                {
                    float h = Mathf.Max(0.05f, ColumnHeight(p, p.columns[i]) + by);
                    return q => { q.columns[i].height = h; q.columns[i].autoHeight = false; };
                }
                case Grip.ColumnWidth:
                {
                    var c = p.columns[i];
                    float w = Mathf.Max(0.02f, c.width + by * 2f);
                    bool square = Mathf.Abs(c.width - c.depth) < 1e-4f; // a square stays square
                    return q => { q.columns[i].width = w; if (square) q.columns[i].depth = w; };
                }
                case Grip.ArraySpacing:
                case Grip.ArraySpacing2:
                {
                    var a = p.arrays[i];
                    bool second = grip == Grip.ArraySpacing2;
                    var step = second ? a.secondStep : a.step;
                    var to = step.normalized * Mathf.Max(0.05f, step.magnitude + by);
                    return q => { if (second) q.arrays[i].secondStep = to; else q.arrays[i].step = to; };
                }
                case Grip.ArrayCount:
                case Grip.ArrayCount2:
                {
                    var a = p.arrays[i];
                    bool second = grip == Grip.ArrayCount2;
                    float len = Mathf.Max(0.05f, (second ? a.secondStep : a.step).magnitude);
                    int was = second ? a.countY : a.countX;
                    int n = Mathf.Clamp(was + Mathf.RoundToInt(by / len), 1, 200);
                    return q => { if (second) q.arrays[i].countY = n; else q.arrays[i].countX = n; };
                }
                case Grip.FurnitureWidth:
                case Grip.FurnitureDepth:
                case Grip.FurnitureHeight:
                {
                    var s = p.furniture[i].model.size;
                    if (grip == Grip.FurnitureWidth) s.x = Mathf.Max(0.1f, s.x + by * 2f);
                    else if (grip == Grip.FurnitureDepth) s.z = Mathf.Max(0.1f, s.z + by * 2f);
                    else s.y = Mathf.Max(0.1f, s.y + by);
                    return q => q.furniture[i].model.size = s;
                }
                default:
                {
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

        static string Name(Grip g) => g switch
        {
            Grip.WallHeight => "Wall Height", Grip.WallThickness => "Wall Thickness", Grip.OpeningTop => "Opening Height", Grip.OpeningSill => "Sill Height",
            Grip.RoofPitch => "Roof Pitch", Grip.RoofOverhang => "Roof Overhang", Grip.StairsWidth => "Stairs Width", Grip.StairsLength => "Stairs Length",
            Grip.SpiralRadius => "Spiral Radius", Grip.ColumnHeight => "Column Height", Grip.ColumnWidth => "Column Width",
            Grip.ArraySpacing or Grip.ArraySpacing2 => "Array Spacing", Grip.ArrayCount or Grip.ArrayCount2 => "Array Count",
            Grip.FurnitureWidth => "Furniture Width", Grip.FurnitureDepth => "Furniture Depth", Grip.FurnitureHeight => "Furniture Height",
            _ => "Opening Width",
        };

        // what the drag's kind is for the preview (an edge's: its wall)
        static PartKind Kind(PlanPart part) => part.kind == PartKind.Edge ? PartKind.Wall : part.kind;

        /// <summary>What a handle tells the user when its drag begins (none: nothing to tell).</summary>
        internal static string Note(BuildingData d, PlanPart part, Grip grip)
        {
            var p = d.Plan;
            if (grip == Grip.WallHeight && p.walls[part.wall].autoHeight) return "Auto Height off: this wall keeps the height you give it.";
            if (grip == Grip.ColumnHeight && p.columns[part.index].autoHeight) return "Auto Height off: this column keeps the height you give it.";
            return null;
        }

        /// <summary>A grip's size at a point given in the building's space: called inside its DrawingScope, which
        /// GetHandleSize already applies (the point turned to the world once more made the grips huge away from the origin).</summary>
        internal static float GripSize(Vector3 local) => HandleUtility.GetHandleSize(local) * 0.09f;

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
                    float size = GripSize(h.at);
                    EditorGUI.BeginChangeCheck();
                    var to = Handles.Slider(h.at, h.along, size, Handles.CubeHandleCap, 0f);
                    if (!EditorGUI.EndChangeCheck()) continue;
                    float by = Vector3.Dot(to - h.at, h.along);
                    if (!BasicBuilderWindow.Free(e)) by = PlanDrag.Snap(by); // the Grid's steps (Ctrl or Snap off: free)
                    if (Note(d, part, h.grip) is string note) view.ShowNotification(new GUIContent(note), 2.5);
                    PlanFields.Drag.Move(d, Name(h.grip), Change(d, part, h.grip, by), Kind(part), part.kind == PartKind.Edge ? part.wall : part.index, id);
                }
        }
    }
}
