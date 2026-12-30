using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M9.7b (M9.8: revised): the generated furniture models, low-poly. Hard parts are chamfered and flat shaded; soft ones
    /// (cushions, pillows, mattresses, duvets) are rounded with smooth normals and bulging faces; round parts are turned
    /// with smooth sides. Three styles, apart in shape as well as in their default materials: <see cref="Modern"/> (plain
    /// flat surfaces, thin metal), <see cref="Classic"/> (profiled edges, turned legs, panels), <see cref="Scandinavian"/>
    /// (light wood, rounded details, splayed legs). Local space: the footprint's middle on the floor at the origin, width
    /// along x, height up, depth along z, the front towards +z (the back against a wall). Five material slots:
    /// <see cref="Wood"/>, <see cref="Fabric"/>, <see cref="Metal"/>, <see cref="Accent"/> (bedding, pillows, light books),
    /// <see cref="Detail"/> (a second accent: coloured books, a throw), <see cref="Glass"/> (a shower's panels, see-through).
    /// M9.8: 27 types in six categories (<see cref="Category"/>); cabinets of every kind come from one <see cref="Case"/>.
    /// </summary>
    internal static class FurnitureMesher
    {
        internal const int Wood = 0, Fabric = 1, Metal = 2, Accent = 3, Detail = 4, Glass = 5, Slots = 6;
        internal static readonly string[] SlotNames = { "Wood", "Fabric", "Metal", "Accent", "Detail", "Glass" };
        internal const int Modern = 0, Classic = 1, Scandinavian = 2, Styles = 3;
        internal static readonly string[] StyleNames = { "Modern", "Classic", "Scandinavian" };

        /// <summary>The model's mesh data (into <paramref name="mb"/>, cleared first).</summary>
        internal static void Build(MeshBuilder mb, PlanFurnitureModel m)
        {
            mb.Clear();
            mb.EnsureSubmeshes(Slots);
            var s = new Vector3(Mathf.Max(0.1f, m.size.x), Mathf.Max(0.1f, m.size.y), Mathf.Max(0.1f, m.size.z));
            int style = Mathf.Clamp(m.style, 0, Styles - 1);
            var rnd = new System.Random(m.seed * 7919 + (int)m.type * 31 + style);
            switch (m.type)
            {
                case FurnitureType.Table: Table(mb, s, style); break;
                case FurnitureType.Chair: Chair(mb, s, style); break;
                case FurnitureType.Sofa: Sofa(mb, s, style, rnd); break;
                case FurnitureType.DoubleBed: Bed(mb, s, style, rnd); break;
                case FurnitureType.Wardrobe: Wardrobe(mb, s, style); break;
                case FurnitureType.Bookcase: Bookcase(mb, s, style, rnd); break;
                case FurnitureType.Loveseat: case FurnitureType.Armchair: Sofa(mb, s, style, rnd); break;
                case FurnitureType.CoffeeTable: Table(mb, s, style); Shelf(mb, s, style, 0.12f); break;
                case FurnitureType.TvUnit: Case(mb, s, style, true, Wood, 0.025f, 0f, (1f, Mathf.Max(2, Mathf.RoundToInt(s.x / 0.6f)), true)); break;
                case FurnitureType.SingleBed: Bed(mb, s, style, rnd); break;
                case FurnitureType.Nightstand: Case(mb, s, style, true, Wood, 0.025f, 0.01f, (0.5f, 1, true), (0.5f, 1, true)); break;
                case FurnitureType.Dresser: Case(mb, s, style, true, Wood, 0.025f, 0.01f, (0.34f, 1, true), (0.33f, 2, true), (0.33f, 2, true)); break;
                case FurnitureType.BaseCabinet: Case(mb, s, style, true, Accent, 0.035f, 0.02f, (0.78f, s.x > 0.7f ? 2 : 1, false), (0.22f, 1, true)); break;
                case FurnitureType.WallCabinet: Case(mb, s, style, false, Wood, 0.02f, 0f, (1f, s.x > 0.7f ? 2 : 1, false)); break;
                case FurnitureType.Counter: { int n = Mathf.Max(1, Mathf.RoundToInt(s.x / 0.6f)); Case(mb, s, style, true, Accent, 0.04f, 0.02f, (0.78f, n, false), (0.22f, n, true)); break; }
                case FurnitureType.KitchenIsland: Island(mb, s, style); break;
                case FurnitureType.Desk: Desk(mb, s, style); break;
                case FurnitureType.OfficeChair: OfficeChair(mb, s, style); break;
                case FurnitureType.WallShelf: WallShelf(mb, s, style, rnd); break;
                case FurnitureType.Sink: Sink(mb, s, style); break;
                case FurnitureType.Toilet: Toilet(mb, s, style); break;
                case FurnitureType.Bathtub: Bathtub(mb, s, style); break;
                case FurnitureType.Shower: Shower(mb, s, style); break;
                case FurnitureType.Console: Table(mb, s, style); Shelf(mb, s, style, 0.16f); break;
                case FurnitureType.Bench: Bench(mb, s, style); break;
                case FurnitureType.ShoeCabinet: Case(mb, s, style, true, Wood, 0.025f, 0.01f, (1f, s.x > 0.6f ? 2 : 1, false)); break;
            }
            if (m.mirrored) mb.MirrorX();
        }

        internal static readonly string[] Categories = { "Living Room", "Bedroom", "Kitchen", "Study", "Bathroom", "General" };

        /// <summary>M9.8: the type's category (the Add Furniture menu's submenu, the catalogue sheets): an index into <see cref="Categories"/>.</summary>
        internal static int Category(FurnitureType t) => t switch
        {
            FurnitureType.Table or FurnitureType.Chair or FurnitureType.Sofa or FurnitureType.Loveseat or FurnitureType.Armchair
                or FurnitureType.CoffeeTable or FurnitureType.TvUnit => 0,
            FurnitureType.DoubleBed or FurnitureType.SingleBed or FurnitureType.Nightstand or FurnitureType.Dresser or FurnitureType.Wardrobe => 1,
            FurnitureType.BaseCabinet or FurnitureType.WallCabinet or FurnitureType.Counter or FurnitureType.KitchenIsland => 2,
            FurnitureType.Desk or FurnitureType.OfficeChair or FurnitureType.WallShelf or FurnitureType.Bookcase => 3,
            FurnitureType.Sink or FurnitureType.Toilet or FurnitureType.Bathtub or FurnitureType.Shower => 4,
            _ => 5,
        };

        /// <summary>M9.8: how high over its floor a type hangs when added (wall cabinets and shelves; 0: it stands on the floor).</summary>
        internal static float MountHeight(FurnitureType t) => t switch
        {
            FurnitureType.WallCabinet => 1.45f,
            FurnitureType.WallShelf => 1.2f,
            _ => 0f,
        };

        /// <summary>Each type's usual size (width x height x depth).</summary>
        internal static Vector3 DefaultSize(FurnitureType t) => t switch
        {
            FurnitureType.Table => new Vector3(1.6f, 0.75f, 0.9f),
            FurnitureType.Chair => new Vector3(0.46f, 0.9f, 0.52f),
            FurnitureType.Sofa => new Vector3(2.1f, 0.85f, 0.92f),
            FurnitureType.DoubleBed => new Vector3(1.75f, 1.05f, 2.15f),
            FurnitureType.Wardrobe => new Vector3(1.2f, 2.1f, 0.6f),
            FurnitureType.Bookcase => new Vector3(0.9f, 1.9f, 0.32f),
            FurnitureType.Loveseat => new Vector3(1.5f, 0.85f, 0.9f),
            FurnitureType.Armchair => new Vector3(0.85f, 0.88f, 0.85f),
            FurnitureType.CoffeeTable => new Vector3(1.1f, 0.42f, 0.6f),
            FurnitureType.TvUnit => new Vector3(1.8f, 0.5f, 0.42f),
            FurnitureType.SingleBed => new Vector3(0.95f, 1.0f, 2.05f),
            FurnitureType.Nightstand => new Vector3(0.5f, 0.55f, 0.4f),
            FurnitureType.Dresser => new Vector3(1.2f, 0.85f, 0.5f),
            FurnitureType.BaseCabinet => new Vector3(0.6f, 0.9f, 0.6f),
            FurnitureType.WallCabinet => new Vector3(0.8f, 0.7f, 0.35f),
            FurnitureType.Counter => new Vector3(2.4f, 0.9f, 0.62f),
            FurnitureType.KitchenIsland => new Vector3(1.8f, 0.92f, 0.95f),
            FurnitureType.Desk => new Vector3(1.4f, 0.75f, 0.7f),
            FurnitureType.OfficeChair => new Vector3(0.64f, 1.05f, 0.64f),
            FurnitureType.WallShelf => new Vector3(0.9f, 0.62f, 0.24f),
            FurnitureType.Sink => new Vector3(0.7f, 0.86f, 0.48f),
            FurnitureType.Toilet => new Vector3(0.38f, 0.8f, 0.68f),
            FurnitureType.Bathtub => new Vector3(1.7f, 0.74f, 0.76f),
            FurnitureType.Shower => new Vector3(0.9f, 2.1f, 0.9f),
            FurnitureType.Console => new Vector3(1.1f, 0.8f, 0.35f),
            FurnitureType.Bench => new Vector3(1.2f, 0.46f, 0.4f),
            _ => new Vector3(0.8f, 0.95f, 0.34f), // a shoe cabinet
        };

        // ------------------------------------------------------------------ the models

        static void Table(MeshBuilder mb, Vector3 s, int style)
        {
            float leg = Mathf.Clamp(Mathf.Min(s.x, s.z) * 0.06f, 0.04f, 0.07f);
            if (style == Modern)
            {
                // a thin slab with crisp edges on slim metal legs and a metal frame under it
                float top = 0.03f, inset = 0.07f, l = 0.035f;
                Box(mb, new Vector3(0f, s.y - top * 0.5f, 0f), new Vector3(s.x, top, s.z), Wood, 0.003f);
                float lx = s.x * 0.5f - inset, lz = s.z * 0.5f - inset;
                Box(mb, new Vector3(0f, s.y - top - 0.0125f, lz), new Vector3(lx * 2f, 0.025f, 0.02f), Metal, 0.002f);
                Box(mb, new Vector3(0f, s.y - top - 0.0125f, -lz), new Vector3(lx * 2f, 0.025f, 0.02f), Metal, 0.002f);
                Box(mb, new Vector3(lx, s.y - top - 0.0125f, 0f), new Vector3(0.02f, 0.025f, lz * 2f), Metal, 0.002f);
                Box(mb, new Vector3(-lx, s.y - top - 0.0125f, 0f), new Vector3(0.02f, 0.025f, lz * 2f), Metal, 0.002f);
                foreach (var (x, z) in Corners(lx, lz)) Box(mb, new Vector3(x, (s.y - top) * 0.5f, z), new Vector3(l, s.y - top, l), Metal, 0.003f);
            }
            else if (style == Classic)
            {
                // a thick top with a stepped, moulded edge, an apron with a bead, turned legs with square blocks under the top
                float top = 0.035f, lip = 0.018f, over = Mathf.Min(0.07f, Mathf.Min(s.x, s.z) * 0.07f);
                Box(mb, new Vector3(0f, s.y - top * 0.5f, 0f), new Vector3(s.x, top, s.z), Wood, 0.012f);
                Box(mb, new Vector3(0f, s.y - top - lip * 0.5f, 0f), new Vector3(s.x - 0.03f, lip, s.z - 0.03f), Wood, 0.006f);
                float under = s.y - top - lip, apron = Mathf.Min(0.11f, under * 0.17f);
                float lx = s.x * 0.5f - over - leg * 0.5f, lz = s.z * 0.5f - over - leg * 0.5f;
                Apron(mb, lx, lz, leg, under, apron, 0.024f);
                foreach (var (x, z) in Corners(lx, lz))
                {
                    Box(mb, new Vector3(x, under - apron * 0.5f, z), new Vector3(leg, apron, leg), Wood, 0.004f);
                    Turned(mb, new Vector3(x, 0f, z), leg * 0.5f, under - apron, Wood, (0f, 0.55f), (0.03f, 0.6f), (0.07f, 0.42f), (0.45f, 0.62f), (0.62f, 0.72f), (0.72f, 0.5f), (0.8f, 0.62f), (1f, 0.62f));
                }
            }
            else
            {
                // a rounded top on round tapering legs splayed a little outwards, joined by a slim apron
                float top = 0.032f, over = Mathf.Clamp(Mathf.Min(s.x, s.z) * 0.09f, 0.07f, 0.1f); // the splayed feet under the top
                Rounded(mb, new Vector3(0f, s.y - top, 0f), s.x, s.z, top, Mathf.Min(0.1f, Mathf.Min(s.x, s.z) * 0.12f), 0.008f, Wood);
                float under = s.y - top, apron = Mathf.Min(0.07f, under * 0.1f);
                float lx = s.x * 0.5f - over, lz = s.z * 0.5f - over;
                Apron(mb, lx, lz, leg * 0.8f, under, apron, 0.02f);
                foreach (var (x, z) in Corners(lx, lz)) Splayed(mb, new Vector3(x, under, z), new Vector3(x, 0f, z), leg * 0.5f, leg * 0.32f, 6f, Wood);
            }
        }

        static void Chair(MeshBuilder mb, Vector3 s, int style)
        {
            float seatH = Mathf.Min(0.46f, s.y * 0.5f), leg = Mathf.Clamp(s.x * 0.08f, 0.028f, 0.04f);
            float lx = s.x * 0.5f - leg * 0.5f, lz = s.z * 0.5f - leg * 0.5f;
            if (style == Modern)
            {
                // a padded seat and a slightly tilted padded back on a thin round metal frame
                float r = 0.011f;
                Soft(mb, new Vector3(0f, seatH - 0.02f, 0.01f), new Vector3(s.x, 0.06f, s.z - 0.02f), Fabric, 0.02f, 0.008f);
                foreach (var (x, z) in Corners(lx - 0.01f, lz - 0.02f)) Lathe(mb, new Vector3(x, 0f, z), Metal, 8, (0f, r), (seatH - 0.05f, r));
                Box(mb, new Vector3(0f, seatH - 0.06f, 0f), new Vector3(s.x - 0.04f, 0.012f, s.z - 0.06f), Metal, 0.003f);
                float low = seatH + 0.1f, high = s.y - 0.015f;
                foreach (float x in new[] { -lx + 0.01f, lx - 0.01f }) Lathe(mb, new Vector3(x, seatH - 0.05f, -lz + 0.02f), Metal, 8, (0f, r), (high - seatH + 0.03f, r));
                int from = mb.VertexCount;
                var back = new Vector3(0f, (low + high) * 0.5f, -lz + 0.03f);
                Soft(mb, back, new Vector3(s.x - 0.02f, high - low, 0.05f), Fabric, 0.02f, 0.008f);
                mb.Move(from, back, Quaternion.Euler(-8f, 0f, 0f), Vector3.zero);
            }
            else if (style == Classic)
            {
                // turned front legs, square back posts, a domed padded seat and a padded back in a frame with a raised crest
                float seat = 0.04f;
                Box(mb, new Vector3(0f, seatH - seat * 0.5f - 0.04f, 0f), new Vector3(s.x, seat + 0.08f, s.z), Wood, 0.01f); // the seat's rail
                Soft(mb, new Vector3(0f, seatH + 0.015f, 0.01f), new Vector3(s.x - 0.01f, 0.05f, s.z - 0.03f), Fabric, 0.022f, 0.014f);
                foreach (float x in new[] { lx, -lx })
                {
                    Turned(mb, new Vector3(x, 0f, lz), leg * 0.5f, seatH - seat - 0.08f, Wood, (0f, 0.6f), (0.05f, 0.75f), (0.12f, 0.5f), (0.5f, 0.7f), (0.62f, 0.85f), (0.7f, 0.6f), (1f, 0.75f));
                    float post = s.y - 0.04f;
                    Box(mb, new Vector3(x, post * 0.5f, -lz), new Vector3(leg, post, leg), Wood, 0.005f);
                    Lathe(mb, new Vector3(x, post, -lz), Wood, 8, (0f, leg * 0.45f), (0.015f, leg * 0.55f), (0.04f, leg * 0.2f));
                }
                float top = s.y - 0.03f, rail = Mathf.Min(0.08f, (s.y - seatH) * 0.2f), low = seatH + 0.1f, high = top - rail;
                Box(mb, new Vector3(0f, top - rail * 0.5f, -lz), new Vector3(lx * 2f - leg, rail, leg * 0.8f), Wood, 0.01f);
                Box(mb, new Vector3(0f, top + 0.014f, -lz), new Vector3((lx * 2f - leg) * 0.45f, 0.03f, leg * 0.7f), Wood, 0.01f); // the crest
                Box(mb, new Vector3(0f, low - 0.02f, -lz), new Vector3(lx * 2f - leg, 0.035f, leg * 0.7f), Wood, 0.005f);
                Soft(mb, new Vector3(0f, (low + high) * 0.5f, -lz + 0.01f), new Vector3(lx * 2f - leg - 0.02f, high - low - 0.02f, 0.04f), Fabric, 0.016f, 0.01f);
                Box(mb, new Vector3(lx, 0.16f, 0f), new Vector3(0.02f, 0.03f, lz * 2f - leg), Wood, 0.004f);
                Box(mb, new Vector3(-lx, 0.16f, 0f), new Vector3(0.02f, 0.03f, lz * 2f - leg), Wood, 0.004f);
            }
            else
            {
                // a rounded wooden seat on splayed round legs, a spindle back under a curved, rounded top rail
                float seat = 0.035f;
                Rounded(mb, new Vector3(0f, seatH - seat, 0f), s.x, s.z, seat, 0.06f, 0.01f, Wood);
                foreach (var (x, z) in Corners(lx - 0.02f, lz - 0.02f)) Splayed(mb, new Vector3(x, seatH - seat, z), new Vector3(x, 0f, z), leg * 0.5f, leg * 0.35f, 5f, Wood);
                float top = s.y - 0.03f, back = -s.z * 0.5f + 0.05f;
                for (int i = 0; i < 5; i++)
                {
                    float x = (i - 2) * (s.x - 0.1f) / 4f;
                    Lathe(mb, new Vector3(x, seatH, back), Wood, 6, (0f, 0.009f), (top - seatH, 0.007f));
                }
                Box(mb, new Vector3(0f, top, back), new Vector3(s.x + 0.02f, 0.06f, 0.03f), Wood, 0.014f); // the top rail, rounded
                Soft(mb, new Vector3(0f, seatH + 0.012f, 0.02f), new Vector3(s.x - 0.08f, 0.025f, s.z - 0.12f), Detail, 0.012f, 0.006f); // a seat pad
            }
        }

        static void Sofa(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            float legH = style == Modern ? 0.05f : style == Classic ? 0.1f : 0.16f;
            float armW = style == Scandinavian ? Mathf.Clamp(s.x * 0.06f, 0.08f, 0.14f) : Mathf.Clamp(s.x * 0.09f, 0.12f, 0.22f);
            float backD = Mathf.Clamp(s.z * 0.2f, 0.14f, 0.22f);
            float baseTop = legH + Mathf.Min(0.18f, s.y * 0.22f), seatTop = Mathf.Min(s.y * 0.52f, baseTop + 0.18f), armTop = Mathf.Min(s.y * 0.74f, seatTop + 0.2f);
            if (style == Scandinavian)
                Box(mb, new Vector3(0f, legH + 0.03f, 0f), new Vector3(s.x, 0.06f, s.z), Wood, 0.012f); // a wooden frame under it all
            Soft(mb, new Vector3(0f, (legH + baseTop) * 0.5f + (style == Scandinavian ? 0.03f : 0f), 0f), new Vector3(s.x - (style == Scandinavian ? 0.02f : 0f), baseTop - legH - (style == Scandinavian ? 0.06f : 0f), s.z), Fabric, 0.025f, 0.004f, 0f, 3); // the base
            Soft(mb, new Vector3(0f, (baseTop + s.y) * 0.5f, -s.z * 0.5f + backD * 0.5f), new Vector3(s.x, s.y - baseTop, backD), Fabric, 0.045f, 0.01f, 0f, 3); // the back
            foreach (float side in new[] { -1f, 1f })
            {
                float ax = side * (s.x * 0.5f - armW * 0.5f);
                if (style == Classic)
                {
                    // a rolled arm: a soft block and a roll over it, flaring out a little
                    Soft(mb, new Vector3(ax, (baseTop + armTop - 0.06f) * 0.5f, 0.01f), new Vector3(armW, armTop - baseTop - 0.06f, s.z - 0.02f), Fabric, 0.03f, 0.006f, 0f, 3);
                    Soft(mb, new Vector3(ax + side * 0.015f, armTop - 0.06f, 0.015f), new Vector3(armW + 0.05f, 0.14f, s.z - 0.01f), Fabric, 0.065f, 0.006f);
                }
                else Soft(mb, new Vector3(ax, (baseTop + armTop) * 0.5f, 0.01f), new Vector3(armW, armTop - baseTop, s.z - 0.02f), Fabric, style == Modern ? 0.02f : armW * 0.4f, 0.006f);
            }
            int n = Mathf.Clamp(Mathf.RoundToInt((s.x - armW * 2f) / 0.65f), 1, 3);
            float inner = s.x - armW * 2f, w = inner / n, cushionD = s.z - backD - 0.02f;
            for (int i = 0; i < n; i++)
            {
                float x = -inner * 0.5f + w * (i + 0.5f);
                Soft(mb, new Vector3(x, (baseTop + seatTop) * 0.5f, s.z * 0.5f - cushionD * 0.5f - 0.01f), new Vector3(w - 0.01f, seatTop - baseTop, cushionD), Fabric, 0.04f, 0.018f); // seat cushions
                int from = mb.VertexCount;
                var at = new Vector3(x, (seatTop + s.y - 0.03f) * 0.5f, -s.z * 0.5f + backD + 0.075f);
                Soft(mb, at, new Vector3(w - 0.014f, s.y - 0.03f - seatTop, 0.15f), Fabric, 0.05f, 0.025f); // back cushions, leaning back
                mb.Move(from, at, Quaternion.Euler(-7f, 0f, 0f), Vector3.zero);
            }
            // two throw pillows, a little turned (one, in the middle, on a narrow seat)
            foreach (float side in inner > 1.1f ? new[] { -1f, 1f } : new[] { 0f })
            {
                int from = mb.VertexCount;
                var at = new Vector3(side * (inner * 0.5f - 0.24f), Mathf.Min(seatTop + 0.2f, s.y - 0.25f), -s.z * 0.5f + backD + 0.22f);
                float pw = Mathf.Min(0.42f, inner * 0.5f); // smaller on an armchair
                Soft(mb, at, new Vector3(pw, pw * 0.95f, 0.1f), side <= 0f ? Accent : Detail, 0.045f, 0.035f, 0f, 5);
                mb.Move(from, at, Quaternion.Euler(-14f, (side == 0f ? 1f : side) * (8f + (float)rnd.NextDouble() * 6f), side * -7f), Vector3.zero);
            }
            foreach (var (x, z) in Corners(s.x * 0.5f - 0.08f, s.z * 0.5f - 0.08f))
                if (style == Modern) Box(mb, new Vector3(x, legH * 0.5f, z), new Vector3(0.03f, legH, 0.03f), Metal, 0.002f); // short metal feet
                else if (style == Classic) Lathe(mb, new Vector3(x, 0f, z), Wood, 10, (0f, 0.022f), (0.03f, 0.03f), (legH * 0.6f, 0.03f), (legH, 0.036f)); // turned bun feet
                else Splayed(mb, new Vector3(x, legH, z), new Vector3(x, 0f, z), 0.022f, 0.013f, 8f, Wood); // tall tapered legs
        }

        static void Bed(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            float legH = style == Scandinavian ? 0.16f : 0.08f, frameTop = Mathf.Min(style == Modern ? 0.28f : 0.34f, s.y * 0.33f), mattress = 0.2f, head = 0.07f;
            float matW = s.x - 0.08f, matD = s.z - head - 0.06f, mz = (head + 0.02f) * 0.5f, mTop = frameTop + mattress;
            float hz = -s.z * 0.5f + head * 0.5f;
            if (style == Modern)
            {
                // a low platform, its legs set far in (it seems to float), and a wide flat headboard
                Box(mb, new Vector3(0f, (legH + frameTop) * 0.5f, mz), new Vector3(s.x, frameTop - legH, s.z - head), Wood, 0.006f);
                foreach (var (x, z) in Corners(s.x * 0.5f - 0.2f, (s.z - head) * 0.5f - 0.2f)) Box(mb, new Vector3(x, legH * 0.5f, z + mz), new Vector3(0.05f, legH, 0.05f), Metal, 0.003f);
                Box(mb, new Vector3(0f, s.y * 0.5f + 0.02f, hz), new Vector3(s.x + 0.08f, s.y - 0.04f, head), Wood, 0.006f);
                Soft(mb, new Vector3(0f, (mTop + s.y) * 0.5f, hz + head * 0.5f + 0.02f), new Vector3(s.x - 0.04f, s.y - mTop - 0.12f, 0.04f), Fabric, 0.015f, 0.006f);
            }
            else if (style == Classic)
            {
                // a frame with four turned posts and finials, a low footboard, a headboard of padded panels in it
                float post = 0.07f;
                Box(mb, new Vector3(0f, (legH + frameTop) * 0.5f, mz), new Vector3(s.x, frameTop - legH, s.z - head), Wood, 0.01f);
                float px = s.x * 0.5f, pzh = hz, pzf = s.z * 0.5f - post * 0.5f;
                foreach (float x in new[] { -px, px })
                {
                    foreach (var (z, h) in new[] { (pzh, s.y - 0.13f), (pzf, frameTop + 0.32f) })
                    {
                        Box(mb, new Vector3(x, h * 0.5f, z), new Vector3(post, h, post), Wood, 0.008f);
                        Lathe(mb, new Vector3(x, h, z), Wood, 10, (0f, post * 0.42f), (0.02f, post * 0.3f), (0.06f, post * 0.48f), (0.1f, post * 0.3f), (0.13f, post * 0.08f));
                    }
                }
                Box(mb, new Vector3(0f, s.y - 0.19f, hz), new Vector3(s.x, 0.09f, head * 0.8f), Wood, 0.015f);
                Box(mb, new Vector3(0f, (frameTop + s.y - 0.15f) * 0.5f, hz - 0.01f), new Vector3(s.x - post, s.y - frameTop - 0.15f, head * 0.5f), Wood, 0.006f);
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        float pw = (s.x - post - 0.08f) / 3f, ph = (s.y - mTop - 0.29f) / 2f;
                        Soft(mb, new Vector3((i - 1) * (pw + 0.02f), mTop + 0.03f + ph * (j + 0.5f), hz + head * 0.25f + 0.02f), new Vector3(pw, ph - 0.02f, 0.05f), Fabric, 0.02f, 0.012f, 0f, 3);
                    }
                Box(mb, new Vector3(0f, frameTop + 0.12f, pzf), new Vector3(s.x - post, 0.22f, 0.035f), Wood, 0.008f); // the footboard
            }
            else
            {
                // a light frame on splayed legs and a headboard of upright slats with gaps between
                Box(mb, new Vector3(0f, (legH + frameTop) * 0.5f, mz), new Vector3(s.x, frameTop - legH, s.z - head), Wood, 0.018f);
                foreach (var (x, z) in Corners(s.x * 0.5f - 0.08f, (s.z - head) * 0.5f - 0.08f)) Splayed(mb, new Vector3(x, legH, z + mz), new Vector3(x, 0f, z + mz), 0.028f, 0.018f, 6f, Wood);
                Box(mb, new Vector3(0f, s.y - 0.03f, hz), new Vector3(s.x + 0.04f, 0.06f, head * 0.7f), Wood, 0.025f);
                Box(mb, new Vector3(0f, frameTop + 0.03f, hz), new Vector3(s.x + 0.04f, 0.06f, head * 0.7f), Wood, 0.015f);
                foreach (float x in new[] { -s.x * 0.5f, s.x * 0.5f }) Box(mb, new Vector3(x, s.y * 0.5f, hz), new Vector3(0.05f, s.y, head * 0.7f), Wood, 0.02f);
                int slats = Mathf.Max(5, Mathf.RoundToInt(s.x / 0.14f));
                for (int i = 0; i < slats; i++)
                {
                    float x = -s.x * 0.5f + 0.06f + (s.x - 0.12f) * (i + 0.5f) / slats;
                    Box(mb, new Vector3(x, (frameTop + s.y) * 0.5f, hz), new Vector3((s.x - 0.12f) / slats * 0.55f, s.y - frameTop - 0.1f, 0.02f), Wood, 0.006f);
                }
            }
            Soft(mb, new Vector3(0f, frameTop + mattress * 0.5f, mz + 0.01f), new Vector3(matW, mattress, matD), Accent, 0.045f, 0.01f); // the mattress
            // the duvet over the lower two thirds, hanging over the sides and the foot, in soft folds; its folded edge
            float duvetD = matD * 0.68f, dz = mz + matD * 0.5f - duvetD * 0.5f + 0.03f;
            Soft(mb, new Vector3(0f, mTop - 0.045f, dz), new Vector3(matW + 0.07f, 0.15f, duvetD + 0.05f), Fabric, 0.05f, 0.012f, 0.014f, 7);
            Soft(mb, new Vector3(0f, mTop + 0.035f, dz - duvetD * 0.5f + 0.13f), new Vector3(matW + 0.08f, 0.055f, 0.26f), Fabric, 0.026f, 0.008f, 0.006f);
            if (style != Classic) // a throw across the foot
                Soft(mb, new Vector3(0f, mTop + 0.04f, mz + matD * 0.5f - 0.2f), new Vector3(matW + 0.1f, 0.03f, 0.42f), Detail, 0.014f, 0.004f, 0.004f);
            // two puffy pillows against the headboard, a little turned
            bool one = s.x < 1.3f;
            foreach (float side in one ? new[] { 0f } : new[] { -1f, 1f })
            {
                int from = mb.VertexCount;
                var at = new Vector3(side * matW * 0.25f, mTop + 0.1f, -s.z * 0.5f + head + 0.25f);
                // M10.5a: fuller and rounder, on a finer grid (a thin one's edges caught the light)
                Soft(mb, at, new Vector3(Mathf.Min(0.7f, matW * (one ? 0.75f : 0.44f)), 0.14f, 0.42f), Accent, 0.065f, 0.03f, 0f, 7);
                mb.Move(from, at, Quaternion.Euler(-16f, side * (2f + (float)rnd.NextDouble() * 4f), side * 2f), Vector3.zero);
            }
        }

        static void Wardrobe(MeshBuilder mb, Vector3 s, int style)
        {
            float side = 0.02f, gap = 0.008f, thick = 0.022f;
            float bottom = style == Scandinavian ? 0.16f : 0.09f, cornice = style == Classic ? 0.09f : style == Modern ? 0f : 0.03f;
            float body = s.z - 0.03f, front = body * 0.5f;
            // the carcass, and under it a plinth set back, bun feet or splayed legs
            if (style == Scandinavian)
            {
                Box(mb, new Vector3(0f, (bottom + s.y) * 0.5f, 0f), new Vector3(s.x, s.y - bottom, body), Wood, 0.022f);
                foreach (var (x, z) in Corners(s.x * 0.5f - 0.07f, body * 0.5f - 0.07f)) Splayed(mb, new Vector3(x, bottom, z), new Vector3(x, 0f, z), 0.024f, 0.015f, 5f, Wood);
            }
            else
            {
                Box(mb, new Vector3(0f, (bottom + s.y - cornice) * 0.5f, 0f), new Vector3(s.x, s.y - cornice - bottom, body), Wood, 0.006f);
                if (style == Modern) Box(mb, new Vector3(0f, bottom * 0.5f, -0.02f), new Vector3(s.x - 0.08f, bottom, body - 0.08f), Metal, 0.003f);
                else
                {
                    Box(mb, new Vector3(0f, bottom - 0.02f, 0.005f), new Vector3(s.x + 0.02f, 0.04f, body + 0.01f), Wood, 0.01f); // the base moulding
                    foreach (var (x, z) in Corners(s.x * 0.5f - 0.06f, body * 0.5f - 0.06f))
                        Lathe(mb, new Vector3(x, 0f, z), Wood, 10, (0f, 0.03f), (0.02f, 0.045f), (0.05f, 0.04f), (0.07f, 0.03f));
                }
            }
            if (style == Classic) // the cornice: three steps out, the top one the widest
                for (int k = 0; k < 3; k++)
                {
                    float h = cornice / 3f, out_ = 0.01f + k * 0.012f;
                    Box(mb, new Vector3(0f, s.y - cornice + h * (k + 0.5f), out_ * 0.5f), new Vector3(s.x + out_ * 2f, h, body + out_), Wood, 0.006f);
                }
            else if (style == Scandinavian) Box(mb, new Vector3(0f, s.y - cornice * 0.5f, 0.004f), new Vector3(s.x + 0.012f, cornice, body + 0.008f), Wood, 0.012f);
            int doors = s.x > 1.5f ? 3 : 2;
            float inner = s.x - side * 2f, w = inner / doors, y0 = bottom + 0.012f, y1 = s.y - cornice - 0.012f, dz = front + thick * 0.5f;
            for (int i = 0; i < doors; i++)
            {
                float x = -inner * 0.5f + w * (i + 0.5f), dh = y1 - y0, dw = w - gap;
                // doors stand out of the carcass by their thickness, their eased edges and the gaps between them showing the joints
                Box(mb, new Vector3(x, (y0 + y1) * 0.5f, dz), new Vector3(dw, dh, thick), Wood, style == Scandinavian ? 0.008f : 0.005f);
                if (style == Classic)
                {
                    // a frame of stiles and rails round two raised panels
                    float st = Mathf.Min(0.08f, dw * 0.16f), fz = dz + thick * 0.5f + 0.004f;
                    foreach (float sx in new[] { -1f, 1f }) Box(mb, new Vector3(x + sx * (dw * 0.5f - st * 0.5f), (y0 + y1) * 0.5f, fz), new Vector3(st, dh, 0.012f), Wood, 0.004f);
                    float mid = y0 + dh * 0.42f;
                    foreach (float ry in new[] { y0 + st * 0.5f, mid, y1 - st * 0.5f }) Box(mb, new Vector3(x, ry, fz), new Vector3(dw - st * 2f, st, 0.012f), Wood, 0.004f);
                    foreach (var (py0, py1) in new[] { (y0 + st, mid - st * 0.5f), (mid + st * 0.5f, y1 - st) })
                        Box(mb, new Vector3(x, (py0 + py1) * 0.5f, fz + 0.008f), new Vector3(dw - st * 2f - 0.03f, py1 - py0 - 0.03f, 0.028f), Wood, 0.022f);
                }
                // its handle by the middle line (the two middle doors' meet; an odd door's on its right)
                float hx = x + (i < doors / 2 || doors == 3 && i == 1 ? 1f : -1f) * (dw * 0.5f - (style == Classic ? 0.035f : 0.05f));
                float hy = (y0 + y1) * 0.5f, hz = dz + thick * 0.5f;
                if (style == Modern)
                {
                    Box(mb, new Vector3(hx, hy, hz + 0.03f), new Vector3(0.012f, 0.5f, 0.012f), Metal, 0.004f); // a long bar on two posts
                    foreach (float py in new[] { -0.22f, 0.22f }) Box(mb, new Vector3(hx, hy + py, hz + 0.013f), new Vector3(0.01f, 0.01f, 0.026f), Metal, 0f);
                }
                else if (style == Classic) Lathe(mb, new Vector3(hx, hy, hz), Metal, 8, Forwards, (0f, 0.008f), (0.012f, 0.006f), (0.022f, 0.016f), (0.032f, 0.012f), (0.034f, 0f)); // a brass knob
                else Lathe(mb, new Vector3(hx, hy, hz), Wood, 8, Forwards, (0f, 0.012f), (0.02f, 0.016f), (0.03f, 0.012f), (0.032f, 0f)); // a round wooden knob
            }
        }

        static void Bookcase(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            float t = style == Modern ? 0.018f : 0.024f, plinth = style == Scandinavian ? 0.14f : 0.07f, crown = style == Classic ? 0.07f : 0f;
            float sideBevel = style == Scandinavian ? 0.01f : 0.003f;
            Box(mb, new Vector3(-s.x * 0.5f + t * 0.5f, s.y * 0.5f, 0f), new Vector3(t, s.y, s.z), Wood, sideBevel);
            Box(mb, new Vector3(s.x * 0.5f - t * 0.5f, s.y * 0.5f, 0f), new Vector3(t, s.y, s.z), Wood, sideBevel);
            Box(mb, new Vector3(0f, s.y * 0.5f, -s.z * 0.5f + 0.004f), new Vector3(s.x - t * 2f, s.y, 0.008f), Wood, 0f); // the back
            float topY = s.y - crown;
            Box(mb, new Vector3(0f, topY - t * 0.5f, 0.003f), new Vector3(s.x, t, s.z + 0.006f), Wood, style == Scandinavian ? 0.01f : 0.003f);
            if (style == Classic)
            {
                for (int k = 0; k < 3; k++) // the crown, stepping out
                {
                    float h = crown / 3f, o = 0.008f + k * 0.012f;
                    Box(mb, new Vector3(0f, topY + h * (k + 0.5f), o * 0.5f), new Vector3(s.x + o * 2f, h, s.z + o), Wood, 0.005f);
                }
                foreach (float x in new[] { -1f, 1f }) // pilasters on the sides' fronts
                    Box(mb, new Vector3(x * (s.x * 0.5f - t * 0.5f), (plinth + topY) * 0.5f, s.z * 0.5f + 0.006f), new Vector3(t + 0.016f, topY - plinth, 0.012f), Wood, 0.004f);
                Box(mb, new Vector3(0f, plinth * 0.5f, 0.012f), new Vector3(s.x + 0.02f, plinth, s.z + 0.012f), Wood, 0.008f);
            }
            else if (style == Modern) Box(mb, new Vector3(0f, plinth * 0.5f, -0.01f), new Vector3(s.x - t * 2f - 0.02f, plinth, s.z - 0.05f), Metal, 0.002f); // a plinth set back
            else
            {
                Box(mb, new Vector3(0f, plinth - t * 0.5f, 0f), new Vector3(s.x - t * 2f, t, s.z - 0.01f), Wood, 0.004f);
                foreach (var (x, z) in Corners(s.x * 0.5f - 0.05f, s.z * 0.5f - 0.05f)) Splayed(mb, new Vector3(x, plinth - t, z), new Vector3(x, 0f, z), 0.022f, 0.014f, 4f, Wood);
            }
            int shelves = Mathf.Max(1, Mathf.FloorToInt((topY - t - plinth) / 0.34f));
            float step = (topY - t - plinth) / shelves, inner = s.x - t * 2f;
            for (int i = 0; i <= shelves; i++)
            {
                float y = plinth + i * step;
                if (i > 0 && i < shelves) Box(mb, new Vector3(0f, y, 0.005f), new Vector3(inner, t, s.z - 0.02f), Wood, 0.003f);
                if (i == shelves) break;
                Books(mb, rnd, -inner * 0.5f + 0.008f, inner * 0.5f - 0.008f, y + t * 0.5f, step - t - 0.02f, s.z);
            }
        }

        // a shelf's books: runs of a series (one colour, about one height), a lying stack now and then, a gap, an ornament, a
        // book leaning at a run's end
        static readonly int[] covers = { Accent, Fabric, Detail, Wood, Detail, Accent };

        static void Books(MeshBuilder mb, System.Random rnd, float x0, float x1, float y, float room, float depth)
        {
            float x = x0;
            float R() => (float)rnd.NextDouble();
            while (x < x1 - 0.03f)
            {
                double pick = rnd.NextDouble();
                if (pick < 0.1) { x += 0.05f + R() * 0.12f; continue; } // a gap
                if (pick < 0.2 && x1 - x > 0.2f)
                {
                    // two to four lying flat, the largest at the bottom
                    float bw = 0.15f + R() * 0.07f, at = y, bd = Mathf.Min(depth - 0.06f, 0.16f + R() * 0.04f);
                    int n = 2 + rnd.Next(3);
                    for (int k = 0; k < n; k++)
                    {
                        float bh = 0.022f + R() * 0.02f, kw = bw - k * 0.012f;
                        Box(mb, new Vector3(x + bw * 0.5f, at + bh * 0.5f, depth * 0.5f - bd * 0.5f - 0.03f), new Vector3(kw, bh, bd - k * 0.01f), covers[rnd.Next(covers.Length)], 0.0015f);
                        at += bh;
                    }
                    x += bw + 0.01f;
                    continue;
                }
                if (pick < 0.25 && x1 - x > 0.12f)
                {
                    // a small vase
                    float r = 0.035f + R() * 0.02f, h = Mathf.Min(room * 0.85f, 0.12f + R() * 0.1f);
                    Lathe(mb, new Vector3(x + r + 0.01f, y, depth * 0.5f - 0.1f), Accent, 10, (0f, r * 0.6f), (h * 0.35f, r), (h * 0.8f, r * 0.45f), (h, r * 0.55f));
                    x += r * 2f + 0.03f;
                    continue;
                }
                // a series
                int series = 3 + rnd.Next(5), cover = covers[rnd.Next(covers.Length)];
                float sh = room * (0.6f + R() * 0.36f), sw = 0.018f + R() * 0.03f, sd = Mathf.Min(depth - 0.06f, 0.15f + R() * 0.07f);
                for (int k = 0; k < series && x < x1 - 0.03f; k++)
                {
                    float bw = sw * (0.85f + R() * 0.3f), bh = Mathf.Min(room, sh * (0.94f + R() * 0.08f));
                    if (x + bw > x1) break;
                    Box(mb, new Vector3(x + bw * 0.5f, y + bh * 0.5f, depth * 0.5f - sd * 0.5f - 0.03f), new Vector3(bw, bh, sd), rnd.NextDouble() < 0.15 ? covers[rnd.Next(covers.Length)] : cover, 0f);
                    x += bw + 0.0015f;
                }
                if (rnd.NextDouble() < 0.25 && x < x1 - 0.12f)
                {
                    // one leaning on the run, turned about its bottom edge
                    float bw = 0.025f, bh = Mathf.Min(room * 0.95f, sh), lean = 14f + R() * 8f;
                    int from = mb.VertexCount;
                    Box(mb, new Vector3(x + bw * 0.5f, y + bh * 0.5f, depth * 0.5f - sd * 0.5f - 0.03f), new Vector3(bw, bh, sd), covers[rnd.Next(covers.Length)], 0f);
                    mb.Move(from, new Vector3(x + bw, y, 0f), Quaternion.Euler(0f, 0f, -lean), Vector3.zero);
                    x += bh * Mathf.Sin(lean * Mathf.Deg2Rad) + bw + 0.01f;
                }
            }
        }

        // ------------------------------------------------------------------ M9.8: the catalogue

        // a low shelf between a table's legs (a coffee table, a console)
        static void Shelf(MeshBuilder mb, Vector3 s, int style, float y)
        {
            float inset = style == Modern ? 0.07f : style == Classic ? 0.1f : 0.12f;
            Box(mb, new Vector3(0f, y, 0f), new Vector3(s.x - inset * 2f, 0.02f, s.z - inset * 2f), Wood, 0.004f);
        }

        /// <summary>
        /// A cabinet of any kind: its carcass on a base (Modern: a plinth set back; Classic: a moulded plinth; Scandinavian:
        /// splayed legs; none hanging on a wall), its top (<paramref name="topSlot"/>, its front over the fronts by
        /// <paramref name="overhang"/>), its fronts in rows from the bottom: each row a share of the height, its columns,
        /// drawers or doors (each with its style's handle).
        /// </summary>
        static void Case(MeshBuilder mb, Vector3 s, int style, bool onFloor, int topSlot, float topThick, float overhang, params (float share, int columns, bool drawers)[] rows)
        {
            const float front = 0.02f, gap = 0.014f; // M10.5a: a reveal wide enough to see between dark fronts
            float baseH = !onFloor ? 0f : style == Scandinavian ? Mathf.Min(0.16f, s.y * 0.2f) : style == Classic ? 0.08f : 0.07f;
            float top = s.y - topThick, body = s.z - overhang - front, zBack = -s.z * 0.5f, zFront = zBack + body;
            float w = s.x - (overhang > 0f ? 0.02f : 0f), bevel = style == Scandinavian ? 0.012f : 0.004f;
            Box(mb, new Vector3(0f, (baseH + top) * 0.5f, zBack + body * 0.5f), new Vector3(w, top - baseH, body), Wood, bevel);
            if (onFloor)
            {
                if (style == Modern) Box(mb, new Vector3(0f, baseH * 0.5f, zBack + body * 0.5f - 0.03f), new Vector3(w - 0.04f, baseH, body - 0.06f), Metal, 0.002f);
                else if (style == Classic) Box(mb, new Vector3(0f, baseH * 0.5f, zBack + body * 0.5f + 0.008f), new Vector3(w + 0.016f, baseH, body + 0.016f), Wood, 0.012f);
                else foreach (var (x, z) in Corners(w * 0.5f - 0.05f, body * 0.5f - 0.05f)) Splayed(mb, new Vector3(x, baseH, zBack + body * 0.5f + z), new Vector3(x, 0f, zBack + body * 0.5f + z), 0.022f, 0.014f, 5f, Wood);
            }
            if (topThick > 0f)
            {
                if (style == Scandinavian && topSlot == Wood) Rounded(mb, new Vector3(0f, top, 0f), s.x, s.z, topThick, 0.03f, 0.008f, topSlot);
                else Box(mb, new Vector3(0f, top + topThick * 0.5f, 0f), new Vector3(s.x, topThick, s.z), topSlot, style == Classic ? 0.008f : 0.003f);
                if (style == Classic && topSlot == Wood) Box(mb, new Vector3(0f, top - 0.008f, 0f), new Vector3(s.x - 0.02f, 0.016f, s.z - 0.02f), Wood, 0.005f); // its moulded lip
            }
            // the fronts
            float x0 = -w * 0.5f + 0.015f, x1 = w * 0.5f - 0.015f, y = baseH + 0.01f, height = top - (topThick > 0f ? 0.01f : 0.02f) - y;
            float total = 0f;
            foreach (var r in rows) total += r.share;
            foreach (var (share, columns, drawers) in rows)
            {
                float h = height * share / total, cw = (x1 - x0) / columns;
                for (int c = 0; c < columns; c++)
                {
                    float cx = x0 + cw * (c + 0.5f);
                    int side = columns == 1 ? 1 : c < columns / 2 ? 1 : -1; // a door's handle by its meeting edge
                    Front(mb, cx, y + h * 0.5f, cw - gap, h - gap, zFront, style, drawers, side);
                }
                y += h;
            }
        }

        // a door or a drawer's front on the plane z, its style's detail, its handle
        static void Front(MeshBuilder mb, float x, float y, float w, float h, float z, int style, bool drawer, int side)
        {
            const float thick = 0.02f;
            Box(mb, new Vector3(x, y, z + thick * 0.5f), new Vector3(w, h, thick), Wood, style == Scandinavian ? 0.008f : 0.007f); // M10.5a: edges that catch the light
            float fz = z + thick;
            if (style == Classic && w > 0.12f && h > 0.1f)
            {
                float st = Mathf.Min(0.06f, Mathf.Min(w, h) * 0.2f);
                Box(mb, new Vector3(x, y, fz + 0.008f), new Vector3(w - st * 2f, h - st * 2f, 0.016f), Wood, 0.012f); // a raised field
                fz += 0.016f;
            }
            var at = drawer ? new Vector3(x, y, fz) : new Vector3(x + side * (w * 0.5f - 0.04f), y + (h > 0.9f ? 0f : h * 0.25f), fz);
            if (style == Modern)
            {
                float len = drawer ? Mathf.Min(0.3f, w * 0.5f) : Mathf.Min(0.3f, h * 0.4f);
                var along = drawer ? new Vector3(len, 0.018f, 0.016f) : new Vector3(0.018f, len, 0.016f); // M10.5a: a bar seen on dark wood
                Box(mb, at + new Vector3(0f, 0f, 0.03f), along, Metal, 0.005f);
                var post = drawer ? Vector3.right : Vector3.up;
                foreach (float k in new[] { -0.42f, 0.42f }) Box(mb, at + post * len * k + new Vector3(0f, 0f, 0.012f), new Vector3(0.009f, 0.009f, 0.024f), Metal, 0f);
            }
            else if (style == Classic) Lathe(mb, at, Metal, 8, Forwards, (0f, 0.008f), (0.012f, 0.006f), (0.022f, 0.016f), (0.032f, 0.012f), (0.034f, 0f));
            else Lathe(mb, at, Wood, 8, Forwards, (0f, 0.012f), (0.02f, 0.016f), (0.03f, 0.012f), (0.032f, 0f));
        }

        // base cabinets facing the front under a worktop that runs on over the back, where stools go
        static void Island(MeshBuilder mb, Vector3 s, int style)
        {
            const float work = 0.04f, seat = 0.3f;
            int n = Mathf.Max(1, Mathf.RoundToInt(s.x / 0.6f));
            int from = mb.VertexCount;
            Case(mb, new Vector3(s.x - 0.06f, s.y - work, s.z - seat), style, true, Wood, 0f, 0f, (0.78f, n, false), (0.22f, n, true));
            mb.Move(from, Vector3.zero, Quaternion.identity, new Vector3(0f, 0f, seat * 0.5f));
            Box(mb, new Vector3(0f, s.y - work * 0.5f, 0f), new Vector3(s.x, work, s.z), Accent, 0.004f);
            if (style == Classic) foreach (float x in new[] { -1f, 1f }) Turned(mb, new Vector3(x * (s.x * 0.5f - 0.08f), 0f, -s.z * 0.5f + 0.06f), 0.035f, s.y - work, Wood, (0f, 0.8f), (0.1f, 1f), (0.2f, 0.65f), (0.75f, 0.8f), (0.85f, 1f), (1f, 1f));
            else if (style == Modern) Box(mb, new Vector3(s.x * 0.5f - 0.02f, (s.y - work) * 0.5f, -s.z * 0.5f + seat * 0.5f), new Vector3(0.04f, s.y - work, seat), Accent, 0.003f); // a waterfall end
        }

        // a table with a pedestal of three drawers under its right end
        static void Desk(MeshBuilder mb, Vector3 s, int style)
        {
            Table(mb, s, style);
            float pw = Mathf.Min(0.45f, s.x * 0.32f), top = style == Modern ? 0.03f : 0.05f;
            int from = mb.VertexCount;
            Case(mb, new Vector3(pw, s.y - top - 0.02f, s.z - 0.12f), style, true, Wood, 0f, 0f, (0.4f, 1, true), (0.3f, 1, true), (0.3f, 1, true));
            mb.Move(from, Vector3.zero, Quaternion.identity, new Vector3(s.x * 0.5f - pw * 0.5f - 0.06f, 0f, 0f));
        }

        // five castored arms, a gas column, a padded seat and back on a spine, arm rests
        static void OfficeChair(MeshBuilder mb, Vector3 s, int style)
        {
            float seatH = Mathf.Min(0.48f, s.y * 0.46f), r = Mathf.Min(s.x, s.z) * 0.45f;
            int metal = style == Classic ? Wood : Metal;
            for (int i = 0; i < 5; i++)
            {
                int from = mb.VertexCount;
                Box(mb, new Vector3(0f, 0.08f, r * 0.5f), new Vector3(0.045f, 0.03f, r), metal, 0.008f);
                Lathe(mb, new Vector3(0f, 0f, r - 0.02f), Metal, 8, (0f, 0.02f), (0.025f, 0.028f), (0.05f, 0.02f), (0.065f, 0.008f)); // a caster
                mb.Move(from, Vector3.zero, Quaternion.Euler(0f, i * 72f, 0f), Vector3.zero);
            }
            Lathe(mb, new Vector3(0f, 0.06f, 0f), metal, 10, (0f, 0.045f), (0.05f, 0.04f), (0.06f, 0.025f), (seatH - 0.1f, 0.022f));
            Box(mb, new Vector3(0f, seatH - 0.07f, 0f), new Vector3(0.22f, 0.03f, 0.25f), Metal, 0.006f);
            Soft(mb, new Vector3(0f, seatH - 0.02f, 0.02f), new Vector3(s.x * 0.8f, 0.08f, s.z * 0.75f), Fabric, 0.035f, 0.014f);
            float backTop = style == Classic ? s.y - 0.025f : s.y - 0.08f, backLow = seatH + 0.12f;
            Box(mb, new Vector3(0f, (seatH + backLow) * 0.5f, -s.z * 0.32f), new Vector3(0.06f, backLow - seatH + 0.06f, 0.025f), Metal, 0.006f); // the spine
            int fromBack = mb.VertexCount;
            var at = new Vector3(0f, (backLow + backTop) * 0.5f, -s.z * 0.34f);
            Soft(mb, at, new Vector3(s.x * (style == Classic ? 0.78f : 0.7f), backTop - backLow, 0.07f), Fabric, 0.03f, 0.016f);
            mb.Move(fromBack, at, Quaternion.Euler(-8f, 0f, 0f), Vector3.zero);
            if (style != Scandinavian)
                foreach (float x in new[] { -1f, 1f })
                {
                    Box(mb, new Vector3(x * s.x * 0.42f, seatH + 0.08f, 0f), new Vector3(0.025f, 0.18f, 0.03f), Metal, 0.006f);
                    Soft(mb, new Vector3(x * s.x * 0.42f, seatH + 0.18f, 0.02f), new Vector3(0.06f, 0.03f, 0.26f), style == Classic ? Wood : Fabric, 0.012f, 0.004f, 0f, 3);
                }
        }

        // shelves on a wall (their backs at its face), on brackets or between two sides, a few books and a vase on them
        static void WallShelf(MeshBuilder mb, Vector3 s, int style, System.Random rnd)
        {
            int shelves = Mathf.Max(1, Mathf.RoundToInt(s.y / 0.3f));
            float under = style == Scandinavian ? 0f : 0.14f; // the brackets under the lowest
            float t = style == Modern ? 0.025f : 0.022f, step = (s.y - t - under) / Mathf.Max(1, shelves - 1);
            if (style == Scandinavian) foreach (float x in new[] { -1f, 1f }) Box(mb, new Vector3(x * (s.x * 0.5f - 0.01f), s.y * 0.5f, 0f), new Vector3(0.02f, s.y, s.z), Wood, 0.008f);
            for (int i = 0; i < shelves; i++)
            {
                float y = under + (shelves == 1 ? 0f : i * step);
                Box(mb, new Vector3(0f, y + t * 0.5f, 0f), new Vector3(s.x, t, s.z), Wood, style == Scandinavian ? 0.008f : 0.003f);
                if (style != Scandinavian)
                    foreach (float x in new[] { -1f, 1f })
                    {
                        if (style == Modern) Box(mb, new Vector3(x * s.x * 0.35f, y - 0.07f, -s.z * 0.5f + 0.01f), new Vector3(0.02f, 0.14f, 0.02f), Metal, 0.002f);
                        else Box(mb, new Vector3(x * s.x * 0.35f, y - 0.07f, -s.z * 0.5f + s.z * 0.3f), new Vector3(0.022f, 0.14f, s.z * 0.6f), Wood, 0.008f); // a bracket
                    }
                if (i < shelves - 1) Books(mb, rnd, -s.x * 0.5f + 0.04f, s.x * 0.5f - 0.04f, y + t, Mathf.Min(0.26f, step - t - 0.02f), s.z + 0.04f);
            }
        }

        // a vanity cabinet, a basin on its top and a tap
        static void Sink(MeshBuilder mb, Vector3 s, int style)
        {
            float basinH = 0.14f, top = s.y - 0.25f; // the tap's lever at the top
            Case(mb, new Vector3(s.x, top, s.z), style, true, Accent, 0.03f, 0.01f, (1f, s.x > 0.6f ? 2 : 1, false));
            float bw = Mathf.Min(0.5f, s.x * 0.75f), bd = Mathf.Min(0.36f, s.z * 0.78f);
            if (style == Classic) Lathe(mb, new Vector3(0f, top, 0.03f), Accent, 14, (0f, bd * 0.32f), (basinH * 0.4f, bd * 0.48f), (basinH * 0.85f, bd * 0.52f), (basinH * 0.9f, bd * 0.5f));
            else
            {
                // M10.5a: a hollow basin (its floor and four walls, as the bath's), its inside in shade
                float wall = 0.025f, bh = basinH * 0.9f, rr = style == Scandinavian ? 0.012f : 0.006f;
                var c0 = new Vector3(0f, top, 0.03f);
                Soft(mb, c0 + new Vector3(0f, 0.015f, 0f), new Vector3(bw, 0.03f, bd), Accent, rr, 0f, 0f, 3);
                Soft(mb, c0 + new Vector3(0f, bh * 0.5f, bd * 0.5f - wall * 0.5f), new Vector3(bw, bh, wall), Accent, rr, 0.002f, 0f, 3);
                Soft(mb, c0 + new Vector3(0f, bh * 0.5f, -bd * 0.5f + wall * 0.5f), new Vector3(bw, bh, wall), Accent, rr, 0.002f, 0f, 3);
                Soft(mb, c0 + new Vector3(bw * 0.5f - wall * 0.5f, bh * 0.5f, 0f), new Vector3(wall, bh, bd - wall * 2f + 0.01f), Accent, rr, 0.002f, 0f, 3);
                Soft(mb, c0 + new Vector3(-bw * 0.5f + wall * 0.5f, bh * 0.5f, 0f), new Vector3(wall, bh, bd - wall * 2f + 0.01f), Accent, rr, 0.002f, 0f, 3);
            }
            Lathe(mb, new Vector3(0f, top + (style == Classic ? basinH * 0.05f : 0.03f) + 0.001f, 0.03f), Metal, 10, (0f, 0.02f), (0.002f, 0.02f)); // the drain
            float tz = -s.z * 0.5f + 0.06f;
            Lathe(mb, new Vector3(0f, top, tz), Metal, 10, (0f, 0.025f), (0.02f, 0.016f), (0.2f, 0.013f), (0.22f, 0.016f));
            Box(mb, new Vector3(0f, top + 0.2f, tz + 0.07f), new Vector3(0.022f, 0.022f, 0.15f), Metal, 0.008f); // the spout
            Box(mb, new Vector3(0f, top + 0.235f, tz - 0.005f), new Vector3(0.02f, 0.02f, 0.06f), Metal, 0.006f); // the lever
        }

        // a pan on a pedestal (Modern: hung from the wall), a seat and its lid, a cistern with a button
        static void Toilet(MeshBuilder mb, Vector3 s, int style)
        {
            float seatH = Mathf.Min(0.42f, s.y * 0.55f), cd = Mathf.Min(0.18f, s.z * 0.26f), pan = s.z - cd;
            float pz = -s.z * 0.5f + cd + pan * 0.5f - 0.02f;
            Soft(mb, new Vector3(0f, (seatH - 0.1f) * 0.5f, pz - 0.03f), new Vector3(s.x * (style == Modern ? 0.7f : 0.55f), seatH - 0.1f, pan * 0.6f), Accent, style == Modern ? 0.04f : 0.06f, 0f, 0f, 7); // M10.5a: finer (no bulge: it stands on the floor)
            Soft(mb, new Vector3(0f, seatH - 0.09f, pz), new Vector3(s.x * 0.92f, style == Modern ? 0.2f : 0.14f, pan), Accent, style == Scandinavian ? 0.08f : 0.06f, 0.01f, 0f, 7);
            Soft(mb, new Vector3(0f, seatH - 0.005f, pz + 0.01f), new Vector3(s.x, 0.03f, pan - 0.02f), style == Classic ? Wood : Accent, 0.014f, 0.004f, 0f, 3); // the seat
            float ch = s.y - seatH + 0.03f; // down to the pan
            Soft(mb, new Vector3(0f, s.y - ch * 0.5f, -s.z * 0.5f + cd * 0.5f), new Vector3(s.x * 0.95f, ch, cd), Accent, 0.025f, 0.004f, 0f, 3); // the cistern
            Lathe(mb, new Vector3(0f, s.y, -s.z * 0.5f + cd * 0.5f), Metal, 10, (-0.004f, 0.025f), (0f, 0.025f));
            if (style == Classic) Lathe(mb, new Vector3(s.x * 0.36f, s.y - 0.06f, -s.z * 0.5f + cd + 0.002f), Metal, 8, Forwards, (0f, 0.01f), (0.03f, 0.008f), (0.035f, 0f)); // a lever
        }

        // a tub: four soft walls and a floor (Classic: on four turned feet; Scandinavian: a wooden panel round it), a tap
        static void Bathtub(MeshBuilder mb, Vector3 s, int style)
        {
            float lift = style == Classic ? 0.12f : 0f, wall = 0.07f, h = s.y - lift - 0.16f, r = style == Modern ? 0.02f : 0.035f; // the tap over the rim
            var c = new Vector3(0f, lift, 0f);
            Soft(mb, c + new Vector3(0f, 0.06f, 0f), new Vector3(s.x - 0.04f, 0.12f, s.z - 0.04f), Accent, 0.03f, 0f, 0f, 3); // its floor
            if (style == Scandinavian) // wooden panels on its front and its ends
            {
                Box(mb, new Vector3(0f, (h - 0.04f) * 0.5f, s.z * 0.5f + 0.01f), new Vector3(s.x + 0.04f, h - 0.04f, 0.02f), Wood, 0.006f);
                foreach (float x in new[] { -1f, 1f }) Box(mb, new Vector3(x * (s.x * 0.5f + 0.01f), (h - 0.04f) * 0.5f, 0.01f), new Vector3(0.02f, h - 0.04f, s.z + 0.02f), Wood, 0.006f);
            }
            Soft(mb, c + new Vector3(0f, h * 0.5f, s.z * 0.5f - wall * 0.5f), new Vector3(s.x, h, wall), Accent, r, 0.004f, 0f, 3);
            Soft(mb, c + new Vector3(0f, h * 0.5f, -s.z * 0.5f + wall * 0.5f), new Vector3(s.x, h, wall), Accent, r, 0.004f, 0f, 3);
            Soft(mb, c + new Vector3(s.x * 0.5f - wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, s.z - wall * 2f + 0.01f), Accent, r, 0.004f, 0f, 3);
            Soft(mb, c + new Vector3(-s.x * 0.5f + wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, s.z - wall * 2f + 0.01f), Accent, r, 0.004f, 0f, 3);
            Soft(mb, c + new Vector3(0f, h * 0.55f, 0f), new Vector3(s.x - wall * 2f + 0.01f, 0.01f, s.z - wall * 2f + 0.01f), Glass, 0.004f, 0f, 0f, 3); // the water
            if (style == Classic)
                foreach (var (x, z) in Corners(s.x * 0.5f - 0.14f, s.z * 0.5f - 0.1f))
                    Lathe(mb, new Vector3(x, 0f, z), Metal, 8, (0f, 0.03f), (0.03f, 0.022f), (0.08f, 0.018f), (lift + 0.02f, 0.03f));
            float tx = -s.x * 0.5f + wall * 0.5f;
            Lathe(mb, c + new Vector3(tx, h, 0f), Metal, 10, (0f, 0.02f), (0.15f, 0.013f));
            Box(mb, c + new Vector3(tx + 0.06f, h + 0.14f, 0f), new Vector3(0.12f, 0.02f, 0.02f), Metal, 0.007f);
        }

        // a tray, glass panels on the two open sides (Modern: no frame), a column with its head and mixer on the back
        static void Shower(MeshBuilder mb, Vector3 s, int style)
        {
            float tray = 0.06f, top = s.y - 0.02f;
            Box(mb, new Vector3(0f, tray * 0.5f, 0f), new Vector3(s.x, tray, s.z), Accent, 0.01f);
            Lathe(mb, new Vector3(0f, tray, 0f), Metal, 10, (0f, 0.04f), (0.004f, 0.04f));
            // the panels: the front, and the right side
            Box(mb, new Vector3(0f, (tray + top) * 0.5f, s.z * 0.5f - 0.01f), new Vector3(s.x - 0.02f, top - tray, 0.008f), Glass, 0f);
            Box(mb, new Vector3(s.x * 0.5f - 0.01f, (tray + top) * 0.5f, 0f), new Vector3(0.008f, top - tray, s.z - 0.02f), Glass, 0f);
            // M10.5a: the panels' edges, light strips (the glass alone was hard to see)
            const float edge = 0.012f;
            Box(mb, new Vector3(-s.x * 0.5f + 0.01f + edge * 0.5f, (tray + top) * 0.5f, s.z * 0.5f - 0.01f), new Vector3(edge, top - tray, 0.012f), Metal, 0.002f);
            Box(mb, new Vector3(s.x * 0.5f - 0.01f, (tray + top) * 0.5f, -s.z * 0.5f + 0.01f + edge * 0.5f), new Vector3(0.012f, top - tray, edge), Metal, 0.002f);
            Box(mb, new Vector3(0f, top - edge * 0.5f, s.z * 0.5f - 0.01f), new Vector3(s.x - 0.02f, edge, 0.012f), Metal, 0.002f);
            Box(mb, new Vector3(s.x * 0.5f - 0.01f, top - edge * 0.5f, 0f), new Vector3(0.012f, edge, s.z - 0.02f), Metal, 0.002f);
            int frame = style == Classic ? Metal : Metal;
            float f = style == Modern ? 0f : style == Classic ? 0.03f : 0.02f;
            if (f > 0f)
            {
                Box(mb, new Vector3(0f, top - f * 0.5f, s.z * 0.5f - 0.01f), new Vector3(s.x, f, f), frame, 0.004f);
                Box(mb, new Vector3(s.x * 0.5f - 0.01f, top - f * 0.5f, 0f), new Vector3(f, f, s.z), frame, 0.004f);
                Box(mb, new Vector3(s.x * 0.5f - 0.01f, (tray + top) * 0.5f, s.z * 0.5f - 0.01f), new Vector3(f, top - tray, f), frame, 0.004f);
                Box(mb, new Vector3(-s.x * 0.5f + 0.01f, (tray + top) * 0.5f, s.z * 0.5f - 0.01f), new Vector3(f, top - tray, f), frame, 0.004f);
                if (style == Classic) Box(mb, new Vector3(0f, tray + 1.0f, s.z * 0.5f - 0.01f), new Vector3(s.x, f * 0.6f, f * 0.6f), frame, 0.003f); // a middle bar
            }
            else Box(mb, new Vector3(-s.x * 0.5f + 0.2f, top - 0.04f, 0f), new Vector3(0.012f, 0.012f, s.z - 0.02f), Metal, 0.004f); // a stay from the glass to the wall
            float bz = -s.z * 0.5f + 0.04f, head = Mathf.Min(top - 0.05f, 1.95f);
            Lathe(mb, new Vector3(0f, tray + 0.9f, bz), Metal, 8, (0f, 0.012f), (head - tray - 0.9f, 0.012f)); // the column
            Box(mb, new Vector3(0f, head, bz + 0.12f), new Vector3(0.02f, 0.02f, 0.24f), Metal, 0.006f); // its arm
            Lathe(mb, new Vector3(0f, head - 0.02f, bz + 0.24f), Metal, 14, (0f, style == Classic ? 0.09f : 0.11f), (0.015f, style == Classic ? 0.1f : 0.11f)); // the head
            Box(mb, new Vector3(0f, tray + 0.95f, bz), new Vector3(0.14f, 0.05f, 0.05f), Metal, 0.01f); // the mixer
        }

        // a seat on a bench frame (the table's, low), a cushion on it
        static void Bench(MeshBuilder mb, Vector3 s, int style)
        {
            float cushion = style == Modern ? 0.05f : 0.04f;
            Table(mb, new Vector3(s.x, s.y - cushion, s.z), style);
            Soft(mb, new Vector3(0f, s.y - cushion * 0.5f, 0f), new Vector3(s.x - 0.03f, cushion, s.z - 0.03f), style == Scandinavian ? Detail : Fabric, 0.018f, 0.006f);
        }

        // ------------------------------------------------------------------ parts

        static readonly Quaternion Forwards = Quaternion.Euler(90f, 0f, 0f); // up turned to the front (+z)

        static IEnumerable<(float, float)> Corners(float x, float z)
        {
            yield return (x, z); yield return (-x, z); yield return (x, -z); yield return (-x, -z);
        }

        // the four rails under a table's top, between its legs
        static void Apron(MeshBuilder mb, float lx, float lz, float leg, float under, float apron, float thick)
        {
            Box(mb, new Vector3(0f, under - apron * 0.5f, lz), new Vector3(lx * 2f - leg, apron, thick), Wood, 0.004f);
            Box(mb, new Vector3(0f, under - apron * 0.5f, -lz), new Vector3(lx * 2f - leg, apron, thick), Wood, 0.004f);
            Box(mb, new Vector3(lx, under - apron * 0.5f, 0f), new Vector3(thick, apron, lz * 2f - leg), Wood, 0.004f);
            Box(mb, new Vector3(-lx, under - apron * 0.5f, 0f), new Vector3(thick, apron, lz * 2f - leg), Wood, 0.004f);
        }

        // a round leg from r0 at the top to r1 at the floor, leaning outwards (away from the middle) by `splay` degrees; its
        // foot on the floor
        static void Splayed(MeshBuilder mb, Vector3 top, Vector3 foot, float r0, float r1, float splay, int slot)
        {
            float h = top.y - foot.y;
            var outward = new Vector3(top.x, 0f, top.z);
            if (outward.sqrMagnitude < 1e-8f) outward = Vector3.forward;
            outward /= outward.magnitude;
            float len = h / Mathf.Cos(splay * Mathf.Deg2Rad);
            int from = mb.VertexCount;
            Lathe(mb, top - Vector3.up * len, slot, 10, (0f, r1), (len, r0));
            mb.Move(from, top, Quaternion.AngleAxis(splay, Vector3.Cross(outward, Vector3.up)), Vector3.up * (r1 * Mathf.Sin(splay * Mathf.Deg2Rad)));
        }

        // a turned leg: its profile in units (heights fractions of `height`, radii of `radius`)
        static void Turned(MeshBuilder mb, Vector3 foot, float radius, float height, int slot, params (float y, float r)[] unit)
        {
            var p = new (float, float)[unit.Length];
            for (int i = 0; i < unit.Length; i++) p[i] = (unit[i].y * height, unit[i].r * radius);
            Lathe(mb, foot, slot, 10, p);
        }

        /// <summary>
        /// A body turned about the upright through <paramref name="bottom"/>: the profile's (height, radius) points, bottom to
        /// top, each ring of <paramref name="sides"/> with smooth sides (each band's normals tilted by its slope); a flat cap at
        /// each end with a radius. <paramref name="turn"/> turns it about its bottom (a knob on a door: its axis forwards).
        /// </summary>
        static void Lathe(MeshBuilder mb, Vector3 bottom, int slot, int sides, params (float y, float r)[] p) => Lathe(mb, bottom, slot, sides, Quaternion.identity, p);

        static void Lathe(MeshBuilder mb, Vector3 bottom, int slot, int sides, Quaternion turn, params (float y, float r)[] p)
        {
            int from = mb.VertexCount;
            for (int k = 0; k + 1 < p.Length; k++)
            {
                float y0 = p[k].y, y1 = p[k + 1].y, r0 = p[k].r, r1 = p[k + 1].r;
                float dy = y1 - y0, dr = r1 - r0;
                if (dy <= 0f && Mathf.Abs(dr) <= 0f) continue;
                int first = mb.VertexCount;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    var n = new Vector3(c * dy, -dr, sn * dy);
                    float m = n.magnitude;
                    n = m > 1e-9f ? n / m : Vector3.up;
                    float u = a * (r0 + r1) * 0.5f;
                    mb.AddVertex(bottom + new Vector3(c * r0, y0, sn * r0), n, new Vector2(u, y0));
                    mb.AddVertex(bottom + new Vector3(c * r1, y1, sn * r1), n, new Vector2(u, y1));
                }
                for (int i = 0; i < sides; i++)
                {
                    int a0 = first + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    mb.AddQuad(a0, a1, b1, b0, slot); // seen from outside: up the band, then round (clockwise)
                }
            }
            Cap(mb, bottom, p[0].y, p[0].r, sides, slot, false);
            Cap(mb, bottom, p[p.Length - 1].y, p[p.Length - 1].r, sides, slot, true);
            if (turn != Quaternion.identity) mb.Move(from, bottom, turn, Vector3.zero);
        }

        static void Cap(MeshBuilder mb, Vector3 bottom, float y, float r, int sides, int slot, bool up)
        {
            if (r <= 1e-5f) return;
            var ring = new Vector3[sides];
            for (int i = 0; i < sides; i++) { float a = i * Mathf.PI * 2f / sides; ring[i] = bottom + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
            Poly(mb, bottom + new Vector3(0f, up ? y - 1f : y + 1f, 0f), slot, ring);
        }

        /// <summary>
        /// A slab of <paramref name="thick"/> from <paramref name="bottom"/> up, its outline a rectangle (width x depth) with
        /// round corners of <paramref name="corner"/>, its top and bottom edges chamfered by <paramref name="bevel"/>.
        /// </summary>
        static void Rounded(MeshBuilder mb, Vector3 bottom, float width, float depth, float thick, float corner, float bevel, int slot)
        {
            float hx = width * 0.5f, hz = depth * 0.5f;
            corner = Mathf.Clamp(corner, 0.002f, Mathf.Min(hx, hz) * 0.9f);
            bevel = Mathf.Clamp(bevel, 0f, Mathf.Min(corner * 0.9f, thick * 0.45f));
            const int seg = 4;
            var outline = new List<Vector2>();
            foreach (var (cx, cz, a0) in new[] { (hx - corner, hz - corner, 0f), (-(hx - corner), hz - corner, 90f), (-(hx - corner), -(hz - corner), 180f), (hx - corner, -(hz - corner), 270f) })
                for (int i = 0; i <= seg; i++)
                {
                    float a = (a0 + 90f * i / seg) * Mathf.Deg2Rad;
                    outline.Add(new Vector2(cx + Mathf.Cos(a) * corner, cz + Mathf.Sin(a) * corner));
                }
            // rings: the bottom face's edge, the side's bottom, its top, the top face's edge (inset by the bevel)
            Vector2 In(Vector2 q, float by) { var c = new Vector2(Mathf.Clamp(q.x, -(hx - corner), hx - corner), Mathf.Clamp(q.y, -(hz - corner), hz - corner)); var d = q - c; return c + d * ((corner - by) / corner); }
            var rings = new[] { (0f, bevel), (bevel, 0f), (thick - bevel, 0f), (thick, bevel) };
            var middle = bottom + Vector3.up * thick * 0.5f;
            int n = outline.Count;
            for (int k = 0; k + 1 < rings.Length; k++)
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = In(outline[i], rings[k].Item2), b = In(outline[(i + 1) % n], rings[k].Item2), c = In(outline[(i + 1) % n], rings[k + 1].Item2), d = In(outline[i], rings[k + 1].Item2);
                    if (rings[k].Item1 == rings[k + 1].Item1) continue;
                    Poly(mb, middle, slot, bottom + new Vector3(a.x, rings[k].Item1, a.y), bottom + new Vector3(b.x, rings[k].Item1, b.y), bottom + new Vector3(c.x, rings[k + 1].Item1, c.y), bottom + new Vector3(d.x, rings[k + 1].Item1, d.y));
                }
            var top = new Vector3[n];
            var low = new Vector3[n];
            for (int i = 0; i < n; i++) { var q = In(outline[i], bevel); top[i] = bottom + new Vector3(q.x, thick, q.y); low[i] = bottom + new Vector3(q.x, 0f, q.y); }
            Poly(mb, middle, slot, top);
            Poly(mb, middle, slot, low);
        }

        /// <summary>
        /// A soft box (a cushion, a pillow, a mattress, a duvet): its edges and corners rounded by <paramref name="r"/> with
        /// smooth normals, each face an <paramref name="n"/> x n grid (its outer cells the rounding) bulging out by
        /// <paramref name="bulge"/> at its middle; <paramref name="folds"/> waves its top (a duvet). 12 n² triangles.
        /// </summary>
        internal static void Soft(MeshBuilder mb, Vector3 c, Vector3 size, int slot, float r, float bulge, float folds = 0f, int n = 4)
        {
            var h = size * 0.5f;
            r = Mathf.Clamp(r, 0.001f, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.95f);
            var inner = h - Vector3.one * r;
            n = Mathf.Max(3, n);
            int row = n + 1;
            for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int u = (axis + 1) % 3, v = (axis + 2) % 3;
                    int first = mb.VertexCount;
                    for (int i = 0; i <= n; i++)
                        for (int j = 0; j <= n; j++)
                        {
                            var p = Vector3.zero;
                            p[axis] = sign * h[axis];
                            p[u] = Grid(i, n, h[u], inner[u]);
                            p[v] = Grid(j, n, h[v], inner[v]);
                            var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                            var nr = p - q;
                            nr /= Mathf.Max(1e-9f, nr.magnitude);
                            var at = q + nr * r;
                            // the bulge: most at the face's middle, none at its rounded edge
                            float wu = inner[u] > 1e-5f ? 1f - Sq(Mathf.Clamp(p[u] / inner[u], -1f, 1f)) : 0f;
                            float wv = inner[v] > 1e-5f ? 1f - Sq(Mathf.Clamp(p[v] / inner[v], -1f, 1f)) : 0f;
                            float wgt = wu * wv;
                            at[axis] += sign * bulge * wgt;
                            // the normal tilted by the bulge's slope
                            var tilt = Vector3.zero;
                            if (inner[u] > 1e-5f && Mathf.Abs(p[u]) <= inner[u]) tilt[u] = 2f * bulge * p[u] / Sq(inner[u]) * wv;
                            if (inner[v] > 1e-5f && Mathf.Abs(p[v]) <= inner[v]) tilt[v] = 2f * bulge * p[v] / Sq(inner[v]) * wu;
                            nr += tilt * Mathf.Abs(nr[axis]);
                            if (folds > 0f && axis == 1 && sign > 0)
                            {
                                float f = Mathf.Sin(at.x * 11f + at.z * 3f) + 0.5f * Mathf.Sin(at.x * 23f - at.z * 7f);
                                at.y += folds * f * wgt;
                                nr.x -= folds * (11f * Mathf.Cos(at.x * 11f + at.z * 3f) + 11.5f * Mathf.Cos(at.x * 23f - at.z * 7f)) * wgt;
                                nr.z -= folds * (3f * Mathf.Cos(at.x * 11f + at.z * 3f) - 3.5f * Mathf.Cos(at.x * 23f - at.z * 7f)) * wgt;
                            }
                            nr /= Mathf.Max(1e-9f, nr.magnitude);
                            mb.AddVertex(c + at, nr, new Vector2(at[u], at[v]));
                        }
                    // the winding: clockwise seen from outside
                    var face = Vector3.zero;
                    face[axis] = sign;
                    Vector3 du = Vector3.zero, dv = Vector3.zero;
                    du[u] = 1f; dv[v] = 1f;
                    bool flip = Vector3.Dot(Vector3.Cross(dv, du), face) < 0f;
                    for (int i = 0; i < n; i++)
                        for (int j = 0; j < n; j++)
                        {
                            int a = first + i * row + j, b = a + 1, cc = a + row + 1, d = a + row;
                            if (flip) mb.AddQuad(a, d, cc, b, slot);
                            else mb.AddQuad(a, b, cc, d, slot);
                        }
                }
        }

        // the grid across a soft box's face: the edge, the rounding's start, even steps across the flat, the rounding, the edge
        static float Grid(int i, int n, float half, float inner) => i == 0 ? -half : i == n ? half : -inner + 2f * inner * (i - 1) / (n - 2);

        static float Sq(float x) => x * x;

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
