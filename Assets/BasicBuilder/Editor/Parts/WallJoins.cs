using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Joins a wall's open ends to the walls they touch (on the same level): where two ends meet, both are cut along
    /// the corner's mitre (a clean L, also between walls of different thicknesses); where three or more meet, each is
    /// cut between its neighbours and the middle is filled (Y, X); where an end meets another wall's side, it stops at
    /// that wall's face, cut along it (a clean T). Only the generated wall changes, never its corners.
    /// </summary>
    internal static class WallJoins
    {
        const float Tolerance = 0.02f;

        sealed class Other
        {
            public BuilderWall wall;
            public List<Vector2> line; // centre line in this wall's plan
            public bool closed;
            public float thickness, offset;
        }

        public static void Apply(BuilderWall w, WallSpec spec)
        {
            if (!w.autoJoin || spec.closed || spec.path.Count < 2) return;
            var others = Gather(w);
            if (others.Count == 0) return;
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : spec.path.Count - 1;
                int j = end == 0 ? 1 : spec.path.Count - 2;
                Vector2 p = spec.path[i].p;
                Vector2 dIn = (p - spec.path[j].p).normalized; // towards the end
                if (dIn.sqrMagnitude < 1e-8f) continue;
                if (TryJoint(w, spec, end, p, dIn, others, out Vector2 cap, out Vector2 anchor))
                {
                    var n = spec.path[i];
                    n.p = anchor;
                    spec.path[i] = n;
                    SetCap(spec, end, cap);
                    continue;
                }
                if (TrySide(p, dIn, others, out Vector2 face, out Vector2 along))
                {
                    var n = spec.path[i];
                    n.p = face;
                    spec.path[i] = n;
                    SetCap(spec, end, along);
                }
            }
        }

        static void SetCap(WallSpec spec, int end, Vector2 dir)
        {
            if (end == 0) spec.startCap = dir; else spec.endCap = dir;
        }

        static List<Other> Gather(BuilderWall w)
        {
            var r = new List<Other>();
            var level = w.GetComponentInParent<BuildingLevel>();
            var wt = w.transform;
            float baseY = wt.TransformPoint(new Vector3(0f, w.baseOffset, 0f)).y;
            foreach (var o in StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuilderWall>())
            {
                if (o == w || !o.isActiveAndEnabled || o.points.Count < 2 || o.GetComponentInParent<BuildingLevel>() != level) continue;
                var ot = o.transform;
                if (Mathf.Abs(ot.TransformPoint(new Vector3(0f, o.baseOffset, 0f)).y - baseY) > 0.5f) continue;
                bool closed = o.closed && o.points.Count >= 3;
                var line = new List<Vector2>();
                foreach (var n in PlanOps.ToNodes(o.points, closed))
                {
                    Vector3 l = wt.InverseTransformPoint(ot.TransformPoint(new Vector3(n.p.x, 0f, n.p.y)));
                    line.Add(new Vector2(l.x, l.z));
                }
                if (closed) line.Add(line[0]);
                float t = Mathf.Max(0.01f, o.thickness);
                r.Add(new Other { wall = o, line = line, closed = closed, thickness = t, offset = PlanOps.CenterOffset(o.alignment, t) });
            }
            return r;
        }

        /// <summary>A wall end at a joint, seen from the joint: the way it leaves and its faces' sides.</summary>
        struct End
        {
            public Vector2 v;        // leaving the joint along the wall
            public float lo, hi;     // the faces' offsets along v's right normal
            public int id;
        }

        /// <summary>
        /// Ends that meet at one point. Two: an L, cut through the corners where the outer faces and the inner faces
        /// meet (right for walls of different thicknesses too). Three or more (Y, X, a T of ends): every wall is cut
        /// between the corners it shares with its neighbours around the point, and the first wall fills the hub left
        /// in the middle.
        /// </summary>
        static bool TryJoint(BuilderWall w, WallSpec spec, int end, Vector2 p, Vector2 dIn, List<Other> others, out Vector2 cap, out Vector2 anchor)
        {
            cap = anchor = default;
            float t = Mathf.Max(0.01f, spec.thickness);
            float sOwn = end == 0 ? 1f : -1f;
            var ends = new List<End> { new End { v = -dIn, lo = sOwn * spec.offset - t * 0.5f, hi = sOwn * spec.offset + t * 0.5f, id = w.GetInstanceID() } };
            foreach (var o in others)
            {
                if (o.closed) continue;
                for (int e = 0; e < 2; e++)
                {
                    int a = e == 0 ? 0 : o.line.Count - 1, b = e == 0 ? 1 : o.line.Count - 2;
                    if ((o.line[a] - p).sqrMagnitude > Tolerance * Tolerance) continue;
                    Vector2 v = (o.line[b] - o.line[a]).normalized;
                    if (v.sqrMagnitude < 1e-8f) continue;
                    float so = e == 0 ? 1f : -1f;
                    ends.Add(new End { v = v, lo = so * o.offset - o.thickness * 0.5f, hi = so * o.offset + o.thickness * 0.5f, id = o.wall.GetInstanceID() });
                }
            }
            if (ends.Count < 2) return false;
            if (ends.Count == 2 && Mathf.Abs(Vector2.Dot(ends[0].v, ends[1].v)) > 0.999f) return false; // in line: nothing to cut
            ends.Sort((x, y) => Mathf.Atan2(x.v.y, x.v.x).CompareTo(Mathf.Atan2(y.v.y, y.v.x)));
            int n = ends.Count, me = ends.FindIndex(x => x.id == w.GetInstanceID());
            float tMax = t;
            foreach (var x in ends) tMax = Mathf.Max(tMax, x.hi - x.lo);
            // corners[i]: between end i and the next one counter-clockwise (i's left face, the next one's right face)
            var corners = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                var A = ends[i]; var B = ends[(i + 1) % n];
                Vector2 ra = new Vector2(A.v.y, -A.v.x), rb = new Vector2(B.v.y, -B.v.x);
                Vector2 pa = p + ra * A.lo, pb = p + rb * B.hi;
                if (!Intersect(pa, A.v, pb, B.v, out corners[i])) corners[i] = (pa + pb) * 0.5f; // in line
                else if ((corners[i] - p).magnitude > 8f * tMax) return false; // too sharp: leave the ends square
            }
            Vector2 c0 = corners[(me + n - 1) % n], c1 = corners[me];
            Vector2 d = c1 - c0;
            if (d.sqrMagnitude < 1e-10f) return false;
            cap = d.normalized;
            // the end moves along the wall to where its path crosses the cut
            if (!Intersect(p, dIn, c0, cap, out anchor) || (anchor - p).magnitude > 4f * tMax) anchor = p;
            if (n >= 3 && ends.TrueForAll(x => x.id >= ends[me].id))
            {
                var hub = new List<Vector2>(corners);
                spec.hubs.Add(hub);
            }
            return true;
        }

        static bool Intersect(Vector2 p, Vector2 u, Vector2 q, Vector2 v, out Vector2 x)
        {
            float den = u.x * v.y - u.y * v.x;
            x = p;
            if (Mathf.Abs(den) < 1e-6f) return false;
            Vector2 w = q - p;
            float s = (w.x * v.y - w.y * v.x) / den;
            x = p + u * s;
            return true;
        }

        /// <summary>An end on another wall's centre line (away from its ends): stop at the face on this side.</summary>
        static bool TrySide(Vector2 p, Vector2 dIn, List<Other> others, out Vector2 face, out Vector2 along)
        {
            face = along = default;
            foreach (var o in others)
                for (int k = 0; k + 1 < o.line.Count; k++)
                {
                    Vector2 a = o.line[k], b = o.line[k + 1], ab = b - a;
                    float len = ab.magnitude;
                    if (len < 1e-5f) continue;
                    Vector2 u = ab / len;
                    float t = Vector2.Dot(p - a, u);
                    Vector2 right = new Vector2(u.y, -u.x); // the other wall's front side
                    float lateral = Vector2.Dot(p - a, right);
                    if (t < -1e-4f || t > len + 1e-4f || Mathf.Abs(lateral - o.offset) > o.thickness * 0.5f + Tolerance) continue;
                    if (!o.closed && (k == 0 && t < Tolerance || k + 2 == o.line.Count && t > len - Tolerance)) continue; // an end: not a T
                    float denom = Vector2.Dot(dIn, right);
                    if (Mathf.Abs(denom) < 0.2f) continue; // nearly parallel
                    // the face on the side this wall comes from
                    float faceLateral = o.offset - Mathf.Sign(denom) * o.thickness * 0.5f;
                    float back = (lateral - faceLateral) / denom; // how far to step back along the wall
                    face = p - dIn * back;
                    along = u;
                    return true;
                }
            return false;
        }
    }
}
