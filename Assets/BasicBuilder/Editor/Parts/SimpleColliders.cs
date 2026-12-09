using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Simple colliders (boxes, a capsule) for walls, floors, columns and railings. They live on a child named
    /// <see cref="Name"/>, so they are rebuilt with the part, removed when another collider is chosen, and kept by a bake.
    /// </summary>
    internal static class SimpleColliders
    {
        public const string Name = "Colliders (Basic Builder)";

        /// <summary>The part's collider choice; an older part (saved before the choice existed) gets the one its old
        /// settings gave: its Collider switch and the project's old Colliders setting.</summary>
        public static PartCollider Resolve(ref PartCollider choice, bool oldSwitch, bool wall)
        {
            if ((int)choice < 0 || (int)choice > 2)
            {
                var old = BuilderSettings.instance.colliders;
                choice = !oldSwitch || old == ColliderMode.None ? PartCollider.None
                    : old == ColliderMode.Boxes && wall ? PartCollider.Simple : PartCollider.Mesh;
            }
            return choice;
        }

        /// <summary>The empty holder of the part's simple colliders, or null (and the holder removed) when off.</summary>
        public static Transform Holder(Component part, bool on)
        {
            var holder = part.transform.Find(Name);
            // the convex pieces' meshes are ours: they go with their colliders
            if (holder != null)
                foreach (var mc in holder.GetComponentsInChildren<MeshCollider>())
                    if (mc.sharedMesh != null && mc.sharedMesh.name == "Builder Collider" && !EditorUtility.IsPersistent(mc.sharedMesh)) Object.DestroyImmediate(mc.sharedMesh);
            if (!on)
            {
                if (holder != null) Object.DestroyImmediate(holder.gameObject);
                return null;
            }
            if (holder == null)
            {
                holder = new GameObject(Name).transform;
                holder.SetParent(part.transform, false);
            }
            for (int i = holder.childCount - 1; i >= 0; i--) Object.DestroyImmediate(holder.GetChild(i).gameObject);
            return holder;
        }

        /// <summary>A box of <paramref name="size"/> centred at <paramref name="centre"/> (in the part's space).</summary>
        public static BoxCollider Box(Transform holder, Vector3 centre, Quaternion rotation, Vector3 size)
        {
            var go = new GameObject("Box");
            go.transform.SetParent(holder, false);
            go.transform.localPosition = centre;
            go.transform.localRotation = rotation;
            var b = go.AddComponent<BoxCollider>();
            b.size = size;
            return b;
        }

        // ------------------------------------------------------------------ rectangles

        /// <summary>
        /// Covers the solid cells of a grid (cuts along x and y, solid[i, j] for the cell between x[i]..x[i+1] and
        /// y[j]..y[j+1]) with few rectangles: rows of cells merged along x, then equal runs merged up, or the same
        /// across; whichever gives fewer. Returns (x0, x1, y0, y1).
        /// </summary>
        public static List<(float x0, float x1, float y0, float y1)> Cover(IReadOnlyList<float> xs, IReadOnlyList<float> ys, bool[,] solid)
        {
            var rows = Strategy(xs, ys, solid, false);
            var cols = Strategy(xs, ys, solid, true);
            return cols.Count < rows.Count ? cols : rows;
        }

        static List<(float, float, float, float)> Strategy(IReadOnlyList<float> xs, IReadOnlyList<float> ys, bool[,] solid, bool columns)
        {
            int nx = xs.Count - 1, ny = ys.Count - 1;
            int outer = columns ? nx : ny, inner = columns ? ny : nx;
            bool Solid(int o, int i) => columns ? solid[o, i] : solid[i, o];
            // runs (in cell indices) of each line, merged with the previous line's equal runs
            var open = new Dictionary<(int, int), int>(); // run -> first line
            var result = new List<(float, float, float, float)>();
            void Close((int a, int b) run, int first, int last)
            {
                if (columns) result.Add((xs[first], xs[last + 1], ys[run.a], ys[run.b + 1]));
                else result.Add((xs[run.a], xs[run.b + 1], ys[first], ys[last + 1]));
            }
            for (int o = 0; o <= outer; o++)
            {
                var runs = new List<(int, int)>();
                if (o < outer)
                    for (int i = 0; i < inner; i++)
                    {
                        if (!Solid(o, i)) continue;
                        int start = i;
                        while (i + 1 < inner && Solid(o, i + 1)) i++;
                        runs.Add((start, i));
                    }
                var next = new Dictionary<(int, int), int>();
                foreach (var r in runs) next[r] = open.TryGetValue(r, out int first) ? first : o;
                foreach (var kv in open) if (!next.ContainsKey(kv.Key)) Close(kv.Key, kv.Value, o - 1);
                open = next;
            }
            return result;
        }

        // ------------------------------------------------------------------ floors

        /// <summary>Every edge of the loops runs along <paramref name="u"/> or square to it (within half a degree).</summary>
        public static bool Rectilinear(List<Vector2> outline, List<List<Vector2>> holes)
        {
            Vector2 u = LongestEdge(outline);
            var loops = new List<List<Vector2>> { outline };
            loops.AddRange(holes);
            foreach (var l in loops)
                for (int i = 0; i < l.Count; i++)
                {
                    Vector2 d = l[(i + 1) % l.Count] - l[i];
                    if (d.sqrMagnitude < 1e-8f) continue;
                    float c = Mathf.Abs(Vector2.Dot(d.normalized, u));
                    if (c > 0.0087f && c < 0.99996f) return false;
                }
            return true;
        }

        static Vector2 LongestEdge(List<Vector2> outline)
        {
            Vector2 u = Vector2.right;
            float best = -1f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 d = outline[(i + 1) % outline.Count] - outline[i];
                if (d.sqrMagnitude > best) { best = d.sqrMagnitude; u = d.normalized; }
            }
            return u;
        }

        /// <summary>
        /// The outline (around its holes) cut into few convex pieces: triangulated, then neighbours merged while the
        /// union stays convex (Hertel-Mehlhorn: at most four times the fewest). Counter-clockwise; empty if the
        /// outline cannot be triangulated.
        /// </summary>
        public static List<List<Vector2>> ConvexPieces(List<Vector2> outline, List<List<Vector2>> holes)
        {
            var pts = new List<D2>();
            List<int> Loop(List<Vector2> l, bool ccw)
            {
                var idx = new List<int>();
                foreach (var p in l) { idx.Add(pts.Count); pts.Add(new D2(p.x, p.y)); }
                if (Poly2D.SignedArea(pts, idx) > 0 != ccw) idx.Reverse();
                return idx;
            }
            var outer = Loop(outline, true);
            var holeIdx = holes.ConvertAll(h => Loop(h, false));
            var tris = Poly2D.Triangulate(pts, outer, holeIdx, 1e-9);
            var pieces = new List<List<int>>();
            for (int i = 0; i + 2 < tris.Count; i += 3) pieces.Add(new List<int> { tris[i], tris[i + 1], tris[i + 2] });

            bool Convex(List<int> l)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    D2 a = pts[l[i]], b = pts[l[(i + 1) % l.Count]], c = pts[l[(i + 2) % l.Count]];
                    if (D2.Cross(b - a, c - b) < -1e-9) return false;
                }
                return true;
            }
            // two pieces sharing the edge a-b (a -> b in one, b -> a in the other), joined into one loop
            List<int> Join(List<int> pa, List<int> pb)
            {
                for (int i = 0; i < pa.Count; i++)
                {
                    int a = pa[i], b = pa[(i + 1) % pa.Count];
                    for (int j = 0; j < pb.Count; j++)
                    {
                        if (pb[j] != b || pb[(j + 1) % pb.Count] != a) continue;
                        var l = new List<int>();
                        for (int k = 0; k < pa.Count; k++) l.Add(pa[(i + 1 + k) % pa.Count]);   // b ... a
                        for (int k = 2; k < pb.Count; k++) l.Add(pb[(j + k) % pb.Count]);      // after a, up to before b
                        return l;
                    }
                }
                return null;
            }
            for (bool merged = true; merged;)
            {
                merged = false;
                for (int i = 0; i < pieces.Count && !merged; i++)
                    for (int j = i + 1; j < pieces.Count && !merged; j++)
                    {
                        var l = Join(pieces[i], pieces[j]);
                        if (l == null || !Convex(l)) continue;
                        pieces[i] = l;
                        pieces.RemoveAt(j);
                        merged = true;
                    }
            }
            return pieces.ConvertAll(l => Simplify(l.ConvertAll(k => new Vector2((float)pts[k].x, (float)pts[k].y))));
        }

        /// <summary>Drops points that lie on the line between their neighbours.</summary>
        static List<Vector2> Simplify(List<Vector2> l)
        {
            var r = new List<Vector2>(l);
            for (int i = 0; i < r.Count && r.Count > 3;)
            {
                Vector2 a = r[(i - 1 + r.Count) % r.Count], b = r[i], c = r[(i + 1) % r.Count];
                Vector2 ab = b - a, bc = c - b;
                if (Mathf.Abs(ab.x * bc.y - ab.y * bc.x) < 1e-6f * Mathf.Max(1f, ab.magnitude * bc.magnitude)) r.RemoveAt(i);
                else i++;
            }
            return r;
        }

        /// <summary>A rectangle (four square corners): its centre, size along the first edge and across, and that edge's direction.</summary>
        public static bool Rectangle(List<Vector2> l, out Vector2 centre, out Vector2 size, out Vector2 axis)
        {
            centre = size = axis = default;
            if (l.Count != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                Vector2 d0 = (l[(i + 1) % 4] - l[i]).normalized, d1 = (l[(i + 2) % 4] - l[(i + 1) % 4]).normalized;
                if (Mathf.Abs(Vector2.Dot(d0, d1)) > 1e-3f) return false;
            }
            axis = (l[1] - l[0]).normalized;
            size = new Vector2((l[1] - l[0]).magnitude, (l[2] - l[1]).magnitude);
            centre = (l[0] + l[2]) * 0.5f;
            return true;
        }

        /// <summary>A convex prism collider from a convex outline (in the part's plan) between bottom and top.</summary>
        public static MeshCollider Prism(Transform holder, List<Vector2> outline, float bottom, float top)
        {
            int n = outline.Count;
            var v = new Vector3[2 * n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(outline[i].x, bottom, outline[i].y);
                v[n + i] = new Vector3(outline[i].x, top, outline[i].y);
            }
            var t = new List<int>();
            for (int i = 1; i + 1 < n; i++) { t.Add(0); t.Add(i + 1); t.Add(i); t.Add(n); t.Add(n + i); t.Add(n + i + 1); }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                t.Add(i); t.Add(j); t.Add(n + j); t.Add(i); t.Add(n + j); t.Add(n + i);
            }
            var mesh = new Mesh { name = "Builder Collider" };
            mesh.vertices = v;
            mesh.triangles = t.ToArray();
            mesh.RecalculateBounds();
            var go = new GameObject("Piece");
            go.transform.SetParent(holder, false);
            var mc = go.AddComponent<MeshCollider>();
            mc.convex = true;
            mc.sharedMesh = mesh;
            return mc;
        }

        /// <summary>
        /// Box strips that fill a floor's outline around its holes, between <paramref name="bottom"/> and
        /// <paramref name="top"/>. The strips run along the outline's longest edge; strips with the same spans merge,
        /// so a rectangle is one box and an L two. Each box: its centre and size in plan (size.x along axis). Sloped and round edges are followed in narrower strips, within
        /// <paramref name="tolerance"/>.
        /// </summary>
        public static List<(Vector2 centre, Vector2 size, Vector2 axis)> FloorStrips(List<Vector2> outline, List<List<Vector2>> holes,
            float tolerance = 0.05f)
        {
            var result = new List<(Vector2, Vector2, Vector2)>();
            if (outline.Count < 3) return result;
            // the strips' frame: u along the longest edge
            Vector2 u = LongestEdge(outline);
            Vector2 w = new Vector2(-u.y, u.x);
            var loops = new List<List<Vector2>> { outline };
            loops.AddRange(holes);
            var local = loops.ConvertAll(l => l.ConvertAll(p => new Vector2(Vector2.Dot(p, u), Vector2.Dot(p, w))));

            var xs = new List<float>();
            foreach (var l in local) foreach (var p in l) xs.Add(p.x);
            xs.Sort();
            var cuts = new List<float>();
            foreach (float x in xs) if (cuts.Count == 0 || x - cuts[cuts.Count - 1] > 1e-3f) cuts.Add(x);

            // spans across the floor along a line at x (even-odd over every loop)
            List<float> Spans(float x)
            {
                var hits = new List<float>();
                foreach (var l in local)
                    for (int i = 0; i < l.Count; i++)
                    {
                        Vector2 a = l[i], b = l[(i + 1) % l.Count];
                        if ((a.x <= x) == (b.x <= x)) continue;
                        hits.Add(Mathf.Lerp(a.y, b.y, (x - a.x) / (b.x - a.x)));
                    }
                hits.Sort();
                return hits;
            }
            bool Same(List<float> a, List<float> b)
            {
                if (a.Count != b.Count) return false;
                for (int i = 0; i < a.Count; i++) if (Mathf.Abs(a[i] - b[i]) > 1e-3f) return false;
                return true;
            }

            // strips: between the cuts, narrower where an edge slopes across
            var strips = new List<(float x0, float x1, List<float> spans)>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float x0 = cuts[i], x1 = cuts[i + 1], span = x1 - x0;
                var a = Spans(x0 + span * 1e-3f);
                var b = Spans(x1 - span * 1e-3f);
                float drift = 0f;
                if (a.Count == b.Count) for (int k = 0; k < a.Count; k++) drift = Mathf.Max(drift, Mathf.Abs(a[k] - b[k]));
                else drift = span;
                int n = Mathf.Clamp(Mathf.CeilToInt(drift / (2f * tolerance)), 1, 32);
                for (int k = 0; k < n; k++)
                {
                    float s0 = Mathf.Lerp(x0, x1, (float)k / n), s1 = Mathf.Lerp(x0, x1, (float)(k + 1) / n);
                    strips.Add((s0, s1, Spans((s0 + s1) * 0.5f)));
                }
            }
            // merge neighbours with the same spans
            for (int i = 0; i < strips.Count; i++)
            {
                var s = strips[i];
                while (i + 1 < strips.Count && Mathf.Abs(strips[i + 1].x0 - s.x1) < 1e-4f && Same(strips[i + 1].spans, s.spans))
                {
                    s.x1 = strips[i + 1].x1;
                    strips.RemoveAt(i + 1);
                }
                for (int k = 0; k + 1 < s.spans.Count; k += 2)
                {
                    float y0 = s.spans[k], y1 = s.spans[k + 1];
                    if (y1 - y0 < 1e-3f || s.x1 - s.x0 < 1e-3f) continue;
                    Vector2 c = u * ((s.x0 + s.x1) * 0.5f) + w * ((y0 + y1) * 0.5f);
                    result.Add((c, new Vector2(s.x1 - s.x0, y1 - y0), u));
                }
            }
            return result;
        }
    }
}
