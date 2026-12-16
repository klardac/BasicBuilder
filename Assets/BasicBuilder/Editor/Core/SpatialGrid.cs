using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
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
