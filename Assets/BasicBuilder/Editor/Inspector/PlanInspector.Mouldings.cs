using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M7.5: a wall's mouldings (2.43's skirtings, chair rails, cornices and string courses).</summary>
    internal static partial class PlanInspector
    {
        static MouldingPreset mouldingPreset;

        // on the wall's inspector: its mouldings, and one added from a preset
        static void MouldingsFold(BuildingData d, PlanWall w)
        {
            var list = w.mouldings ?? new List<PlanMoulding>();
            if (!Fold($"Mouldings ({list.Count})", false)) return;
            foreach (var m in list)
            {
                var mid = m.id;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{m.anchor} {Units.Length(m.heightOffset)}", m.sides.ToString());
                    if (GUILayout.Button("Select", GUILayout.Width(60f))) Select(d, mid);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                mouldingPreset = (MouldingPreset)EditorGUILayout.EnumPopup(new GUIContent("Add", "A moulding from a preset, along the whole wall."), mouldingPreset);
                if (GUILayout.Button("Add", EditorStyles.miniButton, GUILayout.Width(50f))) AddMoulding(d, w.id, mouldingPreset);
            }
        }

        internal static PartId AddMoulding(BuildingData d, PartId wall, MouldingPreset preset)
        {
            var profile = MouldingMesher.Profile(preset, out var anchor, out float height);
            var made = PartId.None;
            if (!PlanFields.Commit(d, "Add Moulding", q => made = BuildingPlanOps.AddMoulding(q, wall, anchor, height, profile))) return PartId.None;
            Select(d, made);
            return made;
        }

        static void Moulding(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int wi = part.wall, k = part.index;
            var f = new PlanFields(d, PartKind.Moulding, k, id);
            if (wi >= f.plan.walls.Count || k >= (f.plan.walls[wi].mouldings?.Count ?? 0)) return;
            var w = f.plan.walls[wi];
            var m = w.mouldings[k];
            PlanMoulding Of(BuildingPlan q) => q.walls[wi].mouldings[k];
            Title("Moulding");
            if (Fold("Shape"))
            {
                f.Enum("Measured From", m.anchor, (q, v) => Of(q).anchor = v, "Bottom: up from the wall's bottom (skirtings, chair rails). Top: down from its top (cornices).");
                f.Length("Height", m.heightOffset, (q, v) => Of(q).heightOffset = v, -1f, 20f, "Of the profile's base, from the wall's bottom (or top).");
                f.Enum("Sides", m.sides, (q, v) => Of(q).sides = v, "Which face of the wall it runs along.");
                f.Toggle("Stop At Openings", m.stopAtOpenings, (q, v) => Of(q).stopAtOpenings = v, "Broken where an opening (with its trim) crosses it.");
                PlanFields.Info("Profile", m.profile.Count + " points");
                using (new EditorGUILayout.HorizontalScope())
                {
                    mouldingPreset = (MouldingPreset)EditorGUILayout.EnumPopup(new GUIContent("Profile Preset", "Its profile, anchor and height from a preset."), mouldingPreset);
                    if (GUILayout.Button("Apply", EditorStyles.miniButton, GUILayout.Width(50f)))
                    {
                        var profile = MouldingMesher.Profile(mouldingPreset, out var anchor, out float height);
                        PlanFields.Commit(d, "Moulding Profile", q => { var x = Of(q); x.profile = profile; x.anchor = anchor; x.heightOffset = height; });
                    }
                }
            }
            if (Fold("Runs Along", false))
            {
                bool all = m.edges.Count == 0;
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    var edge = w.corners[e].edge;
                    f.Toggle($"Side {e + 1}", all || m.edges.Contains(edge), (q, v) =>
                    {
                        var x = Of(q);
                        var ws = q.walls[wi];
                        if (x.edges.Count == 0) for (int j = 0; j < ws.EdgeCount; j++) x.edges.Add(ws.corners[j].edge);
                        if (v) { if (!x.edges.Contains(edge)) x.edges.Add(edge); }
                        else if (x.edges.Count > 1) x.edges.Remove(edge); // the last side stays (none would mean all): delete it instead
                        if (x.edges.Count == ws.EdgeCount) x.edges.Clear(); // all of them
                    });
                }
            }
            if (Fold("Surfaces"))
            {
                f.Material("Material", m.material, (q, v) => Of(q).material = v, "Empty: the building's theme (its trim).");
                f.Toggle("Generate Collider", m.generateCollider, (q, v) => Of(q).generateCollider = v, "With Simple colliders: its own mesh collider. Mesh colliders have it anyway.");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Moulding, PlanPresets.IndexOf(f.plan, PartKind.Moulding, id)); // M7.8
            var wall = w.id;
            Buttons(("Select Wall", true, () => Select(d, wall)), ("Delete", true, () => { if (DirectEdit.RemovePart(d, id)) SelectBuilding(d); }));
        }
    }
}
