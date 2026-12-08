using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Everything that shapes a column, resolved (height from the level, materials aside).</summary>
    internal sealed class ColumnSpec
    {
        public ColumnSection section;
        public float width = 0.4f, depth = 0.4f, cornerRadius;
        public int cornerSegments = 4, sides = 24;
        public float height = 2.8f, taper, entasis;
        public int shaftSegments = 1;
        public List<ColumnRing> rings = new List<ColumnRing>();
        public bool capBottom = true;
    }

    /// <summary>
    /// Builds a column: its cross-section (a rectangle with optional rounded corners, a circle or a polygon) swept
    /// up a profile made of rings. Every ring is an exact offset of the section, so mouldings keep their depth
    /// on any section; rings anchored to the bottom (base) and top (capital) keep their heights while the shaft
    /// between them stretches (9-slice). The surface is one grid of quads: U runs around (each ring its own
    /// length, the seam on a corner or at the back), V up the profile, so a texture flows over the mouldings.
    /// </summary>
    internal static class ColumnMesher
    {
        public const int ShaftSlot = 0, TrimSlot = 1, CapSlot = 2, SlotCount = 3;

        /// <summary>A control point of the profile: x = offset from the shaft's surface, y = height.</summary>
        public struct ProfilePoint
        {
            public Vector2 p;
            /// <summary>Index in <see cref="ColumnSpec.rings"/>; -1 for the implicit ends and shaft bands.</summary>
            public int ring;
            public float radius;
            public int segments;
        }

        public sealed class Profile
        {
            public readonly List<ProfilePoint> control = new List<ProfilePoint>();
            /// <summary>The profile with its rounded rings (what is swept).</summary>
            public List<Node2> nodes = new List<Node2>();
            public float height, shaftBottom, shaftTop;
            /// <summary>Base and capital are squeezed by this factor when they do not fit in the height.</summary>
            public float squeeze = 1f;
            public float minOffset;
        }

        public struct Result
        {
            public Profile profile;
            public List<Node2> section;
            public int quads, triangles;
        }

        // ------------------------------------------------------------------ section

        /// <summary>The section, counter-clockwise seen from above (x, z), its UV seam first.</summary>
        public static List<Node2> Section(ColumnSpec s)
        {
            switch (s.section)
            {
                case ColumnSection.Round:
                {
                    int n = Mathf.Max(3, s.sides);
                    float r = Mathf.Max(0.01f, s.width * 0.5f);
                    var l = new List<Node2>(n);
                    for (int i = 0; i < n; i++)
                    {
                        // from the back (+Z), counter-clockwise: the seam faces away from the default view
                        float a = Mathf.PI * 0.5f + 2f * Mathf.PI * i / n;
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        l.Add(new Node2(dir * r, new Vector2(-dir.y, dir.x), false));
                    }
                    return l;
                }
                case ColumnSection.Polygon:
                {
                    int n = Mathf.Max(3, s.sides);
                    float apothem = Mathf.Max(0.01f, s.width * 0.5f);
                    float r = apothem / Mathf.Cos(Mathf.PI / n);
                    var l = new List<Node2>(n);
                    for (int i = 0; i < n; i++)
                    {
                        // a flat side faces +X
                        float a = Mathf.PI * (2 * i + 1) / n;
                        l.Add(new Node2(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, true));
                    }
                    return l;
                }
                default:
                {
                    var rect = Shapes.Rectangle(new Vector2(Mathf.Max(0.01f, s.width), Mathf.Max(0.01f, s.depth)));
                    float cr = Mathf.Clamp(s.cornerRadius, 0f, Mathf.Min(s.width, s.depth) * 0.5f);
                    if (cr <= 1e-5f) return rect;
                    int seg = Mathf.Max(1, s.cornerSegments);
                    var rounded = Polyline.RoundCorners(rect, true, new[] { cr, cr, cr, cr }, new[] { seg, seg, seg, seg });
                    return Shapes.StartAtHardNode(rounded);
                }
            }
        }

        /// <summary>Distance from the axis to the shaft's surface along +X (where the ring handles sit).</summary>
        public static float HalfWidth(ColumnSpec s) => Mathf.Max(0.01f, s.width * 0.5f);

        /// <summary>The deepest a ring may cut into the shaft before the section folds over.</summary>
        public static float MinOffset(ColumnSpec s)
        {
            float half = s.section == ColumnSection.Rectangle ? Mathf.Min(s.width, s.depth) * 0.5f : s.width * 0.5f;
            float min = -0.9f * Mathf.Max(0.01f, half);
            if (s.section == ColumnSection.Rectangle && s.cornerRadius > 1e-5f) min = Mathf.Max(min, -0.95f * Mathf.Min(s.cornerRadius, half));
            return min;
        }

        // ------------------------------------------------------------------ profile

        /// <summary>Resolves the rings to heights (9-slice), adds the shaft and rounds the rings.</summary>
        public static Profile BuildProfile(ColumnSpec s)
        {
            var pr = new Profile { height = Mathf.Max(0.05f, s.height), minOffset = MinOffset(s) };
            float H = pr.height;
            float bottomMax = 0f, topMax = 0f;
            foreach (var r in s.rings)
            {
                if (r.anchor == RingAnchor.Bottom) bottomMax = Mathf.Max(bottomMax, r.height);
                else topMax = Mathf.Max(topMax, r.height);
            }
            // base and capital that do not fit are squeezed, leaving a sliver of shaft
            float room = H * 0.98f;
            if (bottomMax + topMax > room) pr.squeeze = room / (bottomMax + topMax);

            var items = new List<(float y, int order, int ring)>();
            for (int i = 0; i < s.rings.Count; i++)
            {
                var r = s.rings[i];
                float h = Mathf.Max(0f, r.height) * pr.squeeze;
                float y = r.anchor == RingAnchor.Bottom ? h : H - h;
                items.Add((y, r.anchor == RingAnchor.Bottom ? 0 : 1, i));
            }
            // by height; at the same height the base comes first, then the list's order
            items.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.order != b.order ? a.order.CompareTo(b.order) : a.ring.CompareTo(b.ring));

            float Offset(int ring)
            {
                var r = s.rings[ring];
                float x = r.offset - (r.anchor == RingAnchor.Top ? s.taper : 0f);
                return Mathf.Max(pr.minOffset, x);
            }
            ProfilePoint Ring(int ring, float y)
            {
                var r = s.rings[ring];
                return new ProfilePoint { p = new Vector2(Offset(ring), y), ring = ring, radius = Mathf.Max(0f, r.radius), segments = Mathf.Max(1, r.segments) };
            }
            ProfilePoint Plain(float x, float y) => new ProfilePoint { p = new Vector2(Mathf.Max(pr.minOffset, x), y), ring = -1, segments = 1 };

            var bottom = items.FindAll(it => it.order == 0);
            var top = items.FindAll(it => it.order == 1);
            const float eps = 1e-5f;

            // base: down to the floor with the lowest ring's offset
            if (bottom.Count > 0)
            {
                if (bottom[0].y > eps) pr.control.Add(Plain(Offset(bottom[0].ring), 0f));
                foreach (var it in bottom) pr.control.Add(Ring(it.ring, it.y));
            }
            else pr.control.Add(Plain(0f, 0f));
            var shaftStart = pr.control[pr.control.Count - 1];

            // capital: up to the top with the highest ring's offset
            var capital = new List<ProfilePoint>();
            if (top.Count > 0)
            {
                foreach (var it in top) capital.Add(Ring(it.ring, it.y));
                if (top[top.Count - 1].y < H - eps) capital.Add(Plain(Offset(top[top.Count - 1].ring), H));
            }
            else capital.Add(Plain(-s.taper, H));
            var shaftEnd = capital[0];

            // shaft bands (entasis swells the middle)
            pr.shaftBottom = shaftStart.p.y;
            pr.shaftTop = shaftEnd.p.y;
            int bands = Mathf.Max(1, s.shaftSegments);
            for (int k = 1; k < bands; k++)
            {
                float t = (float)k / bands;
                float y = Mathf.Lerp(pr.shaftBottom, pr.shaftTop, t);
                float x = Mathf.Lerp(shaftStart.p.x, shaftEnd.p.x, t) + s.entasis * Mathf.Sin(Mathf.PI * t);
                var band = Plain(x, y);
                band.segments = 0; // marks a smooth band
                pr.control.Add(band);
            }
            pr.control.AddRange(capital);

            // round the rings
            var pts = new List<Node2>();
            var radii = new List<float>();
            var segs = new List<int>();
            foreach (var c in pr.control)
            {
                if (pts.Count > 0 && (pts[pts.Count - 1].p - c.p).sqrMagnitude < 1e-12f) continue;
                pts.Add(new Node2(c.p, c.segments != 0));
                radii.Add(c.radius);
                segs.Add(Mathf.Max(1, c.segments));
            }
            if (pts.Count < 2) pts.Add(new Node2(new Vector2(0f, H)));
            pr.nodes = MergeClose(Polyline.RoundCorners(pts, false, radii, segs), 1e-3f);
            // the ends are corners of the column (top and bottom edges)
            var first = pr.nodes[0]; first.hard = true; first.tangent = Vector2.zero; pr.nodes[0] = first;
            var last = pr.nodes[pr.nodes.Count - 1]; last.hard = true; last.tangent = Vector2.zero; pr.nodes[pr.nodes.Count - 1] = last;
            return pr;
        }

        /// <summary>
        /// Merges nodes closer than <paramref name="tolerance"/> (a rounding that ends a hair short of a ring would
        /// leave a sliver band); the sharp node of a pair keeps its place.
        /// </summary>
        static List<Node2> MergeClose(List<Node2> nodes, float tolerance)
        {
            var r = new List<Node2>(nodes.Count);
            float t2 = tolerance * tolerance;
            foreach (var n in nodes)
            {
                if (r.Count > 0 && (r[r.Count - 1].p - n.p).sqrMagnitude < t2)
                {
                    var prev = r[r.Count - 1];
                    if (!prev.hard && n.hard) r[r.Count - 1] = n;
                    continue;
                }
                r.Add(n);
            }
            return r;
        }

        // ------------------------------------------------------------------ mesh

        public static Result Build(MeshBuilder mb, ColumnSpec s)
        {
            mb.EnsureSubmeshes(SlotCount);
            var res = new Result { profile = BuildProfile(s), section = Section(s) };
            var pr = res.profile;
            int q0 = mb.QuadCount, t0 = mb.TriangleCount;

            var frames = Frames.FromPlan(res.section, true);
            var profile = new SweepProfile { closed = false };
            const float eps = 1e-4f;
            for (int k = 0; k < pr.nodes.Count; k++)
            {
                int slot = TrimSlot;
                if (k + 1 < pr.nodes.Count)
                {
                    Vector2 a = pr.nodes[k].p, b = pr.nodes[k + 1].p;
                    bool inShaft = Mathf.Min(a.y, b.y) >= pr.shaftBottom - eps && Mathf.Max(a.y, b.y) <= pr.shaftTop + eps;
                    if (inShaft && Mathf.Abs(b.y - a.y) > eps) slot = ShaftSlot;
                }
                profile.Add(pr.nodes[k], slot);
            }
            var opt = SweepOptions.Default;
            var sweep = Sweep.Build(mb, frames, true, profile, opt);

            void Cap(int k, Vector3 normal)
            {
                var ring = new List<Vector3>(frames.Count);
                for (int i = 0; i < frames.Count; i++) ring.Add(sweep.positions[i, k]);
                PlanarFill.Add(mb, ring, normal, UvFrame.Planar(normal), CapSlot);
            }
            if (s.capBottom) Cap(0, Vector3.down);
            Cap(pr.nodes.Count - 1, Vector3.up);

            res.quads = mb.QuadCount - q0;
            res.triangles = mb.TriangleCount - t0;
            return res;
        }

        /// <summary>A ring's outline: the section offset by <paramref name="offset"/> at height y (for handles).</summary>
        public static List<Vector3> RingOutline(List<Node2> section, float offset, float y)
        {
            var frames = Frames.FromPlan(section, true);
            var l = new List<Vector3>(frames.Count + 1);
            foreach (var f in frames) l.Add(f.Point(new Vector2(offset, 0f)) + Vector3.up * y);
            if (l.Count > 0) l.Add(l[0]);
            return l;
        }
    }
}
