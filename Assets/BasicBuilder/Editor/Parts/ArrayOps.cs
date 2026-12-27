using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Lays out every <see cref="BuilderArray"/>'s copies, before the parts are built. Copies are made again when the original
    /// changes (its settings, children or parts, not its place) and moved when only the layout does. Like rooms, this is worked
    /// out from the arrays, so it is not recorded for undo: undoing a change to an array or its original undoes the copies.
    /// </summary>
    internal static class ArrayOps
    {
        /// <summary>Where a copy goes: under which parent, where and how turned (in that parent).</summary>
        struct Place
        {
            public Transform parent;
            public Vector3 position;
            public Quaternion rotation;
        }

        /// <summary>Adds an array to an object (or returns the one it has). One undo step.</summary>
        public static BuilderArray Add(GameObject go)
        {
            if (go.TryGetComponent<BuilderArray>(out var a)) return a;
            a = Undo.AddComponent<BuilderArray>(go);
            if (go.TryGetComponent<BuilderOpening>(out var o)) a.spacing = Mathf.Max(2f, o.width + 1f);
            BuilderSystem.MarkDirty(go);
            return a;
        }

        /// <summary>Frees an array's copies (they stay as they are) and removes the array. One undo step.</summary>
        public static void Apply(BuilderArray a)
        {
            HistoryOps.Record("Apply Array", new[] { a.gameObject }, true);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (var c in Copies(a)) Undo.DestroyObjectImmediate(c);
            Undo.DestroyObjectImmediate(a);
            Undo.SetCurrentGroupName("Apply Array");
            Undo.CollapseUndoOperations(group);
        }

        static List<BuilderArrayCopy> Copies(BuilderArray a) =>
            StageUtility.GetStageHandle(a.gameObject).FindComponentsOfType<BuilderArrayCopy>().Where(c => c.source == a).OrderBy(c => c.index).ToList();

        static readonly Unity.Profiling.ProfilerMarker marker = new Unity.Profiling.ProfilerMarker("BasicBuilder.Arrays");

        // the arrays seen at the last look: one gone since leaves copies that go too, which only a look at everything finds
        static readonly HashSet<BuilderArray> known = new HashSet<BuilderArray>();

        public static void UpdateAll()
        {
            using var _ = marker.Auto();
            var stage = StageUtility.GetCurrentStageHandle();
            var copies = stage.FindComponentsOfType<BuilderArrayCopy>().ToList();
            // copies whose array is gone go too
            foreach (var c in copies.Where(c => c.source == null).ToList())
            {
                var scene = c.gameObject.scene;
                Object.DestroyImmediate(c.gameObject);
                if (scene.IsValid()) EditorSceneManager.MarkSceneDirty(scene);
            }
            known.Clear();
            var bySource = copies.Where(c => c != null && c.source != null).ToLookup(c => c.source);
            foreach (var a in stage.FindComponentsOfType<BuilderArray>())
            {
                known.Add(a);
                if (a.isActiveAndEnabled) Update(a, bySource[a].OrderBy(c => c.index).ToList());
            }
        }

        /// <summary>
        /// The arrays in these objects (and those whose copies are in them): an edit elsewhere leaves the others as they are,
        /// without a look through the whole scene. Everything when an array seen before is gone.
        /// </summary>
        public static void UpdateIn(IEnumerable<GameObject> roots)
        {
            if (known.Any(a => a == null)) { UpdateAll(); return; }
            var arrays = new HashSet<BuilderArray>();
            foreach (var r in roots)
            {
                if (r == null) continue;
                arrays.UnionWith(r.GetComponentsInChildren<BuilderArray>(true));
                foreach (var c in r.GetComponentsInChildren<BuilderArrayCopy>(true)) if (c.source != null) arrays.Add(c.source);
            }
            if (arrays.Count == 0) return;
            using var _ = marker.Auto();
            // each array's copies, grouped once (not filtered again for every array)
            var copies = StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuilderArrayCopy>().Where(c => c != null && c.source != null).ToLookup(c => c.source);
            foreach (var a in arrays)
            {
                known.Add(a);
                if (a.isActiveAndEnabled) Update(a, copies[a].OrderBy(c => c.index).ToList());
            }
        }

        static void Update(BuilderArray a, List<BuilderArrayCopy> have)
        {
            bool changed = false;
            string print = HouseOps.Print(a.transform, false, c => c is BuilderArray);
            if (print != a.made)
            {
                foreach (var c in have) Object.DestroyImmediate(c.gameObject);
                have.Clear();
                a.made = print;
                changed = true;
            }
            var places = Places(a);
            for (int k = 0; k < places.Count; k++)
            {
                if (k >= have.Count) { have.Add(Copy(a, k + 1)); changed = true; }
                var t = have[k].transform;
                var p = places[k];
                if (t.parent != p.parent) { t.SetParent(p.parent, false); changed = true; }
                if (t.localPosition != p.position || t.localRotation != p.rotation)
                {
                    t.localPosition = p.position;
                    t.localRotation = p.rotation;
                    changed = true;
                }
                string name = $"{a.name} ({k + 2})";
                if (t.name != name) { t.name = name; changed = true; }
            }
            for (int k = places.Count; k < have.Count; k++) { Object.DestroyImmediate(have[k].gameObject); changed = true; }
            if (changed)
            {
                EditorUtility.SetDirty(a);
                if (a.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(a.gameObject.scene);
            }
        }

        /// <summary>A copy of the original (a prefab instance stays one, with its overrides), without its array.</summary>
        static BuilderArrayCopy Copy(BuilderArray a, int index)
        {
            var go = a.gameObject;
            GameObject copy;
            var source = PrefabUtility.IsOutermostPrefabInstanceRoot(go) ? PrefabUtility.GetCorrespondingObjectFromSource(go) : null;
            if (source != null)
            {
                copy = (GameObject)PrefabUtility.InstantiatePrefab(source, go.transform.parent);
                PrefabUtility.SetPropertyModifications(copy, PrefabUtility.GetPropertyModifications(go));
            }
            else copy = Object.Instantiate(go, go.transform.parent);
            if (copy.TryGetComponent<BuilderArray>(out var own)) Object.DestroyImmediate(own);
            foreach (var c in copy.GetComponentsInChildren<BuilderArrayCopy>(true)) Object.DestroyImmediate(c);
            var mark = copy.AddComponent<BuilderArrayCopy>();
            mark.source = a;
            mark.index = index;
            return mark;
        }

        internal static Vector3 Axis(ArrayAxis a) => a == ArrayAxis.X ? Vector3.right : a == ArrayAxis.Y ? Vector3.up : Vector3.forward;

        /// <summary>The original's size along a direction of its parent (from its renderers).</summary>
        static float Size(BuilderArray a, Vector3 local)
        {
            var rs = a.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return 0f;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            Vector3 d = a.transform.parent != null ? a.transform.parent.TransformDirection(local).normalized : local;
            return Mathf.Abs(d.x) * b.size.x + Mathf.Abs(d.y) * b.size.y + Mathf.Abs(d.z) * b.size.z;
        }

        /// <summary>The offsets of the copies from the original (the parent's axes), and how each turns.</summary>
        internal static List<(Vector3 offset, Quaternion turn, int row)> Offsets(BuilderArray a, Vector3 dirA, Vector3 dirB)
        {
            var r = new List<(Vector3, Quaternion, int)>();
            float sa = a.spacing + (a.gap ? Size(a, dirA) : 0f), sb = a.spacingB + (a.gap ? Size(a, dirB) : 0f);
            switch (a.mode)
            {
                case ArrayMode.Line:
                    for (int k = 1; k < a.count; k++) r.Add((dirA * sa * k, Quaternion.identity, 0));
                    break;
                case ArrayMode.Fit:
                {
                    float len = a.end.magnitude;
                    int n = a.fitByCount ? Mathf.Max(2, a.count) : Mathf.Max(2, Mathf.RoundToInt(len / Mathf.Max(0.01f, sa)) + 1);
                    for (int k = 1; k < n; k++) r.Add((a.end * k / (n - 1), Quaternion.identity, 0));
                    break;
                }
                case ArrayMode.Grid:
                    for (int j = 0; j < Mathf.Max(1, a.countB); j++)
                        for (int i = 0; i < Mathf.Max(1, a.count); i++)
                            if (i > 0 || j > 0) r.Add((dirA * sa * i + dirB * sb * j, Quaternion.identity, j));
                    break;
                case ArrayMode.Path:
                {
                    var pts = new List<Vector3> { Vector3.zero };
                    pts.AddRange(a.path);
                    float step = Mathf.Max(0.05f, sa), along = step;
                    Vector3 first = pts.Count > 1 ? (pts[1] - pts[0]).normalized : Vector3.right;
                    for (int i = 0; i + 1 < pts.Count && r.Count < 1000; i++)
                    {
                        Vector3 p = pts[i], q = pts[i + 1];
                        float len = (q - p).magnitude;
                        if (len < 1e-5f) continue;
                        Vector3 d = (q - p) / len;
                        while (along <= len + 1e-4f && r.Count < 1000)
                        {
                            var turn = a.followPath ? Quaternion.FromToRotation(new Vector3(first.x, 0f, first.z), new Vector3(d.x, 0f, d.z)) : Quaternion.identity;
                            r.Add((p + d * along, turn, 0));
                            along += step;
                        }
                        along -= len;
                    }
                    break;
                }
            }
            return r;
        }

        static List<Place> Places(BuilderArray a)
        {
            var t = a.transform;
            var list = new List<Place>();
            a.leftOut = 0;
            if (t.TryGetComponent<BuilderOpening>(out var o) && o.Wall != null) return OnWalls(a, o);
            foreach (var (offset, turn, _) in Offsets(a, Axis(a.axis), Axis(a.axisB)))
                list.Add(new Place { parent = t.parent, position = t.localPosition + offset, rotation = turn * t.localRotation });
            return list;
        }

        /// <summary>
        /// A window's or door's copies along its wall (and on round a corner onto the wall that carries on from its end), a
        /// grid's second axis up the wall; one that would not fit on a straight stretch of wall, or would overlap another
        /// opening, is left out.
        /// </summary>
        static List<Place> OnWalls(BuilderArray a, BuilderOpening o)
        {
            var list = new List<Place>();
            var wall = o.Wall;
            var info = BuilderSystem.Describe(wall);
            Vector3 l = wall.transform.InverseTransformPoint(o.transform.position);
            float s0 = info.path.Project(l, info.spec.offset, out _), y0 = l.y;
            float half = o.width * 0.5f + (o.trim ? o.trimWidth : 0f) + 0.05f;
            Vector3 along = Vector3.right, up = Vector3.up;
            var offsets = a.mode == ArrayMode.Path ? new List<(Vector3, Quaternion, int)>() : Offsets(a, along, up);
            if (a.mode == ArrayMode.FillWall)
            {
                // the straight stretch the original is on: between the hard corners round it
                var path = info.path;
                int first = path.Piece(s0), last = first + 1;
                while (first > 0 && !path.IsHard(first)) first--;
                while (last < path.NodeCount - 1 && !path.IsHard(last)) last++;
                float t = wall.thickness * 0.5f;
                float from = path.stations[first] + (path.closed || first > 0 ? t : 0f), to = path.stations[last] - (path.closed || last < path.NodeCount - 1 ? t : 0f);
                float w = o.width * 0.5f, lo = from + a.startMargin + w, hi = to - a.endMargin - w;
                var at = new List<float>();
                if (hi >= lo - 1e-4f)
                {
                    if (a.fitByCount)
                    {
                        int n = Mathf.Max(1, a.count);
                        for (int k = 0; k < n; k++) at.Add(n == 1 ? (a.center ? (lo + hi) * 0.5f : lo) : lo + (hi - lo) * k / (n - 1));
                    }
                    else
                    {
                        float step = Mathf.Max(0.05f, a.spacing + (a.gap ? o.width : 0f));
                        int n = Mathf.FloorToInt((hi - lo) / step + 1e-4f) + 1;
                        float start = a.center ? lo + ((hi - lo) - (n - 1) * step) * 0.5f : lo;
                        for (int k = 0; k < n; k++) at.Add(start + step * k);
                    }
                }
                else a.leftOut = 1;
                if (at.Count > 0)
                {
                    // the original takes the first place
                    Vector3 home = path.Position(at[0], info.spec.offset, y0);
                    if ((wall.transform.TransformPoint(home) - o.transform.position).sqrMagnitude > 1e-8f) o.transform.position = wall.transform.TransformPoint(home);
                    s0 = at[0];
                }
                offsets = at.Skip(1).Select(s => (Vector3.right * (s - s0), Quaternion.identity, 0)).ToList();
            }
            if (a.mode == ArrayMode.Fit) offsets = offsets.Select(x => (Vector3.right * x.Item1.magnitude * Mathf.Sign(Vector3.Dot(x.Item1, Vector3.right) + 1e-6f) + Vector3.up * x.Item1.y, x.Item2, x.Item3)).ToList();
            // the other openings on a wall, as stretches along it, to keep clear of
            // (from, to along the wall, bottom, top)
            var taken = new Dictionary<BuilderWall, List<Vector4>>();
            List<Vector4> Taken(BuilderWall w, BuilderSystem.WallInfo wi)
            {
                if (taken.TryGetValue(w, out var l2)) return l2;
                l2 = new List<Vector4>();
                foreach (var other in wi.openings)
                {
                    if (other == o || other.GetComponent<BuilderArrayCopy>() is BuilderArrayCopy c && c.source == a) continue;
                    Vector3 at = w.transform.InverseTransformPoint(other.transform.position);
                    float s = wi.path.Project(at, wi.spec.offset, out _);
                    l2.Add(new Vector4(s - other.width * 0.5f, s + other.width * 0.5f, at.y, at.y + other.height));
                }
                return taken[w] = l2;
            }
            foreach (var (offset, _, _) in offsets)
            {
                var w = wall;
                var wi = info;
                float s = s0 + offset.x, y = y0 + offset.y;
                // the way along the walls, to turn the copy as the walls turn
                Vector3 from = wall.transform.TransformDirection(info.path.Tangent(s0)) * (offset.x < 0f ? -1f : 1f);
                float way = offset.x < 0f ? -1f : 1f;
                if (wi.path.closed) s = Mathf.Repeat(s, wi.path.Length);
                else if (s < 0f || s > wi.path.Length)
                {
                    // on round the corner: the wall that carries on from this end
                    bool atEnd = s > wi.path.Length;
                    var next = Next(wall, atEnd, out bool fromStart);
                    if (next == null) { a.leftOut++; continue; }
                    w = next;
                    wi = BuilderSystem.Describe(next);
                    float past = atEnd ? s - info.path.Length : -s;
                    s = fromStart ? past : wi.path.Length - past;
                    way = fromStart ? 1f : -1f;
                }
                bool fits = s - half >= (wi.path.closed ? -1e9f : 0f) && s + half <= (wi.path.closed ? 1e9f : wi.path.Length)
                            && !wi.path.HasHardNodeInside(s - half, s + half) && !Taken(w, wi).Any(r => r.x < s + half && r.y > s - half && r.z < y + o.height + 0.05f && r.w > y - 0.05f)
                            && y >= wi.Bottom - 1e-3f && y + o.height <= wi.Top + 1e-3f;
                if (!fits) { a.leftOut++; continue; }
                Taken(w, wi).Add(new Vector4(s - half, s + half, y, y + o.height));
                Vector3 at = wi.path.Position(s, wi.spec.offset, y);
                Vector3 to = w.transform.TransformDirection(wi.path.Tangent(s)) * way;
                var turn = Quaternion.FromToRotation(new Vector3(from.x, 0f, from.z), new Vector3(to.x, 0f, to.z));
                list.Add(new Place { parent = w.transform, position = at, rotation = Quaternion.Inverse(w.transform.rotation) * turn * o.transform.rotation });
            }
            return list;
        }

        /// <summary>The open wall on the same level whose end touches this wall's start (or end), and which of its ends that is.</summary>
        static BuilderWall Next(BuilderWall w, bool atEnd, out bool fromStart)
        {
            fromStart = true;
            if (w.points.Count < 2) return null;
            Vector3 p = w.transform.TransformPoint(Flat(atEnd ? w.points[w.points.Count - 1].position : w.points[0].position));
            var level = w.GetComponentInParent<BuildingLevel>();
            foreach (var o in StageUtility.GetStageHandle(w.gameObject).FindComponentsOfType<BuilderWall>())
            {
                if (o == w || o.closed || o.points.Count < 2 || o.GetComponentInParent<BuildingLevel>() != level) continue;
                foreach (bool start in new[] { true, false })
                {
                    Vector3 q = o.transform.TransformPoint(Flat(start ? o.points[0].position : o.points[o.points.Count - 1].position));
                    if ((q - p).sqrMagnitude < 0.05f * 0.05f) { fromStart = start; return o; }
                }
            }
            return null;
        }

        static Vector3 Flat(Vector2 p) => new Vector3(p.x, 0f, p.y);
    }
}
