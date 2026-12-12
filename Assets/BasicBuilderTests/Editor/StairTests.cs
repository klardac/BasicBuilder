using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class StairTests
    {
        readonly List<Object> created = new List<Object>();
        Building building;

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
            if (building != null) Object.DestroyImmediate(building.gameObject);
        }

        Mesh Build(StairSpec spec, out StairMesher.Result res, bool ramp = false)
        {
            var mb = new MeshBuilder();
            res = StairMesher.Build(mb, spec, ramp);
            var m = mb.ToMesh("Stairs", null, false);
            created.Add(m);
            return m;
        }

        static StairSpec Spec(StairPreset preset, StairStyle style = StairStyle.Solid) => new StairSpec
        {
            modules = StairOps.Modules(preset), rise = 3f, width = 1f, going = 0.28f, style = style,
        };

        // ------------------------------------------------------------------ helpers

        static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 10000f);

        /// <summary>
        /// Every edge is used as often in one direction as in the other: a union of closed solids (modules touch
        /// each other, so an edge may be shared by more than two faces).
        /// </summary>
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

        static void AssertWatertight(Mesh m)
        {
            var v = m.vertices; var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = (Key(v[t[i + j]]), Key(v[t[i + (j + 1) % 3]]));
                    directed[k] = directed.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            foreach (var kv in directed)
            {
                Assert.AreEqual(1, kv.Value, $"edge {kv.Key} used {kv.Value} times in one direction");
                Assert.IsTrue(directed.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"open edge {(Vector3)kv.Key.Item1 / 10000f} - {(Vector3)kv.Key.Item2 / 10000f}");
            }
        }

        static void AssertNormalsMatchWinding(Mesh m)
        {
            var v = m.vertices; var n = m.normals; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (c.sqrMagnitude < 1e-14f) continue;
                for (int j = 0; j < 3; j++)
                    Assert.Greater(Vector3.Dot(c.normalized, n[t[i + j]]), 0.99f, $"triangle {i / 3} at {v[t[i]]}");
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

        // ------------------------------------------------------------------ mesh

        [Test]
        public void EveryLayoutAndStyle_IsClosedOutwardAndNotMirrored([Values(0, 1, 2)] int layout, [Values(0, 1)] int style)
        {
            var spec = Spec((StairPreset)layout, (StairStyle)style);
            var m = Build(spec, out var res);
            if (layout == 0) AssertWatertight(m); // one module: one closed solid
            else AssertClosed(m);
            AssertNormalsMatchWinding(m);
            AssertNotMirrored(m, $"{(StairPreset)layout} {(StairStyle)style}");
            if ((StairStyle)style == StairStyle.Solid) Assert.AreEqual(0, res.triangles, "solid stairs are all quads, sides included");
            else Assert.Greater(res.quads, 3 * res.triangles, "mostly quads (a slab's sides keep a triangle tooth per step)");
            Assert.AreEqual(3f, m.bounds.max.y, 1e-4f, "the top step reaches the rise");
            Assert.GreaterOrEqual(m.bounds.min.y, -1e-4f);
        }

        [Test]
        public void Ramp_IsClosed()
        {
            foreach (var preset in new[] { StairPreset.Straight, StairPreset.UShape })
            {
                var m = Build(Spec(preset), out var res, true);
                AssertClosed(m);
                AssertNormalsMatchWinding(m);
                Assert.AreEqual(3f, m.bounds.max.y, 1e-4f);
            }
        }

        [Test]
        public void Risers_AreEven_AndShareTheRise()
        {
            var spec = Spec(StairPreset.Straight);
            spec.nosing = 0f;
            var m = Build(spec, out var res);
            Assert.AreEqual(17, res.layout.totalSteps, "3 m at about 17.5 cm");
            float r = 3f / 17f;
            Assert.AreEqual(r, res.layout.riser, 1e-5f);
            // the treads: faces looking up, one height per step
            var v = m.vertices; var n = m.normals;
            var heights = new SortedSet<int>();
            for (int i = 0; i < v.Length; i++)
                if (n[i].y > 0.99f) heights.Add(Mathf.RoundToInt(v[i].y * 1000f));
            Assert.AreEqual(17, heights.Count);
            int k = 1;
            foreach (int h in heights) Assert.AreEqual(k++ * r, h / 1000f, 1e-3f);
            Assert.AreEqual(17 * 0.28f, m.bounds.size.z, 1e-3f, "17 treads of 28 cm");
        }

        [Test]
        public void AutoSteps_SplitsTheStepsBetweenFlights()
        {
            var spec = Spec(StairPreset.LShape);
            Assert.AreEqual(new List<int> { 9, 8 }, StairMesher.StepCounts(spec));
            spec.modules[0] = StairModule.Flight(3);
            spec.modules[2] = StairModule.Flight(1);
            var counts = StairMesher.StepCounts(spec);
            Assert.AreEqual(17, counts.Sum());
            Assert.Greater(counts[0], 2 * counts[1]);
            spec.autoSteps = false;
            Assert.AreEqual(new List<int> { 3, 1 }, StairMesher.StepCounts(spec));
        }

        [Test]
        public void UTurn_ComesBackBesideTheFirstFlight()
        {
            var spec = Spec(StairPreset.UShape);
            spec.uTurnGap = 0.1f;
            var lay = StairMesher.Plan(spec);
            Assert.AreEqual(3, lay.modules.Count);
            var f1 = lay.modules[0]; var f2 = lay.modules[2];
            Assert.AreEqual(Vector3.back, f2.dir);
            Assert.AreEqual(-1.1f, f2.origin.x, 1e-4f, "one width and the gap to the left");
            Assert.AreEqual(f1.length, f2.origin.z, 1e-4f, "starts at the landing's near edge");
            Assert.AreEqual(f1.length - f2.length, lay.end.z, 1e-4f);
            Assert.AreEqual(3f, lay.end.y, 1e-4f);
        }

        [Test]
        public void LTurn_GoesLeft()
        {
            var spec = Spec(StairPreset.LShape);
            var lay = StairMesher.Plan(spec);
            var f2 = lay.modules[2];
            Assert.AreEqual(Vector3.left, f2.dir);
            Assert.AreEqual(-0.5f, f2.origin.x, 1e-4f, "leaves from the landing's left side");
            Assert.AreEqual(lay.modules[0].length + 0.5f, f2.origin.z, 1e-4f);
        }

        [Test]
        public void Texture_ClimbsTheSteps_WithoutAJump()
        {
            // over every riser / nosing / tread edge the step faces share V, so a plank runs on around the edge
            var spec = Spec(StairPreset.Straight);
            var m = Build(spec, out _);
            var v = m.vertices; var uv = m.uv; var n = m.normals;
            var vAt = new Dictionary<Vector3Int, float>();
            for (int i = 0; i < v.Length; i++)
            {
                if (Mathf.Abs(n[i].x) > 0.5f || n[i].y < -0.5f) continue; // sides, and the bottom (the profile's seam)
                var k = Key(v[i]);
                if (vAt.TryGetValue(k, out float other)) Assert.AreEqual(other, uv[i].y, 1e-4f, $"V jumps at {v[i]}");
                else vAt[k] = uv[i].y;
            }
            // U runs across the width
            float minU = float.MaxValue, maxU = float.MinValue;
            for (int i = 0; i < v.Length; i++)
                if (n[i].y > 0.99f) { minU = Mathf.Min(minU, uv[i].x); maxU = Mathf.Max(maxU, uv[i].x); }
            Assert.AreEqual(1f, maxU - minU, 1e-4f);
        }

        [Test]
        public void SlabStair_HasAnEvenUnderside()
        {
            var spec = Spec(StairPreset.Straight, StairStyle.Slab);
            spec.slabThickness = 0.15f;
            var m = Build(spec, out var res);
            var v = m.vertices; var n = m.normals;
            float slope = res.layout.riser / spec.going;
            Vector3 down = new Vector3(0f, -1f, slope).normalized;
            int under = 0;
            for (int i = 0; i < v.Length; i++)
                if (Vector3.Dot(n[i], down) > 0.999f)
                {
                    // on the underside plane, 15 cm square to the slope below the steps' inner corners
                    float inner = v[i].z * slope;
                    Assert.AreEqual(0.15f, (inner - v[i].y) / Mathf.Sqrt(1f + slope * slope), 1e-3f);
                    under++;
                }
            Assert.Greater(under, 0);
        }

        // ------------------------------------------------------------------ component

        [Test]
        public void Stairs_RiseToTheNextLevel_RampCollider_AndBake()
        {
            building = LevelOps.CreateBuilding("Stairs Test Building", Vector3.zero);
            var g = building.GetLevels()[0];
            g.height = 3.2f;
            LevelOps.Restack(building);
            var st = StairOps.Create(StairPreset.UShape, g.transform, Vector3.zero);
            Assert.AreEqual(StairCollider.Ramp, st.colliderMode, "new stairs get a ramp");
            st.colliderMode = StairCollider.Mesh;
            BuilderSystem.Refresh(st, true);
            var mesh = st.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(3.2f, mesh.bounds.max.y, 1e-4f, "floor to floor");
            Assert.AreSame(mesh, st.GetComponent<MeshCollider>().sharedMesh);
            Assert.IsFalse(BuilderSystem.Refresh(st), "nothing changed: no rebuild");

            st.colliderMode = StairCollider.Ramp;
            Assert.IsTrue(BuilderSystem.Refresh(st));
            var col = st.GetComponent<MeshCollider>().sharedMesh;
            Assert.AreNotSame(st.GetComponent<MeshFilter>().sharedMesh, col);
            Assert.Less(col.vertexCount, st.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            Assert.IsFalse(BuilderSystem.Refresh(st));

            StairOps.AddTurn(st, StairTurn.Right);
            Assert.AreEqual(5, st.modules.Count);
            StairOps.Remove(st, 4);
            StairOps.Remove(st, 3);
            StairOps.Remove(st, 0);
            StairOps.Remove(st, 1);
            Assert.AreEqual(1, st.modules.Count(m => m.kind == StairModuleKind.Flight), "the last flight stays");

            var go = st.gameObject;
            Assert.AreEqual(1, BakeOps.Bake(new[] { go }));
            Assert.IsNull(go.GetComponent<BuilderStairs>());
            StringAssert.StartsWith("Baked", go.GetComponent<MeshFilter>().sharedMesh.name);
            StringAssert.StartsWith("Baked", go.GetComponent<MeshCollider>().sharedMesh.name);
            Assert.AreNotSame(go.GetComponent<MeshFilter>().sharedMesh, go.GetComponent<MeshCollider>().sharedMesh, "the ramp stays a ramp");
        }

        [Test]
        public void Comfort_FlagsSteepStairs()
        {
            Assert.IsNull(StairOps.Comfort(0.175f, 0.28f));
            Assert.IsNotNull(StairOps.Comfort(0.23f, 0.28f));
            Assert.IsNotNull(StairOps.Comfort(0.17f, 0.45f));
        }
    }
}
