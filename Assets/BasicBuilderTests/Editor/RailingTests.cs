using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class RailingTests
    {
        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        Mesh Build(RailingSpec spec, out RailingMesher.Result res)
        {
            var mb = new MeshBuilder();
            res = RailingMesher.Build(mb, spec);
            var m = mb.ToMesh("Railing", null, false);
            created.Add(m);
            return m;
        }

        static RailingSpec Straight(float length, RailingInfill infill = RailingInfill.Balusters) => new RailingSpec
        {
            path = RailingMesher.FromPlan(new[] { new PlanPoint(0f, 0f), new PlanPoint(length, 0f) }, false),
            infill = infill,
        };

        static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 10000f);

        /// <summary>Each edge is used as often in one direction as in the other (a union of closed solids).</summary>
        static void AssertClosed(Mesh m)
        {
            var v = m.vertices; var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = (Key(v[t[i + j]]), Key(v[t[i + (j + 1) % 3]]));
                    if (k.Item1 == k.Item2) continue;
                    directed[k] = directed.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            foreach (var kv in directed)
            {
                directed.TryGetValue((kv.Key.Item2, kv.Key.Item1), out int back);
                Assert.AreEqual(kv.Value, back, $"open edge {(Vector3)kv.Key.Item1 / 10000f} - {(Vector3)kv.Key.Item2 / 10000f}");
            }
        }

        static void AssertNormalsMatchWinding(Mesh m, float minDot)
        {
            var v = m.vertices; var n = m.normals; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (c.sqrMagnitude < 1e-14f) continue;
                for (int j = 0; j < 3; j++)
                    Assert.Greater(Vector3.Dot(c.normalized, n[t[i + j]]), minDot, $"triangle {i / 3} at {v[t[i]]}");
            }
        }

        static void AssertNotMirrored(Mesh m, string what)
        {
            var v = m.vertices; var uv = m.uv; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector2 a = uv[t[i]], b = uv[t[i + 1]], c = uv[t[i + 2]];
                float signed = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                Assert.LessOrEqual(signed, 1e-6f, $"{what}: mirrored texture on the triangle at {v[t[i]]}");
            }
        }

        // ------------------------------------------------------------------ plan railings

        [Test]
        public void EveryInfillAndShape_IsClosedAndNotMirrored([Values(0, 1, 2, 3)] int infill, [Values(0, 1)] int shape)
        {
            var spec = new RailingSpec
            {
                // an L with one rounded and one sharp corner
                path = RailingMesher.FromPlan(new[] { new PlanPoint(0f, 0f), new PlanPoint(3f, 0f, 0.8f, 8), new PlanPoint(3f, 3f), new PlanPoint(5f, 3f) }, false),
                infill = (RailingInfill)infill,
                railShape = (RailingShape)shape,
                balusterShape = (RailingShape)shape,
            };
            var m = Build(spec, out var res);
            AssertClosed(m);
            AssertNormalsMatchWinding(m, 0.3f);
            AssertNotMirrored(m, $"{(RailingInfill)infill} {(RailingShape)shape}");
            Assert.AreEqual(1f, m.bounds.max.y, 1e-3f, "the handrail's top is the railing's height");
            Assert.Greater(res.quads, 2 * res.triangles, "mostly quads (round caps keep a few triangles)");
        }

        [Test]
        public void Posts_StandOnCorners_AndFillLongRuns()
        {
            var spec = Straight(3f);
            spec.postSpacing = 1.5f;
            Build(spec, out var res);
            Assert.AreEqual(3, res.posts, "both ends and the middle");
            spec.postSpacing = 1.4f;
            Build(spec, out res);
            Assert.AreEqual(4, res.posts);
        }

        [Test]
        public void Balusters_LeaveNoGapWiderThanAsked()
        {
            var spec = Straight(1.5f);
            spec.balusterGap = 0.1f;
            spec.balusterSize = 0.03f;
            spec.postSize = 0.08f;
            Build(spec, out var res);
            // 1.5 m minus one post: 1.42 m clear; n balusters leave n + 1 gaps
            int n = res.balusters;
            float gap = (1.5f - 0.08f - n * 0.03f) / (n + 1);
            Assert.LessOrEqual(gap, 0.1f + 1e-4f);
            float gapWithOneLess = (1.5f - 0.08f - (n - 1) * 0.03f) / n;
            Assert.Greater(gapWithOneLess, 0.1f, "not more balusters than needed");
        }

        [Test]
        public void ClosedRailing_HasNoEnds()
        {
            var spec = new RailingSpec
            {
                path = RailingMesher.FromPlan(new[] { new PlanPoint(0f, 0f), new PlanPoint(4f, 0f), new PlanPoint(4f, 3f), new PlanPoint(0f, 3f) }, true),
                closed = true,
                postSpacing = 2f,
            };
            var m = Build(spec, out var res);
            AssertClosed(m);
            Assert.AreEqual(8, res.posts, "4 corners and the middle of each side");
            Assert.AreEqual(14f, res.length, 1e-4f);
        }

        // ------------------------------------------------------------------ stairs

        static StairSpec Stairs(StairPreset preset) => new StairSpec { modules = StairOps.Modules(preset), rise = 3f, width = 1f, going = 0.28f };

        [Test]
        public void StairRailing_FollowsTheNosings()
        {
            var s = Stairs(StairPreset.Straight);
            var lay = StairMesher.Plan(s);
            var path = RailingMesher.FromStairs(s, RailingSide.Right, 0.05f);
            Assert.AreEqual(3, path.Count);
            Assert.AreEqual(new Vector3(0.45f, lay.riser, 0f), path[0].p, "on the first nosing, 5 cm in from the right edge");
            Assert.IsTrue(path[0].pitch);
            Assert.AreEqual(3f, path[1].p.y, 1e-4f, "the last nosing");
            Assert.AreEqual(16 * 0.28f, path[1].p.z, 1e-4f);
            Assert.AreEqual(17 * 0.28f, path[2].p.z, 1e-4f, "then level to the top edge");
            var spec = new RailingSpec { path = path, going = s.going };
            var m = Build(spec, out _);
            AssertClosed(m);
            Assert.AreEqual(4f, m.bounds.max.y, 1e-3f);
        }

        [Test]
        public void StairRailing_GoesAroundTheOuterSideOfALanding()
        {
            var s = Stairs(StairPreset.UShape);
            var outer = RailingMesher.FromStairs(s, RailingSide.Right, 0.05f); // a left U-turn: right is outside
            var inner = RailingMesher.FromStairs(s, RailingSide.Left, 0.05f);
            var lay = StairMesher.Plan(s);
            float landing = lay.modules[1].y0;
            Assert.GreaterOrEqual(outer.Count(n => Mathf.Abs(n.p.y - landing) < 1e-4f), 4, "the landing's corners and the run up to the next flight");
            Assert.Less(inner.Count, outer.Count, "the inner side cuts across");
            // the rail never doubles back on itself in height
            for (int i = 1; i < outer.Count; i++) Assert.GreaterOrEqual(outer[i].p.y, outer[i - 1].p.y - 1e-4f);
            var m = Build(new RailingSpec { path = outer, going = s.going }, out _);
            AssertClosed(m);
        }

        // ------------------------------------------------------------------ component

        [Test]
        public void StairRailing_FollowsItsStairs_AndBakes()
        {
            var st = StairOps.Create(StairPreset.LShape, null, Vector3.zero);
            created.Add(st.gameObject);
            st.autoRise = false;
            st.rise = 2.8f;
            BuilderSystem.Refresh(st, true);
            var rl = RailingOps.ForStairs(st, RailingSide.Right);
            Assert.AreSame(st.transform, rl.transform.parent);
            float before = rl.GetComponent<MeshFilter>().sharedMesh.bounds.max.x;
            Assert.IsFalse(BuilderSystem.Refresh(rl), "nothing changed: no rebuild");

            st.width = 1.4f;
            BuilderSystem.Refresh(st);
            Assert.IsTrue(BuilderSystem.Refresh(rl), "the stairs changed: the railing follows");
            Assert.Greater(rl.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, before + 0.15f);

            var go = rl.gameObject;
            Assert.AreEqual(2, BakeOps.Bake(new[] { st.gameObject }), "stairs and railing");
            Assert.IsNull(go.GetComponent<BuilderRailing>());
            StringAssert.StartsWith("Baked", go.GetComponent<MeshFilter>().sharedMesh.name);
        }

        [Test]
        public void RailingAlongAFloor_StaysInside()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, null);
            created.Add(f.gameObject);
            var rl = RailingOps.AlongFloor(f, 0.05f);
            created.Add(rl.gameObject);
            Assert.IsTrue(rl.closed);
            var b = rl.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.GreaterOrEqual(b.min.x, 0f - 1e-4f);
            Assert.LessOrEqual(b.max.x, 4f + 1e-4f);
            Assert.AreEqual(0f, b.min.y, 1e-4f, "stands on the floor's top");
        }
    }
}
