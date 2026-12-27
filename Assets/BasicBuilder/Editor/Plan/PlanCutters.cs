using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.3: boolean cutters on 3.0 buildings. Which parts a cutter cuts (by its target mode, on its level, where its box
    /// meets the part's), the cutter's solid in the building's space, and the cut itself (2.43's CSG engine) of a part's
    /// geometry. A part cut gets its cut faces as one more slot per cutter (the cutter's material, else the part's first).
    /// </summary>
    internal static class PlanCutters
    {
        /// <summary>Why the last cut of a part failed (its geometry left as it was), by the part's id.</summary>
        internal static readonly Dictionary<PartId, string> Failed = new Dictionary<PartId, string>();
        /// <summary>Cuts made so far (tests and benches: a cutter moved cuts again only the parts it touches).</summary>
        internal static int Made;

        static bool Has(BuildingPlan p) => p.cutters != null && p.cutters.Count > 0;

        public static bool Cuts(PartKind kind) => kind == PartKind.Wall || kind == PartKind.Floor || kind == PartKind.Roof || kind == PartKind.Column || kind == PartKind.Stairs;

        static PartId LevelOf(BuildingPlan p, PartKind kind, int index) => kind switch
        {
            PartKind.Wall => p.walls[index].level, PartKind.Floor => p.floors[index].level, PartKind.Roof => p.roofs[index].level,
            PartKind.Column => p.columns[index].level, PartKind.Stairs => p.stairs[index].level, _ => PartId.None,
        };

        static PartId IdOf(BuildingPlan p, PartKind kind, int index) => kind switch
        {
            PartKind.Wall => p.walls[index].id, PartKind.Floor => p.floors[index].id, PartKind.Roof => p.roofs[index].id,
            PartKind.Column => p.columns[index].id, PartKind.Stairs => p.stairs[index].id, _ => PartId.None,
        };

        static bool Targets(PlanCutter c, PartKind kind, PartId id) => c.targetMode switch
        {
            CutTargetMode.SelectedParts => c.targets.Contains(id), // none named: nothing cut
            CutTargetMode.AllWalls => kind == PartKind.Wall,
            CutTargetMode.AllFloors => kind == PartKind.Floor,
            _ => true,
        };

        /// <summary>The cutters that cut part (kind, index) of the (resolved) plan, whose geometry lies in <paramref name="bounds"/>.</summary>
        public static List<PlanCutter> For(BuildingPlan p, PartKind kind, int index, Bounds bounds)
        {
            List<PlanCutter> r = null;
            if (!Has(p) || !Cuts(kind)) return r;
            var level = LevelOf(p, kind, index);
            var id = IdOf(p, kind, index);
            foreach (var c in p.cutters)
            {
                if (c.level != level || !Targets(c, kind, id)) continue;
                if (!Bounds(p, c).Intersects(bounds)) continue;
                (r ??= new List<PlanCutter>()).Add(c);
            }
            return r;
        }

        static float Elevation(BuildingPlan p, PartId level)
        {
            foreach (var l in p.levels) if (l.id == level) return l.elevation;
            return 0f;
        }

        /// <summary>The cutter's middle in the building's space.</summary>
        public static Vector3 Centre(BuildingPlan p, PlanCutter c) => new Vector3(c.position.x, Elevation(p, c.level) + c.position.y, c.position.z);

        /// <summary>The cutter's outline (x, z about its middle, turned) and its bottom and top heights in the building's space.</summary>
        public static List<Vector2> Outline(PlanCutter c)
        {
            var o = new List<Vector2>();
            float hx = Mathf.Max(1e-3f, c.size.x * 0.5f), hz = Mathf.Max(1e-3f, c.size.z * 0.5f);
            if (c.shape == PlanCutterShape.Box) { o.Add(new Vector2(-hx, -hz)); o.Add(new Vector2(-hx, hz)); o.Add(new Vector2(hx, hz)); o.Add(new Vector2(hx, -hz)); }
            else
            {
                int n = c.shape == PlanCutterShape.Cylinder ? Mathf.Max(8, c.sides) : Mathf.Clamp(c.sides, 3, 64);
                for (int i = 0; i < n; i++)
                {
                    float a = -2f * Mathf.PI * i / n; // clockwise seen from above, as the box's
                    o.Add(new Vector2(Mathf.Cos(a) * hx, Mathf.Sin(a) * hz));
                }
            }
            var turn = Quaternion.Euler(0f, c.rotation, 0f);
            for (int i = 0; i < o.Count; i++) { var w = turn * new Vector3(o[i].x, 0f, o[i].y); o[i] = new Vector2(w.x, w.z); }
            return o;
        }

        public static Bounds Bounds(BuildingPlan p, PlanCutter c)
        {
            var m = Centre(p, c);
            var b = new Bounds(m, new Vector3(0f, Mathf.Max(1e-3f, c.size.y), 0f));
            foreach (var q in Outline(c)) b.Encapsulate(new Vector3(m.x + q.x, m.y, m.z + q.y));
            return b;
        }

        /// <summary>The cutter's solid: its triangles in the building's space, facing out.</summary>
        public static List<(Vector3 a, Vector3 b, Vector3 c)> Solid(BuildingPlan p, PlanCutter c)
        {
            var m = Centre(p, c);
            float y0 = m.y - c.size.y * 0.5f, y1 = m.y + c.size.y * 0.5f;
            var o = Outline(c);
            var t = new List<(Vector3, Vector3, Vector3)>();
            Vector3 B(int i) => new Vector3(m.x + o[i].x, y0, m.z + o[i].y);
            Vector3 T(int i) => new Vector3(m.x + o[i].x, y1, m.z + o[i].y);
            void Add(Vector3 a, Vector3 b, Vector3 cc)
            {
                // facing out of the (convex) solid
                var n = Vector3.Cross(b - a, cc - a);
                if (Vector3.Dot(n, (a + b + cc) / 3f - m) < 0f) t.Add((a, cc, b)); else t.Add((a, b, cc));
            }
            int k = o.Count;
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k;
                Add(B(i), T(i), T(j));
                Add(B(i), T(j), B(j));
            }
            for (int i = 1; i + 1 < k; i++)
            {
                Add(T(0), T(i), T(i + 1));
                Add(B(0), B(i + 1), B(i));
            }
            return t;
        }

        /// <summary>What makes the cutters' cut of a part: their shapes, places and materials.</summary>
        public static string Signature(BuildingPlan p, List<PlanCutter> cutters)
        {
            var sb = new StringBuilder("X");
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            foreach (var c in cutters)
            {
                var m = Centre(p, c);
                sb.Append((int)c.shape).Append(',').Append(c.sides).Append(',');
                F(m.x); F(m.y); F(m.z); F(c.rotation); F(c.size.x); F(c.size.y); F(c.size.z);
                sb.Append(c.material != null ? c.material.GetInstanceID() : 0).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>
        /// The part's geometry with the cutters taken out (null: it failed, <paramref name="why"/> says why; the geometry
        /// itself when no cutter touches it). Cut faces go in submesh <paramref name="firstReveal"/> + the cutter's place.
        /// </summary>
        public static MeshBuilder Cut(MeshBuilder part, BuildingPlan p, List<PlanCutter> cutters, int firstReveal, out string why)
        {
            why = null;
            Made++;
            Mesh mesh = null;
            try
            {
                mesh = part.ToMesh(null, null, false);
                var source = SourceMesh.Read(mesh);
                var volumes = new List<List<VolumeTri>>(cutters.Count);
                var jamb = new int[cutters.Count];
                for (int i = 0; i < cutters.Count; i++) { volumes.Add(BooleanOps.Volume(Solid(p, cutters[i]))); jamb[i] = firstReveal + i; }
                var cut = CutEngine.Cut(source, volumes, jamb);
                if (cut.AffectedCount == 0) return part;
                BooleanOps.Requad(cut, source, out _);
                var r = MeshBuilder.From(cut);
                r.EnsureSubmeshes(firstReveal + cutters.Count);
                return r;
            }
            catch (System.Exception e)
            {
                why = e.Message;
                return null;
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
            }
        }
    }
}
