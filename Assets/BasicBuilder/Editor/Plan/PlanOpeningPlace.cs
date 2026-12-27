using System;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A 3.0 wall face under the mouse, for placing an opening on it.</summary>
    internal struct PlanHover
    {
        public bool valid;
        public BuildingData data;
        public int wall, edge;
        /// <summary>Along the edge from its start, and up from the wall's bottom (m).</summary>
        public float along, up;
        /// <summary>The face hit is the wall's back (left of the edge's direction).</summary>
        public bool back;
        /// <summary>World distance along the ray.</summary>
        public float distance;
    }

    /// <summary>
    /// Placing doors, windows, passages and niches on 3.0 walls (M3.1), for the Place Openings tool and Library drops: the
    /// face under the mouse, where an opening goes on it, whether it fits there (and why not), its outline as a preview, and the
    /// opening itself, one Undo step in the plan. Nothing is made until the click.
    /// </summary>
    internal static class PlanOpeningPlace
    {
        const float Margin = 0.05f, Gap = 0.05f;

        public static bool Pick(Ray ray, out PlanHover h)
        {
            h = default;
            var cam = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            if (!PlanPicking.Pick(ray, cam, out var d, out var t, out float dist)) return false;
            if (t.IsFloor || t.IsRoof || t.kind == DragKind.Part || t.wall < 0 || t.edge < 0) return false;
            var p = d.Plan;
            var w = p.walls[t.wall];
            Vector2 a = w.corners[t.edge].position, b = w.corners[(t.edge + 1) % w.corners.Count].position;
            float len = Vector2.Distance(a, b);
            if (len < 1e-4f) return false;
            Vector2 u = (b - a) / len, n = new Vector2(u.y, -u.x), at = new Vector2(t.local.x, t.local.z);
            float side = Vector2.Dot(at - a, n) - PlanOps.CenterOffset(w.alignment, w.thickness);
            h = new PlanHover
            {
                valid = true, data = d, wall = t.wall, edge = t.edge, distance = dist,
                along = Mathf.Clamp(Vector2.Dot(at - a, u), 0f, len),
                up = t.local.y - PlanPicking.WallBottom(p, w),
                back = side < 0f, // the front face is on the right of the edge's direction
            };
            return true;
        }

        /// <summary>Where an opening of this size goes at the mouse: along the edge (on the step, kept on it), and its bottom.</summary>
        public static void Pose(PlanHover h, OpeningKind kind, float width, float sill, float step, out float along, out float bottom)
        {
            var w = h.data.Plan.walls[h.wall];
            float len = BuildingPlanOps.EdgeLength(w, h.edge);
            along = step > 1e-4f ? Mathf.Round(h.along / step) * step : h.along;
            along = Mathf.Clamp(along, Mathf.Min(len * 0.5f, width * 0.5f + Margin), Mathf.Max(len * 0.5f, len - width * 0.5f - Margin));
            bottom = kind == OpeningKind.Door ? 0f : sill;
        }

        /// <summary>Whether an opening placed so would fit: null, else why not.</summary>
        public static string Check(PlanHover h, float along, float width, float height, float bottom)
        {
            var p = h.data.Plan;
            var w = p.walls[h.wall];
            float len = BuildingPlanOps.EdgeLength(w, h.edge);
            if (along - width * 0.5f < Margin - 1e-4f || along + width * 0.5f > len - Margin + 1e-4f) return "It is wider than this side of the wall.";
            if (bottom + height > PlanGeometry.WallHeight(p, w) - 0.02f + 1e-4f) return "It is taller than the wall.";
            var edge = w.corners[h.edge].edge;
            foreach (var o in p.openings)
                if (o.edge == edge && along + width * 0.5f + Gap > o.along - o.width * 0.5f && along - width * 0.5f - Gap < o.along + o.width * 0.5f)
                    return "It would overlap another opening.";
            return null;
        }

        /// <summary>The opening's outline on the face hit: green where it fits, red where it does not.</summary>
        public static void Preview(PlanHover h, float along, float bottom, float width, float height, string why)
        {
            var d = h.data;
            var p = d.Plan;
            var w = p.walls[h.wall];
            Vector2 a = w.corners[h.edge].position, b = w.corners[(h.edge + 1) % w.corners.Count].position, u = (b - a).normalized, n = new Vector2(u.y, -u.x);
            float face = PlanOps.CenterOffset(w.alignment, w.thickness) + (h.back ? -1f : 1f) * (w.thickness * 0.5f + 0.005f);
            float y0 = PlanPicking.WallBottom(p, w) + bottom;
            Vector3 P(float s, float y) { var q = a + u * s + n * face; return d.transform.TransformPoint(new Vector3(q.x, y, q.y)); }
            float s0 = along - width * 0.5f, s1 = along + width * 0.5f;
            var pts = new[] { P(s0, y0), P(s1, y0), P(s1, y0 + height), P(s0, y0 + height), P(s0, y0) };
            Handles.color = why == null ? new Color(0.3f, 1f, 0.45f, 1f) : new Color(1f, 0.3f, 0.25f, 1f);
            Handles.DrawAAPolyLine(3f, pts);
            Handles.Label(pts[3], why == null ? $" {Units.Length(width)} × {Units.Length(height)}" : " " + why, EditorStyles.whiteMiniLabel);
        }

        /// <summary>The opening, one Undo step; <paramref name="setup"/> sets the rest of it (shape, trim, sill...). None when refused.</summary>
        public static PartId Place(PlanHover h, OpeningKind kind, float along, float width, float height, float bottom, Func<PlanOpening, PlanOpening> setup = null)
        {
            var d = h.data;
            var id = PartId.None;
            string label = kind == OpeningKind.Door ? "Place Door" : kind == OpeningKind.Niche ? "Place Niche" : "Place Window";
            bool back = h.back;
            int wall = h.wall, edge = h.edge;
            Undo.IncrementCurrentGroup();
            bool ok = PlanEdits.Edit(d, label, q =>
            {
                var w = q.walls[wall];
                id = BuildingPlanOps.AddOpening(q, w.id, w.corners[edge].edge, along, width, height, bottom, kind);
                if (id.IsNone) return false;
                int i = q.openings.Count - 1;
                var o = q.openings[i];
                o.faceBack = back;
                if (setup != null) o = setup(o);
                q.openings[i] = o;
                return true;
            });
            if (!ok) return PartId.None;
            PlanMeshes.Build(d);
            DirectEdit.SelectId(d, id);
            return id;
        }

        /// <summary>A 2.x opening's settings (a Library window or door, a dropped prefab) on a new 3.0 opening.</summary>
        public static PlanOpening From(BuilderOpening src, PlanOpening o)
        {
            o.shape = src.shape;
            o.archRise = src.archRise;
            o.jambMaterial = src.jambMaterial;
            o.trim = src.trim;
            o.trimSides = src.trimSides;
            o.trimWidth = src.trimWidth;
            o.trimDepth = src.trimDepth;
            o.trimMaterial = src.trimMaterial;
            o.sill = src.sill && src.kind == OpeningKind.Window;
            o.sillDepth = src.sillDepth;
            o.sillOverhang = src.sillOverhang;
            o.sillThickness = src.sillThickness;
            return o;
        }

        /// <summary>A saved opening style's settings on a new 3.0 opening.</summary>
        public static PlanOpening From(OpeningStyle s, PlanOpening o)
        {
            o.shape = s.shape;
            o.archRise = s.archRise;
            o.jambMaterial = s.jambMaterial;
            o.trim = s.trim;
            o.trimSides = s.trimSides;
            o.trimWidth = s.trimWidth;
            o.trimDepth = s.trimDepth;
            o.trimMaterial = s.trimMaterial;
            o.sill = s.sill && s.kind == OpeningKind.Window;
            o.sillDepth = s.sillDepth;
            o.sillOverhang = s.sillOverhang;
            o.sillThickness = s.sillThickness;
            return o;
        }
    }
}
