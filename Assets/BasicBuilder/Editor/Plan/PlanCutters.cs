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
                if (!Reaches(p, c, level) || !Targets(c, kind, id)) continue;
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

        // M7.9d: its level and its toLevel (the same when it has none), lower first
        static bool Ends(BuildingPlan p, PlanCutter c, out PlanLevel lo, out PlanLevel hi)
        {
            int a = p.levels.FindIndex(l => l.id == c.level), b = c.toLevel.IsNone ? a : p.levels.FindIndex(l => l.id == c.toLevel);
            if (b < 0) b = a;
            lo = hi = default;
            if (a < 0) return false;
            lo = p.levels[a]; hi = p.levels[b];
            if (hi.elevation < lo.elevation) (lo, hi) = (hi, lo);
            return true;
        }

        /// <summary>Whether a cutter reaches parts of a level (M7.9d): its own, else those from it to its toLevel, both in.</summary>
        public static bool Reaches(BuildingPlan p, PlanCutter c, PartId level)
        {
            if (c.level == level) return true;
            if (c.toLevel.IsNone || !Ends(p, c, out var lo, out var hi)) return false;
            int k = p.levels.FindIndex(l => l.id == level);
            if (k < 0) return false;
            float y = p.levels[k].elevation;
            return y >= lo.elevation - 1e-4f && y <= hi.elevation + 1e-4f;
        }

        /// <summary>
        /// Its bottom and top in the building's space (M7.9d): Manual Height about its middle; Span Levels from the lower
        /// level's floor to the underside of the slab over the higher one (a millimetre past both, so no face lies on a cut's).
        /// </summary>
        public static void Span(BuildingPlan p, PlanCutter c, out float y0, out float y1)
        {
            if (c.heightMode == CutterHeight.SpanLevels && Ends(p, c, out var lo, out var hi))
            {
                y0 = lo.elevation - 1e-3f;
                y1 = hi.elevation + PlanGeometry.ClearHeight(p, hi) + 1e-3f;
                return;
            }
            float m = Elevation(p, c.level) + c.position.y, h = Mathf.Max(1e-3f, c.size.y) * 0.5f;
            y0 = m - h; y1 = m + h;
        }

        /// <summary>How tall it cuts (M7.9d: a Span Levels cutter as its levels are).</summary>
        public static float Height(BuildingPlan p, PlanCutter c) { Span(p, c, out float y0, out float y1); return y1 - y0; }

        /// <summary>
        /// A Span Levels cutter made Manual Height as tall as it cuts now, the same volume (M7.9d: its level up to it deleted,
        /// or its levels to change without it).
        /// </summary>
        public static void Freeze(BuildingPlan p, PlanCutter c)
        {
            if (c.heightMode != CutterHeight.SpanLevels) return;
            Span(p, c, out float y0, out float y1);
            c.position.y = (y0 + y1) * 0.5f - Elevation(p, c.level);
            c.size.y = y1 - y0;
            c.heightMode = CutterHeight.Manual;
        }

        /// <summary>The cutter's middle in the building's space.</summary>
        public static Vector3 Centre(BuildingPlan p, PlanCutter c) { Span(p, c, out float y0, out float y1); return new Vector3(c.position.x, (y0 + y1) * 0.5f, c.position.z); }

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
            var b = new Bounds(m, new Vector3(0f, Height(p, c), 0f));
            foreach (var q in Outline(c)) b.Encapsulate(new Vector3(m.x + q.x, m.y, m.z + q.y));
            return b;
        }

        /// <summary>The cutter's solid: its triangles in the building's space, facing out.</summary>
        public static List<(Vector3 a, Vector3 b, Vector3 c)> Solid(BuildingPlan p, PlanCutter c)
        {
            var m = Centre(p, c);
            Span(p, c, out float y0, out float y1);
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
                sb.Append(p.cutters.IndexOf(c)).Append(':').Append((int)c.shape).Append(',').Append(c.sides).Append(',');
                F(m.x); F(m.y); F(m.z); F(c.rotation); F(c.size.x); F(Height(p, c)); F(c.size.z);
                sb.Append(c.material != null ? c.material.GetInstanceID() : 0).Append(';');
            }
            return sb.ToString();
        }

        /// <summary>The submesh past a part's own of a cutter's cut faces: its place among the building's cutters (the same whatever else cuts the part).</summary>
        public static int Slot(BuildingPlan p, PlanCutter c) => p.cutters.IndexOf(c);

        /// <summary>A cut ready to run anywhere (its part read on the main thread).</summary>
        internal sealed class Job
        {
            public MeshBuilder part;
            public SourceMesh source;
            public List<List<VolumeTri>> volumes;
            public int[] jamb;
            public int submeshes, first;
            public List<Owner> owners;
            public string why;
        }

        /// <summary>A cutter's solid, for whose the cut faces on it are.</summary>
        internal sealed class Owner
        {
            public int slot;
            public Bounds box;
            public List<(Vector3 a, Vector3 b, Vector3 c)> tris;
        }

        // the cutters' solids by their place (the first one's faces win where two lie on one another)
        static List<Owner> Owners(BuildingPlan p, List<PlanCutter> cutters)
        {
            var r = new List<Owner>(cutters.Count);
            foreach (var c in cutters)
            {
                var b = Bounds(p, c);
                b.Expand(2e-3f);
                r.Add(new Owner { slot = Slot(p, c), box = b, tris = Solid(p, c) });
            }
            r.Sort((x, y) => x.slot.CompareTo(y.slot));
            return r;
        }

        // the convex polygon's part on the inner side of the plane through u with normal m (Sutherland-Hodgman)
        static List<Vector3> Keep(List<Vector3> poly, Vector3 u, Vector3 m, bool inside)
        {
            var r = new List<Vector3>(poly.Count + 2);
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                float da = Vector3.Dot(a - u, m), db = Vector3.Dot(b - u, m);
                if (!inside) { da = -da; db = -db; }
                if (da >= 0f) r.Add(a);
                if (da >= 0f != db >= 0f) r.Add(a + (b - a) * (da / (da - db)));
            }
            return r;
        }

        static float Area(List<Vector3> poly)
        {
            var n = Vector3.zero;
            for (int k = 2; k < poly.Count; k++) n += Vector3.Cross(poly[k - 1] - poly[0], poly[k] - poly[0]);
            return n.magnitude * 0.5f;
        }

        /// <summary>
        /// Each cut face (slots from <paramref name="first"/>) given, where it lies on the solid of a cutter before its own
        /// (by place), to the first such: split along that solid's faces. A whole cut (cutters in their order: the first one's
        /// faces stay where two meet on one plane) is left as it is; a cutter cut on the others' cut is made the same.
        /// </summary>
        static void Settle(MeshBuilder mb, int first, List<Owner> owners)
        {
            if (owners == null || owners.Count < 2) return;
            mb.Split(first, (s, a, b, c) =>
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-20f) return null;
                n.Normalize();
                var box = new Bounds(a, Vector3.zero); box.Encapsulate(b); box.Encapsulate(c);
                List<List<Vector3>> left = null; // the parts of it no earlier cutter's face is on
                List<(List<Vector3>, int)> given = null;
                foreach (var o in owners)
                {
                    if (first + o.slot >= s) break; // only the cutters before its own
                    if (!o.box.Intersects(box)) continue;
                    foreach (var (fa, fb, fc) in o.tris)
                    {
                        var fn = Vector3.Cross(fb - fa, fc - fa);
                        if (fn.sqrMagnitude < 1e-20f) continue;
                        fn.Normalize();
                        if (Mathf.Abs(Vector3.Dot(fn, n)) < 0.9999f || Mathf.Abs(Vector3.Dot(a - fa, fn)) > 1e-4f) continue;
                        left ??= new List<List<Vector3>> { new List<Vector3> { a, b, c } };
                        var next = new List<List<Vector3>>();
                        foreach (var piece in left)
                        {
                            var rest = piece;
                            var corners = new[] { fa, fb, fc };
                            for (int e = 0; e < 3 && rest.Count >= 3; e++)
                            {
                                var u = corners[e]; var v = corners[(e + 1) % 3]; var w = corners[(e + 2) % 3];
                                var m = Vector3.Cross(fn, v - u);
                                if (Vector3.Dot(w - u, m) < 0f) m = -m; // towards the face's inside
                                var outside = Keep(rest, u, m, false);
                                if (outside.Count >= 3 && Area(outside) > 1e-10f) next.Add(outside);
                                rest = Keep(rest, u, m, true);
                            }
                            if (rest.Count >= 3 && Area(rest) > 1e-10f) (given ??= new List<(List<Vector3>, int)>()).Add((rest, first + o.slot));
                        }
                        left = next;
                    }
                }
                if (given == null) return null;
                var r = new List<(List<Vector3>, int)>(given);
                foreach (var piece in left) r.Add((piece, s));
                return r;
            });
        }

        /// <summary>Set by tests: every cut fails.</summary>
        internal static bool FailAll;

        /// <summary>The part read and the cutters' solids made (main thread); null and <paramref name="why"/> when that failed.</summary>
        public static Job Begin(MeshBuilder part, BuildingPlan p, List<PlanCutter> cutters, int firstReveal, out string why, List<PlanCutter> all = null)
        {
            why = null;
            Mesh mesh = null;
            try
            {
                mesh = part.ToMesh(null, null, false);
                var j = new Job { part = part, source = SourceMesh.Read(mesh), volumes = new List<List<VolumeTri>>(cutters.Count), jamb = new int[cutters.Count] };
                int top = 0;
                for (int i = 0; i < cutters.Count; i++)
                {
                    j.volumes.Add(BooleanOps.Volume(Solid(p, cutters[i])));
                    j.jamb[i] = firstReveal + Slot(p, cutters[i]);
                    top = Mathf.Max(top, j.jamb[i] + 1);
                }
                j.first = firstReveal;
                j.owners = Owners(p, all ?? cutters);
                foreach (var o in j.owners) top = Mathf.Max(top, firstReveal + o.slot + 1);
                j.submeshes = top;
                return j;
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

        /// <summary>The cut itself: no Unity object touched, so it may run on a worker thread. Null: it failed (<see cref="Job.why"/>).</summary>
        public static MeshBuilder Run(Job j)
        {
            try
            {
                if (FailAll) throw new System.InvalidOperationException("failed on purpose (a test)");
                CutResult cut;
                using (PlanTiming.Time("cut: engine")) cut = CutEngine.Cut(j.source, j.volumes, j.jamb);
                if (cut.AffectedCount == 0) return j.part;
                using (PlanTiming.Time("cut: requad")) BooleanOps.Requad(cut, j.source, out _, false);
                var r = MeshBuilder.From(cut);
                r.EnsureSubmeshes(j.submeshes);
                using (PlanTiming.Time("cut: settle")) Settle(r, j.first, j.owners);
                return r;
            }
            catch (System.Exception e)
            {
                j.why = e.Message;
                return null;
            }
        }

        /// <summary>
        /// The part's geometry with the cutters taken out (null: it failed, <paramref name="why"/> says why; the geometry
        /// itself when no cutter touches it). Cut faces go in submesh <paramref name="firstReveal"/> + <see cref="Slot"/>.
        /// </summary>
        /// <param name="all">The cutters the part is cut by in all (when <paramref name="cutters"/> are cut on the others' cut): whose its faces are.</param>
        public static MeshBuilder Cut(MeshBuilder part, BuildingPlan p, List<PlanCutter> cutters, int firstReveal, out string why, List<PlanCutter> all = null)
        {
            Made++;
            Job j;
            using (PlanTiming.Time("cut: read")) j = Begin(part, p, cutters, firstReveal, out why, all);
            if (j == null) return null;
            MeshBuilder r;
            using (PlanTiming.Time("cut: run")) r = Run(j);
            why = j.why;
            return r;
        }
    }
}
