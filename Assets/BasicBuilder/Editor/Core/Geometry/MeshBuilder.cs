using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Collects quads (and the few triangles that cannot be quads) with metric UVs, then writes a Unity mesh.
    /// Each quad becomes two triangles that share the a-c diagonal, so the quad layout survives export
    /// (Blender: Tris to Quads). UVs are stored in metres and turned into texture UVs per submesh
    /// (<see cref="SurfaceUv"/>), which keeps the texel density the same on every face.
    /// </summary>
    internal sealed class MeshBuilder
    {
        /// <summary>
        /// While set, every mesh made new (not one reused) is added to it: a house's build try keeps its own, so a try that
        /// fails frees exactly the meshes it made and no other.
        /// </summary>
        internal static List<Mesh> Ledger;

        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<List<int>> triangles = new List<List<int>>();
        // M9.4d: a cleared builder's submesh lists, kept for its next ones (a drag clears and refills the same builders)
        readonly Stack<List<int>> spare = new Stack<List<int>>();
        readonly Dictionary<int, int> copied = new Dictionary<int, int>();
        /// <summary>Every quad and single triangle as added (for copying one builder into another).</summary>
        readonly List<(bool quad, int[] idx)> primitives = new List<(bool, int[])>();

        /// <summary>Off: quads and triangles are not kept one by one (nothing allocated per face; <see cref="Triangles"/> stays empty).</summary>
        public bool keepPrimitives = true;

        /// <summary>The quads (4 indices) and single triangles (3 indices) added so far.</summary>
        public IReadOnlyList<(bool quad, int[] idx)> Triangles() => primitives;

        /// <summary>Number of quads added.</summary>
        public int QuadCount { get; private set; }

        /// <summary>Number of single triangles added (not part of a quad).</summary>
        public int TriangleCount { get; private set; }

        public int VertexCount => positions.Count;
        public int SubmeshCount => triangles.Count;

        public Vector3 Position(int i) => positions[i];
        public Vector2 Uv(int i) => uvs[i];
        public Vector3 Normal(int i) => normals[i];

        /// <summary>Number of triangles in a submesh.</summary>
        public int TrianglesIn(int submesh) => submesh < triangles.Count ? triangles[submesh].Count / 3 : 0;

        /// <summary>Moves submesh i into submesh map[i] (to merge slots that use the same material).</summary>
        public void RemapSubmeshes(IReadOnlyList<int> map, int count)
        {
            var merged = new List<List<int>>();
            for (int i = 0; i < count; i++) merged.Add(new List<int>());
            for (int s = 0; s < triangles.Count; s++)
            {
                int to = s < map.Count ? map[s] : 0;
                merged[Mathf.Clamp(to, 0, count - 1)].AddRange(triangles[s]);
            }
            triangles.Clear();
            triangles.AddRange(merged);
        }

        /// <summary>Adds a vertex. <paramref name="uvMetres"/> is the surface position in metres.</summary>
        public int AddVertex(Vector3 position, Vector3 normal, Vector2 uvMetres)
        {
            positions.Add(position);
            normals.Add(normal);
            uvs.Add(uvMetres);
            return positions.Count - 1;
        }

        /// <summary>M9.8: mirrored across its x = 0 plane (x and the normals' x negated, the triangles wound the other way).</summary>
        public void MirrorX()
        {
            for (int i = 0; i < positions.Count; i++)
            {
                var v = positions[i]; v.x = -v.x; positions[i] = v;
                var n = normals[i]; n.x = -n.x; normals[i] = n;
            }
            foreach (var t in triangles) for (int i = 0; i + 2 < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
            foreach (var (_, idx) in primitives) System.Array.Reverse(idx);
        }

        /// <summary>
        /// M9.8: a copy holding exactly what this one holds, in lists of that size (none grown): what is kept of a builder
        /// filled again for each part, so making a part leaves no garbage of grown lists behind.
        /// </summary>
        public MeshBuilder Exact()
        {
            var r = new MeshBuilder { keepPrimitives = keepPrimitives, QuadCount = QuadCount, TriangleCount = TriangleCount };
            r.positions.Capacity = r.normals.Capacity = r.uvs.Capacity = positions.Count;
            r.positions.AddRange(positions); r.normals.AddRange(normals); r.uvs.AddRange(uvs);
            foreach (var t in triangles) { var l = new List<int>(t.Count); l.AddRange(t); r.triangles.Add(l); }
            if (keepPrimitives && primitives.Count > 0) { r.primitives.Capacity = primitives.Count; r.primitives.AddRange(primitives); }
            return r;
        }

        /// <summary>Forgets everything added.</summary>
        public void Clear()
        {
            positions.Clear(); normals.Clear(); uvs.Clear(); primitives.Clear();
            foreach (var t in triangles) { t.Clear(); spare.Push(t); }
            triangles.Clear();
            QuadCount = TriangleCount = 0;
        }

        /// <summary>Turns the vertices added from the given one on about a pivot, then moves them.</summary>
        public void Move(int from, Vector3 pivot, Quaternion turn, Vector3 by)
        {
            for (int i = from; i < positions.Count; i++)
            {
                positions[i] = pivot + turn * (positions[i] - pivot) + by;
                normals[i] = turn * normals[i];
            }
        }

        List<int> Sub(int submesh)
        {
            if (submesh < 0) throw new ArgumentOutOfRangeException(nameof(submesh));
            while (triangles.Count <= submesh) triangles.Add(spare.Count > 0 ? spare.Pop() : new List<int>());
            return triangles[submesh];
        }

        /// <summary>
        /// Each triangle of the submeshes from <paramref name="from"/> on that <paramref name="split"/> splits (null: kept as it
        /// is) made of the pieces it gives: convex polygons on the triangle, each in its submesh, wound as the triangle; their
        /// corners take the triangle's normal and UV where they are.
        /// </summary>
        internal void Split(int from, Func<int, Vector3, Vector3, Vector3, List<(List<Vector3> poly, int sub)>> split)
        {
            var was = new List<List<int>>(triangles.Count);
            for (int s = 0; s < triangles.Count; s++) { was.Add(new List<int>(triangles[s])); if (s >= from) triangles[s].Clear(); }
            for (int s = from; s < was.Count; s++)
                for (int i = 0; i + 2 < was[s].Count; i += 3)
                {
                    int a = was[s][i], b = was[s][i + 1], c = was[s][i + 2];
                    var pieces = split(s, positions[a], positions[b], positions[c]);
                    if (pieces == null) { var dst = Sub(s); dst.Add(a); dst.Add(b); dst.Add(c); continue; }
                    Vector3 pa = positions[a], pb = positions[b], pc = positions[c];
                    Vector3 e0 = pb - pa, e1 = pc - pa;
                    float d00 = Vector3.Dot(e0, e0), d01 = Vector3.Dot(e0, e1), d11 = Vector3.Dot(e1, e1), den = d00 * d11 - d01 * d01;
                    int At(Vector3 p)
                    {
                        var e2 = p - pa;
                        float d20 = Vector3.Dot(e2, e0), d21 = Vector3.Dot(e2, e1);
                        float v = Mathf.Abs(den) < 1e-20f ? 0f : (d11 * d20 - d01 * d21) / den, w = Mathf.Abs(den) < 1e-20f ? 0f : (d00 * d21 - d01 * d20) / den, u = 1f - v - w;
                        positions.Add(p);
                        normals.Add((normals[a] * u + normals[b] * v + normals[c] * w).normalized);
                        uvs.Add(uvs[a] * u + uvs[b] * v + uvs[c] * w);
                        return positions.Count - 1;
                    }
                    foreach (var (poly, sub) in pieces)
                    {
                        if (poly.Count < 3) continue;
                        int p0 = At(poly[0]), prev = At(poly[1]);
                        var dst = Sub(sub);
                        for (int k = 2; k < poly.Count; k++) { int next = At(poly[k]); dst.Add(p0); dst.Add(prev); dst.Add(next); prev = next; }
                    }
                }
        }

        /// <summary>Makes sure the mesh has at least this many submeshes (empty ones are allowed).</summary>
        public void EnsureSubmeshes(int count) { if (count > 0) Sub(count - 1); }

        /// <summary>M7.3: what a cut made (its positions, normals, first UVs in metres and submeshes), as a builder.</summary>
        internal static MeshBuilder From(CutResult r)
        {
            var mb = new MeshBuilder { keepPrimitives = false };
            var uv = r.uvs != null && r.uvs.Length > 0 ? r.uvs[0] : null;
            for (int i = 0; i < r.positions.Count; i++)
                mb.AddVertex(r.positions[i], i < r.normals.Count ? r.normals[i] : Vector3.up, uv != null && i < uv.Count ? uv[i] : Vector2.zero);
            mb.EnsureSubmeshes(r.submeshes.Length);
            for (int s = 0; s < r.submeshes.Length; s++)
                for (int i = 0; i + 2 < r.submeshes[s].Count; i += 3) mb.AddTriangle(r.submeshes[s][i], r.submeshes[s][i + 1], r.submeshes[s][i + 2], s);
            return mb;
        }

        /// <summary>
        /// Adds the quad a-b-c-d. Corners go clockwise seen from the front (Unity's winding).
        /// A quad with two equal corners is added as a triangle; a quad with no area is skipped.
        /// </summary>
        public void AddQuad(int a, int b, int c, int d, int submesh)
        {
            bool ab = Same(a, b), bc = Same(b, c), cd = Same(c, d), da = Same(d, a);
            int collapsed = (ab ? 1 : 0) + (bc ? 1 : 0) + (cd ? 1 : 0) + (da ? 1 : 0);
            if (collapsed >= 2) return;
            if (collapsed == 1)
            {
                if (ab) AddTriangle(a, c, d, submesh);
                else if (bc) AddTriangle(a, b, d, submesh);
                else if (cd) AddTriangle(a, b, c, submesh);
                else AddTriangle(a, b, c, submesh);
                return;
            }
            var t = Sub(submesh);
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(d);
            if (keepPrimitives) primitives.Add((true, new[] { a, b, c, d }));
            QuadCount++;
        }

        /// <summary>Adds a triangle (clockwise seen from the front). Triangles with no area are skipped.</summary>
        public void AddTriangle(int a, int b, int c, int submesh)
        {
            Vector3 n = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            if (n.sqrMagnitude < 1e-14f) return;
            var t = Sub(submesh);
            t.Add(a); t.Add(b); t.Add(c);
            if (keepPrimitives) primitives.Add((false, new[] { a, b, c }));
            TriangleCount++;
        }

        /// <summary>Adds everything of another builder, its submesh s going into <paramref name="slotOf"/>[s].</summary>
        public void Append(MeshBuilder other, IReadOnlyList<int> slotOf)
        {
            int at = positions.Count;
            positions.AddRange(other.positions);
            normals.AddRange(other.normals);
            uvs.AddRange(other.uvs);
            for (int s = 0; s < other.triangles.Count; s++)
            {
                var dst = Sub(slotOf[s]);
                foreach (int v in other.triangles[s]) dst.Add(v + at);
            }
            if (keepPrimitives) foreach (var (quad, idx) in other.primitives)
            {
                var moved = new int[idx.Length];
                for (int i = 0; i < idx.Length; i++) moved[i] = idx[i] + at;
                primitives.Add((quad, moved));
            }
            QuadCount += other.QuadCount;
            TriangleCount += other.TriangleCount;
        }

        /// <summary>
        /// As <see cref="Append(MeshBuilder, IReadOnlyList{int})"/>, slot s's UVs (metres) moved by <paramref name="uv"/>[s] where it
        /// is on (M7.5: q = (turned p + offset) / scale, so a material's own tiling comes on top as 2.43's). Its vertices are
        /// copied for it: a vertex of two slots keeps each one's UVs.
        /// </summary>
        public void Append(MeshBuilder other, IReadOnlyList<int> slotOf, PlanUv[] uv)
        {
            if (uv == null) { Append(other, slotOf); return; }
            int at = positions.Count;
            positions.AddRange(other.positions);
            normals.AddRange(other.normals);
            uvs.AddRange(other.uvs);
            for (int s = 0; s < other.triangles.Count; s++)
            {
                var dst = Sub(slotOf[s]);
                var u = s < uv.Length ? uv[s] : default;
                if (!u.on) { foreach (int v in other.triangles[s]) dst.Add(v + at); continue; }
                float r = u.rotation * Mathf.Deg2Rad, c = Mathf.Cos(r), sn = Mathf.Sin(r);
                copied.Clear();
                foreach (int v in other.triangles[s])
                {
                    if (!copied.TryGetValue(v, out int o))
                    {
                        o = positions.Count;
                        positions.Add(other.positions[v]);
                        normals.Add(other.normals[v]);
                        var p = other.uvs[v];
                        uvs.Add(new Vector2((c * p.x - sn * p.y + u.offset.x) / u.scale.x, (sn * p.x + c * p.y + u.offset.y) / u.scale.y));
                        copied[v] = o;
                    }
                    dst.Add(o);
                }
            }
            QuadCount += other.QuadCount;
            TriangleCount += other.TriangleCount;
        }

        bool Same(int a, int b) => a == b || (positions[a] - positions[b]).sqrMagnitude < 1e-12f;

        // ToMesh's working lists, kept between calls (the editor's main thread only): a mesh made again allocates nothing here
        static readonly List<Vector3> outPos = new List<Vector3>(), outNrm = new List<Vector3>();
        static readonly List<Vector2> outUv = new List<Vector2>();
        static readonly Dictionary<long, int> remap = new Dictionary<long, int>();
        static readonly List<List<int>> outTris = new List<List<int>>();

        /// <summary>
        /// Writes the mesh. <paramref name="surfaces"/> gives the UV mapping per submesh (missing entries are metric).
        /// A vertex used by submeshes with different mappings is split.
        /// </summary>
        public Mesh ToMesh(string name, IReadOnlyList<SurfaceUv> surfaces, bool lightmapUvs, Mesh reuse = null)
        {
            outPos.Clear(); outNrm.Clear(); outUv.Clear(); remap.Clear();
            while (outTris.Count < triangles.Count) outTris.Add(new List<int>());
            for (int s = 0; s < triangles.Count; s++)
            {
                var map = surfaces != null && s < surfaces.Count ? surfaces[s] : SurfaceUv.Metric;
                var src = triangles[s];
                var dst = outTris[s];
                dst.Clear();
                foreach (int v in src)
                {
                    long key = ((long)s << 32) | (uint)v;
                    if (!remap.TryGetValue(key, out int o))
                    {
                        o = outPos.Count;
                        outPos.Add(positions[v]);
                        outNrm.Add(normals[v]);
                        outUv.Add(map.Apply(uvs[v]));
                        remap.Add(key, o);
                    }
                    dst.Add(o);
                }
            }

            var mesh = reuse;
            if (mesh == null) { mesh = new Mesh(); Ledger?.Add(mesh); }
            mesh.Clear(false); // its channels too: a mesh rebuilt without colours (or lightmap UVs) has none left over
            if (name != null) mesh.name = name;
            mesh.indexFormat = outPos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(outPos);
            mesh.SetNormals(outNrm);
            mesh.SetUVs(0, outUv);
            mesh.subMeshCount = Math.Max(1, triangles.Count);
            for (int s = 0; s < triangles.Count; s++) mesh.SetTriangles(outTris[s], s, false);
            mesh.RecalculateBounds();
            if (outPos.Count > 0)
            {
                mesh.RecalculateTangents();
                if (lightmapUvs) LightmapUvs.Generate(mesh);
            }
            return mesh;
        }

    }
}
