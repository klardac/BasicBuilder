using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Mesh checks: what is wrong inside one part's mesh (open or badly shared edges, faces turned inside out, degenerate
    /// triangles, broken or mirrored UVs, missing materials), and, before a bake, faces of two parts lying in one plane
    /// over each other (they flicker). Each issue has a point to look at and the edges or triangles to mark.
    /// </summary>
    internal static class BakeChecks
    {
        public enum Kind { OverlappingFaces, OpenEdges, DegenerateTriangles, NonManifold, FlippedNormals, UvErrors, MissingMaterials }

        public struct Issue
        {
            public Kind kind;
            public Component part, other;
            public Vector3 at;
            public int count;
            /// <summary>World-space segments that show where it is.</summary>
            public List<(Vector3 a, Vector3 b)> marks;

            public string Message => kind switch
            {
                Kind.OverlappingFaces => $"faces over {(other != null ? other.name : "another part")}'s (they will flicker)",
                Kind.OpenEdges => $"{count} open edge(s): a hole in the surface",
                Kind.NonManifold => $"{count} edge(s) shared by more than two faces, or by two turned opposite ways",
                Kind.FlippedNormals => $"{count} face(s) turned inside out",
                Kind.UvErrors => $"{count} face(s) with broken or mirrored UVs",
                Kind.MissingMaterials => $"{count} submesh(es) without a material",
                _ => $"{count} degenerate triangle(s)",
            };

            public override string ToString() => $"{part.name}: {Message}";
        }

        struct Tri
        {
            public Vector3 a, b, c, n;
            public float d;
            public Bounds bounds;
            public int part;
        }

        const int MaxMarks = 300;

        /// <summary>The checks of one part's own mesh.</summary>
        public static List<Issue> Part(Component part) => Check(part, null, 0);

        // a mesh's own checks in its own space, by the signature it was built from: the parts sharing it (a street of
        // same houses) are checked once
        static readonly Dictionary<Mesh, (string sig, bool imported, List<Issue> issues)> byMesh = new Dictionary<Mesh, (string, bool, List<Issue>)>();

        /// <summary>
        /// As <see cref="Part"/>, the mesh's checks taken from another part built the same way when this one stands unscaled
        /// and unmirrored (then its world is its mesh moved and turned); else worked out for it alone.
        /// </summary>
        public static List<Issue> Part(Component part, string sig)
        {
            var mf = part != null ? part.GetComponent<MeshFilter>() : null;
            var mesh = mf != null ? mf.sharedMesh : null;
            var s = part != null ? part.transform.lossyScale : Vector3.zero;
            if (mesh == null || sig == null || (s - Vector3.one).sqrMagnitude > 1e-8f) return Part(part);
            bool imported = part is BuilderCutTarget;
            if (!byMesh.TryGetValue(mesh, out var kept) || kept.sig != sig || kept.imported != imported)
            {
                if (byMesh.Count > 4096) foreach (var gone in byMesh.Keys.Where(k => k == null).ToList()) byMesh.Remove(gone);
                byMesh[mesh] = kept = (sig, imported, Check(part, null, 0, Matrix4x4.identity, false));
            }
            var t = part.transform;
            var issues = new List<Issue>();
            foreach (var i in kept.issues)
            {
                var marks = new List<(Vector3, Vector3)>(i.marks.Count);
                foreach (var (a, b) in i.marks) marks.Add((t.TransformPoint(a), t.TransformPoint(b)));
                issues.Add(new Issue { kind = i.kind, part = part, other = i.other, at = t.TransformPoint(i.at), count = i.count, marks = marks });
            }
            Materials(part, mesh, issues);
            return issues;
        }

        /// <summary>Every part's own checks, and faces of different parts over each other.</summary>
        public static List<Issue> Run(IList<Component> parts)
        {
            var issues = new List<Issue>();
            var all = new List<Tri>();
            for (int pi = 0; pi < parts.Count; pi++) issues.AddRange(Check(parts[pi], all, pi));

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
                        issues.Add(new Issue
                        {
                            kind = Kind.OverlappingFaces, part = parts[p.part], other = parts[q.part], at = (p.a + p.b + p.c) / 3f, count = 1,
                            marks = new List<(Vector3, Vector3)> { (p.a, p.b), (p.b, p.c), (p.c, p.a) },
                        });
                    }
            return issues;
        }

        static List<Issue> Check(Component part, List<Tri> all, int index)
        {
            var mf = part != null ? part.GetComponent<MeshFilter>() : null;
            return Check(part, all, index, mf != null ? mf.transform.localToWorldMatrix : Matrix4x4.identity, true);
        }

        /// <summary>The checks in the space <paramref name="space"/> takes the mesh to (the world, or its own).</summary>
        static List<Issue> Check(Component part, List<Tri> all, int index, Matrix4x4 space, bool materials)
        {
            var issues = new List<Issue>();
            var mf = part != null ? part.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return issues;
            var m = mf.sharedMesh;
            var v = m.vertices;
            var normals = m.normals;
            var uv = m.uv;
            bool imported = part is BuilderCutTarget; // a model of yours: open or mirrored by design, and not Basic Builder's to fix
            var found = new Dictionary<Kind, Issue>();
            void Note(Kind kind, Vector3 a, Vector3 b, Vector3? c)
            {
                if (!found.TryGetValue(kind, out var issue)) issue = new Issue { kind = kind, part = part, at = c is Vector3 cc ? (a + b + cc) / 3f : (a + b) * 0.5f, marks = new List<(Vector3, Vector3)>() };
                issue.count++;
                if (issue.marks.Count < MaxMarks)
                {
                    issue.marks.Add((a, b));
                    if (c is Vector3 k) { issue.marks.Add((b, k)); issue.marks.Add((k, a)); }
                }
                found[kind] = issue;
            }
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            var where = new Dictionary<(Vector3Int, Vector3Int), (Vector3, Vector3)>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tris = m.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int ia = tris[i], ib = tris[i + 1], ic = tris[i + 2];
                    Vector3 a = space.MultiplyPoint3x4(v[ia]), b = space.MultiplyPoint3x4(v[ib]), c = space.MultiplyPoint3x4(v[ic]);
                    var cr = Vector3.Cross(b - a, c - a);
                    if (cr.magnitude < 2e-8f) { Note(Kind.DegenerateTriangles, a, b, c); continue; }
                    var n = cr.normalized;
                    // its corners' normals face the other way
                    if (normals.Length == v.Length && Vector3.Dot(n, space.rotation * (normals[ia] + normals[ib] + normals[ic])) < 0f) Note(Kind.FlippedNormals, a, b, c);
                    // UVs that are not numbers, squashed flat, or mirrored (Basic Builder never mirrors a texture)
                    if (uv.Length == v.Length)
                    {
                        Vector2 p = uv[ia], q = uv[ib], r = uv[ic];
                        float signed = (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
                        bool broken = float.IsNaN(signed) || float.IsInfinity(signed) || Mathf.Abs(signed) < 1e-12f;
                        if (broken || !imported && signed > 1e-6f) Note(Kind.UvErrors, a, b, c);
                    }
                    if (all != null)
                    {
                        var bo = new Bounds(a, Vector3.zero); bo.Encapsulate(b); bo.Encapsulate(c);
                        all.Add(new Tri { a = a, b = b, c = c, n = n, d = Vector3.Dot(n, a), bounds = bo, part = index });
                    }
                    foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) })
                    {
                        var k = (Q(x), Q(y));
                        if (k.Item1 == k.Item2) continue;
                        directed[k] = directed.TryGetValue(k, out int cnt) ? cnt + 1 : 1;
                        where[k] = (x, y);
                    }
                }
            }
            // every edge once: one face on it (open), or not one face each way (three or more, or two turned opposite ways)
            var seen = new HashSet<(Vector3Int, Vector3Int)>();
            foreach (var kv in directed)
            {
                if (seen.Contains(kv.Key)) continue;
                var back = (kv.Key.Item2, kv.Key.Item1);
                seen.Add(kv.Key);
                seen.Add(back);
                directed.TryGetValue(back, out int against);
                var (x, y) = where[kv.Key];
                if (kv.Value + against == 1) { if (!imported) Note(Kind.OpenEdges, x, y, null); }
                else if (kv.Value != against) Note(Kind.NonManifold, x, y, null);
            }
            if (materials) Materials(part, m, issues);
            issues.AddRange(found.Values);
            return issues;
        }

        static void Materials(Component part, Mesh m, List<Issue> issues)
        {
            var renderer = part.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            var mats = renderer.sharedMaterials;
            int missing = 0;
            for (int s = 0; s < m.subMeshCount; s++) if (s >= mats.Length || mats[s] == null) missing++;
            if (missing > 0) issues.Add(new Issue { kind = Kind.MissingMaterials, part = part, at = renderer.bounds.center, count = missing, marks = new List<(Vector3, Vector3)>() });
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
