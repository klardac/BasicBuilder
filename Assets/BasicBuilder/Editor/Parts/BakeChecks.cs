using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Checks before a bake: faces of two parts lying in one plane over each other (they flicker, z-fighting), open
    /// edges (a hole in what should be closed) and degenerate triangles. Reported per part with a point to look at.
    /// </summary>
    internal static class BakeChecks
    {
        public enum Kind { OverlappingFaces, OpenEdges, DegenerateTriangles }

        public struct Issue
        {
            public Kind kind;
            public Component part, other;
            public Vector3 at;
            public int count;

            public override string ToString() => kind switch
            {
                Kind.OverlappingFaces => $"{part.name} and {other.name}: faces over each other (they will flicker)",
                Kind.OpenEdges => $"{part.name}: {count} open edge(s)",
                _ => $"{part.name}: {count} degenerate triangle(s)",
            };
        }

        struct Tri
        {
            public Vector3 a, b, c, n;
            public float d;
            public Bounds bounds;
            public int part;
        }

        public static List<Issue> Run(IList<Component> parts)
        {
            var issues = new List<Issue>();
            var all = new List<Tri>();
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var mf = parts[pi].GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh;
                var t = mf.transform;
                var v = m.vertices;
                var tris = m.triangles;
                int degenerate = 0;
                Vector3 firstBad = default;
                var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = t.TransformPoint(v[tris[i]]), b = t.TransformPoint(v[tris[i + 1]]), c = t.TransformPoint(v[tris[i + 2]]);
                    var cr = Vector3.Cross(b - a, c - a);
                    if (cr.magnitude < 2e-8f) { if (degenerate++ == 0) firstBad = a; continue; }
                    var n = cr.normalized;
                    var bo = new Bounds(a, Vector3.zero); bo.Encapsulate(b); bo.Encapsulate(c);
                    all.Add(new Tri { a = a, b = b, c = c, n = n, d = Vector3.Dot(n, a), bounds = bo, part = pi });
                    for (int j = 0; j < 3; j++)
                    {
                        var k = (Q(t.TransformPoint(v[tris[i + j]])), Q(t.TransformPoint(v[tris[i + (j + 1) % 3]])));
                        if (k.Item1 == k.Item2) continue;
                        directed[k] = directed.TryGetValue(k, out int cnt) ? cnt + 1 : 1;
                    }
                }
                if (degenerate > 0) issues.Add(new Issue { kind = Kind.DegenerateTriangles, part = parts[pi], at = firstBad, count = degenerate });
                int open = 0;
                Vector3 firstOpen = default;
                foreach (var kv in directed)
                {
                    directed.TryGetValue((kv.Key.Item2, kv.Key.Item1), out int back);
                    if (kv.Value != back) { if (open++ == 0) firstOpen = (Vector3)kv.Key.Item1 / 1000f; }
                }
                // an imported mesh may be open by design, and Basic Builder cannot change it
                if (open > 0 && !(parts[pi] is BuilderCutTarget)) issues.Add(new Issue { kind = Kind.OpenEdges, part = parts[pi], at = firstOpen, count = open });
            }

            // faces of different parts in one plane, facing the same way, over each other
            var buckets = new Dictionary<(int, int, int, int), List<int>>();
            for (int i = 0; i < all.Count; i++)
            {
                var k = (Mathf.RoundToInt(all[i].n.x * 200f), Mathf.RoundToInt(all[i].n.y * 200f), Mathf.RoundToInt(all[i].n.z * 200f), Mathf.RoundToInt(all[i].d * 500f));
                if (!buckets.TryGetValue(k, out var l)) buckets[k] = l = new List<int>();
                l.Add(i);
            }
            var reported = new HashSet<(int, int)>();
            foreach (var l in buckets.Values)
                for (int x = 0; x < l.Count; x++)
                    for (int y = x + 1; y < l.Count; y++)
                    {
                        Tri p = all[l[x]], q = all[l[y]];
                        if (p.part == q.part) continue;
                        var key = (Mathf.Min(p.part, q.part), Mathf.Max(p.part, q.part));
                        if (reported.Contains(key) || !p.bounds.Intersects(q.bounds)) continue;
                        if (Vector3.Dot(p.n, q.n) < 0.9995f || Mathf.Abs(p.d - q.d) > 1e-3f) continue;
                        if (!Overlap(p, q)) continue;
                        reported.Add(key);
                        issues.Add(new Issue { kind = Kind.OverlappingFaces, part = parts[p.part], other = parts[q.part], at = (p.a + p.b + p.c) / 3f });
                    }
            return issues;
        }

        static Vector3Int Q(Vector3 p) => Vector3Int.RoundToInt(p * 1000f);

        /// <summary>Two coplanar triangles share some area (not just an edge or a corner).</summary>
        static bool Overlap(Tri p, Tri q)
        {
            var u = (p.b - p.a).normalized;
            var w = Vector3.Cross(p.n, u);
            Vector2 F(Vector3 v) => new Vector2(Vector3.Dot(v - p.a, u), Vector3.Dot(v - p.a, w));
            var A = new[] { F(p.a), F(p.b), F(p.c) };
            var B = new[] { F(q.a), F(q.b), F(q.c) };
            // separating axis test with a margin: touching does not count
            const float margin = 2e-3f;
            foreach (var tri in new[] { A, B })
                for (int i = 0; i < 3; i++)
                {
                    Vector2 e = tri[(i + 1) % 3] - tri[i], ax = new Vector2(-e.y, e.x).normalized;
                    float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
                    foreach (var v in A) { float d = Vector2.Dot(v, ax); a0 = Mathf.Min(a0, d); a1 = Mathf.Max(a1, d); }
                    foreach (var v in B) { float d = Vector2.Dot(v, ax); b0 = Mathf.Min(b0, d); b1 = Mathf.Max(b1, d); }
                    if (a1 <= b0 + margin || b1 <= a0 + margin) return false;
                }
            return true;
        }
    }
}
