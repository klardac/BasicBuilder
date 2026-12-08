using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    internal sealed class SpiralSpec
    {
        public float columnRadius = 0.1f, radius = 1f, turn = 360f, rise = 3f, targetRiser = 0.19f, thickness = 0.05f, railingHeight = 0.9f;
        public bool clockwise, column = true, railing = true;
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
                    circle.Add(new Node2(d * rIn, new Vector2(-d.y, d.x), false));
                }
                Shapes.Prism(mb, circle, 0f, s.rise + (s.railing ? s.railingHeight : 0f), ColumnSlot, ColumnSlot, ColumnSlot);
            }
            if (s.railing)
            {
                // a helix over the steps' outer nosings, a little inside the edge
                float rr = rOut - 0.04f;
                var path = new List<RailNode>();
                int sub = 3;
                for (int k = 1; k <= n; k++)
                    for (int i = 0; i < sub; i++)
                    {
                        if (k == n && i > 0) break;
                        float a = (k - 1 + (float)i / sub) * step;
                        Vector2 p = Dir(s, a) * rr;
                        Vector2 t = new Vector2(Mathf.Cos(a) * (s.clockwise ? 1f : -1f), -Mathf.Sin(a));
                        bool end = k == 1 && i == 0 || k == n;
                        path.Add(new RailNode { p = new Vector3(p.x, k * r + (float)i / sub * r, p.y), hard = end, tangent = new Vector3(t.x, 0f, t.y), pitch = false });
                    }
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
