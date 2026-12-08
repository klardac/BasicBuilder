using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A point of a 2D path or profile. <see cref="hard"/> points are sharp corners (split normals);
    /// smooth points use <see cref="tangent"/> (unit, in the direction of travel) for exact normals,
    /// or the average of their two edges when the tangent is zero.
    /// </summary>
    internal struct Node2
    {
        public Vector2 p;
        public Vector2 tangent;
        public bool hard;

        public Node2(Vector2 p, bool hard = true) { this.p = p; tangent = Vector2.zero; this.hard = hard; }
        public Node2(Vector2 p, Vector2 tangent, bool hard) { this.p = p; this.tangent = tangent; this.hard = hard; }

        public static Node2 Hard(float x, float y) => new Node2(new Vector2(x, y), true);
        public static Node2 Smooth(float x, float y) => new Node2(new Vector2(x, y), false);
        public override string ToString() => $"{p}{(hard ? " hard" : "")}";
    }

    /// <summary>2D polyline helpers: rounded / chamfered corners, subdivision, orientation.</summary>
    internal static class Polyline
    {
        public static List<Node2> FromPoints(IEnumerable<Vector2> pts)
        {
            var l = new List<Node2>();
            foreach (var p in pts) l.Add(new Node2(p, true));
            return l;
        }

        /// <summary>Shoelace area: positive when counter-clockwise (x right, y up).</summary>
        public static float SignedArea(IReadOnlyList<Node2> pts)
        {
            double a = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 p = pts[i].p, q = pts[(i + 1) % pts.Count].p;
                a += (double)p.x * q.y - (double)q.x * p.y;
            }
            return (float)(a * 0.5);
        }

        /// <summary>Reverses a closed loop when it is clockwise (tangents are flipped too).</summary>
        public static List<Node2> EnsureCounterClockwise(List<Node2> loop)
        {
            if (SignedArea(loop) >= 0) return loop;
            var r = new List<Node2>(loop.Count);
            for (int i = loop.Count - 1; i >= 0; i--)
            {
                var n = loop[i];
                n.tangent = -n.tangent;
                r.Add(n);
            }
            return r;
        }

        /// <summary>
        /// Replaces corners with circular arcs. <paramref name="radii"/>[i] is the radius at point i (0 = sharp),
        /// <paramref name="segments"/>[i] the arc's segment count (1 = straight chamfer).
        /// Radii that do not fit are shrunk so neighbouring arcs never overlap; two arcs that meet
        /// exactly (a radius of half the width on both corners of one side) form a half circle.
        /// The tangent points of an arc are smooth (the surface continues without a crease).
        /// </summary>
        public static List<Node2> RoundCorners(IReadOnlyList<Node2> pts, bool closed, IReadOnlyList<float> radii, IReadOnlyList<int> segments)
        {
            int n = pts.Count;
            var result = new List<Node2>();
            if (n < 3 && closed || n < 2) { result.AddRange(pts); return result; }

            var dirIn = new Vector2[n];
            var dirOut = new Vector2[n];
            var len = new float[n]; // length of edge i -> i+1
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 d = pts[j].p - pts[i].p;
                len[i] = d.magnitude;
                dirOut[i] = len[i] > 1e-7f ? d / len[i] : Vector2.zero;
            }
            for (int i = 0; i < n; i++) dirIn[i] = dirOut[(i - 1 + n) % n];

            // tangent length of every corner
            var tan = new float[n];
            var delta = new float[n];
            for (int i = 0; i < n; i++)
            {
                bool corner = closed || (i > 0 && i < n - 1);
                float r = i < radii.Count ? Mathf.Max(0f, radii[i]) : 0f;
                if (!corner || r <= 0f || dirIn[i] == Vector2.zero || dirOut[i] == Vector2.zero) continue;
                float cos = Mathf.Clamp(Vector2.Dot(dirIn[i], dirOut[i]), -1f, 1f);
                float d = Mathf.Acos(cos); // deflection
                if (d < 1e-4f || d > Mathf.PI - 1e-3f) continue;
                delta[i] = d;
                tan[i] = r * Mathf.Tan(d * 0.5f);
            }
            // shrink tangents that do not fit on their edges
            var factor = new float[n];
            for (int i = 0; i < n; i++) factor[i] = 1f;
            for (int i = 0; i < n; i++)
            {
                if (!closed && i == n - 1) break;
                int j = (i + 1) % n;
                float need = tan[i] + tan[j];
                if (need > len[i] && need > 0f)
                {
                    float f = len[i] / need;
                    factor[i] = Mathf.Min(factor[i], f);
                    factor[j] = Mathf.Min(factor[j], f);
                }
            }

            for (int i = 0; i < n; i++)
            {
                float t = tan[i] * factor[i];
                if (t <= 1e-6f)
                {
                    var keep = pts[i];
                    if (!closed && (i == 0 || i == n - 1)) keep.tangent = i == 0 ? dirOut[i] : dirIn[i];
                    Add(result, keep);
                    continue;
                }
                float d = delta[i];
                float r = t / Mathf.Tan(d * 0.5f);
                int seg = i < segments.Count ? Mathf.Max(1, segments[i]) : 8;
                Vector2 c = pts[i].p;
                Vector2 t0 = c - dirIn[i] * t;
                float side = Mathf.Sign(Cross(dirIn[i], dirOut[i]));
                Vector2 left = new Vector2(-dirIn[i].y, dirIn[i].x);
                Vector2 center = t0 + left * (r * side);
                Vector2 radius = t0 - center;
                bool chamfer = seg == 1;
                for (int k = 0; k <= seg; k++)
                {
                    float a = side * d * k / seg;
                    Vector2 p = center + Rotate(radius, a);
                    Vector2 tg = Rotate(dirIn[i], a);
                    bool end = k == 0 || k == seg;
                    Add(result, new Node2(p, tg, chamfer && end));
                }
            }
            if (closed && result.Count > 1 && (result[0].p - result[result.Count - 1].p).sqrMagnitude < 1e-10f)
            {
                var last = result[result.Count - 1];
                result.RemoveAt(result.Count - 1);
                result[0] = Merge(last, result[0]);
            }
            return result;
        }

        static void Add(List<Node2> list, Node2 node)
        {
            if (list.Count > 0 && (list[list.Count - 1].p - node.p).sqrMagnitude < 1e-10f)
            {
                list[list.Count - 1] = Merge(list[list.Count - 1], node);
                return;
            }
            list.Add(node);
        }

        static Node2 Merge(Node2 a, Node2 b)
        {
            // two arcs that touch: smooth only when both sides are smooth
            bool hard = a.hard || b.hard;
            Vector2 t = a.tangent != Vector2.zero ? a.tangent : b.tangent;
            return new Node2(a.p, hard ? Vector2.zero : t, hard);
        }

        /// <summary>Splits edges longer than <paramref name="maxLength"/> into equal parts (inserted points are smooth).</summary>
        public static List<Node2> Subdivide(IReadOnlyList<Node2> pts, bool closed, float maxLength)
        {
            var r = new List<Node2>();
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                r.Add(pts[i]);
                if (!closed && i == n - 1) break;
                if (maxLength <= 0f) continue;
                Vector2 a = pts[i].p, b = pts[(i + 1) % n].p;
                float l = (b - a).magnitude;
                int parts = Mathf.CeilToInt(l / maxLength - 1e-4f);
                if (parts < 2) continue;
                Vector2 dir = (b - a) / l;
                for (int k = 1; k < parts; k++) r.Add(new Node2(Vector2.Lerp(a, b, (float)k / parts), dir, false));
            }
            return r;
        }

        public static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        public static Vector2 Rotate(Vector2 v, float radians)
        {
            float c = Mathf.Cos(radians), s = Mathf.Sin(radians);
            return new Vector2(c * v.x - s * v.y, s * v.x + c * v.y);
        }

        /// <summary>Total length (closed loops include the closing edge).</summary>
        public static float Length(IReadOnlyList<Node2> pts, bool closed)
        {
            float l = 0;
            for (int i = 0; i + 1 < pts.Count; i++) l += (pts[i + 1].p - pts[i].p).magnitude;
            if (closed && pts.Count > 1) l += (pts[0].p - pts[pts.Count - 1].p).magnitude;
            return l;
        }
    }
}
