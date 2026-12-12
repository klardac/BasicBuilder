using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>What a building weighs: triangles, the quads among them, colliders, materials and meshes. Worked out again only when meshes were written.</summary>
    internal static class MeshStats
    {
        internal struct Counts
        {
            public int tris, quads, colliders, materials, meshes;
            public override string ToString() => $"{tris:N0} tris · {quads:N0} quads · {colliders:N0} colliders · {materials} materials · {meshes} meshes";
        }

        static readonly Dictionary<int, (int revision, Counts counts)> cache = new Dictionary<int, (int, Counts)>();

        /// <summary>The counts of some parts' own meshes (not their children's), and how many objects draw them.</summary>
        public static Counts Of(IEnumerable<Component> parts, out int objects)
        {
            var n = new Counts();
            var mats = new HashSet<Material>();
            objects = 0;
            foreach (var p in parts)
            {
                if (p == null) continue;
                var mf = p.GetComponent<MeshFilter>();
                var m = mf != null ? mf.sharedMesh : null;
                if (m == null) continue;
                objects++;
                n.meshes++;
                var r = p.GetComponent<MeshRenderer>();
                if (r != null) foreach (var mat in r.sharedMaterials) if (mat != null) mats.Add(mat);
                var v = m.vertices;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                    var t = m.GetTriangles(s);
                    n.tris += t.Length / 3;
                    n.quads += Quads(t, v);
                }
                n.colliders += p.GetComponents<Collider>().Length;
                var cols = p.transform.Find(BuilderSystem.CollidersName);
                if (cols != null) n.colliders += cols.GetComponentsInChildren<Collider>().Length;
            }
            n.materials = mats.Count;
            return n;
        }

        public static Counts Of(GameObject root)
        {
            int id = root.GetInstanceID();
            if (cache.TryGetValue(id, out var c) && c.revision == BuilderSystem.Revision) return c.counts;
            var n = new Counts();
            var mats = new HashSet<Material>();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (m == null) continue;
                n.meshes++;
                var r = mf.GetComponent<MeshRenderer>();
                if (r != null) foreach (var mat in r.sharedMaterials) if (mat != null) mats.Add(mat);
                var v = m.vertices;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                    var t = m.GetTriangles(s);
                    n.tris += t.Length / 3;
                    n.quads += Quads(t, v);
                }
            }
            n.colliders = root.GetComponentsInChildren<Collider>().Length;
            n.materials = mats.Count;
            cache[id] = (BuilderSystem.Revision, n);
            return n;
        }

        /// <summary>Triangles written in pairs that share an edge and lie in one plane: the quads the meshes are made of.</summary>
        internal static int Quads(int[] t, Vector3[] v)
        {
            int quads = 0;
            for (int i = 0; i + 5 < t.Length; i += 3)
            {
                Vector3 na = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]), nb = Vector3.Cross(v[t[i + 4]] - v[t[i + 3]], v[t[i + 5]] - v[t[i + 3]]);
                if (na.sqrMagnitude < 1e-16f || nb.sqrMagnitude < 1e-16f || Vector3.Dot(na.normalized, nb.normalized) < 0.999f) continue;
                int shared = 0;
                for (int a = 0; a < 3; a++)
                    for (int b = 0; b < 3; b++)
                        if ((v[t[i + a]] - v[t[i + 3 + b]]).sqrMagnitude < 1e-10f) shared++;
                if (shared == 2) { quads++; i += 3; }
            }
            return quads;
        }
    }
}
