using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.5: spiral stairs on 3.0 buildings (2.43's Spiral Stairs): their turn either way, the level they climb to, stairwells
    /// from their steps, railings that follow them (outside, inside), their collider walked by a 1.80 m capsule.
    /// </summary>
    public class PlanSpiralStairsTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        static Vector3[] Vertices(System.Action<MeshBuilder> build)
        {
            var mb = new MeshBuilder();
            build(mb);
            var mesh = mb.ToMesh("t", null, false);
            var v = mesh.vertices;
            Object.DestroyImmediate(mesh);
            return v;
        }

        static Vector3[] StairsVertices(BuildingPlan p, PartId id) => Vertices(mb => PlanGeometry.MeshStairs(mb, p, BuildingPlanOps.Stairs(p, id)));

        static Vector3[] RailingVertices(BuildingPlan p, PlanRailing rl) => Vertices(mb =>
        {
            var spec = PlanGeometry.Railing(p, rl, out var turn, out var at);
            PlanGeometry.MeshRailing(mb, spec, turn, at);
        });

        // every vertex of a within tol of one of b
        static float Farthest(Vector3[] a, Vector3[] b)
        {
            float worst = 0f;
            foreach (var x in a)
            {
                float best = float.MaxValue;
                foreach (var y in b) best = Mathf.Min(best, (x - y).sqrMagnitude);
                worst = Mathf.Max(worst, Mathf.Sqrt(best));
            }
            return worst;
        }

        PartId Spiral(BuildingData d, Vector2 at, float turn, bool clockwise, int toLevel = 1)
        {
            var id = DirectEdit.AddSpiralStairs(d, d.Plan.levels[0].id, at);
            Assert.IsFalse(id.IsNone);
            var to = d.Plan.levels[toLevel].id;
            Assert.IsTrue(PlanFields.Commit(d, "Spiral", q =>
            {
                var s = BuildingPlanOps.Stairs(q, id);
                s.spiral.totalAngle = turn; s.spiral.clockwise = clockwise; s.toLevel = to;
                foreach (var rl in q.railings) if (rl.stairs == id) rl.side = PlanGeometry.SpiralSide(s, true);
            }));
            return id;
        }

        [Test]
        public void Turns180To720_EitherWay_TheirStepsClimbToTheLevel_TheFirstOnItsSide_TheLastAtTheTurn()
        {
            var d = PlanStairsTests.House(made, 400f, 8f, 8f, 2);
            var axis = new Vector2(4f, 4f);
            var id = Spiral(d, axis, 360f, false);
            foreach (float turn in new[] { 180f, 270f, 360f, 540f, 720f })
                foreach (bool cw in new[] { false, true })
                {
                    string name = $"{turn}° {(cw ? "clockwise" : "anticlockwise")}";
                    Assert.IsTrue(PlanFields.Commit(d, "Turn", q => { var s = BuildingPlanOps.Stairs(q, id); s.spiral.totalAngle = turn; s.spiral.clockwise = cw; }), name);
                    var st = BuildingPlanOps.Stairs(d.Plan, id);
                    var spec = PlanGeometry.Spiral(d.Plan, st);
                    Assert.AreEqual(3f, spec.rise, 1e-4f, name + ": up to the next level");
                    int n = SpiralMesher.Steps(spec);
                    Assert.AreEqual(16, n, name);
                    // the steps' vertices only (off the axis, where the post is)
                    var steps = StairsVertices(d.Plan, id).Where(v => new Vector2(v.x - axis.x, v.z - axis.y).magnitude > 0.15f).ToArray();
                    Assert.AreEqual(3f, steps.Max(v => v.y), 1e-4f, name + ": the top step at the level above");
                    float riser = 3f / n;
                    Vector2 Mid(float top) { var at = steps.Where(v => Mathf.Abs(v.y - top) < 1e-4f).ToArray(); return new Vector2(at.Average(v => v.x) - axis.x, at.Average(v => v.z) - axis.y); }
                    var first = Mid(riser);
                    Assert.AreEqual(cw ? 1f : -1f, Mathf.Sign(first.x), name + ": the first step turns its way from the stairs' forward");
                    var last = Mid(3f);
                    float angle = Mathf.Atan2(cw ? last.x : -last.x, last.y) * Mathf.Rad2Deg;
                    float want = Mathf.Repeat(turn - turn / n * 0.5f + 180f, 360f) - 180f;
                    Assert.AreEqual(0f, Mathf.DeltaAngle(want, angle), 3f, name + ": the last step at the turn");
                    // more than a turn in 3 m: too little headroom under the turn above, said
                    bool low = turn > 360f;
                    Assert.AreEqual(low, PlanGeometry.SpiralWalk(d.Plan, st).Any(w => w.Contains("headroom")), name);
                }
        }

        [Test]
        public void TwoTurnsOverTwoLevels_ACapsule_1_80By0_30_WalksUpTheRampEitherWay_ThroughBothFloors()
        {
            foreach (bool cw in new[] { false, true })
            {
                var d = PlanStairsTests.House(made, cw ? 440f : 420f, 8f, 8f, 3);
                Assert.IsTrue(PlanFields.Commit(d, "Colliders", q => q.colliders = PartCollider.Simple));
                var axis = new Vector2(4f, 4f);
                var id = Spiral(d, axis, 720f, cw, 2);
                var st = BuildingPlanOps.Stairs(d.Plan, id);
                var spec = PlanGeometry.Spiral(d.Plan, st);
                Assert.AreEqual(6f, spec.rise, 1e-4f);
                Assert.IsEmpty(PlanGeometry.SpiralWalk(d.Plan, st), "walkable");
                Assert.AreEqual(SpiralCollider.Ramp, st.spiral.collider, "a ramp by default");
                PlanMeshes.Build(d);
                Physics.SyncTransforms();
                var origin = d.transform.TransformPoint(PlanGeometry.StairsOrigin(d.Plan, st));
                float rMid = (spec.columnRadius + spec.radius) * 0.5f, total = 720f;
                // resting on the slope (41° at the middle of the steps): its lower sphere's middle 0.29 / cos(slope) over it
                float slope = Mathf.Atan(spec.rise / (total * Mathf.Deg2Rad * rMid));
                float lift = 0.29f / Mathf.Cos(slope) + 0.02f;
                int checkedAt = 0;
                for (float a = 15f; a <= total - 45f; a += 5f)
                {
                    float rad = a * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Sin(rad) * (cw ? 1f : -1f), 0f, Mathf.Cos(rad));
                    var foot = origin + dir * rMid + Vector3.up * (spec.rise * a / total);
                    var low = foot + Vector3.up * lift;
                    var high = low + Vector3.up * (1.8f - 0.6f);
                    var hits = Physics.OverlapCapsule(low, high, 0.29f, ~0, QueryTriggerInteraction.Ignore);
                    Assert.IsEmpty(hits, $"{(cw ? "clockwise" : "anticlockwise")} at {a}°: the capsule meets {string.Join(", ", hits.Select(h => h.name))}");
                    checkedAt++;
                }
                Assert.Greater(checkedAt, 100);
                // and it stands on the ramp: a ray down from the capsule finds it under its feet
                Assert.IsTrue(Physics.Raycast(origin + Vector3.back * rMid + Vector3.up * 2f, Vector3.down, out var hit, 3f), "half a turn round: behind the axis");
                Assert.AreEqual(spec.rise * 0.25f, hit.point.y - origin.y, 0.05f, "the ramp at a quarter of the way up");
            }
        }

        [Test]
        public void TheFloorAbove_OpensOverTheStepsWithTooLittleHeadroom_OrInACircle()
        {
            var d = PlanStairsTests.House(made, 460f, 8f, 8f, 2);
            var axis = new Vector2(4f, 4f);
            var id = Spiral(d, axis, 360f, false);
            int upper = d.Plan.floors.FindIndex(f => f.level == d.Plan.levels[1].id);
            List<Node2> Well() { var w = PlanGeometry.Floor(d.Plan, upper).wells; Assert.AreEqual(1, w.Count); return w[0]; }
            Vector2 At(float degrees, float r) { float a = degrees * Mathf.Deg2Rad; return axis + new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * r; }
            var well = Well();
            Assert.IsTrue(Shapes.PointInPolygon(At(250f, 0.6f), well), "open over the high steps");
            Assert.IsTrue(Shapes.PointInPolygon(At(355f, 0.9f), well), "up to where they arrive");
            Assert.IsFalse(Shapes.PointInPolygon(At(20f, 0.6f), well), "closed over the low steps (headroom enough)");
            Assert.IsTrue(PlanFields.Commit(d, "Circle", q => BuildingPlanOps.Stairs(q, id).spiral.circularWell = true));
            well = Well();
            Assert.IsTrue(Shapes.PointInPolygon(At(20f, 0.6f), well), "a whole circle");
            Assert.IsFalse(Shapes.PointInPolygon(axis + new Vector2(1.3f, 0f), well), "of the stairs' size and the margin only");
        }

        [Test]
        public void TheOuterRailing_FollowsTheSteps_DetachedItKeepsItsPlace_AnInnerOneIsAdded()
        {
            var d = PlanStairsTests.House(made, 480f, 8f, 8f, 2);
            var axis = new Vector2(4f, 4f);
            var id = Spiral(d, axis, 270f, true);
            var rl = d.Plan.railings.Single(r => r.stairs == id);
            var st = BuildingPlanOps.Stairs(d.Plan, id);
            Assert.IsTrue(PlanGeometry.SpiralOuter(st, rl.side));
            var before = RailingVertices(d.Plan, rl);
            float outer = before.Max(v => new Vector2(v.x - axis.x, v.z - axis.y).magnitude);
            Assert.Greater(outer, 0.9f, "round the outside");
            Assert.Less(outer, 1.01f);
            Assert.AreEqual(3f + 1f, before.Max(v => v.y), 0.1f, "as high over the top step as it is tall");

            Assert.IsNull(DirectEdit.DetachRailing(d, rl.id));
            var off = d.Plan.railings.Single(r => r.id == rl.id);
            Assert.IsTrue(off.stairs.IsNone && off.smooth);
            var after = RailingVertices(d.Plan, off);
            Assert.Less(Farthest(after, before), 1e-3f, "where it was");
            Assert.Less(Farthest(before, after), 1e-3f);

            // an inner one, round the post
            var added = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Inner", q => added = BuildingPlanOps.AddRailing(q, st.level, null, false, id, PlanGeometry.SpiralSide(BuildingPlanOps.Stairs(q, id), false))));
            var inner = RailingVertices(d.Plan, d.Plan.railings.Single(r => r.id == added));
            Assert.Less(inner.Min(v => new Vector2(v.x - axis.x, v.z - axis.y).magnitude), 0.3f, "round the post");
        }

        [Test]
        public void Mirrored_ByAnArray_TheCopyTurnsTheOtherWay_ItsRailingStillOutside()
        {
            var d = PlanStairsTests.House(made, 500f, 8f, 8f, 2);
            var id = Spiral(d, new Vector2(2f, 4f), 270f, false);
            Assert.IsTrue(PlanFields.Commit(d, "Start", q => BuildingPlanOps.Stairs(q, id).spiral.startAngle = 30f));
            var arr = PlanInspector.MakeArray(d, id, ArrayType.Mirror);
            Assert.IsTrue(PlanFields.Commit(d, "Mirror", q => { var a = BuildingPlanOps.Array(q, arr); a.mirrorPoint = new Vector3(4f, 0f, 0f); a.mirrorNormal = Vector3.right; }));
            var r = PlanArrays.Resolved(d);
            var copy = r.stairs.Single(s => s.id == PartId.Derive(arr, id, 1, 0));
            Assert.IsTrue(copy.spiral.clockwise);
            var src = StairsVertices(r, id).Select(v => new Vector3(8f - v.x, v.y, v.z)).ToArray();
            var mine = StairsVertices(r, copy.id);
            Assert.Less(Farthest(mine, src), 1e-3f, "the mirror image");
            var crail = r.railings.Single(x => x.stairs == copy.id);
            Assert.IsTrue(PlanGeometry.SpiralOuter(copy, crail.side), "outside still");
        }

        [Test]
        public void WrongSizes_AreRefused_WithWhy_TheLevelsHeight_IsFollowed_UndoAndRedo()
        {
            var d = PlanStairsTests.House(made, 520f, 8f, 8f, 2);
            var id = Spiral(d, new Vector2(4f, 4f), 360f, false);
            var problems = new List<string>();
            var bad = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
            BuildingPlanOps.Stairs(bad, id).spiral.outerRadius = 0.25f;
            Assert.IsFalse(BuildingPlanOps.Validate(bad, problems));
            StringAssert.Contains("40 cm", string.Join("\n", problems));
            problems.Clear();
            var narrow = BuildingPlanOps.Stairs(bad, id);
            narrow.spiral.outerRadius = 0.6f; narrow.spiral.innerRadius = 0.5f; narrow.spiral.postRadius = 0.1f;
            Assert.IsFalse(BuildingPlanOps.Validate(bad, problems));
            StringAssert.Contains("20 cm", string.Join("\n", problems));
            LogAssertAny();
            Assert.IsFalse(PlanFields.Commit(d, "Too Small", q => BuildingPlanOps.Stairs(q, id).spiral.outerRadius = 0.25f), "refused");
            Assert.AreEqual(1f, BuildingPlanOps.Stairs(d.Plan, id).spiral.outerRadius, "unchanged");

            var l0 = d.Plan.levels[0].id;
            Assert.IsTrue(PlanFields.Commit(d, "Taller", q => BuildingPlanOps.SetLevelHeight(q, l0, 3.5f)));
            Assert.AreEqual(3.5f, PlanGeometry.Spiral(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)).rise, 1e-4f, "up to the level, moved");

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Turn", q => BuildingPlanOps.Stairs(q, id).spiral.totalAngle = 540f));
            Undo.PerformUndo();
            Assert.AreEqual(360f, BuildingPlanOps.Stairs(d.Plan, id).spiral.totalAngle);
            Undo.PerformRedo();
            Assert.AreEqual(540f, BuildingPlanOps.Stairs(d.Plan, id).spiral.totalAngle);
        }

        // a refused edit may log why
        static void LogAssertAny() => UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;

        [Test]
        public void TheBuildingsCollidersOff_TheyMakeNone()
        {
            var d = PlanStairsTests.House(made, 540f, 8f, 8f, 2);
            Spiral(d, new Vector2(4f, 4f), 360f, false);
            Assert.AreEqual(SpiralCollider.Ramp, d.Plan.stairs[0].spiral.collider, "a ramp by default");
            Assert.IsTrue(PlanFields.Commit(d, "No Colliders", q => q.colliders = PartCollider.None));
            Assert.AreEqual(0, d.GetComponentsInChildren<Collider>(true).Length);
            Assert.IsTrue(PlanFields.Commit(d, "Simple Colliders", q => q.colliders = PartCollider.Simple));
            Assert.IsNotNull(d.transform.Find(PlanColliders.HolderName + "/Roofs and Stairs"));
        }
    }
}
