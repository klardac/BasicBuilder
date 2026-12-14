using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Mirrors objects across a plane, in place or as a copy. Basic Builder parts are mirrored by their settings (corners,
    /// turns, door hinges) and built again, so nothing ends up with a negative scale, inside-out faces or back-to-front
    /// textures; other objects get a negative scale. Building parts are not mirrored upside down. A window or door whose
    /// mirrored place is on another wall moves to that wall. One undo step.
    /// </summary>
    internal static class MirrorOps
    {
        static bool IsBuilder(Component c) => c != null && c.GetType().Namespace == "BasicBuilder";

        /// <summary>The middle of the objects' bounds (their renderers', else their positions).</summary>
        public static Vector3 Centre(IEnumerable<GameObject> objects)
        {
            Bounds? b = null;
            foreach (var go in objects)
            {
                var rs = go.GetComponentsInChildren<Renderer>();
                foreach (var r in rs) { if (b == null) b = r.bounds; else { var x = b.Value; x.Encapsulate(r.bounds); b = x; } }
                if (rs.Length == 0) { if (b == null) b = new Bounds(go.transform.position, Vector3.zero); else { var x = b.Value; x.Encapsulate(go.transform.position); b = x; } }
            }
            return b?.center ?? Vector3.zero;
        }

        /// <summary>Mirrors the objects across the plane through <paramref name="point"/> square to <paramref name="normal"/>. Returns what was mirrored (the copies).</summary>
        public static List<GameObject> Mirror(IEnumerable<GameObject> objects, Vector3 point, Vector3 normal, bool copy)
        {
            normal = normal.normalized;
            var chosen = objects.Where(o => o != null).ToList();
            var roots = chosen.Where(o => !chosen.Any(p => p != o && o.transform.IsChildOf(p.transform))).ToList();
            var done = new List<GameObject>();
            if (roots.Count > 1) HistoryOps.Record(copy ? "Mirror Copy" : "Mirror", roots, true);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            foreach (var root in roots)
            {
                bool building = root.GetComponentsInChildren<MonoBehaviour>(true).Any(c => IsBuilder(c) && !(c is BuilderArrayCopy));
                if (building && Mathf.Abs(normal.y) > 0.01f)
                {
                    Debug.LogWarning($"[Basic Builder] '{root.name}' is part of a building: it is mirrored only across upright planes (X or Z), not upside down.", root);
                    continue;
                }
                // a window or a door goes to the wall at its mirrored place
                BuilderWall onto = null;
                if (root.TryGetComponent<BuilderOpening>(out var opening) && opening.Wall != null)
                {
                    Vector3 at = root.transform.position - 2f * Vector3.Dot(root.transform.position - point, normal) * normal;
                    onto = WallAt(opening.Wall, at);
                    if (onto == null)
                    {
                        Debug.LogWarning($"[Basic Builder] No wall where '{root.name}' would be mirrored to: it is left as it is.", root);
                        continue;
                    }
                }
                var go = copy ? Duplicate(root) : root;
                if (!copy) Undo.RegisterFullObjectHierarchyUndo(go, "Mirror");
                Reflect(go.transform, point, normal);
                if (onto != null && go.transform.parent != onto.transform) Undo.SetTransformParent(go.transform, onto.transform, "Mirror");
                done.Add(go);
                foreach (var t in BuilderSystem.PartTypes)
                    foreach (Component p in go.GetComponentsInChildren(t, true)) BuilderSystem.Refresh(p, true);
            }
            BuilderSystem.MarkDirty(done.ToArray());
            Undo.SetCurrentGroupName(copy ? "Mirror Copy" : "Mirror");
            Undo.CollapseUndoOperations(group);
            return done;
        }

        /// <summary>The wall (the given one, or another on its level) whose middle runs through a point.</summary>
        static BuilderWall WallAt(BuilderWall own, Vector3 world)
        {
            var level = own.GetComponentInParent<BuildingLevel>();
            foreach (var w in new[] { own }.Concat(StageUtility.GetStageHandle(own.gameObject).FindComponentsOfType<BuilderWall>().Where(w => w != own)))
            {
                if (!w.isActiveAndEnabled || w.GetComponentInParent<BuildingLevel>() != level) continue;
                var info = BuilderSystem.Describe(w);
                float s = info.path.Project(w.transform.InverseTransformPoint(world), info.spec.offset, out float lateral);
                if (Mathf.Abs(lateral) <= w.thickness * 0.5f + 0.05f && (info.path.closed || s > 0f && s < info.path.Length)) return w;
            }
            return null;
        }

        /// <summary>A copy next to the object (a prefab instance stays one, with its overrides).</summary>
        static GameObject Duplicate(GameObject go)
        {
            GameObject copy;
            var source = PrefabUtility.IsOutermostPrefabInstanceRoot(go) ? PrefabUtility.GetCorrespondingObjectFromSource(go) : null;
            if (source != null)
            {
                copy = (GameObject)PrefabUtility.InstantiatePrefab(source, go.transform.parent);
                PrefabUtility.SetPropertyModifications(copy, PrefabUtility.GetPropertyModifications(go));
            }
            else copy = Object.Instantiate(go, go.transform.parent);
            copy.name = go.name + " (Mirrored)";
            copy.transform.SetSiblingIndex(go.transform.GetSiblingIndex() + 1);
            foreach (var c in copy.GetComponentsInChildren<BuilderArrayCopy>(true)) Object.DestroyImmediate(c.gameObject);
            Undo.RegisterCreatedObjectUndo(copy, "Mirror Copy");
            return copy;
        }

        static Matrix4x4 Reflection(Vector3 n)
        {
            var m = Matrix4x4.identity;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    m[i, j] = (i == j ? 1f : 0f) - 2f * n[i] * n[j];
            return m;
        }

        /// <summary>
        /// Puts an object where its mirror image is: its place mirrored, turned so that what is left to mirror is across its own
        /// X, then its insides mirrored across their X.
        /// </summary>
        internal static void Reflect(Transform t, Vector3 point, Vector3 normal)
        {
            var parent = t.parent;
            Vector3 p = parent != null ? parent.InverseTransformPoint(point) : point;
            Vector3 n = (parent != null ? parent.InverseTransformDirection(normal) : normal).normalized;
            Vector3 at = t.localPosition;
            t.localPosition = at - 2f * Vector3.Dot(at - p, n) * n;
            var m = Reflection(n) * Matrix4x4.Rotate(t.localRotation) * Reflection(Vector3.right);
            t.localRotation = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
            FlipX(t);
        }

        /// <summary>Mirrors an object's insides across its own X: Basic Builder settings and children, or else its scale.</summary>
        static void FlipX(Transform t)
        {
            if (!t.GetComponentsInChildren<MonoBehaviour>(true).Any(IsBuilder))
            {
                var s = t.localScale;
                t.localScale = new Vector3(-s.x, s.y, s.z);
                return;
            }
            foreach (var c in t.GetComponents<MonoBehaviour>()) if (IsBuilder(c)) Flip(c);
            foreach (Transform c in t)
            {
                var p = c.localPosition;
                c.localPosition = new Vector3(-p.x, p.y, p.z);
                var q = c.localRotation;
                c.localRotation = new Quaternion(q.x, -q.y, -q.z, q.w);
                FlipX(c);
            }
        }

        static List<PlanPoint> Flipped(List<PlanPoint> pts, bool reverse)
        {
            var r = pts.Select(p => { p.position.x = -p.position.x; return p; }).ToList();
            if (reverse) r.Reverse();
            return r;
        }

        static StairTurn Other(StairTurn t) => t switch
        {
            StairTurn.Left => StairTurn.Right,
            StairTurn.Right => StairTurn.Left,
            StairTurn.UTurnLeft => StairTurn.UTurnRight,
            StairTurn.UTurnRight => StairTurn.UTurnLeft,
            _ => t,
        };

        /// <summary>A part's settings mirrored across its X. Lines run the other way so their fronts stay on the same side.</summary>
        static void Flip(MonoBehaviour c)
        {
            switch (c)
            {
                case BuilderWall w:
                {
                    var pts = w.points;
                    float len = 0f;
                    for (int i = 0; i + 1 < pts.Count; i++) len += (pts[i + 1].position - pts[i].position).magnitude;
                    if (w.closed && pts.Count > 2) len += (pts[0].position - pts[pts.Count - 1].position).magnitude;
                    w.points = Flipped(pts, true);
                    for (int i = 0; i < w.zones.Count; i++)
                    {
                        var z = w.zones[i];
                        (z.from, z.to) = (Mathf.Max(0f, len - z.to), Mathf.Max(0f, len - z.from));
                        w.zones[i] = z;
                    }
                    w.insideSpans.Clear();
                    w.signature = "";
                    break;
                }
                case BuilderFloor f: f.points = Flipped(f.points, true); f.signature = ""; break;
                case BuilderRoof r: r.points = Flipped(r.points, true); r.signature = ""; break;
                case BuilderRailing rl:
                    rl.points = Flipped(rl.points, false);
                    rl.side = rl.side == RailingSide.Left ? RailingSide.Right : RailingSide.Left;
                    rl.signature = "";
                    break;
                case BuilderStairs st:
                    for (int i = 0; i < st.modules.Count; i++) { var m = st.modules[i]; m.turn = Other(m.turn); st.modules[i] = m; }
                    st.signature = "";
                    break;
                case BuilderSpiralStairs sp: sp.clockwise = !sp.clockwise; sp.signature = ""; break;
                case BuilderOpening o: o.holeOffset.x = -o.holeOffset.x; break;
                case BuilderOpeningModel om:
                    if (om.leaves != DoorLeaves.Double) om.leaves = om.leaves == DoorLeaves.HingeLeft ? DoorLeaves.HingeRight : DoorLeaves.HingeLeft;
                    om.signature = "";
                    break;
                case BuilderHouse h:
                    if (h.front == HouseSide.MinusX || h.front == HouseSide.PlusX) h.front = h.front == HouseSide.MinusX ? HouseSide.PlusX : HouseSide.MinusX;
                    if (h.outline.Count > 0) h.outline = h.outline.Select(p => new Vector2(-p.x, p.y)).Reverse().ToList();
                    break;
                default: return;
            }
            EditorUtility.SetDirty(c);
        }
    }
}
