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
    /// The roof's underside meets y = 0 on the outline; the eaves hang over by the overhang. Every face is a flat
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
            var ctx = new Ctx { mb = mb, c = c, u = u, v = v, slope = slope, T = T };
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

            /// <summary>Plan coordinates (along u, along v) and height to a point.</summary>
            public Vector3 P(float U, float V, float y)
            {
                Vector2 p = c + u * U + v * V;
                return new Vector3(p.x, y, p.y);
            }

            public Vector3 Dir(float U, float V) { Vector2 d = u * U + v * V; return new Vector3(d.x, 0f, d.y); }

            /// <summary>A flat face; UVs run along its horizontal edge and up its slope (never mirrored).</summary>
            public void Face(List<Vector3> loop, int slot, Vector3 outward)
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
                PlanarFill.Add(mb, clean, n, SlopeFrame(n, clean[0]), slot);
            }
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
                x.Face(new List<Vector3> { x.P(A, side * B, yu(B)), x.P(-A, side * B, yu(B)), x.P(-A, 0f, ridge), x.P(A, 0f, ridge) }, UndersideSlot, -outward);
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
            foreach (float y0 in new[] { x.T, 0f })
            {
                int slot = y0 > 0f ? RoofSlot : UndersideSlot;
                float sg = y0 > 0f ? 1f : -1f;
                foreach (float side in new[] { 1f, -1f })
                {
                    x.Face(new List<Vector3> { x.P(side * A, side * B, eave + y0), x.P(-side * A, side * B, eave + y0), x.P(-side * r, 0f, ridge + y0), x.P(side * r, 0f, ridge + y0) },
                        slot, (Vector3.up + x.Dir(0f, side) * x.slope) * sg);
                    x.Face(new List<Vector3> { x.P(side * A, -side * B, eave + y0), x.P(side * A, side * B, eave + y0), x.P(side * r, 0f, ridge + y0) },
                        slot, (Vector3.up + x.Dir(side, 0f) * x.slope) * sg);
                }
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
            x.Face(new List<Vector3> { x.P(-A, -B, yu(-B)), x.P(A, -B, yu(-B)), x.P(A, B, yu(B)), x.P(-A, B, yu(B)) }, UndersideSlot, -outward);
            foreach (float side in new[] { 1f, -1f })
            {
                float V = side * B;
                x.Face(new List<Vector3> { x.P(-A, V, yu(V)), x.P(A, V, yu(V)), x.P(A, V, yu(V) + x.T), x.P(-A, V, yu(V) + x.T) }, EdgeSlot, x.Dir(0f, side));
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
