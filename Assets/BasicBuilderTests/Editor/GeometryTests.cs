using System;
using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    public class GeometryTests
    {
        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        Mesh Build(Action<MeshBuilder> build, out MeshBuilder mb, IReadOnlyList<SurfaceUv> surfaces = null)
        {
            mb = new MeshBuilder();
            build(mb);
            var m = mb.ToMesh("Test", surfaces, false);
            created.Add(m);
            return m;
        }

        static List<Node2> Straight(params float[] xs) => xs.Select((x, i) => new Node2(new Vector2(x, 0f), Vector2.right, i == 0 || i == xs.Length - 1)).ToList();

        // ------------------------------------------------------------------ helpers

        static (Vector3Int, Vector3Int) EdgeKey(Vector3 a, Vector3 b)
        {
            Vector3Int ka = Vector3Int.RoundToInt(a * 10000f), kb = Vector3Int.RoundToInt(b * 10000f);
            return (ka, kb);
        }

        /// <summary>Every edge (by position) is used exactly once in each direction: closed and consistently wound.</summary>
        static void AssertWatertight(Mesh m)
        {
            var v = m.vertices;
            var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = EdgeKey(v[t[i + j]], v[t[i + (j + 1) % 3]]);
                    directed[k] = directed.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            foreach (var kv in directed)
            {
                Assert.AreEqual(1, kv.Value, $"edge {kv.Key} used {kv.Value} times in the same direction");
                Assert.IsTrue(directed.ContainsKey((kv.Key.Item2, kv.Key.Item1)), $"open edge {kv.Key}");
            }
        }

        /// <summary>Vertex normals agree with the triangle winding (front faces are clockwise in Unity).</summary>
        static void AssertNormalsMatchWinding(Mesh m, float minDot = 0.5f)
        {
            var v = m.vertices;
            var n = m.normals;
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                for (int j = 0; j < 3; j++)
                    Assert.Greater(Vector3.Dot(f, n[t[i + j]]), minDot, $"normal of vertex {t[i + j]} disagrees with its triangle");
            }
        }

        /// <summary>Every triangle faces away from <paramref name="center"/> (convex shapes).</summary>
        static void AssertOutward(Mesh m, Vector3 center)
        {
            var v = m.vertices;
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                Vector3 c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                Assert.Greater(Vector3.Dot(f, c - center), 0f, $"triangle {i / 3} faces inwards");
            }
        }

        static float TriArea(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b - a, c - a).magnitude * 0.5f;
        static float UvArea(Vector2 a, Vector2 b, Vector2 c) => Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * 0.5f;

        static List<Vector2> UvsAt(Mesh m, Vector3 p)
        {
            var v = m.vertices;
            var uv = m.uv;
            var r = new List<Vector2>();
            for (int i = 0; i < v.Length; i++)
                if ((v[i] - p).sqrMagnitude < 1e-8f && !r.Any(x => (x - uv[i]).sqrMagnitude < 1e-8f)) r.Add(uv[i]);
            return r;
        }

        // ------------------------------------------------------------------ sweep / wall

        [Test]
        public void StraightWall_IsClosedQuadBox()
        {
            var m = Build(mb => Shapes.Wall(mb, Straight(0f, 2f), false, 0.2f, 0f, 3f), out var mb);
            Assert.AreEqual(6, mb.QuadCount, "4 sides + 2 caps");
            Assert.AreEqual(0, mb.TriangleCount);
            Assert.AreEqual(12, m.triangles.Length / 3);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.999f);
            AssertOutward(m, new Vector3(1f, 1.5f, 0f));
        }

        [Test]
        public void StraightWall_MetricUvs_HaveExactTexelDensity()
        {
            var m = Build(mb => Shapes.Wall(mb, Straight(0f, 1f, 2.5f), false, 0.3f, 0f, 2.7f), out _);
            var v = m.vertices; var uv = m.uv; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                float a = TriArea(v[t[i]], v[t[i + 1]], v[t[i + 2]]);
                float u = UvArea(uv[t[i]], uv[t[i + 1]], uv[t[i + 2]]);
                Assert.AreEqual(1f, u / a, 1e-3f, $"triangle {i / 3}: 1 UV unit must be 1 m");
            }
        }

        [Test]
        public void Wall_TextureWrapsOverTheTopEdge()
        {
            // path along +X: the wall's right side (front) is -Z
            var m = Build(mb => Shapes.Wall(mb, Straight(0f, 1f, 2f), false, 0.2f, 0f, 2f), out _);
            // front-top edge at the middle station: front face and top face share the UV
            Assert.AreEqual(1, UvsAt(m, new Vector3(1f, 2f, -0.1f)).Count, "front and top must meet without a UV jump");
            Assert.AreEqual(1, UvsAt(m, new Vector3(1f, 2f, 0.1f)).Count, "top and back must meet without a UV jump");
            // the profile's seam is at the front-bottom edge
            Assert.AreEqual(2, UvsAt(m, new Vector3(1f, 0f, -0.1f)).Count);
            // the front face's V is the height
            var front = UvsAt(m, new Vector3(1f, 2f, -0.1f))[0];
            Assert.AreEqual(2f, front.y, 1e-4f);
            Assert.AreEqual(1f, front.x, 1e-4f);
        }

        [Test]
        public void Wall_EndCapContinuesTheFrontFace()
        {
            // path along +X, front = -Z; the start cap (x = 0) is unfolded from the front face
            var m = Build(mb => Shapes.Wall(mb, Straight(0f, 2f), false, 0.2f, 0f, 2f), out _);
            // front, top and cap meet at the front-top-start corner with one UV
            Assert.AreEqual(1, UvsAt(m, new Vector3(0f, 2f, -0.1f)).Count, "cap must continue the front face's UVs");
            // the cap lies before the front face in U (U < 0), with the same V (height)
            var capBack = UvsAt(m, new Vector3(0f, 0f, 0.1f));
            Assert.IsTrue(capBack.Any(x => (x - new Vector2(-0.2f, 0f)).magnitude < 1e-4f), "cap UV: " + string.Join(", ", capBack));
        }

        [Test]
        public void LWall_WithRoundedAndSharpCorner_IsClosedAndExactOnItsFaces()
        {
            var path = Polyline.RoundCorners(new List<Node2>
            {
                Node2.Hard(0f, 4f), Node2.Hard(0f, 0f), Node2.Hard(4f, 0f), Node2.Hard(4f, 2f),
            }, false, new[] { 0f, 1f, 0f, 0f }, new[] { 1, 8, 1, 1 });
            var m = Build(mb => Shapes.Wall(mb, path, false, 0.25f, 0f, 3f), out var mb);
            Assert.AreEqual(0, mb.TriangleCount, "a wall is all quads");
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.9f);

            var v = m.vertices; var uv = m.uv; var n = m.normals; var t = m.triangles;
            double area = 0, uvArea = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                float a = TriArea(v[t[i]], v[t[i + 1]], v[t[i + 2]]);
                float u = UvArea(uv[t[i]], uv[t[i + 1]], uv[t[i + 2]]);
                area += a; uvArea += u;
                bool side = Mathf.Abs(n[t[i]].y) < 0.01f && Mathf.Abs(n[t[i + 1]].y) < 0.01f && Mathf.Abs(n[t[i + 2]].y) < 0.01f;
                if (side && a > 1e-6f) Assert.AreEqual(1f, u / a, 2e-3f, "front / back / caps keep 1 UV unit = 1 m");
            }
            Assert.AreEqual(1.0, uvArea / area, 0.01, "the top and bottom keep their area");
        }

        [Test]
        public void RoundedCorner_FlatFacesStayFlat()
        {
            var path = Polyline.RoundCorners(new List<Node2>
            {
                Node2.Hard(0f, 4f), Node2.Hard(0f, 0f), Node2.Hard(4f, 0f),
            }, false, new[] { 0f, 1f, 0f }, new[] { 1, 8, 1 });
            var m = Build(mb => Shapes.Wall(mb, path, false, 0.2f, 0f, 3f), out _);
            // the straight part's outer face (x = -0.1 for the leg along -Z) must have exactly its flat normal at the arc's start
            var v = m.vertices; var n = m.normals;
            for (int i = 0; i < v.Length; i++)
                if (Mathf.Abs(v[i].x + 0.1f) < 1e-4f && v[i].z > 0.999f && v[i].z < 3.999f && Mathf.Abs(n[i].y) < 0.01f)
                    Assert.Greater(Vector3.Dot(n[i], Vector3.left), 0.9999f, "the flat face's normal is bent by the arc");
        }

        [Test]
        public void ClosedWall_IsClosed()
        {
            var loop = Polyline.RoundCorners(Shapes.Rectangle(new Vector2(4f, 3f)), true, new[] { 0.5f, 0f, 0.5f, 0f }, new[] { 6, 1, 6, 1 });
            var m = Build(mb => Shapes.Wall(mb, loop, true, 0.2f, 0f, 1f), out var mb);
            Assert.AreEqual(0, mb.TriangleCount);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.9f);
        }

        // ------------------------------------------------------------------ polyline

        [Test]
        public void RoundCorners_HalfRadiusOnBothCorners_MakesAHalfCircle()
        {
            var r = Polyline.RoundCorners(Shapes.Rectangle(new Vector2(2f, 1f)), true, new[] { 0.5f, 0.5f, 0f, 0f }, new[] { 8, 8, 1, 1 });
            Assert.AreEqual(19, r.Count, "two 8-segment arcs sharing their middle point, plus two sharp corners");
            for (int i = 0; i < r.Count; i++)
                Assert.Greater((r[i].p - r[(i + 1) % r.Count].p).magnitude, 1e-4f, "duplicate points");
            int onArc = r.Count(x => Mathf.Abs((x.p - new Vector2(0.5f, 0f)).magnitude - 0.5f) < 1e-4f && x.p.x >= 0.5f - 1e-4f);
            Assert.AreEqual(17, onArc);
            Assert.AreEqual(2, r.Count(x => x.hard));
        }

        [Test]
        public void RoundCorners_ShrinksRadiiThatDoNotFit()
        {
            var r = Polyline.RoundCorners(Shapes.Rectangle(new Vector2(1f, 1f)), true, new[] { 10f, 10f, 10f, 10f }, new[] { 6, 6, 6, 6 });
            foreach (var p in r)
                Assert.LessOrEqual(Mathf.Max(Mathf.Abs(p.p.x), Mathf.Abs(p.p.y)), 0.5f + 1e-4f);
            float area = Polyline.SignedArea(r);
            Assert.AreEqual(Mathf.PI * 0.25f, area, 0.02f, "a square with radius = half its side becomes a circle");
        }

        [Test]
        public void Chamfer_IsSharp()
        {
            var r = Polyline.RoundCorners(Shapes.Rectangle(new Vector2(2f, 2f)), true, new[] { 0.3f, 0f, 0f, 0f }, new[] { 1, 1, 1, 1 });
            Assert.AreEqual(5, r.Count);
            Assert.IsTrue(r.All(x => x.hard));
        }

        // ------------------------------------------------------------------ prism / lathe / fill

        [Test]
        public void Prism_RoundedSlab_IsClosedAndOutward()
        {
            var outline = Polyline.RoundCorners(Shapes.Rectangle(new Vector2(4f, 2f)), true, new[] { 1f, 1f, 0f, 0f }, new[] { 8, 8, 1, 1 });
            var m = Build(mb => Shapes.Prism(mb, outline, -0.2f, 0f), out _);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.9f);
            AssertOutward(m, new Vector3(0f, -0.1f, 0f));
        }

        [Test]
        public void Prism_ClockwiseOutline_IsFixed()
        {
            var cw = Shapes.Rectangle(new Vector2(1f, 1f));
            cw.Reverse();
            var m = Build(mb => Shapes.Prism(mb, cw, 0f, 1f), out var mb);
            Assert.AreEqual(6, mb.QuadCount);
            AssertWatertight(m);
            AssertOutward(m, new Vector3(0f, 0.5f, 0f));
        }

        [Test]
        public void Prism_TopIsPlanarXZ()
        {
            var m = Build(mb => Shapes.Prism(mb, Shapes.Rectangle(new Vector2(2f, 2f), new Vector2(3f, 5f)), 0f, 1f), out _);
            var v = m.vertices; var n = m.normals; var uv = m.uv;
            for (int i = 0; i < v.Length; i++)
                if (n[i].y > 0.99f)
                {
                    Assert.AreEqual(v[i].x, uv[i].x, 1e-4f);
                    Assert.AreEqual(v[i].z, uv[i].y, 1e-4f);
                }
        }

        [Test]
        public void Lathe_Cylinder_IsClosedAndOutward()
        {
            var profile = new List<Node2> { Node2.Hard(0.5f, 0f), Node2.Hard(0.5f, 1f) };
            var m = Build(mb => Shapes.Lathe(mb, profile, 16), out var mb);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.9f);
            AssertOutward(m, new Vector3(0f, 0.5f, 0f));
            Assert.GreaterOrEqual(mb.QuadCount, 16, "16 side quads (plus the caps)");
            float chord = 2f * 0.5f * Mathf.Sin(Mathf.PI / 16f);
            float maxU = m.uv.Max(x => x.x);
            Assert.AreEqual(16 * chord, maxU, 1e-3f, "U runs around the circumference");
        }

        [Test]
        public void Lathe_SideNormalsAreRadial()
        {
            var profile = new List<Node2> { Node2.Hard(0.5f, 0f), Node2.Hard(0.5f, 1f) };
            var m = Build(mb => Shapes.Lathe(mb, profile, 12, capBottom: false, capTop: false), out _);
            var v = m.vertices; var n = m.normals;
            for (int i = 0; i < v.Length; i++)
            {
                var radial = new Vector3(v[i].x, 0f, v[i].z).normalized;
                Assert.Greater(Vector3.Dot(n[i], radial), 0.9999f);
            }
        }

        [Test]
        public void PlanarFill_Rectangle_IsOneQuad()
        {
            var loop = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(0, 0, 2), new Vector3(3, 0, 2), new Vector3(3, 0, 0) };
            var m = Build(mb => PlanarFill.Add(mb, loop, Vector3.up, UvFrame.Planar(Vector3.up), 0), out var mb);
            Assert.AreEqual(1, mb.QuadCount);
            Assert.AreEqual(0, mb.TriangleCount);
            AssertNormalsMatchWinding(m, 0.999f);
        }

        [Test]
        public void PlanarFill_LShape_PairsTrianglesIntoQuads()
        {
            var loop = new List<Vector3>
            {
                new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(2, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, 2), new Vector3(0, 0, 2),
            };
            var m = Build(mb => PlanarFill.Add(mb, loop, Vector3.up, UvFrame.Planar(Vector3.up), 0), out var mb);
            Assert.AreEqual(4, mb.QuadCount * 2 + mb.TriangleCount);
            Assert.GreaterOrEqual(mb.QuadCount, 1);
            AssertNormalsMatchWinding(m, 0.999f);
        }

        [Test]
        public void UvFrame_Planar_IsNeverMirrored()
        {
            // Unity: a texture reads correctly when Cross(U axis, V axis) points into the face (= -normal)
            foreach (var n in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back, new Vector3(1, 1, 0).normalized })
            {
                var f = UvFrame.Planar(n);
                Assert.Greater(Vector3.Dot(Vector3.Cross(f.a, f.b), -n), 0.999f, $"mirrored on {n}");
            }
        }

        [Test]
        public void UvFrame_Hinge_ContinuesTheNeighbour()
        {
            var f = UvFrame.Hinge(new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector2(5, 2), new Vector2(5, 3), Vector3.back);
            Assert.That((f.Map(new Vector3(0, 0, 0)) - new Vector2(5, 2)).magnitude, Is.LessThan(1e-5f));
            Assert.That((f.Map(new Vector3(0, 1, 0)) - new Vector2(5, 3)).magnitude, Is.LessThan(1e-5f));
            Assert.Greater(Vector3.Dot(Vector3.Cross(f.a, f.b), -Vector3.back), 0.999f);
        }

        // ------------------------------------------------------------------ surfaces

        [Test]
        public void SurfaceUv_TileSizeFromTexelDensity()
        {
            var tex = new Texture2D(2048, 1024);
            var mat = new Material(Shader.Find("Unlit/Texture")) { mainTexture = tex };
            created.Add(tex); created.Add(mat);
            var map = SurfaceUv.For(mat, null, 512f, 1024);
            Assert.AreEqual(4f, map.tileSize.x, 1e-5f);
            Assert.AreEqual(2f, map.tileSize.y, 1e-5f);
            Assert.AreEqual(512f, map.TexelDensity.x, 1e-3f);

            var rule = new SurfaceRule { material = mat, texelDensity = 1024f, rotation = 90f };
            map = SurfaceUv.For(mat, rule, 512f, 1024);
            Assert.AreEqual(2f, map.tileSize.x, 1e-5f);
            Vector2 r = map.Apply(new Vector2(1f, 0f));
            Assert.AreEqual(0f, r.x, 1e-5f);
            Assert.AreEqual(1f, r.y, 1e-5f);

            var real = new SurfaceRule { material = mat, mode = TileSizeMode.RealWorldSize, worldSize = new Vector2(3f, 1.5f) };
            map = SurfaceUv.For(mat, real, 512f, 1024);
            Assert.AreEqual(3f, map.tileSize.x, 1e-5f);
        }

        [Test]
        public void MeshBuilder_AppliesSurfacePerSubmesh_AndMeasuresDensity()
        {
            var surfaces = new[] { new SurfaceUv(new Vector2(2f, 2f), 0f, Vector2.zero, new Vector2Int(1024, 1024)) };
            var m = Build(mb => Shapes.Wall(mb, Straight(0f, 3f), false, 0.2f, 0f, 2.5f), out _, surfaces);
            var st = TexelDensity.Measure(m, 0, new Vector2Int(1024, 1024), Vector3.one);
            Assert.AreEqual(512f, st.min, 0.5f);
            Assert.AreEqual(512f, st.max, 0.5f);
        }
    }
}
