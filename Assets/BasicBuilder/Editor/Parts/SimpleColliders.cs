using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Simple colliders (boxes, a capsule) for walls, floors, columns and railings. They live on a child named
    /// <see cref="Name"/>, so they are rebuilt with the part, removed when another collider is chosen, and kept by a bake.
    /// </summary>
    internal static class SimpleColliders
    {
        public const string Name = "Colliders (Basic Builder)";

        /// <summary>The part's collider choice; an older part (saved before the choice existed) gets the one its old
        /// settings gave: its Collider switch and the project's old Colliders setting.</summary>
        public static PartCollider Resolve(ref PartCollider choice, bool oldSwitch, bool wall)
        {
            if ((int)choice < 0 || (int)choice > 2)
            {
                var old = BuilderSettings.instance.colliders;
                choice = !oldSwitch || old == ColliderMode.None ? PartCollider.None
                    : old == ColliderMode.Boxes && wall ? PartCollider.Simple : PartCollider.Mesh;
            }
            return choice;
        }

        // the boxes of a holder being built again that may be taken again (see Holder); those left go with Done
        static readonly Dictionary<Transform, Queue<GameObject>> spare = new Dictionary<Transform, Queue<GameObject>>();

        /// <summary>The boxes of a holder built again that were not taken again: gone.</summary>
        public static void Done(Transform holder)
        {
            if (holder == null || !spare.TryGetValue(holder, out var left)) return;
            spare.Remove(holder);
            foreach (var go in left) if (go != null) Object.DestroyImmediate(go);
        }

        /// <summary>The part's boxes built (see <see cref="Done(Transform)"/>).</summary>
        public static void Done(Component part)
        {
            if (part != null) Done(part.transform.Find(Name));
        }

        // within a refresh pass: how many mesh colliders use each convex piece mesh, counted once for the pass (a piece is
        // deleted with its collider only when no other uses it: a copy of the part may)
        static Dictionary<Mesh, int> users;
        static bool inPass;

        public static bool BeginPass()
        {
            if (inPass) return false;
            inPass = true;
            users = null;
            return true;
        }

        public static void EndPass()
        {
            inPass = false;
            users = null;
            foreach (var h in spare.Keys.ToList()) Done(h);
        }

        static Dictionary<Mesh, int> Users()
        {
            if (users != null && inPass) return users;
            var u = new Dictionary<Mesh, int>();
            foreach (var mc in Resources.FindObjectsOfTypeAll<MeshCollider>())
                if (mc != null && mc.sharedMesh != null) u[mc.sharedMesh] = u.TryGetValue(mc.sharedMesh, out int n) ? n + 1 : 1;
            if (inPass) users = u;
            return u;
        }

        /// <summary>
        /// Whether a holder is as the builder makes them: nothing on it but its transform, and under it only boxes, merged
        /// boxes, convex pieces and capsules with nothing but their colliders. One with anything else is left alone.
        /// </summary>
        static bool Generated(Transform holder)
        {
            if (holder.GetComponents<Component>().Length != 1) return false;
            foreach (Transform c in holder)
            {
                if (c.childCount > 0 || !(c.name == "Box" || c.name == "Boxes" || c.name == "Piece" || c.name == "Capsule")) return false;
                foreach (var k in c.GetComponents<Component>())
                    if (!(k is Transform || k is BoxCollider || k is MeshCollider || k is CapsuleCollider)) return false;
            }
            return true;
        }

        /// <summary>A part moved to another layer: its colliders follow (without a rebuild).</summary>
        public static void FollowLayer(Component part)
        {
            var holder = part.transform.Find(Name);
            if (holder == null || holder.gameObject.layer == part.gameObject.layer) return;
            foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = part.gameObject.layer;
        }

        /// <summary>The empty holder of the part's simple colliders, or null (and the holder removed) when off.</summary>
        public static Transform Holder(Component part, bool on)
        {
            using var timing = new BuilderSystem.Timed("collider holder");
            var holder = part.transform.Find(Name);
            // more than one: left by 2.40.0 and older (a room took an array's copies apart onto the original); only
            // the builder's own holders, by their name, go, never colliders of the user's
            if (holder != null)
                for (int i = part.transform.childCount - 1; i >= 0; i--)
                {
                    var extra = part.transform.GetChild(i);
                    if (extra != holder && extra.name == Name && Generated(extra)) Object.DestroyImmediate(extra.gameObject);
                }
            if (holder != null) Done(holder);
            // the convex pieces' meshes are ours: they go with their colliders, unless a copy of the part still uses them
            if (holder != null)
            {
                var pieces = holder.GetComponentsInChildren<MeshCollider>(true);
                if (pieces.Length > 0)
                {
                    var users = Users();
                    foreach (var mc in pieces)
                    {
                        var mesh = mc.sharedMesh;
                        if (mesh == null || mesh.name != "Builder Collider" || EditorUtility.IsPersistent(mesh)) continue;
                        if (users.TryGetValue(mesh, out int n) && n > 1) { users[mesh] = n - 1; continue; }
                        users.Remove(mesh);
                        Object.DestroyImmediate(mesh);
                    }
                }
            }
            if (!on)
            {
                if (holder != null) { spare.Remove(holder); Object.DestroyImmediate(holder.gameObject); }
                return null;
            }
            if (holder == null)
            {
                holder = new GameObject(Name).transform;
                holder.SetParent(part.transform, false);
            }
            // the colliders are on the part's layer (its physics and queries go by it)
            holder.gameObject.layer = part.gameObject.layer;
            // its plain boxes are taken again by the boxes made next (making and deleting objects was most of the time); the
            // rest, and those not taken again, go
            Queue<GameObject> reuse = null;
            for (int i = 0; i < holder.childCount; i++)
            {
                var c = holder.GetChild(i).gameObject;
                if (c.name == "Box" && c.GetComponents<Component>().Length == 2 && c.TryGetComponent<BoxCollider>(out _))
                    (reuse ??= new Queue<GameObject>()).Enqueue(c);
            }
            for (int i = holder.childCount - 1; i >= 0; i--)
            {
                var c = holder.GetChild(i).gameObject;
                if (reuse == null || !reuse.Contains(c)) Object.DestroyImmediate(c);
            }
            if (reuse != null) spare[holder] = reuse;
            return holder;
        }

        /// <summary>A box of <paramref name="size"/> centred at <paramref name="centre"/> (in the part's space).</summary>
        /// <summary>
        /// The part's box colliders tidied as Settings > Box Colliders asks: Deduplicate leaves out a box exactly like
        /// another; Optimized also merges boxes of one direction that have the same section and meet or overlap along the
        /// third axis (their union is exactly a box: no new volume), and puts a direction's boxes on one object. Only the
        /// boxes built here are touched (each alone on its own object); trigger colliders never.
        /// </summary>
        public static void Tidy(Component part)
        {
            Done(part);
            var mode = BuilderSettings.instance.colliderMerge;
            if (mode == ColliderMerge.Standard || part == null) return;
            var holder = part.transform.Find(Name);
            if (holder == null) return;
            const float eps = 1e-4f;
            // (direction, layer, physics material) -> boxes in that direction's frame (min, max)
            var groups = new List<(Quaternion rot, int layer, PhysicsMaterial mat, List<(Vector3 min, Vector3 max)> boxes)>();
            var gone = new List<GameObject>();
            foreach (Transform t in holder)
            {
                var go = t.gameObject;
                if (go.name != "Box") continue;
                var comps = go.GetComponents<Component>();
                if (comps.Length != 2 || !(comps[1] is BoxCollider bc) || bc.isTrigger || t.localScale != Vector3.one) continue;
                var r = t.localRotation;
                int gi = groups.FindIndex(g => Quaternion.Angle(g.rot, r) < 0.01f && g.layer == go.layer && g.mat == bc.sharedMaterial);
                if (gi < 0) { groups.Add((r, go.layer, bc.sharedMaterial, new List<(Vector3, Vector3)>())); gi = groups.Count - 1; }
                // the box in its direction's frame
                var c = Quaternion.Inverse(groups[gi].rot) * t.localPosition + bc.center;
                var half = bc.size * 0.5f;
                var box = (c - half, c + half);
                bool same = groups[gi].boxes.Exists(b => (b.min - box.Item1).sqrMagnitude < eps * eps && (b.max - box.Item2).sqrMagnitude < eps * eps);
                if (!same) groups[gi].boxes.Add(box);
                gone.Add(go);
            }
            if (mode == ColliderMerge.Deduplicate)
            {
                // only the copies go; every other box stays on its own object as built
                var keep = new HashSet<GameObject>();
                foreach (var go in gone)
                {
                    var t = go.transform;
                    var bc = go.GetComponent<BoxCollider>();
                    var c = t.localPosition; var s = bc.size;
                    bool dup = keep.Any(k => (k.transform.localPosition - c).sqrMagnitude < eps * eps && Quaternion.Angle(k.transform.localRotation, t.localRotation) < 0.01f
                        && (k.GetComponent<BoxCollider>().size - s).sqrMagnitude < eps * eps && (k.GetComponent<BoxCollider>().center - bc.center).sqrMagnitude < eps * eps
                        && k.layer == go.layer && k.GetComponent<BoxCollider>().sharedMaterial == bc.sharedMaterial);
                    if (dup) Object.DestroyImmediate(go);
                    else keep.Add(go);
                }
                return;
            }
            foreach (var go in gone) Object.DestroyImmediate(go);
            foreach (var g in groups)
            {
                var boxes = Merge(g.boxes, eps);
                var go = new GameObject("Boxes") { layer = g.layer };
                go.transform.SetParent(holder, false);
                go.transform.localRotation = g.rot;
                foreach (var (min, max) in boxes)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = (min + max) * 0.5f;
                    bc.size = max - min;
                    bc.sharedMaterial = g.mat;
                }
            }
        }

        /// <summary>Boxes (min, max) merged while two have the same extent on two axes and meet or overlap on the third.</summary>
        internal static List<(Vector3 min, Vector3 max)> Merge(List<(Vector3 min, Vector3 max)> boxes, float eps)
        {
            var l = new List<(Vector3 min, Vector3 max)>(boxes);
            bool any = true;
            while (any)
            {
                any = false;
                for (int i = 0; i < l.Count && !any; i++)
                    for (int j = i + 1; j < l.Count && !any; j++)
                        for (int axis = 0; axis < 3 && !any; axis++)
                        {
                            var (a, b) = (l[i], l[j]);
                            bool sameSection = true;
                            for (int k = 0; k < 3; k++)
                                if (k != axis && (Mathf.Abs(a.min[k] - b.min[k]) > eps || Mathf.Abs(a.max[k] - b.max[k]) > eps)) sameSection = false;
                            if (!sameSection || a.max[axis] < b.min[axis] - eps || b.max[axis] < a.min[axis] - eps) continue;
                            l[i] = (Vector3.Min(a.min, b.min), Vector3.Max(a.max, b.max));
                            l.RemoveAt(j);
                            any = true;
                        }
            }
            return l;
        }

        public static BoxCollider Box(Transform holder, Vector3 centre, Quaternion rotation, Vector3 size)
        {
            BoxCollider b;
            GameObject go = null;
            if (spare.TryGetValue(holder, out var reuse))
                while (reuse.Count > 0 && go == null) go = reuse.Dequeue();
            if (go != null)
            {
                go.layer = holder.gameObject.layer;
                go.transform.SetAsLastSibling();
                go.transform.localScale = Vector3.one;
                b = go.GetComponent<BoxCollider>();
                b.center = Vector3.zero;
                b.isTrigger = false;
                b.sharedMaterial = null;
                b.enabled = true;
            }
            else
            {
                go = new GameObject("Box") { layer = holder.gameObject.layer };
                go.transform.SetParent(holder, false);
                b = go.AddComponent<BoxCollider>();
            }
            go.transform.localPosition = centre;
            go.transform.localRotation = rotation;
            b.size = size;
            return b;
        }

        // ------------------------------------------------------------------ rectangles

        /// <summary>
        /// Covers the solid cells of a grid (cuts along x and y, solid[i, j] for the cell between x[i]..x[i+1] and
        /// y[j]..y[j+1]) with few rectangles: rows of cells merged along x, then equal runs merged up, or the same
        /// across; whichever gives fewer. Returns (x0, x1, y0, y1).
        /// </summary>
        public static List<(float x0, float x1, float y0, float y1)> Cover(IReadOnlyList<float> xs, IReadOnlyList<float> ys, bool[,] solid)
        {
            var rows = Strategy(xs, ys, solid, false);
            var cols = Strategy(xs, ys, solid, true);
            return cols.Count < rows.Count ? cols : rows;
        }

        static List<(float, float, float, float)> Strategy(IReadOnlyList<float> xs, IReadOnlyList<float> ys, bool[,] solid, bool columns)
        {
            int nx = xs.Count - 1, ny = ys.Count - 1;
            int outer = columns ? nx : ny, inner = columns ? ny : nx;
            bool Solid(int o, int i) => columns ? solid[o, i] : solid[i, o];
            // runs (in cell indices) of each line, merged with the previous line's equal runs
            var open = new Dictionary<(int, int), int>(); // run -> first line
            var result = new List<(float, float, float, float)>();
            void Close((int a, int b) run, int first, int last)
            {
                if (columns) result.Add((xs[first], xs[last + 1], ys[run.a], ys[run.b + 1]));
                else result.Add((xs[run.a], xs[run.b + 1], ys[first], ys[last + 1]));
            }
            for (int o = 0; o <= outer; o++)
            {
                var runs = new List<(int, int)>();
                if (o < outer)
                    for (int i = 0; i < inner; i++)
                    {
                        if (!Solid(o, i)) continue;
                        int start = i;
                        while (i + 1 < inner && Solid(o, i + 1)) i++;
                        runs.Add((start, i));
                    }
                var next = new Dictionary<(int, int), int>();
                foreach (var r in runs) next[r] = open.TryGetValue(r, out int first) ? first : o;
                foreach (var kv in open) if (!next.ContainsKey(kv.Key)) Close(kv.Key, kv.Value, o - 1);
                open = next;
            }
            return result;
        }

        // ------------------------------------------------------------------ floors

        /// <summary>Every edge of the loops runs along <paramref name="u"/> or square to it (within half a degree).</summary>
        public static bool Rectilinear(List<Vector2> outline, List<List<Vector2>> holes)
        {
            Vector2 u = LongestEdge(outline);
            var loops = new List<List<Vector2>> { outline };
            loops.AddRange(holes);
            foreach (var l in loops)
                for (int i = 0; i < l.Count; i++)
                {
                    Vector2 d = l[(i + 1) % l.Count] - l[i];
                    if (d.sqrMagnitude < 1e-8f) continue;
                    float c = Mathf.Abs(Vector2.Dot(d.normalized, u));
                    if (c > 0.0087f && c < 0.99996f) return false;
                }
            return true;
        }

        static Vector2 LongestEdge(List<Vector2> outline)
        {
            Vector2 u = Vector2.right;
            float best = -1f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 d = outline[(i + 1) % outline.Count] - outline[i];
                if (d.sqrMagnitude > best) { best = d.sqrMagnitude; u = d.normalized; }
            }
            return u;
        }

        /// <summary>
        /// The outline (around its holes) cut into few convex pieces: triangulated, then neighbours merged while the
        /// union stays convex (Hertel-Mehlhorn: at most four times the fewest). Counter-clockwise; empty if the
        /// outline cannot be triangulated.
        /// </summary>
        public static List<List<Vector2>> ConvexPieces(List<Vector2> outline, List<List<Vector2>> holes)
        {
            var pts = new List<D2>();
            List<int> Loop(List<Vector2> l, bool ccw)
            {
                var idx = new List<int>();
                foreach (var p in l) { idx.Add(pts.Count); pts.Add(new D2(p.x, p.y)); }
                if (Poly2D.SignedArea(pts, idx) > 0 != ccw) idx.Reverse();
                return idx;
            }
            var outer = Loop(outline, true);
            var holeIdx = holes.ConvertAll(h => Loop(h, false));
            var tris = Poly2D.Triangulate(pts, outer, holeIdx, 1e-9);
            var pieces = new List<List<int>>();
            for (int i = 0; i + 2 < tris.Count; i += 3) pieces.Add(new List<int> { tris[i], tris[i + 1], tris[i + 2] });

            bool Convex(List<int> l)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    D2 a = pts[l[i]], b = pts[l[(i + 1) % l.Count]], c = pts[l[(i + 2) % l.Count]];
                    if (D2.Cross(b - a, c - b) < -1e-9) return false;
                }
                return true;
            }
            // two pieces sharing the edge a-b (a -> b in one, b -> a in the other), joined into one loop
            List<int> Join(List<int> pa, List<int> pb)
            {
                for (int i = 0; i < pa.Count; i++)
                {
                    int a = pa[i], b = pa[(i + 1) % pa.Count];
                    for (int j = 0; j < pb.Count; j++)
                    {
                        if (pb[j] != b || pb[(j + 1) % pb.Count] != a) continue;
                        var l = new List<int>();
                        for (int k = 0; k < pa.Count; k++) l.Add(pa[(i + 1 + k) % pa.Count]);   // b ... a
                        for (int k = 2; k < pb.Count; k++) l.Add(pb[(j + k) % pb.Count]);      // after a, up to before b
                        return l;
                    }
                }
                return null;
            }
            for (bool merged = true; merged;)
            {
                merged = false;
                for (int i = 0; i < pieces.Count && !merged; i++)
                    for (int j = i + 1; j < pieces.Count && !merged; j++)
                    {
                        var l = Join(pieces[i], pieces[j]);
                        if (l == null || !Convex(l)) continue;
                        pieces[i] = l;
                        pieces.RemoveAt(j);
                        merged = true;
                    }
            }
            return pieces.ConvertAll(l => Simplify(l.ConvertAll(k => new Vector2((float)pts[k].x, (float)pts[k].y))));
        }

        /// <summary>Drops points that lie on the line between their neighbours.</summary>
        static List<Vector2> Simplify(List<Vector2> l)
        {
            var r = new List<Vector2>(l);
            for (int i = 0; i < r.Count && r.Count > 3;)
            {
                Vector2 a = r[(i - 1 + r.Count) % r.Count], b = r[i], c = r[(i + 1) % r.Count];
                Vector2 ab = b - a, bc = c - b;
                if (Mathf.Abs(ab.x * bc.y - ab.y * bc.x) < 1e-6f * Mathf.Max(1f, ab.magnitude * bc.magnitude)) r.RemoveAt(i);
                else i++;
            }
            return r;
        }

        /// <summary>A rectangle (four square corners): its centre, size along the first edge and across, and that edge's direction.</summary>
        public static bool Rectangle(List<Vector2> l, out Vector2 centre, out Vector2 size, out Vector2 axis)
        {
            centre = size = axis = default;
            if (l.Count != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                Vector2 d0 = (l[(i + 1) % 4] - l[i]).normalized, d1 = (l[(i + 2) % 4] - l[(i + 1) % 4]).normalized;
                if (Mathf.Abs(Vector2.Dot(d0, d1)) > 1e-3f) return false;
            }
            axis = (l[1] - l[0]).normalized;
            size = new Vector2((l[1] - l[0]).magnitude, (l[2] - l[1]).magnitude);
            centre = (l[0] + l[2]) * 0.5f;
            return true;
        }

        /// <summary>A convex prism collider from a convex outline (in the part's plan) between bottom and top.</summary>
        public static MeshCollider Prism(Transform holder, List<Vector2> outline, float bottom, float top)
        {
            int n = outline.Count;
            var v = new Vector3[2 * n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3(outline[i].x, bottom, outline[i].y);
                v[n + i] = new Vector3(outline[i].x, top, outline[i].y);
            }
            var t = new List<int>();
            for (int i = 1; i + 1 < n; i++) { t.Add(0); t.Add(i + 1); t.Add(i); t.Add(n); t.Add(n + i); t.Add(n + i + 1); }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                t.Add(i); t.Add(j); t.Add(n + j); t.Add(i); t.Add(n + j); t.Add(n + i);
            }
            var mesh = new Mesh { name = "Builder Collider" };
            MeshBuilder.Ledger?.Add(mesh);
            mesh.vertices = v;
            mesh.triangles = t.ToArray();
            mesh.RecalculateBounds();
            var go = new GameObject("Piece") { layer = holder.gameObject.layer };
            go.transform.SetParent(holder, false);
            var mc = go.AddComponent<MeshCollider>();
            mc.convex = true;
            mc.sharedMesh = mesh;
            if (users != null) users[mesh] = 1;
            return mc;
        }

        /// <summary>
        /// Rectangles that fill a floor whose sides all meet square, around its holes, few of them: a rectangle is one,
        /// an L two. Each: its centre and size in plan (size.x along axis, the outline's longest edge).
        /// </summary>
        public static List<(Vector2 centre, Vector2 size, Vector2 axis)> FloorRects(List<Vector2> outline, List<List<Vector2>> holes)
        {
            var result = new List<(Vector2, Vector2, Vector2)>();
            if (outline.Count < 3) return result;
            Vector2 u = LongestEdge(outline), w = new Vector2(-u.y, u.x);
            var loops = new List<List<Vector2>> { outline };
            loops.AddRange(holes);
            var local = loops.ConvertAll(l => l.ConvertAll(p => new Vector2(Vector2.Dot(p, u), Vector2.Dot(p, w))));
            List<float> Cuts(System.Func<Vector2, float> of)
            {
                var r = new List<float>();
                foreach (float v in local.SelectMany(l => l).Select(of).OrderBy(v => v)) if (r.Count == 0 || v - r[r.Count - 1] > 1e-3f) r.Add(v);
                return r;
            }
            List<float> xs = Cuts(p => p.x), ys = Cuts(p => p.y);
            var solid = new bool[xs.Count - 1, ys.Count - 1];
            for (int i = 0; i + 1 < xs.Count; i++)
                for (int j = 0; j + 1 < ys.Count; j++)
                {
                    var c = new Vector2((xs[i] + xs[i + 1]) * 0.5f, (ys[j] + ys[j + 1]) * 0.5f);
                    solid[i, j] = local.Count(l => Shapes.PointInPolygon(c, l)) % 2 == 1;
                }
            foreach (var (x0, x1, y0, y1) in Cover(xs, ys, solid))
                result.Add((u * ((x0 + x1) * 0.5f) + w * ((y0 + y1) * 0.5f), new Vector2(x1 - x0, y1 - y0), u));
            return result;
        }
    }
}
