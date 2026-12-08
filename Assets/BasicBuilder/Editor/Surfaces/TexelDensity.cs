using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Measures the texel density (pixels per metre) of a mesh's UVs.</summary>
    internal static class TexelDensity
    {
        public struct Stats
        {
            public float min, max, average;
            public int triangles;
            public override string ToString() => triangles == 0 ? "no triangles" : $"{average:0} px/m (min {min:0}, max {max:0})";
        }

        /// <summary>
        /// Per triangle: sqrt(UV area * texture pixels / surface area), in the mesh's local units.
        /// <paramref name="scale"/> is the object's scale (lossyScale) so the result is in world metres.
        /// </summary>
        public static Stats Measure(Mesh mesh, int submesh, Vector2Int textureSize, Vector3 scale)
        {
            var s = new Stats { min = float.MaxValue, max = 0f };
            if (mesh == null || submesh < 0 || submesh >= mesh.subMeshCount) return s;
            var v = mesh.vertices;
            var uv = mesh.uv;
            if (uv == null || uv.Length != v.Length) return s;
            var t = mesh.GetTriangles(submesh);
            double sumArea = 0, sumWeighted = 0;
            float pixels = (float)textureSize.x * textureSize.y;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = Vector3.Scale(v[t[i]], scale), b = Vector3.Scale(v[t[i + 1]], scale), c = Vector3.Scale(v[t[i + 2]], scale);
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                Vector2 ua = uv[t[i]], ub = uv[t[i + 1]], uc = uv[t[i + 2]];
                float uvArea = Mathf.Abs((ub.x - ua.x) * (uc.y - ua.y) - (uc.x - ua.x) * (ub.y - ua.y)) * 0.5f;
                if (area < 1e-8f) continue;
                float d = Mathf.Sqrt(uvArea * pixels / area);
                s.min = Mathf.Min(s.min, d);
                s.max = Mathf.Max(s.max, d);
                sumArea += area;
                sumWeighted += d * area;
                s.triangles++;
            }
            if (s.triangles == 0) { s.min = 0; return s; }
            s.average = (float)(sumWeighted / sumArea);
            return s;
        }
    }
}
