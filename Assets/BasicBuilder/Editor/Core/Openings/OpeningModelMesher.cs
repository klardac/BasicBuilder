using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    internal sealed class OpeningModelSpec
    {
        public OpeningShape shape;
        public bool door;
        public float x0, x1, y0, y1, rise;
        public int quarterSegments = 4;
        public OpeningModelStyle style;
        public float frameWidth = 0.06f, frameDepth = 0.07f, z, barWidth = 0.035f, glass = 0.008f, leaf = 0.045f;
        public int columns = 2, rows = 1;
        /// <summary>Doors: leave the leaf out of the mesh (it is built on its own, see <see cref="OpeningModelMesher.Leaves"/>).</summary>
        public bool separateLeaves;
    }

    /// <summary>
    /// Builds a window or door model in the opening's local space (x along the wall, y up, z out of the wall): a
    /// frame swept around the hole just inside its edge, glazing bars, glass and door leaves as closed quad solids.
    /// </summary>
    internal static class OpeningModelMesher
    {
        public const int FrameSlot = 0, GlassSlot = 1, LeafSlot = 2, SlotCount = 3;

        public static void Build(MeshBuilder mb, OpeningModelSpec s)
        {
            mb.EnsureSubmeshes(SlotCount);
            float fw = FrameWidth(s);
            float fd = Mathf.Max(0.01f, s.frameDepth);
            bool openBottom = s.door;
            // the frame's centre line, half its width inside the hole
            var line = Outline(s, fw * 0.5f, openBottom);
            Frame(mb, line, !openBottom, fw, fd, s.z, s);
            // the inner opening, inside the frame
            var poly = Inner(s, fw);
            if (s.style == OpeningModelStyle.Door)
            {
                if (!s.separateLeaves) ExtrudeZ(mb, poly, s.z - s.leaf * 0.5f, s.z + s.leaf * 0.5f, LeafSlot);
                return;
            }
            ExtrudeZ(mb, poly, s.z - s.glass * 0.5f, s.z + s.glass * 0.5f, GlassSlot);
            // glazing bars on rectangular openings (arched ones get the vertical bars below the spring line)
            float ix0 = s.x0 + fw, ix1 = s.x1 - fw, iy0 = openBottom ? s.y0 : s.y0 + fw, iy1 = s.y1 - fw;
            if (s.shape == OpeningShape.Circle) return;
            float top = s.shape == OpeningShape.Arch ? s.y1 - Rise(s) : iy1;
            float bw = Mathf.Max(0.005f, s.barWidth), bd = fd * 0.7f;
            for (int c = 1; c < Mathf.Max(1, s.columns); c++)
            {
                float x = Mathf.Lerp(ix0, ix1, (float)c / s.columns);
                Box(mb, x - bw * 0.5f, x + bw * 0.5f, iy0, top, s.z - bd * 0.5f, s.z + bd * 0.5f, FrameSlot);
            }
            for (int r = 1; r < Mathf.Max(1, s.rows); r++)
            {
                float y = Mathf.Lerp(iy0, top, (float)r / s.rows);
                Box(mb, ix0, ix1, y - bw * 0.5f, y + bw * 0.5f, s.z - bd * 0.5f, s.z + bd * 0.5f, FrameSlot);
            }
        }

        static float FrameWidth(OpeningModelSpec s) => Mathf.Clamp(s.frameWidth, 0.01f, Mathf.Min(s.x1 - s.x0, s.y1 - s.y0) * 0.3f);

        /// <summary>The opening inside the frame (a door's reaches down to just above the floor).</summary>
        static List<Vector2> Inner(OpeningModelSpec s, float fw)
        {
            var inner = Outline(s, fw, false);
            if (s.door) for (int i = 0; i < inner.Count; i++) { var n = inner[i]; if (n.p.y < s.y0 + fw + 1e-4f) n.p.y = s.y0 + 0.01f; inner[i] = n; }
            return inner.ConvertAll(n => n.p);
        }

        /// <summary>
        /// A door's leaves when they are parts of their own: each one's outline (in the opening's x, y) and the x of
        /// its hinge; hingeLeft: the leaf reaches to the right of its hinge. Two leaves leave a 3 mm gap between them.
        /// </summary>
        public static List<(List<Vector2> outline, float hinge, bool hingeLeft)> Leaves(OpeningModelSpec s, DoorLeaves kind)
        {
            var poly = Inner(s, FrameWidth(s));
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var p in poly) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); }
            var l = new List<(List<Vector2>, float, bool)>();
            if (kind == DoorLeaves.Double)
            {
                float cx = (minX + maxX) * 0.5f, gap = 0.0015f;
                l.Add((Clip(poly, cx - gap, true), minX, true));
                l.Add((Clip(poly, cx + gap, false), maxX, false));
            }
            else if (kind == DoorLeaves.HingeRight) l.Add((poly, maxX, false));
            else l.Add((poly, minX, true));
            return l;
        }

        /// <summary>The leaf's solid, from z0 to z1 (one submesh).</summary>
        public static void Leaf(MeshBuilder mb, List<Vector2> outline, float z0, float z1)
        {
            mb.EnsureSubmeshes(1);
            ExtrudeZ(mb, outline, z0, z1, 0);
        }

        /// <summary>The part of a convex outline left (keepLeft) or right of x.</summary>
        static List<Vector2> Clip(List<Vector2> poly, float x, bool keepLeft)
        {
            var r = new List<Vector2>();
            bool In(Vector2 p) => keepLeft ? p.x <= x : p.x >= x;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                bool ia = In(a), ib = In(b);
                if (ia) r.Add(a);
                if (ia != ib) r.Add(Vector2.Lerp(a, b, (x - a.x) / (b.x - a.x)));
            }
            return r;
        }

        static float Rise(OpeningModelSpec s)
        {
            float rx = (s.x1 - s.x0) * 0.5f;
            return Mathf.Min(s.rise > 0f ? s.rise : rx, s.y1 - s.y0);
        }

        /// <summary>The hole's outline moved <paramref name="inset"/> inwards, counter-clockwise (x right, y up).</summary>
        static List<Node2> Outline(OpeningModelSpec s, float inset, bool openBottom)
        {
            var l = new List<Node2>();
            int q = Mathf.Clamp(s.quarterSegments, 1, 16);
            float cx = (s.x0 + s.x1) * 0.5f, rx = (s.x1 - s.x0) * 0.5f - inset;
            var shape = s.door && s.shape == OpeningShape.Circle ? OpeningShape.Arch : s.shape;
            if (shape == OpeningShape.Circle)
            {
                float cy = (s.y0 + s.y1) * 0.5f, ry = (s.y1 - s.y0) * 0.5f - inset;
                for (int k = 0; k < 4 * q; k++)
                {
                    float a = -Mathf.PI * 0.5f + 2f * Mathf.PI * k / (4 * q);
                    l.Add(new Node2(new Vector2(cx + rx * Mathf.Cos(a), cy + ry * Mathf.Sin(a)), new Vector2(-rx * Mathf.Sin(a), ry * Mathf.Cos(a)).normalized, false));
                }
                return l;
            }
            float x0 = s.x0 + inset, x1 = s.x1 - inset, y0 = openBottom ? s.y0 : s.y0 + inset;
            float rise = shape == OpeningShape.Arch ? Rise(s) : 0f;
            float spring = s.y1 - rise;
            l.Add(Node2.Hard(x0, y0));
            l.Add(Node2.Hard(x1, y0));
            if (rise > 0.01f)
            {
                float ry = rise - inset;
                l.Add(new Node2(new Vector2(x1, spring), Vector2.up, false));
                for (int k = 1; k < 2 * q; k++)
                {
                    float a = Mathf.PI * k / (2 * q);
                    l.Add(new Node2(new Vector2(cx + rx * Mathf.Cos(a), spring + ry * Mathf.Sin(a)), new Vector2(-rx * Mathf.Sin(a), ry * Mathf.Cos(a)).normalized, false));
                }
                l.Add(new Node2(new Vector2(x0, spring), Vector2.down, false));
            }
            else
            {
                l.Add(Node2.Hard(x1, s.y1 - inset));
                l.Add(Node2.Hard(x0, s.y1 - inset));
            }
            if (openBottom)
            {
                // start at the bottom right and end at the bottom left: a door's frame has no sill
                l.RemoveAt(0);
                l.Add(Node2.Hard(x0, y0));
            }
            return l;
        }

        /// <summary>A frame of width w (in the wall's plane) and depth d (through it), swept along the line.</summary>
        static void Frame(MeshBuilder mb, List<Node2> line, bool closed, float w, float d, float z, OpeningModelSpec s)
        {
            int n = line.Count;
            if (n < 2) return;
            Vector3 P(int i) => new Vector3(line[i].p.x, line[i].p.y, z);
            Vector3 centre = new Vector3((s.x0 + s.x1) * 0.5f, (s.y0 + s.y1) * 0.5f, z);
            var frames = new List<SweepFrame>(n);
            for (int i = 0; i < n; i++)
            {
                bool hasPrev = closed || i > 0, hasNext = closed || i < n - 1;
                Vector3 dIn = hasPrev ? (P(i) - P((i - 1 + n) % n)).normalized : Vector3.zero;
                Vector3 dOut = hasNext ? (P((i + 1) % n) - P(i)).normalized : Vector3.zero;
                Vector3 In(Vector3 dir)
                {
                    Vector3 r = Vector3.Cross(Vector3.forward, dir).normalized;
                    return Vector3.Dot(r, centre - P(i)) >= 0f ? r : -r;
                }
                var f = new SweepFrame { origin = P(i), up = Vector3.forward, scale = 1f };
                if (!hasPrev || !hasNext)
                {
                    Vector3 dir = hasNext ? dOut : dIn;
                    f.right = In(dir); f.tangent = dir; f.hard = true;
                }
                else if (!line[i].hard)
                {
                    Vector3 dir = (dIn + dOut).normalized;
                    f.right = In(dir); f.tangent = dir; f.hard = false;
                }
                else
                {
                    Vector3 rin = In(dIn), rout = In(dOut), m = (rin + rout).normalized;
                    f.right = m; f.scale = 1f / Mathf.Max(0.2f, Vector3.Dot(m, rin)); f.tangent = (dIn + dOut).normalized; f.hard = true;
                }
                frames.Add(f);
            }
            if (Vector3.Dot(Vector3.Cross(frames[0].right, frames[0].up), P(1) - P(0)) < 0f)
            {
                frames.Reverse();
                for (int i = 0; i < frames.Count; i++) { var f = frames[i]; f.tangent = -f.tangent; frames[i] = f; }
            }
            var profile = SweepProfile.Rectangle(w, -d * 0.5f, d * 0.5f, FrameSlot);
            var opt = SweepOptions.Default;
            opt.capStart = opt.capEnd = !closed;
            opt.capHingeEdge = 1;
            Sweep.Build(mb, frames, closed, profile, opt);
        }

        /// <summary>A closed prism: a polygon in (x, y) between z0 and z1.</summary>
        internal static void ExtrudeZ(MeshBuilder mb, List<Vector2> poly, float z0, float z1, int slot)
        {
            if (poly.Count < 3 || z1 - z0 < 1e-5f) return;
            var nodes = poly.ConvertAll(p => new Node2(p));
            nodes = Polyline.EnsureCounterClockwise(nodes);
            var front = nodes.ConvertAll(n => new Vector3(n.p.x, n.p.y, z1));
            var back = nodes.ConvertAll(n => new Vector3(n.p.x, n.p.y, z0));
            PlanarFill.Add(mb, front, Vector3.forward, UvFrame.Planar(Vector3.forward), slot);
            PlanarFill.Add(mb, back, Vector3.back, UvFrame.Planar(Vector3.back), slot);
            for (int i = 0; i < nodes.Count; i++)
            {
                Vector3 a = back[i], b = back[(i + 1) % nodes.Count], c = front[(i + 1) % nodes.Count], d = front[i];
                Vector3 nrm = Vector3.Cross(b - a, Vector3.forward).normalized; // outward for a counter-clockwise polygon
                if (nrm.sqrMagnitude < 1e-8f) continue;
                var uv = UvFrame.Planar(nrm, a);
                int ia = mb.AddVertex(a, nrm, uv.Map(a)), ib = mb.AddVertex(b, nrm, uv.Map(b)), ic = mb.AddVertex(c, nrm, uv.Map(c)), id = mb.AddVertex(d, nrm, uv.Map(d));
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), nrm) >= 0f) mb.AddQuad(ia, ib, ic, id, slot);
                else mb.AddQuad(ia, id, ic, ib, slot);
            }
        }

        static void Box(MeshBuilder mb, float x0, float x1, float y0, float y1, float z0, float z1, int slot)
        {
            if (x1 - x0 < 1e-4f || y1 - y0 < 1e-4f) return;
            ExtrudeZ(mb, new List<Vector2> { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) }, z0, z1, slot);
        }
    }
}
