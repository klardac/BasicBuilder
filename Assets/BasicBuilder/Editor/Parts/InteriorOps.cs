using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Which parts are inside a building, seen from outside never (used by an exterior-only bake and the lowest LOD): a wall
    /// whose both sides are indoors (over its level's floors and under the floors above or its level's roof: a balcony is not
    /// indoors), the windows and doors in it, and stairs, columns, railings and rugs wholly indoors. A part it cannot tell (no
    /// level, no floors) is outside. A <see cref="BuilderBakeScope"/> overrides it.
    /// </summary>
    internal static class InteriorOps
    {
        const float Clear = 0.6f;   // how far past a wall's face a side is looked at (m): beyond a roof's overhang
        const float Margin = 0.3f;  // how far inside the floors a free-standing part must be (m)

        /// <summary>The inside parts among these.</summary>
        public static HashSet<Component> Interior(IEnumerable<Component> parts)
        {
            var indoors = new Dictionary<BuildingLevel, Indoors>();
            Indoors Floors(BuildingLevel l) => Of(l, indoors);
            var all = parts.Where(p => p != null).ToList();
            var walls = new Dictionary<BuilderWall, bool>();
            bool WallInside(BuilderWall w)
            {
                if (w == null) return false;
                if (!walls.TryGetValue(w, out bool inside)) walls[w] = inside = Decide(w, () => WallOverFloors(w, Floors(w.GetComponentInParent<BuildingLevel>())));
                return inside;
            }
            var result = new HashSet<Component>();
            foreach (var p in all)
            {
                bool inside = p switch
                {
                    BuilderWall w => WallInside(w),
                    // a door between two rooms: both sides of it indoors, even when its wall goes on outside
                    BuilderOpeningModel m => Decide(m, () =>
                    {
                        var wall = m.GetComponent<BuilderOpening>()?.Wall;
                        return WallInside(wall) || wall != null && Cross(Plan(m.transform.position), wall.thickness * 0.5f + Clear, Floors(m.GetComponentInParent<BuildingLevel>()));
                    }),
                    BuilderMoulding md => Decide(md, () => WallInside(md.GetComponentInParent<BuilderWall>())),
                    BuilderRailing r => Decide(r, () => AllOver(r.transform, r.points.Select(q => q.position), Floors(r.GetComponentInParent<BuildingLevel>()))),
                    BuilderStairs or BuilderSpiralStairs or BuilderColumn or BuilderRug =>
                        Decide(p, () => AllOver(p.transform, new[] { Vector2.zero }, Floors(p.GetComponentInParent<BuildingLevel>()))),
                    _ => Decide(p, () => false), // floors, roofs and what is on them: always seen
                };
                if (inside) result.Add(p);
            }
            return result;
        }

        /// <summary>The indoors of these objects' levels, worked out now (a bake takes the floors and roofs away before <see cref="StripFaces"/>).</summary>
        public static Dictionary<BuildingLevel, Indoors> Prepare(IEnumerable<GameObject> objects)
        {
            var cache = new Dictionary<BuildingLevel, Indoors>();
            foreach (var go in objects) if (go != null) Of(go.GetComponentInParent<BuildingLevel>(), cache);
            return cache;
        }

        static Indoors Of(BuildingLevel l, Dictionary<BuildingLevel, Indoors> cache)
        {
            if (l == null) return null;
            if (cache.TryGetValue(l, out var room)) return room;
            var levels = l.Building != null ? l.Building.GetLevels() : new List<BuildingLevel>();
            var above = levels.FirstOrDefault(o => o.index == l.index + 1);
            return cache[l] = new Indoors
            {
                floors = Outlines(l),
                over = above != null ? Outlines(above) : new List<List<Vector2>>(),
                roofs = l.GetComponentsInChildren<BuilderRoof>().Select(r => r.GetComponent<Renderer>()).Where(r => r != null)
                    .Select(r => new Rect(r.bounds.min.x, r.bounds.min.z, r.bounds.size.x, r.bounds.size.z)).ToList(),
            };
        }

        /// <summary>A point and four points round it, this far off, are all indoors.</summary>
        static bool Cross(Vector2 c, float reach, Indoors floors)
        {
            if (floors == null || floors.floors.Count == 0) return false;
            return floors.At(c) && floors.At(c + Vector2.right * reach) && floors.At(c + Vector2.left * reach) &&
                   floors.At(c + Vector2.up * reach) && floors.At(c + Vector2.down * reach);
        }

        /// <summary>
        /// Takes the faces between two rooms out of baked walls (in place): a face is inside when the floor round it, a little
        /// past it each way along and across it, is indoors. A room's walls are one loop, so the part of it two rooms share is
        /// only found face by face. The outer walls keep their inner faces (seen through the windows). Returns how many went.
        /// </summary>
        public static int StripFaces(List<GameObject> walls, Dictionary<BuildingLevel, Indoors> cache)
        {
            int removed = 0;
            foreach (var go in walls)
            {
                var mf = go != null ? go.GetComponent<MeshFilter>() : null;
                var mesh = mf != null ? mf.sharedMesh : null;
                var floors = go != null ? Of(go.GetComponentInParent<BuildingLevel>(), cache) : null;
                if (mesh == null || !mesh.isReadable || floors == null || floors.floors.Count == 0) continue;
                var m = go.transform.localToWorldMatrix;
                var v = mesh.vertices;
                bool changed = false;
                var subs = new List<int[]>();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var idx = mesh.GetTriangles(s);
                    var keep = new List<int>(idx.Length);
                    for (int i = 0; i + 2 < idx.Length; i += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[idx[i]]), b = m.MultiplyPoint3x4(v[idx[i + 1]]), c = m.MultiplyPoint3x4(v[idx[i + 2]]);
                        var n = Vector3.Cross(b - a, c - a);
                        var across = new Vector2(n.x, n.z);
                        var along = across.sqrMagnitude > 1e-8f ? new Vector2(-across.y, across.x).normalized : Vector2.right;
                        across = across.sqrMagnitude > 1e-8f ? across.normalized : Vector2.up;
                        var mid = Plan((a + b + c) / 3f);
                        if (floors.At(mid + across * Clear) && floors.At(mid - across * Clear) && floors.At(mid + along * Clear) && floors.At(mid - along * Clear))
                        { changed = true; removed++; continue; }
                        keep.Add(idx[i]); keep.Add(idx[i + 1]); keep.Add(idx[i + 2]);
                    }
                    subs.Add(keep.ToArray());
                }
                if (!changed) continue;
                for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
                mesh.RecalculateBounds();
            }
            return removed;
        }

        /// <summary>The override above the part, else the worked-out answer.</summary>
        static bool Decide(Component part, System.Func<bool> auto)
        {
            var o = part.GetComponentInParent<BuilderBakeScope>(true);
            if (o != null && o.scope != BakeScope.Auto) return o.scope == BakeScope.Interior;
            return auto();
        }

        static Vector2 Plan(Vector3 p) => new Vector2(p.x, p.z);

        /// <summary>A level's floors, and what covers it: the floors of the level above and its own roofs.</summary>
        internal sealed class Indoors
        {
            public List<List<Vector2>> floors, over;
            public List<Rect> roofs;

            public bool At(Vector2 p) => OverAny(p, floors) && (OverAny(p, over) || roofs.Exists(r => r.Contains(p)));
        }

        static List<List<Vector2>> Outlines(BuildingLevel l) =>
            l.GetComponentsInChildren<BuilderFloor>().Where(f => f.points.Count >= 3)
                .Select(f => f.points.Select(p => Plan(f.transform.TransformPoint(new Vector3(p.position.x, 0f, p.position.y)))).ToList())
                .ToList();

        /// <summary>Both sides of the wall, a little past its faces at a quarter, half and three quarters of each piece, are over floors.</summary>
        static bool WallOverFloors(BuilderWall w, Indoors floors)
        {
            if (floors == null || floors.floors.Count == 0 || w.points.Count < 2) return false;
            var t = w.transform;
            float reach = w.thickness * 0.5f + Clear;
            int n = w.closed && w.points.Count >= 3 ? w.points.Count : w.points.Count - 1;
            for (int i = 0; i < n; i++)
            {
                var a = Plan(t.TransformPoint(new Vector3(w.points[i].position.x, 0f, w.points[i].position.y)));
                var b = Plan(t.TransformPoint(new Vector3(w.points[(i + 1) % w.points.Count].position.x, 0f, w.points[(i + 1) % w.points.Count].position.y)));
                var d = b - a;
                if (d.sqrMagnitude < 1e-6f) continue;
                var side = new Vector2(d.y, -d.x).normalized * reach;
                foreach (float k in new[] { 0.25f, 0.5f, 0.75f })
                {
                    var m = Vector2.Lerp(a, b, k);
                    if (!floors.At(m + side) || !floors.At(m - side)) return false;
                }
            }
            return true;
        }

        /// <summary>Every point (in the part's plan), and a margin round it, is over floors.</summary>
        static bool AllOver(Transform t, IEnumerable<Vector2> local, Indoors floors)
        {
            if (floors == null || floors.floors.Count == 0) return false;
            foreach (var q in local)
            {
                var c = Plan(t.TransformPoint(new Vector3(q.x, 0f, q.y)));
                foreach (var o in new[] { Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                    if (!floors.At(c + o * Margin)) return false;
            }
            return true;
        }

        static bool OverAny(Vector2 p, List<List<Vector2>> floors)
        {
            foreach (var poly in floors) if (Inside(p, poly)) return true;
            return false;
        }

        static bool Inside(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }
    }
}
