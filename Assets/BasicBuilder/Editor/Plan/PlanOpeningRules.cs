using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Where an opening may be on its wall (M3.2), for placing, dragging, resizing and duplicating alike: clear of its edge's
    /// ends, under the wall's top, apart from the other openings on the edge, and off the end of any wall joining the edge
    /// (a hole there would cut into that wall).
    /// </summary>
    internal static class PlanOpeningRules
    {
        public const float Margin = 0.05f, Gap = 0.05f;

        /// <summary>Null when <paramref name="o"/> fits; else why not. <paramref name="self"/>: its index in the plan's list, if it is in it.</summary>
        public static string Clash(BuildingPlan p, PlanOpening o, int self = -1)
        {
            var w = BuildingPlanOps.Wall(p, o.wall);
            int e = w == null ? -1 : BuildingPlanOps.EdgeStart(w, o.edge);
            if (e < 0) return "It is on no side of a wall.";
            float len = BuildingPlanOps.EdgeLength(w, e), s0 = o.along - o.width * 0.5f, s1 = o.along + o.width * 0.5f;
            if (s0 < Margin - 1e-4f || s1 > len - Margin + 1e-4f) return "It is wider than this side of the wall.";
            if (o.bottom + o.height > PlanGeometry.WallHeight(p, w) - 0.02f + 1e-4f) return "It is taller than the wall.";
            for (int i = 0; i < p.openings.Count; i++)
            {
                var other = p.openings[i];
                if (i == self || other.id == o.id || other.edge != o.edge) continue;
                if (s1 + Gap > other.along - other.width * 0.5f && s0 - Gap < other.along + other.width * 0.5f) return "It would overlap another opening.";
            }
            // the ends of other walls on this edge: a T-joint
            Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position, u = (b - a) / Mathf.Max(1e-6f, len);
            Vector2 centre = new Vector2(u.y, -u.x) * PlanOps.CenterOffset(w.alignment, w.thickness);
            foreach (var j in p.walls)
            {
                if (j == w || j.level != w.level || j.closed || j.corners.Count < 2) continue;
                foreach (var end in new[] { j.corners[0].position, j.corners[j.corners.Count - 1].position })
                {
                    var rel = end - a - centre;
                    float along = Vector2.Dot(rel, u), off = Mathf.Abs(rel.x * u.y - rel.y * u.x);
                    if (off > w.thickness * 0.5f + 0.02f || along < -j.thickness || along > len + j.thickness) continue;
                    float half = j.thickness * 0.5f + Gap;
                    if (s1 > along - half && s0 < along + half) return "It would cut into a wall joining here.";
                }
            }
            return null;
        }
    }
}
