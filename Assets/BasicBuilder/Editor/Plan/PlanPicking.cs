using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>What a press on a 3.0 building grabs.</summary>
    internal enum DragKind { None, Edge, Corner, Opening, OpeningLeft, OpeningRight, OpeningTop, OpeningBottom }

    /// <summary>A part of a building under the mouse: which wall, which edge or corner (by place), which opening.</summary>
    internal struct PlanTarget
    {
        public DragKind kind;
        public int wall, edge, corner, opening;
        /// <summary>The point hit, in the building's space.</summary>
        public Vector3 local;
        /// <summary>Hit in an opening's hole (no geometry there), not on the wall or the opening's sides.</summary>
        public bool hole;
    }

    /// <summary>
    /// Ray picking on the 3.0 buildings' real geometry: the shared mesh's triangles (bounds only to find candidates), each
    /// triangle naming its wall, then the plan says which edge, corner or opening of that wall the point is on.
    /// </summary>
    internal static class PlanPicking
    {
        /// <summary>The nearest triangle of the building hit by a world ray; <paramref name="t"/> in world units along it.</summary>
        public static bool Raycast(BuildingData d, Ray ray, out float t, out int wall, out Vector3 local)
        {
            t = float.PositiveInfinity; wall = -1; local = default;
            if (!PlanMeshes.TryPicking(d, out var pk)) return false;
            var m = d.transform.worldToLocalMatrix;
            Vector3 o = m.MultiplyPoint3x4(ray.origin), dir = m.MultiplyVector(ray.direction); // not normalised: t stays the world distance
            var v = pk.vertices;
            var tri = pk.triangles;
            for (int i = 0; i < tri.Length; i += 3)
                if (Hit(o, dir, v[tri[i]], v[tri[i + 1]], v[tri[i + 2]], out float h) && h < t) { t = h; wall = pk.wallOf[i / 3]; }
            if (wall < 0) return false;
            local = o + dir * t;
            return true;
        }

        // Möller-Trumbore, both sides
        static bool Hit(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (det > -1e-12f && det < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }

        /// <summary>The nearest 3.0 building part under a world ray, among the buildings shown and pickable in this view.</summary>
        public static bool Pick(Ray ray, Camera camera, out BuildingData building, out PlanTarget target, out float distance)
        {
            building = null; target = default; distance = float.PositiveInfinity;
            var stage = StageUtility.GetCurrentStageHandle();
            var vis = SceneVisibilityManager.instance;
            foreach (var d in PlanMeshes.Buildings)
            {
                if (d == null || !d.isActiveAndEnabled || !d.Usable || !stage.Contains(d.gameObject)) continue;
                if (camera != null && (camera.cullingMask & (1 << d.gameObject.layer)) == 0) continue;
                if (vis.IsHidden(d.gameObject, false) || vis.IsPickingDisabled(d.gameObject, false)) continue;
                if (!d.TryGetComponent(out MeshRenderer r) || !r.enabled || r.forceRenderingOff || !r.bounds.IntersectRay(ray)) continue;
                bool solid = Raycast(d, ray, out float t, out int wall, out var local);
                bool hole = Hole(d, ray, out float th, out int hw, out var hl) && th < t;
                if (hole) { t = th; wall = hw; local = hl; }
                if (!solid && !hole || t >= distance) continue;
                distance = t;
                building = d;
                target = Classify(d.Plan, wall, local);
                target.hole = hole;
            }
            return building != null;
        }

        /// <summary>
        /// The nearest opening hole of the building crossed by a world ray: its rectangle on its edge's line, where the mesh has
        /// no triangle, so a press in a window's hole finds the window and not what is seen through it.
        /// </summary>
        public static bool Hole(BuildingData d, Ray ray, out float t, out int wall, out Vector3 local)
        {
            t = float.PositiveInfinity; wall = -1; local = default;
            var p = d.Plan;
            var m = d.transform.worldToLocalMatrix;
            Vector3 o = m.MultiplyPoint3x4(ray.origin), dir = m.MultiplyVector(ray.direction);
            for (int q = 0; q < p.openings.Count; q++)
            {
                var op = p.openings[q];
                if (!d.TryFind(op.wall, out var part) || part.kind != PartKind.Wall) continue;
                var w = p.walls[part.index];
                int e = BuildingPlanOps.EdgeStart(w, op.edge);
                if (e < 0) continue;
                Vector2 a = w.corners[e].position, u = (w.corners[(e + 1) % w.corners.Count].position - a).normalized;
                var n = new Vector3(u.y, 0f, -u.x);
                float den = Vector3.Dot(dir, n);
                if (den > -1e-9f && den < 1e-9f) continue;
                float h = Vector3.Dot(new Vector3(a.x, 0f, a.y) - o, n) / den;
                if (h <= 0f || h >= t) continue;
                var at = o + dir * h;
                float s = Vector2.Dot(new Vector2(at.x, at.z) - a, u);
                float v0 = WallBottom(p, w) + (op.kind == OpeningKind.Door ? 0f : op.bottom);
                if (s < op.along - op.width * 0.5f || s > op.along + op.width * 0.5f || at.y < v0 || at.y > v0 + op.height) continue;
                t = h; wall = part.index; local = at;
            }
            return wall >= 0;
        }

        /// <summary>Which edge, corner or opening of the wall a point on it (building space) is on.</summary>
        public static PlanTarget Classify(BuildingPlan p, int wallIndex, Vector3 local)
        {
            var w = p.walls[wallIndex];
            var r = new PlanTarget { kind = DragKind.Edge, wall = wallIndex, edge = -1, corner = -1, opening = -1, local = local };
            var at = new Vector2(local.x, local.z);
            float best = float.MaxValue, along = 0f, length = 0f;
            for (int e = 0; e < w.EdgeCount; e++)
            {
                Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
                float len = Vector2.Distance(a, b);
                if (len < 1e-6f) continue;
                Vector2 u = (b - a) / len;
                float s = Mathf.Clamp(Vector2.Dot(at - a, u), 0f, len);
                float dist = Vector2.Distance(a + u * s, at);
                if (dist < best) { best = dist; r.edge = e; along = s; length = len; }
            }
            if (r.edge < 0) return r;

            float bottom = WallBottom(p, w);
            var edgeId = w.corners[r.edge].edge;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.edge != edgeId) continue;
                float s0 = o.along - o.width * 0.5f, s1 = o.along + o.width * 0.5f;
                float v0 = bottom + (o.kind == OpeningKind.Door ? 0f : o.bottom), v1 = v0 + o.height;
                if (along < s0 - 0.05f || along > s1 + 0.05f || local.y < v0 - 0.05f || local.y > v1 + 0.05f) continue;
                float band = Mathf.Min(0.12f, o.width * 0.25f);
                r.opening = q;
                r.kind = along < s0 + band ? DragKind.OpeningLeft : along > s1 - band ? DragKind.OpeningRight
                    : local.y > v1 - band ? DragKind.OpeningTop : local.y < v0 + band && o.kind != OpeningKind.Door ? DragKind.OpeningBottom : DragKind.Opening;
                return r;
            }

            float zone = Mathf.Max(0.25f, w.thickness * 0.75f);
            if (along < zone) { r.kind = DragKind.Corner; r.corner = r.edge; }
            else if (along > length - zone) { r.kind = DragKind.Corner; r.corner = (r.edge + 1) % w.corners.Count; }
            return r;
        }

        public static float WallBottom(BuildingPlan p, PlanWall w)
        {
            for (int i = 0; i < p.levels.Count; i++) if (p.levels[i].id == w.level) return p.levels[i].elevation + w.baseOffset;
            return w.baseOffset;
        }

        /// <summary>The wall's height above its bottom, as the mesh makes it.</summary>
        public static float WallHeight(BuildingPlan p, PlanWall w)
        {
            if (!w.autoHeight) return Mathf.Max(0.05f, w.height);
            for (int i = 0; i < p.levels.Count; i++)
                if (p.levels[i].id == w.level) return Mathf.Max(0.05f, PlanGeometry.ClearHeight(p, p.levels[i]) - w.baseOffset);
            return Mathf.Max(0.05f, w.height);
        }
    }
}
