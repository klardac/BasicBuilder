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
            foreach (var m in mats)
            {
                sb.Append('M');
                if (m != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out string guid, out long local)) sb.Append(guid).Append('/').Append(local);
                else sb.Append(m != null ? "#" + m.GetInstanceID() : "-");
                var map = SurfaceUv.For(m);
                F(map.tileSize.x); F(map.tileSize.y); F(map.rotation); F(map.offset.x); F(map.offset.y);
            }
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version); // lightmap UVs: in the mesh key, not here
            return sb.ToString();
        }
    }
}
