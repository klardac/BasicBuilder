using System.Collections.Generic;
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
            int face = sel.SubElementKind == SubElementKind.WallFace ? BuildingPlanOps.EdgeStart(w, sel.SubElementId) : -1;
            if (face >= 0) PlanFields.Info("Selected Edge", $"{Units.Length(BuildingPlanOps.EdgeLength(w, face))} (side {face + 1} of {w.EdgeCount})");
            PlanFields.Info(w.closed ? "Total Perimeter" : "Total Length", Units.Length(length));
            PlanFields.Info("Height", Units.Length(PlanGeometry.WallHeight(f.plan, w)));
            PlanFields.Info("Openings", openings.Count.ToString());
            if (sel.SubElementKind == SubElementKind.Corner)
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
                if (!w.closed) f.Toggle("Auto Join", w.autoJoin, (q, v) => q.walls[i].autoJoin = v, "Its ends are cut where they meet other walls. Off: they stay square, as drawn (other walls still join it).");
            }
            if (Fold("Surfaces"))
            {
                f.Material("Front", w.frontMaterial, (q, v) => q.walls[i].frontMaterial = v, "Empty: the building's theme.");
                f.Material("Back", w.backMaterial, (q, v) => q.walls[i].backMaterial = v);
                f.Material("Top / Ends", w.edgeMaterial, (q, v) => q.walls[i].edgeMaterial = v);
                f.Material("Reveals", w.jambMaterial, (q, v) => q.walls[i].jambMaterial = v, "The inner faces of its openings' holes.");
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Wall, i), q => PlanPaint.ResetOverrides(q, PartKind.Wall, i));
                UvFields(f, "UV Override", w.uv, q => q.walls[i].uv, (q, u) => q.walls[i].uv = u, "the building's");
                if (face >= 0)
                {
                    var edge = sel.SubElementId;
                    foreach (bool back in new[] { false, true })
                    {
                        var fc = w.faces?.Find(x => x.edge == edge && x.back == back) ?? default;
                        UvFields(f, back ? "Back Face UV" : "Front Face UV", fc.uv, q => FaceUv(q.walls[i], edge, back), (q, u) => SetFaceUv(q.walls[i], edge, back, u), "the wall's");
                    }
                }
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Wall, i);
            MouldingsFold(d, w);
            ArrayFold(d, w.id);
            CutFold(d, w.id);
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

        static PlanUv FaceUv(PlanWall w, PartId edge, bool back) => w.faces?.Find(x => x.edge == edge && x.back == back).uv ?? default;

        // a face's UV override: kept on its face (made for it), the face dropped when it has neither a material nor an override
        static void SetFaceUv(PlanWall w, PartId edge, bool back, PlanUv u)
        {
            w.faces ??= new List<PlanFace>();
            int k = w.faces.FindIndex(x => x.edge == edge && x.back == back);
            if (k < 0) { if (!u.on) return; w.faces.Add(new PlanFace { edge = edge, back = back, uv = u }); return; }
            var fc = w.faces[k]; fc.uv = u;
            if (!u.on && fc.material == null) w.faces.RemoveAt(k); else w.faces[k] = fc;
        }

        static void Zone(BuildingPlan q, int wall, int zone, Mod<MaterialZone> m) { var z = q.walls[wall].zones[zone]; m(ref z); q.walls[wall].zones[zone] = z; }

        // M3.4: Opening, Placement, Model, Frame & Trim, Sill / Threshold, Arch, Materials, Advanced; fields that do nothing
        // for this opening are left out
        static void Opening(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Opening, i, id);
            var o = f.plan.openings[i];
            bool door = o.kind == OpeningKind.Door, window = o.kind == OpeningKind.Window, niche = o.kind == OpeningKind.Niche;
            bool generated = o.fill == OpeningFill.Generated && !niche;
            var m = o.model;
            Title(door && o.fill == OpeningFill.None ? "Passage" : ObjectNames.NicifyVariableName(o.kind.ToString()));
            PlanFields.Info("Size", $"{Units.Length(o.width)} × {Units.Length(o.height)}");
            if (Fold("Opening"))
            {
                f.Enum("Type", o.kind, (q, v) => Set(q, i, (ref PlanOpening x) =>
                {
                    x.kind = v;
                    if (v == OpeningKind.Door) { x.bottom = 0f; x.sill = false; }
                    if (x.fill == OpeningFill.Generated) x.model.style = v == OpeningKind.Door ? OpeningModelStyle.Door : OpeningModelStyle.Window;
                }));
                f.Enum("Shape", o.shape, (q, v) => Set(q, i, (ref PlanOpening x) => x.shape = v));
                f.Length("Width", o.width, (q, v) => Set(q, i, (ref PlanOpening x) => x.width = v), 0.2f, 4f);
                f.Length("Height", o.height, (q, v) => Set(q, i, (ref PlanOpening x) => x.height = v), 0.2f, 4f);
            }
            if (Fold("Placement"))
            {
                f.Length("Position", o.along, (q, v) => Set(q, i, (ref PlanOpening x) => x.along = v), 0f, 30f, "Its middle, from the start of its wall's side.");
                if (!door) f.Length("Sill Height", o.bottom, (q, v) => Set(q, i, (ref PlanOpening x) => x.bottom = v), 0f, 3f, "Its bottom's height above the wall's bottom.");
                f.Toggle("Flip", o.faceBack, (q, v) => Set(q, i, (ref PlanOpening x) => x.faceBack = v), "Faces the wall's other side (its trim, sill and model go with it).");
                if (niche)
                {
                    float t = Mathf.Max(0.01f, BuildingPlanOps.Wall(f.plan, o.wall)?.thickness ?? 0.2f);
                    float depth = BuildingPlanOps.NicheDepth(o);
                    f.Length("Niche Depth", depth, (q, v) => Set(q, i, (ref PlanOpening x) => x.nicheDepth = v), 0.02f, Mathf.Max(0.02f, t - 0.01f), "How deep it goes into the wall from the face it faces (Flip: the other face). Never through the wall.");
                    if (depth > t - 0.01f) EditorGUILayout.HelpBox($"The wall is {Units.Length(t)} thick: the niche is made {Units.Length(Mathf.Max(0.005f, t - 0.01f))} deep (never through).", MessageType.Info);
                }
                f.Length("Hole Offset X", o.holeOffset.x, (q, v) => Set(q, i, (ref PlanOpening x) => { x.along += v - x.holeOffset.x; x.holeOffset.x = v; }), -2f, 2f,
                    "The hole from its anchor (what your own prefab and anchored objects sit on), along the wall: the hole moves, they stay.");
                f.Length("Hole Offset Y", o.holeOffset.y, (q, v) => Set(q, i, (ref PlanOpening x) => { if (x.kind != OpeningKind.Door) x.bottom = Mathf.Max(0f, x.bottom + v - x.holeOffset.y); x.holeOffset.y = v; }), -2f, 2f,
                    "The hole from its anchor, up (a door stays on the floor: its anchor moves instead).");
            }
            if (!niche && Fold("Model"))
            {
                f.Enum("Model", o.fill, (q, v) => Set(q, i, (ref PlanOpening x) =>
                {
                    if (v == OpeningFill.Prefab) { PlanFields.Reject("place your own model with the Place Openings tool or from the Library"); return; }
                    if (v == OpeningFill.Generated && x.model.frameWidth <= 0f) x.model = PlanOpeningModel.For(x.kind);
                    x.fill = v;
                }), door ? "None: a passage (no leaf). Generated: a frame and a leaf, made with the building." : "None: the hole alone. Generated: a frame, bars and glass, made with the building.");
                if (o.fill == OpeningFill.Prefab)
                    using (new EditorGUI.DisabledScope(true)) EditorGUILayout.ObjectField("Prefab", o.prefab, typeof(GameObject), false);
                if (generated)
                    using (new EditorGUI.IndentLevelScope())
                    {
                        f.Enum("Style", m.style, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.style = v));
                        if (m.style != OpeningModelStyle.Door)
                        {
                            f.Int("Panes Across", m.columns, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.columns = v), 1, 8);
                            f.Int("Panes Up", m.rows, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.rows = v), 1, 8);
                        }
                        else
                        {
                            f.Enum("Leaf", m.leafDesign, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.leafDesign = v));
                            if (m.leafDesign == LeafDesign.Panels) f.Int("Panels", m.leafPanels, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.leafPanels = v), 1, 6);
                            f.Enum("Leaves", m.leaves, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.leaves = v));
                            f.Toggle("Handle", m.handle, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.handle = v));
                            DoorBehaviour(d, f, o, i);
                        }
                        if (door && m.style != OpeningModelStyle.Door) DoorBehaviour(d, f, o, i);
                        if (window && o.shape != OpeningShape.Circle) f.Toggle("Shutters", m.shutters, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.shutters = v));
                        if (window) f.Toggle("Flower Box", m.flowerBox, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.flowerBox = v));
                        if (window && m.style == OpeningModelStyle.Window)
                        {
                            using (new EditorGUI.DisabledScope(o.shape != OpeningShape.Rectangle))
                                f.Angle("Open Sash", m.sashAngle, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.sashAngle = v), 0f, 120f,
                                    "Turns the window's sash open: two wings with two or more panes across, else one. Rectangular windows only.");
                            if (m.sashAngle > 0f) f.Toggle("Sash Opens Out", m.swingsOut, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.swingsOut = v), "Out to the side the window faces, else in.");
                        }
                        f.Length("Frame Width", m.frameWidth, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.frameWidth = v), 0.01f, 0.3f, "Seen from the front.");
                    }
                else if (door && o.fill == OpeningFill.None) EditorGUILayout.LabelField("A passage: nothing fills the hole.", EditorStyles.miniLabel);
            }
            if (Fold("Frame & Trim"))
            {
                bool trim = EditorGUILayout.Toggle(new GUIContent("Trim", "A frame (casing) around the hole on the wall's face."), o.trim);
                if (trim != o.trim) DirectEdit.SetTrim(d, id, trim, o.sill);
                if (o.trim)
                    using (new EditorGUI.IndentLevelScope())
                    {
                        if (!niche) f.Enum("Sides", o.trimSides, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimSides = v), "Outside is the face the opening faces.");
                        f.Length("Width", o.trimWidth, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimWidth = v), 0.01f, 0.4f);
                        f.Length("Thickness", o.trimDepth, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimDepth = v), 0.005f, 0.15f, "How far it stands out from the wall.");
                    }
            }
            if ((window || door && generated) && Fold("Sill / Threshold"))
            {
                if (window)
                {
                    bool sill = EditorGUILayout.Toggle(new GUIContent("Sill", "A sill under the window on the side it faces (with or without a trim)."), o.sill);
                    if (sill != o.sill) DirectEdit.SetTrim(d, id, o.trim, sill);
                    if (o.sill)
                        using (new EditorGUI.IndentLevelScope())
                        {
                            f.Length("Depth", o.sillDepth, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillDepth = v), 0f, 0.2f, "How much further it stands out than the trim.");
                            f.Length("Overhang", o.sillOverhang, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillOverhang = v), 0f, 0.2f, "How far it runs past the trim on each side.");
                            f.Length("Thickness", o.sillThickness, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillThickness = v), 0.01f, 0.15f);
                        }
                }
                else f.Length("Threshold", m.threshold, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.threshold = v), 0f, Mathf.Max(0.01f, o.height * 0.25f), "Its height across the bottom, in the frame's material; the leaf is as much shorter. 0: none.");
            }
            if (o.shape != OpeningShape.Rectangle && Fold("Arch"))
            {
                if (o.shape == OpeningShape.Arch) f.Length("Rise", o.archRise, (q, v) => Set(q, i, (ref PlanOpening x) => x.archRise = v), 0f, 2f, "0: a half circle.");
                f.Int("Smoothness", PlanGeometry.Segments(o), (q, v) => Set(q, i, (ref PlanOpening x) => x.smoothness = v), 1, 16, "Segments per quarter circle.");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Opening, i);
            ArrayFold(d, o.id); // M7.9b
            if (Fold("Materials"))
            {
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Opening, i), q => PlanPaint.ResetOverrides(q, PartKind.Opening, i));
                f.Material("Reveals", o.jambMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.jambMaterial = v), "The hole's inner faces (empty: the wall's).");
                if (o.trim || o.sill) f.Material("Trim / Sill", o.trimMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.trimMaterial = v), "Empty: the theme's trim, else the reveals'.");
                if (o.sill && window) f.Material("Sill", o.sillMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.sillMaterial = v), "The sill's own (empty: the trim's).");
                if (generated)
                {
                    f.Material("Frame", m.frameMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.frameMaterial = v), "The frame and bars (empty: the theme's).");
                    if (m.style != OpeningModelStyle.Door || m.leafDesign == LeafDesign.Glazed) f.Material("Glass", m.glassMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.glassMaterial = v), "Empty: the theme's, else the frame's.");
                    if (m.style == OpeningModelStyle.Door) f.Material("Leaf", m.leafMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.leafMaterial = v), "Empty: the theme's door, else the frame's.");
                    if (m.style == OpeningModelStyle.Door && m.handle) f.Material("Handle", m.handleMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.handleMaterial = v), "Empty: the frame's.");
                    if (m.shutters || m.flowerBox) f.Material("Shutters", m.shutterMaterial, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.shutterMaterial = v), "Shutters and flower box (empty: the leaf's).");
                }
            }
            if (generated && Fold("Advanced", false))
            {
                f.Length("Frame Depth", m.frameDepth, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.frameDepth = v), 0.01f, 0.5f, "Through the wall (never more than the wall).");
                f.Length("Depth Offset", m.offset, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.offset = v), -0.3f, 0.3f, "Where the frame sits in the wall, from its middle (+: towards the side it faces).");
                if (m.style != OpeningModelStyle.Door) f.Length("Bar Width", m.barWidth, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.barWidth = v), 0.005f, 0.2f);
                if (m.style != OpeningModelStyle.Door || m.leafDesign == LeafDesign.Glazed) f.Length("Glass Thickness", m.glassThickness, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.glassThickness = v), 0.002f, 0.05f);
                if (m.style == OpeningModelStyle.Door) f.Length("Leaf Thickness", m.leafThickness, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.leafThickness = v), 0.01f, 0.15f);
            }
            var wall = o.wall;
            Buttons(("Select Wall", d.TryFind(wall, out _), () => Select(d, wall)), ("Select Building", true, () => SelectBuilding(d)));
        }

        enum DoorSwing { Inward, Outward }

        // M4.5: Static (in the building's mesh) or Interactive (leaves that open in Play mode), and how it opens
        static void DoorBehaviour(BuildingData d, PlanFields f, PlanOpening o, int i)
        {
            var m = o.model;
            f.Enum("Mode", m.doorMode, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.doorMode = v),
                "Static: the leaf is part of the building's mesh, no object. Interactive: each leaf is an object that opens in Play mode (Door component).");
            using (new EditorGUI.IndentLevelScope())
            {
                // asked to open but it cannot: why, never a silent Static
                if (PlanGeometry.NotInteractive(o) is string why) EditorGUILayout.HelpBox(why, MessageType.Warning);
                if (m.doorMode == DoorMode.Static)
                {
                    f.Toggle("Block Passage", m.blockPassage, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.blockPassage = v), "A collider over the shut leaf. Off: the way is free, as before.");
                    return;
                }
                f.Enum("Opening Direction", m.swingsOut ? DoorSwing.Outward : DoorSwing.Inward, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.swingsOut = v == DoorSwing.Outward),
                    "Inward: to the wall's other side. Outward: to the side the door faces.");
                f.Angle("Open Angle", PlanGeometry.OpenAngle(m), (q, v) => Set(q, i, (ref PlanOpening x) => x.model.openAngle = v), 10f, 180f);
                f.Seconds("Opening Duration", PlanGeometry.OpenDuration(m), (q, v) => Set(q, i, (ref PlanOpening x) => x.model.openDuration = v), 0.05f, 5f);
                f.Toggle("Start Open", m.startOpen, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.startOpen = v));
                f.Toggle("Auto Close", m.autoClose, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.autoClose = v), "Shuts by itself a while after it was opened.");
                if (m.autoClose) f.Seconds("Delay", m.autoCloseDelay, (q, v) => Set(q, i, (ref PlanOpening x) => x.model.autoCloseDelay = v), 0f, 30f);
                var problem = PlanDoors.TransformProblem(d);
                if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Warning);
                var rect = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect());
                bool on = PlanDoors.Previewing(d, o.id);
                if (GUI.Button(rect, new GUIContent(on ? "Preview Close" : "Preview Open", "Shows it open in the Scene view; nothing in the scene changes. While previewed its shut leaf is drawn by no camera (Game view too); it ends before Play."))) PlanDoors.Preview(d, o.id, !on);
            }
        }

        static void Room(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Room, i, id);
            var r = f.plan.rooms[i];
            Title("Room");
            PlanFields.Info("Sides", r.sides.Count.ToString());
            if (Fold("Room")) { f.Text("Name", r.name, (q, v) => q.rooms[i].name = v); AddFurnitureButton(d, id); }
            if (Fold("Presets", false)) Presets(d, PartKind.Room, i); // M7.9c: its name and its floor's settings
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
