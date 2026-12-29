using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    internal sealed class SpiralSpec
    {
        public float columnRadius = 0.1f, radius = 1f, turn = 360f, rise = 3f, targetRiser = 0.19f, thickness = 0.05f, railingHeight = 0.9f;
        public bool clockwise, column = true, railing = true;
        /// <summary>The post's radius (M7.5); 0: the inner radius, as 2.43's.</summary>
        public float postRadius;
        /// <summary>How far the post reaches over the top step (M7.5); below 0: the railing's height when it has one, as 2.43's.</summary>
        public float postAbove = -1f;
    }

    /// <summary>
    /// Builds spiral stairs: every step is a wedge prism (arcs split so its faces stay close to flat), the column a
    /// prism around the axis, and the handrail a <see cref="RailingMesher"/> railing along a helix.
    /// </summary>
    internal static class SpiralMesher
    {
        public const int StepSlot = 0, ColumnSlot = 1, RailSlot = 2, SlotCount = 3;

        public struct Result
        {
            public int steps;
            public float riser, stepAngle;
        }

        public static int Steps(SpiralSpec s) => Mathf.Max(3, Mathf.RoundToInt(s.rise / Mathf.Max(0.05f, s.targetRiser)));

        /// <summary>Angle (radians) of a step's start, measured from +Z towards +X (clockwise) or -X.</summary>
        static Vector2 Dir(SpiralSpec s, float a) => new Vector2(Mathf.Sin(a) * (s.clockwise ? 1f : -1f), Mathf.Cos(a));

        public static Result Build(MeshBuilder mb, SpiralSpec s)
        {
            mb.EnsureSubmeshes(SlotCount);
            var res = new Result { steps = Steps(s) };
            int n = res.steps;
            float r = Mathf.Max(0.05f, s.rise) / n;
            float step = Mathf.Max(90f, s.turn) * Mathf.Deg2Rad / n;
            res.riser = r;
            res.stepAngle = step;
            float rIn = Mathf.Max(0.02f, s.columnRadius), rOut = Mathf.Max(rIn + 0.2f, s.radius);
            int arcSeg = Mathf.Max(1, Mathf.CeilToInt(step / (8f * Mathf.Deg2Rad)));
            for (int k = 1; k <= n; k++)
            {
                float a0 = (k - 1) * step, a1 = k * step;
                var outline = new List<Node2>();
                for (int i = 0; i <= arcSeg; i++) outline.Add(new Node2(Dir(s, Mathf.Lerp(a0, a1, (float)i / arcSeg)) * rOut, i == 0 || i == arcSeg));
                for (int i = arcSeg; i >= 0; i--) outline.Add(new Node2(Dir(s, Mathf.Lerp(a0, a1, (float)i / arcSeg)) * rIn, i == 0 || i == arcSeg));
                float top = k * r;
                Shapes.Prism(mb, outline, top - Mathf.Min(s.thickness, r), top, StepSlot, StepSlot, StepSlot);
            }
            if (s.column)
            {
                var circle = new List<Node2>();
                const int seg = 16;
                for (int i = 0; i < seg; i++)
                {
                    float a = 2f * Mathf.PI * i / seg;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    circle.Add(new Node2(d * (s.postRadius > 0f ? s.postRadius : rIn), new Vector2(-d.y, d.x), false));
                }
                Shapes.Prism(mb, circle, 0f, s.rise + (s.postAbove >= 0f ? s.postAbove : s.railing ? s.railingHeight : 0f), ColumnSlot, ColumnSlot, ColumnSlot);
            }
            if (s.railing)
            {
                // a helix over the steps' outer nosings, a little inside the edge
                var path = RailPath(s, rOut - 0.04f);
                var spec = new RailingSpec
                {
                    path = path,
                    height = s.railingHeight,
                    railShape = RailingShape.Round,
                    bottomRail = false,
                    infill = RailingInfill.Balusters,
                    balusterShape = RailingShape.Round,
                    postSpacing = 100f,
                };
                // the railing's own slots shifted onto the railing slot
                var rail = new MeshBuilder();
                RailingMesher.Build(rail, spec);
                Merge(mb, rail, RailSlot);
            }
            return res;
        }

        /// <summary>
        /// A helix <paramref name="radius"/> from the axis over the steps, rising with them: three points a step, from the first
        /// step's top to the last's; hard at its ends, smooth between (2.43's railing path).
        /// </summary>
        public static List<RailNode> RailPath(SpiralSpec s, float radius)
        {
            int n = Steps(s);
            float r = Mathf.Max(0.05f, s.rise) / n, step = Mathf.Max(90f, s.turn) * Mathf.Deg2Rad / n;
            var path = new List<RailNode>();
            const int sub = 3;
            for (int k = 1; k <= n; k++)
                for (int i = 0; i < sub; i++)
                {
                    if (k == n && i > 0) break;
                    float a = (k - 1 + (float)i / sub) * step;
                    Vector2 p = Dir(s, a) * radius;
                    Vector2 t = new Vector2(Mathf.Cos(a) * (s.clockwise ? 1f : -1f), -Mathf.Sin(a));
                    bool end = k == 1 && i == 0 || k == n;
                    path.Add(new RailNode { p = new Vector3(p.x, k * r + (float)i / sub * r, p.y), hard = end, tangent = new Vector3(t.x, 0f, t.y), pitch = false });
                }
            return path;
        }

        /// <summary>
        /// M7.5 colliders: each step a plain block (its four corners, no arcs), or one smooth helical slope from the floor to
        /// the top over the steps' angles; the post, when there is one, a prism round the axis.
        /// </summary>
        public static void Collider(MeshBuilder mb, SpiralSpec s, bool ramp)
        {
            int n = Steps(s);
            float r = Mathf.Max(0.05f, s.rise) / n, step = Mathf.Max(90f, s.turn) * Mathf.Deg2Rad / n;
            float rIn = Mathf.Max(0.02f, s.columnRadius), rOut = Mathf.Max(rIn + 0.2f, s.radius);
            if (ramp)
            {
                int seg = Mathf.Max(8, Mathf.CeilToInt(Mathf.Max(90f, s.turn) / 10f));
                float total = n * step;
                Vector3 P(float rad, int i, float lift)
                {
                    float a = total * i / seg;
                    var d = Dir(s, a) * rad;
                    return new Vector3(d.x, s.rise * i / seg + lift, d.y);
                }
                for (int i = 0; i < seg; i++)
                    foreach (float lift in new[] { 0f, -0.05f })
                    {
                        var q = new List<Vector3> { P(rIn, i, lift), P(rOut, i, lift), P(rOut, i + 1, lift), P(rIn, i + 1, lift) };
                        var nrm = Vector3.Cross(q[1] - q[0], q[2] - q[0]).normalized;
                        if (nrm.y > 0f == lift < 0f) { q.Reverse(); nrm = -nrm; } // the top faces up, the underside down
                        PlanarFill.Add(mb, q, nrm, UvFrame.Planar(nrm, Vector3.zero), 0);
                    }
            }
            else
                for (int k = 1; k <= n; k++)
                {
                    float a0 = (k - 1) * step, a1 = k * step, top = k * r;
                    var block = new List<Node2> { new Node2(Dir(s, a0) * rOut), new Node2(Dir(s, a1) * rOut), new Node2(Dir(s, a1) * rIn), new Node2(Dir(s, a0) * rIn) };
                    Shapes.Prism(mb, block, top - Mathf.Min(s.thickness, r), top, 0, 0, 0);
                }
            if (s.column)
            {
                var circle = new List<Node2>();
                const int seg = 8;
                float pr = s.postRadius > 0f ? s.postRadius : rIn;
                for (int i = 0; i < seg; i++) { float a = 2f * Mathf.PI * i / seg; circle.Add(new Node2(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * pr)); }
                Shapes.Prism(mb, circle, 0f, s.rise + Mathf.Max(0f, s.postAbove), 0, 0, 0);
            }
        }

        /// <summary>The plan outline of steps <paramref name="from"/> to the last (1-based), widened by <paramref name="margin"/>: a slice round the axis.</summary>
        public static List<Node2> Slice(SpiralSpec s, int from, float margin)
        {
            int n = Steps(s);
            float step = Mathf.Max(90f, s.turn) * Mathf.Deg2Rad / n;
            float rIn = Mathf.Max(0.02f, s.columnRadius), rOut = Mathf.Max(rIn + 0.2f, s.radius) + margin;
            float a0 = (Mathf.Clamp(from, 1, n) - 1) * step - margin / rOut, a1 = n * step;
            var outline = new List<Node2>();
            if (a1 - a0 >= 2f * Mathf.PI - 1e-4f) // a whole turn or more: a circle
            {
                for (int i = 0; i < 32; i++) outline.Add(new Node2(Dir(s, 2f * Mathf.PI * i / 32f) * rOut));
            }
            else
            {
                int seg = Mathf.Max(2, Mathf.CeilToInt((a1 - a0) / (10f * Mathf.Deg2Rad)));
                outline.Add(new Node2(Vector2.zero));
                for (int i = 0; i <= seg; i++) outline.Add(new Node2(Dir(s, Mathf.Lerp(a0, a1, (float)i / seg)) * rOut));
            }
            return Polyline.EnsureCounterClockwise(outline);
        }

        /// <summary>The top of step k (1-based).</summary>
        public static float StepTop(SpiralSpec s, int k) => k * Mathf.Max(0.05f, s.rise) / Steps(s);

        /// <summary>Copies another builder's quads and triangles into one submesh.</summary>
        internal static void Merge(MeshBuilder into, MeshBuilder from, int slot)
        {
            var tris = from.Triangles();
            int baseIndex = into.VertexCount;
            for (int i = 0; i < from.VertexCount; i++) into.AddVertex(from.Position(i), from.Normal(i), from.Uv(i));
            foreach (var (quad, idx) in tris)
                if (quad) into.AddQuad(baseIndex + idx[0], baseIndex + idx[1], baseIndex + idx[2], baseIndex + idx[3], slot);
                else into.AddTriangle(baseIndex + idx[0], baseIndex + idx[1], baseIndex + idx[2], slot);
        }
    }
}
