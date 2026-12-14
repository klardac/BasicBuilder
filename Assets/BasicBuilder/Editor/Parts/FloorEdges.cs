using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A floor's edge on a wall's face (an upper floor between the walls under it and over it) takes the walls' materials
    /// instead of its own, so the face runs on: the same material all the way, or the lower half the wall below's and the
    /// upper half the wall above's.
    /// </summary>
    internal static class FloorEdges
    {
        internal struct Edge
        {
            public Vector2 a, b;
            public int low, high;
            /// <summary>On the outer face of a wall standing on the floor (the floor runs under the wall to its outside).</summary>
            public bool outer;
        }

        // while a refresh runs: each wall described once for all the floors that look at it (walls do not move meanwhile)
        static Dictionary<BuilderWall, BuilderSystem.WallInfo> passDescribed;
        // and each level's walls with their plan bounds, found once for all its floors
        static Dictionary<BuildingLevel, List<(BuilderWall wall, Rect rect)>> passWalls;

        /// <summary>Starts a refresh's wall descriptions; false when one is already running (that one ends it).</summary>
        internal static bool BeginPass()
        {
            if (passDescribed != null) return false;
            passDescribed = new Dictionary<BuilderWall, BuilderSystem.WallInfo>();
            passWalls = new Dictionary<BuildingLevel, List<(BuilderWall, Rect)>>();
            return true;
        }

        internal static void EndPass()
        {
            passDescribed = null;
            passWalls = null;
        }

        /// <summary>A level's live walls with their plan bounds (widened by their thickness), kept for the pass.</summary>
        static List<(BuilderWall wall, Rect rect)> WallsOf(BuildingLevel level)
        {
            if (passWalls != null && passWalls.TryGetValue(level, out var kept)) return kept;
            var l = new List<(BuilderWall, Rect)>();
            foreach (var w in level.GetComponentsInChildren<BuilderWall>())
            {
                if (!w.isActiveAndEnabled || w.points.Count < 2) continue;
                var s = w.transform.lossyScale;
                float reach = Mathf.Max(0.01f, w.thickness) * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) + 0.1f;
                l.Add((w, WorldRect(w.transform, PlanOps.ToNodes(w.points, w.closed && w.points.Count >= 3).Select(n => n.p), reach)));
            }
            if (passWalls != null) passWalls[level] = l;
            return l;
        }

        /// <summary>A plan's bounds in world x, z, widened by <paramref name="pad"/>.</summary>
        static Rect WorldRect(Transform t, IEnumerable<Vector2> plan, float pad)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var q in plan)
            {
                var p = t.TransformPoint(new Vector3(q.x, 0f, q.y));
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
            return Rect.MinMaxRect(x0 - pad, z0 - pad, x1 + pad, z1 + pad);
        }

        /// <summary>The material slots of each straight side of the floor's outline (adding the walls' materials to the list).</summary>
        public static Dictionary<int, Edge> Slots(BuilderFloor f, float bottom, List<Material> mats, List<(Object, string)> fields)
        {
            var level = f.GetComponentInParent<BuildingLevel>();
            var building = level != null ? level.Building : null;
            var result = new Dictionary<int, Edge>();
            if (building == null || f.points.Count < 3) return result;
            var levels = building.GetLevels();
            int at = levels.IndexOf(level);
            // only the walls whose plan comes near the floor's (a side on a wall's face lies within the wall's thickness)
            var floorRect = WorldRect(f.transform, f.points.Select(p => p.position), 0.1f);
            List<BuilderWall> Near(BuildingLevel l) => WallsOf(l).Where(e => e.rect.Overlaps(floorRect)).Select(e => e.wall).ToList();
            var above = Near(level);
            var below = at > 0 ? Near(levels[at - 1]) : new List<BuilderWall>();
            int Slot(Material m, Object owner, string field)
            {
                int i = mats.IndexOf(m);
                if (i >= 0) return i;
                mats.Add(m);
                fields.Add((owner, field));
                return mats.Count - 1;
            }
            var described = new Dictionary<BuilderWall, BuilderSystem.WallInfo>();
            // the wall face a point of the outline lies on (its material's slot)
            int? FaceAt(Vector2 p, List<BuilderWall> walls)
            {
                foreach (var w in walls)
                {
                    if (!described.TryGetValue(w, out var info))
                    {
                        if (passDescribed == null || !passDescribed.TryGetValue(w, out info)) info = BuilderSystem.Describe(w);
                        described[w] = info;
                        if (passDescribed != null) passDescribed[w] = info;
                    }
                    if (info.path.PieceCount == 0) continue;
                    Vector3 l = w.transform.InverseTransformPoint(f.transform.TransformPoint(new Vector3(p.x, f.topOffset, p.y)));
                    for (int side = 0; side < 2; side++)
                    {
                        float s = info.path.Project(l, side == 0 ? info.XFront : info.XBack, out float lateral);
                        if (Mathf.Abs(lateral) <= 0.04f && (info.path.closed || s > 0f && s < info.path.Length))
                            return Slot(BuilderSystem.WallMaterials(w)[side], w, side == 0 ? "frontMaterial" : "backMaterial");
                    }
                }
                return null;
            }
            // a side on walls' faces all along (one wall or several): the material at its middle
            int? Face(Vector2 a, Vector2 b, List<BuilderWall> walls)
            {
                int? mid = null;
                foreach (float k in new[] { 0.2f, 0.5f, 0.8f })
                {
                    var at = FaceAt(Vector2.Lerp(a, b, k), walls);
                    if (at == null) return null;
                    if (k == 0.5f) mid = at;
                }
                return mid;
            }
            for (int i = 0; i < f.points.Count; i++)
            {
                Vector2 a = f.points[i].position, b = f.points[(i + 1) % f.points.Count].position;
                if ((b - a).sqrMagnitude < 1e-8f) continue;
                int? low = Face(a, b, below), high = Face(a, b, above);
                if (low == null && high == null) continue;
                // just outside the side: not inside a wall's thickness means the floor runs under the wall to its outside
                Vector2 d = (b - a).normalized, outside = (a + b) * 0.5f + new Vector2(d.y, -d.x) * 0.05f;
                bool inWall = above.Any(w =>
                {
                    var info = described.TryGetValue(w, out var wi) ? wi : described[w] = BuilderSystem.Describe(w);
                    if (info.path.PieceCount == 0) return false;
                    Vector3 l = w.transform.InverseTransformPoint(f.transform.TransformPoint(new Vector3(outside.x, f.topOffset, outside.y)));
                    float s = info.path.Project(l, info.spec.offset, out float lateral);
                    return Mathf.Abs(lateral) < w.thickness * 0.5f && (info.path.closed || s > 0f && s < info.path.Length);
                });
                result[i] = new Edge { a = a, b = b, low = low ?? high.Value, high = high ?? low.Value, outer = high != null && !inWall };
            }
            return result;
        }

        /// <summary>The slots of a stretch of the outline (it may be part of a side): the side it lies on, else the edge's own.</summary>
        public static (int low, int high) At(Dictionary<int, Edge> edges, Vector2 a, Vector2 b)
        {
            Vector2 m = (a + b) * 0.5f;
            foreach (var e in edges.Values)
            {
                Vector2 d = e.b - e.a;
                float t = Vector2.Dot(m - e.a, d) / d.sqrMagnitude;
                if (t > 0f && t < 1f && (e.a + d * t - m).magnitude < 1e-3f) return (e.low, e.high);
            }
            return (2, 2);
        }
    }
}
