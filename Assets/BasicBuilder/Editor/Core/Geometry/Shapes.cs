using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Builds sweep frames for common paths.</summary>
    internal static class Frames
    {
        /// <summary>
        /// Frames for a path drawn in plan: node (x, y) is the point (x, height, y). Sharp nodes get a miter,
        /// smooth nodes (arcs) keep their tangent so the swept faces bend without creases.
        /// </summary>
        public static List<SweepFrame> FromPlan(IReadOnlyList<Node2> nodes, bool closed, float height = 0f, Vector2? startCap = null, Vector2? endCap = null)
        {
            int n = nodes.Count;
            var frames = new List<SweepFrame>(n);
            Vector3 up = Vector3.up;
            Vector3 P(int i) => new Vector3(nodes[i].p.x, height, nodes[i].p.y);
            for (int i = 0; i < n; i++)
            {
                bool hasPrev = closed || i > 0, hasNext = closed || i < n - 1;
                Vector3 dIn = hasPrev ? (P(i) - P((i - 1 + n) % n)).normalized : Vector3.zero;
                Vector3 dOut = hasNext ? (P((i + 1) % n) - P(i)).normalized : Vector3.zero;
                var f = new SweepFrame { origin = P(i), up = up, scale = 1f };
                Vector2 t2 = nodes[i].tangent;
                if (!hasPrev || !hasNext)
                {
                    Vector3 d = hasNext ? dOut : dIn;
                    f.tangent = d;
                    f.right = Vector3.Cross(up, d).normalized;
                    f.hard = true;
                    // an end cut along a given direction (a joint with another wall): mitred like a corner
                    Vector2? cap = !hasPrev ? startCap : endCap;
                    if (cap.HasValue && cap.Value.sqrMagnitude > 1e-8f)
                    {
                        Vector3 c = new Vector3(cap.Value.x, 0f, cap.Value.y).normalized;
                        float dot = Vector3.Dot(c, f.right);
                        if (Mathf.Abs(dot) > 0.2f)
                        {
                            f.right = c * Mathf.Sign(dot);
                            f.scale = 1f / Mathf.Abs(dot);
                        }
                    }
                }
                else if (!nodes[i].hard && t2 != Vector2.zero)
                {
                    Vector3 d = new Vector3(t2.x, 0f, t2.y).normalized;
                    f.tangent = d;
                    f.right = Vector3.Cross(up, d).normalized;
                    f.hard = false;
                }
                else
                {
                    Vector3 rin = Vector3.Cross(up, dIn), rout = Vector3.Cross(up, dOut);
                    Vector3 m = rin + rout;
                    m = m.sqrMagnitude < 1e-8f ? rin : m.normalized;
                    f.right = m;
                    f.scale = 1f / Mathf.Max(0.2f, Vector3.Dot(m, rin));
                    f.tangent = (dIn + dOut).sqrMagnitude > 1e-8f ? (dIn + dOut).normalized : dOut;
                    f.hard = nodes[i].hard;
                }
                frames.Add(f);
            }
            return frames;
        }

        /// <summary>
        /// Frames around the Y axis for a lathe (closed loop). Profile x is the radius. The UV seam is at
        /// <paramref name="seamAngle"/> degrees (0 = +Z, 180 = -Z).
        /// </summary>
        public static List<SweepFrame> Lathe(int segments, float seamAngle = 180f)
        {
            segments = Mathf.Max(3, segments);
            var frames = new List<SweepFrame>(segments);
            for (int i = 0; i < segments; i++)
            {
                // decreasing angle so the path runs along Cross(right, up)
                float a = (seamAngle - 360f * i / segments) * Mathf.Deg2Rad;
                Vector3 r = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                frames.Add(new SweepFrame
                {
                    origin = Vector3.zero,
                    right = r,
                    up = Vector3.up,
                    scale = 1f,
                    tangent = Vector3.Cross(r, Vector3.up),
                    hard = false,
                });
            }
            return frames;
        }
    }

    /// <summary>Basic solids made from sweeps and planar fills.</summary>
    internal static class Shapes
    {
        /// <summary>
        /// A vertical prism from a closed plan outline (x, z): slabs, floors, square columns.
        /// Sides: U runs around the outline (continuous over rounded corners), V is the height.
        /// Top and bottom: planar X/Z mapping, so neighbouring floors line up.
        /// </summary>
        public static void Prism(MeshBuilder mb, IReadOnlyList<Node2> outline, float bottom, float top,
            int sideSubmesh = 0, int topSubmesh = 0, int bottomSubmesh = 0, bool capTop = true, bool capBottom = true)
        {
            var loop = Polyline.EnsureCounterClockwise(new List<Node2>(outline));
            loop = StartAtHardNode(loop);
            Sides(mb, loop, bottom, top, sideSubmesh);

            var topLoop = new List<Vector3>(loop.Count);
            var bottomLoop = new List<Vector3>(loop.Count);
            foreach (var n in loop)
            {
                topLoop.Add(new Vector3(n.p.x, top, n.p.y));
                bottomLoop.Add(new Vector3(n.p.x, bottom, n.p.y));
            }
            if (capTop) PlanarFill.Add(mb, topLoop, Vector3.up, UvFrame.Planar(Vector3.up), topSubmesh);
            if (capBottom) PlanarFill.Add(mb, bottomLoop, Vector3.down, UvFrame.Planar(Vector3.down), bottomSubmesh);
        }

        /// <summary>
        /// A solid of revolution around Y (round columns). <paramref name="profile"/> runs from the bottom to the
        /// top with x = radius. U runs around (each ring its own circumference), V up the profile.
        /// </summary>
        public static void Lathe(MeshBuilder mb, IReadOnlyList<Node2> profile, int segments, int submesh = 0,
            bool capBottom = true, bool capTop = true, int capSubmesh = -1, float seamAngle = 180f)
        {
            var frames = Frames.Lathe(segments, seamAngle);
            var prof = new SweepProfile { closed = false };
            foreach (var n in profile) prof.Add(n, submesh);
            var opt = SweepOptions.Default;
            opt.vStart = profile.Count > 0 ? profile[0].p.y : 0f;
            var res = Sweep.Build(mb, frames, true, prof, opt);
            int cap = capSubmesh >= 0 ? capSubmesh : submesh;
            if (profile.Count < 2) return;
            void Disk(int k, Vector3 normal)
            {
                if (profile[k].p.x <= 1e-5f) return;
                var ring = new List<Vector3>(frames.Count);
                for (int i = 0; i < frames.Count; i++) ring.Add(res.positions[i, k]);
                PlanarFill.Add(mb, ring, normal, UvFrame.Planar(normal), cap);
            }
            if (capBottom) Disk(0, Vector3.down);
            if (capTop) Disk(profile.Count - 1, Vector3.up);
        }

        /// <summary>
        /// A wall: a rectangle section swept along a plan path. The path's right side is the wall's front.
        /// A texture wraps from the front over the top to the back, around the corners and onto the end caps.
        /// </summary>
        public static Sweep.Result Wall(MeshBuilder mb, IReadOnlyList<Node2> path, bool closed, float thickness, float bottom, float top, int submesh = 0)
        {
            var nodes = new List<Node2>(path);
            if (closed) nodes = StartAtHardNode(nodes);
            var frames = Frames.FromPlan(nodes, closed);
            var profile = SweepProfile.Rectangle(thickness, bottom, top, submesh);
            var opt = SweepOptions.Default;
            opt.vStart = bottom;
            opt.capStart = opt.capEnd = !closed;
            opt.capHingeEdge = 0;
            return Sweep.Build(mb, frames, closed, profile, opt);
        }

        /// <summary>
        /// The vertical sides of a closed plan loop, facing the right of travel: outward for a counter-clockwise
        /// outline, into the void for a clockwise hole.
        /// </summary>
        public static void Sides(MeshBuilder mb, List<Node2> loop, float bottom, float top, int submesh)
        {
            var frames = Frames.FromPlan(loop, true);
            var profile = new SweepProfile { closed = false };
            profile.Add(Node2.Hard(0f, bottom), submesh);
            profile.Add(Node2.Hard(0f, top), submesh);
            var opt = SweepOptions.Default;
            opt.vStart = bottom;
            Sweep.Build(mb, frames, true, profile, opt);
        }

        /// <summary>
        /// A slab's edges. Straight ones are mapped like the slab's top (in plan, from the same origin), from the top down, so
        /// tiles run on over the edge; an outline with rounded corners is mapped round it.
        /// </summary>
        static void Edges(MeshBuilder mb, List<Node2> loop, float bottom, float top, int submesh, System.Func<Vector2, Vector2, (int low, int high)> slots = null)
        {
            // round corners are mapped round them; points that only split a straight side (a hole grid's) are not round
            bool Bends(int i)
            {
                Vector2 p = loop[(i + loop.Count - 1) % loop.Count].p, q = loop[(i + 1) % loop.Count].p, c = loop[i].p;
                return Mathf.Abs(Polyline.Cross((c - p).normalized, (q - c).normalized)) > 1e-3f;
            }
            if (Enumerable.Range(0, loop.Count).Any(i => !loop[i].hard && Bends(i))) { Sides(mb, loop, bottom, top, submesh); return; }
            for (int i = 0; i < loop.Count; i++)
            {
                Vector2 a = loop[i].p, b = loop[(i + 1) % loop.Count].p, d = b - a;
                if (d.sqrMagnitude < 1e-10f) continue;
                // right of travel: out of the slab round its outline, into the void round a hole (run clockwise)
                var n = new Vector3(d.y, 0f, -d.x).normalized;
                var uv = UvFrame.Planar(n, new Vector3(0f, top, 0f));
                var (low, high) = slots != null ? slots(a, b) : (submesh, submesh);
                // an edge between two walls of different materials: the lower half takes the one below, the upper the one above
                float mid = low == high ? top : (bottom + top) * 0.5f;
                PlanarFill.Add(mb, new List<Vector3> { new Vector3(a.x, bottom, a.y), new Vector3(b.x, bottom, b.y), new Vector3(b.x, mid, b.y), new Vector3(a.x, mid, a.y) }, n, uv, low);
                if (mid < top)
                    PlanarFill.Add(mb, new List<Vector3> { new Vector3(a.x, mid, a.y), new Vector3(b.x, mid, b.y), new Vector3(b.x, top, b.y), new Vector3(a.x, top, a.y) }, n, uv, high);
            }
        }

        /// <summary>
        /// A slab from a plan outline with holes (floors with stairwells and shafts). Holes that leave the outline or
        /// overlap an earlier hole are skipped; their indices are returned in <paramref name="refused"/>.
        /// </summary>
        /// <summary>Whether <see cref="Slab"/> would keep every hole: each inside the outline, crossing nothing, apart from the others.</summary>
        public static bool HolesFit(IReadOnlyList<Node2> outline, IReadOnlyList<List<Node2>> holes)
        {
            var loop = StartAtHardNode(Polyline.EnsureCounterClockwise(new List<Node2>(outline)));
            var kept = new List<List<Node2>>();
            foreach (var hole in holes)
            {
                var h = Polyline.EnsureCounterClockwise(new List<Node2>(hole));
                if (h.Count < 3 || !Inside(h, loop) || Crosses(h, loop)) return false;
                foreach (var k in kept) if (Crosses(h, k) || Inside(h, k, true) || Inside(k, h, true)) return false;
                kept.Add(h);
            }
            return true;
        }

        /// <summary>A piece of a notched slab: its outline, the holes (by index) that lie in it, and holes the notching made.</summary>
        public sealed class SlabPiece
        {
            public List<Node2> outline;
            public List<int> holes = new List<int>();
            public List<List<Node2>> extra = new List<List<Node2>>();
        }

        /// <summary>
        /// The outline less the notchable holes, when one of them crosses its edge or another of them: a stairwell over a
        /// floor's edge becomes a notch, overlapping wells one hole. The other holes are given to the piece they lie in.
        /// Null when every notchable hole fits as a hole (<see cref="Slab"/> takes outline and holes as they are).
        /// </summary>
        public static List<SlabPiece> Notch(IReadOnlyList<Node2> outline, IReadOnlyList<List<Node2>> holes, System.Func<int, bool> notchable)
        {
            var loop = StartAtHardNode(Polyline.EnsureCounterClockwise(new List<Node2>(outline)));
            var cut = new List<List<Node2>>();
            // only holes on the slab are cut from it: one off it is refused as before
            var notch = new bool[holes.Count];
            for (int i = 0; i < holes.Count; i++)
            {
                if (holes[i].Count < 3 || !notchable(i)) continue;
                var h = Polyline.EnsureCounterClockwise(new List<Node2>(holes[i]));
                if (!Crosses(h, loop) && !Inside(h, loop, true) && !Inside(loop, h, true)) continue;
                notch[i] = true;
                cut.Add(h);
            }
            bool needed = false;
            for (int a = 0; a < cut.Count && !needed; a++)
            {
                if (!Inside(cut[a], loop) || Crosses(cut[a], loop)) needed = true;
                for (int b = 0; b < a && !needed; b++)
                    if (Crosses(cut[a], cut[b]) || Inside(cut[a], cut[b], true) || Inside(cut[b], cut[a], true)) needed = true;
            }
            if (!needed) return null;
            var loops = PolyBool.Subtract(loop.ConvertAll(n => n.p), cut.ConvertAll(h => h.ConvertAll(n => n.p)));
            // the outline's own points keep their roundness; the cut's are sharp
            Node2 Keep(Vector2 p)
            {
                foreach (var n in loop) if ((n.p - p).sqrMagnitude < 1e-8f) return n;
                return new Node2(p);
            }
            var outers = loops.Where(l => PolyBool.Area(l) > 0f).ToList();
            var pieces = outers.Select(o => new SlabPiece { outline = o.ConvertAll(Keep) }).ToList();
            int Owner(Vector2 p)
            {
                int best = -1; float area = float.MaxValue;
                for (int k = 0; k < outers.Count; k++)
                {
                    float a = PolyBool.Area(outers[k]);
                    if (a < area && PointInPolygon(p, outers[k])) { best = k; area = a; }
                }
                return best;
            }
            foreach (var l in loops)
                if (PolyBool.Area(l) < 0f && Owner(l[0]) is int k && k >= 0) pieces[k].extra.Add(l.ConvertAll(p => new Node2(p)));
            for (int i = 0; i < holes.Count; i++)
            {
                if (holes[i].Count < 3 || notch[i]) continue;
                int k = Owner(holes[i][0].p);
                if (pieces.Count > 0) pieces[k >= 0 ? k : 0].holes.Add(i);
            }
            return pieces;
        }

        public static void Slab(MeshBuilder mb, IReadOnlyList<Node2> outline, IReadOnlyList<List<Node2>> holes, float bottom, float top,
            int sideSubmesh, int topSubmesh, int bottomSubmesh, List<int> refused = null, System.Func<Vector2, Vector2, (int low, int high)> outerSlots = null)
        {
            var loop = StartAtHardNode(Polyline.EnsureCounterClockwise(new List<Node2>(outline)));
            var kept = new List<List<Node2>>();
            for (int i = 0; i < holes.Count; i++)
            {
                var h = Polyline.EnsureCounterClockwise(new List<Node2>(holes[i]));
                bool ok = h.Count >= 3 && Inside(h, loop) && !Crosses(h, loop);
                foreach (var k in kept) if (ok && (Crosses(h, k) || Inside(h, k, true) || Inside(k, h, true))) ok = false;
                if (!ok) { refused?.Add(i); continue; }
                kept.Add(h);
            }
            // holes laid out like a wall's openings (rings of quads, rectangles around them) where they can be
            bool grid = SlabGrid.TryBuild(loop, kept, out var gridLoop, out var faces) && Sealed(faces, gridLoop, kept);
            Edges(mb, grid ? gridLoop : loop, bottom, top, sideSubmesh, outerSlots);
            var holeTop = new List<IReadOnlyList<Vector3>>();
            var holeBottom = new List<IReadOnlyList<Vector3>>();
            foreach (var h in kept)
            {
                // the hole's walls face into the void: run it clockwise
                var cw = new List<Node2>(h);
                cw.Reverse();
                for (int i = 0; i < cw.Count; i++) { var n = cw[i]; n.tangent = -n.tangent; cw[i] = n; }
                Edges(mb, StartAtHardNode(cw), bottom, top, sideSubmesh);
                holeTop.Add(h.ConvertAll(n => new Vector3(n.p.x, top, n.p.y)));
                holeBottom.Add(h.ConvertAll(n => new Vector3(n.p.x, bottom, n.p.y)));
            }
            if (grid)
            {
                foreach (var f in faces)
                {
                    PlanarFill.Add(mb, f.ConvertAll(p => new Vector3(p.x, top, p.y)), Vector3.up, UvFrame.Planar(Vector3.up), topSubmesh);
                    PlanarFill.Add(mb, f.ConvertAll(p => new Vector3(p.x, bottom, p.y)), Vector3.down, UvFrame.Planar(Vector3.down), bottomSubmesh);
                }
                return;
            }
            var topLoop = loop.ConvertAll(n => new Vector3(n.p.x, top, n.p.y));
            var bottomLoop = loop.ConvertAll(n => new Vector3(n.p.x, bottom, n.p.y));
            PlanarFill.Add(mb, topLoop, Vector3.up, UvFrame.Planar(Vector3.up), topSubmesh, holeTop);
            PlanarFill.Add(mb, bottomLoop, Vector3.down, UvFrame.Planar(Vector3.down), bottomSubmesh, holeBottom);
        }

        /// <summary>The faces meet edge to edge, each other and the outlines: no corner of one lies along the side of another.</summary>
        static bool Sealed(IEnumerable<List<Vector2>> faces, List<Node2> outline, List<List<Node2>> holes)
        {
            var edges = new Dictionary<(Vector2Int, Vector2Int), int>();
            void Add(List<Vector2> loop, bool ccw)
            {
                float area = 0f;
                for (int i = 0; i < loop.Count; i++) area += Polyline.Cross(loop[i], loop[(i + 1) % loop.Count]);
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector2Int a = Vector2Int.RoundToInt(loop[i] * 10000f), b = Vector2Int.RoundToInt(loop[(i + 1) % loop.Count] * 10000f);
                    if (area > 0f != ccw) (a, b) = (b, a);
                    if (a == b) continue;
                    edges.TryGetValue((a, b), out int n);
                    edges[(a, b)] = n + 1;
                }
            }
            foreach (var f in faces) Add(f, true);
            Add(outline.ConvertAll(n => n.p), false);
            foreach (var h in holes) Add(h.ConvertAll(n => n.p), true);
            foreach (var e in edges)
                if (!edges.TryGetValue((e.Key.Item2, e.Key.Item1), out int back) || back != e.Value) return false;
            return true;
        }

        /// <summary>Every point of <paramref name="a"/> inside <paramref name="b"/> (any = true: at least one).</summary>
        static bool Inside(List<Node2> a, List<Node2> b, bool any = false)
        {
            foreach (var n in a)
            {
                bool inside = PointInPolygon(n.p, b);
                if (any && inside) return true;
                if (!any && !inside) return false;
            }
            return !any;
        }

        internal static bool PointInPolygon(Vector2 p, List<Node2> poly) => PointInPolygon(p, poly.ConvertAll(n => n.p));

        internal static bool PointInPolygon(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>Some edge of a crosses some edge of b.</summary>
        static bool Crosses(List<Node2> a, List<Node2> b)
        {
            for (int i = 0; i < a.Count; i++)
                for (int j = 0; j < b.Count; j++)
                {
                    Vector2 p = a[i].p, p2 = a[(i + 1) % a.Count].p, q = b[j].p, q2 = b[(j + 1) % b.Count].p;
                    float d1 = Polyline.Cross(p2 - p, q - p), d2 = Polyline.Cross(p2 - p, q2 - p);
                    float d3 = Polyline.Cross(q2 - q, p - q), d4 = Polyline.Cross(q2 - q, p2 - q);
                    if ((d1 > 1e-7f && d2 < -1e-7f || d1 < -1e-7f && d2 > 1e-7f) && (d3 > 1e-7f && d4 < -1e-7f || d3 < -1e-7f && d4 > 1e-7f)) return true;
                }
            return false;
        }

        /// <summary>Rotates a loop so it starts at a sharp node (the UV seam then sits on a corner).</summary>
        internal static List<Node2> StartAtHardNode(List<Node2> loop)
        {
            int start = loop.FindIndex(n => n.hard);
            if (start <= 0) return loop;
            var r = new List<Node2>(loop.Count);
            for (int i = 0; i < loop.Count; i++) r.Add(loop[(start + i) % loop.Count]);
            return r;
        }

        /// <summary>Axis-aligned rectangle outline (x, z), counter-clockwise, sharp corners.</summary>
        public static List<Node2> Rectangle(Vector2 size, Vector2 center = default)
        {
            Vector2 h = size * 0.5f;
            return new List<Node2>
            {
                new Node2(center + new Vector2(h.x, -h.y)),
                new Node2(center + new Vector2(h.x, h.y)),
                new Node2(center + new Vector2(-h.x, h.y)),
                new Node2(center + new Vector2(-h.x, -h.y)),
            };
        }
    }
}
