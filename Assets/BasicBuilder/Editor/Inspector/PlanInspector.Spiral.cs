using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M7.5: spiral stairs (2.43's Spiral Stairs) in the stairs' inspector.</summary>
    internal static partial class PlanInspector
    {
        static void Spiral(BuildingData d, PlanFields f, int i, PartId id, PlanStairs st)
        {
            var s = st.spiral;
            foreach (var why in PlanGeometry.SpiralWalk(f.plan, st)) EditorGUILayout.HelpBox(why, MessageType.Error);
            if (Fold("Shape"))
            {
                f.Length("Inner Radius", s.innerRadius, (q, v) => q.stairs[i].spiral.innerRadius = v, 0.02f, 3f, "Where the steps start, round the axis.");
                f.Length("Outer Radius", s.outerRadius, (q, v) => q.stairs[i].spiral.outerRadius = v, 0.4f, 5f, "At least 20 cm more than the inner radius.");
                f.Angle("Total Angle", s.totalAngle, (q, v) => q.stairs[i].spiral.totalAngle = v, 90f, 1080f, "How far they turn from bottom to top.");
                f.Angle("Start Angle", s.startAngle, (q, v) => q.stairs[i].spiral.startAngle = v, -180f, 180f, "Where the first step is, clockwise from the stairs' forward.");
                // turned the other way: a railing keeps its place (outside stays outside), its side going up changes
                f.Toggle("Clockwise", s.clockwise, (q, v) =>
                {
                    var x = q.stairs[i];
                    if (x.spiral.clockwise == v) return;
                    x.spiral.clockwise = v;
                    foreach (var rl in q.railings) if (rl.stairs == x.id) rl.side = rl.side == RailingSide.Left ? RailingSide.Right : RailingSide.Left;
                }, "Turns clockwise seen from above, going up.");
                RiseFields(d, f, i, st);
                f.Length("Target Riser", st.targetRiser, (q, v) => q.stairs[i].targetRiser = v, 0.1f, 0.25f, "The steps follow from it and the rise.");
                PlanFields.Info("Steps", SpiralMesher.Steps(PlanGeometry.Spiral(f.plan, st)).ToString());
                f.Length("Step Thickness", s.stepThickness, (q, v) => q.stairs[i].spiral.stepThickness = v, 0.01f, 0.3f);
                f.Toggle("Center Post", s.centerPost, (q, v) => q.stairs[i].spiral.centerPost = v);
                if (s.centerPost) f.Length("Post Radius", s.postRadius, (q, v) => q.stairs[i].spiral.postRadius = v, 0.02f, Mathf.Max(0.02f, s.innerRadius), "Up to the inner radius.");
                f.Angle("Rotation", st.rotation, (q, v) => q.stairs[i].rotation = v, -180f, 180f);
            }
            if (Fold("Stairwell And Collider", false))
            {
                f.Toggle("Circular Well", s.circularWell, (q, v) => q.stairs[i].spiral.circularWell = v, "The floors they come up through open round them in a circle, not only over the steps with too little headroom.");
                f.Enum("Collider", s.collider, (q, v) => q.stairs[i].spiral.collider = v, "With the building's Simple colliders: none, a block a step, one smooth ramp (walked easily) or the exact steps.");
            }
            if (Fold("Surfaces"))
            {
                f.Material("Steps", st.stepMaterial, (q, v) => q.stairs[i].stepMaterial = v);
                f.Material("Post", st.sideMaterial, (q, v) => q.stairs[i].sideMaterial = v, "Empty: the steps'.");
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Stairs, i), q => PlanPaint.ResetOverrides(q, PartKind.Stairs, i));
                UvFields(f, "UV Override", st.uv, q => q.stairs[i].uv, (q, u) => q.stairs[i].uv = u, "the building's");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Stairs, i); // M7.7
            ArrayFold(d, id);
            CutFold(d, id);
            var outer = f.plan.railings.FirstOrDefault(r => r.stairs == id && PlanGeometry.SpiralOuter(st, r.side));
            var inner = f.plan.railings.FirstOrDefault(r => r.stairs == id && !PlanGeometry.SpiralOuter(st, r.side));
            Buttons(
                (outer != null ? "Select Outer Railing" : "Add Outer Railing", true, () => SpiralRailing(d, id, outer, true)),
                (inner != null ? "Select Inner Railing" : "Add Inner Railing", true, () => SpiralRailing(d, id, inner, false)),
                ("Select Building", true, () => SelectBuilding(d)));
        }

        static void SpiralRailing(BuildingData d, PartId stairs, PlanRailing have, bool outer)
        {
            if (have != null) { Select(d, have.id); return; }
            var made = PartId.None;
            PlanFields.Commit(d, outer ? "Add Outer Railing" : "Add Inner Railing", q =>
            {
                var st = BuildingPlanOps.Stairs(q, stairs);
                if (st == null) return;
                made = BuildingPlanOps.AddRailing(q, st.level, null, false, stairs, PlanGeometry.SpiralSide(st, outer));
                var rl = BuildingPlanOps.Railing(q, made);
                if (rl != null) rl.inset = 0.04f;
            });
            if (!made.IsNone) Select(d, made);
        }
    }
}
