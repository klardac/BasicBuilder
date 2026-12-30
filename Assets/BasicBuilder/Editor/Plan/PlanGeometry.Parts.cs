using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A4.2: stairs, railings and the parts on roofs, made by 2.43's meshers in the building's space.</summary>
    internal static partial class PlanGeometry
    {
        static PlanLevel LevelOf(BuildingPlan p, PartId id)
        {
            foreach (var l in p.levels) if (l.id == id) return l;
            return default;
        }

        // ------------------------------------------------------------------ stairs

        public static StairSpec Stairs(BuildingPlan p, PlanStairs st) => new StairSpec
        {
            modules = new List<StairModule>(st.modules),
            width = Mathf.Max(0.3f, st.width),
            going = Mathf.Max(0.1f, st.going),
            rise = StairsRise(p, st),
            autoSteps = st.autoSteps,
            targetRiser = Mathf.Max(0.05f, st.targetRiser),
            style = st.style,
            slabThickness = Mathf.Max(0.02f, st.slabThickness),
            nosing = Mathf.Max(0f, st.nosing),
            nosingThickness = Mathf.Max(0.005f, st.nosingThickness),
            uTurnGap = Mathf.Max(0f, st.uTurnGap),
        };

        /// <summary>
        /// The level stairs arrive at: theirs (<see cref="PlanStairs.toLevel"/>) while it is above their own, else the next one
        /// up; none for stairs on the top level.
        /// </summary>
        public static PartId StairsTarget(BuildingPlan p, PlanStairs st)
        {
            var from = LevelOf(p, st.level);
            foreach (var l in p.levels) if (l.id == st.toLevel && !st.toLevel.IsNone && l.elevation > from.elevation + 1e-4f) return l.id;
            return BuildingPlanOps.LevelAbove(p, st.level);
        }

        /// <summary>Their rise: up to the floor of the level they arrive at (following its height), else as typed.</summary>
        public static float StairsRise(BuildingPlan p, PlanStairs st)
        {
            if (!st.autoRise) return Mathf.Max(0.05f, st.rise);
            var from = LevelOf(p, st.level);
            var to = StairsTarget(p, st);
            float top = to.IsNone ? from.elevation + from.height : LevelOf(p, to).elevation;
            return Mathf.Max(0.05f, top - from.elevation - st.baseOffset);
        }

        public static Vector3 StairsOrigin(BuildingPlan p, PlanStairs st) => new Vector3(st.position.x, LevelOf(p, st.level).elevation + st.baseOffset, st.position.y);

        public static Quaternion StairsTurn(PlanStairs st) => Quaternion.Euler(0f, st.rotation + (st.kind == StairsKind.Spiral ? st.spiral.startAngle : 0f), 0f);

        public static Material[] StairsMaterials(BuildingPlan p, PlanStairs st)
        {
            var step = Own(st.stepMaterial, p.theme != null ? p.theme.stairs : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.floorMaterial));
            var side = Own(st.sideMaterial, null, step);
            return new[] { step, side, Own(st.undersideMaterial, null, side) };
        }

        public static void MeshStairs(MeshBuilder mb, BuildingPlan p, PlanStairs st)
        {
            if (st.kind == StairsKind.Spiral) { MeshSpiral(mb, p, st); return; }
            StairMesher.Build(mb, Stairs(p, st), st.style == StairStyle.Ramp);
            mb.Move(0, Vector3.zero, StairsTurn(st), StairsOrigin(p, st));
        }

        public static string StairsSignature(BuildingPlan p, PlanStairs st, Material[] mats)
        {
            if (st.kind == StairsKind.Spiral) return SpiralSignature(p, st, mats);
            var sb = new StringBuilder(160);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            var s = Stairs(p, st);
            sb.Append('S');
            foreach (var m in s.modules) sb.Append((int)m.kind).Append(',').Append(m.steps).Append(',').Append((int)m.turn).Append(',').Append(m.depth.ToString("R", CultureInfo.InvariantCulture)).Append(';');
            F(s.width); F(s.going); F(s.rise); sb.Append(s.autoSteps ? 'a' : '-'); F(s.targetRiser); sb.Append((int)s.style).Append(',');
            F(s.slabThickness); F(s.nosing); F(s.nosingThickness); F(s.uTurnGap);
            var o = StairsOrigin(p, st); F(o.x); F(o.y); F(o.z); F(st.rotation);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ columns (M7.1)

        /// <summary>The column as 2.43's mesher takes it: its height up to the next level's slab when it follows its level.</summary>
        public static ColumnSpec Column(BuildingPlan p, PlanColumn c) => new ColumnSpec
        {
            section = c.section,
            width = Mathf.Max(0.02f, c.width),
            depth = Mathf.Max(0.02f, c.depth),
            cornerRadius = Mathf.Max(0f, c.cornerRadius),
            cornerSegments = Mathf.Max(1, c.cornerSegments),
            sides = Mathf.Max(3, c.sides),
            height = c.autoHeight ? Mathf.Max(0.05f, ClearHeight(p, LevelOf(p, c.level)) - c.baseOffset) : Mathf.Max(0.05f, c.height),
            taper = c.taper,
            entasis = c.entasis,
            shaftSegments = Mathf.Max(1, c.shaftSegments),
            rings = new List<ColumnRing>(c.rings ?? new List<ColumnRing>()),
            capBottom = c.capBottom,
        };

        public static Vector3 ColumnOrigin(BuildingPlan p, PlanColumn c) => new Vector3(c.position.x, LevelOf(p, c.level).elevation + c.baseOffset, c.position.y);

        public static Quaternion ColumnTurn(PlanColumn c) => Quaternion.Euler(0f, c.rotation, 0f);

        /// <summary>Shaft, rings, top and bottom: the column's own, else the theme's column material, else the wall default (as 2.43's).</summary>
        public static Material[] ColumnMaterials(BuildingPlan p, PlanColumn c)
        {
            var shaft = Own(c.material, p.theme != null ? p.theme.column : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial));
            var trim = Own(c.trimMaterial, null, shaft);
            return new[] { shaft, trim, Own(c.capMaterial, null, trim) };
        }

        public static string ColumnSignature(BuildingPlan p, PlanColumn c, Material[] mats)
        {
            var sb = new StringBuilder(160);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            var s = Column(p, c);
            sb.Append('K').Append((int)s.section).Append(',').Append(s.cornerSegments).Append(',').Append(s.sides).Append(',').Append(s.shaftSegments).Append(s.capBottom ? 'b' : '-');
            F(s.width); F(s.depth); F(s.cornerRadius); F(s.height); F(s.taper); F(s.entasis);
            foreach (var r in s.rings) { sb.Append((int)r.anchor).Append(','); F(r.height); F(r.offset); F(r.radius); sb.Append(r.segments).Append(';'); }
            var o = ColumnOrigin(p, c); F(o.x); F(o.y); F(o.z); F(c.rotation);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        public static void MeshColumn(MeshBuilder mb, BuildingPlan p, PlanColumn c)
        {
            ColumnMesher.Build(mb, Column(p, c));
            mb.Move(0, Vector3.zero, ColumnTurn(c), ColumnOrigin(p, c));
        }

        // ------------------------------------------------------------------ railings

        /// <summary>
        /// The railing as 2.43 makes it, in its own frame (its stairs', or on its level): <paramref name="turn"/> and
        /// <paramref name="at"/> put it in the building (2.43's UVs start at the railing's own origin).
        /// </summary>
        public static RailingSpec Railing(BuildingPlan p, PlanRailing rl, out Quaternion turn, out Vector3 at)
        {
            turn = Quaternion.identity; at = Vector3.zero;
            var st = rl.stairs.IsNone ? null : BuildingPlanOps.Stairs(p, rl.stairs);
            var spec = new RailingSpec
            {
                closed = st == null && rl.closed && rl.points.Count >= 3,
                height = Mathf.Max(0.3f, rl.height),
                railShape = rl.railShape,
                railWidth = Mathf.Max(0.01f, rl.railWidth),
                railHeight = Mathf.Max(0.01f, rl.railHeight),
                bottomRail = rl.bottomRail,
                bottomRailHeight = Mathf.Max(0f, rl.bottomRailHeight),
                postSize = Mathf.Max(0.01f, rl.postSize),
                postSpacing = Mathf.Max(0.3f, rl.postSpacing),
                infill = rl.infill,
                balusterShape = rl.balusterShape,
                balusterSize = Mathf.Max(0.005f, rl.balusterSize),
                balusterGap = Mathf.Max(0.03f, rl.balusterGap),
                panelThickness = Mathf.Max(0.005f, rl.panelThickness),
                barCount = Mathf.Max(1, rl.barCount),
                postCap = rl.postCap,
                turned = rl.turnedBalusters,
            };
            if (st != null)
            {
                // along its stairs, wherever they stand
                turn = StairsTurn(st);
                at = StairsOrigin(p, st);
                if (st.kind == StairsKind.Spiral) { spec.going = 0f; spec.path.AddRange(SpiralRail(p, st, rl)); return spec; } // as 2.43 (no treads: one helix)
                var ss = Stairs(p, st);
                spec.going = ss.going;
                spec.path.AddRange(RailingMesher.FromStairs(ss, rl.side, rl.inset));
                return spec;
            }
            at = new Vector3(0f, LevelOf(p, rl.level).elevation + rl.baseOffset, 0f);
            if (rl.heights != null && rl.heights.Count == rl.points.Count && rl.points.Count >= 2)
            {
                // taken off its stairs: it keeps their slope (a sloping part steps with treads of its going)
                spec.going = Mathf.Max(0.05f, rl.going);
                int last = rl.points.Count - 1;
                for (int i = 0; i < rl.points.Count; i++)
                {
                    var node = new RailNode
                    {
                        p = new Vector3(rl.points[i].x, rl.heights[i], rl.points[i].y), hard = true,
                        pitch = i + 1 < rl.points.Count && Mathf.Abs(rl.heights[i + 1] - rl.heights[i]) > 1e-4f,
                    };
                    if (rl.smooth && i > 0 && i < last)
                    {
                        // off spiral stairs: the helix it was (its tangent the chord between its neighbours, flat), no treads
                        var t = rl.points[i + 1] - rl.points[i - 1];
                        node.hard = false; node.tangent = new Vector3(t.x, 0f, t.y).normalized;
                    }
                    if (rl.smooth) node.pitch = false;
                    spec.path.Add(node);
                }
                spec.closed = false;
                return spec;
            }
            var points = new List<PlanPoint>(rl.points.Count);
            foreach (var q in rl.points) points.Add(new PlanPoint(q.x, q.y));
            spec.path.AddRange(RailingMesher.FromPlan(points, spec.closed));
            return spec;
        }

        public static void MeshRailing(MeshBuilder mb, RailingSpec spec, Quaternion turn, Vector3 at)
        {
            RailingMesher.Build(mb, spec);
            mb.Move(0, Vector3.zero, turn, at);
        }

        public static Material[] RailingMaterials(BuildingPlan p, PlanRailing rl)
        {
            var rail = Own(rl.railMaterial, p.theme != null ? p.theme.railing : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial));
            var post = Own(rl.postMaterial, null, rail);
            return new[] { rail, post, Own(rl.infillMaterial, null, post) };
        }

        public static string RailingSignature(RailingSpec s, Quaternion turn, Vector3 at, Material[] mats)
        {
            var sb = new StringBuilder(256);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append('L');
            F(turn.x); F(turn.y); F(turn.z); F(turn.w); F(at.x); F(at.y); F(at.z);
            foreach (var n in s.path) { F(n.p.x); F(n.p.y); F(n.p.z); F(n.tangent.x); F(n.tangent.z); sb.Append(n.hard ? 'h' : 's').Append(n.pitch ? 'p' : '-').Append(n.breakAfter ? 'b' : '-'); }
            sb.Append(s.closed ? 'c' : '-'); F(s.height); sb.Append((int)s.railShape).Append(','); F(s.railWidth); F(s.railHeight); sb.Append(s.bottomRail ? 'r' : '-');
            F(s.bottomRailHeight); F(s.postSize); F(s.postSpacing); sb.Append((int)s.infill).Append((int)s.balusterShape).Append(','); F(s.balusterSize);
            F(s.balusterGap); F(s.panelThickness); sb.Append(s.barCount).Append(','); F(s.going); sb.Append((int)s.postCap).Append(s.turned ? 't' : '-');
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ roof windows, chimneys, solar panels

        public static Material[] RoofPartMaterials(BuildingPlan p, PlanRoofPart rp)
        {
            var t = p.theme;
            switch (rp.kind)
            {
                case RoofPartKind.Window:
                    var frame = Own(rp.material, t != null ? t.frame : null, BuilderSystem.DefaultMaterial(null));
                    return new[] { frame, Own(rp.second, t != null ? t.glass : null, frame) };
                case RoofPartKind.Chimney:
                    var stack = Own(rp.material, t != null ? t.wallOutside : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial));
                    return new[] { stack, Own(rp.second, t != null ? t.trim : null, stack) };
                default:
                    var panel = Own(rp.material, null, BuilderSystem.DefaultMaterial(null));
                    var mount = Own(rp.second, null, panel);
                    return new[] { panel, mount, Own(rp.third, null, mount) };
            }
        }

        /// <summary>
        /// The part on its roof's surface (<paramref name="surface"/>, the roof lifted by <paramref name="bottom"/>), as 2.43
        /// places and builds it: a window lies on the slope, a chimney stands upright from in the roof to over its ridge, solar
        /// panels lie on the slope or stand tilted on a flat roof. False (nothing made) when it is not over its roof.
        /// </summary>
        public static bool MeshRoofPart(MeshBuilder mb, RoofMesher.Surface surface, float bottom, PlanRoofPart rp)
        {
            if (!surface.At(rp.at, out float y, out var normal, out var up)) return false;
            var yaw = Quaternion.Euler(0f, rp.turn, 0f);
            Quaternion turn;
            switch (rp.kind)
            {
                case RoofPartKind.Window:
                    RoofPartMesher.Window(mb, rp.width, rp.depth, rp.frameWidth);
                    turn = Quaternion.LookRotation(normal, up);
                    break;
                case RoofPartKind.Chimney:
                    // its feet are in the roof's thickness, under each of its corners
                    var feet = new float[4];
                    for (int i = 0; i < 4; i++)
                    {
                        var c = new Vector3(rp.at.x, 0f, rp.at.y) + yaw * new Vector3(i == 1 || i == 2 ? rp.width * 0.5f : -rp.width * 0.5f, 0f, i >= 2 ? rp.depth * 0.5f : -rp.depth * 0.5f);
                        feet[i] = (surface.At(new Vector2(c.x, c.z), out float at, out _, out _) ? at - y : 0f) - surface.Thickness * 0.5f - rp.down;
                    }
                    RoofPartMesher.Chimney(mb, rp.width, rp.depth, feet, Mathf.Max(0.3f, surface.Ridge + rp.overRidge - y), rp.pots);
                    turn = yaw;
                    break;
                default:
                    bool flat = normal.y > 0.999f;
                    if (flat) up = yaw * Vector3.forward;
                    RoofPartMesher.Solar(mb, rp.solar, rp.columns, rp.rows, rp.panelWidth, rp.panelLength, flat ? rp.tilt : 0f);
                    turn = Quaternion.LookRotation(normal, up);
                    break;
            }
            mb.Move(0, Vector3.zero, turn, new Vector3(rp.at.x, bottom + y, rp.at.y));
            return true;
        }

        /// <summary>A roof part's signature: its roof's (it sits on its surface) and its own values.</summary>
        public static string RoofPartSignature(string roof, PlanRoofPart rp, Material[] mats)
        {
            var sb = new StringBuilder(roof.Length + 128);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append('P').Append((int)rp.kind).Append(',');
            F(rp.at.x); F(rp.at.y); F(rp.turn); F(rp.width); F(rp.depth); F(rp.frameWidth); F(rp.overRidge); F(rp.down);
            sb.Append(rp.pots).Append(',').Append((int)rp.solar).Append(',').Append(rp.columns).Append(',').Append(rp.rows).Append(',');
            F(rp.panelWidth); F(rp.panelLength); F(rp.tilt);
            Materials(sb, mats);
            sb.Append('|').Append(roof);
            return sb.ToString();
        }

        /// <summary>Where a part that is selected and moved in plan is (a roof part's middle, stairs' foot, a railing's first corner).</summary>
        public static bool PartPoint(BuildingPlan p, PartId id, out Vector3 at)
        {
            at = default;
            var rp = BuildingPlanOps.RoofPart(p, id, out var roof);
            if (rp != null)
            {
                int i = p.roofs.IndexOf(roof);
                var spec = Roof(p, i, out float bottom);
                float y = new RoofMesher.Surface(spec).At(rp.at, out float h, out _, out _) ? h : 0f;
                at = new Vector3(rp.at.x, bottom + y, rp.at.y);
                return true;
            }
            var st = BuildingPlanOps.Stairs(p, id);
            if (st != null) { at = StairsOrigin(p, st); return true; }
            if (MouldingPoint(p, id, out at)) return true;
            if (RugPoint(p, id, out at)) return true;
            var fu = BuildingPlanOps.Furniture(p, id); // M9.7
            if (fu != null) { at = PlanFurnitureDraw.Pose(p, fu).GetColumn(3); return true; }
            var rl = BuildingPlanOps.Railing(p, id);
            if (rl == null) return false;
            if (!rl.stairs.IsNone) { var s = BuildingPlanOps.Stairs(p, rl.stairs); if (s == null) return false; at = StairsOrigin(p, s); return true; }
            if (rl.points.Count == 0) return false;
            at = new Vector3(rl.points[0].x, LevelOf(p, rl.level).elevation + rl.baseOffset, rl.points[0].y);
            return true;
        }
    }
}
