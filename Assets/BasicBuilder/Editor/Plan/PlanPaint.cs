using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>What a click of the Paint tool paints on a 3.0 building (M6.2).</summary>
    internal enum PaintScope
    {
        /// <summary>The face under the mouse: one side of one wall edge (a zone over it), else the part's face of that material slot.</summary>
        Face,
        /// <summary>Every material of the part under the mouse (a wall's zones go).</summary>
        Part,
        /// <summary>Every face of the building that shows the material under the mouse.</summary>
        SameMaterial,
        /// <summary>The faces of the building's closed walls that look out.</summary>
        OutsideWalls,
        /// <summary>Every other wall face: the inner side of closed walls, both sides of the others.</summary>
        InsideWalls,
    }

    /// <summary>A face of a 3.0 building under the mouse: its part, the part's material slot, and on a wall its edge and side.</summary>
    internal struct PaintHit
    {
        public BuildingData data;
        public PartKind kind;
        public int index, slot;
        public int edge;
        public float along;
        public bool back;
    }

    /// <summary>
    /// The materials of a 3.0 building's faces (M6.1, M6.2), in the order they win: a face's or zone's own material, the part's,
    /// the building's theme, the default. Painting writes the part's (or a zone's) own material, one Undo step; the building's
    /// mesh is not made again when only which material a slot shows changes (its submesh layout and UVs stay).
    /// </summary>
    internal static class PlanPaint
    {
        static readonly List<Material> wallSlots = new List<Material>(8);

        public static bool Hit(BuildingData d, Ray ray, out PaintHit h)
        {
            h = default;
            if (d == null || !d.Usable) return false;
            if (!PlanPicking.Raycast(d, ray, out _, out var kind, out int index, out var local, out int slot) || slot < 0) return false;
            h = new PaintHit { data = d, kind = kind, index = index, slot = slot, edge = -1 };
            if (kind != PartKind.Wall) return true;
            var p = d.Plan;
            var w = p.walls[index];
            var t = PlanPicking.Classify(p, index, local);
            int e = t.edge >= 0 ? t.edge : 0;
            if (e >= w.EdgeCount) return true;
            Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
            float len = Vector2.Distance(a, b);
            if (len < 1e-4f) return true;
            Vector2 u = (b - a) / len, n = new Vector2(u.y, -u.x), at = new Vector2(local.x, local.z);
            h.edge = e;
            h.along = Mathf.Clamp(Vector2.Dot(at - a, u), 0f, len);
            h.back = Vector2.Dot(at - a, n) - PlanOps.CenterOffset(w.alignment, w.thickness) < 0f;
            if (h.slot <= 1) h.slot = h.back ? 1 : 0; // a face's side, as the mesher puts it
            return true;
        }

        /// <summary>The material a face shows (the eyedropper).</summary>
        public static Material Shown(BuildingPlan p, PaintHit h)
        {
            var mats = Slots(p, h.kind, h.index);
            return mats != null && h.slot >= 0 && h.slot < mats.Count ? mats[h.slot] : null;
        }

        /// <summary>Paints with <paramref name="m"/> (null: back to the theme) what <paramref name="scope"/> says. One Undo step; false when nothing changed.</summary>
        public static bool Paint(PaintHit h, Material m, PaintScope scope)
        {
            var d = h.data;
            if (d == null) return false;
            var was = Shown(d.Plan, h);
            bool changed = false;
            bool ok = PlanEdits.Edit(d, Label(scope), p =>
            {
                switch (scope)
                {
                    case PaintScope.Face: changed = Face(p, h, m); break;
                    case PaintScope.Part: changed = WholePart(p, h.kind, h.index, m); break;
                    case PaintScope.SameMaterial: changed = was != null && Replace(p, was, m); break;
                    default: changed = Walls(p, scope == PaintScope.OutsideWalls, m); break;
                }
                return changed;
            });
            if (ok) PlanMeshes.Build(d);
            return ok && changed;
        }

        static string Label(PaintScope s) => s switch
        {
            PaintScope.Face => "Paint Face",
            PaintScope.Part => "Paint Part",
            PaintScope.SameMaterial => "Replace Material",
            PaintScope.OutsideWalls => "Paint Outside Walls",
            _ => "Paint Inside Walls",
        };

        // ------------------------------------------------------------------ the slots of a part, as its mesh uses them

        /// <summary>The materials of a part's slots, as its mesh shows them (null when it has none).</summary>
        public static IReadOnlyList<Material> Slots(BuildingPlan p, PartKind kind, int index)
        {
            switch (kind)
            {
                case PartKind.Wall:
                    if (index < 0 || index >= p.walls.Count) return null;
                    PlanGeometry.Spec(p, index, wallSlots);
                    return wallSlots;
                case PartKind.Floor: return index >= 0 && index < p.floors.Count ? PlanGeometry.FloorMaterials(p, p.floors[index]) : null;
                case PartKind.Roof: return index >= 0 && index < p.roofs.Count ? PlanGeometry.RoofMaterials(p, p.roofs[index]) : null;
                case PartKind.Opening: return index >= 0 && index < p.openings.Count ? PlanGeometry.OpeningModelMaterials(p, p.openings[index]) : null;
                case PartKind.Stairs: return index >= 0 && index < p.stairs.Count ? PlanGeometry.StairsMaterials(p, p.stairs[index]) : null;
                case PartKind.Railing: return index >= 0 && index < p.railings.Count ? PlanGeometry.RailingMaterials(p, p.railings[index]) : null;
                case PartKind.RoofPart: return RoofPart(p, index, out int r, out int k) ? PlanGeometry.RoofPartMaterials(p, p.roofs[r].parts[k]) : null;
            }
            return null;
        }

        // the roof parts are counted roof after roof, as the mesh lists them
        static bool RoofPart(BuildingPlan p, int counted, out int roof, out int part)
        {
            roof = part = -1;
            for (int r = 0; r < p.roofs.Count; r++)
            {
                if (counted < p.roofs[r].parts.Count) { roof = r; part = counted; return true; }
                counted -= p.roofs[r].parts.Count;
            }
            return false;
        }

        // The own material field behind a part's slot: read and written (null: the slot is not one of its own fields)
        static (Func<Material> get, Action<Material> set)? Field(BuildingPlan p, PartKind kind, int index, int slot)
        {
            switch (kind)
            {
                case PartKind.Wall:
                    var w = p.walls[index];
                    return slot switch
                    {
                        0 => (() => w.frontMaterial, m => w.frontMaterial = m),
                        1 => (() => w.backMaterial, m => w.backMaterial = m),
                        2 => (() => w.edgeMaterial, m => w.edgeMaterial = m),
                        3 => (() => w.jambMaterial, m => w.jambMaterial = m),
                        _ => null,
                    };
                case PartKind.Floor:
                    var f = p.floors[index];
                    return slot switch
                    {
                        0 => (() => f.topMaterial, m => f.topMaterial = m),
                        1 => (() => f.bottomMaterial, m => f.bottomMaterial = m),
                        2 => (() => f.edgeMaterial, m => f.edgeMaterial = m),
                        _ => null,
                    };
                case PartKind.Roof:
                    var r = p.roofs[index];
                    return slot switch
                    {
                        0 => (() => r.roofMaterial, m => r.roofMaterial = m),
                        1 => (() => r.undersideMaterial, m => r.undersideMaterial = m),
                        2 => (() => r.edgeMaterial, m => r.edgeMaterial = m),
                        3 => (() => r.gableMaterial, m => r.gableMaterial = m),
                        4 => (() => r.gutterMaterial, m => r.gutterMaterial = m),
                        _ => null,
                    };
                case PartKind.Opening:
                    if (slot < 0 || slot > 4) return null;
                    return (() => GetModel(p.openings[index].model, slot), m => SetModel(p, index, slot, m));
                case PartKind.Stairs:
                    var st = p.stairs[index];
                    return slot switch
                    {
                        0 => (() => st.stepMaterial, m => st.stepMaterial = m),
                        1 => (() => st.sideMaterial, m => st.sideMaterial = m),
                        2 => (() => st.undersideMaterial, m => st.undersideMaterial = m),
                        _ => null,
                    };
                case PartKind.Railing:
                    var rl = p.railings[index];
                    return slot switch
                    {
                        0 => (() => rl.railMaterial, m => rl.railMaterial = m),
                        1 => (() => rl.postMaterial, m => rl.postMaterial = m),
                        2 => (() => rl.infillMaterial, m => rl.infillMaterial = m),
                        _ => null,
                    };
                case PartKind.RoofPart:
                    if (!RoofPart(p, index, out int ro, out int k)) return null;
                    var rp = p.roofs[ro].parts[k];
                    return slot switch
                    {
                        0 => (() => rp.material, m => rp.material = m),
                        1 => (() => rp.second, m => rp.second = m),
                        2 => (() => rp.third, m => rp.third = m),
                        _ => null,
                    };
            }
            return null;
        }

        static Material GetModel(PlanOpeningModel m, int slot) => slot switch
        {
            0 => m.frameMaterial, 1 => m.glassMaterial, 2 => m.leafMaterial, 3 => m.handleMaterial, _ => m.shutterMaterial,
        };

        static int SlotCount(PartKind kind) => kind switch
        {
            PartKind.Wall => 4, PartKind.Floor => 3, PartKind.Roof => 5, PartKind.Opening => 5, PartKind.Stairs => 3, PartKind.Railing => 3, PartKind.RoofPart => 3, _ => 0,
        };

        static void SetModel(BuildingPlan p, int index, int slot, Material m)
        {
            var o = p.openings[index];
            switch (slot)
            {
                case 0: o.model.frameMaterial = m; break;
                case 1: o.model.glassMaterial = m; break;
                case 2: o.model.leafMaterial = m; break;
                case 3: o.model.handleMaterial = m; break;
                default: o.model.shutterMaterial = m; break;
            }
            p.openings[index] = o;
        }

        // ------------------------------------------------------------------ painting

        static bool Face(BuildingPlan p, PaintHit h, Material m)
        {
            if (h.kind == PartKind.Wall && h.edge >= 0)
            {
                // one side of one edge: a zone over it, the whole height (one there already over just that is changed)
                var w = p.walls[h.index];
                float from = 0f;
                for (int e = 0; e < h.edge; e++) from += BuildingPlanOps.EdgeLength(w, e);
                float to = from + BuildingPlanOps.EdgeLength(w, h.edge);
                w.zones ??= new List<MaterialZone>();
                int i = w.zones.FindIndex(z => z.back == h.back && Mathf.Abs(z.from - from) < 1e-3f && Mathf.Abs(z.to - to) < 1e-3f && z.height <= 0f);
                if (h.slot == 2 || h.slot == 3 || h.slot > 3 && i < 0) goto Other; // its top, ends and reveals are the wall's own
                if (m == null) { if (i < 0) return false; w.zones.RemoveAt(i); return true; }
                var zone = new MaterialZone { back = h.back, from = from, to = to, height = 0f, material = m };
                if (i >= 0) { if (w.zones[i].material == m) return false; w.zones[i] = zone; }
                else w.zones.Add(zone);
                return true;
            }
            Other:
            if (h.kind == PartKind.Wall && h.slot >= 4) return WallExtra(p, h.index, Shown(p, h), m);
            var field = Field(p, h.kind, h.index, h.slot);
            if (field == null || field.Value.get() == m) return false;
            field.Value.set(m);
            return true;
        }

        // a wall's slot past its four: a zone's, its wainscot's, or a trim's material
        static bool WallExtra(BuildingPlan p, int index, Material shown, Material m)
        {
            if (shown == null) return false;
            var w = p.walls[index];
            bool done = false;
            if (w.zones != null)
                for (int i = 0; i < w.zones.Count; i++)
                    if (w.zones[i].material == shown) { var z = w.zones[i]; z.material = m; w.zones[i] = z; done = true; }
            if (done) { w.zones.RemoveAll(z => z.material == null); return true; }
            if (w.wainscotMaterial == shown && m != null) { w.wainscotMaterial = m; return true; }
            for (int i = 0; i < p.openings.Count; i++)
                if (p.openings[i].wall == w.id && p.openings[i].trimMaterial == shown) { var o = p.openings[i]; o.trimMaterial = m; p.openings[i] = o; done = true; }
            return done;
        }

        static bool WholePart(BuildingPlan p, PartKind kind, int index, Material m)
        {
            int n = SlotCount(kind);
            if (n == 0) return false;
            for (int s = 0; s < n; s++) Field(p, kind, index, s)?.set(m);
            if (kind == PartKind.Wall)
            {
                var w = p.walls[index];
                w.zones?.Clear();
                if (w.wainscotMaterial != null && m != null) w.wainscotMaterial = m;
            }
            return true;
        }

        /// <summary>Every face showing <paramref name="was"/> shows <paramref name="m"/> instead (its own field, or zone, set).</summary>
        static bool Replace(BuildingPlan p, Material was, Material m)
        {
            if (was == m) return false;
            bool done = false;
            void Each(PartKind kind, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    var shown = Slots(p, kind, i);
                    if (shown == null) continue;
                    int n = Mathf.Min(SlotCount(kind), shown.Count);
                    var hit = new List<int>();
                    for (int s = 0; s < n; s++) if (shown[s] == was) hit.Add(s);
                    foreach (int s in hit) if (Field(p, kind, i, s) is { } f) { f.set(m); done = true; }
                    if (kind == PartKind.Wall) done |= WallExtra(p, i, was, m);
                }
            }
            Each(PartKind.Wall, p.walls.Count);
            Each(PartKind.Floor, p.floors.Count);
            Each(PartKind.Roof, p.roofs.Count);
            Each(PartKind.Opening, p.openings.Count);
            Each(PartKind.Stairs, p.stairs.Count);
            Each(PartKind.Railing, p.railings.Count);
            int parts = 0;
            foreach (var r in p.roofs) parts += r.parts.Count;
            Each(PartKind.RoofPart, parts);
            return done;
        }

        /// <summary>Whether a wall's front looks out of the building: a closed wall's outer side (its corners' turn).</summary>
        public static bool? FrontLooksOut(PlanWall w)
        {
            if (!w.closed || w.corners.Count < 3) return null;
            return PlanOps.Area(PlanGeometry.Points(w)) > 0f;
        }

        static bool Walls(BuildingPlan p, bool outside, Material m)
        {
            bool done = false;
            foreach (var w in p.walls)
            {
                bool? front = FrontLooksOut(w);
                if (outside)
                {
                    if (front == null) continue;
                    if (front.Value) w.frontMaterial = m; else w.backMaterial = m;
                }
                else if (front == null) { w.frontMaterial = m; w.backMaterial = m; }
                else if (front.Value) w.backMaterial = m; else w.frontMaterial = m;
                done = true;
            }
            return done;
        }

        // ------------------------------------------------------------------ M6.1: back to the theme

        /// <summary>Every own material of a part cleared (its theme's shown again), a wall's zones too. Its wainscot, a feature, stays.</summary>
        public static void ResetOverrides(BuildingPlan p, PartKind kind, int index)
        {
            for (int s = 0; s < SlotCount(kind); s++) Field(p, kind, index, s)?.set(null);
            if (kind == PartKind.Wall) p.walls[index].zones?.Clear();
            if (kind == PartKind.Opening)
            {
                var o = p.openings[index];
                o.jambMaterial = null;
                o.trimMaterial = null;
                p.openings[index] = o;
            }
        }

        /// <summary>Whether a part has a material of its own (an override of its theme).</summary>
        public static bool Overridden(BuildingPlan p, PartKind kind, int index)
        {
            for (int s = 0; s < SlotCount(kind); s++) if (Field(p, kind, index, s) is { } f && f.get() != null) return true;
            if (kind == PartKind.Wall && p.walls[index].zones is { Count: > 0 }) return true;
            if (kind == PartKind.Opening && (p.openings[index].jambMaterial != null || p.openings[index].trimMaterial != null)) return true;
            return false;
        }
    }
}
