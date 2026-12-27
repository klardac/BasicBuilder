using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Difference of simple plan polygons: an outline less the cuts that cross it or each other (a stairwell over a
    /// floor's edge becomes a notch; overlapping wells become one). Cuts may touch, overlap or share sides.
    /// </summary>
    internal static class PolyBool
    {
        const float Eps = 1e-4f;
        enum Side { Out, In, OnSame, OnOpposite }

        /// <summary>
        /// The loops of <paramref name="outline"/> less the union of <paramref name="cuts"/>: counter-clockwise outer loops
        /// and clockwise holes, the area on their left. Empty when the cuts take it all.
        /// </summary>
        public static List<List<Vector2>> Subtract(List<Vector2> outline, List<List<Vector2>> cuts)
        {
            var loops = new List<List<Vector2>> { Ccw(outline) };
            foreach (var c in cuts) if (c.Count >= 3) loops.Add(Ccw(c));
            var pts = new List<Vector2>();
            int Index(Vector2 p)
            {
                for (int i = 0; i < pts.Count; i++) if ((pts[i] - p).sqrMagnitude < Eps * Eps) return i;
                pts.Add(p);
                return pts.Count - 1;
            }
            var edges = new List<(int a, int b)>();
            var seen = new HashSet<(int, int)>();
            for (int i = 0; i < loops.Count; i++)
            {
                var l = Split(loops, i);
                for (int k = 0; k < l.Count; k++)
                {
                    Vector2 p = l[k], q = l[(k + 1) % l.Count];
                    if ((q - p).sqrMagnitude < Eps * Eps) continue;
                    Vector2 m = (p + q) * 0.5f, dir = (q - p).normalized;
                    bool keep;
                    if (i == 0)
                    {
                        // the outline where no cut covers it (a cut's side running the other way only touches it)
                        keep = true;
                        for (int j = 1; j < loops.Count && keep; j++) { var s = Classify(m, dir, loops[j]); if (s == Side.In || s == Side.OnSame) keep = false; }
                    }
                    else
                    {
                        // a cut's side inside the outline and outside the other cuts (a side two cuts share once), turned round
                        keep = Classify(m, dir, loops[0]) == Side.In;
                        for (int j = 1; j < loops.Count && keep; j++)
                        {
                            if (j == i) continue;
                            var s = Classify(m, dir, loops[j]);
                            if (s == Side.In || s == Side.OnOpposite || s == Side.OnSame && j < i) keep = false;
                        }
                        (p, q) = (q, p);
                    }
                    if (!keep) continue;
                    int ia = Index(p), ib = Index(q);
                    if (ia != ib && seen.Add((ia, ib))) edges.Add((ia, ib));
                }
            }
            var dp = pts.ConvertAll(p => new D2(p.x, p.y));
            var result = new List<List<Vector2>>();
            foreach (var loop in Poly2D.TraceLoops(dp, edges))
            {
                var l = loop.ConvertAll(i => pts[i]);
                // drop points that only split a straight side
                for (int k = l.Count - 1; k >= 0 && l.Count > 3; k--)
                {
                    Vector2 a = l[(k + l.Count - 1) % l.Count], b = l[k], c = l[(k + 1) % l.Count];
                    if (Mathf.Abs(Polyline.Cross(b - a, c - b)) < Eps * Mathf.Max(Eps, (b - a).magnitude + (c - b).magnitude) && Vector2.Dot(b - a, c - b) > 0f) l.RemoveAt(k);
                }
                if (l.Count >= 3 && Mathf.Abs(Area(l)) > Eps * Eps) result.Add(l);
            }
            return result;
        }

        public static float Area(List<Vector2> l)
        {
            float a = 0f;
            for (int i = 0; i < l.Count; i++) a += Polyline.Cross(l[i], l[(i + 1) % l.Count]);
            return a * 0.5f;
        }

        static List<Vector2> Ccw(List<Vector2> l)
        {
            var c = new List<Vector2>(l);
            if (Area(c) < 0f) c.Reverse();
            return c;
        }

        /// <summary>Loop <paramref name="i"/> with a point wherever another loop's sides cross or touch its sides.</summary>
        static List<Vector2> Split(List<List<Vector2>> loops, int i)
        {
            var l = loops[i];
            var r = new List<Vector2>();
            var ts = new List<float>();
            for (int k = 0; k < l.Count; k++)
            {
                Vector2 p = l[k], q = l[(k + 1) % l.Count], d = q - p;
                float len2 = d.sqrMagnitude;
                ts.Clear();
                if (len2 > Eps * Eps)
                    for (int j = 0; j < loops.Count; j++)
                    {
                        if (j == i) continue;
                        var o = loops[j];
                        for (int n = 0; n < o.Count; n++)
                        {
                            Vector2 a = o[n], b = o[(n + 1) % o.Count], e = b - a;
                            float den = Polyline.Cross(d, e);
                            if (Mathf.Abs(den) > 1e-9f * Mathf.Sqrt(len2 * e.sqrMagnitude))
                            {
                                float t = Polyline.Cross(a - p, e) / den, u = Polyline.Cross(a - p, d) / den;
                                float te = Eps / Mathf.Sqrt(len2), ue = Eps / Mathf.Max(Eps, e.magnitude);
                                if (t > te && t < 1f - te && u > -ue && u < 1f + ue) ts.Add(t);
                            }
                            else if (Mathf.Abs(Polyline.Cross(a - p, d)) / Mathf.Sqrt(len2) < Eps)
                            {
                                // the same line: the other side's ends that lie inside this side
                                foreach (var x in new[] { a, b })
                                {
                                    float t = Vector2.Dot(x - p, d) / len2;
                                    if (t * Mathf.Sqrt(len2) > Eps && (1f - t) * Mathf.Sqrt(len2) > Eps) ts.Add(t);
                                }
                            }
                        }
                    }
                r.Add(p);
                ts.Sort();
                foreach (float t in ts) r.Add(p + d * t);
            }
            return r;
        }

        /// <summary>Where a side's middle point lies against a loop: inside, outside, or on one of its sides (running the same way or not).</summary>
        static Side Classify(Vector2 m, Vector2 dir, List<Vector2> loop)
        {
            for (int k = 0; k < loop.Count; k++)
            {
                Vector2 a = loop[k], b = loop[(k + 1) % loop.Count], e = b - a;
                float len2 = e.sqrMagnitude;
                if (len2 < Eps * Eps) continue;
                float t = Mathf.Clamp01(Vector2.Dot(m - a, e) / len2);
                if ((a + e * t - m).sqrMagnitude < Eps * Eps) return Vector2.Dot(dir, e) > 0f ? Side.OnSame : Side.OnOpposite;
            }
            return Shapes.PointInPolygon(m, loop) ? Side.In : Side.Out;
        }
    }
}
