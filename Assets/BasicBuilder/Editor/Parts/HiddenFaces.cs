using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Finds the faces nobody can see: a triangle pressed flat against another object's face that looks the other way
    /// (a wall's bottom on a floor, two walls' ends in a joint, a slab's underside on a wall's top) and removes it.
    /// A triangle goes only when its corners, edge middles and middle all lie on the other object's faces.
    /// </summary>
    internal static class HiddenFaces
    {
        const float Flat = 0.002f;   // how far apart two faces may be and still touch (m)
        const float Cell = 4f;       // faces are compared only with those of their building in the same 4 m cells

        struct Tri
        {
            public int obj, sub, index;   // whose mesh, which submesh, first index in it
            public Vector3 a, b, c, n;
        }

        /// <summary>Removes the hidden triangles from the objects' meshes (in place). Returns how many went.</summary>
        public static int Remove(List<GameObject> objects)
        {
            var meshes = new List<Mesh>();
            var tris = new List<Tri>();
            // by plane, building and 4 m cell: a face only meets faces of its own building, near it
            var planes = new Dictionary<((int, int, int, int) plane, int building, int x, int z), List<int>>();
            var buildingOf = new List<int>();
            for (int o = 0; o < objects.Count; o++)
            {
                var go = objects[o];
                var owner = go != null ? go.GetComponentInParent<Building>(true) : null;
                buildingOf.Add(owner != null ? Ids.Of(owner) : 0);
                var mf = go != null ? go.GetComponent<MeshFilter>() : null;
                var mesh = mf != null ? mf.sharedMesh : null;
                meshes.Add(mesh);
                if (mesh == null || !mesh.isReadable) continue;
                var m = go.transform.localToWorldMatrix;
                var v = mesh.vertices;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var idx = mesh.GetTriangles(s);
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[idx[i]]), b = m.MultiplyPoint3x4(v[idx[i + 1]]), c = m.MultiplyPoint3x4(v[idx[i + 2]]);
                        Vector3 n = Vector3.Cross(b - a, c - a);
                        if (n.sqrMagnitude < 1e-12f) continue;
                        n.Normalize();
                        int t = tris.Count;
                        tris.Add(new Tri { obj = o, sub = s, index = i, a = a, b = b, c = c, n = n });
                        var key = Key(n, Vector3.Dot(n, a), 0);
                        foreach (var (x, z) in Cells(a, b, c))
                        {
                            if (!planes.TryGetValue((key, buildingOf[o], x, z), out var l)) planes[(key, buildingOf[o], x, z)] = l = new List<int>();
                            l.Add(t);
                        }
                    }
                }
            }

            // the hidden ones, per object and submesh
            var hidden = new HashSet<(int obj, int sub, int index)>();
            var probe = new Vector3[7];
            var facing = new List<int>();
            var seenFace = new HashSet<int>();
            foreach (var t in tris)
            {
                // the faces of its building that look back at this one, in the same plane (and the planes beside it, for
                // rounding), in the cells it covers
                facing.Clear();
                seenFace.Clear();
                float d = Vector3.Dot(t.n, t.a);
                foreach (var (x, z) in Cells(t.a, t.b, t.c))
                    for (int k = -1; k <= 1; k++)
                        if (planes.TryGetValue((Key(-t.n, -d, k), buildingOf[t.obj], x, z), out var l))
                            foreach (int f in l) if (seenFace.Add(f)) facing.Add(f);
                if (facing.Count == 0) continue;
                Vector3 mid = (t.a + t.b + t.c) / 3f;
                // its corners and edge middles pulled in a millimetre, so a face that only meets along an edge stays
                probe[0] = In(t.a, mid); probe[1] = In(t.b, mid); probe[2] = In(t.c, mid);
                probe[3] = In((t.a + t.b) * 0.5f, mid); probe[4] = In((t.b + t.c) * 0.5f, mid); probe[5] = In((t.c + t.a) * 0.5f, mid);
                probe[6] = mid;
                bool covered = true;
                foreach (var p in probe)
                {
                    bool on = false;
                    foreach (int f in facing)
                    {
                        var o = tris[f];
                        if (o.obj == t.obj) continue;
                        if (Mathf.Abs(Vector3.Dot(o.n, p - o.a)) > Flat) continue;
                        if (Inside(p, o)) { on = true; break; }
                    }
                    if (!on) { covered = false; break; }
                }
                if (covered) hidden.Add((t.obj, t.sub, t.index));
            }
            if (hidden.Count == 0) return 0;

            for (int o = 0; o < meshes.Count; o++)
            {
                var mesh = meshes[o];
                if (mesh == null) continue;
                bool changed = false;
                var subs = new List<int[]>();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var idx = mesh.GetTriangles(s);
                    var keep = new List<int>(idx.Length);
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        if (hidden.Contains((o, s, i))) { changed = true; continue; }
                        keep.Add(idx[i]); keep.Add(idx[i + 1]); keep.Add(idx[i + 2]);
                    }
                    subs.Add(keep.ToArray());
                }
                if (!changed) continue;
                for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
                mesh.RecalculateBounds();
            }
            return hidden.Count;
        }

        /// <summary>The 4 m cells (x, z) a triangle's bounds cover, widened by the touching distance.</summary>
        static IEnumerable<(int, int)> Cells(Vector3 a, Vector3 b, Vector3 c)
        {
            int x0 = Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - Flat) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + Flat) / Cell);
            int z0 = Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - Flat) / Cell), z1 = Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + Flat) / Cell);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++) yield return (x, z);
        }

        static Vector3 In(Vector3 p, Vector3 mid)
        {
            Vector3 d = mid - p;
            float len = d.magnitude;
            return len > 0.002f ? p + d / len * 0.001f : p;
        }

        // a plane: its normal to a thousandth, its distance from the origin to 2 mm (shift: the neighbouring distance)
        static (int, int, int, int) Key(Vector3 n, float d, int shift) =>
            (Mathf.RoundToInt(n.x * 1000f), Mathf.RoundToInt(n.y * 1000f), Mathf.RoundToInt(n.z * 1000f), Mathf.RoundToInt(d / Flat) + shift);

        /// <summary>Whether p (on the triangle's plane) is inside it, its edges included.</summary>
        static bool Inside(Vector3 p, Tri t)
        {
            Vector3 c0 = Vector3.Cross(t.b - t.a, p - t.a), c1 = Vector3.Cross(t.c - t.b, p - t.b), c2 = Vector3.Cross(t.a - t.c, p - t.c);
            const float eps = -1e-7f;
            return Vector3.Dot(c0, t.n) >= eps && Vector3.Dot(c1, t.n) >= eps && Vector3.Dot(c2, t.n) >= eps;
        }
    }
}
