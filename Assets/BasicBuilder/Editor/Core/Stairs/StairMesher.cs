using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Everything that shapes a staircase, resolved (rise from the level, materials aside).</summary>
    internal sealed class StairSpec
    {
        public List<StairModule> modules = new List<StairModule>();
        public float width = 1f, going = 0.28f, rise = 3f;
        public bool autoSteps = true;
        public float targetRiser = 0.175f;
        public StairStyle style;
        public float slabThickness = 0.15f, nosing = 0.02f, nosingThickness = 0.03f, uTurnGap = 0.1f;
    }

    /// <summary>
    /// Builds modular stairs. Every module (a flight or a landing) is its side profile swept across the stairs'
    /// width: one grid of quads whose V climbs the profile, so a texture runs up a riser, over the nosing and along
    /// the tread without a seam, and whose U runs across the width. The sides (stringers) are a quad grid of step
    /// columns, unfolded from the first riser. Landings turn the stairs left, right or back (U).
    /// </summary>
    internal static class StairMesher
    {
        public const int StepSlot = 0, SideSlot = 1, UnderSlot = 2, SlotCount = 3;

        /// <summary>A module placed in the stairs' local space.</summary>
        public struct Placed
        {
            public int module;
            public StairModuleKind kind;
            /// <summary>Middle of the module's front edge (y = 0).</summary>
            public Vector3 origin;
            /// <summary>Walking direction (horizontal).</summary>
            public Vector3 dir;
            /// <summary>Height of the module's start and end (its floor before the first step, its top).</summary>
            public float y0, y1;
            public int steps;
            /// <summary>Length along <see cref="dir"/>.</summary>
            public float length;
            /// <summary>Extent across, along Cross(up, dir) (the right-hand side walking up).</summary>
            public float acrossMin, acrossMax;

            public Vector3 Right => Vector3.Cross(Vector3.up, dir);
            public Vector3 Point(float along, float across, float y) => origin + dir * along + Right * across + Vector3.up * y;
        }

        public sealed class Layout
        {
            public readonly List<Placed> modules = new List<Placed>();
            public float riser, rise;
            public int totalSteps;
            /// <summary>Middle of the top step's back edge, and the walking direction there.</summary>
            public Vector3 end, endDir;
        }

        public struct Result
        {
            public Layout layout;
            public int quads, triangles;
        }

        /// <summary>The steps of every flight (in module order). With Auto Steps the rise decides the total.</summary>
        public static List<int> StepCounts(StairSpec s)
        {
            var weights = new List<int>();
            foreach (var m in s.modules) if (m.kind == StairModuleKind.Flight) weights.Add(Mathf.Max(1, m.steps));
            if (!s.autoSteps || weights.Count == 0) return weights;
            int total = Mathf.Max(weights.Count, Mathf.RoundToInt(s.rise / Mathf.Max(0.05f, s.targetRiser)));
            int sum = 0;
            foreach (int w in weights) sum += w;
            // largest remainder, at least one step per flight
            var counts = new List<int>();
            var rest = new List<(float frac, int i)>();
            int used = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                float exact = (float)total * weights[i] / sum;
                int c = Mathf.Max(1, Mathf.FloorToInt(exact));
                counts.Add(c);
                used += c;
                rest.Add((exact - Mathf.Floor(exact), i));
            }
            rest.Sort((a, b) => b.frac != a.frac ? b.frac.CompareTo(a.frac) : a.i.CompareTo(b.i));
            for (int k = 0; used < total; k = (k + 1) % rest.Count) { counts[rest[k].i]++; used++; }
            for (int k = rest.Count - 1; used > total && k >= 0; k--)
                if (counts[rest[k].i] > 1) { counts[rest[k].i]--; used--; }
            return counts;
        }

        /// <summary>Places the modules: flights climb, landings turn.</summary>
        public static Layout Plan(StairSpec s)
        {
            var lay = new Layout { rise = Mathf.Max(0.05f, s.rise) };
            var counts = StepCounts(s);
            foreach (int c in counts) lay.totalSteps += c;
            lay.riser = lay.totalSteps > 0 ? lay.rise / lay.totalSteps : 0f;
            float w = Mathf.Max(0.1f, s.width), g = Mathf.Max(0.05f, s.going), gap = Mathf.Max(0f, s.uTurnGap);
            Vector3 p = Vector3.zero, d = Vector3.forward;
            float y = 0f;
            int flight = 0;
            for (int i = 0; i < s.modules.Count; i++)
            {
                var m = s.modules[i];
                var pl = new Placed { module = i, kind = m.kind, origin = p, dir = d, y0 = y, acrossMin = -w * 0.5f, acrossMax = w * 0.5f };
                Vector3 right = Vector3.Cross(Vector3.up, d);
                if (m.kind == StairModuleKind.Flight)
                {
                    int n = counts[flight++];
                    pl.steps = n;
                    pl.length = n * g;
                    y += n * lay.riser;
                    p += d * pl.length;
                }
                else
                {
                    switch (m.turn)
                    {
                        case StairTurn.Left:
                        case StairTurn.Right:
                        {
                            float side = m.turn == StairTurn.Right ? 1f : -1f;
                            pl.length = w;
                            p += d * (w * 0.5f) + right * (side * w * 0.5f);
                            d = right * side;
                            break;
                        }
                        case StairTurn.UTurnLeft:
                        case StairTurn.UTurnRight:
                        {
                            float side = m.turn == StairTurn.UTurnRight ? 1f : -1f;
                            pl.length = w;
                            if (side > 0) pl.acrossMax = w * 1.5f + gap;
                            else pl.acrossMin = -w * 1.5f - gap;
                            p += right * (side * (w + gap));
                            d = -d;
                            break;
                        }
                        default:
                            pl.length = m.depth > 1e-4f ? m.depth : w;
                            p += d * pl.length;
                            break;
                    }
                }
                pl.y1 = y;
                lay.modules.Add(pl);
            }
            lay.end = p + Vector3.up * y;
            lay.endDir = d;
            return lay;
        }

        public static Result Build(MeshBuilder mb, StairSpec s, bool ramp = false)
        {
            mb.EnsureSubmeshes(SlotCount);
            var res = new Result { layout = Plan(s) };
            int q0 = mb.QuadCount, t0 = mb.TriangleCount;
            foreach (var pl in res.layout.modules)
            {
                if (pl.kind != StairModuleKind.Flight)
                {
                    SweepModule(mb, pl, LandingProfile(s, pl), true);
                    continue;
                }
                var shape = new FlightShape(s, pl, res.layout.riser);
                if (ramp)
                {
                    SweepModule(mb, pl, RampProfile(shape), true);
                    continue;
                }
                SweepModule(mb, pl, FlightProfile(shape), false);
                // the sides: U matches the swept faces at each side (0 on the right, minus the width on the left)
                Vector3 right = pl.Right;
                FlightSide(mb, shape, pl, pl.acrossMax, 0f, right);
                FlightSide(mb, shape, pl, pl.acrossMin, -(pl.acrossMax - pl.acrossMin), -right);
            }
            res.quads = mb.QuadCount - q0;
            res.triangles = mb.TriangleCount - t0;
            return res;
        }

        /// <summary>
        /// The side shape of one flight, shared by its swept faces and its side faces so that both meet vertex for
        /// vertex. The sides are filled column by column (one column per tread), each column a ladder of quads
        /// between the step heights, so they come out as a regular quad grid.
        /// </summary>
        sealed class FlightShape
        {
            public int n;
            public float g, r, y0, L, nose, nt, slope, drop;
            public bool slab, hasNose;
            /// <summary>Column lines along the flight (every tread edge, and where a slab meets the floor).</summary>
            public readonly List<float> xs = new List<float>();
            /// <summary>Heights the side grid is cut at: every step and every nosing underside.</summary>
            public readonly List<float> levels = new List<float>();
            const float Gap = 0.02f;

            public FlightShape(StairSpec s, Placed pl, float riser)
            {
                n = pl.steps; r = riser; y0 = pl.y0; L = pl.length;
                g = Mathf.Max(0.05f, s.going);
                slab = s.style == StairStyle.Slab;
                slope = r / g;
                drop = s.slabThickness * Mathf.Sqrt(1f + slope * slope);
                nose = Mathf.Min(s.nosing, g * 0.5f);
                nt = Mathf.Min(s.nosingThickness, r * 0.5f);
                hasNose = nose > 1e-4f && nt > 1e-4f;
                for (int k = 0; k <= n; k++) xs.Add(k * g);
                if (slab)
                {
                    float xa = (drop - y0) / slope; // the underside meets the floor
                    if (xa > 1e-3f && xa < L - 1e-3f && !xs.Exists(x => Mathf.Abs(x - xa) < 1e-3f)) { xs.Add(xa); xs.Sort(); }
                }
                for (int k = 0; k <= n; k++) levels.Add(y0 + k * r);
                if (hasNose) for (int k = 1; k <= n; k++) levels.Add(Top(k) - nt);
                levels.Sort();
            }

            public float Top(int k) => y0 + k * r;
            public float Bottom(float x) => slab ? Mathf.Max(0f, y0 + x * slope - drop) : 0f;
            /// <summary>The step whose tread lies over x (1-based).</summary>
            public int StepAt(float x) => Mathf.Clamp(Mathf.FloorToInt(x / g + 1e-4f) + 1, 1, n);

            /// <summary>Grid heights strictly between lo (kept clear of it) and hi.</summary>
            public IEnumerable<float> Between(float lo, float hi)
            {
                foreach (float y in levels) if (y > lo + Gap && y < hi - 1e-5f) yield return y;
            }

            /// <summary>A side column's edge at x, bottom to top.</summary>
            public List<float> Edge(float x, float top)
            {
                var l = new List<float> { Bottom(x) };
                l.AddRange(Between(Bottom(x), top));
                l.Add(top);
                return l;
            }
        }

        /// <summary>
        /// A flight's side profile, clockwise (x along the walking direction, y up): up the first riser, over every
        /// nosing and tread, down the back, along the bottom. It carries every vertex of the side grid that lies on it.
        /// </summary>
        static SweepProfile FlightProfile(FlightShape f)
        {
            var p = new SweepProfile { closed = true };
            void Add(float x, float y, int slot)
            {
                int c = p.points.Count;
                if (c > 0 && (p.points[c - 1].p - new Vector2(x, y)).sqrMagnitude < 1e-12f) { p.edgeSubmesh[c - 1] = slot; return; }
                p.Add(Node2.Hard(x, y), slot);
            }

            // front: the first riser, down to the bottom
            float yb0 = f.Bottom(0f);
            Add(0f, yb0, StepSlot);
            foreach (float y in f.Between(yb0, f.Top(1) - (f.hasNose ? f.nt : 0f))) Add(0f, y, StepSlot);
            for (int k = 1; k <= f.n; k++)
            {
                float x0 = (k - 1) * f.g, x1 = k * f.g, top = f.Top(k);
                if (f.hasNose)
                {
                    Add(x0, top - f.nt, StepSlot);
                    Add(x0 - f.nose, top - f.nt, StepSlot);
                    Add(x0 - f.nose, top, StepSlot);
                }
                Add(x0, top, StepSlot);
                foreach (float x in f.xs) if (x > x0 + 1e-5f && x < x1 - 1e-5f) Add(x, top, StepSlot);
                Add(x1, top, k == f.n ? UnderSlot : StepSlot);
            }
            // back, then the bottom (or the slab's underside) back to the front
            var back = new List<float>(f.Between(f.Bottom(f.L), f.Top(f.n)));
            for (int i = back.Count - 1; i >= 0; i--) Add(f.L, back[i], UnderSlot);
            for (int i = f.xs.Count - 1; i >= 1; i--) Add(f.xs[i], f.Bottom(f.xs[i]), UnderSlot);
            p.edgeSubmesh[p.edgeSubmesh.Count - 1] = UnderSlot;
            return p;
        }

        /// <summary>A flight as a ramp (for colliders), clockwise.</summary>
        static SweepProfile RampProfile(FlightShape f)
        {
            var p = new SweepProfile { closed = true };
            float yb0 = f.Bottom(0f), ybL = f.Bottom(f.L);
            p.Add(Node2.Hard(0f, yb0), StepSlot);
            if (yb0 < f.y0 - 1e-5f) p.Add(Node2.Hard(0f, f.y0), StepSlot);
            p.Add(Node2.Hard(f.L, f.Top(f.n)), UnderSlot);
            p.Add(Node2.Hard(f.L, ybL), UnderSlot);
            if (f.slab && yb0 <= 1e-5f && ybL > 1e-5f)
            {
                float xa = (f.drop - f.y0) / f.slope;
                if (xa > 1e-4f && xa < f.L - 1e-4f) p.Add(Node2.Hard(xa, 0f), UnderSlot);
            }
            p.edgeSubmesh[p.edgeSubmesh.Count - 1] = UnderSlot;
            return p;
        }

        /// <summary>
        /// One side of a flight (a stringer face): columns of quads between the step heights, plus the nosings.
        /// Its texture continues from the first riser around the corner.
        /// </summary>
        static void FlightSide(MeshBuilder mb, FlightShape f, Placed pl, float across, float u, Vector3 normal)
        {
            Vector3 right = pl.Right;
            Vector3 P(float x, float y) => pl.origin + right * across + pl.dir * x + Vector3.up * y;
            float yb0 = f.Bottom(0f), y1 = f.Top(1);
            var uv = UvFrame.Hinge(P(0f, yb0), P(0f, y1), new Vector2(u, yb0), new Vector2(u, y1), normal);
            var index = new Dictionary<Vector2Int, int>();
            int V(float x, float y)
            {
                var key = new Vector2Int(Mathf.RoundToInt(x * 100000f), Mathf.RoundToInt(y * 100000f));
                if (index.TryGetValue(key, out int i)) return i;
                Vector3 p = P(x, y);
                i = mb.AddVertex(p, normal, uv.Map(p));
                index.Add(key, i);
                return i;
            }
            void Face(params int[] v)
            {
                // clockwise seen from the front
                Vector3 a = mb.Position(v[0]), b = mb.Position(v[1]), c = mb.Position(v[2]);
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f;
                if (v.Length == 4)
                {
                    if (flip) mb.AddQuad(v[3], v[2], v[1], v[0], SideSlot);
                    else mb.AddQuad(v[0], v[1], v[2], v[3], SideSlot);
                }
                else if (flip) mb.AddTriangle(v[2], v[1], v[0], SideSlot);
                else mb.AddTriangle(v[0], v[1], v[2], SideSlot);
            }

            for (int i = 0; i + 1 < f.xs.Count; i++)
            {
                float xa = f.xs[i], xb = f.xs[i + 1];
                float top = f.Top(f.StepAt((xa + xb) * 0.5f));
                var A = f.Edge(xa, top);
                var B = f.Edge(xb, top);
                // a ladder from the top down; leftover rungs on one side become triangles
                int ia = A.Count - 1, ib = B.Count - 1;
                while (ia > 0 && ib > 0)
                {
                    Face(V(xa, A[ia - 1]), V(xb, B[ib - 1]), V(xb, B[ib]), V(xa, A[ia]));
                    ia--; ib--;
                }
                for (; ia > 0; ia--) Face(V(xa, A[ia - 1]), V(xb, B[0]), V(xa, A[ia]));
                for (; ib > 0; ib--) Face(V(xa, A[0]), V(xb, B[ib - 1]), V(xb, B[ib]));
            }
            if (f.hasNose)
                for (int k = 1; k <= f.n; k++)
                {
                    float x0 = (k - 1) * f.g, top = f.Top(k);
                    Face(V(x0 - f.nose, top - f.nt), V(x0, top - f.nt), V(x0, top), V(x0 - f.nose, top));
                }
        }

        /// <summary>A landing's side profile, clockwise: front, top, back, bottom.</summary>
        static SweepProfile LandingProfile(StairSpec s, Placed pl)
        {
            float y = pl.y0, yb = s.style == StairStyle.Slab ? Mathf.Max(0f, y - s.slabThickness) : 0f;
            if (y - yb < 1e-3f) yb = y - 0.01f; // a landing on the floor still has some body
            var p = new SweepProfile { closed = true };
            p.Add(Node2.Hard(0f, yb), StepSlot);
            p.Add(Node2.Hard(0f, y), StepSlot);
            p.Add(Node2.Hard(pl.length, y), UnderSlot);
            p.Add(Node2.Hard(pl.length, yb), UnderSlot);
            return p;
        }

        /// <summary>Sweeps a profile across the module, from its right side to its left side (optionally closing the sides).</summary>
        static void SweepModule(MeshBuilder mb, Placed pl, SweepProfile profile, bool caps)
        {
            Vector3 right = pl.Right;
            var frames = new List<SweepFrame>
            {
                new SweepFrame { origin = pl.origin + right * pl.acrossMax, right = pl.dir, up = Vector3.up, scale = 1f, tangent = -right, hard = true },
                new SweepFrame { origin = pl.origin + right * pl.acrossMin, right = pl.dir, up = Vector3.up, scale = 1f, tangent = -right, hard = true },
            };
            var opt = SweepOptions.Default;
            opt.flip = true; // the profile runs clockwise, so V climbs the risers
            opt.vStart = profile.points.Count > 0 ? profile.points[0].p.y : 0f;
            opt.uStart = 0f;
            opt.capStart = opt.capEnd = caps;
            opt.capHingeEdge = 0;
            opt.capSubmesh = SideSlot;
            Sweep.Build(mb, frames, false, profile, opt);
        }
    }
}
