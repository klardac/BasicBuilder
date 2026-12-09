using System.Collections.Generic;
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
            Vector2 u = Vector2.right;
            float best = -1f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 d = outline[(i + 1) % outline.Count] - outline[i];
                if (d.sqrMagnitude > best) { best = d.sqrMagnitude; u = d.normalized; }
            }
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
