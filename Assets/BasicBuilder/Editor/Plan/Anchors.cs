using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Puts each <see cref="BuildingAnchor"/> where its part is: after every edit (in the edit's Undo step), during a drag (on
    /// the drag's preview, recorded nowhere) and when a drag ends or is cancelled. An anchor whose part is gone is left alone.
    /// </summary>
    internal static class Anchors
    {
        const string Holder = "Anchors";

        /// <summary>
        /// The part's frame in building space: its origin, the direction x runs (along the wall, or the building's x), and the
        /// direction it faces (out of the wall face, or the building's z). False when the part is not in <paramref name="p"/>
        /// or is not a wall edge, an opening or a floor. <paramref name="length"/>: the edge's length (x stays within it).
        /// </summary>
        public static bool Frame(BuildingPlan p, PartId part, bool back, out Vector3 origin, out Vector3 along, out Vector3 facing, out float length)
        {
            origin = Vector3.zero; along = Vector3.right; facing = Vector3.forward; length = float.PositiveInfinity;
            if (part.IsNone || p == null) return false;
            PlanWall wall = null; int edge = -1;
            bool opening = false; float oAlong = 0f, oBottom = 0f;
            foreach (var o in p.openings)
            {
                if (o.id != part) continue;
                wall = BuildingPlanOps.Wall(p, o.wall);
                if (wall == null) return false;
                edge = BuildingPlanOps.EdgeStart(wall, o.edge);
                // its anchor: the hole less its offset
                opening = true; oAlong = o.along - o.holeOffset.x; oBottom = (o.kind == OpeningKind.Door ? 0f : o.bottom) - o.holeOffset.y;
                break;
            }
            if (wall == null)
                foreach (var w in p.walls)
                {
                    int e = BuildingPlanOps.EdgeStart(w, part);
                    if (e >= 0) { wall = w; edge = e; break; }
                }
            if (wall != null)
            {
                if (edge < 0) return false;
                Vector2 a = Corner(wall, edge), b = Corner(wall, edge + 1);
                float len = Vector2.Distance(a, b);
                if (len < 1e-6f) return false;
                along = new Vector3(b.x - a.x, 0f, b.y - a.y) / len;
                var normal = Vector3.Cross(Vector3.up, along); // the front face's normal: lateral + is to the right of travel
                float t = Mathf.Max(0.01f, wall.thickness);
                float x = PlanOps.CenterOffset(wall.alignment, t) + (back ? -t : t) * 0.5f;
                facing = back ? -normal : normal;
                float bottom = Level(p, wall.level).elevation + wall.baseOffset;
                // shortcut: a rounded corner's arc is not followed (the anchor stays on the straight edge), when rounded walls get anchors
                origin = new Vector3(a.x, bottom, a.y) + normal * x;
                if (opening) origin += along * oAlong + Vector3.up * oBottom;
                else length = len;
                return true;
            }
            for (int i = 0; i < p.floors.Count; i++)
            {
                if (p.floors[i].id != part) continue;
                origin = new Vector3(0f, PlanGeometry.Floor(p, i).top, 0f);
                return true;
            }
            return false;
        }

        static Vector2 Corner(PlanWall w, int i) => w.corners[(i % w.corners.Count + w.corners.Count) % w.corners.Count].position;

        static PlanLevel Level(BuildingPlan p, PartId id)
        {
            foreach (var l in p.levels) if (l.id == id) return l;
            return default;
        }

        /// <summary>Where the anchor goes on <paramref name="p"/> (in world space); false when its part is not in it.</summary>
        public static bool Place(BuildingData d, BuildingPlan p, BuildingAnchor a, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = default;
            if (!Frame(p, a.target.id, a.back, out var origin, out var along, out var facing, out float length)) return false;
            var l = a.local;
            float x = length < float.PositiveInfinity ? Mathf.Clamp(l.x, 0f, length) : l.x;
            var at = origin + along * x + Vector3.up * l.y + facing * l.z;
            var t = d.transform;
            position = t.TransformPoint(at);
            var turn = a.turn.w == 0f && a.turn.x == 0f && a.turn.y == 0f && a.turn.z == 0f ? Quaternion.identity : a.turn; // a zero quaternion: never set
            rotation = t.rotation * Quaternion.LookRotation(facing, Vector3.up) * turn;
            return true;
        }

        /// <summary>
        /// Moves every anchor on <paramref name="d"/> to its part in <paramref name="p"/> (the building's plan, or a drag's
        /// preview). <paramref name="record"/>: as part of the current Undo step. Returns the anchors whose part is not in it.
        /// </summary>
        public static int Follow(BuildingData d, BuildingPlan p, bool record)
        {
            int lost = 0;
            for (int i = 0; i < BuildingAnchor.All.Count; i++)
            {
                var a = BuildingAnchor.All[i];
                if (a == null || a.target.building != d) continue;
                if (!Place(d, p, a, out var pos, out var rot)) { lost++; continue; }
                var tr = a.transform;
                if ((tr.position - pos).sqrMagnitude < 1e-12f && Quaternion.Angle(tr.rotation, rot) < 1e-4f) continue;
                if (record) Undo.RecordObject(tr, "Follow Building");
                tr.SetPositionAndRotation(pos, rot);
            }
            return lost;
        }

        static readonly HashSet<BuildingData> previewing = new HashSet<BuildingData>();

        /// <summary>Before a change to the plan: where each anchored object is now is where it stays on its part (it may have been moved by hand).</summary>
        public static void BeforeEdit(BuildingData d)
        {
            if (previewing.Contains(d)) Follow(d, d.Plan, false); // a drag's preview moved them: back first, so the Undo step puts them back there
            else Capture(d, d.Plan);
        }

        /// <summary>A drag shows <paramref name="preview"/>: the anchored objects go with it, recorded nowhere.</summary>
        public static void Preview(BuildingData d, BuildingPlan preview)
        {
            if (previewing.Add(d)) Capture(d, d.Plan);
            Follow(d, preview, false);
        }

        public static void EndPreview(BuildingData d)
        {
            previewing.Remove(d);
            Follow(d, d.Plan, false);
        }

        // each anchor's place on its part taken from where its object is now
        static void Capture(BuildingData d, BuildingPlan p)
        {
            foreach (var a in BuildingAnchor.All)
            {
                if (a == null || a.target.building != d || !Local(d, p, a.target.id, a.back, a.transform, out var local, out var turn)) continue;
                if ((local - a.local).sqrMagnitude < 1e-10f && Quaternion.Angle(turn, a.turn) < 1e-3f) continue;
                if (!Place(d, p, a, out var was, out _) || (was - a.transform.position).sqrMagnitude < 1e-10f && Quaternion.Angle(turn, a.turn) < 1e-3f) continue; // clamped, not moved
                a.local = local; a.turn = turn;
                EditorUtility.SetDirty(a);
            }
        }

        static bool Local(BuildingData d, BuildingPlan p, PartId part, bool back, Transform tr, out Vector3 local, out Quaternion turn)
        {
            local = default; turn = Quaternion.identity;
            if (!Frame(p, part, back, out var origin, out var along, out var facing, out _)) return false;
            var t = d.transform;
            Vector3 at = t.InverseTransformPoint(tr.position) - origin;
            local = new Vector3(Vector3.Dot(at, along), at.y, Vector3.Dot(at, facing));
            turn = Quaternion.Inverse(t.rotation * Quaternion.LookRotation(facing, Vector3.up)) * tr.rotation;
            return true;
        }

        /// <summary>
        /// Anchors <paramref name="go"/> to <paramref name="part"/> of <paramref name="d"/> where it is now (its place and turn
        /// kept), under the building's "Anchors" child, as one Undo step. Null when the part cannot take anchors.
        /// </summary>
        public static BuildingAnchor Attach(GameObject go, BuildingData d, PartId part, bool back)
        {
            if (go == null || d == null || !d.Usable || !Local(d, d.Plan, part, back, go.transform, out var local, out var turn)) return null;
            var t = d.transform;
            var a = go.GetComponent<BuildingAnchor>();
            if (a == null) a = Undo.AddComponent<BuildingAnchor>(go);
            Undo.RecordObject(a, "Anchor to Building");
            a.target = new PartRef(d, part);
            a.back = back;
            a.local = local;
            a.turn = turn;
            if (go.transform.parent == null || go.transform.parent.GetComponentInParent<BuildingData>() != d)
            {
                var holder = t.Find(Holder);
                if (holder == null)
                {
                    holder = new GameObject(Holder).transform;
                    Undo.RegisterCreatedObjectUndo(holder.gameObject, "Anchor to Building");
                    Undo.SetTransformParent(holder, t, false, "Anchor to Building");
                }
                Undo.SetTransformParent(go.transform, holder, true, "Anchor to Building");
            }
            EditorUtility.SetDirty(a);
            return a;
        }

        /// <summary>
        /// The part of <paramref name="d"/> nearest <paramref name="world"/>: an opening when the point is in front of one, else
        /// the wall face it is nearest (within <paramref name="reach"/> metres), else the floor under it.
        /// </summary>
        public static bool Nearest(BuildingData d, Vector3 world, out PartId part, out bool back, float reach = 1f)
        {
            part = PartId.None; back = false;
            if (d == null || !d.Usable) return false;
            var p = d.Plan;
            var q = d.transform.InverseTransformPoint(world);
            float best = reach;
            foreach (var w in p.walls)
                for (int e = 0; e < w.EdgeCount; e++)
                    foreach (bool side in new[] { false, true })
                    {
                        var id = w.corners[e].edge;
                        if (!Frame(p, id, side, out var o, out var along, out var facing, out float len)) continue;
                        var v = q - o;
                        float x = Vector3.Dot(v, along), z = Vector3.Dot(v, facing);
                        if (x < -0.05f || x > len + 0.05f || z < -0.05f || z > best || v.y < -0.05f) continue;
                        best = Mathf.Max(0f, z); part = id; back = side;
                    }
            if (!part.IsNone)
            {
                // in front of an opening of that edge: the opening
                foreach (var o in p.openings)
                {
                    if (o.edge != part || !Frame(p, o.id, back, out var oo, out var along, out _, out _)) continue;
                    var v = q - oo;
                    if (Mathf.Abs(Vector3.Dot(v, along)) <= o.width * 0.5f && v.y >= -0.05f && v.y <= o.height + 0.05f) { part = o.id; break; }
                }
                return true;
            }
            float under = float.MaxValue;
            for (int i = 0; i < p.floors.Count; i++)
            {
                var top = PlanGeometry.Floor(p, i).top;
                if (q.y < top - 0.05f || q.y - top >= under) continue;
                if (!Inside(PlanGeometry.FloorOutline(p, p.floors[i]), new Vector2(q.x, q.z))) continue;
                under = q.y - top; part = p.floors[i].id;
            }
            return !part.IsNone;
        }

        static bool Inside(List<PlanPoint> ps, Vector2 at)
        {
            bool inside = false;
            for (int i = 0, j = ps.Count - 1; i < ps.Count; j = i++)
            {
                Vector2 a = ps[i].position, b = ps[j].position;
                if ((a.y > at.y) != (b.y > at.y) && at.x < (b.x - a.x) * (at.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        [MenuItem(DirectEdit.Menu + "Anchor selection to building")]
        static void AnchorSelection()
        {
            int done = 0;
            foreach (var go in Selection.gameObjects)
            {
                if (go.GetComponent<BuildingData>() != null) continue;
                BuildingData best = null; PartId part = default; bool back = false; float far = float.MaxValue;
                foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None))
                {
                    if (!Nearest(d, go.transform.position, out var id, out var side)) continue;
                    float dist = Vector3.Distance(d.transform.position, go.transform.position);
                    if (dist < far) { far = dist; best = d; part = id; back = side; }
                }
                if (best != null && Attach(go, best, part, back) != null) done++;
                else Debug.LogWarning($"{go.name}: no wall face, opening or floor of a 3.0 building within 1 m.", go);
            }
            if (done > 0) Debug.Log($"Anchored {done} object(s) to their building.");
        }

        [MenuItem(DirectEdit.Menu + "Anchor selection to building", true)]
        static bool CanAnchorSelection() => Selection.gameObjects.Length > 0;
    }
}
