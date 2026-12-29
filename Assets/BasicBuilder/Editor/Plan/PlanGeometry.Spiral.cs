using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M7.5: spiral stairs, made by 2.43's spiral mesher at the stairs' place; their railings are plan railings.</summary>
    internal static partial class PlanGeometry
    {
        /// <summary>The spiral as 2.43's mesher takes it (its railings apart): the rise and riser the stairs' own.</summary>
        public static SpiralSpec Spiral(BuildingPlan p, PlanStairs st)
        {
            var s = st.spiral;
            // the post reaches as high over the top step as the tallest railing on the stairs (2.43's, its railing in it)
            float above = 0f;
            foreach (var rl in p.railings) if (rl.stairs == st.id) above = Mathf.Max(above, Mathf.Max(0.3f, rl.height));
            return new SpiralSpec
            {
                columnRadius = Mathf.Max(0.02f, s.innerRadius),
                radius = Mathf.Max(0.4f, s.outerRadius),
                turn = Mathf.Clamp(s.totalAngle, 90f, 1080f),
                rise = StairsRise(p, st),
                targetRiser = Mathf.Max(0.05f, st.targetRiser),
                thickness = Mathf.Max(0.01f, s.stepThickness),
                clockwise = s.clockwise,
                column = s.centerPost,
                railing = false,
                postRadius = Mathf.Max(0.02f, s.postRadius),
                postAbove = above,
            };
        }

        /// <summary>
        /// What would keep a person from walking up them (a 1.80 m by 0.30 m capsule): too narrow steps, too little headroom
        /// under the turn above, too high risers. Empty when they can be walked.
        /// </summary>
        public static List<string> SpiralWalk(BuildingPlan p, PlanStairs st)
        {
            var problems = new List<string>();
            var s = Spiral(p, st);
            float width = Mathf.Max(s.columnRadius + 0.2f, s.radius) - s.columnRadius;
            if (width < 0.6f) problems.Add($"The steps are {Units.Length(width)} wide: a person needs 60 cm.");
            if (s.turn > 360f + 1e-3f)
            {
                float headroom = s.rise * 360f / s.turn - s.thickness;
                if (headroom < 2f) problems.Add($"{Units.Length(headroom)} of headroom under the turn above: 2 m is needed. Turn less or rise more.");
            }
            float riser = s.rise / SpiralMesher.Steps(s);
            if (riser > 0.25f) problems.Add($"Risers of {Units.Length(riser)}: over 25 cm.");
            return problems;
        }

        public static string SpiralSignature(BuildingPlan p, PlanStairs st, Material[] mats)
        {
            var sb = new StringBuilder(160);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            var s = Spiral(p, st);
            sb.Append("SP");
            F(s.columnRadius); F(s.radius); F(s.turn); F(s.rise); F(s.targetRiser); F(s.thickness); F(s.postRadius); F(s.postAbove);
            sb.Append(s.clockwise ? 'c' : 'a').Append(s.column ? 'p' : '-');
            var o = StairsOrigin(p, st); F(o.x); F(o.y); F(o.z); F(st.rotation); F(st.spiral.startAngle);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        /// <summary>A railing along spiral stairs: outside or inside (its side, as seen going up), over the steps.</summary>
        static List<RailNode> SpiralRail(BuildingPlan p, PlanStairs st, PlanRailing rl)
        {
            var s = Spiral(p, st);
            float rIn = s.columnRadius, rOut = Mathf.Max(rIn + 0.2f, s.radius);
            return SpiralMesher.RailPath(s, SpiralOuter(st, rl.side) ? rOut - rl.inset : rIn + rl.inset);
        }

        /// <summary>Whether a railing on that side of spiral stairs is their outer one: the axis is on the left going up anticlockwise.</summary>
        public static bool SpiralOuter(PlanStairs st, RailingSide side) => st.spiral.clockwise ? side == RailingSide.Left : side == RailingSide.Right;

        /// <summary>The side of spiral stairs their outer (or inner) railing is on.</summary>
        public static RailingSide SpiralSide(PlanStairs st, bool outer) => outer == st.spiral.clockwise ? RailingSide.Left : RailingSide.Right;

        // the spiral's stairwell in a floor <paramref name="up"/> over its foot: over the steps with too little headroom under the slab
        static List<Node2> SpiralWell(BuildingPlan p, PlanStairs st, float up, float thickness, float headroom, float margin)
        {
            var s = Spiral(p, st);
            float need = up - thickness - headroom;
            int n = SpiralMesher.Steps(s), first = 0;
            for (int k = 1; k <= n; k++) if (SpiralMesher.StepTop(s, k) > need) { first = k; break; }
            if (first == 0) return null;
            List<Node2> slice;
            if (st.spiral.circularWell)
            {
                // a whole circle: of the steps' outer radius and the margin
                slice = new List<Node2>();
                float rOut = Mathf.Max(s.columnRadius + 0.2f, s.radius) + margin;
                for (int i = 0; i < 32; i++) { float a = 2f * Mathf.PI * i / 32f; slice.Add(new Node2(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rOut)); }
            }
            else slice = SpiralMesher.Slice(s, first, margin);
            var origin = StairsOrigin(p, st);
            var turn = StairsTurn(st);
            var well = new List<Node2>(slice.Count);
            foreach (var q in slice) { var w = origin + turn * new Vector3(q.p.x, 0f, q.p.y); well.Add(new Node2(new Vector2(w.x, w.z))); }
            return Polyline.EnsureCounterClockwise(well);
        }

        public static void MeshSpiral(MeshBuilder mb, BuildingPlan p, PlanStairs st)
        {
            SpiralMesher.Build(mb, Spiral(p, st));
            mb.Move(0, Vector3.zero, StairsTurn(st), StairsOrigin(p, st));
        }

        /// <summary>Its collider with the building's Simple colliders (none, blocks, ramp or the exact steps), in the building's space; false: none.</summary>
        public static bool SpiralCollider(MeshBuilder mb, BuildingPlan p, PlanStairs st)
        {
            var mode = st.spiral.collider;
            if (mode == BasicBuilder.SpiralCollider.None) return false;
            var r = new MeshBuilder { keepPrimitives = false };
            if (mode == BasicBuilder.SpiralCollider.Mesh) SpiralMesher.Build(r, Spiral(p, st));
            else SpiralMesher.Collider(r, Spiral(p, st), mode == BasicBuilder.SpiralCollider.Ramp);
            r.Move(0, Vector3.zero, StairsTurn(st), StairsOrigin(p, st));
            mb.Append(r, new int[r.SubmeshCount]);
            return true;
        }
    }
}
