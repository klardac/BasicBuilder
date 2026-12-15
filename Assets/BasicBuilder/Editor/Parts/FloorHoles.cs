using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The holes of a floor, in its local plan (x, z): its <see cref="BuilderFloorHole"/> children, and stairwells for
    /// the stairs that arrive at it (cut where a tread would have less than the headroom under the slab).
    /// </summary>
    internal static class FloorHoles
    {
        public sealed class Hole
        {
            public List<Node2> outline;
            public string name;
            /// <summary>The boolean cutter this hole comes from (if the slab refuses it, the cutter cuts with a boolean).</summary>
            public BuilderBooleanCutter cutter;
        }

        // while a refresh runs: each building's stairs, found once for all its floors (stairs do not come or go meanwhile)
        static Dictionary<(Building, System.Type), Component[]> passStairs;

        /// <summary>Starts keeping the stairs for a refresh; false when one is already running (that one ends it).</summary>
        internal static bool BeginPass()
        {
            if (passStairs != null) return false;
            passStairs = new Dictionary<(Building, System.Type), Component[]>();
            return true;
        }

        internal static void EndPass() => passStairs = null;

        /// <summary>The stairs of a kind in a building (null: in the open scenes or prefab), kept for the pass.</summary>
        static T[] StairsIn<T>(Building building) where T : Component
        {
            if (passStairs != null && passStairs.TryGetValue((building, typeof(T)), out var kept)) return (T[])kept;
            T[] found = building != null ? building.GetComponentsInChildren<T>() : StageUtility.GetCurrentStageHandle().FindComponentsOfType<T>();
            if (passStairs != null) passStairs[(building, typeof(T))] = found;
            return found;
        }

        public static List<Hole> Collect(BuilderFloor f, float thickness) => Collect(f, thickness, out _, out _);

        /// <summary>
        /// The holes, with the cutters that touch the floor: a cutter that goes straight down through the slab is a
        /// hole (<paramref name="cutters"/>), any other is cut with a boolean afterwards (<paramref name="booleans"/>).
        /// </summary>
        public static List<Hole> Collect(BuilderFloor f, float thickness, out List<BuilderBooleanCutter> cutters, out List<BuilderBooleanCutter> booleans)
        {
            var holes = new List<Hole>();
            cutters = BooleanOps.Touching(BooleanOps.PartBounds(f), CutterTargets.Floors);
            booleans = new List<BuilderBooleanCutter>();
            foreach (var c in cutters)
            {
                List<Node2> outline = null;
                var outcome = c.mode == CutterMode.Boolean ? CutterWeave.Outcome.Boolean
                    : CutterWeave.ForFloor(c, f, f.topOffset - thickness, f.topOffset, out outline);
                if (outcome == CutterWeave.Outcome.Woven) holes.Add(new Hole { outline = outline, name = c.name, cutter = c });
                else if (outcome == CutterWeave.Outcome.Boolean) booleans.Add(c);
                BuilderSystem.ReportCut(c, f, outcome == CutterWeave.Outcome.Nothing ? "does not reach a face" : outcome.ToString().ToLowerInvariant());
            }
            var ft = f.transform;
            foreach (var h in f.GetComponentsInChildren<BuilderFloorHole>())
            {
                if (!h.isActiveAndEnabled || h.Floor != f) continue;
                var ht = h.transform;
                Vector2 P(float x, float z)
                {
                    Vector3 l = ft.InverseTransformPoint(ht.TransformPoint(new Vector3(x, 0f, z)));
                    return new Vector2(l.x, l.z);
                }
                float w = Mathf.Max(0.05f, h.width) * 0.5f, d = Mathf.Max(0.05f, h.depth) * 0.5f;
                var rect = new List<Node2> { new Node2(P(w, -d)), new Node2(P(w, d)), new Node2(P(-w, d)), new Node2(P(-w, -d)) };
                float r = Mathf.Clamp(h.cornerRadius, 0f, Mathf.Min(w, d));
                if (r > 1e-4f)
                {
                    int seg = Mathf.Max(1, h.cornerSegments);
                    rect = Polyline.RoundCorners(Polyline.EnsureCounterClockwise(rect), true, new[] { r, r, r, r }, new[] { seg, seg, seg, seg });
                }
                holes.Add(new Hole { outline = rect, name = h.name });
            }
            if (f.stairwells) AddStairwells(f, thickness, holes);
            return holes;
        }

        static void AddSpiralWells(BuilderFloor f, Building building, float floorTop, List<Hole> holes)
        {
            var ft = f.transform;
            foreach (var st in StairsIn<BuilderSpiralStairs>(building))
            {
                if (!st.isActiveAndEnabled || building != null && st.GetComponentInParent<Building>() != building) continue;
                var spec = BuilderSystem.Describe(st);
                var stt = st.transform;
                if (Mathf.Abs(stt.TransformPoint(new Vector3(0f, spec.rise, 0f)).y - floorTop) > 0.06f) continue;
                // a round well a little wider than the steps
                float r = spec.radius + Mathf.Max(0f, f.stairwellMargin);
                var circle = new List<Node2>();
                const int seg = 24;
                for (int i = 0; i < seg; i++)
                {
                    float a = 2f * Mathf.PI * i / seg;
                    Vector3 l = ft.InverseTransformPoint(stt.TransformPoint(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r)));
                    circle.Add(new Node2(new Vector2(l.x, l.z), false));
                }
                if (!Overlaps(circle, PlanOps.ToNodes(f.points, true))) continue;
                holes.Add(new Hole { name = "Stairwell (" + st.name + ")", outline = circle });
            }
        }

        static void AddStairwells(BuilderFloor f, float thickness, List<Hole> holes)
        {
            AddSpiralWells(f, f.GetComponentInParent<Building>(), f.transform.TransformPoint(new Vector3(0f, f.topOffset, 0f)).y, holes);
            var ft = f.transform;
            var building = f.GetComponentInParent<Building>();
            float floorTop = ft.TransformPoint(new Vector3(0f, f.topOffset, 0f)).y;
            foreach (var st in StairsIn<BuilderStairs>(building))
            {
                if (!st.isActiveAndEnabled || building != null && st.GetComponentInParent<Building>() != building) continue;
                var spec = BuilderSystem.Describe(st);
                var stt = st.transform;
                if (Mathf.Abs(stt.TransformPoint(new Vector3(0f, spec.rise, 0f)).y - floorTop) > 0.06f) continue; // they do not arrive here
                var lay = StairMesher.Plan(spec);
                float need = spec.rise - thickness - Mathf.Max(1.5f, f.headroom); // a tread above this has too little headroom
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
                bool any = false;
                void Take(StairMesher.Placed pl, float along0, float along1)
                {
                    foreach (float a in new[] { along0, along1 })
                        foreach (float c in new[] { pl.acrossMin, pl.acrossMax })
                        {
                            Vector3 p = pl.Point(a, c, 0f);
                            min = Vector2.Min(min, new Vector2(p.x, p.z));
                            max = Vector2.Max(max, new Vector2(p.x, p.z));
                            any = true;
                        }
                }
                foreach (var pl in lay.modules)
                {
                    if (pl.kind == StairModuleKind.Landing) { if (pl.y0 > need) Take(pl, 0f, pl.length); continue; }
                    for (int k = 1; k <= pl.steps; k++)
                        if (pl.y0 + k * lay.riser > need)
                        {
                            Take(pl, (k - 1) * spec.going - spec.nosing, pl.length);
                            break;
                        }
                }
                if (!any) continue;
                // a margin on every side but the one the stairs arrive at (that edge is the floor's own edge)
                float m = Mathf.Max(0f, f.stairwellMargin);
                Vector3 e = lay.endDir;
                if (!(e.x > 0.5f)) max.x += m;
                if (!(e.x < -0.5f)) min.x -= m;
                if (!(e.z > 0.5f)) max.y += m;
                if (!(e.z < -0.5f)) min.y -= m;
                Vector2 Local(float x, float z)
                {
                    Vector3 l = ft.InverseTransformPoint(stt.TransformPoint(new Vector3(x, 0f, z)));
                    return new Vector2(l.x, l.z);
                }
                var well = new List<Node2>
                {
                    new Node2(Local(max.x, min.y)), new Node2(Local(max.x, max.y)), new Node2(Local(min.x, max.y)), new Node2(Local(min.x, min.y)),
                };
                if (!Overlaps(well, PlanOps.ToNodes(f.points, true))) continue; // stairs beside this floor: no well
                holes.Add(new Hole { name = "Stairwell (" + st.name + ")", outline = well });
            }
        }

        /// <summary>The two outlines share some area (a corner of one inside the other).</summary>
        static bool Overlaps(List<Node2> a, List<Node2> b)
        {
            foreach (var n in a) if (Shapes.PointInPolygon(n.p, b)) return true;
            foreach (var n in b) if (Shapes.PointInPolygon(n.p, a)) return true;
            return false;
        }
    }
}
