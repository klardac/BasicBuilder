using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Plan point lists (corners with bevels) to sweep paths, and offsets between walls and floors.</summary>
    internal static class PlanOps
    {
        /// <summary>The rounded path of the corners (arcs split into smooth nodes). Duplicate corners are dropped.</summary>
        public static List<Node2> ToNodes(IReadOnlyList<PlanPoint> points, bool closed)
        {
            var pts = new List<Node2>();
            var radii = new List<float>();
            var segs = new List<int>();
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (pts.Count > 0 && (pts[pts.Count - 1].p - p.position).sqrMagnitude < 1e-10f) continue;
                pts.Add(new Node2(p.position, true));
                radii.Add(Mathf.Max(0f, p.radius));
                segs.Add(Mathf.Max(1, p.segments));
            }
            if (closed && pts.Count > 1 && (pts[0].p - pts[pts.Count - 1].p).sqrMagnitude < 1e-10f)
            {
                pts.RemoveAt(pts.Count - 1); radii.RemoveAt(radii.Count - 1); segs.RemoveAt(segs.Count - 1);
            }
            return Polyline.RoundCorners(pts, closed && pts.Count >= 3, radii, segs);
        }

        /// <summary>Lateral position of the wall's middle relative to its drawn line.</summary>
        public static float CenterOffset(WallAlignment a, float thickness) =>
            a == WallAlignment.Front ? -thickness * 0.5f : a == WallAlignment.Back ? thickness * 0.5f : 0f;

        /// <summary>
        /// Offsets a closed loop of corners sideways (+ = to the right of travel). Corner radii grow on the
        /// outside of a bend and shrink on its inside, so the offset follows the rounded wall exactly.
        /// </summary>
        public static List<PlanPoint> OffsetLoop(IReadOnlyList<PlanPoint> points, float distance)
        {
            int n = points.Count;
            var r = new List<PlanPoint>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 p = points[i].position, prev = points[(i - 1 + n) % n].position, next = points[(i + 1) % n].position;
                Vector2 dIn = (p - prev).normalized, dOut = (next - p).normalized;
                Vector2 rIn = new Vector2(dIn.y, -dIn.x), rOut = new Vector2(dOut.y, -dOut.x); // right of travel (x right, y = z up)
                Vector2 m = rIn + rOut;
                m = m.sqrMagnitude < 1e-8f ? rIn : m.normalized;
                float scale = 1f / Mathf.Max(0.2f, Vector2.Dot(m, rIn));
                float turn = Polyline.Cross(dIn, dOut); // > 0 left turn: the right side is the outside
                float radius = points[i].radius;
                if (radius > 0f) radius = Mathf.Max(0f, radius + (turn > 0 ? distance : -distance));
                r.Add(new PlanPoint(p + m * distance * scale, radius, points[i].segments));
            }
            return r;
        }

        /// <summary>Area of a closed loop of corners (bevels ignored), positive when counter-clockwise (x, z).</summary>
        public static float Area(IReadOnlyList<PlanPoint> points)
        {
            double a = 0;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 p = points[i].position, q = points[(i + 1) % points.Count].position;
                a += (double)p.x * q.y - (double)q.x * p.y;
            }
            return (float)(a * 0.5);
        }
    }
}
