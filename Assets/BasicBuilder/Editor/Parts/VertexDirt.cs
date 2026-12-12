using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Dirt and corner masks in the vertex colours (Settings > Dirt Masks), for a shader to darken what is near the ground and
    /// in corners: red, 1 at a wall's, column's or stair's bottom and 0 a Dirt Height above it; green, 1 in a wall's corners
    /// and along a floor's edges and 0 a Corner Width away; blue 0 (1 in a mesh without masks), alpha 1.
    /// The sample shader "Basic Builder/Lit Dirt" reads them.
    /// </summary>
    internal static class VertexDirt
    {
        public static bool For(Component part) => part is BuilderWall || part is BuilderFloor || part is BuilderColumn || part is BuilderStairs || part is BuilderSpiralStairs;

        public static void Write(Component part, Mesh mesh)
        {
            var s = BuilderSettings.instance;
            float height = Mathf.Max(0.01f, s.dirtHeight), width = Mathf.Max(0.01f, s.cornerWidth);
            var v = mesh.vertices;
            var c = new Color32[v.Length];
            float bottom = mesh.bounds.min.y;
            var corners = new List<Vector2>();
            var edges = new List<(Vector2, Vector2)>();
            switch (part)
            {
                case BuilderWall w:
                {
                    var info = BuilderSystem.Describe(w);
                    bottom = info.Bottom;
                    var path = info.path;
                    for (int i = 0; i < path.NodeCount; i++)
                        if (path.closed || path.IsHard(i))
                        {
                            Vector3 p = path.NodePoint(i, info.spec.offset);
                            corners.Add(new Vector2(p.x, p.z));
                        }
                    break;
                }
                case BuilderFloor f:
                    for (int i = 0; i < f.points.Count; i++) edges.Add((f.points[i].position, f.points[(i + 1) % f.points.Count].position));
                    break;
            }
            bool dirt = !(part is BuilderFloor);
            for (int i = 0; i < v.Length; i++)
            {
                var q = new Vector2(v[i].x, v[i].z);
                float r = dirt ? 1f - Mathf.Clamp01((v[i].y - bottom) / height) : 0f;
                float near = float.MaxValue;
                foreach (var k in corners) near = Mathf.Min(near, (q - k).magnitude);
                foreach (var (a, b) in edges)
                {
                    Vector2 ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
                    near = Mathf.Min(near, (a + ab * t - q).magnitude);
                }
                float g = near == float.MaxValue ? 0f : 1f - Mathf.Clamp01(near / width);
                c[i] = new Color32((byte)Mathf.RoundToInt(r * 255f), (byte)Mathf.RoundToInt(g * 255f), 0, 255);
            }
            mesh.colors32 = c;
        }
    }
}
