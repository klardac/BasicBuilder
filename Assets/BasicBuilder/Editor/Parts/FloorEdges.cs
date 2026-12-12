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

        /// <summary>The material slots of each straight side of the floor's outline (adding the walls' materials to the list).</summary>
        public static Dictionary<int, Edge> Slots(BuilderFloor f, float bottom, List<Material> mats, List<(Object, string)> fields)
        {
            var level = f.GetComponentInParent<BuildingLevel>();
            var building = level != null ? level.Building : null;
            var result = new Dictionary<int, Edge>();
            if (building == null || f.points.Count < 3) return result;
            var levels = building.GetLevels();
            int at = levels.IndexOf(level);
            var above = level.GetComponentsInChildren<BuilderWall>().Where(w => w.isActiveAndEnabled).ToList();
            var below = at > 0 ? levels[at - 1].GetComponentsInChildren<BuilderWall>().Where(w => w.isActiveAndEnabled).ToList() : new List<BuilderWall>();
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
                    if (!described.TryGetValue(w, out var info)) described[w] = info = BuilderSystem.Describe(w);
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
