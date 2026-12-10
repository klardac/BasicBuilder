using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    internal sealed class RoofSpec
    {
        public List<Node2> outline = new List<Node2>();
        public RoofType type = RoofType.Gable;
        public float pitch = 30f, overhang = 0.3f, thickness = 0.15f, gableThickness = 0.2f;
        public bool turn, fillGables = true;
        /// <summary>A flat ceiling on the walls, under the slopes.</summary>
        public bool ceiling;
        public bool gutters, downpipes, ridgeTiles;
        /// <summary>Height of the wall round a flat roof (0: none), and of the ground the downpipes reach.</summary>
        public float parapet, ground = -3f;
        public readonly List<Window> windows = new List<Window>();

        /// <summary>A roof window: its middle in plan (x, z), its size across and up the slope.</summary>
        public struct Window
        {
            public string name;
            public Vector2 middle;
            public float width, height;
        }
    }

    /// <summary>
    /// Builds roofs as closed solids: flat slabs for any outline, hip and gable roofs for outlines with square corners
    /// (see <see cref="RoofPlan"/>) and shed roofs over a rectangle. The roof's underside meets y = 0 on the outline; the
    /// eaves hang over by the overhang. Between the walls a slope's underside is lower: it starts at their inner top edge,
    /// so no ledge shows inside. Every face is flat, with metric UVs that run up the slope.
    /// </summary>
    internal static class RoofMesher
    {
        public const int RoofSlot = 0, UndersideSlot = 1, EdgeSlot = 2, GableSlot = 3, GutterSlot = 4, SlotCount = 5;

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
            if (!CanSlope(s.outline, type))
            {
                res.warnings.Add(type == RoofType.Shed ? "A Shed roof needs a rectangular outline (4 square corners): built flat."
                    : $"A {type} roof needs an outline with square corners only: built flat.");
                type = RoofType.Flat;
            }
            res.built = type;
            if (type != RoofType.Flat) { Slopes(mb, s, type, res); return res; }

            float t = Mathf.Max(0.02f, s.thickness), o = Mathf.Max(0f, s.overhang);
            var pts = new List<PlanPoint>();
            foreach (var n in Polyline.EnsureCounterClockwise(new List<Node2>(s.outline))) pts.Add(new PlanPoint(n.p, 0f));
            var grown = PlanOps.ToNodes(PlanOps.OffsetLoop(pts, o), true); // counter-clockwise: right of travel is outside
            if (s.windows.Count == 0) Shapes.Prism(mb, grown, 0f, t, EdgeSlot, RoofSlot, UndersideSlot);
            else
            {
                var refused = new List<int>();
                Shapes.Slab(mb, grown, s.windows.ConvertAll(w => new List<Node2>
                {
                    Node2.Hard(w.middle.x - w.width * 0.5f, w.middle.y - w.height * 0.5f), Node2.Hard(w.middle.x + w.width * 0.5f, w.middle.y - w.height * 0.5f),
                    Node2.Hard(w.middle.x + w.width * 0.5f, w.middle.y + w.height * 0.5f), Node2.Hard(w.middle.x - w.width * 0.5f, w.middle.y + w.height * 0.5f),
                }), 0f, t, EdgeSlot, RoofSlot, UndersideSlot, refused);
                foreach (int i in refused) Refuse(res, s.windows[i]);
            }
            if (s.parapet > 0.01f)
                Shapes.Slab(mb, grown, new List<List<Node2>> { PlanOps.ToNodes(PlanOps.OffsetLoop(pts, o - Mathf.Min(s.gableThickness, 0.3f)), true) }, t, t + s.parapet, GableSlot, GableSlot, GableSlot);
            res.ridgeHeight = t;
            return res;
        }

        static void Refuse(Result res, RoofSpec.Window w) => res.warnings.Add($"{w.name}: does not fit on one slope of the roof, or overlaps another window.");

        /// <summary>The outline suits the type of roof (any outline suits a flat one).</summary>
        internal static bool CanSlope(List<Node2> outline, RoofType type) =>
            type == RoofType.Flat || (type == RoofType.Shed ? Rectangle(outline, out _, out _, out _, out _, out _) : RoofPlan.Of(outline) != null);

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
            public float slope;

            /// <summary>Plan coordinates (along u, along v) and height to a point.</summary>
            public Vector3 P(float U, float V, float y)
            {
                Vector2 p = c + u * U + v * V;
                return new Vector3(p.x, y, p.y);
            }

            public Vector3 Dir(float U, float V) { Vector2 d = u * U + v * V; return new Vector3(d.x, 0f, d.y); }

            /// <summary>A flat face; UVs run along its horizontal edge and up its slope (never mirrored).</summary>
            public void Face(List<Vector3> loop, int slot, Vector3 outward, List<List<Vector3>> holes = null, Vector3? origin = null)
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
                PlanarFill.Add(mb, clean, n, SlopeFrame(n, origin ?? clean[0]), slot, holes);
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

        /// <summary>The slopes of a roof: the whole of them, and the part between the walls, where the underside is lower by the drop.</summary>
        sealed class Layout
        {
            public RoofPlan plan;
            public Dictionary<(int heading, float at), List<List<int>>> top, inner;
            public float slope, T, drop;
        }

        static Layout Lay(RoofSpec s, RoofType type)
        {
            float slope = Mathf.Tan(Mathf.Clamp(s.pitch, 5f, 70f) * Mathf.Deg2Rad), o = Mathf.Max(0f, s.overhang), g = s.gableThickness;
            // T: the thickness straight up
            var lay = new Layout { plan = RoofPlan.Of(s.outline), slope = slope, T = Mathf.Max(0.02f, s.thickness) / Mathf.Cos(Mathf.Atan(slope)) };
            if (type == RoofType.Shed)
            {
                // it slopes along the second side, or the first when turned
                Rectangle(s.outline, out _, out Vector2 u, out Vector2 v, out float a, out float b);
                g = Mathf.Min(g, Mathf.Min(a, b) * 0.5f);
                Vector2 rise = s.turn ? -u : v;
                var low = lay.plan.Low(new Vector2(Vector2.Dot(rise, lay.plan.u), Vector2.Dot(rise, lay.plan.v)));
                lay.top = lay.plan.Slope(low, o);
                lay.inner = lay.plan.Slope(low, -g);
            }
            else
            {
                if (type == RoofType.Gable) lay.plan.Gable(s.turn, o);
                lay.top = lay.plan.Slopes(-o, o);
                lay.inner = lay.plan.Slopes(g, -g);
            }
            lay.drop = g * slope;
            return lay;
        }

        static void Slopes(MeshBuilder mb, RoofSpec s, RoofType type, Result res)
        {
            var lay = Lay(s, type);
            var plan = lay.plan;
            float slope = lay.slope, T = lay.T;
            var x = new Ctx { mb = mb, c = plan.origin, u = plan.u, v = plan.v, slope = slope };
            foreach (var w in s.windows)
                if (!plan.Hole(lay.top, lay.inner, plan.ToFrame(w.middle), w.width, w.height * Mathf.Cos(Mathf.Atan(slope)))) Refuse(res, w);
            // the whole roof, the part of it between the walls, and the rest of the underside
            var (top, inner, under) = (lay.top, lay.inner, plan.Without(lay.top, lay.inner));
            (top, inner, under) = (plan.Fit(top), plan.Fit(inner, top, under), plan.Fit(under, top, inner));

            Vector3 At(int id, float up) { var p = plan.Point(id); return x.P(p.x, p.z, p.y * slope + up); }
            void Sheet(Dictionary<(int heading, float at), List<List<int>>> slopes, float up, int slot, float facing)
            {
                foreach (var (side, loops) in slopes)
                {
                    Vector2 rise = RoofPlan.InwardDir(side.heading);
                    // textures start at the eaves
                    var eave = top[side].SelectMany(l => l).Select(plan.Point).OrderBy(p => p.y).ThenBy(p => side.heading % 2 == 0 ? p.x : p.z).First();
                    foreach (var loop in loops.Where(l => plan.Area(l) > 0f))
                        x.Face(loop.ConvertAll(i => At(i, up)), slot, (Vector3.up - x.Dir(rise.x, rise.y) * slope) * facing,
                            loops.Where(l => plan.Area(l) < 0f && plan.Covers(new List<List<int>> { loop }, new Vector2(plan.Point(l[0]).x, plan.Point(l[0]).z))).Select(l => l.ConvertAll(i => At(i, up))).ToList(), x.P(eave.x, eave.z, eave.y * slope + up));
                }
            }
            void Rim(Dictionary<(int heading, float at), List<List<int>>> slopes, float y0, float y1, int slot)
            {
                foreach (var (a, b) in RoofPlan.Rim(slopes))
                {
                    Vector3 d = plan.Point(b) - plan.Point(a);
                    x.Face(new List<Vector3> { At(a, y0), At(b, y0), At(b, y1), At(a, y1) }, slot, x.Dir(d.z, -d.x));
                }
            }
            Sheet(top, T, RoofSlot, 1f);
            Sheet(under, 0f, UndersideSlot, -1f);
            Sheet(inner, -lay.drop, UndersideSlot, -1f);
            Rim(top, 0f, T, EdgeSlot);              // fascia, verges and windows
            Rim(inner, -lay.drop, 0f, UndersideSlot); // the step over the walls' inner faces
            res.ridgeHeight = top.Values.SelectMany(l => l).SelectMany(l => l).Max(i => plan.Point(i).y) * slope + T;

            if (s.ceiling)
                foreach (var loop in plan.Around(inner))
                    Shapes.Prism(mb, loop.ConvertAll(p => new Node2(plan.FromFrame(p), true)), 0f, 0.05f, UndersideSlot, UndersideSlot, UndersideSlot);

            if (s.ridgeTiles) RidgeTiles(x, plan, top, T);
            if (s.gutters) Gutters(x, plan, top, T, s);

            if (!s.fillGables) return;
            if (type == RoofType.Shed) { ShedWalls(mb, s, slope); return; }
            float g = s.gableThickness;
            foreach (var e in plan.ends)
            {
                // a triangular wall under the end, as thick as the walls
                float mid = (e.lo + e.hi) * 0.5f, half = (e.hi - e.lo) * 0.5f;
                Vector2 m = e.side.heading % 2 == 0 ? new Vector2(mid, e.side.at) : new Vector2(e.side.at, mid), n = -RoofPlan.InwardDir(e.side.heading);
                Vector2 outward = plan.u * n.x + plan.v * n.y;
                var wall = new Ctx { mb = mb, c = plan.origin + plan.u * m.x + plan.v * m.y, u = outward, v = new Vector2(-outward.y, outward.x) };
                Extrude(wall, new List<Vector2> { new Vector2(-half, 0f), new Vector2(half, 0f), new Vector2(0f, half * slope) }, -g, 0f, GableSlot);
            }
        }

        /// <summary>A cap along every ridge and hip, lying on the slopes on both sides of it.</summary>
        static void RidgeTiles(Ctx x, RoofPlan plan, Dictionary<(int heading, float at), List<List<int>>> top, float T)
        {
            var sideOf = new Dictionary<(int, int), (int heading, float at)>();
            foreach (var (side, loops) in top)
                foreach (var e in loops.SelectMany(RoofPlan.Edges)) sideOf[e] = side;
            const float w = 0.14f;
            foreach (var ((a, b), left) in sideOf)
            {
                if (a > b || !sideOf.TryGetValue((b, a), out var right) || right.Equals(left)) continue;
                Vector3 p = plan.Point(a), q = plan.Point(b), m = (p + q) * 0.5f;
                Vector2 middle = new Vector2(m.x, m.z), across = new Vector2(p.z - q.z, q.x - p.x).normalized; // to the left
                // how fast each slope falls away from the edge; a valley rises
                float Fall((int heading, float at) side, float to) => (m.y - RoofPlan.On(side, middle + across * to).y) / Mathf.Abs(to) * x.slope;
                float l = Fall(left, 0.1f), r = Fall(right, -0.1f);
                if (l + r < 1e-3f) continue;
                var profile = new[]
                {
                    new Vector2(w, -l * w - 0.01f), new Vector2(w * 0.5f, -l * w * 0.5f + 0.045f), new Vector2(-w * 0.5f, -r * w * 0.5f + 0.045f), new Vector2(-w, -r * w - 0.01f), new Vector2(0f, -0.04f),
                };
                List<Vector3> Ring(Vector3 at)
                {
                    var ring = new List<Vector3>();
                    foreach (var v in profile) ring.Add(x.P(at.x, at.z, at.y * x.slope + T) + x.Dir(across.x, across.y) * v.x + Vector3.up * v.y);
                    return ring;
                }
                Tube(x, Ring(p), Ring(q), RoofSlot);
            }
        }

        /// <summary>A closed solid between two outlines with as many corners (the second is the first moved).</summary>
        static void Tube(Ctx x, List<Vector3> a, List<Vector3> b, int slot)
        {
            Vector3 Middle(List<Vector3> l) => l.Aggregate(Vector3.zero, (s, p) => s + p) / l.Count;
            Vector3 ca = Middle(a), cb = Middle(b), axis = cb - ca;
            x.Face(a, slot, -axis);
            x.Face(b, slot, axis);
            // outward: the outline's own sides, whichever way it runs
            float area = 0f;
            for (int i = 0; i < a.Count; i++) area += Vector3.Dot(Vector3.Cross(a[i] - ca, a[(i + 1) % a.Count] - ca), axis);
            for (int i = 0; i < a.Count; i++)
            {
                int j = (i + 1) % a.Count;
                x.Face(new List<Vector3> { a[i], a[j], b[j], b[i] }, slot, Vector3.Cross(a[j] - a[i], axis) * Mathf.Sign(area));
            }
        }

        /// <summary>A gutter along every eave and, where wanted, a pipe from its end down the wall.</summary>
        static void Gutters(Ctx x, RoofPlan plan, Dictionary<(int heading, float at), List<List<int>>> top, float T, RoofSpec s)
        {
            float o = Mathf.Max(0f, s.overhang), eave = -o * x.slope;
            var eaves = RoofPlan.Rim(top).Where(e => Mathf.Abs(plan.Point(e.a).y + o) < 1e-3f && Mathf.Abs(plan.Point(e.b).y + o) < 1e-3f).ToList();
            const float w = 0.12f, h = 0.1f, t = 0.012f;
            var profile = new[]
            {
                new Vector2(0f, 0f), new Vector2(w, 0f), new Vector2(w, h), new Vector2(w - t, h), new Vector2(w - t, t), new Vector2(t, t), new Vector2(t, h), new Vector2(0f, h),
            };
            float bottom = eave + T - 0.02f - h;
            Vector2 Along((int a, int b) e) { Vector3 d = plan.Point(e.b) - plan.Point(e.a); return new Vector2(d.x, d.z).normalized; }
            foreach (var e in eaves)
            {
                Vector3 p = plan.Point(e.a), q = plan.Point(e.b);
                Vector2 d = Along(e), n = new Vector2(d.y, -d.x), a = new Vector2(p.x, p.z), b = new Vector2(q.x, q.z);
                float length = (b - a).magnitude;
                // round an outer corner the two gutters run into each other
                bool Outer((int, int) first, (int, int) second) => Polyline.Cross(Along(first), Along(second)) > 0.5f;
                if (eaves.Any(f => f.b == e.a && Outer(f, e))) a -= d * w;
                if (eaves.Any(f => f.a == e.b && Outer(e, f))) b += d * w;
                Vector3 At(Vector2 c, float outwards, float y) => x.P(c.x + n.x * outwards, c.y + n.y * outwards, y);
                List<Vector3> Ring(Vector2 c) => profile.Select(v => At(c, v.x, bottom + v.y)).ToList();
                Tube(x, Ring(a), Ring(b), GutterSlot);

                if (!s.downpipes || length < 2f * o + 0.6f) continue;
                // out of the gutter near its end, back to the wall, and down it
                Vector2 at = new Vector2(q.x, q.z) - d * (o + 0.25f);
                float near = -o + 0.06f;
                Vector3 from = At(at, w * 0.5f, bottom + 0.005f), bend = At(at, near, bottom - Mathf.Max(0.1f, (w * 0.5f - near) * 0.7f));
                if (bend.y < s.ground + 0.3f) continue;
                Pipe(x, from, bend);
                Pipe(x, bend + Vector3.up * 0.03f, new Vector3(bend.x, s.ground, bend.z));
            }
        }

        static void Pipe(Ctx x, Vector3 a, Vector3 b)
        {
            Vector3 axis = (b - a).normalized, u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.99f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(axis, u);
            List<Vector3> Ring(Vector3 c)
            {
                var r = new List<Vector3>();
                for (int i = 0; i < 8; i++) r.Add(c + (u * Mathf.Cos(i * Mathf.PI / 4f) + v * Mathf.Sin(i * Mathf.PI / 4f)) * 0.04f);
                return r;
            }
            Tube(x, Ring(a), Ring(b), GutterSlot);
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

        /// <summary>The high wall and the two triangles under a shed roof.</summary>
        static void ShedWalls(MeshBuilder mb, RoofSpec s, float slope)
        {
            // low at V = -b, rising towards V = +b
            Rectangle(s.outline, out Vector2 c, out Vector2 u, out Vector2 v, out float a, out float b);
            if (s.turn)
            {
                (u, v) = (v, -u);
                (a, b) = (b, a);
            }
            var x = new Ctx { mb = mb, c = c, u = u, v = v, slope = slope };
            float yu(float V) => (V + b) * slope;
            float g = Mathf.Min(s.gableThickness, Mathf.Min(a, b));
            // the high wall along V = +b, then the two triangles at the ends (between them, not overlapping)
            Extrude(x, new List<Vector2> { new Vector2(b - g, 0f), new Vector2(b, 0f), new Vector2(b, yu(b)), new Vector2(b - g, yu(b - g)) }, -a, a, GableSlot);
            var tri = new List<Vector2> { new Vector2(-b, 0f), new Vector2(b - g, 0f), new Vector2(b - g, yu(b - g)) };
            Extrude(x, tri, a - g, a, GableSlot);
            Extrude(x, tri, -a, -a + g, GableSlot);
        }

        // ------------------------------------------------------------------ what sits on a roof

        /// <summary>A roof's upper surface: where its windows and chimneys sit.</summary>
        public sealed class Surface
        {
            readonly RoofSpec spec;
            readonly Layout lay; // null: flat

            public Surface(RoofSpec s)
            {
                spec = s;
                if (s.outline.Count >= 3 && s.type != RoofType.Flat && CanSlope(s.outline, s.type)) lay = Lay(s, s.type);
            }

            /// <summary>Height of the ridge.</summary>
            public float Ridge => lay == null ? spec.thickness : lay.top.Values.SelectMany(l => l).SelectMany(l => l).Max(i => lay.plan.Point(i).y) * lay.slope + lay.T;

            /// <summary>Thickness of the roof, straight up.</summary>
            public float Thickness => lay == null ? spec.thickness : lay.T;

            /// <summary>The surface over a point of the plan: its height, which way it faces and which way is up it.</summary>
            public bool At(Vector2 p, out float y, out Vector3 normal, out Vector3 up)
            {
                y = spec.thickness; normal = Vector3.up; up = Vector3.forward;
                if (lay == null) return Shapes.PointInPolygon(p, spec.outline);
                var q = lay.plan.ToFrame(p);
                foreach (var (side, loops) in lay.top)
                {
                    if (!lay.plan.Covers(loops, q)) continue;
                    Vector2 d = RoofPlan.InwardDir(side.heading);
                    d = lay.plan.u * d.x + lay.plan.v * d.y;
                    y = RoofPlan.On(side, q).y * lay.slope + lay.T;
                    normal = new Vector3(-d.x * lay.slope, 1f, -d.y * lay.slope).normalized;
                    up = new Vector3(d.x, lay.slope, d.y).normalized;
                    return true;
                }
                return false;
            }

            /// <summary>The middle (in plan) of the largest slope.</summary>
            public Vector2 Middle()
            {
                var loop = lay == null ? spec.outline.ConvertAll(n => n.p)
                    : lay.top.Values.SelectMany(l => l).OrderByDescending(lay.plan.Area).First().ConvertAll(i => lay.plan.FromFrame(new Vector2(lay.plan.Point(i).x, lay.plan.Point(i).z)));
                Vector2 sum = Vector2.zero;
                float area = 0f;
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
                    float k = Polyline.Cross(a, b);
                    sum += (a + b) * k;
                    area += k;
                }
                return Mathf.Abs(area) < 1e-6f ? loop[0] : sum / (3f * area);
            }
        }
    }
}
