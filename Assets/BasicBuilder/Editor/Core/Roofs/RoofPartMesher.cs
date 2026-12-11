using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>The meshes of what sits on a roof: windows and chimneys.</summary>
    internal static class RoofPartMesher
    {
        public const int FrameSlot = 0, GlassSlot = 1;
        public const int StackSlot = 0, CapSlot = 1;
        public const int SlotCount = 2;
        public const int PanelSlot = 0, MountSlot = 1, TankSlot = 2, SolarSlots = 3;

        /// <summary>
        /// A roof window on the slope: x across, y up the slope, z out of it, the origin in the middle of the hole. The frame
        /// lies 5 cm over the roof around the hole, which it hides the rough edges of.
        /// </summary>
        public static void Window(MeshBuilder mb, float width, float height, float frame)
        {
            mb.EnsureSubmeshes(SlotCount);
            const float z0 = -0.03f, z1 = 0.06f;
            float x = width * 0.5f + 0.05f, y = height * 0.5f + 0.05f;
            float f = Mathf.Min(frame, Mathf.Min(x, y) - 0.02f), ix = x - f, iy = y - f;
            var front = Rectangle(x, y, z1);
            var back = Rectangle(x, y, z0);
            Face(mb, front, Vector3.forward, FrameSlot, Rectangle(ix, iy, z1));
            Face(mb, back, Vector3.back, FrameSlot, Rectangle(ix, iy, z0));
            Sides(mb, back, front, FrameSlot, 1f);
            Sides(mb, Rectangle(ix, iy, z0), Rectangle(ix, iy, z1), FrameSlot, -1f);
            var inside = Rectangle(ix, iy, 0f);
            var outside = Rectangle(ix, iy, 0.02f);
            Face(mb, outside, Vector3.forward, GlassSlot);
            Face(mb, inside, Vector3.back, GlassSlot);
            Sides(mb, inside, outside, GlassSlot, 1f);
        }

        /// <summary>
        /// A chimney: an upright stack from its four corners' feet (x, z at a time: -x-z, +x-z, +x+z, -x+z) up to the top,
        /// with a cap on it and a row of pots.
        /// </summary>
        public static void Chimney(MeshBuilder mb, float width, float depth, float[] feet, float top, int pots)
        {
            mb.EnsureSubmeshes(SlotCount);
            float x = width * 0.5f, z = depth * 0.5f;
            Vector3[] at = { new Vector3(-x, 0f, -z), new Vector3(x, 0f, -z), new Vector3(x, 0f, z), new Vector3(-x, 0f, z) };
            var low = new List<Vector3>();
            var high = new List<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                low.Add(at[i] + Vector3.up * Mathf.Min(feet[i], top - 0.1f));
                high.Add(at[i] + Vector3.up * top);
            }
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Vector3 d = at[j] - at[i];
                Face(mb, new List<Vector3> { low[i], low[j], high[j], high[i] }, new Vector3(d.z, 0f, -d.x).normalized, StackSlot);
            }
            Face(mb, low, Vector3.down, StackSlot);
            Face(mb, high, Vector3.up, StackSlot);
            const float lip = 0.06f, cap = 0.08f;
            Shapes.Prism(mb, new List<Node2> { Node2.Hard(-x - lip, -z - lip), Node2.Hard(x + lip, -z - lip), Node2.Hard(x + lip, z + lip), Node2.Hard(-x - lip, z + lip) },
                top, top + cap, CapSlot, CapSlot, CapSlot);
            // the pots stand along the longer side
            float radius = Mathf.Min(0.1f, Mathf.Min(x, z) * 0.6f);
            for (int i = 0; i < pots; i++)
            {
                float along = ((i + 0.5f) / pots - 0.5f) * Mathf.Max(width, depth);
                var ring = new List<Node2>();
                for (int k = 0; k < 12; k++)
                {
                    float a = k * Mathf.PI / 6f;
                    ring.Add(Node2.Hard((width >= depth ? along : 0f) + Mathf.Cos(a) * radius, (width >= depth ? 0f : along) + Mathf.Sin(a) * radius));
                }
                Shapes.Prism(mb, ring, top + cap, top + cap + 0.3f, CapSlot, CapSlot, CapSlot);
            }
        }

        /// <summary>
        /// Solar panels (x across, y up the slope, z out of it, the origin in the middle), on rails; with a water tank along
        /// their top. <paramref name="tilt"/>: raised to the sun on legs (on a flat roof).
        /// </summary>
        public static void Solar(MeshBuilder mb, SolarKind kind, int columns, int rows, float width, float length, float tilt)
        {
            mb.EnsureSubmeshes(SolarSlots);
            const float gap = 0.02f;
            float lift = tilt > 0f ? 0.15f : 0.06f;
            float w = columns * width + (columns - 1) * gap, h = rows * length + (rows - 1) * gap;
            int from = mb.VertexCount;
            for (int c = 0; c < columns; c++)
                for (int r = 0; r < rows; r++)
                {
                    float x0 = -w * 0.5f + c * (width + gap), y0 = -h * 0.5f + r * (length + gap);
                    Box(mb, x0, x0 + width, y0, y0 + length, lift, lift + 0.04f, MountSlot);
                    Box(mb, x0 + 0.02f, x0 + width - 0.02f, y0 + 0.02f, y0 + length - 0.02f, lift + 0.04f, lift + 0.044f, PanelSlot);
                }
            foreach (float y in new[] { -h * 0.25f, h * 0.25f }) Box(mb, -w * 0.5f, w * 0.5f, y - 0.02f, y + 0.02f, 0f, lift, MountSlot);
            if (kind == SolarKind.WaterHeater)
            {
                // the tank lies along the collectors' top, on two feet
                const float r = 0.25f;
                float y = h * 0.5f + r + 0.08f, z = lift + r + 0.05f;
                foreach (float x in new[] { -w / 3f, w / 3f }) Box(mb, x - 0.03f, x + 0.03f, y - 0.06f, y + 0.06f, 0f, z, MountSlot);
                int tank = mb.VertexCount;
                Shapes.Lathe(mb, new List<Node2> { Node2.Hard(r, 0f), Node2.Hard(r, w) }, 16, TankSlot);
                mb.Move(tank, Vector3.zero, Quaternion.Euler(0f, 0f, -90f), new Vector3(-w * 0.5f, y, z));
            }
            if (tilt <= 0f) return;
            // raised by its upper edge; legs from there down to the roof
            float a = tilt * Mathf.Deg2Rad;
            mb.Move(from, new Vector3(0f, -h * 0.5f, 0f), Quaternion.Euler(tilt, 0f, 0f), Vector3.zero);
            float legY = -h * 0.5f + h * Mathf.Cos(a) * 0.8f, legZ = h * Mathf.Sin(a) * 0.8f + lift;
            foreach (float x in new[] { -w * 0.45f, w * 0.45f }) Box(mb, x - 0.03f, x + 0.03f, legY - 0.03f, legY + 0.03f, 0f, legZ, MountSlot);
        }

        /// <summary>A rug lying on y = 0: its outline in plan (x, z), counter-clockwise, and a border of its own material.</summary>
        public static void Rug(MeshBuilder mb, List<PlanPoint> outline, float thickness, float border)
        {
            mb.EnsureSubmeshes(SlotCount);
            var nodes = PlanOps.ToNodes(outline, true);
            if (border > 0.005f)
            {
                var inner = PlanOps.ToNodes(PlanOps.OffsetLoop(outline, -border), true);
                var refused = new List<int>();
                Shapes.Slab(mb, nodes, new List<List<Node2>> { inner }, 0f, thickness, 1, 1, 1, refused);
                if (refused.Count == 0) { Shapes.Prism(mb, inner, 0f, thickness, 0, 0, 0); return; }
                mb.Clear();
                mb.EnsureSubmeshes(SlotCount);
            }
            Shapes.Prism(mb, nodes, 0f, thickness, 0, 0, 0);
        }

        static void Box(MeshBuilder mb, float x0, float x1, float y0, float y1, float z0, float z1, int slot)
        {
            var near = Rectangle(x0, x1, y0, y1, z0);
            var far = Rectangle(x0, x1, y0, y1, z1);
            Face(mb, far, Vector3.forward, slot);
            Face(mb, near, Vector3.back, slot);
            Sides(mb, near, far, slot, 1f);
        }

        static List<Vector3> Rectangle(float x0, float x1, float y0, float y1, float z) =>
            new List<Vector3> { new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z) };

        static List<Vector3> Rectangle(float x, float y, float z) =>
            new List<Vector3> { new Vector3(-x, -y, z), new Vector3(x, -y, z), new Vector3(x, y, z), new Vector3(-x, y, z) };

        static void Face(MeshBuilder mb, List<Vector3> loop, Vector3 normal, int slot, List<Vector3> hole = null) =>
            PlanarFill.Add(mb, loop, normal, UvFrame.Planar(normal), slot, hole != null ? new[] { hole } : null);

        /// <summary>The sides between two rectangles, facing away from the middle (or to it).</summary>
        static void Sides(MeshBuilder mb, List<Vector3> a, List<Vector3> b, int slot, float facing)
        {
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Vector3 d = a[j] - a[i];
                Face(mb, new List<Vector3> { a[i], a[j], b[j], b[i] }, new Vector3(d.y, -d.x, 0f).normalized * facing, slot);
            }
        }
    }
}
