using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Turns a boolean cutter into something a wall or floor can weave into its quad grid: an opening with the cutter's
    /// outline seen along the face's normal (walls), or a hole with its outline seen from above (floors).
    /// </summary>
    internal static class CutterWeave
    {
        public enum Outcome
        {
            /// <summary>Woven: the spec / hole is filled in.</summary>
            Woven,
            /// <summary>Not a prism square to the face (or its outline cannot be woven): cut it with a boolean.</summary>
            Boolean,
            /// <summary>It does not reach a face (inside the wall, or beside it): nothing to cut.</summary>
            Nothing,
        }

        /// <summary>The cutter as an opening of a wall (wall space).</summary>
        public static Outcome ForWall(BuilderBooleanCutter c, BuilderWall w, BuilderSystem.WallInfo info, out OpeningSpec spec)
        {
            spec = default;
            var tris = BooleanOps.Triangles(c, w.transform);
            if (tris.Count == 0) return Outcome.Nothing;
            var path = info.path;
            float off = info.spec.offset, half = info.spec.thickness * 0.5f;
            bool prism = BooleanOps.IsPrism(tris, p => path.Normal(path.Project(p, off, out _), path.Piece(path.Project(p, off, out _))));
            if (c.mode == CutterMode.Auto && !prism) return Outcome.Boolean;

            var pts = new List<Vector2>();
            var idx = new List<int>();
            float lmin = float.MaxValue, lmax = float.MinValue;
            foreach (var (a, b, cc) in tris)
                foreach (var p in new[] { a, b, cc })
                {
                    float s = path.Project(p, off, out float lat);
                    lmin = Mathf.Min(lmin, lat); lmax = Mathf.Max(lmax, lat);
                    idx.Add(pts.Count);
                    pts.Add(new Vector2(s, p.y));
                }
            const float e = 1e-3f;
            bool front = lmax >= half - e, back = lmin <= -half + e;
            if (!front && !back) return Outcome.Nothing;
            var outline = BooleanOps.Outline(pts, idx);
            if (outline == null) return Outcome.Boolean;

            float s0 = float.MaxValue, s1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (var p in outline) { s0 = Mathf.Min(s0, p.x); s1 = Mathf.Max(s1, p.x); v0 = Mathf.Min(v0, p.y); v1 = Mathf.Max(v1, p.y); }
            bool rectangle = outline.TrueForAll(p => (Mathf.Abs(p.x - s0) < 2e-3f || Mathf.Abs(p.x - s1) < 2e-3f) && (Mathf.Abs(p.y - v0) < 2e-3f || Mathf.Abs(p.y - v1) < 2e-3f));
            bool through = front && back;
            spec = new OpeningSpec
            {
                s0 = s0, s1 = s1,
                v0 = Mathf.Max(v0, info.Bottom), v1 = Mathf.Min(v1, info.Top),
                kind = through ? OpeningKind.Window : OpeningKind.Niche,
                shape = OpeningShape.Rectangle,
                nicheDepth = through ? 0f : front ? half - lmin : lmax + half,
                back = !through && !front,
                source = c,
            };
            if (rectangle)
            {
                // a rectangle down to the wall's bottom is a door
                if (through && v0 <= info.Bottom + 0.02f) spec.kind = OpeningKind.Door;
                return Outcome.Woven;
            }
            if (!BooleanOps.StarShaped(outline, out _)) return Outcome.Boolean;
            if (v0 <= info.Bottom + 0.03f || v1 >= info.Top - 0.03f) return Outcome.Boolean; // free outlines stay inside the wall
            spec.polygon = outline;
            return Outcome.Woven;
        }

        /// <summary>The cutter as a hole of a floor (the floor's plan, x and z).</summary>
        public static Outcome ForFloor(BuilderBooleanCutter c, BuilderFloor f, float bottom, float top, out List<Node2> hole)
        {
            hole = null;
            var tris = BooleanOps.Triangles(c, f.transform);
            if (tris.Count == 0) return Outcome.Nothing;
            bool prism = BooleanOps.IsPrism(tris, p => Vector3.up);
            if (c.mode == CutterMode.Auto && !prism) return Outcome.Boolean;
            var pts = new List<Vector2>();
            var idx = new List<int>();
            float ymin = float.MaxValue, ymax = float.MinValue;
            foreach (var (a, b, cc) in tris)
                foreach (var p in new[] { a, b, cc })
                {
                    ymin = Mathf.Min(ymin, p.y); ymax = Mathf.Max(ymax, p.y);
                    idx.Add(pts.Count);
                    pts.Add(new Vector2(p.x, p.z));
                }
            if (ymax < bottom - 1e-3f || ymin > top + 1e-3f) return Outcome.Nothing;
            if (ymin > bottom + 1e-3f || ymax < top - 1e-3f) return Outcome.Boolean; // a pocket, not a hole through
            var outline = BooleanOps.Outline(pts, idx);
            if (outline == null) return Outcome.Boolean;
            // sharp turns stay hard edges; the gentle turns of a round cutter are smoothed
            hole = new List<Node2>();
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[(i + outline.Count - 1) % outline.Count], b = outline[i], d = outline[(i + 1) % outline.Count];
                hole.Add(new Node2(b, Vector2.Angle(b - a, d - b) > 30f));
            }
            return Outcome.Woven;
        }
    }
}
