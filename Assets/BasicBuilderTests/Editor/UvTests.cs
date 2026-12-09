using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Faces that span a bend (a trim's face, a ring's underside) keep their texture's shape: no shear, no
    /// diagonal crease.</summary>
    public class UvTests
    {
        /// <summary>Every triangle's UV area equals its area (UVs are metric and unsheared) on a swept frame.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void SweptFrame_TrianglesKeepTheirShapeInUv(bool square)
        {
            var plan = new List<Node2>();
            if (square) foreach (var p in new[] { new Vector2(0, 0), new Vector2(2, 0), new Vector2(2, 1.5f), new Vector2(0, 1.5f) }) plan.Add(Node2.Hard(p.x, p.y));
            else for (int i = 0; i < 16; i++) { float a = i * Mathf.PI * 2f / 16; plan.Add(new Node2(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.5f, true)); }
            var frames = Frames.FromPlan(plan, true);
            // a frame 12 cm wide and 3 cm deep (a trim), or a ring's flat underside and top
            var profile = new SweepProfile { closed = true };
            profile.Add(Node2.Hard(0.06f, 0f)).Add(Node2.Hard(0.06f, 0.03f)).Add(Node2.Hard(-0.06f, 0.03f)).Add(Node2.Hard(-0.06f, 0f));
            var mb = new MeshBuilder();
            Sweep.Build(mb, frames, true, profile, SweepOptions.Default);
            float worst = 0f;
            foreach (var (quad, idx) in mb.Triangles())
            {
                var tris = quad ? new[] { (idx[0], idx[1], idx[2]), (idx[0], idx[2], idx[3]) } : new[] { (idx[0], idx[1], idx[2]) };
                foreach (var (a, b, c) in tris)
                {
                    float area = Vector3.Cross(mb.Position(b) - mb.Position(a), mb.Position(c) - mb.Position(a)).magnitude * 0.5f;
                    Vector2 u0 = mb.Uv(b) - mb.Uv(a), u1 = mb.Uv(c) - mb.Uv(a);
                    float uvArea = Mathf.Abs(u0.x * u1.y - u0.y * u1.x) * 0.5f;
                    worst = Mathf.Max(worst, Mathf.Abs(area - uvArea) / Mathf.Max(area, 1e-6f));
                }
            }
            Assert.Less(worst, 0.02f, "worst relative difference between a triangle's area and its UV area");
        }
    }
}
