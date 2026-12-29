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

        public OpeningModelSpec Clone() => (OpeningModelSpec)MemberwiseClone();
        public DoorLeaves leaves;
        public LeafDesign design;
        public int panels = 2;
        public bool handle;
        /// <summary>Doors: height of the threshold across the bottom; the leaf starts above it.</summary>
        public float threshold;
        /// <summary>How far a window's sash is turned open (degrees), to the front or the back.</summary>
        public float sash;
        public bool sashOut;
        public bool shutters, flowerBox;
        /// <summary>The wall's front face (z), and how much a trim or sill takes beside and under the hole.</summary>
        public float face = 0.1f, beside, below;
    }

    /// <summary>
    /// Builds a window or door model in the opening's local space (x along the wall, y up, z out of the wall): a
    /// frame swept around the hole just inside its edge, glazing bars, glass and door leaves as closed quad solids.
    /// </summary>
    internal static class OpeningModelMesher
    {
        public const int FrameSlot = 0, GlassSlot = 1, LeafSlot = 2, HandleSlot = 3, ShutterSlot = 4, SlotCount = 5;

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
            if (s.door && s.threshold > 0f) Box(mb, s.x0, s.x1, s.y0, s.y0 + s.threshold, -s.face, s.face, FrameSlot);
            // a glass door that opens (3.0, M5.7b): its glazing is the leaf, an object of its own; the frame stays
            if (s.style == OpeningModelStyle.GlassDoor && s.separateLeaves) return;
            if (s.style == OpeningModelStyle.Door)
            {
                if (s.separateLeaves) return;
                float z0 = s.z - s.leaf * 0.5f, z1 = s.z + s.leaf * 0.5f;
                if (s.design == LeafDesign.Plain && !s.handle) ExtrudeZ(mb, poly, z0, z1, LeafSlot);
                else foreach (var (outline, _, hingeLeft) in Leaves(s, s.leaves)) Leaf(mb, outline, z0, z1, s, hingeLeft);
                return;
            }
            if (s.style == OpeningModelStyle.Window) Extras(mb, s);
            if (s.sash > 0f && s.shape == OpeningShape.Rectangle) { Sashes(mb, s, fw, fd); return; }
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

        /// <summary>The opening inside the frame (a door's reaches down to just above the floor, or its threshold).</summary>
        static List<Vector2> Inner(OpeningModelSpec s, float fw)
        {
            // the frame's inner edge, as the frame is swept (its centre line moved half its width in, corner by corner): a
            // leaf or a pane made smaller another way (an arch's radii less the width) misses it on a tall arch
            var line = Outline(s, fw * 0.5f, false);
            var centre = new Vector2((s.x0 + s.x1) * 0.5f, (s.y0 + s.y1) * 0.5f);
            int n = line.Count;
            var inner = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 p = line[i].p, dIn = (p - line[(i - 1 + n) % n].p).normalized, dOut = (line[(i + 1) % n].p - p).normalized;
                Vector2 In(Vector2 dir) { var r = new Vector2(-dir.y, dir.x); return Vector2.Dot(r, centre - p) >= 0f ? r : -r; }
                Vector2 off;
                if (!line[i].hard) off = In((dIn + dOut).normalized);
                else { Vector2 rin = In(dIn), m = (rin + In(dOut)).normalized; off = m / Mathf.Max(0.2f, Vector2.Dot(m, rin)); }
                var q = p + off * fw * 0.5f;
                if (s.door && q.y < s.y0 + fw + 1e-4f) q.y = s.y0 + Mathf.Max(0f, s.threshold) + 0.01f;
                inner.Add(q);
            }
            return inner;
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

        /// <summary>A door's leaf between z0 and z1: a board with the spec's panels, glass and handle.</summary>
        public static void Leaf(MeshBuilder mb, List<Vector2> outline, float z0, float z1, OpeningModelSpec s, bool hingeLeft)
        {
            mb.EnsureSubmeshes(SlotCount);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue;
            foreach (var p in outline) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); }
            // as high as it is full width (an arch's panels end under its curve)
            float left = y0, right = y0;
            foreach (var p in outline)
            {
                if (p.x < x0 + 1e-3f) left = Mathf.Max(left, p.y);
                if (p.x > x1 - 1e-3f) right = Mathf.Max(right, p.y);
            }
            float top = Mathf.Min(left, right), stile = Mathf.Clamp((x1 - x0) * 0.14f, 0.05f, 0.12f);
            var field = Rect.MinMaxRect(x0 + stile, y0 + stile * 1.4f, x1 - stile, top - stile);
            var design = field.width > 0.1f && field.height > 0.3f ? s.design : LeafDesign.Plain;
            // a glass door's leaf (M5.7b): a slim frame of the frame's material round one pane, as its static model looks
            if (s.style == OpeningModelStyle.GlassDoor)
            {
                float rim = Mathf.Clamp(s.frameWidth, 0.03f, stile);
                var pane = Rect.MinMaxRect(x0 + rim, y0 + rim, x1 - rim, top - rim);
                if (pane.width > 0.05f && pane.height > 0.05f)
                {
                    ExtrudeZ(mb, outline, z0, z1, FrameSlot, pane);
                    float z = (z0 + z1) * 0.5f, g = Mathf.Min(s.glass, z1 - z0) * 0.5f;
                    Box(mb, pane.xMin, pane.xMax, pane.yMin, pane.yMax, z - g, z + g, GlassSlot);
                }
                else ExtrudeZ(mb, outline, z0, z1, FrameSlot);
                design = LeafDesign.Plain;
            }
            else if (design == LeafDesign.Glazed)
            {
                float rail = field.y + field.height * 0.42f;
                var pane = Rect.MinMaxRect(field.xMin, rail + stile * 0.5f, field.xMax, field.yMax);
                ExtrudeZ(mb, outline, z0, z1, LeafSlot, pane);
                float z = (z0 + z1) * 0.5f, g = Mathf.Min(s.glass, z1 - z0) * 0.5f;
                Box(mb, pane.xMin, pane.xMax, pane.yMin, pane.yMax, z - g, z + g, GlassSlot);
                Panel(mb, Rect.MinMaxRect(field.xMin, field.yMin, field.xMax, rail - stile * 0.5f), z0, z1);
            }
            else ExtrudeZ(mb, outline, z0, z1, LeafSlot);
            if (design == LeafDesign.Panels && s.style != OpeningModelStyle.GlassDoor)
            {
                int n = Mathf.Clamp(s.panels, 1, 6), columns = n == 4 || n == 6 ? 2 : 1, rows = n / columns;
                float gap = stile * 0.8f, cw = (field.width - gap * (columns - 1)) / columns, ch = (field.height - gap * (rows - 1)) / rows;
                if (cw > 0.06f && ch > 0.06f)
                    for (int c = 0; c < columns; c++)
                        for (int r = 0; r < rows; r++)
                            Panel(mb, new Rect(field.x + c * (cw + gap), field.y + r * (ch + gap), cw, ch), z0, z1);
            }
            if (!s.handle || top - y0 < 1.2f) return;
            // on both faces, beside the free edge; the lever points to the hinge
            float x = hingeLeft ? x1 - 0.06f : x0 + 0.06f, y = y0 + 1.02f, d = hingeLeft ? -1f : 1f;
            foreach (bool front in new[] { true, false })
            {
                void Piece(float ax, float bx, float half, float near, float far) =>
                    Box(mb, Mathf.Min(ax, bx), Mathf.Max(ax, bx), y - half, y + half, front ? z1 + near : z0 - far, front ? z1 + far : z0 - near, HandleSlot);
                Piece(x - 0.025f, x + 0.025f, 0.025f, 0f, 0.008f);       // the plate
                Piece(x - 0.009f, x + 0.009f, 0.009f, 0.008f, 0.045f);   // the neck
                Piece(x - d * 0.009f, x + d * 0.12f, 0.009f, 0.045f, 0.061f); // the lever
            }
        }

        /// <summary>A raised panel with bevelled edges on both faces of a board.</summary>
        static void Panel(MeshBuilder mb, Rect r, float z0, float z1)
        {
            float bevel = Mathf.Min(0.03f, Mathf.Min(r.width, r.height) * 0.25f);
            foreach (float f in new[] { 1f, -1f })
            {
                float z = f > 0f ? z1 : z0;
                var foot = Corners(r, 0f, z);
                var head = Corners(r, bevel, z + f * 0.01f);
                var outward = new Vector3(0f, 0f, f);
                PlanarFill.Add(mb, head, outward, UvFrame.Planar(outward), LeafSlot);
                PlanarFill.Add(mb, foot, -outward, UvFrame.Planar(-outward), LeafSlot);
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    var n = Vector3.Cross(foot[j] - foot[i], head[i] - foot[i]).normalized;
                    if (n.z * f < 0f) n = -n;
                    PlanarFill.Add(mb, Quad(foot[i], foot[j], head[j], head[i]), n, UvFrame.Planar(n), LeafSlot);
                }
            }
        }

        static List<Vector3> Corners(Rect r, float inset, float z) => new List<Vector3>
        {
            new Vector3(r.xMin + inset, r.yMin + inset, z), new Vector3(r.xMax - inset, r.yMin + inset, z),
            new Vector3(r.xMax - inset, r.yMax - inset, z), new Vector3(r.xMin + inset, r.yMax - inset, z),
        };

        /// <summary>A window's sashes turned open on their hinges: two wings, or one with a single pane across.</summary>
        static void Sashes(MeshBuilder mb, OpeningModelSpec s, float fw, float fd)
        {
            float x0 = s.x0 + fw, x1 = s.x1 - fw, y0 = s.door ? s.y0 + 0.01f : s.y0 + fw, y1 = s.y1 - fw;
            float bw = Mathf.Max(0.02f, s.barWidth), half = fd * 0.35f, z0 = s.z - half, z1 = s.z + half;
            int wings = s.columns >= 2 ? 2 : 1;
            for (int k = 0; k < wings; k++)
            {
                float a = Mathf.Lerp(x0, x1, (float)k / wings), b = Mathf.Lerp(x0, x1, (k + 1f) / wings);
                int columns = wings == 1 ? 1 : k == 0 ? s.columns / 2 : s.columns - s.columns / 2;
                int from = mb.VertexCount;
                Box(mb, a, a + bw, y0, y1, z0, z1, FrameSlot);
                Box(mb, b - bw, b, y0, y1, z0, z1, FrameSlot);
                Box(mb, a + bw, b - bw, y0, y0 + bw, z0, z1, FrameSlot);
                Box(mb, a + bw, b - bw, y1 - bw, y1, z0, z1, FrameSlot);
                Box(mb, a + bw, b - bw, y0 + bw, y1 - bw, s.z - s.glass * 0.5f, s.z + s.glass * 0.5f, GlassSlot);
                for (int c = 1; c < columns; c++)
                {
                    float x = Mathf.Lerp(a + bw, b - bw, (float)c / columns);
                    Box(mb, x - bw * 0.35f, x + bw * 0.35f, y0 + bw, y1 - bw, s.z - half * 0.8f, s.z + half * 0.8f, FrameSlot);
                }
                for (int r = 1; r < s.rows; r++)
                {
                    float y = Mathf.Lerp(y0 + bw, y1 - bw, (float)r / s.rows);
                    Box(mb, a + bw, b - bw, y - bw * 0.35f, y + bw * 0.35f, s.z - half * 0.8f, s.z + half * 0.8f, FrameSlot);
                }
                // the first wing turns about its left edge, the second about its right one
                float turn = s.sashOut ? -s.sash : s.sash;
                mb.Move(from, new Vector3(k == 0 ? a : b, 0f, s.sashOut ? z1 : z0), Quaternion.Euler(0f, k == 0 ? turn : -turn, 0f), Vector3.zero);
            }
        }

        /// <summary>What hangs on the wall outside a window: shutters and a flower box.</summary>
        static void Extras(MeshBuilder mb, OpeningModelSpec s)
        {
            float w = (s.x1 - s.x0) * 0.5f, z0 = s.face + 0.005f, z1 = z0 + 0.035f;
            if (s.shutters && s.shape != OpeningShape.Circle)
                foreach (float side in new[] { -1f, 1f })
                {
                    float near = (side < 0f ? s.x0 : s.x1) + side * (s.beside + 0.02f), far = near + side * w;
                    float a = Mathf.Min(near, far), b = Mathf.Max(near, far), rim = Mathf.Min(0.06f, w * 0.2f);
                    Box(mb, a, a + rim, s.y0, s.y1, z0, z1, ShutterSlot);
                    Box(mb, b - rim, b, s.y0, s.y1, z0, z1, ShutterSlot);
                    Box(mb, a + rim, b - rim, s.y0, s.y0 + rim, z0, z1, ShutterSlot);
                    Box(mb, a + rim, b - rim, s.y1 - rim, s.y1, z0, z1, ShutterSlot);
                    Louvres(mb, a + rim, b - rim, s.y0 + rim, s.y1 - rim, z0, z1 - 0.005f);
                }
            if (!s.flowerBox || s.x1 - s.x0 < 0.2f) return;
            // an open box with its filling, under the sill
            float top = s.y0 - s.below - 0.02f, bottom = top - 0.18f;
            List<Node2> Plan(float inset) => new List<Node2>
            {
                Node2.Hard(s.x0 + inset, s.face + inset), Node2.Hard(s.x1 - inset, s.face + inset),
                Node2.Hard(s.x1 - inset, s.face + 0.2f - inset), Node2.Hard(s.x0 + inset, s.face + 0.2f - inset),
            };
            Shapes.Slab(mb, Plan(0f), new List<List<Node2>> { Plan(0.02f) }, bottom, top, ShutterSlot, ShutterSlot, ShutterSlot);
            Shapes.Prism(mb, Plan(0.02f), bottom, top - 0.03f, ShutterSlot, ShutterSlot, ShutterSlot);
        }

        /// <summary>Slanted slats, as one board with a saw-tooth front.</summary>
        static void Louvres(MeshBuilder mb, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            if (x1 - x0 < 0.02f || y1 - y0 < 0.05f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 0.07f));
            // the board's outline seen along x, as (z, y): up its front and down its back
            var profile = new List<Vector2> { new Vector2(z0, y0) };
            for (int i = 0; i < n; i++)
            {
                profile.Add(new Vector2(z1, Mathf.Lerp(y0, y1, (float)i / n)));
                profile.Add(new Vector2(z0 + 0.008f, Mathf.Lerp(y0, y1, (i + 1f) / n)));
            }
            profile.Add(new Vector2(z0, y1));
            Vector3 At(float x, Vector2 p) => new Vector3(x, p.y, p.x);
            side.Clear(); foreach (var p in profile) side.Add(At(x1, p));
            PlanarFill.Add(mb, side, Vector3.right, UvFrame.Planar(Vector3.right), ShutterSlot);
            side.Clear(); foreach (var p in profile) side.Add(At(x0, p));
            PlanarFill.Add(mb, side, Vector3.left, UvFrame.Planar(Vector3.left), ShutterSlot);
            for (int i = 0; i < profile.Count; i++)
            {
                Vector2 p = profile[i], q = profile[(i + 1) % profile.Count], d = q - p;
                var normal = new Vector3(0f, -d.x, d.y).normalized; // outward: counter-clockwise in (z, y)
                PlanarFill.Add(mb, Quad(At(x0, p), At(x1, p), At(x1, q), At(x0, q)), normal, UvFrame.Planar(normal), ShutterSlot);
            }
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

        /// <summary>A closed prism: a polygon in (x, y) between z0 and z1, with a rectangular hole through it or none.</summary>
        internal static void ExtrudeZ(MeshBuilder mb, List<Vector2> poly, float z0, float z1, int slot, Rect? hole = null)
        {
            if (poly.Count < 3 || z1 - z0 < 1e-5f) return;
            var nodes = poly.ConvertAll(p => new Node2(p));
            nodes = Polyline.EnsureCounterClockwise(nodes);
            var front = prismFront; front.Clear();
            var back = prismBack; back.Clear();
            foreach (var n in nodes) { front.Add(new Vector3(n.p.x, n.p.y, z1)); back.Add(new Vector3(n.p.x, n.p.y, z0)); }
            var near = hole is Rect h ? Corners(h, 0f, z0) : null;
            var far = hole is Rect k ? Corners(k, 0f, z1) : null;
            PlanarFill.Add(mb, front, Vector3.forward, UvFrame.Planar(Vector3.forward), slot, far != null ? new[] { far } : null);
            PlanarFill.Add(mb, back, Vector3.back, UvFrame.Planar(Vector3.back), slot, near != null ? new[] { near } : null);
            for (int i = 0; near != null && i < 4; i++)
            {
                int j = (i + 1) % 4;
                var inward = Vector3.Cross(Vector3.forward, near[j] - near[i]).normalized;
                PlanarFill.Add(mb, Quad(near[i], near[j], far[j], far[i]), inward, UvFrame.Planar(inward), slot);
            }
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
            var r = boxPoly; r.Clear();
            r.Add(new Vector2(x0, y0)); r.Add(new Vector2(x1, y0)); r.Add(new Vector2(x1, y1)); r.Add(new Vector2(x0, y1));
            ExtrudeZ(mb, r, z0, z1, slot);
        }

        // M9.4d: lists lent for one fill at a time (main thread, as the meshers' other buffers)
        static readonly List<Vector3> quad = new List<Vector3>(4), side = new List<Vector3>(), prismFront = new List<Vector3>(), prismBack = new List<Vector3>();
        static readonly List<Vector2> boxPoly = new List<Vector2>(4);
        static List<Vector3> Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { quad.Clear(); quad.Add(a); quad.Add(b); quad.Add(c); quad.Add(d); return quad; }
    }
}
