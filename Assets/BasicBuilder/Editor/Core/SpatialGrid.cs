using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M9.4c: what <see cref="SpatialGrid{T}.WalkRay"/> asks as it goes (a struct, so a walk makes no garbage).</summary>
    internal interface IRayVisitor<T>
    {
        /// <summary>Whether to go on into a cell the ray enters at <paramref name="enter"/> (its distance along the ray).</summary>
        bool Before(float enter);
        /// <summary>A thing filed in that cell, given once a walk; false stops the walk.</summary>
        bool Visit(T item);
    }

    /// <summary>
    /// Things with world bounds, filed by the square cells of the ground (x, z) they cover, so the ones near a place are
    /// found without looking at all of them. A thing in several cells is given once. A thing that would cover very many cells
    /// is kept aside and given by every query (it is near everything).
    /// </summary>
    internal sealed class SpatialGrid<T>
    {
        const int MaxCells = 1024;

        readonly float cell;
        readonly Dictionary<Vector2Int, List<T>> cells = new Dictionary<Vector2Int, List<T>>();
        readonly Dictionary<T, Bounds> bounds = new Dictionary<T, Bounds>();
        readonly HashSet<T> large = new HashSet<T>();
        // the lowest and highest point ever filed (not shrunk when a thing goes: a cell's box is only ever too tall)
        float yMin = float.MaxValue, yMax = float.MinValue;
        // the cells ever filed (x, z), not shrunk either: a ray walk is kept inside them
        Vector2Int lo = new Vector2Int(int.MaxValue, int.MaxValue), hi = new Vector2Int(int.MinValue, int.MinValue);
        readonly HashSet<T> walked = new HashSet<T>();

        public SpatialGrid(float cellSize) => cell = Mathf.Max(0.01f, cellSize);

        public int Count => bounds.Count;
        public float CellSize => cell;

        public bool TryGetBounds(T item, out Bounds b) => bounds.TryGetValue(item, out b);

        (Vector2Int min, Vector2Int max) Cells(Bounds b) =>
            (new Vector2Int(Mathf.FloorToInt(b.min.x / cell), Mathf.FloorToInt(b.min.z / cell)),
             new Vector2Int(Mathf.FloorToInt(b.max.x / cell), Mathf.FloorToInt(b.max.z / cell)));

        static bool TooMany(Vector2Int min, Vector2Int max) => (long)(max.x - min.x + 1) * (max.y - min.y + 1) > MaxCells;

        /// <summary>Files a thing where its bounds are (moved there if it was filed before).</summary>
        public void Register(T item, Bounds b)
        {
            Unregister(item);
            bounds[item] = b;
            yMin = Mathf.Min(yMin, b.min.y);
            yMax = Mathf.Max(yMax, b.max.y);
            var (min, max) = Cells(b);
            if (TooMany(min, max)) { large.Add(item); return; }
            lo = Vector2Int.Min(lo, min);
            hi = Vector2Int.Max(hi, max);
            for (int x = min.x; x <= max.x; x++)
                for (int z = min.y; z <= max.y; z++)
                {
                    var key = new Vector2Int(x, z);
                    if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<T>();
                    list.Add(item);
                }
        }

        /// <summary>The same as <see cref="Register"/>: a thing that moved is filed where it is now.</summary>
        public void UpdateBounds(T item, Bounds b) => Register(item, b);

        public void Unregister(T item)
        {
            if (!bounds.TryGetValue(item, out var b)) return;
            bounds.Remove(item);
            if (large.Remove(item)) return;
            var (min, max) = Cells(b);
            for (int x = min.x; x <= max.x; x++)
                for (int z = min.y; z <= max.y; z++)
                {
                    var key = new Vector2Int(x, z);
                    if (!cells.TryGetValue(key, out var list)) continue;
                    list.Remove(item);
                    if (list.Count == 0) cells.Remove(key);
                }
        }

        public void Clear()
        {
            cells.Clear();
            bounds.Clear();
            large.Clear();
            yMin = float.MaxValue;
            yMax = float.MinValue;
            lo = new Vector2Int(int.MaxValue, int.MaxValue);
            hi = new Vector2Int(int.MinValue, int.MinValue);
        }

        // where a ray (o + d t) is between a and b on one axis: [t0, t1] narrowed; false when never
        static bool Slab(float o, float d, float a, float b, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-9f) return o >= a && o <= b;
            float u = (a - o) / d, v = (b - o) / d;
            if (u > v) (u, v) = (v, u);
            t0 = Mathf.Max(t0, u);
            t1 = Mathf.Min(t1, v);
            return t0 <= t1;
        }

        /// <summary>
        /// M9.4c: the things filed in the cells a ray crosses (x, z), cell by cell from its origin outwards (the large ones
        /// first), each once; the visitor is asked before each cell whether to go on (a thing first met in a cell is nowhere on
        /// the ray before that cell's entry) and may stop at any thing. Makes no garbage.
        /// </summary>
        public void WalkRay<V>(Ray ray, ref V visitor) where V : struct, IRayVisitor<T>
        {
            walked.Clear();
            foreach (var item in large) if (walked.Add(item) && !visitor.Visit(item)) return;
            if (cells.Count == 0) return;
            Vector3 o = ray.origin, d = ray.direction;
            float t0 = 0f, t1 = float.PositiveInfinity;
            if (!Slab(o.x, d.x, lo.x * cell, (hi.x + 1) * cell, ref t0, ref t1) || !Slab(o.z, d.z, lo.y * cell, (hi.y + 1) * cell, ref t0, ref t1)) return;
            var start = o + d * t0;
            int cx = Mathf.Clamp(Mathf.FloorToInt(start.x / cell), lo.x, hi.x), cz = Mathf.Clamp(Mathf.FloorToInt(start.z / cell), lo.y, hi.y);
            int sx = d.x > 1e-9f ? 1 : d.x < -1e-9f ? -1 : 0, sz = d.z > 1e-9f ? 1 : d.z < -1e-9f ? -1 : 0;
            float stepX = sx != 0 ? cell / Mathf.Abs(d.x) : float.PositiveInfinity, stepZ = sz != 0 ? cell / Mathf.Abs(d.z) : float.PositiveInfinity;
            float nextX = sx > 0 ? ((cx + 1) * cell - o.x) / d.x : sx < 0 ? (cx * cell - o.x) / d.x : float.PositiveInfinity;
            float nextZ = sz > 0 ? ((cz + 1) * cell - o.z) / d.z : sz < 0 ? (cz * cell - o.z) / d.z : float.PositiveInfinity;
            float enter = t0;
            while (true)
            {
                if (!visitor.Before(enter)) return;
                if (cells.TryGetValue(new Vector2Int(cx, cz), out var list))
                    foreach (var item in list) if (walked.Add(item) && !visitor.Visit(item)) return;
                if (nextX < nextZ) { enter = nextX; nextX += stepX; cx += sx; }
                else { enter = nextZ; nextZ += stepZ; cz += sz; }
                if (float.IsInfinity(enter) || enter > t1 || cx < lo.x || cx > hi.x || cz < lo.y || cz > hi.y) return;
            }
        }

        public void Rebuild(IEnumerable<KeyValuePair<T, Bounds>> items)
        {
            Clear();
            foreach (var kv in items) Register(kv.Key, kv.Value);
        }

        /// <summary>The things whose bounds meet these bounds, each once.</summary>
        public List<T> QueryBounds(Bounds area)
        {
            var found = new List<T>();
            var seen = new HashSet<T>();
            void Take(T item)
            {
                if (seen.Add(item) && bounds[item].Intersects(area)) found.Add(item);
            }
            foreach (var item in large) Take(item);
            var (min, max) = Cells(area);
            if (TooMany(min, max))
            {
                foreach (var item in bounds.Keys) Take(item);
                return found;
            }
            for (int x = min.x; x <= max.x; x++)
                for (int z = min.y; z <= max.y; z++)
                    if (cells.TryGetValue(new Vector2Int(x, z), out var list))
                        foreach (var item in list) Take(item);
            return found;
        }

        /// <summary>The things whose bounds come within this distance of a point, each once.</summary>
        public List<T> QueryRadius(Vector3 centre, float radius)
        {
            var found = QueryBounds(new Bounds(centre, Vector3.one * radius * 2f));
            float r2 = radius * radius;
            found.RemoveAll(item => bounds[item].SqrDistance(centre) > r2);
            return found;
        }

        /// <summary>The things whose bounds a camera's frustum planes take in (whole cells left out at once), each once.</summary>
        public List<T> QueryFrustum(Plane[] planes)
        {
            var found = new List<T>();
            var seen = new HashSet<T>();
            void Take(T item)
            {
                if (seen.Add(item) && GeometryUtility.TestPlanesAABB(planes, bounds[item])) found.Add(item);
            }
            foreach (var item in large) Take(item);
            foreach (var kv in cells)
            {
                var c = new Bounds();
                c.SetMinMax(new Vector3(kv.Key.x * cell, yMin, kv.Key.y * cell), new Vector3((kv.Key.x + 1) * cell, yMax, (kv.Key.y + 1) * cell));
                if (!GeometryUtility.TestPlanesAABB(planes, c)) continue;
                foreach (var item in kv.Value) Take(item);
            }
            return found;
        }
    }
}
