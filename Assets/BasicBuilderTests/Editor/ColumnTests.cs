using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class ColumnTests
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

        Mesh Build(ColumnSpec spec, out ColumnMesher.Result res)
        {
            var mb = new MeshBuilder();
            res = ColumnMesher.Build(mb, spec);
            var m = mb.ToMesh("Column", null, false);
            created.Add(m);
            return m;
        }

        static ColumnSpec Spec(ColumnSection section, ColumnPreset preset, float height = 3f)
        {
            var s = new ColumnSpec { section = section, height = height, width = 0.4f, depth = 0.4f, sides = section == ColumnSection.Polygon ? 8 : 24 };
            s.rings = ColumnOps.Rings(preset, 1f);
            return s;
        }

        // ------------------------------------------------------------------ helpers

        static void AssertWatertight(Mesh m)
        {
            var v = m.vertices;
            var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = (Vector3Int.RoundToInt(v[t[i + j]] * 10000f), Vector3Int.RoundToInt(v[t[i + (j + 1) % 3]] * 10000f));
                    if (k.Item1 == k.Item2) continue; // a collapsed edge of a degenerate triangle
                    directed[k] = directed.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            foreach (var kv in directed)
            {
                Assert.AreEqual(1, kv.Value, $"edge {kv.Key} used {kv.Value} times in one direction");
                Assert.IsTrue(directed.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"open edge {(Vector3)kv.Key.Item1 / 10000f} - {(Vector3)kv.Key.Item2 / 10000f}");
            }
        }

        static void AssertNormalsMatchWinding(Mesh m, float minDot)
        {
            var v = m.vertices; var n = m.normals; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (c.sqrMagnitude < 1e-14f) continue;
                Vector3 f = c.normalized;
                for (int j = 0; j < 3; j++)
                    Assert.Greater(Vector3.Dot(f, n[t[i + j]]), minDot, $"triangle {i / 3} at {v[t[i]]}");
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

        static float MaxRadiusAt(Mesh m, float y)
        {
            float r = 0f;
            foreach (var p in m.vertices) if (Mathf.Abs(p.y - y) < 1e-4f) r = Mathf.Max(r, new Vector2(p.x, p.z).magnitude);
            return r;
        }

        // ------------------------------------------------------------------ mesh

        [Test]
        public void EverySectionAndPreset_IsClosedOutwardAndNotMirrored(
            [Values(ColumnSection.Rectangle, ColumnSection.Round, ColumnSection.Polygon)] ColumnSection section,
            [Values(0, 1, 2)] int presetIndex)
        {
            var preset = (ColumnPreset)presetIndex; // Plain, Pillar, Classical
            var spec = Spec(section, preset);
            if (section == ColumnSection.Rectangle) spec.cornerRadius = 0.05f;
            spec.taper = 0.02f;
            spec.entasis = 0.005f;
            spec.shaftSegments = 4;
            var m = Build(spec, out var res);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0f);
            AssertNotMirrored(m, $"{section} {preset}");
            Assert.Greater(res.quads, 4 * res.triangles, "mostly quads");
            Assert.AreEqual(3f, m.bounds.max.y, 1e-4f);
            Assert.AreEqual(0f, m.bounds.min.y, 1e-4f);
        }

        [Test]
        public void SquareColumn_RingOffsetIsExact_OnFacesAndCorners()
        {
            var spec = Spec(ColumnSection.Rectangle, ColumnPreset.Plain);
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0f, 0.05f));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.2f, 0.05f));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.2f, 0f));
            var m = Build(spec, out _);
            Assert.AreEqual(0.25f, m.bounds.max.x, 1e-4f, "the plinth stands out 5 cm on each face");
            Assert.AreEqual(Mathf.Sqrt(2f) * 0.25f, MaxRadiusAt(m, 0f), 1e-4f, "and at the corners (mitred)");
            Assert.AreEqual(Mathf.Sqrt(2f) * 0.2f, MaxRadiusAt(m, 3f), 1e-4f, "the shaft keeps its size");
        }

        [Test]
        public void RoundColumn_Taper_ThinsTheShaftAndTheCapitalFollows()
        {
            var spec = Spec(ColumnSection.Round, ColumnPreset.Plain);
            spec.taper = 0.03f;
            spec.rings.Add(new ColumnRing(RingAnchor.Top, 0.1f, 0f));
            spec.rings.Add(new ColumnRing(RingAnchor.Top, 0.1f, 0.05f));
            spec.rings.Add(new ColumnRing(RingAnchor.Top, 0f, 0.05f));
            var m = Build(spec, out _);
            Assert.AreEqual(0.2f, MaxRadiusAt(m, 0f), 1e-4f);
            Assert.AreEqual(0.2f - 0.03f + 0.05f, MaxRadiusAt(m, 3f), 1e-4f);
        }

        [Test]
        public void NineSlice_BaseAndCapitalKeepTheirSize_TheShaftStretches()
        {
            var shortSpec = Spec(ColumnSection.Round, ColumnPreset.Classical, 2.4f);
            var tallSpec = Spec(ColumnSection.Round, ColumnPreset.Classical, 4.2f);
            var a = ColumnMesher.BuildProfile(shortSpec);
            var b = ColumnMesher.BuildProfile(tallSpec);
            Assert.AreEqual(1f, a.squeeze);
            Assert.AreEqual(a.control.Count, b.control.Count);
            for (int i = 0; i < a.control.Count; i++)
            {
                var pa = a.control[i]; var pb = b.control[i];
                Assert.AreEqual(pa.p.x, pb.p.x, 1e-5f, "offsets do not change");
                if (pa.ring < 0) continue;
                if (shortSpec.rings[pa.ring].anchor == RingAnchor.Bottom) Assert.AreEqual(pa.p.y, pb.p.y, 1e-5f, "base ring keeps its height");
                else Assert.AreEqual(2.4f - pa.p.y, 4.2f - pb.p.y, 1e-5f, "capital ring keeps its distance to the top");
            }
            Assert.AreEqual(1.8f, (b.shaftTop - b.shaftBottom) - (a.shaftTop - a.shaftBottom), 1e-4f, "only the shaft grew");
        }

        [Test]
        public void NineSlice_TooShort_SqueezesBaseAndCapital()
        {
            var spec = Spec(ColumnSection.Round, ColumnPreset.Classical, 0.4f);
            var pr = ColumnMesher.BuildProfile(spec);
            Assert.Less(pr.squeeze, 1f);
            Assert.LessOrEqual(pr.shaftBottom, pr.shaftTop);
            var m = Build(spec, out _);
            AssertWatertight(m);
            Assert.AreEqual(0.4f, m.bounds.max.y, 1e-4f);
        }

        [Test]
        public void TorusRing_IsAHalfRound()
        {
            // a bump of 9 cm rounded by half its height on both corners: a half circle standing out 4.5 cm past the neck
            var spec = Spec(ColumnSection.Round, ColumnPreset.Plain);
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.1f, 0f));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.1f, 0.045f, 0.045f, 8));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.19f, 0.045f, 0.045f, 8));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.19f, 0f));
            var pr = ColumnMesher.BuildProfile(spec);
            var centre = new Vector2(0f, 0.145f);
            int onArc = 0;
            foreach (var n in pr.nodes)
                if (n.p.y > 0.1f + 1e-4f && n.p.y < 0.19f - 1e-4f)
                {
                    Assert.AreEqual(0.045f, (n.p - centre).magnitude, 1e-4f);
                    Assert.IsFalse(n.hard, "smooth along the round");
                    onArc++;
                }
            Assert.GreaterOrEqual(onArc, 15);
        }

        [Test]
        public void SideUvs_AreMetric_AroundAndUp()
        {
            var spec = Spec(ColumnSection.Rectangle, ColumnPreset.Plain, 2.5f);
            var m = Build(spec, out _);
            var uv = m.uv; var n = m.normals;
            float maxU = 0f, maxV = 0f;
            for (int i = 0; i < uv.Length; i++)
            {
                if (Mathf.Abs(n[i].y) > 0.5f) continue; // caps
                maxU = Mathf.Max(maxU, uv[i].x);
                maxV = Mathf.Max(maxV, uv[i].y);
            }
            Assert.AreEqual(1.6f, maxU, 1e-4f, "U runs once around (4 x 40 cm)");
            Assert.AreEqual(2.5f, maxV, 1e-4f, "V is the height");
        }

        [Test]
        public void ProfileUv_RunsOverTheMouldings()
        {
            // V keeps counting over a plinth: the plinth's top face continues the side's texture
            var spec = Spec(ColumnSection.Rectangle, ColumnPreset.Plain, 2f);
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0f, 0.1f));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.3f, 0.1f));
            spec.rings.Add(new ColumnRing(RingAnchor.Bottom, 0.3f, 0f));
            var m = Build(spec, out _);
            var v = m.vertices; var uv = m.uv; var nrm = m.normals;
            float vTop = float.MaxValue;
            for (int i = 0; i < v.Length; i++)
                if (Mathf.Abs(v[i].y - 2f) < 1e-4f && Mathf.Abs(nrm[i].y) < 0.5f) vTop = Mathf.Min(vTop, uv[i].y);
            Assert.AreEqual(0.3f + 0.1f + 1.7f, vTop, 1e-4f);
        }

        // ------------------------------------------------------------------ component

        [Test]
        public void Column_TakesItsHeightFromTheLevel_AndBakes()
        {
            building = LevelOps.CreateBuilding("Column Test Building", Vector3.zero);
            var g = building.GetLevels()[0];
            g.height = 3f;
            g.slabThickness = 0.2f;
            LevelOps.Restack(building);
            var l1 = LevelOps.AddLevel(building, true);
            l1.slabThickness = 0.25f;
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, g.transform, new Vector3(1f, 0f, 1f));
            BuilderSystem.Refresh(c, true);
            var mesh = c.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(2.75f, mesh.bounds.max.y, 1e-4f, "up to the underside of the next slab");
            Assert.IsNotNull(c.GetComponentInChildren<CapsuleCollider>(), "a simple collider by default");
            Assert.IsFalse(BuilderSystem.Refresh(c), "nothing changed: no rebuild");

            // a ring dragged out: the column follows
            int ring = c.rings.FindIndex(r => r.anchor == RingAnchor.Bottom && r.height == 0f);
            ColumnOps.MoveRing(c, ring, 0f, 0.2f);
            Assert.AreEqual(0.2f, c.rings[ring].offset, 1e-5f);
            Assert.AreEqual(0.4f, MaxRadiusAt(c.GetComponent<MeshFilter>().sharedMesh, 0f), 1e-3f);

            var copy = Object.Instantiate(c.gameObject, g.transform).GetComponent<BuilderColumn>();
            copy.width = 0.6f;
            BuilderSystem.Refresh(c);
            BuilderSystem.Refresh(copy);
            Assert.AreNotSame(c.GetComponent<MeshFilter>().sharedMesh, copy.GetComponent<MeshFilter>().sharedMesh);

            var go = c.gameObject;
            int verts = c.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            Assert.AreEqual(1, BakeOps.Bake(new[] { go }));
            Assert.IsNull(go.GetComponent<BuilderColumn>());
            Assert.AreEqual(verts, go.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            StringAssert.StartsWith("Baked", go.GetComponent<MeshFilter>().sharedMesh.name);
        }

        [Test]
        public void AddAndRemoveRing_KeepsTheListInHeightOrder()
        {
            var go = new GameObject("Column");
            created.Add(go);
            var c = go.AddComponent<BuilderColumn>();
            c.autoHeight = false;
            c.height = 3f;
            c.rings = ColumnOps.Rings(ColumnPreset.Pillar, 1f);
            int count = c.rings.Count;
            int low = ColumnOps.AddRing(c, 0.5f, 0.02f);
            Assert.AreEqual(RingAnchor.Bottom, c.rings[low].anchor);
            int high = ColumnOps.AddRing(c, 2.6f, 0.02f);
            Assert.AreEqual(RingAnchor.Top, c.rings[high].anchor);
            Assert.AreEqual(0.4f, c.rings[high].height, 1e-5f);
            var ys = c.rings.Select(r => r.anchor == RingAnchor.Bottom ? r.height : 3f - r.height).ToList();
            for (int i = 1; i < ys.Count; i++) Assert.GreaterOrEqual(ys[i], ys[i - 1] - 1e-5f);
            ColumnOps.RemoveRing(c, low);
            Assert.AreEqual(count + 1, c.rings.Count);
        }
    }
}
