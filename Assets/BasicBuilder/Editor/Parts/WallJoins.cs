using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Joins a wall's open ends to the walls they touch (on the same level): where two ends meet, both are cut along
    /// the corner's mitre (a clean L); where an end meets another wall's side, it stops at that wall's face, cut
    /// along it (a clean T). Only the generated wall changes, never its corners.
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
                if (TryEnds(p, dIn, others, out Vector2 cap)) { SetCap(spec, end, cap); continue; }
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

        /// <summary>An end that meets another wall's open end: cut along the bisector of the two walls.</summary>
        static bool TryEnds(Vector2 p, Vector2 dIn, List<Other> others, out Vector2 cap)
        {
            cap = default;
            foreach (var o in others)
            {
                if (o.closed) continue;
                for (int e = 0; e < 2; e++)
                {
                    int a = e == 0 ? 0 : o.line.Count - 1, b = e == 0 ? 1 : o.line.Count - 2;
                    if ((o.line[a] - p).sqrMagnitude > Tolerance * Tolerance) continue;
                    Vector2 dOut = (o.line[b] - o.line[a]).normalized; // the other wall leaves the joint
                    if (Vector2.Dot(dIn, dOut) > 0.999f || Vector2.Dot(dIn, dOut) < -0.999f) return false; // in line: nothing to cut
                    // the mitre runs along the corner's bisector of the two directions' normals
                    Vector2 nIn = new Vector2(dIn.y, -dIn.x), nOut = new Vector2(dOut.y, -dOut.x);
                    Vector2 m = nIn + nOut;
                    if (m.sqrMagnitude < 1e-8f) return false;
                    cap = m.normalized;
                    return true;
                }
            }
            return false;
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
