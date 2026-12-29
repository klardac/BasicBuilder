using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M7.5: a wall's mouldings, made by 2.43's moulding mesher along the wall's path in the building's space.</summary>
    internal static partial class PlanGeometry
    {
        /// <summary>What a moulding is made from: its wall's path, its profile, its height and the stretches it leaves out.</summary>
        internal sealed class MouldingSpec
        {
            public WallSpec wall;
            public WallPath path;
            public List<Node2> section;
            public float y0;
            public MouldingSides sides;
            /// <summary>Stations along the wall left out: openings it stops at, edges it does not run along. Sorted.</summary>
            public readonly List<(float s0, float s1)> cuts = new List<(float, float)>();
            public float XFront => wall.offset + wall.thickness * 0.5f;
            public float XBack => wall.offset - wall.thickness * 0.5f;
        }

        /// <summary>Moulding <paramref name="m"/> of wall <paramref name="wallIndex"/>; null when it has nothing to show.</summary>
        public static MouldingSpec Moulding(BuildingPlan p, int wallIndex, PlanMoulding m)
        {
            var w = p.walls[wallIndex];
            if (m?.profile == null || w.corners.Count < 2) return null;
            var section = MouldingMesher.Section(m.profile);
            if (section.Count < 3) return null;
            var spec = Spec(p, wallIndex);
            var s = new MouldingSpec
            {
                wall = spec,
                path = new WallPath(spec.path, spec.closed, spec.startCap, spec.endCap),
                section = section,
                y0 = m.anchor == MouldingAnchor.Bottom ? spec.bottom + m.heightOffset : spec.top - m.heightOffset,
                sides = m.sides,
            };
            float yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var n in section) { yMin = Mathf.Min(yMin, s.y0 + n.p.y); yMax = Mathf.Max(yMax, s.y0 + n.p.y); }
            if (m.stopAtOpenings)
            {
                // as 2.43: an opening with its trim and sill, and what its window model hangs beside or under it
                int k = 0;
                foreach (var o in p.openings)
                {
                    if (o.wall != w.id) continue;
                    var os = spec.openings[k++];
                    float tw = os.trim ? os.trimWidth : 0f;
                    float v0 = os.kind == OpeningKind.Door ? spec.bottom : os.v0 - tw - (os.sill ? os.sillThickness : 0f);
                    float beside = tw + (os.sill ? os.sillOverhang : 0f);
                    if (o.fill == OpeningFill.Generated && o.model.style == OpeningModelStyle.Window)
                    {
                        if (o.model.shutters && o.shape != OpeningShape.Circle) beside = Mathf.Max(beside, tw + 0.02f + o.width * 0.5f);
                        if (o.model.flowerBox) v0 = Mathf.Min(v0, os.v0 - (os.sill ? os.sillThickness : tw) - 0.2f);
                    }
                    if (v0 < yMax && os.v1 + tw > yMin) s.cuts.Add((os.s0 - beside, os.s1 + beside));
                }
            }
            // the edges it does not run along (none listed: all of them)
            if (m.edges != null && m.edges.Count > 0)
            {
                float L = s.path.Length;
                int n = w.corners.Count;
                for (int e = 0; e < w.EdgeCount; e++)
                {
                    if (m.edges.Contains(w.corners[e].edge)) continue;
                    float a = e == 0 ? 0f : Station(s, w.corners[e].position);
                    float b = w.closed && e == n - 1 || !w.closed && e == n - 2 ? L : Station(s, w.corners[e + 1].position);
                    s.cuts.Add((a, b));
                }
            }
            s.cuts.Sort((a, b) => a.s0.CompareTo(b.s0));
            return s;
        }

        static float Station(MouldingSpec s, Vector2 corner) => s.path.Project(new Vector3(corner.x, 0f, corner.y), s.wall.offset, out _);

        /// <summary>Its one slot: its own material, else the theme's trim, else the default wall material (2.43's).</summary>
        public static Material[] MouldingMaterials(BuildingPlan p, PlanMoulding m) =>
            new[] { Own(m.material, p.theme != null ? p.theme.trim : null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial)) };

        public static string MouldingSignature(MouldingSpec s, PlanMoulding m, Material[] mats)
        {
            var sb = new StringBuilder(256);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append('M').Append(s.wall.closed ? 'C' : 'O');
            foreach (var n in s.wall.path) { F(n.p.x); F(n.p.y); F(n.tangent.x); F(n.tangent.y); sb.Append(n.hard ? 'h' : 's'); }
            sb.Append('|'); F(s.XFront); F(s.XBack); F(s.y0); sb.Append((int)s.sides).Append(m.generateCollider ? 'c' : '-');
            if (s.wall.startCap is Vector2 a) { F(a.x); F(a.y); } else sb.Append('-');
            if (s.wall.endCap is Vector2 b) { F(b.x); F(b.y); } else sb.Append('-');
            sb.Append('P');
            foreach (var n in s.section) { F(n.p.x); F(n.p.y); sb.Append(n.hard ? 'h' : 's'); }
            sb.Append('X');
            foreach (var c in s.cuts) { F(c.s0); F(c.s1); }
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        public static void MeshMoulding(MeshBuilder mb, MouldingSpec s) =>
            MouldingMesher.Build(mb, s.path, s.XFront, s.XBack, s.sides, s.section, s.y0, new List<(float, float)>(s.cuts), 0, s.wall.startCap, s.wall.endCap);

        /// <summary>The moulding at <paramref name="index"/>, counted wall after wall as the mesh lists them.</summary>
        public static bool MouldingAt(BuildingPlan p, int index, out int wall, out int k)
        {
            wall = k = -1;
            if (index < 0) return false;
            for (int i = 0; i < p.walls.Count; i++)
            {
                int n = p.walls[i].mouldings?.Count ?? 0;
                if (index < n) { wall = i; k = index; return true; }
                index -= n;
            }
            return false;
        }

        /// <summary>Where a moulding is shown picked: the middle of its wall's first edge, at its height.</summary>
        static bool MouldingPoint(BuildingPlan p, PartId id, out Vector3 at)
        {
            at = default;
            var m = BuildingPlanOps.Moulding(p, id, out var w);
            if (m == null) return false;
            int i = p.walls.IndexOf(w);
            var s = Moulding(p, i, m);
            Vector2 a = w.corners[0].position, b = w.corners[1].position, mid = (a + b) * 0.5f;
            at = new Vector3(mid.x, s != null ? s.y0 : LevelOf(p, w.level).elevation, mid.y);
            return true;
        }
    }
}
