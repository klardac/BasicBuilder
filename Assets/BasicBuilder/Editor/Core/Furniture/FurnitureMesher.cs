using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M9.7b: the generated furniture models, low-poly with chamfered edges: table, chair, sofa, double bed, wardrobe and
    /// bookcase, each with two styles. Local space: the footprint's middle on the floor at the origin, width along x, height
    /// up, depth along z, the front towards +z (the back against a wall). Four material slots: <see cref="Wood"/>,
    /// <see cref="Fabric"/>, <see cref="Metal"/>, <see cref="Accent"/> (bedding, pillows, books).
    /// </summary>
    internal static class FurnitureMesher
    {
        internal const int Wood = 0, Fabric = 1, Metal = 2, Accent = 3, Slots = 4;
        internal static readonly string[] SlotNames = { "Wood", "Fabric", "Metal", "Accent" };

        /// <summary>The model's mesh data (into <paramref name="mb"/>, cleared first).</summary>
        internal static void Build(MeshBuilder mb, PlanFurnitureModel m)
        {
            mb.Clear();
            mb.EnsureSubmeshes(Slots);
            var s = new Vector3(Mathf.Max(0.1f, m.size.x), Mathf.Max(0.1f, m.size.y), Mathf.Max(0.1f, m.size.z));
            var rnd = new System.Random(m.seed * 7919 + (int)m.type * 31 + m.style);
            switch (m.type)
            {
                case FurnitureType.Table: Table(mb, s, m.style); break;
                case FurnitureType.Chair: Chair(mb, s, m.style); break;
                case FurnitureType.Sofa: Sofa(mb, s, m.style, rnd); break;
                case FurnitureType.DoubleBed: Bed(mb, s, m.style, rnd); break;
                case FurnitureType.Wardrobe: Wardrobe(mb, s, m.style); break;
                case FurnitureType.Bookcase: Bookcase(mb, s, m.style, rnd); break;
            }
        }

        /// <summary>Each type's usual size (width x height x depth).</summary>
        internal static Vector3 DefaultSize(FurnitureType t) => t switch
        {
            FurnitureType.Table => new Vector3(1.6f, 0.75f, 0.9f),
            FurnitureType.Chair => new Vector3(0.46f, 0.9f, 0.52f),
            FurnitureType.Sofa => new Vector3(2.1f, 0.85f, 0.92f),
            FurnitureType.DoubleBed => new Vector3(1.75f, 1.05f, 2.15f),
            FurnitureType.Wardrobe => new Vector3(1.2f, 2.1f, 0.6f),
            _ => new Vector3(0.9f, 1.9f, 0.32f),
        };

        // ------------------------------------------------------------------ the models

        static void Table(MeshBuilder mb, Vector3 s, int style)
        {
            float top = Mathf.Clamp(s.y * 0.06f, 0.03f, 0.05f), over = Mathf.Min(0.06f, Mathf.Min(s.x, s.z) * 0.06f);
            float leg = Mathf.Clamp(Mathf.Min(s.x, s.z) * 0.06f, 0.04f, 0.07f), under = s.y - top;
            Box(mb, new Vector3(0f, s.y - top * 0.5f, 0f), new Vector3(s.x, top, s.z), Wood, top * 0.35f); // the top, its edge eased
            float lx = s.x * 0.5f - over - leg * 0.5f, lz = s.z * 0.5f - over - leg * 0.5f;
            float apron = Mathf.Min(0.09f, under * 0.15f);
            Box(mb, new Vector3(0f, under - apron * 0.5f, lz), new Vector3(lx * 2f - leg, apron, 0.022f), Wood, 0.004f);
            Box(mb, new Vector3(0f, under - apron * 0.5f, -lz), new Vector3(lx * 2f - leg, apron, 0.022f), Wood, 0.004f);
            Box(mb, new Vector3(lx, under - apron * 0.5f, 0f), new Vector3(0.022f, apron, lz * 2f - leg), Wood, 0.004f);
            Box(mb, new Vector3(-lx, under - apron * 0.5f, 0f), new Vector3(0.022f, apron, lz * 2f - leg), Wood, 0.004f);
            foreach (var (x, z) in Corners(lx, lz))
                if (style == 1) Turned(mb, new Vector3(x, 0f, z), leg * 0.5f, under); // round, turned legs
                else Taper(mb, new Vector3(x, 0f, z), leg, leg * 0.65f, under, Wood); // square legs tapering down
        }

        static void Chair(MeshBuilder mb, Vector3 s, int style)
        {
            float seatH = Mathf.Min(0.46f, s.y * 0.5f), seat = 0.035f, leg = Mathf.Clamp(s.x * 0.08f, 0.028f, 0.04f);
            float lx = s.x * 0.5f - leg * 0.5f, lz = s.z * 0.5f - leg * 0.5f;
            Box(mb, new Vector3(0f, seatH - seat * 0.5f, 0f), new Vector3(s.x, seat, s.z), Wood, 0.008f);
            Box(mb, new Vector3(0f, seatH + 0.02f, 0.01f), new Vector3(s.x - 0.05f, 0.04f, s.z - 0.07f), Fabric, 0.016f); // a thin seat cushion
            // front legs to the seat, back legs on up to the top as the back's posts
            Taper(mb, new Vector3(lx, 0f, lz), leg, leg * 0.75f, seatH - seat, Wood);
            Taper(mb, new Vector3(-lx, 0f, lz), leg, leg * 0.75f, seatH - seat, Wood);
            Box(mb, new Vector3(lx, s.y * 0.5f, -lz), new Vector3(leg, s.y, leg), Wood, 0.005f);
            Box(mb, new Vector3(-lx, s.y * 0.5f, -lz), new Vector3(leg, s.y, leg), Wood, 0.005f);
            float rail = Mathf.Min(0.08f, (s.y - seatH) * 0.2f);
            Box(mb, new Vector3(0f, s.y - rail * 0.5f, -lz), new Vector3(lx * 2f - leg, rail, leg * 0.8f), Wood, 0.006f); // the top rail
            float low = seatH + 0.12f, high = s.y - rail;
            if (style == 1)
                Box(mb, new Vector3(0f, (low + high) * 0.5f, -lz), new Vector3(lx * 2f - leg, high - low, 0.03f), Fabric, 0.012f); // a padded back
            else
                for (int i = -1; i <= 1; i++) // three slats
                    Box(mb, new Vector3(i * (lx - leg) * 0.5f, (low + high) * 0.5f, -lz), new Vector3(0.035f, high - low, 0.018f), Wood, 0.004f);
            Box(mb, new Vector3(0f, low - 0.02f, -lz), new Vector3(lx * 2f - leg, 0.03f, leg * 0.7f), Wood, 0.004f);
            // stretchers between the legs
            Box(mb, new Vector3(lx, 0.16f, 0f), new Vector3(0.018f, 0.025f, lz * 2f - leg), Wood, 0f);
            Box(mb, new Vector3(-lx, 0.16f, 0f), new Vector3(0.018f, 0.025f, lz * 2f - leg), Wood, 0f);
        }

        static void Sofa(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            float legH = style == 1 ? 0.14f : 0.06f, armW = Mathf.Clamp(s.x * 0.09f, 0.12f, 0.22f), backD = Mathf.Clamp(s.z * 0.22f, 0.14f, 0.24f);
            float baseTop = legH + Mathf.Min(0.2f, s.y * 0.25f), seatTop = Mathf.Min(s.y * 0.52f, baseTop + 0.2f), armTop = Mathf.Min(s.y * 0.75f, seatTop + 0.2f);
            Box(mb, new Vector3(0f, (legH + baseTop) * 0.5f, 0f), new Vector3(s.x, baseTop - legH, s.z), Fabric, 0.03f); // the base
            Box(mb, new Vector3(0f, (baseTop + s.y) * 0.5f, -s.z * 0.5f + backD * 0.5f), new Vector3(s.x, s.y - baseTop, backD), Fabric, 0.05f); // the back
            foreach (float side in new[] { -1f, 1f }) // the arms, rounded on top
                Box(mb, new Vector3(side * (s.x * 0.5f - armW * 0.5f), (baseTop + armTop) * 0.5f, 0.01f), new Vector3(armW, armTop - baseTop, s.z - 0.02f), Fabric, armW * 0.35f);
            int n = Mathf.Clamp(Mathf.RoundToInt((s.x - armW * 2f) / 0.65f), 1, 4);
            float inner = s.x - armW * 2f, w = inner / n, cushionD = s.z - backD - 0.02f;
            for (int i = 0; i < n; i++)
            {
                float x = -inner * 0.5f + w * (i + 0.5f);
                Box(mb, new Vector3(x, (baseTop + seatTop) * 0.5f, s.z * 0.5f - cushionD * 0.5f - 0.01f), new Vector3(w - 0.012f, seatTop - baseTop, cushionD), Fabric, 0.055f); // seat cushions
                Box(mb, new Vector3(x, (seatTop + s.y - 0.04f) * 0.5f, -s.z * 0.5f + backD + 0.07f), new Vector3(w - 0.016f, s.y - 0.04f - seatTop, 0.14f), Fabric, 0.06f); // back cushions
            }
            // two throw pillows, a little turned
            foreach (float side in new[] { -1f, 1f })
            {
                int from = mb.VertexCount;
                var at = new Vector3(side * (inner * 0.5f - 0.24f), seatTop + 0.2f, -s.z * 0.5f + backD + 0.2f);
                Box(mb, at, new Vector3(0.42f, 0.4f, 0.13f), Accent, 0.06f);
                mb.Move(from, at, Quaternion.Euler(-12f, side * (8f + (float)rnd.NextDouble() * 6f), side * -6f), Vector3.zero);
            }
            foreach (var (x, z) in Corners(s.x * 0.5f - 0.07f, s.z * 0.5f - 0.07f))
                if (style == 1) Taper(mb, new Vector3(x, 0f, z), 0.04f, 0.025f, legH, Wood); // tall tapered wooden legs
                else Cylinder(mb, new Vector3(x, 0f, z), 0.025f, 0.025f, legH, 8, Metal); // short metal feet
        }

        static void Bed(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            float legH = 0.1f, frameTop = Mathf.Min(0.32f, s.y * 0.32f), mattress = 0.2f, head = 0.06f;
            float matW = s.x - 0.08f, matD = s.z - head - 0.06f, mz = (head + 0.02f) * 0.5f;
            Box(mb, new Vector3(0f, (legH + frameTop) * 0.5f, mz), new Vector3(s.x, frameTop - legH, s.z - head), Wood, 0.012f); // the frame
            foreach (var (x, z) in Corners(s.x * 0.5f - 0.05f, (s.z - head) * 0.5f - 0.05f))
                Box(mb, new Vector3(x, legH * 0.5f, z + mz), new Vector3(0.06f, legH, 0.06f), Wood, 0.006f);
            // the headboard: a wooden panel, or (style 1) a padded one in a frame
            float hz = -s.z * 0.5f + head * 0.5f;
            if (style == 1)
            {
                Box(mb, new Vector3(0f, s.y * 0.5f, hz), new Vector3(s.x + 0.06f, s.y, head), Wood, 0.01f);
                for (int i = 0; i < 3; i++)
                    Box(mb, new Vector3((i - 1) * (s.x / 3f), (frameTop + mattress + s.y) * 0.5f, hz + head * 0.5f + 0.03f), new Vector3(s.x / 3f - 0.03f, s.y - frameTop - mattress - 0.08f, 0.06f), Fabric, 0.025f);
            }
            else
            {
                Box(mb, new Vector3(0f, s.y * 0.5f, hz), new Vector3(s.x + 0.04f, s.y, head), Wood, 0.015f);
                Box(mb, new Vector3(0f, s.y - 0.03f, hz), new Vector3(s.x + 0.1f, 0.06f, head + 0.04f), Wood, 0.012f); // a cap on top
            }
            float mTop = frameTop + mattress;
            Box(mb, new Vector3(0f, frameTop + mattress * 0.5f, mz + 0.01f), new Vector3(matW, mattress, matD), Accent, 0.05f); // the mattress
            // the duvet over the lower two thirds, hanging a little over the sides and the foot
            float duvetD = matD * 0.7f, dz = mz + matD * 0.5f - duvetD * 0.5f + 0.03f;
            Box(mb, new Vector3(0f, mTop - 0.05f, dz), new Vector3(matW + 0.06f, 0.14f, duvetD + 0.04f), Fabric, 0.05f);
            Box(mb, new Vector3(0f, mTop + 0.03f, dz - duvetD * 0.5f + 0.15f), new Vector3(matW + 0.07f, 0.05f, 0.3f), Fabric, 0.022f); // its folded edge
            // two pillows against the headboard
            foreach (float side in new[] { -1f, 1f })
            {
                int from = mb.VertexCount;
                var at = new Vector3(side * matW * 0.25f, mTop + 0.07f, -s.z * 0.5f + head + 0.24f);
                Box(mb, at, new Vector3(matW * 0.42f, 0.14f, 0.38f), Accent, 0.065f);
                mb.Move(from, at, Quaternion.Euler(-14f, side * (float)rnd.NextDouble() * 4f, 0f), Vector3.zero);
            }
        }

        static void Wardrobe(MeshBuilder mb, Vector3 s, int style)
        {
            float plinth = 0.08f, cornice = 0.05f, side = 0.02f, gap = 0.004f;
            Box(mb, new Vector3(0f, plinth * 0.5f, 0.01f), new Vector3(s.x - 0.04f, plinth, s.z - 0.04f), Wood, 0.004f); // the plinth, set back
            Box(mb, new Vector3(0f, (plinth + s.y - cornice) * 0.5f, 0f), new Vector3(s.x, s.y - cornice - plinth, s.z - 0.02f), Wood, 0.006f); // the carcass
            Box(mb, new Vector3(0f, s.y - cornice * 0.5f, 0.005f), new Vector3(s.x + 0.03f, cornice, s.z + 0.01f), Wood, 0.012f); // the cornice, over it
            int doors = s.x > 1.5f ? 3 : 2;
            float inner = s.x - side * 2f, w = inner / doors, y0 = plinth + 0.01f, y1 = s.y - cornice - 0.01f, front = (s.z - 0.02f) * 0.5f;
            for (int i = 0; i < doors; i++)
            {
                float x = -inner * 0.5f + w * (i + 0.5f);
                Box(mb, new Vector3(x, (y0 + y1) * 0.5f, front + 0.011f), new Vector3(w - gap, y1 - y0, 0.022f), Wood, 0.004f);
                if (style == 1) // raised panels: two on each door
                    foreach (float k in new[] { 0.27f, 0.71f })
                        Box(mb, new Vector3(x, y0 + (y1 - y0) * k, front + 0.026f), new Vector3(w - 0.12f, (y1 - y0) * (k < 0.5f ? 0.38f : 0.46f), 0.012f), Wood, 0.006f);
                // its handle by the middle line (the two middle doors' meet; an odd door's on its right)
                float hx = x + (i < doors / 2 || doors == 3 && i == 1 ? 1f : -1f) * (w * 0.5f - 0.05f);
                float hy = (y0 + y1) * 0.5f;
                if (style == 1) Cylinder(mb, new Vector3(hx, hy - 0.015f, front + 0.03f), 0.014f, 0.014f, 0.03f, 8, Metal); // a knob
                else Box(mb, new Vector3(hx, hy, front + 0.04f), new Vector3(0.014f, 0.24f, 0.014f), Metal, 0.005f); // a bar
                if (style != 1) Box(mb, new Vector3(hx, hy, front + 0.028f), new Vector3(0.01f, 0.2f, 0.024f), Metal, 0f);
            }
        }

        static void Bookcase(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            float t = 0.022f, plinth = 0.07f;
            Box(mb, new Vector3(-s.x * 0.5f + t * 0.5f, s.y * 0.5f, 0f), new Vector3(t, s.y, s.z), Wood, 0.004f);
            Box(mb, new Vector3(s.x * 0.5f - t * 0.5f, s.y * 0.5f, 0f), new Vector3(t, s.y, s.z), Wood, 0.004f);
            Box(mb, new Vector3(0f, s.y - t * 0.5f, 0.005f), new Vector3(s.x + (style == 1 ? 0.03f : 0f), t, s.z + 0.01f), Wood, 0.006f); // the top
            Box(mb, new Vector3(0f, s.y * 0.5f, -s.z * 0.5f + 0.004f), new Vector3(s.x - t * 2f, s.y, 0.008f), Wood, 0f); // the back
            Box(mb, new Vector3(0f, plinth * 0.5f, 0.01f), new Vector3(s.x - t * 2f, plinth, s.z - 0.02f), Wood, 0.003f);
            int shelves = Mathf.Max(1, Mathf.FloorToInt((s.y - plinth - t) / 0.34f));
            float step = (s.y - plinth - t) / shelves, inner = s.x - t * 2f;
            for (int i = 0; i <= shelves; i++)
            {
                float y = plinth + i * step;
                if (i > 0 && i < shelves) Box(mb, new Vector3(0f, y, 0.005f), new Vector3(inner, t, s.z - 0.02f), Wood, 0.003f);
                if (i == shelves) break;
                // books: leaning rows of different heights, a gap here and there
                float x = -inner * 0.5f + 0.01f, room = step - t - 0.02f;
                while (x < inner * 0.5f - 0.04f)
                {
                    if (rnd.NextDouble() < 0.12) { x += 0.06f + (float)rnd.NextDouble() * 0.1f; continue; }
                    float bw = 0.018f + (float)rnd.NextDouble() * 0.03f, bh = room * (0.65f + (float)rnd.NextDouble() * 0.3f), bd = Mathf.Min(s.z - 0.06f, 0.16f + (float)rnd.NextDouble() * 0.06f);
                    if (x + bw > inner * 0.5f - 0.01f) break;
                    int cover = rnd.NextDouble() < 0.55 ? Accent : rnd.NextDouble() < 0.6 ? Fabric : Wood; // light, coloured and dark spines
                    Box(mb, new Vector3(x + bw * 0.5f, y + t * 0.5f + bh * 0.5f, s.z * 0.5f - bd * 0.5f - 0.03f), new Vector3(bw, bh, bd), cover, 0f);
                    x += bw + 0.002f;
                }
            }
        }

        // ------------------------------------------------------------------ shapes (convex: each face faces away from the middle)

        static IEnumerable<(float, float)> Corners(float x, float z)
        {
            yield return (x, z); yield return (-x, z); yield return (x, -z); yield return (-x, -z);
        }

        static readonly Vector3[] face = new Vector3[8];

        /// <summary>A box with its edges chamfered by <paramref name="bevel"/> (0: sharp): 6 faces, 12 edge strips, 8 corners.</summary>
        internal static void Box(MeshBuilder mb, Vector3 c, Vector3 size, int slot, float bevel)
        {
            var h = size * 0.5f;
            float b = Mathf.Clamp(bevel, 0f, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.95f);
            Vector3 P(int axis, float sx, float sy, float sz)
            {
                var v = new Vector3(sx * (h.x - (axis == 0 ? 0f : b)), sy * (h.y - (axis == 1 ? 0f : b)), sz * (h.z - (axis == 2 ? 0f : b)));
                return c + v;
            }
            // faces
            for (int s = -1; s <= 1; s += 2)
            {
                Poly(mb, c, slot, P(0, s, -1, -1), P(0, s, 1, -1), P(0, s, 1, 1), P(0, s, -1, 1));
                Poly(mb, c, slot, P(1, -1, s, -1), P(1, 1, s, -1), P(1, 1, s, 1), P(1, -1, s, 1));
                Poly(mb, c, slot, P(2, -1, -1, s), P(2, 1, -1, s), P(2, 1, 1, s), P(2, -1, 1, s));
            }
            if (b <= 0f) return;
            // edge strips between two faces, and the corner triangles
            for (int sa = -1; sa <= 1; sa += 2)
                for (int sb = -1; sb <= 1; sb += 2)
                {
                    Poly(mb, c, slot, P(0, sa, sb, -1), P(1, sa, sb, -1), P(1, sa, sb, 1), P(0, sa, sb, 1)); // x-y edges, along z
                    Poly(mb, c, slot, P(0, sa, -1, sb), P(2, sa, -1, sb), P(2, sa, 1, sb), P(0, sa, 1, sb)); // x-z edges, along y
                    Poly(mb, c, slot, P(1, -1, sa, sb), P(2, -1, sa, sb), P(2, 1, sa, sb), P(1, 1, sa, sb)); // y-z edges, along x
                    for (int sc = -1; sc <= 1; sc += 2) Poly(mb, c, slot, P(0, sa, sb, sc), P(1, sa, sb, sc), P(2, sa, sb, sc));
                }
        }

        /// <summary>An upright prism of <paramref name="sides"/> from r0 at the bottom to r1 at the top (legs, feet, knobs).</summary>
        static void Cylinder(MeshBuilder mb, Vector3 bottom, float r0, float r1, float height, int sides, int slot)
        {
            var mid = bottom + Vector3.up * height * 0.5f;
            Vector3 At(int i, float r, float y) { float a = i * Mathf.PI * 2f / sides; return bottom + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
            var top = new Vector3[sides];
            var low = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                Poly(mb, mid, slot, At(i, r0, 0f), At(i + 1, r0, 0f), At(i + 1, r1, height), At(i, r1, height));
                top[i] = At(i, r1, height); low[i] = At(i, r0, 0f);
            }
            Poly(mb, mid, slot, top);
            Poly(mb, mid, slot, low);
        }

        /// <summary>A square leg from <paramref name="w0"/> wide at the top to <paramref name="w1"/> at the floor.</summary>
        static void Taper(MeshBuilder mb, Vector3 bottom, float w0, float w1, float height, int slot)
        {
            float a = w1 * 0.5f, b = w0 * 0.5f;
            var mid = bottom + Vector3.up * height * 0.5f;
            Vector3 L(float x, float z) => bottom + new Vector3(x, 0f, z);
            Vector3 U(float x, float z) => bottom + new Vector3(x, height, z);
            Poly(mb, mid, slot, L(-a, -a), L(a, -a), U(b, -b), U(-b, -b));
            Poly(mb, mid, slot, L(a, -a), L(a, a), U(b, b), U(b, -b));
            Poly(mb, mid, slot, L(a, a), L(-a, a), U(-b, b), U(b, b));
            Poly(mb, mid, slot, L(-a, a), L(-a, -a), U(-b, -b), U(-b, b));
            Poly(mb, mid, slot, L(-a, -a), L(a, -a), L(a, a), L(-a, a));
        }

        /// <summary>A round leg turned in three parts: a collar under the top, the shaft narrowing down, a foot.</summary>
        static void Turned(MeshBuilder mb, Vector3 bottom, float r, float height)
        {
            Cylinder(mb, bottom, r * 0.7f, r * 0.8f, 0.04f, 10, Wood);
            Cylinder(mb, bottom + Vector3.up * 0.04f, r * 0.62f, r * 0.9f, height - 0.16f, 10, Wood);
            Cylinder(mb, bottom + Vector3.up * (height - 0.12f), r, r, 0.12f, 10, Wood);
        }

        /// <summary>A flat convex polygon, its vertices its own (flat shaded), turned to face away from <paramref name="middle"/>.</summary>
        static void Poly(MeshBuilder mb, Vector3 middle, int slot, params Vector3[] p)
        {
            int n = p.Length;
            var centre = Vector3.zero;
            foreach (var q in p) centre += q;
            centre /= n;
            var normal = Vector3.zero;
            for (int i = 0; i < n; i++) normal += Vector3.Cross(p[i] - centre, p[(i + 1) % n] - centre);
            if (normal.sqrMagnitude < 1e-20f) return;
            normal /= Mathf.Sqrt(normal.sqrMagnitude); // not Normalize: it gives zero under 1e-5 (a small chamfer's corner)
            if (Vector3.Dot(normal, centre - middle) < 0f) normal = -normal;
            // metric UVs on the plane the face is most nearly in
            var an = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            Vector2 Uv(Vector3 q) => an.y >= an.x && an.y >= an.z ? new Vector2(q.x, q.z) : an.x >= an.z ? new Vector2(q.z, q.y) : new Vector2(q.x, q.y);
            int first = mb.VertexCount;
            for (int i = 0; i < n; i++) mb.AddVertex(p[i], normal, Uv(p[i]));
            // a fan; Unity's front faces wind clockwise: Cross(b - a, c - a) towards the viewer
            for (int i = 1; i < n - 1; i++)
            {
                int a = first, b = first + i, c = first + i + 1;
                if (Vector3.Dot(Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]), normal) > 0f) mb.AddTriangle(a, b, c, slot);
                else mb.AddTriangle(a, c, b, slot);
            }
        }
    }
}
