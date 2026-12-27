using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    // walls, openings and rooms
    internal static partial class PlanInspector
    {
        static void Wall(BuildingData d, BuilderSelection sel)
        {
            if (!d.TryFind(sel.PartId, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Wall, i, sel.PartId);
            var w = f.plan.walls[i];
            var id = w.id;
            float length = 0f;
            for (int e = 0; e < w.EdgeCount; e++) length += BuildingPlanOps.EdgeLength(w, e);
            var openings = f.plan.openings.Where(o => o.wall == id).ToList();

            Title("Wall");
            PlanFields.Info("Length", Units.Length(length));
            PlanFields.Info("Height", Units.Length(PlanGeometry.WallHeight(f.plan, w)));
            PlanFields.Info("Openings", openings.Count.ToString());
            if (sel.SubElementKind == SubElementKind.WallFace)
            {
                int start = BuildingPlanOps.EdgeStart(w, sel.SubElementId);
                if (start >= 0) PlanFields.Info("Face", $"side {start + 1} of {w.EdgeCount}, {Units.Length(BuildingPlanOps.EdgeLength(w, start))}");
            }
            else if (sel.SubElementKind == SubElementKind.Corner)
            {
                int c = w.corners.FindIndex(x => x.id == sel.SubElementId);
                if (c >= 0) PlanFields.Info("Corner", $"{c + 1} of {w.corners.Count} at {Units.Length(w.corners[c].position.x)}, {Units.Length(w.corners[c].position.y)}");
            }

            if (Fold("Shape"))
            {
                f.Length("Thickness", w.thickness, (q, v) => q.walls[i].thickness = v, 0.05f, 1f);
                f.Toggle("Height From Level", w.autoHeight, (q, v) => q.walls[i].autoHeight = v, "The wall runs from its level's floor to the next level's (or the level's height on top).");
                if (w.autoHeight) PlanFields.ReadOnly("Height", Units.Length(PlanGeometry.WallHeight(f.plan, w)), "Follows its level. Turn off Height From Level to set it.");
                else f.Length("Height", w.height, (q, v) => q.walls[i].height = v, 0.05f, 8f);
                f.Enum("Line Is On", w.alignment, (q, v) => q.walls[i].alignment = v, "Where the drawn line runs through the wall: its centre, or one of its faces.");
                f.Toggle("Closed Loop", w.closed, (q, v) => q.walls[i].closed = v, "The last corner joins the first.");
            }
            if (Fold("Surfaces"))
            {
                f.Material("Front", w.frontMaterial, (q, v) => q.walls[i].frontMaterial = v, "Empty: the building's theme.");
                f.Material("Back", w.backMaterial, (q, v) => q.walls[i].backMaterial = v);
                f.Material("Top / Ends", w.edgeMaterial, (q, v) => q.walls[i].edgeMaterial = v);
                f.Material("Reveals", w.jambMaterial, (q, v) => q.walls[i].jambMaterial = v, "The inner faces of its openings' holes.");
            }
            if (Fold($"Openings ({openings.Count})", false))
                foreach (var o in openings)
                {
                    var oid = o.id;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"{o.kind} · {o.shape}", $"{Units.Length(o.width)} × {Units.Length(o.height)}");
                        if (GUILayout.Button("Select", GUILayout.Width(60f))) Select(d, oid);
                    }
                }
            if (Fold($"Material Zones ({w.zones.Count})", false))
            {
                for (int z = 0; z < w.zones.Count; z++)
                {
                    int zi = z;
                    var zone = w.zones[z];
                    EditorGUILayout.LabelField($"Zone {z + 1}", zone.back ? "back face" : "front face", EditorStyles.boldLabel);
                    using (new EditorGUI.IndentLevelScope())
                    {
                        f.Material("Material", zone.material, (q, v) => Zone(q, i, zi, (ref MaterialZone x) => x.material = v));
                        f.Length("From", zone.from, (q, v) => Zone(q, i, zi, (ref MaterialZone x) => x.from = v), 0f, length);
                        f.Length("To", zone.to, (q, v) => Zone(q, i, zi, (ref MaterialZone x) => x.to = v), 0f, length);
                        f.Length("Up To", zone.height, (q, v) => Zone(q, i, zi, (ref MaterialZone x) => x.height = v), 0f, 8f, "0: the whole height.");
                    }
                }
                if (w.zones.Count == 0) EditorGUILayout.LabelField("None: paint a face with the Paint tool to add one.", EditorStyles.miniLabel);
            }
            if (Fold("Advanced", false))
            {
                f.Length("Base Offset", w.baseOffset, (q, v) => q.walls[i].baseOffset = v, -2f, 4f, "Raises (or sinks) the wall's bottom from its level's floor.");
                f.Material("Wainscot", w.wainscotMaterial, (q, v) => q.walls[i].wainscotMaterial = v, "A material on the lower part of the wall (empty: none).");
                if (w.wainscotMaterial != null)
                {
                    f.Length("Wainscot Height", w.wainscotHeight, (q, v) => q.walls[i].wainscotHeight = v, 0.05f, 3f);
                    f.Enum("Wainscot Sides", w.wainscotSides, (q, v) => q.walls[i].wainscotSides = v);
                }
            }
            var room = f.plan.rooms.FirstOrDefault(r => r.sides.Any(s => s.wall == id));
            Buttons(("Select Room", room != null, () => Select(d, room.id)), ("Select Building", true, () => SelectBuilding(d)));
        }

        static void Zone(BuildingPlan q, int wall, int zone, Mod<MaterialZone> m) { var z = q.walls[wall].zones[zone]; m(ref z); q.walls[wall].zones[zone] = z; }

        static void Opening(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Opening, i, id);
            var o = f.plan.openings[i];
            Title(ObjectNames.NicifyVariableName(o.kind.ToString()));
            PlanFields.Info("Size", $"{Units.Length(o.width)} × {Units.Length(o.height)}");
            if (Fold("Shape"))
            {
                f.Enum("Kind", o.kind, (q, v) => Set(q, i, (ref PlanOpening x) => x.kind = v));
                f.Enum("Shape", o.shape, (q, v) => Set(q, i, (ref PlanOpening x) => x.shape = v));
                f.Length("Width", o.width, (q, v) => Set(q, i, (ref PlanOpening x) => x.width = v), 0.2f, 4f);
                f.Length("Height", o.height, (q, v) => Set(q, i, (ref PlanOpening x) => x.height = v), 0.2f, 4f);
                if (o.shape == OpeningShape.Arch) f.Length("Arch Rise", o.archRise, (q, v) => Set(q, i, (ref PlanOpening x) => x.archRise = v), 0f, 2f, "0: a half circle.");
            }
            if (Fold("Surfaces"))
            {
                f.Material("Reveals", o.jambMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.jambMaterial = v), "The hole's inner faces (empty: the wall's).");
                bool trim = EditorGUILayout.Toggle(new GUIContent("Trim", "A frame (casing) around the hole on the wall's face."), o.trim);
                if (trim != o.trim) DirectEdit.SetTrim(d, id, trim, o.sill);
                if (o.trim)
                    using (new EditorGUI.IndentLevelScope())
                    {
                        if (o.kind != OpeningKind.Niche) f.Enum("Sides", o.trimSides, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimSides = v), "Outside is the face the opening faces.");
                        f.Length("Width", o.trimWidth, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimWidth = v), 0.01f, 0.4f);
                        f.Length("Thickness", o.trimDepth, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimDepth = v), 0.005f, 0.15f, "How far it stands out from the wall.");
                    }
                if (o.kind == OpeningKind.Window)
                {
                    bool sill = EditorGUILayout.Toggle(new GUIContent("Sill", "A sill under the window on the side it faces."), o.sill);
                    if (sill != o.sill) DirectEdit.SetTrim(d, id, o.trim, sill);
                    if (o.sill)
                        using (new EditorGUI.IndentLevelScope())
                        {
                            f.Length("Depth", o.sillDepth, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillDepth = v), 0f, 0.2f, "How much further it stands out than the trim.");
                            f.Length("Overhang", o.sillOverhang, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillOverhang = v), 0f, 0.2f, "How far it runs past the trim on each side.");
                            f.Length("Thickness", o.sillThickness, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillThickness = v), 0.01f, 0.15f);
                        }
                }
                else if (o.kind == OpeningKind.Door) EditorGUILayout.LabelField("Doors have no sill.", EditorStyles.miniLabel);
                if (o.trim || o.sill) f.Material("Trim / Sill", o.trimMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimMaterial = v), "Empty: the reveals' material.");
            }
            if (Fold("Placement"))
            {
                f.Length("Position Along", o.along, (q, v) => Set(q, i, (ref PlanOpening x) => x.along = v), 0f, 30f, "From the start of its wall's side.");
                f.Length("Bottom", o.bottom, (q, v) => Set(q, i, (ref PlanOpening x) => x.bottom = v), 0f, 3f, "Its bottom's height above the wall's bottom (a door's is 0).");
                f.Toggle("Faces Back", o.faceBack, (q, v) => Set(q, i, (ref PlanOpening x) => x.faceBack = v), "Its outside (trim, sill) on the wall's back face.");
            }
            var wall = o.wall;
            Buttons(("Select Wall", d.TryFind(wall, out _), () => Select(d, wall)), ("Select Building", true, () => SelectBuilding(d)));
        }

        static void Room(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Room, i, id);
            var r = f.plan.rooms[i];
            Title("Room");
            PlanFields.Info("Sides", r.sides.Count.ToString());
            if (Fold("Room")) f.Text("Name", r.name, (q, v) => q.rooms[i].name = v);
            if (Fold($"Walls ({r.sides.Select(s => s.wall).Distinct().Count()})", false))
                foreach (var wid in r.sides.Select(s => s.wall).Distinct())
                {
                    if (!d.TryFind(wid, out var wp)) continue;
                    var w = wid;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"Wall {wp.index + 1}", Units.Length(f.plan.walls[wp.index].thickness) + " thick");
                        if (GUILayout.Button("Select", GUILayout.Width(60f))) Select(d, w);
                    }
                }
            Buttons(("Select Building", true, () => SelectBuilding(d)));
        }
    }
}
