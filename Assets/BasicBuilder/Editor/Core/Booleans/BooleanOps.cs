using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Boolean cutters: which ones touch a part, their shapes as cutting volumes or as outlines on a face, and the
    /// boolean itself followed by a pass that rebuilds every flat area the cut touched from clean quads.
    /// </summary>
    internal static class BooleanOps
    {
        // ------------------------------------------------------------------ finding cutters

        // the cutters while a refresh runs, with their world bounds (they do not move meanwhile): found once, not once a part;
        // filed by place when there are many
        static List<(BuilderBooleanCutter cutter, Bounds bounds)> passCutters;
        static SpatialGrid<BuilderBooleanCutter> passGrid;
        const int GridFrom = 32;
        static readonly Unity.Profiling.ProfilerMarker passMarker = new Unity.Profiling.ProfilerMarker("BasicBuilder.Cutters.BeginPass");

        /// <summary>Starts a refresh's list of the cutters; false when one is already running (that one ends it).</summary>
        internal static bool BeginPass()
        {
            if (passCutters != null) return false;
            using var _ = passMarker.Auto();
            passCutters = Current();
            if (passCutters.Count >= GridFrom)
            {
                passGrid = new SpatialGrid<BuilderBooleanCutter>(10f);
                foreach (var (c, b) in passCutters) passGrid.Register(c, b);
            }
            return true;
        }

        internal static void EndPass()
        {
            passCutters = null;
            passGrid = null;
        }

        /// <summary>
        /// The cutters on in the current stage (or prefab) that have a mesh, with their world bounds: from the cutters' own
        /// list, not a search of the scene.
        /// </summary>
        internal static List<(BuilderBooleanCutter cutter, Bounds bounds)> Current()
        {
            var stage = StageUtility.GetCurrentStageHandle();
            var l = new List<(BuilderBooleanCutter, Bounds)>();
            foreach (var c in BuilderBooleanCutter.Enabled)
            {
                if (c == null || !stage.Contains(c.gameObject)) continue;
                var mesh = Mesh(c);
                if (mesh != null) l.Add((c, WorldBounds(c, mesh)));
            }
            return l;
        }

        /// <summary>The active cutters for this kind of part whose bounds touch the world bounds.</summary>
        public static List<BuilderBooleanCutter> Touching(Bounds world, CutterTargets kind)
        {
            var r = new List<BuilderBooleanCutter>();
            world.Expand(0.02f);
            if (passGrid != null)
            {
                foreach (var c in passGrid.QueryBounds(world))
                    if (c != null && c.isActiveAndEnabled && (c.targets & kind) != 0) r.Add(c);
            }
            else
                foreach (var (c, b) in passCutters ?? Current())
                {
                    if (c == null) continue;
                    if (!c.isActiveAndEnabled || (c.targets & kind) == 0) continue;
                    if (b.Intersects(world)) r.Add(c);
                }
            r.Sort((a, b) => Ids.Of(a).CompareTo(Ids.Of(b)));
            return r;
        }

        /// <summary>A part's world bounds: its current mesh, else a small box at its origin.</summary>
        public static Bounds PartBounds(Component part)
        {
            var r = part.GetComponent<Renderer>();
            var mf = part.GetComponent<MeshFilter>();
            if (r != null && mf != null && mf.sharedMesh != null) return r.bounds;
            return new Bounds(part.transform.position, Vector3.one);
        }

        public static Mesh Mesh(BuilderBooleanCutter c)
        {
            var mf = c.GetComponent<MeshFilter>();
            return mf != null ? mf.sharedMesh : null;
        }

        static Bounds WorldBounds(BuilderBooleanCutter c, Mesh mesh)
        {
            var b = mesh.bounds;
            var m = c.transform.localToWorldMatrix;
            var w = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                w.Encapsulate(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z)));
            return w;
        }

        /// <summary>Adds what makes the cutters' effect on a part (shape, placement, settings) to a signature.</summary>
        public static void Sign(StringBuilder sb, Transform part, List<BuilderBooleanCutter> cutters)
        {
            foreach (var c in cutters)
            {
                var mesh = Mesh(c);
                var m = part.worldToLocalMatrix * c.transform.localToWorldMatrix;
                sb.Append('K').Append(Ids.Of(mesh)).Append(':').Append(mesh.vertexCount).Append(':').Append((int)c.mode).Append(':');
                if (c.revealMaterial != null) sb.Append(c.revealMaterial.name);
                for (int i = 0; i < 12; i++) sb.Append(',').Append(m[i % 3, i / 3].ToString("R", CultureInfo.InvariantCulture));
                sb.Append(';');
            }
        }

        // ------------------------------------------------------------------ shapes

        /// <summary>The cutter's triangles in the part's local space, outward-facing.</summary>
        public static List<(Vector3 a, Vector3 b, Vector3 c)> Triangles(BuilderBooleanCutter cutter, Transform part)
        {
            var mesh = Mesh(cutter);
            var m = part.worldToLocalMatrix * cutter.transform.localToWorldMatrix;
            bool mirrored = m.determinant < 0f;
            var v = mesh.vertices;
            var r = new List<(Vector3, Vector3, Vector3)>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                var t = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[t[i]]), b = m.MultiplyPoint3x4(v[t[i + 1]]), c = m.MultiplyPoint3x4(v[t[i + 2]]);
                    r.Add(mirrored ? (a, c, b) : (a, b, c));
                }
            }
            return r;
        }

        /// <summary>A cutting volume for the CSG engine (Unity winding: the triangles face out).</summary>
        public static List<VolumeTri> Volume(List<(Vector3 a, Vector3 b, Vector3 c)> tris)
        {
            var vol = new List<VolumeTri>(tris.Count);
            foreach (var (a, b, c) in tris)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-16f) continue;
                var dn = new D3(n.normalized);
                vol.Add(new VolumeTri { p0 = new D3(a), p1 = new D3(b), p2 = new D3(c), n0 = dn, n1 = dn, n2 = dn });
            }
            return vol;
        }

        /// <summary>
        /// True when every face of the shape is square to the direction or along it: a prism (box, cylinder, any
        /// extrusion) that the direction runs through. <paramref name="normalAt"/> gives the direction at a point.
        /// </summary>
        public static bool IsPrism(List<(Vector3 a, Vector3 b, Vector3 c)> tris, System.Func<Vector3, Vector3> normalAt)
        {
            foreach (var (a, b, c) in tris)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-16f) continue;
                float d = Mathf.Abs(Vector3.Dot(n.normalized, normalAt((a + b + c) / 3f)));
                if (d > 0.02f && d < 0.98f) return false;
            }
            return true;
        }

        /// <summary>The outline of 2D triangles (their union's outer boundary), counter-clockwise, straight runs merged.</summary>
        public static List<Vector2> Outline(List<Vector2> points, List<int> triangles)
        {
            var d2 = points.ConvertAll(p => new D2(p.x, p.y));
            List<List<D2>> loops;
            try { loops = Silhouette.Build(d2, triangles); }
            catch (System.Exception) { return null; }
            if (loops == null || loops.Count == 0) return null;
            List<D2> best = null;
            double bestArea = 0;
            foreach (var l in loops)
            {
                double a = System.Math.Abs(Poly2D.SignedArea(l));
                if (a > bestArea) { bestArea = a; best = l; }
            }
            if (best == null || bestArea < 1e-6) return null;
            var r = best.ConvertAll(p => new Vector2((float)p.x, (float)p.y));
            if (Poly2D.SignedArea(best) < 0) r.Reverse();
            // drop points in the middle of straight runs and duplicates
            for (int i = r.Count - 1; i >= 0 && r.Count > 3; i--)
            {
                Vector2 p = r[(i - 1 + r.Count) % r.Count], q = r[i], n = r[(i + 1) % r.Count];
                if ((q - p).sqrMagnitude < 1e-10f || Mathf.Abs(Polyline.Cross(q - p, n - q)) < 1e-7f * Mathf.Max(1e-4f, (n - p).magnitude) && Vector2.Dot(q - p, n - q) > 0f)
                    r.RemoveAt(i);
            }
            return r.Count >= 3 ? r : null;
        }

        /// <summary>Every point of the outline can see its centroid (its ring of quads to the bounding box works).</summary>
        public static bool StarShaped(List<Vector2> poly, out Vector2 centre)
        {
            centre = Vector2.zero;
            foreach (var p in poly) centre += p;
            centre /= poly.Count;
            for (int i = 0; i < poly.Count; i++)
                if (Polyline.Cross(poly[i] - centre, poly[(i + 1) % poly.Count] - centre) <= 1e-9f) return false;
            return true;
        }

        // ------------------------------------------------------------------ the boolean and the quad pass

        /// <summary>
        /// Cuts the volumes out of the mesh (in place). Flat areas the cut touched are rebuilt from quads; the rest of
        /// the mesh is copied untouched. Returns false when no volume touched the mesh.
        /// </summary>
        /// <param name="revealSubmesh">The submesh for the cut's inner faces, or -1 for the submesh of the face they open.</param>
        public static bool Cut(Mesh from, Mesh into, List<List<VolumeTri>> volumes, out bool[] affected, out int[] origin, int revealSubmesh = -1)
        {
            affected = new bool[volumes.Count];
            origin = null;
            var source = SourceMesh.Read(from);
            int[] jamb = null;
            if (revealSubmesh >= 0) { jamb = new int[volumes.Count]; for (int i = 0; i < jamb.Length; i++) jamb[i] = revealSubmesh; }
            var cut = CutEngine.Cut(source, volumes, jamb);
            if (cut.cutterAffected != null) affected = cut.cutterAffected;
            if (cut.AffectedCount == 0) return false;
            Requad(cut, source, out origin);
            cut.WriteTo(into, source);
            return true;
        }

        /// <summary>
        /// Rebuilds the flat areas of a cut mesh that the cut touched: every connected group of new triangles that lie
        /// in one plane and share one UV mapping is re-triangulated from its outline (keeping every outline vertex, so
        /// the mesh stays closed) and paired into quads. <paramref name="origin"/>: per result triangle, the index of
        /// the source triangle it lies in (-1 for the cut's new inner faces).
        /// </summary>
        internal static void Requad(CutResult r, SourceMesh source, out int[] origin) => Requad(r, source, out origin, true);

        /// <summary>As above; without <paramref name="origins"/> (3.0: not needed) <paramref name="origin"/> is null, which spares a search of every source triangle per triangle.</summary>
        internal static void Requad(CutResult r, SourceMesh source, out int[] origin, bool origins)
        {
            var pos = r.positions;
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 100000f);
            // the source's triangles, to tell untouched ones and to trace where every result triangle came from
            var srcTris = new HashSet<(Vector3Int, Vector3Int, Vector3Int)>();
            var srcPlanes = new List<(Vector3 n, float d, Vector3 a, Vector3 b, Vector3 c, int sub)>();
            for (int t = 0; t < source.TriangleCount; t++)
            {
                Vector3 a = V(source.positions[source.triangles[t * 3]]), b = V(source.positions[source.triangles[t * 3 + 1]]), c = V(source.positions[source.triangles[t * 3 + 2]]);
                srcTris.Add(Sorted(Key(a), Key(b), Key(c)));
                Vector3 n = Vector3.Cross(b - a, c - a);
                srcPlanes.Add((n.sqrMagnitude > 1e-16f ? n.normalized : Vector3.zero, 0f, a, b, c, source.triSubmesh[t]));
            }

            var allTris = new List<(int sub, int a, int b, int c)>();
            for (int s = 0; s < r.submeshes.Length; s++)
                for (int i = 0; i + 2 < r.submeshes[s].Count; i += 3) allTris.Add((s, r.submeshes[s][i], r.submeshes[s][i + 1], r.submeshes[s][i + 2]));
            int n0 = allTris.Count;
            var isNew = new bool[n0];
            for (int t = 0; t < n0; t++) isNew[t] = !srcTris.Contains(Sorted(Key(pos[allTris[t].a]), Key(pos[allTris[t].b]), Key(pos[allTris[t].c])));

            // groups of new triangles: same submesh, same plane, connected through shared edges with the same UVs
            var uv = r.uvs[0];
            (Vector3Int, Vector3Int) EdgeKey(int i, int j) => (Key(pos[i]), Key(pos[j]));
            var edgeOwner = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int t = 0; t < n0; t++)
            {
                if (!isNew[t]) continue;
                var (s, a, b, c) = allTris[t];
                edgeOwner[EdgeKey(a, b)] = t; edgeOwner[EdgeKey(b, c)] = t; edgeOwner[EdgeKey(c, a)] = t;
            }
            Vector3 Normal(int t) { var (s, a, b, c) = allTris[t]; Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]); return n.sqrMagnitude > 1e-16f ? n.normalized : Vector3.zero; }
            bool SameUv(int i, int j) => uv == null || (uv[i] - uv[j]).sqrMagnitude < 1e-10f;
            var group = new int[n0];
            for (int t = 0; t < n0; t++) group[t] = -1;
            var groups = new List<List<int>>();
            for (int t = 0; t < n0; t++)
            {
                if (!isNew[t] || group[t] >= 0) continue;
                Vector3 nt = Normal(t);
                if (nt == Vector3.zero) continue;
                var g = new List<int>();
                var stack = new Stack<int>();
                stack.Push(t);
                group[t] = groups.Count;
                while (stack.Count > 0)
                {
                    int u = stack.Pop();
                    g.Add(u);
                    var (s, a, b, c) = allTris[u];
                    foreach (var (i, j) in new[] { (a, b), (b, c), (c, a) })
                    {
                        if (!edgeOwner.TryGetValue(EdgeKey(j, i), out int w) || group[w] >= 0 || allTris[w].sub != s) continue;
                        if (Vector3.Dot(Normal(w), nt) < 0.9999f) continue;
                        if (Mathf.Abs(Vector3.Dot(pos[allTris[w].a] - pos[a], nt)) > 1e-4f) continue;
                        // the neighbour's matching corners must carry the same UVs (one mapping across the edge)
                        var (ws, wa, wb, wc) = allTris[w];
                        int Match(int v) { foreach (int x in new[] { wa, wb, wc }) if (Key(pos[x]) == Key(pos[v])) return x; return -1; }
                        int mi = Match(i), mj = Match(j);
                        if (mi < 0 || mj < 0 || !SameUv(i, mi) || !SameUv(j, mj)) continue;
                        group[w] = groups.Count;
                        stack.Push(w);
                    }
                }
                groups.Add(g);
            }

            // rebuild each group from its outline
            var rebuilt = new bool[n0];
            var extra = new List<(int sub, int a, int b, int c)>();
            foreach (var g in groups)
            {
                if (g.Count < 2) continue;
                if (!Retriangulate(g, allTris, pos, Normal(g[0]), out var tris)) continue;
                foreach (int t in g) rebuilt[t] = true;
                extra.AddRange(tris);
            }
            // write the submeshes back: untouched and unrebuilt triangles, then the rebuilt groups (quads as pairs)
            var subs = new List<int>[r.submeshes.Length];
            for (int s = 0; s < subs.Length; s++) subs[s] = new List<int>();
            var kept = new List<(int sub, int a, int b, int c)>();
            for (int t = 0; t < n0; t++) if (!rebuilt[t]) kept.Add(allTris[t]);
            kept.AddRange(extra);
            // per submesh, in order (a quad's two triangles stay next to each other)
            var ordered = new List<(int sub, int a, int b, int c)>(kept.Count);
            var bySub = new List<(int sub, int a, int b, int c)>[subs.Length]; // one pass (a cut may have many submeshes: a slot a cutter)
            foreach (var t in kept)
                if (t.sub >= 0 && t.sub < subs.Length) (bySub[t.sub] ??= new List<(int, int, int, int)>()).Add(t);
            for (int s = 0; s < subs.Length; s++)
                if (bySub[s] != null)
                    foreach (var t in bySub[s]) { subs[s].Add(t.a); subs[s].Add(t.b); subs[s].Add(t.c); ordered.Add(t); }
            r.submeshes = subs;

            // where every triangle came from (for the material slots), in the mesh's order
            origin = null;
            if (!origins) return;
            origin = new int[ordered.Count];
            for (int k = 0; k < ordered.Count; k++)
            {
                var (s, a, b, c) = ordered[k];
                Vector3 centre = (pos[a] + pos[b] + pos[c]) / 3f;
                Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                n = n.sqrMagnitude > 1e-16f ? n.normalized : Vector3.zero;
                origin[k] = -1;
                for (int i = 0; i < srcPlanes.Count; i++)
                {
                    var sp = srcPlanes[i];
                    if (sp.sub != s || Vector3.Dot(sp.n, n) < 0.999f || Mathf.Abs(Vector3.Dot(centre - sp.a, sp.n)) > 1e-4f) continue;
                    if (InTriangle(centre, sp.a, sp.b, sp.c, sp.n)) { origin[k] = i; break; }
                }
            }
        }

        static bool Retriangulate(List<int> g, List<(int sub, int a, int b, int c)> all, List<Vector3> pos, Vector3 normal, out List<(int sub, int a, int b, int c)> result)
        {
            result = null;
            var output = new List<(int sub, int a, int b, int c)>();
            int sub = all[g[0]].sub;
            // boundary edges (directed, used once in the group) by vertex index; vertices welded by position
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 100000f);
            var rep = new Dictionary<Vector3Int, int>();
            int Rep(int v) { var k = Key(pos[v]); if (!rep.TryGetValue(k, out int r)) { r = v; rep[k] = r; } return r; }
            var directed = new Dictionary<(int, int), int>();
            foreach (int t in g)
            {
                var (s, a, b, c) = all[t];
                int ra = Rep(a), rb = Rep(b), rc = Rep(c);
                foreach (var e in new[] { (ra, rb), (rb, rc), (rc, ra) }) directed[e] = directed.TryGetValue(e, out int n) ? n + 1 : 1;
            }
            var edges = new List<(int, int)>();
            foreach (var kv in directed) if (!directed.ContainsKey((kv.Key.Item2, kv.Key.Item1))) edges.Add(kv.Key);
            if (edges.Count < 3) return false;
            // 2D frame of the plane: (a, b) counter-clockwise seen from the front, as in PlanarFill
            Vector3 ax = Mathf.Abs(normal.y) < 0.9f ? Vector3.Cross(Vector3.up, normal).normalized : Vector3.right;
            ax = (ax - normal * Vector3.Dot(ax, normal)).normalized;
            Vector3 bx = Vector3.Cross(normal, ax);
            var index = new Dictionary<int, int>();
            var pts = new List<D2>();
            var verts = new List<int>();
            int P(int v)
            {
                if (index.TryGetValue(v, out int i)) return i;
                i = pts.Count;
                pts.Add(new D2(Vector3.Dot(pos[v], ax), Vector3.Dot(pos[v], bx)));
                verts.Add(v);
                index[v] = i;
                return i;
            }
            var e2 = edges.ConvertAll(e => (P(e.Item1), P(e.Item2)));
            List<List<int>> loops;
            try { loops = Poly2D.TraceLoops(pts, e2); }
            catch (System.Exception) { return false; }
            if (loops == null || loops.Count == 0) return false;
            int outerIdx = 0;
            double best = 0;
            for (int i = 0; i < loops.Count; i++)
            {
                double a = System.Math.Abs(Poly2D.SignedArea(pts, loops[i]));
                if (a > best) { best = a; outerIdx = i; }
            }
            var outer = new List<int>(loops[outerIdx]);
            if (Poly2D.SignedArea(pts, outer) < 0) outer.Reverse();
            var holes = new List<List<int>>();
            for (int i = 0; i < loops.Count; i++) if (i != outerIdx) holes.Add(loops[i]);
            List<int> tris;
            try { tris = Poly2D.Triangulate(pts, outer, holes, 1e-9); }
            catch (System.Exception) { return false; }
            if (tris == null || tris.Count == 0) return false;
            // the new triangles must cover the same area as the old ones, or the outline was not traced right
            double areaOld = 0, areaNew = 0;
            foreach (int t in g) { var (s, a, b, c) = all[t]; areaOld += Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).magnitude * 0.5; }
            for (int i = 0; i < tris.Count; i += 3) areaNew += System.Math.Abs(D2.Cross(pts[tris[i + 1]] - pts[tris[i]], pts[tris[i + 2]] - pts[tris[i]])) * 0.5;
            if (System.Math.Abs(areaOld - areaNew) > 1e-6 + 1e-4 * areaOld) return false;
            PlanarFill.Pair(pts, tris, out var quads, out var singles);
            void Emit(int a, int b, int c)
            {
                int va = verts[a], vb = verts[b], vc = verts[c];
                if (Vector3.Dot(Vector3.Cross(pos[vb] - pos[va], pos[vc] - pos[va]), normal) < 0f) (vb, vc) = (vc, vb);
                output.Add((sub, va, vb, vc));
            }
            for (int i = 0; i < quads.Count; i += 4)
            {
                // a quad stays a pair sharing the a-c diagonal
                Emit(quads[i], quads[i + 1], quads[i + 2]);
                Emit(quads[i], quads[i + 2], quads[i + 3]);
            }
            for (int i = 0; i < singles.Count; i += 3) Emit(singles[i], singles[i + 1], singles[i + 2]);
            result = output;
            return true;
        }

        static bool InTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            const float eps = -1e-5f;
            return Vector3.Dot(Vector3.Cross(b - a, p - a), n) >= eps && Vector3.Dot(Vector3.Cross(c - b, p - b), n) >= eps && Vector3.Dot(Vector3.Cross(a - c, p - c), n) >= eps;
        }

        static Vector3 V(D3 d) => new Vector3((float)d.x, (float)d.y, (float)d.z);

        static (Vector3Int, Vector3Int, Vector3Int) Sorted(Vector3Int a, Vector3Int b, Vector3Int c)
        {
            int Cmp(Vector3Int x, Vector3Int y) => x.x != y.x ? x.x.CompareTo(y.x) : x.y != y.y ? x.y.CompareTo(y.y) : x.z.CompareTo(y.z);
            if (Cmp(a, b) > 0) (a, b) = (b, a);
            if (Cmp(b, c) > 0) (b, c) = (c, b);
            if (Cmp(a, b) > 0) (a, b) = (b, a);
            return (a, b, c);
        }
    }
}
