using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>What a press on a 3.0 building grabs.</summary>
    internal enum DragKind { None, Edge, Corner, Opening, OpeningLeft, OpeningRight, OpeningTop, OpeningBottom, Floor, FloorEdge, FloorCorner, Hole, Roof, HoleEdge, RoofEdge, RoofCorner, Part }

    /// <summary>
    /// A part of a building under the mouse: which wall, which edge or corner (by place), which opening; or which floor
    /// (<see cref="wall"/> -1), which of its outline's edges or corners, which hole.
    /// </summary>
    internal struct PlanTarget
    {
        public DragKind kind;
        public int wall, edge, corner, opening;
        public int floor, floorHole, roof;
        /// <summary>A part that moves whole in plan (<see cref="DragKind.Part"/>): a roof window, chimney, solar panels, stairs or a railing.</summary>
        public PartId part;
        public bool IsFloor => kind >= DragKind.Floor && kind <= DragKind.Hole || kind == DragKind.HoleEdge;
        public bool IsRoof => kind == DragKind.Roof || kind == DragKind.RoofEdge || kind == DragKind.RoofCorner;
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
        /// <summary>
        /// The nearest triangle of the building hit by a world ray: the part it belongs to (Wall or Floor, and its place in its
        /// list); <paramref name="t"/> in world units along the ray.
        /// </summary>
        public static bool Raycast(BuildingData d, Ray ray, out float t, out PartKind kind, out int index, out Vector3 local) =>
            Raycast(d, ray, out t, out kind, out index, out local, out _);

        /// <summary>As above, and the part's material slot the triangle is in (<paramref name="slot"/>).</summary>
        public static bool Raycast(BuildingData d, Ray ray, out float t, out PartKind kind, out int index, out Vector3 local, out int slot)
        {
            t = float.PositiveInfinity; kind = PartKind.None; index = -1; local = default; slot = -1;
            bool main = PlanMeshes.TryPicking(d, out var pk);
            if (!main && PlanMeshes.CellsOf(d).Count == 0) return false;
            var m = d.transform.worldToLocalMatrix;
            Vector3 o = m.MultiplyPoint3x4(ray.origin), dir = m.MultiplyVector(ray.direction); // not normalised: t stays the world distance
            int piece = -1;
            if (main)
            {
                var v = pk.vertices;
                var tri = pk.triangles;
                var boxes = pk.chunks ??= Chunks(pk);
                var inv = new Vector3(1f / dir.x, 1f / dir.y, 1f / dir.z);
                for (int c = 0; c < boxes.Length; c++)
                {
                    // M9.4c: a run of triangles whose box the ray misses (or meets only past the nearest hit) is passed over
                    if (!Meets(boxes[c], o, inv, t)) continue;
                    int end = Mathf.Min(tri.Length, (c + 1) * Chunk * 3);
                    for (int i = c * Chunk * 3; i < end; i += 3)
                        if (Hit(o, dir, v[tri[i]], v[tri[i + 1]], v[tri[i + 2]], out float h) && h < t) { t = h; piece = pk.partOf[i / 3]; slot = pk.slotIn != null ? pk.slotIn[i / 3] : -1; }
                }
            }
            // M7.3a: a big array's copies, in their cells
            if (PlanMeshes.RaycastCells(d, o, dir, ref t, out var ck, out int ci, out int cs)) { kind = ck; index = ci; slot = cs; local = o + dir * t; return true; }
            if (piece < 0) return false;
            kind = pk.kindOf[piece];
            index = pk.indexOf[piece];
            local = o + dir * t;
            return true;
        }

        /// <summary>M9.4c: triangles in a run with one box (picking tests the box first).</summary>
        internal const int Chunk = 32;

        static Bounds[] Chunks(PlanMeshes.Picking pk)
        {
            var v = pk.vertices;
            var tri = pk.triangles;
            var boxes = new Bounds[(tri.Length / 3 + Chunk - 1) / Chunk];
            for (int c = 0; c < boxes.Length; c++)
            {
                int start = c * Chunk * 3, end = Mathf.Min(tri.Length, start + Chunk * 3);
                Vector3 lo = v[tri[start]], hi = lo;
                for (int i = start; i < end; i++) { lo = Vector3.Min(lo, v[tri[i]]); hi = Vector3.Max(hi, v[tri[i]]); }
                var b = new Bounds();
                b.SetMinMax(lo - Vector3.one * 1e-4f, hi + Vector3.one * 1e-4f); // a ray along a face still meets its box
                boxes[c] = b;
            }
            return boxes;
        }

        // the ray (o + d s, inv = 1 / d) meets the box at some s in [0, max]
        static bool Meets(Bounds b, Vector3 o, Vector3 inv, float max)
        {
            Vector3 lo = b.min, hi = b.max;
            float t0 = 0f, t1 = max;
            for (int k = 0; k < 3; k++)
            {
                float u = (lo[k] - o[k]) * inv[k], w = (hi[k] - o[k]) * inv[k];
                if (float.IsNaN(u) || float.IsNaN(w)) { if (o[k] < lo[k] || o[k] > hi[k]) return false; continue; } // parallel, on the box's side: 0 * inf
                if (u > w) (u, w) = (w, u);
                t0 = Mathf.Max(t0, u);
                t1 = Mathf.Min(t1, w);
                if (t0 > t1) return false;
            }
            return true;
        }

        // Möller-Trumbore, both sides; a ray down a triangle's edge counts for it (else it can slip between two)
        internal static bool Hit(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (det > -1e-12f && det < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, p) * inv;
            const float eps = 1e-5f;
            if (u < -eps || u > 1f + eps) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < -eps || u + v > 1f + eps) return false;
            t = Vector3.Dot(e2, q) * inv;
            return t > 0f;
        }

        /// <summary>The nearest 3.0 building part under a world ray, among the buildings shown and pickable in this view.</summary>
        public static bool Pick(Ray ray, Camera camera, out BuildingData building, out PlanTarget target, out float distance)
        {
            // M9.4c: only the buildings filed in the cells the ray crosses, nearest cells first, until a hit is nearer than the next cell
            var walk = new PickWalk { ray = ray, camera = camera, stage = StageUtility.GetCurrentStageHandle(), vis = SceneVisibilityManager.instance, distance = float.PositiveInfinity };
            PlanPickIndex.Walk(ray, ref walk);
            building = walk.building; target = walk.target; distance = walk.distance;
            return building != null;
        }

        struct PickWalk : IRayVisitor<BuildingData>
        {
            public Ray ray;
            public Camera camera;
            public StageHandle stage;
            public SceneVisibilityManager vis;
            public BuildingData building;
            public PlanTarget target;
            public float distance;
            public bool Before(float enter) => distance > enter;
            public bool Visit(BuildingData d) { Consider(d, ray, camera, stage, vis, ref building, ref target, ref distance); return true; }
        }

        // one building under the ray: nearer than the hit so far, it is the hit (its part as a target)
        static void Consider(BuildingData d, Ray ray, Camera camera, StageHandle stage, SceneVisibilityManager vis, ref BuildingData building, ref PlanTarget target, ref float distance)
        {
            {
                // the ray against its box first: in a town of thousands, most are passed over here (A6)
                if (d == null || !d.TryGetComponent(out MeshRenderer r) || !r.bounds.IntersectRay(ray) && !PlanMeshes.CellsMeet(d, ray)) return;
                if (!d.isActiveAndEnabled || !d.Usable || !r.enabled || r.forceRenderingOff || !stage.Contains(d.gameObject)) return;
                if (camera != null && (camera.cullingMask & (1 << d.gameObject.layer)) == 0) return;
                if (vis.IsHidden(d.gameObject, false) || vis.IsPickingDisabled(d.gameObject, false)) return;
                bool solid = Raycast(d, ray, out float t, out var kind, out int index, out var local);
                bool hole = Hole(d, ray, out float th, out int hw, out var hl) && th < t;
                if (hole) { t = th; kind = PartKind.Wall; index = hw; local = hl; }
                if (FloorHole(d, ray, out float tf, out int hf, out var lf) && tf < t) { t = tf; kind = PartKind.Floor; index = hf; local = lf; solid = true; }
                // M9.7: the furniture shown, by its boxes, in front of the building's own parts
                bool furniture = Furniture(d, ray, camera, out float tu, out var fid, out var fl) && (!solid && !hole || tu < t);
                if (furniture) { t = tu; solid = true; }
                if (!solid && !hole || t >= distance) return;
                distance = t;
                building = d;
                if (furniture) { target = new PlanTarget { kind = DragKind.Part, part = fid, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = fl }; return; }
                // M7.2: an array's copy is picked whole (its array is selected)
                if (PlanArrays.SourceIndex(d, kind, index) != index)
                {
                    var rp = PlanArrays.Resolved(d);
                    var cid = kind switch
                    {
                        PartKind.Wall => rp.walls[index].id, PartKind.Opening => rp.openings[index].id, PartKind.Stairs => rp.stairs[index].id,
                        PartKind.Railing => rp.railings[index].id, PartKind.Column => rp.columns[index].id, _ => PartId.None,
                    };
                    target = new PlanTarget { kind = DragKind.Part, part = cid, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = local };
                    return;
                }
                if (kind == PartKind.Opening)
                {
                    // a generated window or door: its opening, on its wall
                    var o = d.Plan.openings[index];
                    int wi = -1;
                    for (int k = 0; k < d.Plan.walls.Count && wi < 0; k++) if (d.Plan.walls[k].id == o.wall) wi = k; // M9.4c: no closure made a pick
                    if (wi < 0) return;
                    target = Classify(d.Plan, wi, local);
                    if (target.opening != index) { target.opening = index; target.kind = DragKind.Opening; }
                    target.hole = false;
                    return;
                }
                if (kind == PartKind.Moulding)
                {
                    // M7.5: on a copied wall, the wall (its array is selected)
                    var rp = PlanArrays.Resolved(d);
                    target = new PlanTarget { kind = DragKind.Part, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = local };
                    if (PlanGeometry.MouldingAt(rp, index, out int mw, out int mk))
                        target.part = PlanArrays.CopyOf(d, rp.walls[mw].id, out _) ? rp.walls[mw].id : rp.walls[mw].mouldings[mk].id;
                    target.hole = hole;
                    return;
                }
                target = kind == PartKind.RoofPart || kind == PartKind.Stairs || kind == PartKind.Railing || kind == PartKind.Column || kind == PartKind.Rug ? Whole(d.Plan, kind, index, local)
                    : kind == PartKind.Floor ? ClassifyFloor(d.Plan, index, local)
                    : kind == PartKind.Roof ? ClassifyRoof(d.Plan, index, local)
                    : Classify(d.Plan, index, local);
                target.hole = hole;
            }
        }

        // the nearest shown piece of furniture under the ray (its box in its own space), with the point hit in the building's space
        static bool Furniture(BuildingData d, Ray ray, Camera camera, out float t, out PartId id, out Vector3 local)
        {
            t = float.PositiveInfinity; id = PartId.None; local = default;
            if (d.Plan?.furniture == null || d.Plan.furniture.Count == 0) return false;
            var cam = camera != null ? camera : SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            if (cam == null || !PlanFurnitureDraw.Shows(d, cam)) return false;
            var toLocal = d.transform.worldToLocalMatrix;
            bool iso = PlanMeshes.Isolating(d, out var only); // M10.5a
            foreach (var it in PlanFurnitureDraw.Items(d))
            {
                if (iso && it.f != null && it.f.level != only) continue;
                var inv = it.local.inverse * toLocal;
                var r = new Ray(inv.MultiplyPoint3x4(ray.origin), inv.MultiplyVector(ray.direction));
                float scale = r.direction.magnitude;
                if (scale < 1e-9f) continue;
                r.direction /= scale;
                if (!it.bounds.IntersectRay(r, out float enter)) continue;
                float world = enter / scale;
                if (world >= t) continue;
                t = world; id = it.id;
                local = toLocal.MultiplyPoint3x4(ray.GetPoint(world));
            }
            return !id.IsNone;
        }

        // a part that is selected and moved whole: its id (a roof part's index counts the parts over all roofs, in order)
        static PlanTarget Whole(BuildingPlan p, PartKind kind, int index, Vector3 local)
        {
            var t = new PlanTarget { kind = DragKind.Part, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = local };
            if (kind == PartKind.Stairs) t.part = p.stairs[index].id;
            else if (kind == PartKind.Railing) t.part = p.railings[index].id;
            else if (kind == PartKind.Column) t.part = p.columns[index].id;
            else if (kind == PartKind.Rug) { if (PlanGeometry.RugAt(p, index, out int rf, out int rk)) t.part = p.floors[rf].rugs[rk].id; }
            else
                for (int r = 0; r < p.roofs.Count; r++)
                {
                    if (index < p.roofs[r].parts.Count) { t.part = p.roofs[r].parts[index].id; t.roof = r; break; }
                    index -= p.roofs[r].parts.Count;
                }
            return t;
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

        /// <summary>
        /// The nearest floor hole crossed by a world ray at its floor's top, where the mesh has no triangle: a press in a hole
        /// finds the hole, not what is seen through it.
        /// </summary>
        public static bool FloorHole(BuildingData d, Ray ray, out float t, out int floor, out Vector3 local)
        {
            t = float.PositiveInfinity; floor = -1; local = default;
            var p = d.Plan;
            var m = d.transform.worldToLocalMatrix;
            Vector3 o = m.MultiplyPoint3x4(ray.origin), dir = m.MultiplyVector(ray.direction);
            if (dir.y > -1e-9f && dir.y < 1e-9f) return false;
            for (int f = 0; f < p.floors.Count; f++)
            {
                var fl = p.floors[f];
                if (fl.holes.Count == 0) continue;
                float h = (PlanGeometry.Floor(p, f).top - o.y) / dir.y;
                if (h <= 0f || h >= t) continue;
                var at = o + dir * h;
                var flat = new Vector2(at.x, at.z);
                foreach (var hole in fl.holes)
                    if (Inside(hole.corners, flat)) { t = h; floor = f; local = at; break; }
            }
            return floor >= 0;
        }

        /// <summary>Which edge, corner or opening of the wall a point on it (building space) is on.</summary>
        public static PlanTarget Classify(BuildingPlan p, int wallIndex, Vector3 local)
        {
            var w = p.walls[wallIndex];
            var r = new PlanTarget { kind = DragKind.Edge, wall = wallIndex, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = local };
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
            // M10.9: a corner in the middle of a straight run (where an inside wall joins a house's outer wall) is the wall's,
            // not a corner to pick: a click there selected a thin corner line, not the wall
            if (along < zone && Bends(w, r.edge)) { r.kind = DragKind.Corner; r.corner = r.edge; }
            else if (along > length - zone && Bends(w, (r.edge + 1) % w.corners.Count)) { r.kind = DragKind.Corner; r.corner = (r.edge + 1) % w.corners.Count; }
            return r;
        }

        // whether the wall turns at a corner (an open wall's ends always count)
        static bool Bends(PlanWall w, int c)
        {
            int n = w.corners.Count;
            if (!w.closed && (c == 0 || c == n - 1)) return true;
            Vector2 a = w.corners[(c + n - 1) % n].position, b = w.corners[c].position, d = w.corners[(c + 1) % n].position;
            Vector2 u = b - a, v = d - b;
            if (u.sqrMagnitude < 1e-8f || v.sqrMagnitude < 1e-8f) return true;
            return Mathf.Abs(u.x * v.y - u.y * v.x) > 1e-3f * u.magnitude * v.magnitude || Vector2.Dot(u, v) < 0f;
        }

        /// <summary>
        /// Where on a floor a point (building space) is: near a hole's side, the hole; on an independent floor, near its outline
        /// a corner or an edge; else the floor itself (a floor that follows a wall moves with the wall, not by itself).
        /// </summary>
        public static PlanTarget ClassifyFloor(BuildingPlan p, int floorIndex, Vector3 local)
        {
            var f = p.floors[floorIndex];
            var r = new PlanTarget { kind = DragKind.Floor, wall = -1, edge = -1, corner = -1, opening = -1, floor = floorIndex, floorHole = -1, local = local };
            var at = new Vector2(local.x, local.z);
            const float band = 0.3f, holeEdge = 0.12f;
            for (int h = 0; h < f.holes.Count; h++)
            {
                float near = Nearest(f.holes[h].corners, at, out int he, out _, out _);
                if (near < holeEdge) { r.kind = DragKind.HoleEdge; r.floorHole = h; r.edge = he; return r; } // its rim: resize
                if (near < band || Inside(f.holes[h].corners, at)) { r.kind = DragKind.Hole; r.floorHole = h; return r; }
            }
            if (f.source != OutlineSource.Independent) return r;
            float dist = Nearest(f.corners, at, out int e, out float along, out float length);
            if (e < 0 || dist > band) return r;
            r.edge = e;
            r.kind = DragKind.FloorEdge;
            if (along < band) { r.kind = DragKind.FloorCorner; r.corner = e; }
            else if (along > length - band) { r.kind = DragKind.FloorCorner; r.corner = (e + 1) % f.corners.Count; }
            return r;
        }

        /// <summary>Which part of a roof a point on it is on: an independent roof's edge or corner near its outline (out to its eaves), else the roof.</summary>
        public static PlanTarget ClassifyRoof(BuildingPlan p, int roofIndex, Vector3 local)
        {
            var roof = p.roofs[roofIndex];
            var r = new PlanTarget { kind = DragKind.Roof, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = roofIndex, local = local };
            if (roof.source != OutlineSource.Independent) return r;
            float band = Mathf.Max(0f, roof.overhang) + 0.3f;
            float dist = Nearest(roof.corners, new Vector2(local.x, local.z), out int e, out float along, out float length);
            if (e < 0 || dist > band) return r;
            r.edge = e;
            r.kind = DragKind.RoofEdge;
            if (along < band) { r.kind = DragKind.RoofCorner; r.corner = e; }
            else if (along > length - band) { r.kind = DragKind.RoofCorner; r.corner = (e + 1) % roof.corners.Count; }
            return r;
        }

        // the nearest edge of a closed loop of corners to a plan point: its distance, the edge (its start corner), how far along it
        static float Nearest(System.Collections.Generic.List<PlanCorner> cs, Vector2 at, out int edge, out float along, out float length)
        {
            float best = float.MaxValue; edge = -1; along = 0f; length = 0f;
            for (int e = 0; e < cs.Count; e++)
            {
                Vector2 a = cs[e].position, b = cs[(e + 1) % cs.Count].position;
                float len = Vector2.Distance(a, b);
                if (len < 1e-6f) continue;
                Vector2 u = (b - a) / len;
                float s = Mathf.Clamp(Vector2.Dot(at - a, u), 0f, len);
                float d = Vector2.Distance(a + u * s, at);
                if (d < best) { best = d; edge = e; along = s; length = len; }
            }
            return best;
        }

        static bool Inside(System.Collections.Generic.List<PlanCorner> cs, Vector2 at)
        {
            bool inside = false;
            for (int i = 0, j = cs.Count - 1; i < cs.Count; j = i++)
            {
                Vector2 a = cs[i].position, b = cs[j].position;
                if ((a.y > at.y) != (b.y > at.y) && at.x < (b.x - a.x) * (at.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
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
