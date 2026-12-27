using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Ready-made column profiles. Sizes are for a 40 cm column and scale with the column's width.</summary>
    internal enum ColumnPreset
    {
        /// <summary>A plain shaft, no base or capital.</summary>
        Plain,
        /// <summary>A pillar with a chamfered plinth and a simple capital block.</summary>
        Pillar,
        /// <summary>A classical (Tuscan-like) column: plinth, torus and fillet; astragal, echinus and abacus.</summary>
        Classical,
    }

    /// <summary>Creating columns and editing their rings. Every change can be undone.</summary>
    internal static class ColumnOps
    {
        public static BuilderColumn Create(ColumnSection section, ColumnPreset preset, Transform parent, Vector3 localPosition, string name = null)
        {
            var go = new GameObject(name ?? (section == ColumnSection.Round ? "Round Column" : "Column"));
            Undo.RegisterCreatedObjectUndo(go, "Create Column");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var c = go.AddComponent<BuilderColumn>();
            c.section = section;
            if (section == ColumnSection.Round)
            {
                c.width = 0.4f;
                c.sides = 24;
            }
            else c.cornerSegments = 4;
            c.rings = Rings(preset, Scale(c));
            if (preset == ColumnPreset.Classical && section == ColumnSection.Round)
            {
                c.taper = 0.025f;
                c.entasis = 0.006f;
                c.shaftSegments = 6;
            }
            BuilderSystem.Refresh(c, true);
            return c;
        }

        /// <summary>A new 3.0 column's settings (M7.1), as <see cref="Create"/> makes a 2.43 one.</summary>
        public static PlanColumn Settings(ColumnSection section, ColumnPreset preset)
        {
            var c = new PlanColumn { section = section };
            c.rings = Rings(preset, Mathf.Max(0.05f, section == ColumnSection.Rectangle ? Mathf.Min(c.width, c.depth) : c.width) / 0.4f);
            if (preset == ColumnPreset.Classical && section == ColumnSection.Round) { c.taper = 0.025f; c.entasis = 0.006f; c.shaftSegments = 6; }
            return c;
        }

        static float Scale(BuilderColumn c) =>
            Mathf.Max(0.05f, c.section == ColumnSection.Rectangle ? Mathf.Min(c.width, c.depth) : c.width) / 0.4f;

        public static void ApplyPreset(BuilderColumn c, ColumnPreset preset)
        {
            Undo.RecordObject(c, "Column Preset");
            c.rings = Rings(preset, Scale(c));
            if (preset == ColumnPreset.Plain) { c.taper = 0f; c.entasis = 0f; }
            BuilderSystem.Refresh(c, true);
        }

        /// <summary>The preset's rings, bottom to top, scaled by <paramref name="k"/>.</summary>
        public static List<ColumnRing> Rings(ColumnPreset preset, float k)
        {
            var l = new List<ColumnRing>();
            void B(float h, float o, float r = 0f, int seg = 6) => l.Add(new ColumnRing(RingAnchor.Bottom, h * k, o * k, r * k, seg));
            void T(float h, float o, float r = 0f, int seg = 6) => l.Add(new ColumnRing(RingAnchor.Top, h * k, o * k, r * k, seg));
            switch (preset)
            {
                case ColumnPreset.Pillar:
                    // plinth with a chamfered top edge, then the shaft
                    B(0f, 0.06f);
                    B(0.15f, 0.06f, 0.03f, 1);
                    B(0.15f, 0f);
                    // capital: a sloped collar under a block
                    T(0.22f, 0f);
                    T(0.14f, 0.05f);
                    T(0f, 0.05f);
                    break;
                case ColumnPreset.Classical:
                    // plinth
                    B(0f, 0.12f);
                    B(0.10f, 0.12f);
                    B(0.10f, 0.02f);
                    // torus (a half round on a small neck)
                    B(0.115f, 0.02f);
                    B(0.115f, 0.08f, 0.045f, 8);
                    B(0.205f, 0.08f, 0.045f, 8);
                    // fillet, then a cove into the shaft (apophyge)
                    B(0.205f, 0.02f);
                    B(0.225f, 0.02f);
                    B(0.225f, 0f, 0.02f, 4);
                    // astragal (a bead), neck, echinus (quarter round) and abacus, measured down from the top
                    T(0.32f, 0f);
                    T(0.32f, 0.03f, 0.02f, 6);
                    T(0.28f, 0.03f, 0.02f, 6);
                    T(0.28f, 0f);
                    T(0.20f, 0f);
                    T(0.20f, 0.12f, 0.10f, 8);
                    T(0.10f, 0.12f);
                    T(0.10f, 0.14f);
                    T(0f, 0.14f);
                    break;
            }
            return l;
        }

        /// <summary>Adds a ring at a profile height; it joins the base or the capital, whichever end is nearer.</summary>
        public static int AddRing(BuilderColumn c, float y, float offset)
        {
            float H = BuilderSystem.ColumnHeight(c);
            var anchor = y <= H * 0.5f ? RingAnchor.Bottom : RingAnchor.Top;
            var ring = new ColumnRing(anchor, anchor == RingAnchor.Bottom ? y : H - y, offset, 0f, 6);
            Undo.RecordObject(c, "Add Ring");
            // keep the list in height order: after every ring of the base below it, before the capital
            int at = 0;
            for (int i = 0; i < c.rings.Count; i++)
            {
                var r = c.rings[i];
                float ry = r.anchor == RingAnchor.Bottom ? r.height : H - r.height;
                if (ry <= y) at = i + 1;
            }
            c.rings.Insert(at, ring);
            BuilderSystem.Refresh(c);
            return at;
        }

        public static void RemoveRing(BuilderColumn c, int index)
        {
            if (index < 0 || index >= c.rings.Count) return;
            Undo.RecordObject(c, "Delete Ring");
            c.rings.RemoveAt(index);
            BuilderSystem.Refresh(c);
        }

        /// <summary>Moves a ring to a profile height and offset (the height is kept from the ring's own end).</summary>
        public static void MoveRing(BuilderColumn c, int index, float y, float offset)
        {
            var spec = BuilderSystem.Describe(c);
            var pr = ColumnMesher.BuildProfile(spec);
            float H = pr.height;
            var r = c.rings[index];
            y = Mathf.Clamp(y, 0f, H);
            float h = r.anchor == RingAnchor.Bottom ? y : H - y;
            r.height = Mathf.Max(0f, h / Mathf.Max(1e-4f, pr.squeeze));
            if (r.anchor == RingAnchor.Top) offset += spec.taper;
            r.offset = Mathf.Max(pr.minOffset, offset);
            Undo.RecordObject(c, "Move Ring");
            c.rings[index] = r;
            BuilderSystem.Refresh(c);
        }
    }
}
