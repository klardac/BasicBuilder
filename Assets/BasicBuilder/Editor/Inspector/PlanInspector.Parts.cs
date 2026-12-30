using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    // floors, roofs, roof parts, stairs and railings
    internal static partial class PlanInspector
    {
        static string Follows(BuildingPlan p, OutlineSource source, PartId follow) => source switch
        {
            OutlineSource.FollowWall => "Follows a wall's outline.",
            OutlineSource.FollowRoom => "Follows a room's outline.",
            _ => "Its own outline (drag its corners in the Scene view).",
        };

        static void Floor(BuildingData d, BuilderSelection sel)
        {
            if (!d.TryFind(sel.PartId, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Floor, i, sel.PartId);
            var fl = f.plan.floors[i];
            var id = fl.id;
            Title("Floor");
            PlanFields.Info("Outline", Follows(f.plan, fl.source, fl.follow));
            PlanFields.Info("Holes", fl.holes.Count.ToString());
            if (Fold("Shape"))
            {
                f.Toggle("Thickness From Level", fl.autoThickness, (q, v) => q.floors[i].autoThickness = v, "As thick as its level's slab.");
                if (fl.autoThickness)
                {
                    int l = f.plan.levels.FindIndex(x => x.id == fl.level);
                    PlanFields.ReadOnly("Thickness", l >= 0 ? Units.Length(f.plan.levels[l].slab) : "-", "Follows its level's slab. Turn off Thickness From Level to set it.");
                }
                else f.Length("Thickness", fl.thickness, (q, v) => q.floors[i].thickness = v, 0.01f, 1f);
                f.Length("Top Offset", fl.topOffset, (q, v) => q.floors[i].topOffset = v, -1f, 1f, "Raises its top from the level's floor.");
            }
            if (Fold("Stairwells"))
            {
                int wells = PlanGeometry.Floor(f.plan, i).wells.Count;
                f.Toggle("Cut Stairwells", fl.stairwells, (q, v) => q.floors[i].stairwells = v, "Stairs that come up through this floor cut their own hole, made from the stairs (it moves and goes with them).");
                if (fl.stairwells)
                    using (new EditorGUI.IndentLevelScope())
                    {
                        f.Length("Headroom", fl.headroom, (q, v) => q.floors[i].headroom = v, 1.5f, 3f, "Kept over every tread under the floor.");
                        f.Length("Margin", fl.stairwellMargin, (q, v) => q.floors[i].stairwellMargin = v, 0f, 0.5f, "Beside the stairs, on every side but the one they arrive at.");
                        PlanFields.Info("Stairwells", wells.ToString());
                    }
            }
            if (Fold("Surfaces"))
            {
                f.Material("Top", fl.topMaterial, (q, v) => q.floors[i].topMaterial = v);
                f.Material("Bottom", fl.bottomMaterial, (q, v) => q.floors[i].bottomMaterial = v);
                f.Material("Edges", fl.edgeMaterial, (q, v) => q.floors[i].edgeMaterial = v);
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Floor, i), q => PlanPaint.ResetOverrides(q, PartKind.Floor, i));
                UvFields(f, "UV Override", fl.uv, q => q.floors[i].uv, (q, u) => q.floors[i].uv = u, "the building's");
            }
            // M7.7: the selected hole
            if (DirectEdit.SelectedPart(out var sd, out var sid) && sd == d && fl.holes.FindIndex(x => x.id == sid) is int h && h >= 0 && Fold("Hole"))
            {
                var hole = fl.holes[h];
                Vector2 lo = hole.corners[0].position, hi = lo;
                foreach (var c in hole.corners) { lo = Vector2.Min(lo, c.position); hi = Vector2.Max(hi, c.position); }
                Vector2 mid = (lo + hi) * 0.5f, size = hi - lo;
                PlanFields.Info("Corners", hole.corners.Count.ToString());
                void Scale(BuildingPlan q, Vector2 by)
                {
                    var cs = q.floors[i].holes[h].corners;
                    for (int k = 0; k < cs.Count; k++) { var c = cs[k]; c.position = mid + Vector2.Scale(c.position - mid, by); cs[k] = c; }
                }
                f.Length("Width", size.x, (q, v) => Scale(q, new Vector2(v / Mathf.Max(1e-4f, size.x), 1f)), 0.1f, 50f, "Across, about its middle.");
                f.Length("Depth", size.y, (q, v) => Scale(q, new Vector2(1f, v / Mathf.Max(1e-4f, size.y))), 0.1f, 50f, "Front to back, about its middle.");
                Buttons(("Remove Hole", true, () => { if (DirectEdit.RemoveHole(d, sid)) Select(d, id); }));
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Floor, i);
            CutFold(d, fl.id);
            if (fl.rugs != null && fl.rugs.Count > 0 && Fold($"Rugs ({fl.rugs.Count})", false))
                foreach (var rug in fl.rugs)
                {
                    var rid = rug.id;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("Rug", $"{Units.Length(rug.width)} × {Units.Length(rug.depth)}");
                        if (GUILayout.Button("Select", GUILayout.Width(60f))) Select(d, rid);
                    }
                }
            Buttons(("Add Rug", true, () => AddRug(d, id)), ("Unlink Outline", fl.source != OutlineSource.Independent, () => DirectEdit.UnlinkFloor(d, id)), ("Select Building", true, () => SelectBuilding(d)));
        }

        static void Roof(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Roof, i, id);
            var r = f.plan.roofs[i];
            Title("Roof");
            PlanFields.Info("Outline", Follows(f.plan, r.source, r.follow));
            PlanFields.Info("Parts", r.parts.Count.ToString());
            if (Fold("Shape"))
            {
                f.Enum("Type", r.type, (q, v) => q.roofs[i].type = v);
                if (r.type != RoofType.Flat) f.Angle("Pitch", r.pitch, (q, v) => q.roofs[i].pitch = v, 5f, 70f);
                f.Length("Overhang", r.overhang, (q, v) => q.roofs[i].overhang = v, 0f, 2f);
                f.Length("Thickness", r.thickness, (q, v) => q.roofs[i].thickness = v, 0.02f, 0.6f);
                if (r.type != RoofType.Flat) f.Toggle("Turn Ridge", r.turn, (q, v) => q.roofs[i].turn = v, "The ridge runs the other way.");
                f.Length("Raise", r.raise, (q, v) => q.roofs[i].raise = v, -2f, 4f, "Its eaves' height above the top of its level's walls.");
                if (r.type == RoofType.Flat) f.Length("Parapet", r.parapet, (q, v) => q.roofs[i].parapet = v, 0f, 1.5f);
            }
            if (r.type != RoofType.Flat && r.type != RoofType.Hip && Fold("Gables"))
            {
                f.Toggle("Fill Gables", r.fillGables, (q, v) => q.roofs[i].fillGables = v, "Walls up to the roof under its gable ends.");
                if (r.fillGables) f.Length("Gable Thickness", r.gableThickness, (q, v) => q.roofs[i].gableThickness = v, 0.02f, 1f);
            }
            if (Fold("Details", false))
            {
                f.Toggle("Ceiling", r.ceiling, (q, v) => q.roofs[i].ceiling = v);
                f.Toggle("Gutters", r.gutters, (q, v) => q.roofs[i].gutters = v);
                if (r.gutters) f.Toggle("Downpipes", r.downpipes, (q, v) => q.roofs[i].downpipes = v);
                if (r.type != RoofType.Flat) f.Toggle("Ridge Tiles", r.ridgeTiles, (q, v) => q.roofs[i].ridgeTiles = v);
            }
            if (Fold("Surfaces"))
            {
                f.Material("Roof", r.roofMaterial, (q, v) => q.roofs[i].roofMaterial = v);
                f.Material("Underside", r.undersideMaterial, (q, v) => q.roofs[i].undersideMaterial = v);
                f.Material("Edges", r.edgeMaterial, (q, v) => q.roofs[i].edgeMaterial = v);
                if (r.fillGables) f.Material("Gables", r.gableMaterial, (q, v) => q.roofs[i].gableMaterial = v);
                if (r.gutters) f.Material("Gutters", r.gutterMaterial, (q, v) => q.roofs[i].gutterMaterial = v);
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Roof, i), q => PlanPaint.ResetOverrides(q, PartKind.Roof, i));
                UvFields(f, "UV Override", r.uv, q => q.roofs[i].uv, (q, u) => q.roofs[i].uv = u, "the building's");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Roof, i);
            CutFold(d, r.id);
            if (Fold($"Roof Parts ({r.parts.Count})", false))
                foreach (var rp in r.parts)
                {
                    var pid = rp.id;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(rp.kind.ToString()), $"{Units.Length(rp.width)} × {Units.Length(rp.depth)}");
                        if (GUILayout.Button("Select", GUILayout.Width(60f))) Select(d, pid);
                    }
                }
            Buttons(("Add Roof Window", true, () => DirectEdit.AddRoofPartOnSlope(d, id, RoofPartKind.Window)),
                ("Add Solar Panels", true, () => DirectEdit.AddRoofPartOnSlope(d, id, RoofPartKind.Solar)),
                ("Add Water Heater", true, () => DirectEdit.AddRoofPartOnSlope(d, id, RoofPartKind.Solar, SolarKind.WaterHeater)));
            Buttons(("Add Chimney", true, () => DirectEdit.AddRoofPartOnSlope(d, id, RoofPartKind.Chimney)));
            bool independent = r.source == OutlineSource.Independent;
            if (independent && GUILayout.Button(new GUIContent("Follow The Wall Under It", "Ties the roof to the closed wall it sits on: move, reshape or thicken the wall and the roof goes along.")))
                if (DirectEdit.FollowWallUnder(d, id) is string why) PlanFields.Refused = why;
            if (independent && r.type != RoofType.Flat && !RoofMesher.CanSlope(PlanOps.ToNodes(PlanGeometry.RoofOutline(f.plan, r), true), r.type)
                && GUILayout.Button(new GUIContent("Make The Outline A Rectangle", "Sloped roofs need square corners: moves the corners onto the outline's bounding rectangle.")))
                DirectEdit.RectangleRoof(d, id);
            Buttons(("Unlink Outline", r.source != OutlineSource.Independent, () => DirectEdit.UnlinkRoof(d, id)), ("Select Building", true, () => SelectBuilding(d)));
        }

        static void RoofPart(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int roof = part.wall, k = part.index;
            var f = new PlanFields(d, PartKind.RoofPart, roof, id);
            var rp = f.plan.roofs[roof].parts[k];
            Title(rp.kind == RoofPartKind.Window ? "Roof Window" : rp.kind == RoofPartKind.Chimney ? "Chimney" : "Solar");
            PlanFields.Info("Kind", ObjectNames.NicifyVariableName(rp.kind.ToString()));
            if (Fold("Shape"))
            {
                if (rp.kind == RoofPartKind.Solar)
                {
                    f.Enum("Solar", rp.solar, (q, v) => q.roofs[roof].parts[k].solar = v);
                    f.Int("Columns", rp.columns, (q, v) => q.roofs[roof].parts[k].columns = v, 1, 12);
                    f.Int("Rows", rp.rows, (q, v) => q.roofs[roof].parts[k].rows = v, 1, 6);
                    f.Length("Panel Width", rp.panelWidth, (q, v) => q.roofs[roof].parts[k].panelWidth = v, 0.3f, 3f);
                    f.Length("Panel Length", rp.panelLength, (q, v) => q.roofs[roof].parts[k].panelLength = v, 0.3f, 3f);
                    f.Angle("Tilt", rp.tilt, (q, v) => q.roofs[roof].parts[k].tilt = v, 0f, 60f, "On a flat roof: how far the panels lean up.");
                }
                else
                {
                    f.Length("Width", rp.width, (q, v) => q.roofs[roof].parts[k].width = v, 0.1f, 4f);
                    f.Length("Depth", rp.depth, (q, v) => q.roofs[roof].parts[k].depth = v, 0.1f, 4f);
                }
                if (rp.kind == RoofPartKind.Window) f.Length("Frame Width", rp.frameWidth, (q, v) => q.roofs[roof].parts[k].frameWidth = v, 0.06f, 0.4f);
                if (rp.kind == RoofPartKind.Chimney)
                {
                    f.Length("Above The Ridge", rp.overRidge, (q, v) => q.roofs[roof].parts[k].overRidge = v, 0f, 3f);
                    f.Int("Pots", rp.pots, (q, v) => q.roofs[roof].parts[k].pots = v, 0, 4);
                }
                f.Angle("Turn", rp.turn, (q, v) => q.roofs[roof].parts[k].turn = v, -180f, 180f);
            }
            if (Fold("Surfaces"))
            {
                f.Material(rp.kind == RoofPartKind.Window ? "Frame" : "Material", rp.material, (q, v) => q.roofs[roof].parts[k].material = v);
                f.Material(rp.kind == RoofPartKind.Window ? "Glass" : "Second", rp.second, (q, v) => q.roofs[roof].parts[k].second = v);
                f.Material("Third", rp.third, (q, v) => q.roofs[roof].parts[k].third = v);
            }
            var roofId = f.plan.roofs[roof].id;
            Buttons(("Select Roof", true, () => Select(d, roofId)), ("Select Building", true, () => SelectBuilding(d)));
        }

        static void Stairs(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Stairs, i, id);
            var st = f.plan.stairs[i];
            Title("Stairs");
            f.Enum("Kind", st.kind, (q, v) => q.stairs[i].kind = v, "Straight (flights and landings) or spiral, round a post.");
            if (st.kind == StairsKind.Spiral) { Spiral(d, f, i, id, st); return; }
            PlanFields.Info("Flights and landings", st.modules.Count.ToString());
            if (Fold("Shape"))
            {
                f.Length("Width", st.width, (q, v) => q.stairs[i].width = v, 0.3f, 4f);
                f.Length("Going", st.going, (q, v) => q.stairs[i].going = v, 0.15f, 0.5f, "Each step's depth.");
                RiseFields(d, f, i, st);
                f.Toggle("Steps From Riser", st.autoSteps, (q, v) => q.stairs[i].autoSteps = v, "As many steps as the target riser height gives.");
                if (st.autoSteps) f.Length("Target Riser", st.targetRiser, (q, v) => q.stairs[i].targetRiser = v, 0.1f, 0.25f);
                f.Enum("Style", st.style, (q, v) => q.stairs[i].style = v);
                if (st.style == StairStyle.Slab) f.Length("Slab Thickness", st.slabThickness, (q, v) => q.stairs[i].slabThickness = v, 0.02f, 0.5f);
                f.Angle("Rotation", st.rotation, (q, v) => q.stairs[i].rotation = v, -180f, 180f);
            }
            if (Fold("Details", false))
            {
                f.Length("Nosing", st.nosing, (q, v) => q.stairs[i].nosing = v, 0f, 0.06f);
                if (st.nosing > 0f) f.Length("Nosing Thickness", st.nosingThickness, (q, v) => q.stairs[i].nosingThickness = v, 0.005f, 0.08f);
                if (st.modules.Count(m => m.kind == StairModuleKind.Flight) > 1) f.Length("U-Turn Gap", st.uTurnGap, (q, v) => q.stairs[i].uTurnGap = v, 0f, 1f);
            }
            if (Fold("Surfaces"))
            {
                f.Material("Steps", st.stepMaterial, (q, v) => q.stairs[i].stepMaterial = v);
                f.Material("Sides", st.sideMaterial, (q, v) => q.stairs[i].sideMaterial = v);
                f.Material("Underside", st.undersideMaterial, (q, v) => q.stairs[i].undersideMaterial = v);
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Stairs, i), q => PlanPaint.ResetOverrides(q, PartKind.Stairs, i));
                UvFields(f, "UV Override", st.uv, q => q.stairs[i].uv, (q, u) => q.stairs[i].uv = u, "the building's");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Stairs, i);
            ArrayFold(d, id);
            CutFold(d, id);
            var railing = f.plan.railings.FirstOrDefault(r => r.stairs == id);
            Buttons(("Select Railing", railing != null, () => Select(d, railing.id)), ("Select Building", true, () => SelectBuilding(d)));
        }

        // the level they climb to and their rise, shared by straight and spiral stairs
        static void RiseFields(BuildingData d, PlanFields f, int i, PlanStairs st)
        {
                f.Toggle("Rise From Level", st.autoRise, (q, v) => q.stairs[i].autoRise = v, "Climbs to the level they go up to.");
                if (st.autoRise)
                {
                    // M4.4: the level they arrive at, by its id: any level above theirs
                    var from = f.plan.levels.FirstOrDefault(l => l.id == st.level);
                    var above = f.plan.levels.Where(l => l.elevation > from.elevation + 1e-4f).OrderBy(l => l.elevation).ToList();
                    var target = PlanGeometry.StairsTarget(f.plan, st);
                    if (above.Count > 0)
                    {
                        int at = Mathf.Max(0, above.FindIndex(l => l.id == target));
                        var names = above.Select(l => $"Level {f.plan.levels.IndexOf(l) + 1} ({Units.Length(l.elevation)})").ToArray();
                        int to = EditorGUILayout.Popup(new GUIContent("Up To", "The level they arrive at: their rise follows it when the levels move."), at, names);
                        if (to != at) { var lid = above[to].id; PlanFields.Commit(d, "Up To", q => q.stairs[i].toLevel = lid); }
                    }
                    PlanFields.ReadOnly("Rise", Units.Length(PlanGeometry.StairsRise(f.plan, st)), above.Count > 0 ? "Follows the level they go up to. Turn off Rise From Level to set it." : "Up to this level's height (there is no level above).");
                }
                else f.Length("Rise", st.rise, (q, v) => q.stairs[i].rise = v, 0.1f, 8f);
        }

        // ------------------------------------------------------------------ cutters (M7.3)

        // on a part a cutter can cut: the cutters that cut it, or a new one
        static void CutFold(BuildingData d, PartId id)
        {
            var p = d.Plan;
            if (!Fold("Cut", false)) return;
            if (PlanCutters.Failed.TryGetValue(id, out var why)) EditorGUILayout.HelpBox("Its last cut failed, so it is shown uncut: " + why, MessageType.Warning);
            if (p.cutters != null)
                foreach (var c in p.cutters)
                    if (c.targetMode == CutTargetMode.SelectedParts && c.targets.Contains(id) && GUILayout.Button($"Select Cutter ({c.shape})", EditorStyles.miniButton)) Select(d, c.id);
            if (GUILayout.Button(new GUIContent("Add Cutter", "A box cutting this part only: move and size it in the Scene view or here."), EditorStyles.miniButton)) AddCutter(d, id);
        }

        /// <summary>A 1 m box cutter on a part (its middle), cutting it only; selected. One Undo step.</summary>
        internal static PartId AddCutter(BuildingData d, PartId part)
        {
            var p = d.Plan;
            if (!d.TryFind(part, out var found)) return PartId.None;
            var level = BuilderContext.LevelOf(d, part);
            float elevation = p.levels.Find(l => l.id == level).elevation;
            var c = new PlanCutter { targetMode = CutTargetMode.SelectedParts, targets = new List<PartId> { part } };
            switch (found.kind)
            {
                case PartKind.Wall:
                {
                    var w = p.walls[found.index];
                    Vector2 a = w.corners[0].position, b = w.corners[1 % w.corners.Count].position, m = (a + b) * 0.5f;
                    c.position = new Vector3(m.x, 1.2f, m.y);
                    c.rotation = Mathf.Atan2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg - 90f;
                    c.size = new Vector3(1f, 1f, w.thickness + 0.4f);
                    break;
                }
                case PartKind.Floor:
                {
                    var m = Vector2.zero; foreach (var q in p.floors[found.index].corners) m += q.position; m /= Mathf.Max(1, p.floors[found.index].corners.Count);
                    c.position = new Vector3(m.x, 0f, m.y);
                    break;
                }
                case PartKind.Roof:
                {
                    var m = Vector2.zero; foreach (var q in p.roofs[found.index].corners) m += q.position; m /= Mathf.Max(1, p.roofs[found.index].corners.Count);
                    c.position = new Vector3(m.x, p.levels.Find(l => l.id == level).height + 1f, m.y);
                    break;
                }
                case PartKind.Column: { var x = p.columns[found.index]; c.position = new Vector3(x.position.x, 1.2f, x.position.y); break; }
                case PartKind.Stairs: { var x = p.stairs[found.index]; c.position = new Vector3(x.position.x, 1f, x.position.y); break; }
                default: return PartId.None;
            }
            var made = PartId.None;
            if (!PlanFields.Commit(d, "Add Cutter", q => made = BuildingPlanOps.AddCutter(q, level, c))) return PartId.None;
            Select(d, made);
            return made;
        }

        static void Cutter(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Cutter, i, id);
            var c = f.plan.cutters[i];
            Title("Cutter");
            if (Fold("Shape"))
            {
                f.Enum("Shape", c.shape, (q, v) => q.cutters[i].shape = v);
                if (c.shape == PlanCutterShape.Prism) f.Int("Sides", c.sides, (q, v) => q.cutters[i].sides = v, 3, 64);
                if (c.shape == PlanCutterShape.Cylinder) f.Int("Segments", c.sides, (q, v) => q.cutters[i].sides = v, 8, 64);
                f.Length("Width", c.size.x, (q, v) => q.cutters[i].size.x = v, 0.01f, 50f);
                bool span = c.heightMode == CutterHeight.SpanLevels;
                if (span) PlanFields.ReadOnly("Height", Units.Length(PlanCutters.Height(f.plan, c)), "From its level's floor to the top of its Up To level: it follows their heights.");
                else f.Length("Height", c.size.y, (q, v) => q.cutters[i].size.y = v, 0.01f, 50f);
                f.Length("Depth", c.size.z, (q, v) => q.cutters[i].size.z = v, 0.01f, 50f);
                f.Length("X", c.position.x, (q, v) => q.cutters[i].position.x = v, -1000f, 1000f);
                if (!span) f.Length("Height Above Floor", c.position.y, (q, v) => q.cutters[i].position.y = v, -50f, 100f, "Its middle, above its level's floor.");
                f.Length("Z", c.position.z, (q, v) => q.cutters[i].position.z = v, -1000f, 1000f);
                f.Angle("Rotation", c.rotation, (q, v) => q.cutters[i].rotation = v, -180f, 180f);
            }
            if (Fold("Levels"))
            {
                // M7.9d: the level it cuts up (or down) to, and whether its height follows the levels
                var levels = f.plan.levels.OrderBy(l => l.elevation).ToList();
                var names = new List<string> { "Its Own Level Only" };
                names.AddRange(levels.Where(l => l.id != c.level).Select(l => $"Level {f.plan.levels.IndexOf(l) + 1} ({Units.Length(l.elevation)})"));
                var ids = new List<PartId> { PartId.None };
                ids.AddRange(levels.Where(l => l.id != c.level).Select(l => l.id));
                int at = Mathf.Max(0, ids.IndexOf(c.toLevel));
                int to = EditorGUILayout.Popup(new GUIContent("Up To", "It cuts the parts of its level, this one and those between (what its box meets)."), at, names.ToArray());
                if (to != at) { var lid = ids[to]; PlanFields.Commit(d, "Cutter Up To", q => q.cutters[i].toLevel = lid); }
                var mode = (CutterHeight)EditorGUILayout.EnumPopup(new GUIContent("Height", "Manual: its own height. Span Levels: its levels' (from its level's floor to the top of Up To), following them."), c.heightMode);
                if (mode != c.heightMode)
                    PlanFields.Commit(d, "Cutter Height", q =>
                    {
                        var x = q.cutters[i];
                        if (mode == CutterHeight.Manual) PlanCutters.Freeze(q, x); // as tall as it cut
                        else x.heightMode = mode;
                    });
            }
            if (Fold("Targets"))
            {
                f.Enum("Target Mode", c.targetMode, (q, v) => q.cutters[i].targetMode = v, "Selected Parts: those listed (none: nothing is cut). The others: on its levels.");
                if (c.targetMode == CutTargetMode.SelectedParts)
                {
                    if (c.targets.Count == 0) EditorGUILayout.HelpBox("No part listed: it cuts nothing.", MessageType.Info);
                    foreach (var t in c.targets.ToList())
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            bool live = d.TryFind(t, out var tp);
                            bool copy = !live && PlanArrays.CopyOf(d, t, out _);
                            GUILayout.Label(live ? tp.kind.ToString() : copy ? "An array's copy" : "(gone)");
                            if (live && GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(55f))) Select(d, t);
                            var gone = t;
                            if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(60f))) PlanFields.Commit(d, "Cutter Target", q => q.cutters[i].targets.Remove(gone));
                        }
                }
                if (c.targetMode != CutTargetMode.SelectedParts && c.targetMode != CutTargetMode.AllFloors && f.plan.colliders == PartCollider.Simple)
                    EditorGUILayout.HelpBox("Stairs it cuts keep their ramp collider.", MessageType.None);
            }
            if (Fold("Surfaces")) f.Material("Cut Faces", c.material, (q, v) => q.cutters[i].material = v, "The faces the cut opens. Empty: the material of the part it cuts.");
            if (Fold("Presets", false)) Presets(d, PartKind.Cutter, i); // M7.8
            Buttons(("Delete Cutter", true, () => { if (PlanFields.Commit(d, "Delete Cutter", q => BuildingPlanOps.RemoveCutter(q, id))) SelectBuilding(d); }), ("Select Building", true, () => SelectBuilding(d)));
        }

        // ------------------------------------------------------------------ arrays (M7.2)

        // on a part an array can copy: its arrays, or a new one
        static void ArrayFold(BuildingData d, PartId id)
        {
            var p = d.Plan;
            if (!PlanArrays.Copies(p, id) || !Fold("Array", false)) return;
            if (p.openings.Exists(o => o.id == id))
            {
                // M7.9b: an opening's arrays
                foreach (var a in PlanArrays.Of(p, id).ToList())
                    if (GUILayout.Button($"Select Array ({(a.type == ArrayType.FillWall ? "Fill Wall" : "Linear")})", EditorStyles.miniButton)) Select(d, a.id);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Make Linear Array", "Copies of it along its wall, a spacing apart: they change with it."), EditorStyles.miniButton)) MakeArray(d, id, ArrayType.Linear);
                    if (GUILayout.Button(new GUIContent("Fill Wall", "Copies of it spread along its side between margins, spread again when the wall changes."), EditorStyles.miniButton)) MakeArray(d, id, ArrayType.FillWall);
                }
                return;
            }
            foreach (var a in PlanArrays.Of(p, id).ToList())
                if (GUILayout.Button(a.type == ArrayType.Mirror ? "Select Mirror" : $"Select Array ({a.type}, {a.countX}{(a.type == ArrayType.Grid ? " x " + a.countY : "")})", EditorStyles.miniButton)) Select(d, a.id);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Make Linear Array", "Copies of it in a row: made from it, so they change with it."), EditorStyles.miniButton)) MakeArray(d, id, ArrayType.Linear);
                if (GUILayout.Button(new GUIContent("Make Grid Array", "Copies of it in rows and columns."), EditorStyles.miniButton)) MakeArray(d, id, ArrayType.Grid);
                if (GUILayout.Button(new GUIContent("Make Mirror", "A mirrored copy of it: doors hinged the other side, stairs turning the other way."), EditorStyles.miniButton)) MakeArray(d, id, ArrayType.Mirror);
                if (GUILayout.Button(new GUIContent("Make Path Array", "Copies of it along a line of corners (drag them in the Scene view)."), EditorStyles.miniButton)) MakeArray(d, id, ArrayType.Path); // M7.9a
            }
            // M7.8: mirrored as a part of its own (not an array)
            if (GUILayout.Button(new GUIContent("Mirror...", "A mirrored part of its own: a copy beside it, or this one mirrored in its place."), EditorStyles.miniButton))
            {
                var menu = new GenericMenu();
                PlanMirror.Items(menu, "", d, id);
                menu.ShowAsContext();
            }
        }

        internal static PartId MakeArray(BuildingData d, PartId source, ArrayType type)
        {
            var made = PartId.None;
            PlanMirror.Extent(d.Plan, source, out var lo, out var hi, out float step); // its plan extent: a mirror goes just past it
            // M7.9b: an opening's: along its side, its width and a metre apart
            int oi = d.Plan.openings.FindIndex(o => o.id == source);
            if (oi >= 0 && type != ArrayType.Linear && type != ArrayType.FillWall) { BuilderToolRouter.Refuse("An opening's array is a row along its wall (Linear) or fills its side (Fill Wall)."); return PartId.None; }
            if (oi >= 0) step = d.Plan.openings[oi].width + 1f;
            if (!PlanFields.Commit(d, "Make Array", q =>
                {
                    made = BuildingPlanOps.AddArray(q, new[] { source }, 3, new Vector3(step, 0f, 0f));
                    if (oi >= 0) { var ao = BuildingPlanOps.Array(q, made); ao.type = type; ao.spacing = step; ao.fitByCount = true; ao.startMargin = ao.endMargin = 0.5f; ao.step = Vector3.zero; }
                    var a = BuildingPlanOps.Array(q, made);
                    a.type = type;
                    if (type == ArrayType.Grid) { a.countY = 2; a.secondStep = new Vector3(0f, 0f, step); }
                    if (type == ArrayType.Mirror) { a.countX = 2; a.mirrorPoint = new Vector3(hi.x + Mathf.Min(step, 2f) * 0.5f, 0f, (lo.y + hi.y) * 0.5f); a.mirrorNormal = Vector3.right; }
                    // M7.9a: from where it stands, along x and on round a corner
                    if (type == ArrayType.Path) { var o = (lo + hi) * 0.5f; a.path = new List<Vector2> { o, o + new Vector2(step * 2f, 0f), o + new Vector2(step * 2f, step * 2f) }; a.fitByCount = false; a.spacing = step; }
                })) return PartId.None;
            Select(d, made);
            return made;
        }

        static void Array(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Array, i, id);
            var a = f.plan.arrays[i];
            Title("Array");
            int copies = PlanArrays.Copies(d).Values.Count(c => c.array == id) + PlanArrays.FurnitureCopies(d, id);
            PlanFields.Info("Copies", copies.ToString());
            if (PlanArrays.CopyOf(d, PlanArrays.Picked, out var picked) && picked.array == id)
            {
                PlanFields.Info("Picked Copy", $"({picked.x}, {picked.y}) of its source");
                var pick = PlanArrays.Picked;
                Buttons(("Make Unique", true, () => { if (PlanArrays.MakeUnique(d, pick)) { PlanArrays.Picked = PartId.None; Select(d, pick); } }),
                        ("Remove Copy", true, () => { if (PlanArrays.Remove(d, pick)) PlanArrays.Picked = PartId.None; }));
            }
            int removed = a.excluded.Count(e => !e.unique);
            if (removed > 0 && GUILayout.Button($"Restore Copies ({removed})", EditorStyles.miniButton)) PlanArrays.Restore(d, id);
            if (Fold("Layout"))
            {
                f.Enum("Type", a.type, (q, v) => q.arrays[i].type = v);
                if (a.type == ArrayType.Mirror)
                {
                    f.Length("Mirror X", a.mirrorPoint.x, (q, v) => q.arrays[i].mirrorPoint.x = v, -1000f, 1000f, "A point of the mirror line, in the building's plan.");
                    f.Length("Mirror Z", a.mirrorPoint.z, (q, v) => q.arrays[i].mirrorPoint.z = v, -1000f, 1000f);
                    float angle = Mathf.Atan2(a.mirrorNormal.z, a.mirrorNormal.x) * Mathf.Rad2Deg;
                    f.Angle("Mirror Angle", angle, (q, v) => q.arrays[i].mirrorNormal = new Vector3(Mathf.Cos(v * Mathf.Deg2Rad), 0f, Mathf.Sin(v * Mathf.Deg2Rad)), -180f, 180f, "0: mirrored across X (the line runs along Z).");
                }
                else if (a.type == ArrayType.Path) PathFields(d, f, i, a); // M7.9a
                else if (a.sources.Count == 1 && f.plan.openings.Exists(o => o.id == a.sources[0])) OpeningFields(f, i, a); // M7.9b
                else f.Int(a.type == ArrayType.Grid ? "Count X" : "Count", a.countX, (q, v) => q.arrays[i].countX = v, 1, 1000, "How many, the source counted.");
                if (a.type != ArrayType.Mirror && a.type != ArrayType.Path && !(a.sources.Count == 1 && f.plan.openings.Exists(o => o.id == a.sources[0])))
                {
                    f.Length("Step X", a.step.x, (q, v) => q.arrays[i].step.x = v, -100f, 100f);
                    f.Length("Step Z", a.step.z, (q, v) => q.arrays[i].step.z = v, -100f, 100f);
                    f.Length("Step Up", a.step.y, (q, v) => q.arrays[i].step.y = v, -50f, 50f, "Columns, stairs and railings only.");
                }
                if (a.type == ArrayType.Grid)
                {
                    f.Int("Count Y", a.countY, (q, v) => q.arrays[i].countY = v, 1, 1000);
                    f.Length("Row Step X", a.secondStep.x, (q, v) => q.arrays[i].secondStep.x = v, -100f, 100f);
                    f.Length("Row Step Z", a.secondStep.z, (q, v) => q.arrays[i].secondStep.z = v, -100f, 100f);
                }
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Array, i); // M7.8
            if (Fold("Sources"))
                foreach (var s in a.sources)
                {
                    bool live = d.TryFind(s, out var sp);
                    if (GUILayout.Button(live ? "Select " + sp.kind : "(deleted)", EditorStyles.miniButton) && live) Select(d, s);
                }
            Buttons(("Delete Array", true, () => { if (PlanFields.Commit(d, "Delete Array", q => BuildingPlanOps.RemoveArray(q, id))) SelectBuilding(d); }), ("Select Building", true, () => SelectBuilding(d)));
        }

        // M7.9b: an opening's array: a row a spacing apart, or its side filled between margins
        static void OpeningFields(PlanFields f, int i, PlanArray a)
        {
            if (a.type == ArrayType.FillWall)
            {
                f.Toggle("Fit By Count", a.fitByCount, (q, v) => q.arrays[i].fitByCount = v, "This many spread between the margins; else as many as fit the spacing apart.");
                if (a.fitByCount) f.Int("Count", a.countX, (q, v) => q.arrays[i].countX = v, 1, 1000, "How many, the opening counted.");
                else f.Length("Spacing", a.spacing, (q, v) => q.arrays[i].spacing = v, 0.01f, 100f, "From one's middle to the next.");
                f.Length("Start Margin", a.startMargin, (q, v) => q.arrays[i].startMargin = v, 0f, 100f, "From the side's start to the first one's outer edge.");
                f.Length("End Margin", a.endMargin, (q, v) => q.arrays[i].endMargin = v, 0f, 100f, "From the last one's outer edge to the side's end.");
            }
            else
            {
                f.Int("Count", a.countX, (q, v) => q.arrays[i].countX = v, 1, 1000, "How many, the opening counted.");
                f.Length("Spacing", a.spacing, (q, v) => q.arrays[i].spacing = v, 0.01f, 100f, "Along its wall, from one's middle to the next.");
            }
        }

        // M7.9a: a Path array's settings and its corners (moved in the Scene view; added, removed and the path turned round here)
        static void PathFields(BuildingData d, PlanFields f, int i, PlanArray a)
        {
            PlanFields.Info("Elements", $"{PlanArrays.PathPlaces(a).Count} (the source included)");
            PlanFields.Info("Path Length", Units.Length(PlanArrays.PathLength(a.path, a.closed)));
            f.Toggle("Fit By Count", a.fitByCount, (q, v) => q.arrays[i].fitByCount = v, "This many spread along it; else as many as fit the spacing apart.");
            if (a.fitByCount) f.Int("Count", a.countX, (q, v) => q.arrays[i].countX = v, 1, 10000, "How many, the source counted.");
            else f.Length("Spacing", a.spacing, (q, v) => q.arrays[i].spacing = v, 0.01f, 100f, "Along the path, from one to the next.");
            f.Length("Start Margin", a.startMargin, (q, v) => q.arrays[i].startMargin = v, 0f, 100f, "From the path's start to the source's place on it.");
            if (!a.closed) f.Length("End Margin", a.endMargin, (q, v) => q.arrays[i].endMargin = v, 0f, 100f);
            f.Toggle("Closed", a.closed, (q, v) => q.arrays[i].closed = v, "Back round to its start (never two on the start).");
            f.Toggle("Turn With The Path", a.alongPath, (q, v) => q.arrays[i].alongPath = v, "Each copy turns as the path does.");
            for (int k = 0; k < a.path.Count; k++)
            {
                int at = k;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"Corner {k + 1}", $"{Units.Length(a.path[k].x)}, {Units.Length(a.path[k].y)}");
                    if (GUILayout.Button(new GUIContent("+", "A corner after this one, halfway to the next."), EditorStyles.miniButton, GUILayout.Width(22f)))
                        PlanFields.Commit(d, "Add Path Corner", q => { var pts = q.arrays[i].path; var next = at + 1 < pts.Count ? pts[at + 1] : pts[at] + (pts[at] - pts[Mathf.Max(0, at - 1)]); pts.Insert(at + 1, (pts[at] + next) * 0.5f); });
                    using (new EditorGUI.DisabledScope(a.path.Count <= (a.closed ? 3 : 2)))
                        if (GUILayout.Button(new GUIContent("-", "This corner removed."), EditorStyles.miniButton, GUILayout.Width(22f)))
                            PlanFields.Commit(d, "Remove Path Corner", q => q.arrays[i].path.RemoveAt(at));
                }
            }
            if (GUILayout.Button(new GUIContent("Reverse Path", "From its end to its start."), EditorStyles.miniButton)) PlanFields.Commit(d, "Reverse Path", q => q.arrays[i].path.Reverse());
        }

        static ColumnPreset columnPreset = ColumnPreset.Classical;

        // M7.1: as 2.43's column inspector
        static void Column(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Column, i, id);
            var c = f.plan.columns[i];
            Title("Column");
            if (Fold("Shape"))
            {
                f.Enum("Section", c.section, (q, v) => q.columns[i].section = v, "Square or rectangular, round, or a polygon.");
                f.Length(c.section == ColumnSection.Rectangle ? "Width" : "Diameter", c.width, (q, v) => q.columns[i].width = v, 0.02f, 4f);
                if (c.section == ColumnSection.Rectangle)
                {
                    f.Length("Depth", c.depth, (q, v) => q.columns[i].depth = v, 0.02f, 4f);
                    f.Length("Corner Radius", c.cornerRadius, (q, v) => q.columns[i].cornerRadius = v, 0f, 2f, "Half the width makes round ends.");
                    if (c.cornerRadius > 0f) f.Int("Corner Segments", c.cornerSegments, (q, v) => q.columns[i].cornerSegments = v, 1, 16);
                }
                else f.Int(c.section == ColumnSection.Round ? "Segments" : "Sides", c.sides, (q, v) => q.columns[i].sides = v, 3, 64);
                f.Toggle("Height From Level", c.autoHeight, (q, v) => q.columns[i].autoHeight = v, "Up to the underside of the next level's slab.");
                if (c.autoHeight) PlanFields.ReadOnly("Height", Units.Length(PlanGeometry.Column(f.plan, c).height), "Follows its level. Turn off Height From Level to set it.");
                else f.Length("Height", c.height, (q, v) => q.columns[i].height = v, 0.05f, 30f);
                f.Length("Base Offset", c.baseOffset, (q, v) => q.columns[i].baseOffset = v, -5f, 5f, "Up from its level's floor.");
                f.Angle("Rotation", c.rotation, (q, v) => q.columns[i].rotation = v, -180f, 180f);
            }
            if (Fold("Profile", false))
            {
                f.Length("Taper", c.taper, (q, v) => q.columns[i].taper = v, -0.5f, 0.5f, "How much thinner the shaft gets towards the top, on each side.");
                f.Length("Entasis", c.entasis, (q, v) => q.columns[i].entasis = v, -0.2f, 0.2f, "The shaft's gentle swelling. Needs more than one shaft segment.");
                f.Int("Shaft Segments", c.shaftSegments, (q, v) => q.columns[i].shaftSegments = v, 1, 32);
                f.Toggle("Cap Bottom", c.capBottom, (q, v) => q.columns[i].capBottom = v, "Close the bottom face (hidden when it stands on a floor).");
                PlanFields.Info("Rings", c.rings.Count.ToString());
                using (new EditorGUILayout.HorizontalScope())
                {
                    columnPreset = (ColumnPreset)EditorGUILayout.EnumPopup(new GUIContent("Base and Capital", "A profile preset: its rings, scaled to the column."), columnPreset);
                    if (GUILayout.Button("Apply", EditorStyles.miniButton, GUILayout.Width(50f)))
                    {
                        var preset = columnPreset;
                        PlanFields.Commit(d, "Column Profile", q =>
                        {
                            var x = q.columns[i];
                            var s = ColumnOps.Settings(x.section, preset);
                            float k = Mathf.Max(0.05f, x.section == ColumnSection.Rectangle ? Mathf.Min(x.width, x.depth) : x.width) / 0.4f;
                            x.rings = ColumnOps.Rings(preset, k);
                            x.taper = s.taper; x.entasis = s.entasis; x.shaftSegments = Mathf.Max(x.shaftSegments, s.shaftSegments);
                        });
                    }
                }
            }
            if (Fold("Surfaces"))
            {
                f.Material("Shaft", c.material, (q, v) => q.columns[i].material = v);
                f.Material("Base and Capital", c.trimMaterial, (q, v) => q.columns[i].trimMaterial = v, "Empty: the shaft's.");
                f.Material("Top and Bottom", c.capMaterial, (q, v) => q.columns[i].capMaterial = v, "Empty: the base and capital's.");
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Column, i), q => PlanPaint.ResetOverrides(q, PartKind.Column, i));
                UvFields(f, "UV Override", c.uv, q => q.columns[i].uv, (q, u) => q.columns[i].uv = u, "the building's");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Column, i);
            ArrayFold(d, id);
            CutFold(d, id);
            Buttons(("Place More Like This", true, () => { Select(d, id); PlaceColumnsTool.Activate(); }), ("Select Building", true, () => SelectBuilding(d)));
        }

        static void Railing(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Railing, i, id);
            var r = f.plan.railings[i];
            Title("Railing");
            bool onStairs = !r.stairs.IsNone;
            bool sloping = !onStairs && r.heights != null && r.heights.Count == r.points.Count && r.points.Count > 0;
            PlanFields.Info("Along", onStairs ? "its stairs" : sloping ? $"{r.points.Count} points, sloping as the stairs it was taken off" : $"{r.points.Count} points");
            if (onStairs && GUILayout.Button(new GUIContent("Detach from Stairs", "A railing of its own where it is: it keeps its slope and no longer follows the stairs.")))
                if (DirectEdit.DetachRailing(d, id) is string why) PlanFields.Refused = why;
            if (Fold("Shape"))
            {
                if (onStairs) f.Enum("Side", r.side, (q, v) => q.railings[i].side = v);
                else f.Toggle("Closed Loop", r.closed, (q, v) => q.railings[i].closed = v);
                f.Length("Height", r.height, (q, v) => q.railings[i].height = v, 0.3f, 2f);
                f.Length("Inset", r.inset, (q, v) => q.railings[i].inset = v, 0f, 0.5f, "How far in from the edge it stands.");
                f.Enum("Rail Shape", r.railShape, (q, v) => q.railings[i].railShape = v);
                f.Length("Rail Width", r.railWidth, (q, v) => q.railings[i].railWidth = v, 0.01f, 0.2f);
                if (r.railShape == RailingShape.Square) f.Length("Rail Height", r.railHeight, (q, v) => q.railings[i].railHeight = v, 0.01f, 0.2f);
                f.Toggle("Bottom Rail", r.bottomRail, (q, v) => q.railings[i].bottomRail = v);
                if (r.bottomRail) f.Length("Bottom Rail Top", r.bottomRailHeight, (q, v) => q.railings[i].bottomRailHeight = v, 0f, 0.5f);
            }
            if (Fold("Posts"))
            {
                f.Length("Post Size", r.postSize, (q, v) => q.railings[i].postSize = v, 0.01f, 0.3f);
                f.Enum("Post Cap", r.postCap, (q, v) => q.railings[i].postCap = v);
                f.Length("Max Post Spacing", r.postSpacing, (q, v) => q.railings[i].postSpacing = v, 0.3f, 4f);
            }
            if (Fold("Infill"))
            {
                f.Enum("Infill", r.infill, (q, v) => q.railings[i].infill = v);
                if (r.infill == RailingInfill.Balusters)
                {
                    f.Enum("Baluster Shape", r.balusterShape, (q, v) => q.railings[i].balusterShape = v);
                    f.Length("Baluster Size", r.balusterSize, (q, v) => q.railings[i].balusterSize = v, 0.005f, 0.1f);
                    f.Length("Baluster Gap", r.balusterGap, (q, v) => q.railings[i].balusterGap = v, 0.03f, 0.3f);
                    f.Toggle("Turned Balusters", r.turnedBalusters, (q, v) => q.railings[i].turnedBalusters = v);
                }
                if (r.infill == RailingInfill.Panel) f.Length("Panel Thickness", r.panelThickness, (q, v) => q.railings[i].panelThickness = v, 0.005f, 0.1f);
                if (r.infill == RailingInfill.Bars) f.Int("Bars", r.barCount, (q, v) => q.railings[i].barCount = v, 1, 12);
            }
            if (Fold("Surfaces"))
            {
                f.Material("Rail", r.railMaterial, (q, v) => q.railings[i].railMaterial = v);
                f.Material("Posts", r.postMaterial, (q, v) => q.railings[i].postMaterial = v);
                f.Material("Infill", r.infillMaterial, (q, v) => q.railings[i].infillMaterial = v);
                f.ResetOverride(PlanPaint.Overridden(f.plan, PartKind.Railing, i), q => PlanPaint.ResetOverrides(q, PartKind.Railing, i));
                UvFields(f, "UV Override", r.uv, q => q.railings[i].uv, (q, u) => q.railings[i].uv = u, "the building's");
            }
            if (Fold("Presets", false)) Presets(d, PartKind.Railing, i);
            ArrayFold(d, id);
            var stairs = r.stairs;
            Buttons(("Select Stairs", onStairs, () => Select(d, stairs)), ("Select Building", true, () => SelectBuilding(d)));
        }
    }
}
