using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    internal sealed class RoofSpec
    {
        public List<Node2> outline = new List<Node2>();
        public RoofType type = RoofType.Gable;
        public float pitch = 30f, overhang = 0.3f, thickness = 0.15f, gableThickness = 0.2f;
        public bool turn, fillGables = true;
    }

    /// <summary>
    /// Builds roofs as closed solids: flat slabs for any outline, and shed, gable and hip roofs over a rectangle.
    /// The roof's underside meets y = 0 on the outline; the eaves hang over by the overhang. Between the walls a slope's
    /// underside is lower: it starts at their inner top edge, so no ledge shows inside. Every face is a flat
    /// quad (or a triangle at a hip's end) with metric UVs that run up the slope.
    /// </summary>
    internal static class RoofMesher
    {
        public const int RoofSlot = 0, UndersideSlot = 1, EdgeSlot = 2, GableSlot = 3, SlotCount = 4;

        public sealed class Result
        {
            public readonly List<string> warnings = new List<string>();
            public RoofType built;
            public float ridgeHeight;
        }

        public static Result Build(MeshBuilder mb, RoofSpec s)
        {
            mb.EnsureSubmeshes(SlotCount);
            var res = new Result();
            if (s.outline.Count < 3) return res;
            var type = s.type;
            if (type != RoofType.Flat && !Rectangle(s.outline, out _, out _, out _, out _, out _))
            {
                res.warnings.Add($"A {type} roof needs a rectangular outline (4 corners, square angles): built flat.");
                type = RoofType.Flat;
            }
            res.built = type;
            float t = Mathf.Max(0.02f, s.thickness), o = Mathf.Max(0f, s.overhang);
            if (type == RoofType.Flat)
            {
                var pts = new List<PlanPoint>();
                foreach (var n in Polyline.EnsureCounterClockwise(new List<Node2>(s.outline))) pts.Add(new PlanPoint(n.p, 0f));
                var grown = PlanOps.OffsetLoop(pts, o); // counter-clockwise: right of travel is outside
                Shapes.Prism(mb, PlanOps.ToNodes(grown, true), 0f, t, EdgeSlot, RoofSlot, UndersideSlot);
                res.ridgeHeight = t;
                return res;
            }

            Rectangle(s.outline, out Vector2 c, out Vector2 u, out Vector2 v, out float a, out float b);
            // the ridge runs along u: the long side, unless turned (a shed slopes along v)
            // a hip's ridge always runs along the long side
            bool swap = type == RoofType.Shed ? s.turn : type == RoofType.Hip ? a < b : (a < b) != s.turn;
            if (swap)
            {
                (u, v) = (v, -u);
                (a, b) = (b, a);
            }
            float slope = Mathf.Tan(Mathf.Clamp(s.pitch, 5f, 70f) * Mathf.Deg2Rad);
            float T = t / Mathf.Cos(Mathf.Atan(slope)); // vertical thickness
            float g = Mathf.Min(s.gableThickness, Mathf.Min(a, b) * 0.5f); // the walls under it
            var ctx = new Ctx { mb = mb, c = c, u = u, v = v, slope = slope, T = T, ia = a - g, ib = b - g, drop = g * slope };
            switch (type)
            {
                case RoofType.Gable: Gable(ctx, a, b, o, s, res); break;
                case RoofType.Hip: Hip(ctx, a, b, o, res); break;
                case RoofType.Shed: Shed(ctx, a, b, o, s, res); break;
            }
            return res;
        }

        /// <summary>True for 4 corners with square angles; centre, axes (unit) and half sizes.</summary>
        internal static bool Rectangle(List<Node2> outline, out Vector2 c, out Vector2 u, out Vector2 v, out float a, out float b)
        {
            c = u = v = default; a = b = 0f;
            if (outline.Count != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                Vector2 e0 = (outline[(i + 1) % 4].p - outline[i].p).normalized, e1 = (outline[(i + 2) % 4].p - outline[(i + 1) % 4].p).normalized;
                if (Mathf.Abs(Vector2.Dot(e0, e1)) > 1e-3f) return false;
            }
            Vector2 p0 = outline[0].p, p1 = outline[1].p, p2 = outline[2].p;
            c = (p0 + p2) * 0.5f;
            u = (p1 - p0).normalized; a = (p1 - p0).magnitude * 0.5f;
            v = (p2 - p1).normalized; b = (p2 - p1).magnitude * 0.5f;
            if (Polyline.Cross(u, v) < 0f) v = -v; // right-handed in plan
            return a > 1e-3f && b > 1e-3f;
        }

        sealed class Ctx
        {
            public MeshBuilder mb;
            public Vector2 c, u, v;
            public float slope, T;
            /// <summary>Half sizes between the walls, and how much lower the underside is there.</summary>
            public float ia, ib, drop;

            /// <summary>Plan coordinates (along u, along v) and height to a point.</summary>
            public Vector3 P(float U, float V, float y)
            {
                Vector2 p = c + u * U + v * V;
                return new Vector3(p.x, y, p.y);
            }

            public Vector3 Dir(float U, float V) { Vector2 d = u * U + v * V; return new Vector3(d.x, 0f, d.y); }

            /// <summary>A flat face; UVs run along its horizontal edge and up its slope (never mirrored).</summary>
            public void Face(List<Vector3> loop, int slot, Vector3 outward, List<Vector3> hole = null)
            {
                var clean = new List<Vector3>();
                foreach (var p in loop) if (clean.Count == 0 || (clean[clean.Count - 1] - p).sqrMagnitude > 1e-10f) clean.Add(p);
                while (clean.Count > 1 && (clean[0] - clean[clean.Count - 1]).sqrMagnitude < 1e-10f) clean.RemoveAt(clean.Count - 1);
                if (clean.Count < 3) return;
                Vector3 n = Vector3.zero;
                for (int i = 0; i < clean.Count; i++) n += Vector3.Cross(clean[i], clean[(i + 1) % clean.Count]);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                if (Vector3.Dot(n, outward) < 0f) n = -n;
                PlanarFill.Add(mb, clean, n, SlopeFrame(n, clean[0]), slot, hole != null ? new[] { hole } : null);
            }

            /// <summary>The upright edge of the lowered underside, over the walls' inner face: from its side p-q up to the underside.</summary>
            public void Step(Vector3 p, Vector3 q, Vector3 outward) =>
                Face(new List<Vector3> { p, q, q + Vector3.up * drop, p + Vector3.up * drop }, UndersideSlot, outward);
        }

        /// <summary>U horizontal in the face, V up its slope, Cross(U, V) = -normal (Unity's unmirrored rule).</summary>
        static UvFrame SlopeFrame(Vector3 n, Vector3 origin)
        {
            Vector3 a = Vector3.Cross(Vector3.up, n);
            if (a.sqrMagnitude < 1e-8f) return UvFrame.Planar(n, origin);
            a.Normalize();
            Vector3 b = Vector3.Cross(a, n);
            if (b.y < 0f) { a = -a; b = -b; }
            return new UvFrame { origin = origin, a = a, b = b, uvOrigin = Vector2.zero };
        }

        static void Gable(Ctx x, float a, float b, float o, RoofSpec s, Result res)
        {
            float A = a + o, B = b + o;
            float yu(float V) => (b - Mathf.Abs(V)) * x.slope;
            float ridge = yu(0f);
            res.ridgeHeight = ridge + x.T;
            foreach (float side in new[] { 1f, -1f })
            {
                // the slope on this side: top and underside
                Vector3 outward = Vector3.up + x.Dir(0f, side) * x.slope;
                x.Face(new List<Vector3> { x.P(A, side * B, yu(B) + x.T), x.P(-A, side * B, yu(B) + x.T), x.P(-A, 0f, ridge + x.T), x.P(A, 0f, ridge + x.T) }, RoofSlot, outward);
                float V = side * x.ib, low = ridge - x.drop;
                x.Face(new List<Vector3>
                {
                    x.P(A, side * B, yu(B)), x.P(-A, side * B, yu(B)), x.P(-A, 0f, ridge), x.P(-x.ia, 0f, ridge),
                    x.P(-x.ia, V, x.drop), x.P(x.ia, V, x.drop), x.P(x.ia, 0f, ridge), x.P(A, 0f, ridge),
                }, UndersideSlot, -outward);
                x.Face(new List<Vector3> { x.P(x.ia, V, 0f), x.P(-x.ia, V, 0f), x.P(-x.ia, 0f, low), x.P(x.ia, 0f, low) }, UndersideSlot, -outward);
                x.Step(x.P(-x.ia, V, 0f), x.P(x.ia, V, 0f), x.Dir(0f, side));
                foreach (float end in new[] { 1f, -1f }) x.Step(x.P(end * x.ia, V, 0f), x.P(end * x.ia, 0f, low), x.Dir(end, 0f));
                // eave (fascia)
                x.Face(new List<Vector3> { x.P(-A, side * B, yu(B)), x.P(A, side * B, yu(B)), x.P(A, side * B, yu(B) + x.T), x.P(-A, side * B, yu(B) + x.T) }, EdgeSlot, x.Dir(0f, side));
                // verge (the roof's end, a chevron)
                x.Face(new List<Vector3>
                {
                    x.P(side * A, -B, yu(B)), x.P(side * A, -B, yu(B) + x.T), x.P(side * A, 0f, ridge + x.T),
                    x.P(side * A, B, yu(B) + x.T), x.P(side * A, B, yu(B)), x.P(side * A, 0f, ridge),
                }, EdgeSlot, x.Dir(side, 0f));
                if (s.fillGables) GableWall(x, side * a, -side, b, Mathf.Min(s.gableThickness, a), ridge);
            }
        }

        /// <summary>A triangular wall under a roof's end at U = at, reaching <paramref name="g"/> inwards.</summary>
        static void GableWall(Ctx x, float at, float inward, float b, float g, float ridge)
        {
            float inner = at + inward * g;
            Extrude(x, new List<Vector2> { new Vector2(-b, 0f), new Vector2(b, 0f), new Vector2(0f, ridge) }, Mathf.Min(at, inner), Mathf.Max(at, inner), GableSlot);
        }

        /// <summary>A closed prism: a profile in (V, height) extruded along U from u0 to u1.</summary>
        static void Extrude(Ctx x, List<Vector2> vy, float u0, float u1, int slot)
        {
            if (u1 - u0 < 1e-4f) return;
            x.Face(vy.ConvertAll(p => x.P(u0, p.x, p.y)), slot, x.Dir(-1f, 0f));
            x.Face(vy.ConvertAll(p => x.P(u1, p.x, p.y)), slot, x.Dir(1f, 0f));
            float area = 0f;
            for (int i = 0; i < vy.Count; i++) area += Polyline.Cross(vy[i], vy[(i + 1) % vy.Count]);
            for (int i = 0; i < vy.Count; i++)
            {
                Vector2 p = vy[i], q = vy[(i + 1) % vy.Count], d = q - p;
                Vector2 n = new Vector2(d.y, -d.x) * Mathf.Sign(area); // outward for either winding
                x.Face(new List<Vector3> { x.P(u0, p.x, p.y), x.P(u1, p.x, p.y), x.P(u1, q.x, q.y), x.P(u0, q.x, q.y) }, slot, x.Dir(0f, n.x) + Vector3.up * n.y);
            }
        }

        static void Hip(Ctx x, float a, float b, float o, Result res)
        {
            float A = a + o, B = b + o;
            float eave = -o * x.slope, ridge = b * x.slope, r = a - b;
            res.ridgeHeight = ridge + x.T;
            // four slopes from a rectangle (half sizes ha, hb, at height y) up to the ridge's ends, or to a smaller rectangle
            void Slopes(float ha, float hb, float y, float ta, float tb, float ty, int slot, float sg)
            {
                foreach (float side in new[] { 1f, -1f })
                {
                    x.Face(new List<Vector3> { x.P(side * ha, side * hb, y), x.P(-side * ha, side * hb, y), x.P(-side * ta, side * tb, ty), x.P(side * ta, side * tb, ty) },
                        slot, (Vector3.up + x.Dir(0f, side) * x.slope) * sg);
                    x.Face(new List<Vector3> { x.P(side * ha, -side * hb, y), x.P(side * ha, side * hb, y), x.P(side * ta, side * tb, ty), x.P(side * ta, -side * tb, ty) },
                        slot, (Vector3.up + x.Dir(side, 0f) * x.slope) * sg);
                }
            }
            Slopes(A, B, eave + x.T, r, 0f, ridge + x.T, RoofSlot, 1f);
            Slopes(A, B, eave, x.ia, x.ib, x.drop, UndersideSlot, -1f);
            Slopes(x.ia, x.ib, 0f, r, 0f, ridge - x.drop, UndersideSlot, -1f);
            foreach (float side in new[] { 1f, -1f })
            {
                x.Step(x.P(-x.ia, side * x.ib, 0f), x.P(x.ia, side * x.ib, 0f), x.Dir(0f, side));
                x.Step(x.P(side * x.ia, -x.ib, 0f), x.P(side * x.ia, x.ib, 0f), x.Dir(side, 0f));
            }
            // fascia all round
            var corners = new[] { x.P(A, -B, 0f), x.P(A, B, 0f), x.P(-A, B, 0f), x.P(-A, -B, 0f) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = corners[i], q = corners[(i + 1) % 4];
                Vector3 outward = (p + q) * 0.5f - x.P(0f, 0f, 0f);
                outward.y = 0f;
                x.Face(new List<Vector3> { p + Vector3.up * eave, q + Vector3.up * eave, q + Vector3.up * (eave + x.T), p + Vector3.up * (eave + x.T) }, EdgeSlot, outward);
            }
        }

        static void Shed(Ctx x, float a, float b, float o, RoofSpec s, Result res)
        {
            // low at V = -b, rising towards V = +b
            float A = a + o, B = b + o;
            float yu(float V) => (V + b) * x.slope;
            res.ridgeHeight = yu(B) + x.T;
            Vector3 outward = Vector3.up - x.Dir(0f, 1f) * x.slope;
            x.Face(new List<Vector3> { x.P(-A, -B, yu(-B) + x.T), x.P(A, -B, yu(-B) + x.T), x.P(A, B, yu(B) + x.T), x.P(-A, B, yu(B) + x.T) }, RoofSlot, outward);
            x.Face(new List<Vector3> { x.P(-A, -B, yu(-B)), x.P(A, -B, yu(-B)), x.P(A, B, yu(B)), x.P(-A, B, yu(B)) }, UndersideSlot, -outward,
                new List<Vector3> { x.P(-x.ia, -x.ib, yu(-x.ib)), x.P(x.ia, -x.ib, yu(-x.ib)), x.P(x.ia, x.ib, yu(x.ib)), x.P(-x.ia, x.ib, yu(x.ib)) });
            float lo = yu(-x.ib) - x.drop, hi = yu(x.ib) - x.drop;
            x.Face(new List<Vector3> { x.P(-x.ia, -x.ib, lo), x.P(x.ia, -x.ib, lo), x.P(x.ia, x.ib, hi), x.P(-x.ia, x.ib, hi) }, UndersideSlot, -outward);
            foreach (float side in new[] { 1f, -1f })
            {
                float V = side * B;
                x.Face(new List<Vector3> { x.P(-A, V, yu(V)), x.P(A, V, yu(V)), x.P(A, V, yu(V) + x.T), x.P(-A, V, yu(V) + x.T) }, EdgeSlot, x.Dir(0f, side));
                float y = side > 0f ? hi : lo;
                x.Step(x.P(-x.ia, side * x.ib, y), x.P(x.ia, side * x.ib, y), x.Dir(0f, side));
                x.Step(x.P(side * x.ia, -x.ib, lo), x.P(side * x.ia, x.ib, hi), x.Dir(side, 0f));
                float U = side * A;
                x.Face(new List<Vector3> { x.P(U, -B, yu(-B)), x.P(U, B, yu(B)), x.P(U, B, yu(B) + x.T), x.P(U, -B, yu(-B) + x.T) }, EdgeSlot, x.Dir(side, 0f));
            }
            if (!s.fillGables) return;
            float g = Mathf.Min(s.gableThickness, Mathf.Min(a, b));
            // the high wall along V = +b, then the two triangles at the ends (between them, not overlapping)
            Extrude(x, new List<Vector2> { new Vector2(b - g, 0f), new Vector2(b, 0f), new Vector2(b, yu(b)), new Vector2(b - g, yu(b - g)) }, -a, a, GableSlot);
            var tri = new List<Vector2> { new Vector2(-b, 0f), new Vector2(b - g, 0f), new Vector2(b - g, yu(b - g)) };
            Extrude(x, tri, a - g, a, GableSlot);
            Extrude(x, tri, -a, -a + g, GableSlot);
        }
    }
}
