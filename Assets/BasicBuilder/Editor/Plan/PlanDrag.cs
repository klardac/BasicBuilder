using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// One press-and-drag on a 3.0 building: a copy of its plan changed in place from the snapshot taken at the press (snapping
    /// never adds up), shown with <see cref="PlanMeshes.Preview"/> while the plan itself stays as it was. A move that would
    /// push an opening off its edge or out of the wall stops at the last place where everything still fits (no opening is
    /// clipped or resized for it); the openings in the way are listed in <see cref="misfits"/>. The same for a floor whose holes
    /// would no longer fit, the floor dragged or one that follows the wall dragged: it moves with it, in the same step. Ends with
    /// <see cref="Commit"/> (one Undo step, none for a press with no move) or <see cref="Cancel"/>.
    /// </summary>
    internal sealed class PlanDrag
    {
        public const float MinOpening = 0.3f;
        /// <summary>M10.2a: the drag step, the bottom bar's (and the settings') Grid, as every 3.0 tool's.</summary>
        public static float Grid => BuilderSettings.instance.SafeGrid;

        public readonly BuildingData data;
        public readonly PlanTarget target;
        public readonly BuildingPlan preview;
        /// <summary>The openings (places in the list) that stopped the last move.</summary>
        public readonly List<int> misfits = new List<int>(8);
        /// <summary>The move shown now, from the press: plan x / z for a corner, metres along the gesture's axis (x) otherwise.</summary>
        public Vector2 Delta { get; private set; }
        public bool Changed => Delta != Vector2.zero;
        /// <summary>The last move stopped short of where the mouse is: something would no longer fit.</summary>
        public bool Stopped { get; private set; }
        /// <summary>The plan direction an edge moves in (its front side), or an opening slides along.</summary>
        public readonly Vector2 axis;

        readonly PlanCorner[] corners;     // the wall's, or the floor's outline
        readonly PlanCorner[] holeCorners; // the hole dragged
        readonly PlanOpening[] openings;
        readonly float wallHeight;
        readonly List<int> followers = new List<int>(2); // floors that follow the wall dragged (places)
        readonly float holeSpan;
        public const float MinHole = 0.2f;
        readonly List<int> roofs = new List<int>(1); // sloped roofs that follow it: they must keep their square corners
        readonly List<int> scratch = new List<int>(8);
        bool startFits;
        readonly List<int> clear = new List<int>(4); // M10.12: openings on the wall dragged that were where they may be at the start
        readonly Vector2[] partStart; // a part moved whole: where its point(s) were

        // the point(s) of a part moved whole: a roof part's middle, stairs' foot, a railing's own corners
        static List<Vector2> Points(BuildingPlan p, PartId id)
        {
            var rp = BuildingPlanOps.RoofPart(p, id, out _);
            if (rp != null) return new List<Vector2> { rp.at };
            var rug = BuildingPlanOps.Rug(p, id, out _);
            if (rug != null) return new List<Vector2> { rug.at };
            var st = BuildingPlanOps.Stairs(p, id);
            if (st != null) return new List<Vector2> { st.position };
            var col = BuildingPlanOps.Column(p, id);
            if (col != null) return new List<Vector2> { col.position };
            var fu = BuildingPlanOps.Furniture(p, id); // M9.7: on a wall, where it is on its face
            if (fu != null) { BuildingPlanOps.FurniturePlace(p, fu, out var at, out _); return new List<Vector2> { at }; }
            var rl = BuildingPlanOps.Railing(p, id);
            return rl != null && rl.stairs.IsNone ? new List<Vector2>(rl.points) : new List<Vector2>();
        }

        static void SetPoints(BuildingPlan p, PartId id, IList<Vector2> to)
        {
            if (to.Count == 0) return;
            var rp = BuildingPlanOps.RoofPart(p, id, out _);
            if (rp != null) { rp.at = to[0]; return; }
            var rug = BuildingPlanOps.Rug(p, id, out _);
            if (rug != null) { rug.at = to[0]; return; }
            var st = BuildingPlanOps.Stairs(p, id);
            if (st != null) { st.position = to[0]; return; }
            var col = BuildingPlanOps.Column(p, id);
            if (col != null) { col.position = to[0]; return; }
            var fu = BuildingPlanOps.Furniture(p, id);
            if (fu != null)
            {
                // M9.7: on a wall it slides along its face (the nearest point of its edge's line), else it moves in plan
                if (fu.anchor == FurnitureAnchor.Wall && BuildingPlanOps.Wall(p, fu.wall) is PlanWall w && BuildingPlanOps.EdgeStart(w, fu.edge) is int e && e >= 0)
                {
                    Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                    float len = Vector2.Distance(a, b);
                    if (len > 1e-6f) fu.along = Mathf.Clamp(Vector2.Dot(to[0] - a, (b - a) / len), 0f, len);
                    BuildingPlanOps.FurniturePlace(p, fu, out fu.position, out _);
                }
                else if (!PlanFurnitureRules.Snap(p, fu, to[0])) fu.position = to[0]; // M9.8: near a wall, against it
                return;
            }
            var rl = BuildingPlanOps.Railing(p, id);
            if (rl != null) for (int k = 0; k < to.Count && k < rl.points.Count; k++) rl.points[k] = to[k];
        }

        // a roof part stays over its roof
        bool PartFits()
        {
            var rp = BuildingPlanOps.RoofPart(preview, target.part, out var roof);
            if (rp == null) return true;
            var spec = PlanGeometry.Roof(preview, preview.roofs.IndexOf(roof), out _);
            return new RoofMesher.Surface(spec).At(rp.at, out _, out _, out _);
        }

        /// <summary>Why the last place tried for a dragged opening was refused, or null.</summary>
        public string Clash { get; private set; }

        public PlanDrag(BuildingData data, PlanTarget target)
        {
            this.data = data;
            this.target = target;
            preview = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(data.Plan));
            openings = preview.openings.ToArray();
            if (target.kind == DragKind.Part)
            {
                // moved whole in plan: a roof part on its roof, stairs (their railings with them), a railing of its own
                corners = holeCorners = new PlanCorner[0];
                partStart = Points(preview, target.part).ToArray();
                startFits = PartFits();
                return;
            }
            if (target.IsRoof)
            {
                // a roof is only selected; an independent one's edges and corners drag like a floor's
                var r = preview.roofs[target.roof];
                holeCorners = new PlanCorner[0];
                corners = target.kind == DragKind.Roof ? new PlanCorner[0] : r.corners.ToArray();
                if (target.kind == DragKind.RoofEdge)
                {
                    Vector2 a = corners[target.edge].position, b = corners[(target.edge + 1) % corners.Length].position;
                    var u = (b - a).normalized;
                    axis = new Vector2(u.y, -u.x);
                }
                startFits = PlanGeometry.RoofFits(preview, target.roof);
                return;
            }
            if (target.IsFloor)
            {
                var f = preview.floors[target.floor];
                corners = f.corners.ToArray();
                holeCorners = target.floorHole >= 0 ? f.holes[target.floorHole].corners.ToArray() : new PlanCorner[0];
                if (target.kind == DragKind.FloorEdge || target.kind == DragKind.HoleEdge)
                {
                    var loop = target.kind == DragKind.HoleEdge ? holeCorners : corners;
                    Vector2 a = loop[target.edge].position, b = loop[(target.edge + 1) % loop.Length].position;
                    var u = (b - a).normalized;
                    axis = new Vector2(u.y, -u.x);
                    if (target.kind == DragKind.HoleEdge)
                        foreach (var c in loop) holeSpan = Mathf.Max(holeSpan, Mathf.Abs(Vector2.Dot(c.position - a, axis))); // the hole's size across the edge
                }
                startFits = PlanGeometry.FloorFits(preview, target.floor);
                return;
            }
            var w = preview.walls[target.wall];
            corners = w.corners.ToArray();
            holeCorners = new PlanCorner[0];
            wallHeight = PlanPicking.WallHeight(preview, w);
            if (target.edge >= 0)
            {
                Vector2 a = w.corners[target.edge].position, b = w.corners[(target.edge + 1) % w.corners.Count].position;
                var u = (b - a).normalized;
                axis = target.kind == DragKind.Edge ? new Vector2(u.y, -u.x) : u;
            }
            for (int i = 0; i < preview.floors.Count; i++)
                if (PlanGeometry.Follows(preview, preview.floors[i], w.id)) followers.Add(i);
            for (int i = 0; i < preview.roofs.Count; i++)
                if (PlanGeometry.Follows(preview, preview.roofs[i], w.id) && PlanGeometry.RoofFits(preview, i)) roofs.Add(i);
            // a plan that came in broken (an older scene) is not held to the rules it already breaks
            startFits = BuildingPlanOps.Fits(preview, target.wall, wallHeight) && FollowersFit();
            if (target.kind == DragKind.Edge || target.kind == DragKind.Corner)
                for (int q = 0; q < openings.Length; q++) if (openings[q].wall == w.id && Placed(preview, q)) clear.Add(q);
        }

        bool FollowersFit()
        {
            foreach (int i in followers) if (!PlanGeometry.FloorFits(preview, i)) return false;
            foreach (int i in roofs) if (!PlanGeometry.RoofFits(preview, i)) return false;
            return true;
        }

        /// <summary>A move in the floor plane (x, z), not along one axis.</summary>
        public static bool Planar(DragKind k) => k == DragKind.Corner || k == DragKind.FloorCorner || k == DragKind.Hole || k == DragKind.RoofCorner || k == DragKind.Part;

        public static float Snap(float v) => Mathf.Round(v / Grid) * Grid;
        static float Down(float v) => Mathf.Sign(v) * Mathf.Floor(Mathf.Abs(v) / Grid + 1e-4f) * Grid;

        /// <summary>Moves to <paramref name="want"/> (from the press), or as far towards it as everything fits. True when the preview changed.</summary>
        public bool Move(Vector2 want, bool snap)
        {
            if (target.kind == DragKind.Floor || target.kind == DragKind.Roof) return false; // selected, not dragged (what follows a wall moves with it)
            if (target.kind == DragKind.Part && partStart.Length == 0) return false; // a moulding (on its wall), a stairs' railing: selected only
            if (snap) want = new Vector2(Snap(want.x), Snap(want.y));
            if (!Planar(target.kind)) want.y = 0f;
            if (want == Delta) return false;
            using var timed = PlanTiming.Time("drag: move (fits)");
            misfits.Clear();
            Stopped = false;
            if (TryApply(want, misfits)) { Delta = want; return true; }
            Stopped = true;
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 14; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (TryApply(want * mid, null)) lo = mid; else hi = mid;
            }
            var best = want * lo;
            if (snap) best = new Vector2(Down(best.x), Down(best.y));
            if (!TryApply(best, null)) { best = Delta; TryApply(best, null); }
            bool changed = best != Delta;
            Delta = best;
            return changed;
        }

        bool TryApply(Vector2 v, List<int> bad)
        {
            Restore();
            Apply(v);
            scratch.Clear();
            if (target.kind == DragKind.Part) return PartFits() || !startFits;
            if (target.IsRoof) return PlanGeometry.RoofFits(preview, target.roof) || !startFits;
            if (target.kind == DragKind.HoleEdge && HoleSize(v.x) < MinHole - 1e-4f) return false;
            if (target.IsFloor) return PlanGeometry.FloorFits(preview, target.floor) || !startFits;
            bool ok = BuildingPlanOps.Fits(preview, target.wall, wallHeight, scratch) && FollowersFit();
            if (target.opening >= 0)
            {
                var o = preview.openings[target.opening];
                if (o.width < MinOpening - 1e-4f || o.height < MinOpening - 1e-4f || o.bottom < -1e-4f) { ok = false; scratch.Add(target.opening); }
                // over another opening or the end of a wall joining here: stays at the last place it fitted (M3.2)
                else if ((Clash = PlanOpeningRules.Clash(preview, o, target.opening)) != null) { ok = false; scratch.Add(target.opening); }
            }
            // M10.12: an opening that was clear of its edge's corners and joints stays so (slid along its edge, else the drag stops)
            foreach (int q in clear) if (Slanted(q) && !Placed(preview, q)) { ok = false; scratch.Add(q); }
            if (bad != null) bad.AddRange(scratch);
            return ok || !startFits && target.opening < 0;
        }

        // the hole's size across the dragged edge after a move along its axis (the axis points away from the rest of the hole)
        float HoleSize(float v) => holeSpan + v * HoleSide();

        float HoleSide()
        {
            Vector2 a = holeCorners[target.edge].position, mid = Vector2.zero;
            foreach (var c in holeCorners) mid += c.position;
            mid /= holeCorners.Length;
            return Vector2.Dot(a - mid, axis) >= 0f ? 1f : -1f;
        }

        void Restore()
        {
            if (target.kind == DragKind.Part) { SetPoints(preview, target.part, partStart); return; }
            if (target.IsRoof)
            {
                var r = preview.roofs[target.roof];
                for (int k = 0; k < corners.Length; k++) r.corners[k] = corners[k];
                return;
            }
            if (target.IsFloor)
            {
                var f = preview.floors[target.floor];
                for (int k = 0; k < corners.Length; k++) f.corners[k] = corners[k];
                if (target.floorHole >= 0) for (int k = 0; k < holeCorners.Length; k++) f.holes[target.floorHole].corners[k] = holeCorners[k];
                return;
            }
            var w = preview.walls[target.wall];
            for (int k = 0; k < corners.Length; k++) w.corners[k] = corners[k];
            for (int q = 0; q < openings.Length; q++) if (openings[q].wall == w.id) preview.openings[q] = openings[q];
        }

        void Apply(Vector2 v)
        {
            if (target.kind == DragKind.Part)
            {
                var moved = new Vector2[partStart.Length];
                for (int k = 0; k < moved.Length; k++) moved[k] = partStart[k] + v;
                SetPoints(preview, target.part, moved);
                return;
            }
            if (target.IsRoof)
            {
                var r = preview.roofs[target.roof];
                if (target.kind == DragKind.RoofEdge)
                {
                    int e1 = (target.edge + 1) % corners.Length;
                    Move(r.corners, target.edge, corners[target.edge].position + axis * v.x);
                    Move(r.corners, e1, corners[e1].position + axis * v.x);
                }
                else if (target.kind == DragKind.RoofCorner) Move(r.corners, target.corner, corners[target.corner].position + v);
                return;
            }
            if (target.IsFloor)
            {
                var f = preview.floors[target.floor];
                switch (target.kind)
                {
                    case DragKind.FloorEdge:
                        int e1 = (target.edge + 1) % corners.Length;
                        Move(f.corners, target.edge, corners[target.edge].position + axis * v.x);
                        Move(f.corners, e1, corners[e1].position + axis * v.x);
                        break;
                    case DragKind.FloorCorner: Move(f.corners, target.corner, corners[target.corner].position + v); break;
                    case DragKind.Hole:
                        var hc = f.holes[target.floorHole].corners;
                        for (int k = 0; k < holeCorners.Length; k++) Move(hc, k, holeCorners[k].position + v);
                        break;
                    case DragKind.HoleEdge:
                        var he = f.holes[target.floorHole].corners;
                        int h1 = (target.edge + 1) % holeCorners.Length;
                        Move(he, target.edge, holeCorners[target.edge].position + axis * v.x);
                        Move(he, h1, holeCorners[h1].position + axis * v.x);
                        break;
                }
                return;
            }
            var w = preview.walls[target.wall];
            int n = w.corners.Count;
            switch (target.kind)
            {
                case DragKind.Edge:
                    int b = (target.edge + 1) % n;
                    BuildingPlanOps.MoveCornerAt(preview, target.wall, target.edge, corners[target.edge].position + axis * v.x);
                    BuildingPlanOps.MoveCornerAt(preview, target.wall, b, corners[b].position + axis * v.x);
                    Slide();
                    break;
                case DragKind.Corner:
                    BuildingPlanOps.MoveCornerAt(preview, target.wall, target.corner, corners[target.corner].position + v);
                    Slide();
                    break;
                default:
                    var o = openings[target.opening];
                    switch (target.kind)
                    {
                        case DragKind.Opening: o.along += v.x; break;
                        case DragKind.OpeningLeft: o.width -= v.x; o.along += v.x * 0.5f; break;
                        case DragKind.OpeningRight: o.width += v.x; o.along += v.x * 0.5f; break;
                        case DragKind.OpeningTop: o.height += v.x; break;
                        case DragKind.OpeningBottom: o.bottom += v.x; o.height -= v.x; break;
                    }
                    preview.openings[target.opening] = o;
                    break;
            }
        }

        static void Move(List<PlanCorner> cs, int i, Vector2 to) { var c = cs[i]; c.position = to; cs[i] = c; }

        /// <summary>
        /// M10.12: a corner moved keeps the openings of its edges where they were, at the nearest place on the moved edge
        /// (<see cref="BuildingPlanOps.MoveCornerAt"/>). On an edge the drag slants that place can be in a corner or where an inside
        /// wall joins (the video's front door: 5 cm from a sharp inner corner, buried in it): each such opening slides along its
        /// own edge to the nearest place it may be, in 5 cm steps (only on an edge the drag turned).
        /// </summary>
        void Slide()
        {
            foreach (int q in clear)
            {
                if (!Slanted(q) || Placed(preview, q)) continue;
                var o = preview.openings[q];
                var w = preview.walls[target.wall];
                int e = BuildingPlanOps.EdgeStart(w, o.edge);
                if (e < 0) continue;
                float lo = o.width * 0.5f + PlanOpeningRules.Margin, hi = BuildingPlanOps.EdgeLength(w, e) - lo, from = o.along;
                for (int k = 1; k * 0.05f <= hi - lo + 0.05f; k++)
                {
                    bool found = false;
                    foreach (float along in new[] { from - k * 0.05f, from + k * 0.05f })
                    {
                        if (along < lo - 1e-4f || along > hi + 1e-4f) continue;
                        o.along = along; preview.openings[q] = o;
                        if (Placed(preview, q)) { found = true; break; }
                    }
                    if (found) break;
                    o.along = from; preview.openings[q] = o;
                }
            }
        }

        // whether opening q's edge turned in the drag (an edge only made longer or shorter stops the drag at its openings, M3.2)
        bool Slanted(int q)
        {
            var w = preview.walls[target.wall];
            int e = BuildingPlanOps.EdgeStart(w, openings[q].edge);
            if (e < 0) return false;
            int f = (e + 1) % corners.Length;
            return Vector2.Angle(corners[f].position - corners[e].position, w.corners[f].position - w.corners[e].position) > 0.5f;
        }

        /// <summary>
        /// Whether opening <paramref name="q"/> is where it may be (<see cref="PlanOpeningRules.Clash"/>), and clear of a corner
        /// sharper than square at its edge's ends by what more of it the joining wall covers there than at a square corner.
        /// </summary>
        static bool Placed(BuildingPlan p, int q)
        {
            var o = p.openings[q];
            if (PlanOpeningRules.Clash(p, o, q) != null) return false;
            var w = BuildingPlanOps.Wall(p, o.wall);
            int e = w == null ? -1 : BuildingPlanOps.EdgeStart(w, o.edge);
            if (e < 0) return false;
            float len = BuildingPlanOps.EdgeLength(w, e);
            return o.along - o.width * 0.5f >= PlanOpeningRules.Margin + Sharp(w, e) - 1e-4f
                && o.along + o.width * 0.5f <= len - PlanOpeningRules.Margin - Sharp(w, (e + 1) % w.corners.Count) + 1e-4f;
        }

        // at a corner of angle θ the faces meet (thickness / 2)·cot(θ / 2) from it: this much more than at a square one
        static float Sharp(PlanWall w, int c)
        {
            int n = w.corners.Count;
            if (n < 3 || !w.closed && (c == 0 || c == n - 1)) return 0f;
            Vector2 at = w.corners[c].position, a = w.corners[(c - 1 + n) % n].position - at, b = w.corners[(c + 1) % n].position - at;
            if (a.sqrMagnitude < 1e-8f || b.sqrMagnitude < 1e-8f) return 0f;
            float half = Mathf.Max(Vector2.Angle(a, b) * Mathf.Deg2Rad * 0.5f, 0.05f);
            return Mathf.Max(0f, w.thickness * 0.5f / Mathf.Tan(half) - w.thickness * 0.5f);
        }

        /// <summary>Shows the preview now.</summary>
        public void Show()
        {
            if (target.kind == DragKind.Part && BuildingPlanOps.Furniture(preview, target.part) is PlanFurniture moving)
            {
                // M9.7: only the piece of furniture is drawn where it goes; the building's mesh is not touched
                PlanFurnitureDraw.Dragging[(data, target.part)] = PlanFurnitureDraw.Pose(preview, moving);
                UnityEditor.SceneView.RepaintAll();
                return;
            }
            if (target.kind == DragKind.Part)
            {
                var kind = BuildingPlanOps.RoofPart(preview, target.part, out var roof) != null ? PartKind.RoofPart
                    : BuildingPlanOps.Rug(preview, target.part, out _) != null ? PartKind.Rug
                    : BuildingPlanOps.Stairs(preview, target.part) != null ? PartKind.Stairs
                    : BuildingPlanOps.Column(preview, target.part) != null ? PartKind.Column : PartKind.Railing;
                PlanMeshes.Preview(data, preview, kind, roof != null ? preview.roofs.IndexOf(roof) : -1, target.part);
                return;
            }
            if (target.IsRoof) PlanMeshes.Preview(data, preview, PartKind.Roof, target.roof);
            else if (target.IsFloor) PlanMeshes.Preview(data, preview, PartKind.Floor, target.floor);
            // M9.4d: an opening slid or sized: its wall and its model only (the wall's outline is the same)
            else if (target.opening >= 0 && target.kind >= DragKind.Opening && target.kind <= DragKind.OpeningBottom)
                PlanMeshes.Preview(data, preview, PartKind.Opening, target.opening, preview.openings[target.opening].id);
            else PlanMeshes.Preview(data, preview, PartKind.Wall, target.wall);
        }

        /// <summary>Writes the move into the plan as one Undo step (none when nothing moved) and shares a mesh again.</summary>
        public bool Commit(string label = null)
        {
            bool done = false;
            if (target.kind == DragKind.Part) PlanFurnitureDraw.Dragging.Remove((data, target.part));
            if (Changed)
            {
                UnityEditor.Undo.IncrementCurrentGroup();
                done = PlanEdits.Edit(data, label ?? Label(target.kind), p =>
                {
                    if (target.kind == DragKind.Part) { SetPoints(p, target.part, Points(preview, target.part)); return true; }
                    if (target.IsRoof)
                    {
                        var r = p.roofs[target.roof];
                        var pr = preview.roofs[target.roof];
                        for (int k = 0; k < pr.corners.Count; k++) r.corners[k] = pr.corners[k];
                        return true;
                    }
                    if (target.IsFloor)
                    {
                        var f = p.floors[target.floor];
                        var pf = preview.floors[target.floor];
                        for (int k = 0; k < pf.corners.Count; k++) f.corners[k] = pf.corners[k];
                        if (target.floorHole >= 0) for (int k = 0; k < pf.holes[target.floorHole].corners.Count; k++) f.holes[target.floorHole].corners[k] = pf.holes[target.floorHole].corners[k];
                        return true;
                    }
                    var w = p.walls[target.wall];
                    var pw = preview.walls[target.wall];
                    for (int k = 0; k < pw.corners.Count; k++) w.corners[k] = pw.corners[k];
                    for (int q = 0; q < preview.openings.Count; q++) if (preview.openings[q].wall == w.id) p.openings[q] = preview.openings[q];
                    return true;
                });
                UnityEditor.Undo.IncrementCurrentGroup();
            }
            PlanMeshes.EndPreview(data);
            return done;
        }

        /// <summary>Back to the plan as it was: nothing written, no Undo step.</summary>
        public void Cancel() => PlanMeshes.EndPreview(data);

        static string Label(DragKind k) => k switch
        {
            DragKind.Edge => "Move Wall",
            DragKind.Corner => "Move Corner",
            DragKind.Opening => "Move Opening",
            DragKind.FloorEdge => "Move Floor Edge",
            DragKind.FloorCorner => "Move Floor Corner",
            DragKind.Hole => "Move Hole",
            DragKind.HoleEdge => "Resize Hole",
            DragKind.Part => "Move Part",
            DragKind.RoofEdge => "Move Roof Edge",
            DragKind.RoofCorner => "Move Roof Corner",
            _ => "Resize Opening",
        };
    }
}
