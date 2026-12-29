using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M7.5: a floor's rugs (2.43's, for 2.x buildings brought to 3.0; no furniture system).</summary>
    internal static partial class PlanInspector
    {
        static void Rug(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int fi = part.wall, k = part.index;
            var f = new PlanFields(d, PartKind.Rug, k, id);
            if (fi >= f.plan.floors.Count || k >= (f.plan.floors[fi].rugs?.Count ?? 0)) return;
            var r = f.plan.floors[fi].rugs[k];
            PlanRug Of(BuildingPlan q) => q.floors[fi].rugs[k];
            Title("Rug");
            if (Fold("Shape"))
            {
                f.Length("Width", r.width, (q, v) => Of(q).width = v, 0.1f, 20f);
                f.Length("Depth", r.depth, (q, v) => Of(q).depth = v, 0.1f, 20f);
                f.Length("Thickness", r.thickness, (q, v) => Of(q).thickness = v, 0.002f, 0.05f);
                f.Length("Corner Radius", r.cornerRadius, (q, v) => Of(q).cornerRadius = v, 0f, 10f, "Half the smaller side: round ends.");
                f.Length("Border", r.border, (q, v) => Of(q).border = v, 0f, 2f, "A border round it in its own material. 0: none.");
                f.Angle("Rotation", r.rotation, (q, v) => Of(q).rotation = v, -180f, 180f);
            }
            if (Fold("Surfaces"))
            {
                f.Material("Rug", r.material, (q, v) => Of(q).material = v, "Empty: the default material.");
                f.Material("Border", r.borderMaterial, (q, v) => Of(q).borderMaterial = v, "Empty: the rug's.");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Rug, PlanPresets.IndexOf(f.plan, PartKind.Rug, id)); // M7.8
            var floor = f.plan.floors[fi].id;
            Buttons(("Select Floor", true, () => Select(d, floor)), ("Delete", true, () => { if (DirectEdit.RemovePart(d, id)) SelectBuilding(d); }));
        }

        /// <summary>A rug in the middle of the floor (or at a point of it), selected. One Undo step.</summary>
        internal static PartId AddRug(BuildingData d, PartId floor, Vector2? at = null)
        {
            var made = PartId.None;
            if (!PlanFields.Commit(d, "Add Rug", q =>
            {
                var fl = BuildingPlanOps.Floor(q, floor);
                if (fl == null) return;
                var mid = Vector2.zero;
                var outline = PlanGeometry.FloorOutline(q, fl);
                foreach (var c in outline) mid += c.position;
                if (outline.Count > 0) mid /= outline.Count;
                made = BuildingPlanOps.AddRug(q, floor, at ?? mid);
            })) return PartId.None;
            Select(d, made);
            return made;
        }
    }
}
