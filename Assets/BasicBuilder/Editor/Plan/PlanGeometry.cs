using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A 3.0 plan to the wall mesher's input, with no GameObject: the same <see cref="WallSpec"/> 2.43 makes from its wall
    /// components, joins included, in the building's own space. Mesh, picking, colliders and bake all start from here.
    /// </summary>
    internal static partial class PlanGeometry
    {
        /// <summary>Bumped when plan meshes change for the same plan.</summary>
        internal const string Version = "p1";

        /// <summary>From a level's floor up to the underside of the next level's slab.</summary>
        public static float ClearHeight(BuildingPlan p, PlanLevel level)
        {
            float slabAbove = 0f;
            int next = int.MaxValue;
            foreach (var l in p.levels)
                if (l.index > level.index && l.index < next) { next = l.index; slabAbove = l.slab; }
            return Mathf.Max(0.1f, level.height - slabAbove);
        }

        /// <summary>A wall's height as it is built: its level's clear height (less its base offset) with Height From Level, else its own.</summary>
        public static float WallHeight(BuildingPlan p, PlanWall w)
        {
            if (!w.autoHeight) return Mathf.Max(0.05f, w.height);
            int i = p.levels.FindIndex(l => l.id == w.level);
            return i < 0 ? Mathf.Max(0.05f, w.height) : Mathf.Max(0.05f, ClearHeight(p, p.levels[i]) - w.baseOffset);
        }

        internal static List<PlanPoint> Points(PlanWall w)
        {
            var r = new List<PlanPoint>(w.corners.Count);
            foreach (var c in w.corners) r.Add(new PlanPoint(c.position, c.radius));
            return r;
        }

        public static WallSpec Spec(BuildingPlan p, int index) => Spec(p, index, null);

        /// <summary>
        /// The wall as 2.43's mesher takes it, and in <paramref name="mats"/> its materials slot by slot, laid out as 2.43 lays
        /// them out: front, back, edges, reveals, then one per other material of its zones and lower part, then the openings'
        /// reveals, and a slot of its own for each opening's trim and sill.
        /// </summary>
        /// <summary>What a wall's material slot is (M6.5b): one of its four, a painted face, a zone, its lower part, or an opening's reveals, trim or sill.</summary>
        public enum SlotKind { Front, Back, Edge, Jamb, Face, Zone, Wainscot, OpeningJamb, Trim, Sill }

        /// <summary>A wall slot's kind, and which face, zone or opening (its place in its list) it is.</summary>
        public struct SlotRole
        {
            public SlotKind kind;
            public int index;
            public SlotRole(SlotKind kind, int index = -1) { this.kind = kind; this.index = index; }
        }

        public static WallSpec Spec(BuildingPlan p, int index, List<Material> mats) => Spec(p, index, mats, null);

        /// <summary>
        /// As above, and in <paramref name="roles"/> what each slot is. Every face, zone, reveal, trim and sill has a slot of its
        /// own (M6.5b), so each can be told apart and painted alone; slots of one material still share a submesh in the mesh.
        /// </summary>
        public static WallSpec Spec(BuildingPlan p, int index, List<Material> mats, List<SlotRole> roles)
        {
            var w = p.walls[index];
            var level = default(PlanLevel);
            for (int i = 0; i < p.levels.Count; i++) if (p.levels[i].id == w.level) { level = p.levels[i]; break; }
            float t = Mathf.Max(0.01f, w.thickness);
            var spec = new WallSpec
            {
                path = PlanOps.ToNodes(Points(w), w.closed),
                closed = w.closed && w.corners.Count >= 3,
                thickness = t,
                bottom = level.elevation + w.baseOffset,
                offset = PlanOps.CenterOffset(w.alignment, t),
            };
            spec.top = spec.bottom + (w.autoHeight ? Mathf.Max(0.05f, ClearHeight(p, level) - w.baseOffset) : Mathf.Max(0.05f, w.height));

            if (!spec.closed && w.autoJoin)
            {
                var others = new List<WallJoins.Other>();
                for (int k = 0; k < p.walls.Count; k++)
                {
                    var o = p.walls[k];
                    if (k == index || o.level != w.level || o.corners.Count < 2 || Mathf.Abs(o.baseOffset - w.baseOffset) > 0.5f) continue;
                    bool closed = o.closed && o.corners.Count >= 3;
                    var line = PlanOps.ToNodes(Points(o), closed).ConvertAll(n => n.p);
                    if (closed) line.Add(line[0]);
                    float ot = Mathf.Max(0.01f, o.thickness);
                    others.Add(new WallJoins.Other { id = k, line = line, closed = closed, thickness = ot, offset = PlanOps.CenterOffset(o.alignment, ot) });
                }
                WallJoins.Join(spec, index, others);
            }

            mats ??= new List<Material>(8);
            mats.Clear();
            mats.AddRange(Materials(p, w));
            roles?.Clear();
            roles?.AddRange(new[] { new SlotRole(SlotKind.Front), new SlotRole(SlotKind.Back), new SlotRole(SlotKind.Edge), new SlotRole(SlotKind.Jamb) });
            int? SlotOf(Material m, SlotRole role)
            {
                if (m == null) return null;
                mats.Add(m);
                roles?.Add(role);
                return mats.Count - 1;
            }
            // painted faces (M6.5a): the whole of their edge, wherever it is now, under the zones
            if (w.faces != null && w.faces.Count > 0)
            {
                float from = 0f;
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    float to = from + BuildingPlanOps.EdgeLength(w, e);
                    var edge = w.corners[e].edge;
                    for (int k = 0; k < w.faces.Count; k++)
                        // a face with a UV override alone: a slot of its own in the wall's material on that side
                        if (w.faces[k].edge == edge && SlotOf(w.faces[k].material ?? (w.faces[k].uv.on ? mats[w.faces[k].back ? 1 : 0] : null), new SlotRole(SlotKind.Face, k)) is int fs && to > from)
                            spec.zones.Add((w.faces[k].back ? -1 : 1, from, to, float.MaxValue, fs));
                    from = to;
                }
            }
            if (w.zones != null)
                for (int k = 0; k < w.zones.Count; k++)
                {
                    var z = w.zones[k];
                    if (z.to > z.from && SlotOf(z.material, new SlotRole(SlotKind.Zone, k)) is int zs)
                        spec.zones.Add((z.back ? -1 : 1, z.from, z.to, z.height > 0f ? spec.bottom + z.height : float.MaxValue, zs));
                }
            if (SlotOf(w.wainscotMaterial, new SlotRole(SlotKind.Wainscot)) is int low)
                foreach (int side in new[] { 1, -1 })
                    if (w.wainscotSides == MouldingSides.Both || w.wainscotSides == MouldingSides.Front == side > 0)
                        spec.zones.Add((side, 0f, float.MaxValue, spec.bottom + w.wainscotHeight, low));

            var theme = p.theme;
            var path = new WallPath(spec.path, spec.closed, spec.startCap, spec.endCap);
            for (int oi = 0; oi < p.openings.Count; oi++)
            {
                var o = p.openings[oi];
                if (o.wall != w.id) continue;
                var at = BuildingPlanOps.OpeningPoint(w, o);
                float s = path.Project(new Vector3(at.x, 0f, at.y), spec.offset, out _);
                float v0 = spec.bottom + (o.kind == OpeningKind.Door ? 0f : o.bottom);
                var os = new OpeningSpec
                {
                    s0 = s - o.width * 0.5f,
                    s1 = s + o.width * 0.5f,
                    v0 = v0,
                    v1 = v0 + o.height,
                    kind = o.kind,
                    shape = o.shape,
                    rise = o.archRise,
                    quarterSegments = Segments(o),
                    nicheDepth = BuildingPlanOps.NicheDepth(o), // the mesher keeps it 1 cm short of the thickness: never through
                    back = o.faceBack,
                    trim = o.trim,
                    trimSides = o.trimSides,
                    trimWidth = o.trimWidth,
                    trimDepth = o.trimDepth,
                    sill = o.sill,
                    sillDepth = o.sillDepth,
                    sillOverhang = o.sillOverhang,
                    sillThickness = o.sillThickness,
                };
                os.jambSlot = SlotOf(o.jambMaterial, new SlotRole(SlotKind.OpeningJamb, oi));
                if (o.trim || o.sill)
                {
                    // a trim always has a slot of its own, as in 2.43; a sill too (M6.5b), of the trim's material unless its own
                    var trim = Own(o.trimMaterial, theme != null ? theme.trim : null, mats[os.jambSlot ?? WallMesher.SlotJamb]);
                    os.trimSlot = SlotOf(trim, new SlotRole(SlotKind.Trim, oi));
                    if (o.sill) os.sillSlot = SlotOf(Own(o.sillMaterial, null, trim), new SlotRole(SlotKind.Sill, oi));
                }
                spec.openings.Add(os);
            }
            return spec;
        }

        // a part's own material, else its theme's (when there is one), else the one it falls back to: 2.43's ThemeOps.Pick
        static Material Own(Material own, Material themed, Material fallback) => own != null ? own : themed != null ? themed : fallback;

        /// <summary>
        /// The wall's four slots (front, back, edges, reveals), empty ones as 2.43 fills them: from the building's theme, else
        /// the defaults. A closed wall's face that looks out of it takes the theme's outside material, the other its inside one.
        /// </summary>
        public static Material[] Materials(BuildingPlan p, PlanWall w)
        {
            var t = p.theme;
            bool closed = w.closed && w.corners.Count >= 3;
            float area = closed ? PlanOps.Area(Points(w)) : 0f;
            Material Face(bool front) => t == null ? null : closed && area > 0f == front ? t.wallOutside : t.wallInside;
            var front = Own(w.frontMaterial, Face(true), BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial));
            return new[]
            {
                front,
                Own(w.backMaterial, Face(false), front),
                Own(w.edgeMaterial, t != null ? t.wallEdge : null, front),
                Own(w.jambMaterial, t != null ? t.reveal : null, front),
            };
        }

        /// <summary>Everything a wall's mesh is made of, and nothing else: no id, no building, no place in the world.</summary>
        public static string Signature(WallSpec s, Material[] mats)
        {
            var sb = new StringBuilder(256);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.closed ? 'C' : 'O');
            foreach (var n in s.path) { F(n.p.x); F(n.p.y); F(n.tangent.x); F(n.tangent.y); sb.Append(n.hard ? 'h' : 's'); }
            sb.Append('|'); F(s.thickness); F(s.bottom); F(s.top); F(s.offset);
            if (s.startCap is Vector2 a) { F(a.x); F(a.y); } else sb.Append('-');
            if (s.endCap is Vector2 b) { F(b.x); F(b.y); } else sb.Append('-');
            foreach (var hub in s.hubs) { sb.Append('H'); foreach (var v in hub) { F(v.x); F(v.y); } }
            foreach (var o in s.openings)
            {
                sb.Append('O'); F(o.s0); F(o.s1); F(o.v0); F(o.v1); F(o.rise); F(o.nicheDepth);
                sb.Append((int)o.kind).Append((int)o.shape).Append(o.quarterSegments).Append(o.back ? 'b' : 'f');
                sb.Append(o.jambSlot ?? -1).Append(',').Append(o.trimSlot ?? -1).Append(',').Append(o.sillSlot ?? -1).Append(',');
                if (o.trim) { sb.Append('T').Append((int)o.trimSides); F(o.trimWidth); F(o.trimDepth); }
                if (o.sill) { sb.Append('S'); F(o.sillDepth); F(o.sillOverhang); F(o.sillThickness); }
            }
            foreach (var z in s.zones) { sb.Append('Z').Append(z.side).Append(','); F(z.s0); F(z.s1); F(z.top); sb.Append(z.slot).Append(','); }
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version); // lightmap UVs: in the mesh key, not here
            return sb.ToString();
        }

        // A3.2: what of a part's materials its mesh depends on, and nothing else: how each slot maps its UVs. Which material it
        // is stays out (the renderer has it), so buildings that differ only in their materials share a mesh; which slots of the
        // building share one material (its submesh layout) is in the building's mesh key (PlanMeshes).
        static void Materials(StringBuilder sb, Material[] mats)
        {
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            foreach (var m in mats)
            {
                sb.Append('M');
                var map = SurfaceUv.For(m);
                F(map.tileSize.x); F(map.tileSize.y); F(map.rotation); F(map.offset.x); F(map.offset.y);
            }
        }

        // ------------------------------------------------------------------ floors

        /// <summary>A floor's slab, ready for <see cref="Shapes.Slab"/>: outline and holes in plan, bottom and top heights.</summary>
        internal struct FloorShape
        {
            public List<Node2> outline;
            public List<List<Node2>> holes;
            /// <summary>Stairwells made from the plan (M4.2): cut as holes, or as notches where they run over the edge.</summary>
            public List<List<Node2>> wells;
            public float bottom, top;
            /// <summary>The foundation skirt (M7.4): the outline's edges it hangs from (none: no skirt) and how far down it goes.</summary>
            public List<(Vector2 a, Vector2 b)> skirt;
            public float skirtBottom;
        }

        /// <summary>
        /// A floor's outline now, anticlockwise: its own corners, or the outer face of the closed wall it follows (as 2.43's
        /// floor under a wall), so it moves with that wall.
        /// </summary>
        public static List<PlanPoint> FloorOutline(BuildingPlan p, PlanFloor f)
        {
            List<PlanPoint> r;
            if (f.source == OutlineSource.FollowWall)
            {
                var w = BuildingPlanOps.Wall(p, f.follow);
                if (w == null || w.corners.Count < 3) return new List<PlanPoint>();
                r = OuterFace(w);
            }
            else if (f.source == OutlineSource.FollowRoom)
            {
                var room = BuildingPlanOps.Room(p, f.follow);
                r = room != null ? RoomOutline(p, room) : new List<PlanPoint>();
            }
            else
            {
                r = new List<PlanPoint>(f.corners.Count);
                foreach (var c in f.corners) r.Add(new PlanPoint(c.position, c.radius));
            }
            if (PlanOps.Area(r) < 0) r.Reverse();
            return r;
        }

        // a closed wall's outer face (the side with the larger area), as 2.43 puts a floor or roof under or on a wall
        static List<PlanPoint> OuterFace(PlanWall w)
        {
            float t = Mathf.Max(0.01f, w.thickness), centre = PlanOps.CenterOffset(w.alignment, t);
            var pts = Points(w);
            var a = PlanOps.OffsetLoop(pts, centre + t * 0.5f);
            var b = PlanOps.OffsetLoop(pts, centre - t * 0.5f);
            return Mathf.Abs(PlanOps.Area(a)) > Mathf.Abs(PlanOps.Area(b)) ? a : b;
        }

        /// <summary>
        /// A room's boundary, anticlockwise: each side's wall face (the edge's line, out to the room's side by half the wall;
        /// <paramref name="outer"/>: the face away from the room), one corner where each face meets the next. A wall shared by
        /// two rooms gives each its own face.
        /// </summary>
        public static List<PlanPoint> RoomOutline(BuildingPlan p, PlanRoom room, bool outer = false)
        {
            int n = room.sides.Count;
            var at = new Vector2[n];
            var dir = new Vector2[n];
            var start = new Vector2[n]; // where the side starts, walking round the room
            for (int i = 0; i < n; i++)
            {
                var s = room.sides[i];
                var w = BuildingPlanOps.Wall(p, s.wall);
                int e = w == null ? -1 : BuildingPlanOps.EdgeStart(w, s.edge);
                if (e < 0) return new List<PlanPoint>();
                Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                var u = (b - a).normalized;
                float t = Mathf.Max(0.01f, w.thickness), c = PlanOps.CenterOffset(w.alignment, t);
                float d = s.left != outer ? c - t * 0.5f : c + t * 0.5f; // + is to the right of travel
                at[i] = a + new Vector2(u.y, -u.x) * d;
                start[i] = (s.left ? a : b) + new Vector2(u.y, -u.x) * d;
                dir[i] = u;
            }
            var r = new List<PlanPoint>(n);
            for (int i = 0; i < n; i++)
            {
                int j = (i - 1 + n) % n;
                float cross = dir[j].x * dir[i].y - dir[j].y * dir[i].x;
                if (Mathf.Abs(cross) < 1e-6f)
                {
                    // in line: no corner between them; side by side (walls of two thicknesses along one line, M2.5b): a step
                    var onJ = at[j] + dir[j] * Vector2.Dot(start[i] - at[j], dir[j]);
                    if ((onJ - start[i]).sqrMagnitude > 1e-8f) { r.Add(new PlanPoint(onJ, 0f)); r.Add(new PlanPoint(start[i], 0f)); }
                    else r.Add(new PlanPoint(at[i], 0f));
                    continue;
                }
                float k = ((at[i].x - at[j].x) * dir[i].y - (at[i].y - at[j].y) * dir[i].x) / cross;
                r.Add(new PlanPoint(at[j] + dir[j] * k, 0f));
            }
            if (PlanOps.Area(r) < 0) r.Reverse();
            return r;
        }

        /// <summary>Whether a floor's outline comes from a wall: the wall it follows, or one with a side of the room it follows.</summary>
        public static bool Follows(BuildingPlan p, PlanFloor f, PartId wall) => Follows(p, f.source, f.follow, wall);

        public static bool Follows(BuildingPlan p, PlanRoof r, PartId wall) => Follows(p, r.source, r.follow, wall);

        static bool Follows(BuildingPlan p, OutlineSource source, PartId follow, PartId wall)
        {
            if (source == OutlineSource.FollowWall) return follow == wall;
            if (source != OutlineSource.FollowRoom) return false;
            var room = BuildingPlanOps.Room(p, follow);
            if (room == null) return false;
            foreach (var s in room.sides) if (s.wall == wall) return true;
            return false;
        }

        public static float FloorThickness(BuildingPlan p, PlanFloor f)
        {
            if (f.autoThickness)
                for (int i = 0; i < p.levels.Count; i++) if (p.levels[i].id == f.level) return Mathf.Max(0.01f, p.levels[i].slab);
            return Mathf.Max(0.01f, f.thickness);
        }

        public static FloorShape Floor(BuildingPlan p, int index)
        {
            var f = p.floors[index];
            float elevation = 0f;
            for (int i = 0; i < p.levels.Count; i++) if (p.levels[i].id == f.level) { elevation = p.levels[i].elevation; break; }
            float top = elevation + f.topOffset;
            var s = new FloorShape { outline = PlanOps.ToNodes(FloorOutline(p, f), true), holes = new List<List<Node2>>(f.holes.Count), top = top, bottom = top - FloorThickness(p, f) };
            foreach (var h in f.holes)
            {
                var pts = new List<PlanPoint>(h.corners.Count);
                foreach (var c in h.corners) pts.Add(new PlanPoint(c.position, c.radius));
                s.holes.Add(PlanOps.ToNodes(pts, true));
            }
            s.wells = f.stairwells ? Stairwells(p, f, s) : new List<List<Node2>>();
            if (Founded(p, f))
            {
                s.skirt = Skirt(p, f, s.outline);
                s.skirtBottom = Mathf.Min(s.bottom - 0.01f, elevation - p.foundationDepth);
            }
            return s;
        }

        /// <summary>Whether the floor has a foundation skirt: the building has one and the floor is on its first level (as 2.43's).</summary>
        public static bool Founded(BuildingPlan p, PlanFloor f) => p.foundationDepth > 0f && p.levels.Count > 0 && f.level == p.levels[0].id;

        // the outline's edges, anticlockwise, but those another floor of the level shares (inside the building)
        static List<(Vector2, Vector2)> Skirt(BuildingPlan p, PlanFloor f, List<Node2> outline)
        {
            var pts = outline.ConvertAll(n => n.p);
            float area = 0f;
            for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; area += a.x * b.y - b.x * a.y; }
            if (area < 0f) pts.Reverse();
            var shared = new List<List<Vector2>>();
            foreach (var g in p.floors) if (g != f && g.level == f.level) shared.Add(FloorOutline(p, g).ConvertAll(q => q.position));
            bool Shared(Vector2 a, Vector2 b)
            {
                foreach (var o in shared)
                    for (int i = 0; i < o.Count; i++)
                    {
                        Vector2 c = o[i], d = o[(i + 1) % o.Count];
                        if ((a - c).sqrMagnitude < 1e-6f && (b - d).sqrMagnitude < 1e-6f || (a - d).sqrMagnitude < 1e-6f && (b - c).sqrMagnitude < 1e-6f) return true;
                    }
                return false;
            }
            var r = new List<(Vector2, Vector2)>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                if ((b - a).sqrMagnitude > 1e-8f && !Shared(a, b)) r.Add((a, b));
            }
            return r;
        }

        /// <summary>
        /// The stairwells stairs cut into a floor they come up through, as 2.43's: over every tread with less than the floor's
        /// headroom under its slab, with its margin on every side but the one the stairs arrive at. Made from the plan each
        /// time, never stored: they move with the stairs and go with them; holes cut by hand are the floor's own (M4.2).
        /// </summary>
        static List<List<Node2>> Stairwells(BuildingPlan p, PlanFloor f, FloorShape s)
        {
            var wells = new List<List<Node2>>();
            float thickness = s.top - s.bottom, headroom = Mathf.Max(1.5f, f.headroom), margin = Mathf.Max(0f, f.stairwellMargin);
            foreach (var st in p.stairs)
            {
                if (st.kind == StairsKind.Spiral)
                {
                    // M7.5: over the steps with too little headroom, a slice round the axis (or a whole circle)
                    float over = s.top - StairsOrigin(p, st).y, rise = StairsRise(p, st);
                    if (over < 0.5f || over > rise + 0.06f) continue;
                    var sw = SpiralWell(p, st, over, thickness, headroom, margin);
                    if (sw != null && Overlaps(sw, s.outline)) wells.Add(sw);
                    continue;
                }
                var spec = Stairs(p, st);
                var origin = StairsOrigin(p, st);
                float up = s.top - origin.y; // the floor's top over the stairs' foot
                if (up < 0.5f || up > spec.rise + 0.06f) continue; // under them, or above where they arrive
                bool arrives = Mathf.Abs(up - spec.rise) <= 0.06f;
                var lay = StairMesher.Plan(spec);
                float need = up - thickness - headroom; // a tread above this has too little headroom
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
                bool any = false;
                void Take(StairMesher.Placed pl, float along0, float along1)
                {
                    foreach (float a in new[] { along0, along1 })
                        foreach (float c in new[] { pl.acrossMin, pl.acrossMax })
                        {
                            Vector3 q = pl.Point(a, c, 0f);
                            min = Vector2.Min(min, new Vector2(q.x, q.z));
                            max = Vector2.Max(max, new Vector2(q.x, q.z));
                            any = true;
                        }
                }
                foreach (var pl in lay.modules)
                {
                    if (pl.kind == StairModuleKind.Landing) { if (pl.y0 > need) Take(pl, 0f, pl.length); continue; }
                    for (int k = 1; k <= pl.steps; k++)
                        if (pl.y0 + k * lay.riser > need)
                        {
                            Take(pl, (k - 1) * spec.going - spec.nosing, pl.length);
                            break;
                        }
                }
                if (!any) continue;
                Vector3 e = lay.endDir;
                // where they arrive the well ends at the floor's edge; a floor they pass through has the margin all round
                if (!(arrives && e.x > 0.5f)) max.x += margin;
                if (!(arrives && e.x < -0.5f)) min.x -= margin;
                if (!(arrives && e.z > 0.5f)) max.y += margin;
                if (!(arrives && e.z < -0.5f)) min.y -= margin;
                var turn = StairsTurn(st);
                Node2 At(float x, float z) { var w = origin + turn * new Vector3(x, 0f, z); return new Node2(new Vector2(w.x, w.z)); }
                var well = new List<Node2> { At(max.x, min.y), At(max.x, max.y), At(min.x, max.y), At(min.x, min.y) };
                if (!Overlaps(well, s.outline)) continue; // stairs beside this floor
                wells.Add(well);
            }
            return wells;
        }

        static bool Overlaps(List<Node2> a, List<Node2> b)
        {
            foreach (var n in a) if (Shapes.PointInPolygon(n.p, b)) return true;
            foreach (var n in b) if (Shapes.PointInPolygon(n.p, a)) return true;
            return false;
        }

        /// <summary>
        /// The slab's pieces: its outline and holes, or, when a stairwell runs over its edge (or over another), the outline
        /// less the wells (as 2.43's notches), each piece with the holes in it. <paramref name="refused"/>: holes of its own it could not keep.
        /// </summary>
        public static List<(List<Node2> outline, List<List<Node2>> holes)> FloorParts(FloorShape s, List<int> refused = null)
        {
            var parts = new List<(List<Node2>, List<List<Node2>>)>();
            if (s.outline.Count < 3) return parts;
            if (s.wells == null || s.wells.Count == 0) { parts.Add((s.outline, s.holes)); return parts; }
            var all = new List<List<Node2>>(s.holes);
            all.AddRange(s.wells);
            int own = s.holes.Count;
            var pieces = Shapes.Notch(s.outline, all, i => i >= own);
            if (pieces == null) { parts.Add((s.outline, all)); return parts; }
            foreach (var piece in pieces)
            {
                var ph = piece.holes.ConvertAll(i => all[i]);
                ph.AddRange(piece.extra);
                parts.Add((piece.outline, ph));
            }
            if (refused != null)
                for (int i = 0; i < own; i++) if (!pieces.Exists(pc => pc.holes.Contains(i))) refused.Add(i);
            return parts;
        }

        /// <summary>Top, underside, edges; empty ones as 2.43 fills them (an edge with no material of its own takes the top's).</summary>
        public static Material[] FloorMaterials(BuildingPlan p, PlanFloor f)
        {
            var t = p.theme;
            var top = Own(f.topMaterial, t != null ? t.floor : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.floorMaterial));
            var bottom = Own(f.bottomMaterial, t != null ? t.ceiling : null, top);
            var edge = Own(f.edgeMaterial, t != null ? t.floorEdge : null, top);
            if (!Founded(p, f)) return new[] { top, bottom, edge };
            return new[] { top, bottom, edge, Own(p.foundationMaterial, t != null ? t.wallOutside : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial)) };
        }

        /// <summary>The slab, as 2.43's floor makes it; the holes it could not keep in <paramref name="refused"/>.</summary>
        public static void MeshFloor(MeshBuilder mb, FloorShape s, List<int> refused = null)
        {
            mb.EnsureSubmeshes(s.skirt != null ? 4 : 3);
            if (s.outline.Count < 3) return;
            if (s.wells == null || s.wells.Count == 0) Shapes.Slab(mb, s.outline, s.holes, s.bottom, s.top, 2, 0, 1, refused);
            else foreach (var (outline, holes) in FloorParts(s, refused)) Shapes.Slab(mb, outline, holes, s.bottom, s.top, 2, 0, 1);
            if (s.skirt == null) return;
            // the foundation skirt (M7.4): from the slab's bottom down, facing out like the edge, as 2.43's
            foreach (var (a, b) in s.skirt)
            {
                var d = b - a;
                var n = new Vector3(d.y, 0f, -d.x).normalized;
                PlanarFill.Add(mb, new List<Vector3> { new Vector3(a.x, s.skirtBottom, a.y), new Vector3(b.x, s.skirtBottom, b.y), new Vector3(b.x, s.bottom, b.y), new Vector3(a.x, s.bottom, a.y) },
                    n, UvFrame.Planar(n, new Vector3(0f, s.bottom, 0f)), 3);
            }
        }

        /// <summary>A floor whose holes all fit inside its outline (else the edit that made it so is stopped).</summary>
        public static bool FloorFits(BuildingPlan p, int index)
        {
            var s = Floor(p, index);
            return s.outline.Count >= 3 && Shapes.HolesFit(s.outline, s.holes);
        }

        // ------------------------------------------------------------------ roofs

        /// <summary>A roof's outline now, anticlockwise: its own corners, a followed wall's outer face, or a followed room's walls' outer faces.</summary>
        public static List<PlanPoint> RoofOutline(BuildingPlan p, PlanRoof roof)
        {
            List<PlanPoint> r;
            if (roof.source == OutlineSource.FollowWall)
            {
                var w = BuildingPlanOps.Wall(p, roof.follow);
                r = w != null && w.corners.Count >= 3 ? OuterFace(w) : new List<PlanPoint>();
            }
            else if (roof.source == OutlineSource.FollowRoom)
            {
                var room = BuildingPlanOps.Room(p, roof.follow);
                r = room != null ? RoomOutline(p, room, outer: true) : new List<PlanPoint>();
            }
            else
            {
                r = new List<PlanPoint>(roof.corners.Count);
                foreach (var c in roof.corners) r.Add(new PlanPoint(c.position, 0f));
            }
            for (int i = 0; i < r.Count; i++) { var q = r[i]; q.radius = 0f; r[i] = q; }
            if (PlanOps.Area(r) < 0) r.Reverse();
            return r;
        }

        // the wall a roof sits on: the one it follows, or the first of its room's
        static int RoofWall(BuildingPlan p, PlanRoof roof)
        {
            PartId id = roof.follow;
            if (roof.source == OutlineSource.FollowRoom) { var room = BuildingPlanOps.Room(p, roof.follow); id = room != null && room.sides.Count > 0 ? room.sides[0].wall : PartId.None; }
            else if (roof.source != OutlineSource.FollowWall) return -1;
            return p.walls.FindIndex(w => w.id == id);
        }

        /// <summary>The height (building space) the roof's underside meets its outline: its walls' top, else its level's top; plus its raise.</summary>
        public static float RoofBase(BuildingPlan p, PlanRoof roof)
        {
            int w = RoofWall(p, roof);
            if (w >= 0) return Spec(p, w).top + roof.raise;
            foreach (var l in p.levels) if (l.id == roof.level) return l.elevation + ClearHeight(p, l) + roof.raise;
            return roof.raise;
        }

        /// <summary>The gable walls' thickness: the walls' it follows, else its own.</summary>
        public static float RoofGableThickness(BuildingPlan p, PlanRoof roof)
        {
            int w = RoofWall(p, roof);
            return Mathf.Max(0.02f, w >= 0 ? p.walls[w].thickness : roof.gableThickness);
        }

        public static RoofSpec Roof(BuildingPlan p, int index, out float bottom)
        {
            var r = p.roofs[index];
            bottom = RoofBase(p, r);
            var spec = new RoofSpec
            {
                outline = PlanOps.ToNodes(RoofOutline(p, r), true),
                type = r.type,
                pitch = r.pitch,
                overhang = Mathf.Max(0f, r.overhang),
                thickness = Mathf.Max(0.02f, r.thickness),
                gableThickness = RoofGableThickness(p, r),
                turn = r.turn,
                fillGables = r.fillGables,
                ceiling = r.ceiling,
                gutters = r.gutters,
                downpipes = r.downpipes,
                ridgeTiles = r.ridgeTiles,
                parapet = r.parapet,
                ground = -bottom, // the building's origin, under the roof
            };
            if (r.parts != null)
                foreach (var rp in r.parts)
                    if (rp.kind == RoofPartKind.Window) // its hole in the roof, as 2.43's
                        spec.windows.Add(new RoofSpec.Window { name = rp.id.ToString(), middle = rp.at, width = rp.width, height = rp.depth });
            return spec;
        }

        /// <summary>The roof can be built as its type (a sloped one needs square corners; a shed one a rectangle).</summary>
        public static bool RoofFits(BuildingPlan p, int index)
        {
            var r = p.roofs[index];
            var outline = RoofOutline(p, r);
            return outline.Count >= 3 && (r.type == RoofType.Flat || RoofMesher.CanSlope(PlanOps.ToNodes(outline, true), r.type));
        }

        /// <summary>Roof, underside, eaves, gables, gutters; empty ones as 2.43 fills them.</summary>
        public static Material[] RoofMaterials(BuildingPlan p, PlanRoof r)
        {
            var t = p.theme;
            var roof = Own(r.roofMaterial, t != null ? t.roof : null, BuilderSystem.DefaultMaterial(null));
            var eaves = Own(r.edgeMaterial, t != null ? t.eaves : null, roof);
            return new[]
            {
                roof, Own(r.undersideMaterial, t != null ? t.ceiling : null, roof), eaves,
                Own(r.gableMaterial, t != null ? t.wallOutside : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial)),
                Own(r.gutterMaterial, t != null ? t.eaves : null, eaves),
            };
        }

        /// <summary>The roof as 2.43's roof makes it, lifted to where it sits in the building.</summary>
        public static void MeshRoof(MeshBuilder mb, RoofSpec s, float bottom)
        {
            RoofMesher.Build(mb, s);
            mb.Move(0, Vector3.zero, Quaternion.identity, new Vector3(0f, bottom, 0f));
        }

        public static string RoofSignature(RoofSpec s, float bottom, Material[] mats)
        {
            var sb = new StringBuilder(256);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append('R').Append((int)s.type).Append(s.turn ? 't' : '-').Append(s.fillGables ? 'g' : '-').Append(s.ceiling ? 'c' : '-')
                .Append(s.gutters ? 'u' : '-').Append(s.downpipes ? 'd' : '-').Append(s.ridgeTiles ? 'r' : '-');
            foreach (var n in s.outline) { F(n.p.x); F(n.p.y); sb.Append(n.hard ? 'h' : 's'); }
            sb.Append('|'); F(s.pitch); F(s.overhang); F(s.thickness); F(s.gableThickness); F(s.parapet); F(s.ground); F(bottom);
            foreach (var w in s.windows) { sb.Append('W'); F(w.middle.x); F(w.middle.y); F(w.width); F(w.height); }
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        public static string FloorSignature(FloorShape s, Material[] mats)
        {
            var sb = new StringBuilder(256);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append('F');
            foreach (var n in s.outline) { F(n.p.x); F(n.p.y); F(n.tangent.x); F(n.tangent.y); sb.Append(n.hard ? 'h' : 's'); }
            foreach (var h in s.holes) { sb.Append('H'); foreach (var n in h) { F(n.p.x); F(n.p.y); sb.Append(n.hard ? 'h' : 's'); } }
            if (s.wells != null) foreach (var h in s.wells) { sb.Append('W'); foreach (var n in h) { F(n.p.x); F(n.p.y); } }
            sb.Append('|'); F(s.bottom); F(s.top);
            if (s.skirt != null) { sb.Append('K'); F(s.skirtBottom); foreach (var (a, b) in s.skirt) { F(a.x); F(a.y); F(b.x); F(b.y); } }
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }
    }
}
