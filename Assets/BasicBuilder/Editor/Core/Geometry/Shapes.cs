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
        public static List<SweepFrame> FromPlan(IReadOnlyList<Node2> nodes, bool closed, float height = 0f)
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
            var frames = Frames.FromPlan(loop, true);
            var profile = new SweepProfile { closed = false };
            profile.Add(Node2.Hard(0f, bottom), sideSubmesh);
            profile.Add(Node2.Hard(0f, top), sideSubmesh);
            var opt = SweepOptions.Default;
            opt.vStart = bottom;
            Sweep.Build(mb, frames, true, profile, opt);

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
