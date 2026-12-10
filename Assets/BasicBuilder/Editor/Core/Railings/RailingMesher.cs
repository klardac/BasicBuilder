using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A node of a railing's base line (where the railing stands), in its local space.</summary>
    internal struct RailNode
    {
        public Vector3 p;
        /// <summary>Sharp corner (a post stands here); smooth nodes are points of a rounded corner.</summary>
        public bool hard;
        /// <summary>Horizontal direction of travel at a smooth node.</summary>
        public Vector3 tangent;
        /// <summary>The segment to the next node climbs a flight: the ground under it steps with the treads.</summary>
        public bool pitch;
        /// <summary>The railing stops here and starts again at the next node (no rail between them).</summary>
        public bool breakAfter;
    }

    /// <summary>Everything that shapes a railing, resolved (path from its corners or its stairs).</summary>
    internal sealed class RailingSpec
    {
        public List<RailNode> path = new List<RailNode>();
        public bool closed;
        public float height = 1f;
        public RailingShape railShape;
        public float railWidth = 0.06f, railHeight = 0.05f;
        public bool bottomRail = true;
        public float bottomRailHeight = 0.1f;
        public float postSize = 0.08f, postSpacing = 1.5f;
        public RailingInfill infill;
        public RailingShape balusterShape;
        public float balusterSize = 0.025f, balusterGap = 0.11f, panelThickness = 0.02f;
        public int barCount = 4;
        public PostCap postCap;
        public bool turned;
        /// <summary>Tread depth of the stairs the railing follows (for the ground under pitched segments).</summary>
        public float going;

        public RailingSpec WithPath(List<RailNode> nodes)
        {
            var c = (RailingSpec)MemberwiseClone();
            c.path = nodes;
            return c;
        }
    }

    /// <summary>
    /// Builds railings: rails swept along the base line (mitred at sharp corners, bent through rounded ones, tilted
    /// with the stairs), posts on every sharp corner and at most <see cref="RailingSpec.postSpacing"/> apart, and the
    /// infill (balusters spaced so no gap is wider than asked, a panel, or bars). Every piece is a closed quad solid
    /// with metric UVs.
    /// </summary>
    internal static class RailingMesher
    {
        public const int RailSlot = 0, PostSlot = 1, InfillSlot = 2, SlotCount = 3;

        public struct Result
        {
            public int posts, balusters, quads, triangles;
            public float length;
        }

        // ------------------------------------------------------------------ paths

        /// <summary>A flat path from plan corners (rounded corners become smooth nodes).</summary>
        public static List<RailNode> FromPlan(IReadOnlyList<PlanPoint> points, bool closed)
        {
            var l = new List<RailNode>();
            foreach (var n in PlanOps.ToNodes(points, closed))
                l.Add(new RailNode { p = new Vector3(n.p.x, 0f, n.p.y), hard = n.hard, tangent = new Vector3(n.tangent.x, 0f, n.tangent.y) });
            return l;
        }

        /// <summary>
        /// The base line along one side of stairs (in the stairs' space): up each flight along its nosings, around
        /// the outer side of turning landings, and up one tread before each flight so the rail keeps the pitch.
        /// </summary>
        public static List<RailNode> FromStairs(StairSpec spec, RailingSide side, float inset)
        {
            var lay = StairMesher.Plan(spec);
            float w = Mathf.Max(0.1f, spec.width), g = Mathf.Max(0.05f, spec.going), r = lay.riser;
            float sigma = side == RailingSide.Right ? 1f : -1f;
            float half = Mathf.Max(0f, w * 0.5f - Mathf.Max(0f, inset));
            var l = new List<RailNode>();
            void Add(Vector3 p, bool pitch = false)
            {
                if (l.Count > 0 && (l[l.Count - 1].p - p).sqrMagnitude < 1e-8f)
                {
                    var last = l[l.Count - 1]; last.pitch |= pitch; l[l.Count - 1] = last;
                    return;
                }
                l.Add(new RailNode { p = p, hard = true, pitch = pitch });
            }

            bool landingBefore = false;
            for (int i = 0; i < lay.modules.Count; i++)
            {
                var pl = lay.modules[i];
                float across = sigma * half;
                if (pl.kind == StairModuleKind.Flight)
                {
                    // one tread before the flight, at the landing's height, when the rail came along the landing
                    if (landingBefore && l.Count > 0)
                    {
                        Vector3 pre = pl.Point(-g, across, pl.y0);
                        if (Vector3.Dot(pre - l[l.Count - 1].p, pl.dir) > 1e-4f) Add(pre);
                    }
                    landingBefore = false;
                    float top1 = pl.y0 + r, topN = pl.y1;
                    Add(pl.Point(0f, across, top1), pl.steps > 1);
                    if (pl.steps > 1) Add(pl.Point((pl.steps - 1) * g, across, topN));
                    if (i == lay.modules.Count - 1) Add(pl.Point(pl.length, across, topN));
                    continue;
                }
                var m = spec.modules[pl.module];
                float y = pl.y0;
                var next = i + 1 < lay.modules.Count ? lay.modules[i + 1] : (StairMesher.Placed?)null;
                if (m.turn == StairTurn.Straight)
                {
                    Add(pl.Point(0f, across, y));
                    if (next == null) Add(pl.Point(pl.length, across, y));
                    landingBefore = true;
                    continue;
                }
                float turnSide = m.turn == StairTurn.Right || m.turn == StairTurn.UTurnRight ? 1f : -1f;
                if (sigma == turnSide)
                {
                    // inner side: the rail cuts the corner; round a U turn it would fold back on itself, so the
                    // flights get a railing each
                    if ((m.turn == StairTurn.UTurnLeft || m.turn == StairTurn.UTurnRight) && l.Count > 0)
                    {
                        var last = l[l.Count - 1]; last.breakAfter = true; l[l.Count - 1] = last;
                    }
                    landingBefore = false;
                    continue;
                }
                // outer side: around the landing's far corners
                Add(pl.Point(0f, across, y));
                Add(pl.Point(pl.length - inset, across, y));
                if (next != null)
                {
                    // where the next flight's side line crosses the landing's far edge
                    var nx = next.Value;
                    Vector3 start = nx.Point(0f, sigma * half, 0f);
                    float acrossNext = Vector3.Dot(start - pl.origin, pl.Right);
                    if (m.turn == StairTurn.UTurnLeft || m.turn == StairTurn.UTurnRight) Add(pl.Point(pl.length - inset, acrossNext, y));
                    landingBefore = true;
                }
                else
                {
                    float far = -sigma * (w * 0.5f - inset);
                    Add(pl.Point(pl.length - inset, far, y));
                }
            }
            return l;
        }

        // ------------------------------------------------------------------ path sampling

        sealed class PathLine
        {
            public readonly List<RailNode> nodes;
            public readonly bool closed;
            public readonly List<float> stations = new List<float>();
            public float going;

            public PathLine(List<RailNode> nodes, bool closed, float going)
            {
                this.nodes = nodes; this.closed = closed; this.going = going;
                stations.Add(0f);
                for (int i = 0; i < Segments; i++) stations.Add(stations[i] + (B(i) - A(i)).magnitude);
            }

            public int Segments => closed ? nodes.Count : nodes.Count - 1;
            public float Length => stations[stations.Count - 1];
            public Vector3 A(int i) => nodes[i].p;
            public Vector3 B(int i) => nodes[(i + 1) % nodes.Count].p;

            public int Segment(float s)
            {
                for (int i = 0; i < Segments; i++) if (s <= stations[i + 1] + 1e-6f) return i;
                return Segments - 1;
            }

            public Vector3 Point(float s)
            {
                int i = Segment(s);
                float len = stations[i + 1] - stations[i];
                return Vector3.Lerp(A(i), B(i), len > 1e-7f ? (s - stations[i]) / len : 0f);
            }

            /// <summary>Horizontal direction of travel at s.</summary>
            public Vector3 Direction(float s)
            {
                int i = Segment(s);
                Vector3 d = B(i) - A(i);
                d.y = 0f;
                return d.sqrMagnitude > 1e-10f ? d.normalized : Vector3.forward;
            }

            /// <summary>Height of what the railing stands on at s (treads step under a pitched segment).</summary>
            public float Ground(float s)
            {
                int i = Segment(s);
                Vector3 p = Point(s);
                if (!nodes[i].pitch || going <= 1e-4f) return p.y;
                Vector3 a = A(i), b = B(i);
                float run = new Vector2(b.x - a.x, b.z - a.z).magnitude, rise = b.y - a.y;
                if (run < 1e-5f) return p.y;
                float h = new Vector2(p.x - a.x, p.z - a.z).magnitude;
                float stepRise = rise / run * going;
                return a.y + Mathf.Floor(h / going + 1e-3f) * stepRise;
            }
        }

        /// <summary>Sweep frames for a 3D base line, lifted by <paramref name="lift"/>: profiles stay square to the line and upright.
        /// <paramref name="vertical"/>: the sections stand plumb instead (a panel stays upright on a flight, its ends
        /// as plumb as the posts, and a flight's panel meets a landing's in one vertical cut).</summary>
        static List<SweepFrame> Frames3D(List<RailNode> nodes, bool closed, float lift, bool vertical = false)
        {
            int n = nodes.Count;
            var frames = new List<SweepFrame>(n);
            Vector3 Right(Vector3 d)
            {
                Vector3 r = Vector3.Cross(Vector3.up, d);
                return r.sqrMagnitude > 1e-10f ? r.normalized : Vector3.right;
            }
            Vector3 Up(Vector3 d) => Vector3.Cross(d, Right(d)).normalized;
            for (int i = 0; i < n; i++)
            {
                bool hasPrev = closed || i > 0, hasNext = closed || i < n - 1;
                Vector3 dIn = hasPrev ? (nodes[i].p - nodes[(i - 1 + n) % n].p).normalized : Vector3.zero;
                Vector3 dOut = hasNext ? (nodes[(i + 1) % n].p - nodes[i].p).normalized : Vector3.zero;
                var f = new SweepFrame { origin = nodes[i].p + Vector3.up * lift, scale = 1f };
                if (!hasPrev || !hasNext)
                {
                    Vector3 d = hasNext ? dOut : dIn;
                    f.right = Right(d); f.up = Up(d); f.tangent = d; f.hard = true;
                }
                else if (!nodes[i].hard && nodes[i].tangent.sqrMagnitude > 1e-8f)
                {
                    Vector3 d = nodes[i].tangent.normalized;
                    f.right = Right(d); f.up = Up(d); f.tangent = d; f.hard = false;
                }
                else
                {
                    Vector3 rin = Right(dIn), rout = Right(dOut);
                    Vector3 m = rin + rout;
                    m = m.sqrMagnitude < 1e-8f ? rin : m.normalized;
                    f.right = m;
                    f.scale = 1f / Mathf.Max(0.2f, Vector3.Dot(m, rin));
                    Vector3 uin = Up(dIn), uout = Up(dOut);
                    Vector3 um = uin + uout;
                    um = um.sqrMagnitude < 1e-8f ? uin : um.normalized;
                    f.up = um / Mathf.Max(0.2f, Vector3.Dot(um, uin)); // mitred in the vertical bend too
                    f.tangent = (dIn + dOut).sqrMagnitude > 1e-8f ? (dIn + dOut).normalized : dOut;
                    f.hard = nodes[i].hard;
                }
                if (vertical) f.up = Vector3.up;
                frames.Add(f);
            }
            return frames;
        }

        // ------------------------------------------------------------------ mesh

        public static Result Build(MeshBuilder mb, RailingSpec s)
        {
            mb.EnsureSubmeshes(SlotCount);
            var res = new Result();
            var path = new List<RailNode>(s.path);
            bool closed = s.closed && path.Count >= 3;
            if (path.Count < 2) return res;
            int brk = closed ? -1 : path.FindIndex(n => n.breakAfter);
            if (brk >= 0 && brk < path.Count - 1)
            {
                var a = Build(mb, s.WithPath(path.GetRange(0, brk + 1)));
                var b = Build(mb, s.WithPath(path.GetRange(brk + 1, path.Count - brk - 1)));
                return new Result
                {
                    posts = a.posts + b.posts, balusters = a.balusters + b.balusters,
                    quads = a.quads + b.quads, triangles = a.triangles + b.triangles, length = a.length + b.length,
                };
            }
            int q0 = mb.QuadCount, t0 = mb.TriangleCount;
            var line = new PathLine(path, closed, s.going);
            res.length = line.Length;

            float H = Mathf.Max(0.3f, s.height);
            bool round = s.railShape == RailingShape.Round;
            float rw = Mathf.Max(0.01f, s.railWidth), rh = round ? rw : Mathf.Max(0.01f, s.railHeight);
            float bh = Mathf.Clamp(s.bottomRailHeight, rh, H - 2f * rh);

            // rails
            Rail(mb, path, closed, H - rh * 0.5f, rw, rh, round, RailSlot);
            if (s.bottomRail) Rail(mb, path, closed, bh - rh * 0.5f, rw * 0.8f, rh, false, RailSlot);

            // posts: on sharp corners, then filling long runs
            var posts = PostStations(line, closed, Mathf.Max(0.3f, s.postSpacing));
            float ps = Mathf.Max(0.01f, s.postSize);
            foreach (float st in posts)
            {
                Vector3 p = line.Point(st);
                float end = s.postCap == PostCap.None ? p.y + H - rh * 0.5f : p.y + H + 0.04f;
                Upright(mb, p, line.Direction(st), ps, s.railShape, line.Ground(st), end, PostSlot);
                if (s.postCap != PostCap.None) Cap(mb, p, line.Direction(st), ps, s.railShape, s.postCap, end);
            }
            res.posts = posts.Count;

            // infill
            float infillBottom = s.bottomRail ? bh - 0.005f : 0f;
            float infillTop = H - rh * 0.5f;
            switch (s.infill)
            {
                case RailingInfill.Balusters:
                {
                    float bs = Mathf.Max(0.005f, s.balusterSize), gap = Mathf.Max(0.03f, s.balusterGap);
                    var spans = new List<float>(posts);
                    if (closed) spans.Add(posts.Count > 0 ? posts[0] + line.Length : line.Length);
                    for (int i = 0; i + 1 < spans.Count; i++)
                    {
                        float a = spans[i] + ps * 0.5f, b = spans[i + 1] - ps * 0.5f;
                        float clear = b - a;
                        int count = Mathf.Max(0, Mathf.CeilToInt((clear - gap) / (bs + gap) - 1e-4f));
                        // equal gaps: n balusters leave n + 1 gaps
                        float gapEq = (clear - count * bs) / (count + 1);
                        for (int k = 1; k <= count; k++)
                        {
                            float st = a + gapEq * k + bs * (k - 0.5f);
                            if (closed) st %= line.Length;
                            Vector3 p = line.Point(st);
                            float bottom = s.bottomRail ? p.y + infillBottom : line.Ground(st);
                            if (s.turned) Turned(mb, p, bs, bottom, p.y + infillTop);
                            else Upright(mb, p, line.Direction(st), bs, s.balusterShape, bottom, p.y + infillTop, InfillSlot);
                            res.balusters++;
                        }
                    }
                    break;
                }
                case RailingInfill.Panel:
                {
                    float t = Mathf.Max(0.005f, s.panelThickness);
                    float lo = s.bottomRail ? infillBottom : 0.05f;
                    Rail(mb, path, closed, (lo + infillTop) * 0.5f, t, infillTop - lo, false, InfillSlot, true);
                    break;
                }
                case RailingInfill.Bars:
                {
                    int count = Mathf.Max(1, s.barCount);
                    float lo = s.bottomRail ? bh : 0.05f;
                    float bs = Mathf.Max(0.005f, s.balusterSize);
                    for (int k = 1; k <= count; k++)
                    {
                        float y = Mathf.Lerp(lo, H - rh, (float)k / (count + 1));
                        Rail(mb, path, closed, y, bs, bs, s.balusterShape == RailingShape.Round, InfillSlot, true);
                    }
                    break;
                }
            }
            res.quads = mb.QuadCount - q0;
            res.triangles = mb.TriangleCount - t0;
            return res;
        }

        /// <summary>Stations of the posts along the line.</summary>
        static List<float> PostStations(PathLine line, bool closed, float spacing)
        {
            var corners = new List<float>();
            for (int i = 0; i < line.nodes.Count; i++)
            {
                bool end = !closed && (i == 0 || i == line.nodes.Count - 1);
                if (end || line.nodes[i].hard) corners.Add(line.stations[i]);
            }
            if (corners.Count == 0) corners.Add(0f);
            var posts = new List<float>();
            int spans = closed ? corners.Count : corners.Count - 1;
            for (int i = 0; i < corners.Count; i++)
            {
                posts.Add(corners[i]);
                if (i >= spans) continue;
                float a = corners[i], b = i + 1 < corners.Count ? corners[i + 1] : corners[0] + line.Length;
                int parts = Mathf.CeilToInt((b - a) / spacing - 1e-4f);
                for (int k = 1; k < parts; k++)
                {
                    float st = a + (b - a) * k / parts;
                    posts.Add(closed ? st % line.Length : st);
                }
            }
            if (closed) posts.Sort();
            return posts;
        }

        /// <summary>A rail: a section of width x height, centred <paramref name="centre"/> above the line.</summary>
        static void Rail(MeshBuilder mb, List<RailNode> path, bool closed, float centre, float width, float height, bool round, int slot,
            bool vertical = false)
        {
            var frames = Frames3D(path, closed, centre, vertical);
            SweepProfile profile;
            if (round)
            {
                profile = new SweepProfile { closed = true };
                const int seg = 12;
                float r = width * 0.5f;
                for (int i = 0; i < seg; i++)
                {
                    // from the bottom, counter-clockwise: the seam runs underneath
                    float a = -Mathf.PI * 0.5f + 2f * Mathf.PI * i / seg;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    profile.Add(new Node2(dir * r, new Vector2(-dir.y, dir.x), false), slot);
                }
            }
            else profile = SweepProfile.Rectangle(width, -height * 0.5f, height * 0.5f, slot);
            var opt = SweepOptions.Default;
            opt.capStart = opt.capEnd = !closed;
            opt.capHingeEdge = 0;
            Sweep.Build(mb, frames, closed, profile, opt);
        }

        /// <summary>A vertical post or baluster, square ones turned to the line.</summary>
        /// <summary>A post's cap: a plate, and a pyramid or a ball on it.</summary>
        static void Cap(MeshBuilder mb, Vector3 p, Vector3 dir, float size, RailingShape shape, PostCap cap, float y)
        {
            const float plate = 0.02f;
            Upright(mb, p, dir, size * 1.3f, shape, y, y + plate, PostSlot);
            y += plate;
            int from = mb.VertexCount;
            var profile = new List<Node2>();
            float r = size * 0.5f;
            if (cap == PostCap.Pyramid)
            {
                // four-sided for a square post: its corners are 45 degrees off the lathe's first one
                float k = shape == RailingShape.Square ? Mathf.Sqrt(2f) : 1f;
                profile.Add(Node2.Hard(r * 1.15f * k, 0f));
                profile.Add(Node2.Hard(0.001f, size * 0.7f));
                Shapes.Lathe(mb, profile, shape == RailingShape.Square ? 4 : 12, PostSlot);
                var d = new Vector3(dir.x, 0f, dir.z);
                mb.Move(from, Vector3.zero, Quaternion.LookRotation(d.sqrMagnitude > 1e-8f ? d : Vector3.forward) * Quaternion.Euler(0f, 45f, 0f), new Vector3(p.x, y, p.z));
            }
            else if (cap == PostCap.Ball)
            {
                r *= 1.1f;
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.Lerp(-60f, 88f, i / 8f) * Mathf.Deg2Rad;
                    profile.Add(new Node2(new Vector2(r * Mathf.Cos(a), r * (Mathf.Sin(a) + 0.866f)), new Vector2(-Mathf.Sin(a), Mathf.Cos(a)), i == 0 || i == 8));
                }
                Shapes.Lathe(mb, profile, 12, PostSlot);
                mb.Move(from, Vector3.zero, Quaternion.identity, new Vector3(p.x, y, p.z));
            }
        }

        // a turned baluster: how high (0 to 1) and how thick (1: as wide as it is)
        static readonly Vector2[] TurnedProfile =
        {
            new Vector2(0f, 1f), new Vector2(0.07f, 1f), new Vector2(0.09f, 0.6f), new Vector2(0.12f, 0.95f), new Vector2(0.15f, 0.6f), new Vector2(0.28f, 1.15f),
            new Vector2(0.42f, 0.95f), new Vector2(0.75f, 0.55f), new Vector2(0.84f, 0.55f), new Vector2(0.87f, 0.95f), new Vector2(0.9f, 0.6f), new Vector2(0.92f, 1f), new Vector2(1f, 1f),
        };

        static void Turned(MeshBuilder mb, Vector3 p, float size, float bottom, float top)
        {
            if (top - bottom < 0.05f) return;
            int from = mb.VertexCount;
            var profile = new List<Node2>();
            foreach (var v in TurnedProfile) profile.Add(Node2.Hard(v.y * size * 0.5f, v.x * (top - bottom)));
            Shapes.Lathe(mb, profile, 8, InfillSlot);
            mb.Move(from, Vector3.zero, Quaternion.identity, new Vector3(p.x, bottom, p.z));
        }

        static void Upright(MeshBuilder mb, Vector3 p, Vector3 dir, float size, RailingShape shape, float bottom, float top, int slot)
        {
            if (top - bottom < 1e-3f) return;
            var outline = new List<Node2>();
            float h = size * 0.5f;
            if (shape == RailingShape.Round)
            {
                const int seg = 8;
                for (int i = 0; i < seg; i++)
                {
                    float a = 2f * Mathf.PI * i / seg;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    outline.Add(new Node2(new Vector2(p.x, p.z) + d * h, new Vector2(-d.y, d.x), false));
                }
            }
            else
            {
                var f = new Vector2(dir.x, dir.z).normalized;
                var r = new Vector2(f.y, -f.x);
                var c = new Vector2(p.x, p.z);
                outline.Add(new Node2(c + (f + r) * h));
                outline.Add(new Node2(c + (f - r) * h));
                outline.Add(new Node2(c + (-f - r) * h));
                outline.Add(new Node2(c + (-f + r) * h));
            }
            Shapes.Prism(mb, outline, bottom, top, slot, slot, slot);
        }
    }
}
