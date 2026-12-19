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
    internal static class PlanGeometry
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

        static List<PlanPoint> Points(PlanWall w)
        {
            var r = new List<PlanPoint>(w.corners.Count);
            foreach (var c in w.corners) r.Add(new PlanPoint(c.position, c.radius));
            return r;
        }

        public static WallSpec Spec(BuildingPlan p, int index)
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

            if (!spec.closed)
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

            var path = new WallPath(spec.path, spec.closed, spec.startCap, spec.endCap);
            foreach (var o in p.openings)
            {
                if (o.wall != w.id) continue;
                var at = BuildingPlanOps.OpeningPoint(w, o);
                float s = path.Project(new Vector3(at.x, 0f, at.y), spec.offset, out _);
                float v0 = spec.bottom + (o.kind == OpeningKind.Door ? 0f : o.bottom);
                spec.openings.Add(new OpeningSpec
                {
                    s0 = s - o.width * 0.5f,
                    s1 = s + o.width * 0.5f,
                    v0 = v0,
                    v1 = v0 + o.height,
                    kind = o.kind,
                    shape = o.shape,
                    rise = o.archRise,
                    quarterSegments = 4,
                    nicheDepth = 0.1f,
                    back = o.faceBack,
                });
            }
            return spec;
        }

        /// <summary>The wall's four slots (front, back, edges, reveals), empty ones as 2.43 fills them.</summary>
        public static Material[] Materials(PlanWall w)
        {
            var front = w.frontMaterial != null ? w.frontMaterial : BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial);
            return new[] { front, w.backMaterial ? w.backMaterial : front, w.edgeMaterial ? w.edgeMaterial : front, w.jambMaterial ? w.jambMaterial : front };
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
            }
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version); // lightmap UVs: in the mesh key, not here
            return sb.ToString();
        }

        static void Materials(StringBuilder sb, Material[] mats)
        {
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            foreach (var m in mats)
            {
                sb.Append('M');
                if (m != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out string guid, out long local)) sb.Append(guid).Append('/').Append(local);
                else sb.Append(m != null ? "#" + m.GetInstanceID() : "-");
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
            public float bottom, top;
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
                dir[i] = u;
            }
            var r = new List<PlanPoint>(n);
            for (int i = 0; i < n; i++)
            {
                int j = (i - 1 + n) % n;
                float cross = dir[j].x * dir[i].y - dir[j].y * dir[i].x;
                if (Mathf.Abs(cross) < 1e-6f) { r.Add(new PlanPoint(at[i], 0f)); continue; } // in line: no corner between them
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
            return s;
        }

        /// <summary>Top, underside, edges; empty ones as 2.43 fills them (an edge with no material of its own takes the top's).</summary>
        public static Material[] FloorMaterials(PlanFloor f)
        {
            var top = f.topMaterial != null ? f.topMaterial : BuilderSystem.DefaultMaterial(BuilderSettings.instance.floorMaterial);
            return new[] { top, f.bottomMaterial ? f.bottomMaterial : top, f.edgeMaterial ? f.edgeMaterial : top };
        }

        /// <summary>The slab, as 2.43's floor makes it; the holes it could not keep in <paramref name="refused"/>.</summary>
        public static void MeshFloor(MeshBuilder mb, FloorShape s, List<int> refused = null)
        {
            mb.EnsureSubmeshes(3);
            if (s.outline.Count < 3) return;
            Shapes.Slab(mb, s.outline, s.holes, s.bottom, s.top, 2, 0, 1, refused);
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
            return new RoofSpec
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
        }

        /// <summary>The roof can be built as its type (a sloped one needs square corners; a shed one a rectangle).</summary>
        public static bool RoofFits(BuildingPlan p, int index)
        {
            var r = p.roofs[index];
            var outline = RoofOutline(p, r);
            return outline.Count >= 3 && (r.type == RoofType.Flat || RoofMesher.CanSlope(PlanOps.ToNodes(outline, true), r.type));
        }

        /// <summary>Roof, underside, eaves, gables, gutters; empty ones as 2.43 fills them.</summary>
        public static Material[] RoofMaterials(PlanRoof r)
        {
            var roof = r.roofMaterial != null ? r.roofMaterial : BuilderSystem.DefaultMaterial(null);
            var eaves = r.edgeMaterial != null ? r.edgeMaterial : roof;
            return new[] { roof, r.undersideMaterial ? r.undersideMaterial : roof, eaves,
                r.gableMaterial ? r.gableMaterial : BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial), r.gutterMaterial ? r.gutterMaterial : eaves };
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
            sb.Append('|'); F(s.bottom); F(s.top);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }
    }
}
