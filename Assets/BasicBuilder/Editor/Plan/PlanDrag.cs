using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// One press-and-drag on a 3.0 building: a copy of its plan changed in place from the snapshot taken at the press (snapping
    /// never adds up), shown with <see cref="PlanMeshes.Preview"/> while the plan itself stays as it was. A move that would
    /// push an opening off its edge or out of the wall stops at the last place where everything still fits (no opening is
    /// clipped or resized for it); the openings in the way are listed in <see cref="misfits"/>. Ends with
    /// <see cref="Commit"/> (one Undo step, none for a press with no move) or <see cref="Cancel"/>.
    /// </summary>
    internal sealed class PlanDrag
    {
        public const float Grid = 0.1f, MinOpening = 0.3f;

        public readonly BuildingData data;
        public readonly PlanTarget target;
        public readonly BuildingPlan preview;
        /// <summary>The openings (places in the list) that stopped the last move.</summary>
        public readonly List<int> misfits = new List<int>(8);
        /// <summary>The move shown now, from the press: plan x / z for a corner, metres along the gesture's axis (x) otherwise.</summary>
        public Vector2 Delta { get; private set; }
        public bool Changed => Delta != Vector2.zero;
        /// <summary>The plan direction an edge moves in (its front side), or an opening slides along.</summary>
        public readonly Vector2 axis;

        readonly PlanCorner[] corners;
        readonly PlanOpening[] openings;
        readonly float wallHeight;
        readonly List<int> scratch = new List<int>(8);
        bool startFits;

        public PlanDrag(BuildingData data, PlanTarget target)
        {
            this.data = data;
            this.target = target;
            preview = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(data.Plan));
            var w = preview.walls[target.wall];
            corners = w.corners.ToArray();
            openings = preview.openings.ToArray();
            wallHeight = PlanPicking.WallHeight(preview, w);
            if (target.edge >= 0)
            {
                Vector2 a = w.corners[target.edge].position, b = w.corners[(target.edge + 1) % w.corners.Count].position;
                var u = (b - a).normalized;
                axis = target.kind == DragKind.Edge ? new Vector2(u.y, -u.x) : u;
            }
            // a plan that came in broken (an older scene) is not held to the rules it already breaks
            startFits = BuildingPlanOps.Fits(preview, target.wall, wallHeight);
        }

        public static float Snap(float v) => Mathf.Round(v / Grid) * Grid;
        static float Down(float v) => Mathf.Sign(v) * Mathf.Floor(Mathf.Abs(v) / Grid + 1e-4f) * Grid;

        /// <summary>Moves to <paramref name="want"/> (from the press), or as far towards it as everything fits. True when the preview changed.</summary>
        public bool Move(Vector2 want, bool snap)
        {
            if (snap) want = new Vector2(Snap(want.x), Snap(want.y));
            if (target.kind != DragKind.Corner) want.y = 0f;
            if (want == Delta) return false;
            misfits.Clear();
            if (TryApply(want, misfits)) { Delta = want; return true; }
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
            bool ok = BuildingPlanOps.Fits(preview, target.wall, wallHeight, scratch);
            if (target.opening >= 0)
            {
                var o = preview.openings[target.opening];
                if (o.width < MinOpening - 1e-4f || o.height < MinOpening - 1e-4f || o.bottom < -1e-4f) { ok = false; scratch.Add(target.opening); }
            }
            if (bad != null) bad.AddRange(scratch);
            return ok || !startFits && target.opening < 0;
        }

        void Restore()
        {
            var w = preview.walls[target.wall];
            for (int k = 0; k < corners.Length; k++) w.corners[k] = corners[k];
            for (int q = 0; q < openings.Length; q++) if (openings[q].wall == w.id) preview.openings[q] = openings[q];
        }

        void Apply(Vector2 v)
        {
            var w = preview.walls[target.wall];
            int n = w.corners.Count;
            switch (target.kind)
            {
                case DragKind.Edge:
                    int b = (target.edge + 1) % n;
                    BuildingPlanOps.MoveCornerAt(preview, target.wall, target.edge, corners[target.edge].position + axis * v.x);
                    BuildingPlanOps.MoveCornerAt(preview, target.wall, b, corners[b].position + axis * v.x);
                    break;
                case DragKind.Corner:
                    BuildingPlanOps.MoveCornerAt(preview, target.wall, target.corner, corners[target.corner].position + v);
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

        /// <summary>Shows the preview now.</summary>
        public void Show() => PlanMeshes.Preview(data, preview, target.wall);

        /// <summary>Writes the move into the plan as one Undo step (none when nothing moved) and shares a mesh again.</summary>
        public bool Commit(string label = null)
        {
            bool done = false;
            if (Changed)
            {
                UnityEditor.Undo.IncrementCurrentGroup();
                done = PlanEdits.Edit(data, label ?? Label(target.kind), p =>
                {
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

        static string Label(DragKind k) => k == DragKind.Edge ? "Move Wall" : k == DragKind.Corner ? "Move Corner" : k == DragKind.Opening ? "Move Opening" : "Resize Opening";
    }
}
