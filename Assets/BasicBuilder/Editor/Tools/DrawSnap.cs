using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Snapping while drawing: to the corners and side middles of the walls on the same floor, onto their lines,
    /// and in line with any corner (a dotted guide shows which one). Within a few pixels of the mouse; the grid
    /// applies otherwise.
    /// </summary>
    internal static class DrawSnap
    {
        public const float Pixels = 12f;

        public struct Result
        {
            public Vector3 p;
            /// <summary>What it snapped to ("corner", "middle", "on the wall"), or null.</summary>
            public string what;
            /// <summary>Dotted guides: from a corner to the point, one per aligned axis.</summary>
            public List<(Vector3 from, Vector3 to)> guides;
        }

        /// <summary>Counts the scene's changes and the parts' rebuilds: what was gathered for an older count is gathered again.</summary>
        public static int Version => changes * 7919 + BuilderSystem.Revision + BuildingData.Revisions * 104729;
        static int changes;

        static DrawSnap()
        {
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream _) => changes++;
            Undo.undoRedoPerformed += () => changes++;
            EditorApplication.hierarchyChanged += () => changes++;
        }

        // the last floor's corners and sides, until the scene changes
        static int cachedVersion = -1;
        static float cachedY = float.NaN;
        static readonly List<Vector3> cachedCorners = new List<Vector3>();
        static readonly List<(Vector3, Vector3)> cachedSides = new List<(Vector3, Vector3)>();

        /// <summary>Corners and sides of the walls whose base is at height y (world space).</summary>
        public static void Collect(float y, List<Vector3> corners, List<(Vector3 a, Vector3 b)> sides)
        {
            if (cachedVersion != Version || !Mathf.Approximately(cachedY, y))
            {
                cachedCorners.Clear();
                cachedSides.Clear();
                Gather(y, cachedCorners, cachedSides);
                cachedVersion = Version;
                cachedY = y;
            }
            corners.AddRange(cachedCorners);
            sides.AddRange(cachedSides);
        }

        static void Gather(float y, List<Vector3> corners, List<(Vector3 a, Vector3 b)> sides)
        {
            // 3.0 walls: the same corners, middles and lines (one tool set for both systems)
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None))
            {
                var p = d.Plan;
                if (!d.isActiveAndEnabled || p == null) continue;
                foreach (var w in p.walls)
                {
                    int li = p.levels.FindIndex(l => l.id == w.level);
                    if (li < 0 || w.corners.Count < 2) continue;
                    float level = p.levels[li].elevation + w.baseOffset;
                    if (Mathf.Abs(d.transform.TransformPoint(new Vector3(0f, level, 0f)).y - y) > 0.1f) continue;
                    int n = w.corners.Count;
                    var pts = new List<Vector3>(n);
                    foreach (var c in w.corners)
                    {
                        var q = d.transform.TransformPoint(new Vector3(c.position.x, level, c.position.y));
                        q.y = y;
                        pts.Add(q);
                    }
                    corners.AddRange(pts);
                    for (int i = 0; i < (w.closed && n >= 3 ? n : n - 1); i++) sides.Add((pts[i], pts[(i + 1) % n]));
                }
            }
            foreach (var w in Object.FindObjectsByType<BuilderWall>(FindObjectsSortMode.None))
            {
                if (!w.isActiveAndEnabled || w.points.Count < 2) continue;
                if (Mathf.Abs(w.transform.TransformPoint(new Vector3(0f, w.baseOffset, 0f)).y - y) > 0.1f) continue;
                int n = w.points.Count;
                bool loop = w.closed && n >= 3;
                var pts = new List<Vector3>(n);
                foreach (var pp in w.points)
                {
                    var q = w.transform.TransformPoint(new Vector3(pp.position.x, w.baseOffset, pp.position.y));
                    q.y = y;
                    pts.Add(q);
                }
                corners.AddRange(pts);
                for (int i = 0; i < (loop ? n : n - 1); i++) sides.Add((pts[i], pts[(i + 1) % n]));
            }
        }

        /// <summary>
        /// Snaps <paramref name="p"/> (already on the grid, or free) to the nearest corner or side middle, else onto a
        /// wall's line, else in line with corners (<paramref name="axes"/>: the drawing's x and z directions).
        /// <paramref name="extra"/>: corners drawn so far, for alignment.
        /// </summary>
        public static Result Apply(Vector3 p, Vector3 raw, List<Vector3> corners, List<(Vector3 a, Vector3 b)> sides,
            IReadOnlyList<Vector3> extra, Vector3 axisX, Vector3 axisZ)
        {
            var r = new Result { p = p, guides = new List<(Vector3, Vector3)>() };
            float Px(Vector3 a, Vector3 b) => (HandleUtility.WorldToGUIPoint(a) - HandleUtility.WorldToGUIPoint(b)).magnitude;

            // corners, then side middles
            float best = Pixels;
            foreach (var c in corners)
            {
                float d = Px(c, raw);
                if (d < best) { best = d; r.p = c; r.what = "corner"; }
            }
            if (r.what != null) return r;
            foreach (var (a, b) in sides)
            {
                Vector3 m = (a + b) * 0.5f;
                float d = Px(m, raw);
                if (d < best) { best = d; r.p = m; r.what = "middle"; }
            }
            if (r.what != null) return r;

            // in line with corners (the drawing's axes)
            var all = new List<Vector3>(corners);
            all.AddRange(extra);
            Vector3 q = p;
            bool alignedX = false, alignedZ = false;
            float bx = Pixels, bz = Pixels;
            Vector3 gx = default, gz = default;
            foreach (var c in all)
            {
                // move q along x so it lines up with c in x (same coordinate along axisX)
                float dx = Vector3.Dot(c - q, axisX);
                var qx = q + axisX * dx;
                float px = Px(qx, q);
                if (px < bx && (c - qx).sqrMagnitude > 1e-6f) { bx = px; gx = c; alignedX = true; }
                float dz = Vector3.Dot(c - q, axisZ);
                var qz = q + axisZ * dz;
                float pz = Px(qz, q);
                if (pz < bz && (c - qz).sqrMagnitude > 1e-6f) { bz = pz; gz = c; alignedZ = true; }
            }
            if (alignedX) q += axisX * Vector3.Dot(gx - q, axisX);
            if (alignedZ) q += axisZ * Vector3.Dot(gz - q, axisZ);

            // onto a wall's line (keeps an alignment along the line when there is one)
            float bl = Pixels;
            Vector3 onLine = default;
            bool on = false;
            foreach (var (a, b) in sides)
            {
                Vector3 ab = b - a;
                float len2 = ab.sqrMagnitude;
                if (len2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(raw - a, ab) / len2);
                Vector3 f = a + ab * t;
                float d = Px(f, raw);
                if (d >= bl) continue;
                bl = d; on = true;
                // the grid or aligned point, slid onto the line
                float tq = Mathf.Clamp01(Vector3.Dot(q - a, ab) / len2);
                onLine = a + ab * tq;
            }
            if (on)
            {
                r.p = onLine;
                r.what = "on the wall";
                return r;
            }
            r.p = q;
            if (alignedX) r.guides.Add((gx, q));
            if (alignedZ) r.guides.Add((gz, q));
            return r;
        }
    }
}
