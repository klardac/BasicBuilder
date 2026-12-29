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
        static readonly List<PlanGeometry.SlotRole> wallRoles = new List<PlanGeometry.SlotRole>(8);

        public static bool Hit(BuildingData d, Ray ray, out PaintHit h)
        {
            h = default;
            if (d == null || !d.Usable) return false;
            if (!PlanPicking.Raycast(d, ray, out _, out var kind, out int index, out var local, out int slot) || slot < 0) return false;
            // M7.2: an array's copy paints its source (the copies follow it)
            int source = PlanArrays.SourceIndex(d, kind, index);
            if (source < 0) return false;
            h = new PaintHit { data = d, kind = kind, index = source, slot = slot, edge = -1 };
            if (kind != PartKind.Wall) return true;
            var p = PlanArrays.Resolved(d);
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
            return true;
        }

        /// <summary>
        /// The leaf of an Interactive door under the ray (an object of its own, not in the building's mesh): its opening, and
        /// the model slot of the material hit (leaf, glass, handle or frame).
        /// </summary>
        public static bool HitLeaf(GameObject go, Ray ray, out PaintHit h)
        {
            h = default;
            var part = go != null ? go.GetComponentInParent<BuildingDoorPart>() : null;
            var d = part != null ? part.GetComponentInParent<BuildingData>() : null;
            if (d == null || !d.Usable || !go.TryGetComponent(out MeshFilter mf) || !go.TryGetComponent(out MeshRenderer mr)) return false;
            if (!MaterialDrop.Raycast(mf, ray, out int submesh, out _, out _)) return false;
            var shown = mr.sharedMaterials;
            if (submesh < 0 || submesh >= shown.Length) return false;
            var id = PlanArrays.CopyOf(d, part.opening, out var copy) ? copy.source : part.opening;
            int index = d.Plan.openings.FindIndex(o => o.id == id);
            if (index < 0) return false;
            var mats = PlanGeometry.OpeningModelMaterials(d.Plan, d.Plan.openings[index]);
            foreach (int slot in new[] { OpeningModelMesher.LeafSlot, OpeningModelMesher.GlassSlot, OpeningModelMesher.HandleSlot, OpeningModelMesher.FrameSlot })
                if (mats[slot] == shown[submesh]) { h = new PaintHit { data = d, kind = PartKind.Opening, index = index, slot = slot, edge = -1 }; return true; }
            return false;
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
                    PlanGeometry.Spec(p, index, wallSlots, wallRoles);
                    return wallSlots;
                case PartKind.Floor: return index >= 0 && index < p.floors.Count ? PlanGeometry.FloorMaterials(p, p.floors[index]) : null;
                case PartKind.Roof: return index >= 0 && index < p.roofs.Count ? PlanGeometry.RoofMaterials(p, p.roofs[index]) : null;
                case PartKind.Opening: return index >= 0 && index < p.openings.Count ? PlanGeometry.OpeningModelMaterials(p, p.openings[index]) : null;
                case PartKind.Stairs: return index >= 0 && index < p.stairs.Count ? PlanGeometry.StairsMaterials(p, p.stairs[index]) : null;
                case PartKind.Railing: return index >= 0 && index < p.railings.Count ? PlanGeometry.RailingMaterials(p, p.railings[index]) : null;
                case PartKind.RoofPart: return RoofPart(p, index, out int r, out int k) ? PlanGeometry.RoofPartMaterials(p, p.roofs[r].parts[k]) : null;
                case PartKind.Column: return p.columns != null && index >= 0 && index < p.columns.Count ? PlanGeometry.ColumnMaterials(p, p.columns[index]) : null;
                case PartKind.Moulding: return PlanGeometry.MouldingAt(p, index, out int mw, out int mk) ? PlanGeometry.MouldingMaterials(p, p.walls[mw].mouldings[mk]) : null;
                case PartKind.Rug: return PlanGeometry.RugAt(p, index, out int rf, out int rk) ? PlanGeometry.RugMaterials(p.floors[rf].rugs[rk]) : null;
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
                        3 => (() => p.foundationMaterial, m => p.foundationMaterial = m), // the foundation skirt (the building's)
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
                case PartKind.Column:
                    var col = p.columns[index];
                    return slot switch
                    {
                        0 => (() => col.material, m => col.material = m),
                        1 => (() => col.trimMaterial, m => col.trimMaterial = m),
                        2 => (() => col.capMaterial, m => col.capMaterial = m),
                        _ => null,
                    };
                case PartKind.Rug:
                    if (!PlanGeometry.RugAt(p, index, out int rf, out int rk)) return null;
                    var rug = p.floors[rf].rugs[rk];
                    return slot switch
                    {
                        0 => (() => rug.material, m => rug.material = m),
                        1 => (() => rug.borderMaterial, m => rug.borderMaterial = m),
                        _ => null,
                    };
                case PartKind.Moulding:
                    if (!PlanGeometry.MouldingAt(p, index, out int mw, out int mk)) return null;
                    var md = p.walls[mw].mouldings[mk];
                    return slot switch
                    {
                        0 => (() => md.material, m => md.material = m),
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
            PartKind.Wall => 4, PartKind.Floor => 3, PartKind.Roof => 5, PartKind.Opening => 5, PartKind.Stairs => 3, PartKind.Railing => 3, PartKind.RoofPart => 3, PartKind.Column => 3, PartKind.Moulding => 1, PartKind.Rug => 2, _ => 0,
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
            if (h.kind == PartKind.Wall) return WallFace(p, h, m);
            var field = Field(p, h.kind, h.index, h.slot);
            if (field == null || field.Value.get() == m) return false;
            field.Value.set(m);
            return true;
        }

        /// <summary>What a wall's slot is (M6.5b): a face side, a painted face, a zone, its lower part, an opening's reveals, trim or sill.</summary>
        public static PlanGeometry.SlotRole Role(BuildingPlan p, int wall, int slot)
        {
            PlanGeometry.Spec(p, wall, wallSlots, wallRoles);
            return slot >= 0 && slot < wallRoles.Count ? wallRoles[slot] : new PlanGeometry.SlotRole(PlanGeometry.SlotKind.Front);
        }

        static bool WallFace(BuildingPlan p, PaintHit h, Material m)
        {
            var w = p.walls[h.index];
            var role = Role(p, h.index, h.slot);
            switch (role.kind)
            {
                case PlanGeometry.SlotKind.Front:
                case PlanGeometry.SlotKind.Back:
                case PlanGeometry.SlotKind.Face:
                    if (h.edge < 0 || h.edge >= w.EdgeCount) return false;
                    if (role.kind == PlanGeometry.SlotKind.Face) return SetFace(w, w.faces[role.index].edge, w.faces[role.index].back, m);
                    return SetFace(w, w.corners[h.edge].edge, role.kind == PlanGeometry.SlotKind.Back, m);
                case PlanGeometry.SlotKind.Jamb:
                    // the reveals of the opening clicked, not the whole wall's
                    var edgeId = h.edge >= 0 && h.edge < w.EdgeCount ? w.corners[h.edge].edge : PartId.None;
                    int near = p.openings.FindIndex(o => o.wall == w.id && o.edge == edgeId && Mathf.Abs(o.along - h.along) <= o.width * 0.5f + w.thickness);
                    if (near >= 0) return SetRole(p, h.index, new PlanGeometry.SlotRole(PlanGeometry.SlotKind.OpeningJamb, near), m);
                    break;
            }
            return SetRole(p, h.index, role, m);
        }

        // one side of one edge painted, by its id (null: back to the wall's)
        static bool SetFace(PlanWall w, PartId edge, bool back, Material m)
        {
            w.faces ??= new List<PlanFace>();
            int i = w.faces.FindIndex(f => f.edge == edge && f.back == back);
            if (m == null)
            {
                if (i < 0 || w.faces[i].material == null) return false;
                if (w.faces[i].uv.on) { var kept = w.faces[i]; kept.material = null; w.faces[i] = kept; } // its UV override stays
                else w.faces.RemoveAt(i);
                return true;
            }
            if (i >= 0) { if (w.faces[i].material == m) return false; var f = w.faces[i]; f.material = m; w.faces[i] = f; return true; }
            w.faces.Add(new PlanFace { edge = edge, back = back, material = m });
            return true;
        }

        // the own material behind a wall slot set (null: back to what it falls back to)
        static bool SetRole(BuildingPlan p, int wall, PlanGeometry.SlotRole role, Material m)
        {
            var w = p.walls[wall];
            switch (role.kind)
            {
                case PlanGeometry.SlotKind.Front: if (w.frontMaterial == m) return false; w.frontMaterial = m; return true;
                case PlanGeometry.SlotKind.Back: if (w.backMaterial == m) return false; w.backMaterial = m; return true;
                case PlanGeometry.SlotKind.Edge: if (w.edgeMaterial == m) return false; w.edgeMaterial = m; return true;
                case PlanGeometry.SlotKind.Jamb: if (w.jambMaterial == m) return false; w.jambMaterial = m; return true;
                case PlanGeometry.SlotKind.Face:
                {
                    var f = w.faces[role.index];
                    if (f.material == m) return false;
                    f.material = m;
                    w.faces[role.index] = f;
                    return true;
                }
                case PlanGeometry.SlotKind.Zone:
                {
                    var z = w.zones[role.index];
                    if (z.material == m) return false;
                    z.material = m;
                    w.zones[role.index] = z;
                    return true;
                }
                case PlanGeometry.SlotKind.Wainscot: if (m == null || w.wainscotMaterial == m) return false; w.wainscotMaterial = m; return true;
                default:
                {
                    var o = p.openings[role.index];
                    if (role.kind == PlanGeometry.SlotKind.OpeningJamb) { if (o.jambMaterial == m) return false; o.jambMaterial = m; }
                    else if (role.kind == PlanGeometry.SlotKind.Trim) { if (o.trimMaterial == m) return false; o.trimMaterial = m; }
                    else { if (o.sillMaterial == m) return false; o.sillMaterial = m; }
                    p.openings[role.index] = o;
                    return true;
                }
            }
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
                w.faces?.Clear();
                if (w.wainscotMaterial != null && m != null) w.wainscotMaterial = m;
            }
            return true;
        }

        /// <summary>Every face showing <paramref name="was"/> shows <paramref name="m"/> instead (its own field, face, zone, set).</summary>
        static bool Replace(BuildingPlan p, Material was, Material m)
        {
            if (was == m) return false;
            bool done = false;
            for (int i = 0; i < p.walls.Count; i++)
            {
                PlanGeometry.Spec(p, i, wallSlots, wallRoles);
                var roles = new List<PlanGeometry.SlotRole>();
                for (int s = 0; s < wallSlots.Count; s++) if (wallSlots[s] == was) roles.Add(wallRoles[s]);
                foreach (var role in roles) done |= SetRole(p, i, role, m);
                if (m == null) { p.walls[i].faces?.RemoveAll(f => f.material == null); p.walls[i].zones?.RemoveAll(z => z.material == null); }
            }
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
                }
            }
            Each(PartKind.Floor, p.floors.Count);
            Each(PartKind.Roof, p.roofs.Count);
            Each(PartKind.Opening, p.openings.Count);
            Each(PartKind.Stairs, p.stairs.Count);
            Each(PartKind.Railing, p.railings.Count);
            Each(PartKind.Column, p.columns?.Count ?? 0);
            int parts = 0;
            foreach (var r in p.roofs) parts += r.parts.Count;
            Each(PartKind.RoofPart, parts);
            int mouldings = 0;
            foreach (var w in p.walls) mouldings += w.mouldings?.Count ?? 0;
            Each(PartKind.Moulding, mouldings);
            int rugs = 0;
            foreach (var f in p.floors) rugs += f.rugs?.Count ?? 0;
            Each(PartKind.Rug, rugs);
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
            if (kind == PartKind.Wall) { p.walls[index].zones?.Clear(); p.walls[index].faces?.Clear(); }
            if (kind == PartKind.Opening)
            {
                var o = p.openings[index];
                o.jambMaterial = null;
                o.trimMaterial = null;
                o.sillMaterial = null;
                p.openings[index] = o;
            }
        }

        /// <summary>Whether a part has a material of its own (an override of its theme).</summary>
        public static bool Overridden(BuildingPlan p, PartKind kind, int index)
        {
            for (int s = 0; s < SlotCount(kind); s++) if (Field(p, kind, index, s) is { } f && f.get() != null) return true;
            if (kind == PartKind.Wall && (p.walls[index].zones is { Count: > 0 } || p.walls[index].faces is { Count: > 0 })) return true;
            if (kind == PartKind.Opening && (p.openings[index].jambMaterial != null || p.openings[index].trimMaterial != null || p.openings[index].sillMaterial != null)) return true;
            return false;
        }
    }
}
