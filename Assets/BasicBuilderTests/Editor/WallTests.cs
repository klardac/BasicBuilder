using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class WallTests
    {
        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        Mesh Build(WallSpec spec, out MeshBuilder mb, out WallMesher.Result res)
        {
            mb = new MeshBuilder();
            res = WallMesher.Build(mb, spec);
            var m = mb.ToMesh("Wall", null, false);
            created.Add(m);
            return m;
        }

        static WallSpec Straight(float length = 6f, float t = 0.2f, float h = 3f) => new WallSpec
        {
            path = new List<Node2> { Node2.Hard(0f, 0f), Node2.Hard(length, 0f) },
            thickness = t, bottom = 0f, top = h,
        };

        static OpeningSpec Hole(float s, float w, float v0, float h, OpeningKind kind = OpeningKind.Window, OpeningShape shape = OpeningShape.Rectangle) =>
            new OpeningSpec { s0 = s - w * 0.5f, s1 = s + w * 0.5f, v0 = v0, v1 = v0 + h, kind = kind, shape = shape, quarterSegments = 4, nicheDepth = 0.1f };

        static void AssertWatertight(Mesh m)
        {
            var v = m.vertices;
            var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = (Vector3Int.RoundToInt(v[t[i + j]] * 10000f), Vector3Int.RoundToInt(v[t[i + (j + 1) % 3]] * 10000f));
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
                Vector3 f = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                for (int j = 0; j < 3; j++)
                    Assert.Greater(Vector3.Dot(f, n[t[i + j]]), minDot, $"triangle {i / 3} at {v[t[i]]}");
            }
        }

        static float FacingArea(Mesh m, Vector3 dir)
        {
            var v = m.vertices; var t = m.triangles;
            float a = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (Vector3.Dot(c.normalized, dir) > 0.999f) a += c.magnitude * 0.5f;
            }
            return a;
        }

        [Test]
        public void FillConvex_KeepsEveryBoundaryPiece()
        {
            var pts = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(0.3f, 0), new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(1, 0.4f), new Vector2(1, 1),
                new Vector2(0.7f, 1), new Vector2(0, 1), new Vector2(0, 0.5f),
            };
            WallMesher.FillConvex(pts, out var quads, out var tris);
            var edges = new HashSet<(int, int)>();
            void E(int a, int b) { edges.Add((a, b)); edges.Add((b, a)); }
            for (int i = 0; i < quads.Count; i += 4) { E(quads[i], quads[i + 1]); E(quads[i + 1], quads[i + 2]); E(quads[i + 2], quads[i + 3]); E(quads[i + 3], quads[i]); }
            for (int i = 0; i < tris.Count; i += 3) { E(tris[i], tris[i + 1]); E(tris[i + 1], tris[i + 2]); E(tris[i + 2], tris[i]); }
            for (int i = 0; i < pts.Count; i++) Assert.IsTrue(edges.Contains((i, (i + 1) % pts.Count)), $"boundary piece {i} missing");
            float area = 0;
            for (int i = 0; i < quads.Count; i += 4) area += Tri(pts[quads[i]], pts[quads[i + 1]], pts[quads[i + 2]]) + Tri(pts[quads[i]], pts[quads[i + 2]], pts[quads[i + 3]]);
            for (int i = 0; i < tris.Count; i += 3) area += Tri(pts[tris[i]], pts[tris[i + 1]], pts[tris[i + 2]]);
            Assert.AreEqual(1f, area, 1e-4f);
        }

        static float Tri(Vector2 a, Vector2 b, Vector2 c) => Mathf.Abs((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) * 0.5f;

        [Test]
        public void PlainWall_IsAClosedQuadBox()
        {
            var m = Build(Straight(), out var mb, out _);
            Assert.AreEqual(0, mb.TriangleCount);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.999f);
        }

        [Test]
        public void RectangularWindow_StaysAllQuads_AndCutsItsArea()
        {
            var spec = Straight();
            spec.openings.Add(Hole(2f, 1.2f, 0.9f, 1.4f));
            var m = Build(spec, out var mb, out var res);
            Assert.IsEmpty(res.warnings);
            Assert.AreEqual(0, mb.TriangleCount, "a rectangular opening must not leave triangles");
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.999f);
            // path along +X: the front (right side) faces -Z
            Assert.AreEqual(6f * 3f - 1.2f * 1.4f, FacingArea(m, Vector3.back), 1e-3f);
            Assert.AreEqual(6f * 3f - 1.2f * 1.4f, FacingArea(m, Vector3.forward), 1e-3f);
        }

        [Test]
        public void SeveralOpenings_AllKinds_AreWatertight()
        {
            var spec = Straight(10f, 0.3f, 3f);
            spec.openings.Add(Hole(1.5f, 1.0f, 0f, 2.2f, OpeningKind.Door, OpeningShape.Arch));
            spec.openings.Add(Hole(3.5f, 1.2f, 0.9f, 1.4f));
            spec.openings.Add(Hole(5.5f, 0.8f, 1.2f, 0.8f, OpeningKind.Window, OpeningShape.Circle));
            spec.openings.Add(Hole(7.5f, 0.6f, 0.8f, 1.0f, OpeningKind.Niche, OpeningShape.Arch));
            var niche = Hole(9f, 0.5f, 1f, 0.5f, OpeningKind.Niche);
            niche.back = true;
            spec.openings.Add(niche);
            var m = Build(spec, out var mb, out var res);
            Assert.IsEmpty(res.warnings, string.Join("\n", res.warnings));
            Assert.AreEqual(5, res.built.Count);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.5f);
            Debug.Log($"[Basic Builder test] all kinds: {mb.QuadCount} quads, {mb.TriangleCount} triangles");
            Assert.Greater(mb.QuadCount, 8 * mb.TriangleCount, "mostly quads");
        }

        /// <summary>Unity draws a texture unmirrored when a front-facing triangle's UV area is negative.</summary>
        static void AssertNotMirrored(Mesh m, string what)
        {
            var v = m.vertices; var uv = m.uv; var t = m.triangles; var n = m.normals;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector2 a = uv[t[i]], b = uv[t[i + 1]], c = uv[t[i + 2]];
                float signed = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                Assert.LessOrEqual(signed, 1e-6f, $"{what}: mirrored texture on the triangle at {v[t[i]]} (normal {n[t[i]]})");
            }
        }

        [Test]
        public void NoFaceIsMirrored()
        {
            var spec = Straight(10f, 0.3f, 3f);
            spec.openings.Add(Hole(1.5f, 1.0f, 0f, 2.2f, OpeningKind.Door, OpeningShape.Arch));
            spec.openings.Add(Hole(3.5f, 1.2f, 0.9f, 1.4f));
            spec.openings.Add(Hole(5.5f, 0.8f, 1.2f, 0.8f, OpeningKind.Window, OpeningShape.Circle));
            spec.openings.Add(Hole(7.5f, 0.6f, 0.8f, 1.0f, OpeningKind.Niche, OpeningShape.Arch));
            var niche = Hole(9f, 0.5f, 1f, 0.5f, OpeningKind.Niche, OpeningShape.Circle);
            niche.back = true;
            spec.openings.Add(niche);
            AssertNotMirrored(Build(spec, out _, out _), "wall with openings");

            var path = Polyline.RoundCorners(new List<Node2> { Node2.Hard(0, 0), Node2.Hard(0, 6), Node2.Hard(6, 6) }, false, new[] { 0f, 2f, 0f }, new[] { 1, 8, 1 });
            AssertNotMirrored(Build(new WallSpec { path = path, thickness = 0.25f, top = 3f }, out _, out _), "rounded wall");

            var mb = new MeshBuilder();
            Shapes.Prism(mb, Polyline.RoundCorners(Shapes.Rectangle(new Vector2(4, 2)), true, new[] { 1f, 1f, 0, 0 }, new[] { 8, 8, 1, 1 }), -0.2f, 0f);
            var prism = mb.ToMesh("Prism", null, false); created.Add(prism);
            AssertNotMirrored(prism, "slab");

            mb = new MeshBuilder();
            Shapes.Lathe(mb, new List<Node2> { Node2.Hard(0.4f, 0), Node2.Hard(0.3f, 0.3f), Node2.Hard(0.3f, 2f) }, 16);
            var lathe = mb.ToMesh("Lathe", null, false); created.Add(lathe);
            AssertNotMirrored(lathe, "column");
        }

        [Test]
        public void Door_HasNoThreshold()
        {
            var spec = Straight();
            spec.openings.Add(Hole(3f, 1f, 0f, 2.1f, OpeningKind.Door));
            var m = Build(spec, out _, out _);
            AssertWatertight(m);
            // the bottom face (at y = 0) misses the door's part
            var v = m.vertices; var t = m.triangles;
            float area = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (Mathf.Abs(v[t[i]].y) > 1e-4f || Mathf.Abs(v[t[i + 1]].y) > 1e-4f || Mathf.Abs(v[t[i + 2]].y) > 1e-4f) continue;
                area += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f;
            }
            Assert.AreEqual(0.2f * (6f - 1f), area, 1e-3f);
        }

        [Test]
        public void Opening_OnACurvedWall_IsWatertight()
        {
            var path = Polyline.RoundCorners(new List<Node2> { Node2.Hard(0, 0), Node2.Hard(0, 6), Node2.Hard(6, 6) }, false, new[] { 0f, 4f, 0f }, new[] { 1, 16, 1 });
            var spec = new WallSpec { path = path, thickness = 0.25f, bottom = 0f, top = 3f };
            var probe = new WallPath(path, false);
            float mid = probe.Length * 0.5f;
            spec.openings.Add(Hole(mid, 1.2f, 0.9f, 1.4f, OpeningKind.Window, OpeningShape.Arch));
            var m = Build(spec, out _, out var res);
            Assert.IsEmpty(res.warnings);
            AssertWatertight(m);
            AssertNormalsMatchWinding(m, 0.5f);
        }

        [Test]
        public void ClosedRoom_WithAWindow_IsWatertight()
        {
            var nodes = PlanOps.ToNodes(new List<PlanPoint>
            {
                new PlanPoint(2, -2, 0.5f, 6), new PlanPoint(2, 2), new PlanPoint(-2, 2, 0.5f, 6), new PlanPoint(-2, -2),
            }, true);
            var spec = new WallSpec { path = nodes, closed = true, thickness = 0.2f, bottom = 0f, top = 2.8f };
            var path = new WallPath(nodes, true);
            float s = path.Project(new Vector3(2f, 0f, 0f), 0f, out _);
            spec.openings.Add(Hole(s, 1f, 1f, 1f));
            var m = Build(spec, out _, out var res);
            Assert.IsEmpty(res.warnings);
            AssertWatertight(m);
        }

        [Test]
        public void OpeningAcrossASharpCorner_IsRefused()
        {
            var spec = new WallSpec { path = new List<Node2> { Node2.Hard(0, 0), Node2.Hard(4, 0), Node2.Hard(4, 4) }, thickness = 0.2f, top = 3f };
            spec.openings.Add(Hole(4f, 1f, 1f, 1f));
            var m = Build(spec, out _, out var res);
            Assert.AreEqual(1, res.warnings.Count);
            Assert.AreEqual(0, res.built.Count);
            AssertWatertight(m);
        }

        [Test]
        public void OverlappingOpenings_TheSecondIsRefused()
        {
            var spec = Straight();
            spec.openings.Add(Hole(2f, 1.2f, 1f, 1f));
            spec.openings.Add(Hole(2.5f, 1.2f, 1.5f, 1f));
            Build(spec, out _, out var res);
            Assert.AreEqual(1, res.built.Count);
            Assert.AreEqual(1, res.warnings.Count);
        }

        [Test]
        public void Reveal_ContinuesTheFaceUvs()
        {
            var spec = Straight();
            spec.openings.Add(Hole(2f, 1.2f, 0.9f, 1.4f));
            var m = Build(spec, out _, out _);
            var v = m.vertices; var uv = m.uv; var n = m.normals;
            // every vertex on the front hole's outline: front face and reveal share one UV
            int checkedPoints = 0;
            for (int i = 0; i < v.Length; i++)
            {
                if (Mathf.Abs(v[i].z + 0.1f) > 1e-4f) continue; // front plane
                bool onOutline = (Mathf.Abs(v[i].x - 1.4f) < 1e-4f || Mathf.Abs(v[i].x - 2.6f) < 1e-4f) && v[i].y > 0.9f - 1e-4f && v[i].y < 2.3f + 1e-4f
                                 || (Mathf.Abs(v[i].y - 0.9f) < 1e-4f || Mathf.Abs(v[i].y - 2.3f) < 1e-4f) && v[i].x > 1.4f - 1e-4f && v[i].x < 2.6f + 1e-4f;
                if (!onOutline) continue;
                for (int j = 0; j < v.Length; j++)
                    if ((v[j] - v[i]).sqrMagnitude < 1e-10f && Mathf.Abs(n[j].z) < 0.5f && Mathf.Abs(n[i].z) > 0.5f)
                    {
                        Assert.Less((uv[j] - uv[i]).magnitude, 1e-4f, $"reveal UV jumps at {v[i]}");
                        checkedPoints++;
                    }
            }
            Assert.Greater(checkedPoints, 4);
        }

        [Test]
        public void SideFaces_KeepExactTexelDensity_AroundOpenings()
        {
            var spec = Straight(8f, 0.2f, 3f);
            spec.openings.Add(Hole(2f, 1.2f, 0.9f, 1.4f, OpeningKind.Window, OpeningShape.Arch));
            spec.openings.Add(Hole(5f, 1f, 1f, 1f, OpeningKind.Window, OpeningShape.Circle));
            var m = Build(spec, out _, out _);
            var v = m.vertices; var uv = m.uv; var n = m.normals; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (Mathf.Abs(n[t[i]].z) < 0.999f) continue; // front / back only
                float a = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f;
                Vector2 e1 = uv[t[i + 1]] - uv[t[i]], e2 = uv[t[i + 2]] - uv[t[i]];
                float ua = Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5f;
                if (a > 1e-6f) Assert.AreEqual(1f, ua / a, 1e-3f);
            }
        }
    
        [Test]
        public void Reveals_AreSquareToTheWall_NextToAMitredCorner()
        {
            // a sharp 60 degree corner and a rounded corner: the reveals of openings on the straight pieces must go
            // straight through (front and back points of one station face each other), not follow the mitre
            var path = Polyline.RoundCorners(new List<Node2> { Node2.Hard(0, 0), Node2.Hard(5, 0), Node2.Hard(7, 3.5f), Node2.Hard(7, 7) }, false,
                new[] { 0f, 0f, 1f, 0f }, new[] { 1, 1, 8, 1 });
            var spec = new WallSpec { path = path, thickness = 0.3f, top = 3f };
            spec.openings.Add(Hole(1.2f, 1f, 1f, 1.2f));
            spec.openings.Add(Hole(3.8f, 0.8f, 0.9f, 0.8f, OpeningKind.Window, OpeningShape.Circle));
            spec.openings.Add(Hole(5.9f, 0.6f, 1f, 1f));
            var m = Build(spec, out var mb, out var res);
            Assert.IsEmpty(res.warnings);
            AssertWatertight(m);
            var wp = res.path;
            var v = m.vertices;
            var t = m.GetTriangles(WallMesher.SlotJamb);
            int checkedFaces = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 g = Vector3.Cross(b - a, c - a);
                if (g.sqrMagnitude < 1e-12f) continue;
                float st = wp.Project((a + b + c) / 3f, 0f, out _);
                Vector3 n = wp.FaceNormal(wp.Piece(st));
                Assert.Less(Mathf.Abs(Vector3.Dot(g.normalized, n)), 1e-3f, $"reveal face at station {st:0.00} is slanted");
                checkedFaces++;
            }
            Assert.Greater(checkedFaces, 20);
        }

        [Test]
        public void Opening_TooCloseToTheInsideOfACorner_IsRefused()
        {
            var path = new List<Node2> { Node2.Hard(0, 0), Node2.Hard(4, 0), Node2.Hard(4, 4) };
            var spec = new WallSpec { path = path, thickness = 0.4f, top = 3f };
            // the right-hand side (front) of a left turn is the outside; the inside (back) is 0.2 m shorter
            spec.openings.Add(Hole(3.6f, 0.6f, 1f, 1f));
            Build(spec, out _, out var res);
            Assert.AreEqual(1, res.warnings.Count);
            StringAssert.Contains("too close to a sharp corner", res.warnings[0]);
        }

        static OpeningSpec Trimmed(OpeningSpec o, bool sill = false, TrimSides sides = TrimSides.Outside)
        {
            o.trim = true; o.trimSides = sides; o.trimWidth = 0.08f; o.trimDepth = 0.03f; o.trimSlot = null; o.jambSlot = null;
            o.sill = sill; o.sillDepth = 0.03f; o.sillOverhang = 0.04f; o.sillThickness = 0.05f;
            return o;
        }

        /// <summary>Each edge is used as often in one direction as in the other (the wall and its trims are closed solids).</summary>
        static void AssertClosed(Mesh m)
        {
            var v = m.vertices; var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = (Vector3Int.RoundToInt(v[t[i + j]] * 10000f), Vector3Int.RoundToInt(v[t[i + (j + 1) % 3]] * 10000f));
                    if (k.Item1 == k.Item2) continue;
                    directed[k] = directed.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            foreach (var kv in directed)
            {
                directed.TryGetValue((kv.Key.Item2, kv.Key.Item1), out int back);
                Assert.AreEqual(kv.Value, back, $"open edge {(Vector3)kv.Key.Item1 / 10000f} - {(Vector3)kv.Key.Item2 / 10000f}");
            }
        }

        [Test]
        public void TrimAndSill_StandOutOfTheFace_AndAreClosed()
        {
            var spec = Straight(6f, 0.2f, 3f);
            spec.openings.Add(Trimmed(Hole(2f, 1.2f, 0.9f, 1.3f), sill: true));
            spec.openings.Add(Trimmed(Hole(4.5f, 1f, 0f, 2.2f, OpeningKind.Door, OpeningShape.Arch), sides: TrimSides.Both));
            var m = Build(spec, out var mb, out var res);
            Assert.IsEmpty(res.warnings);
            AssertClosed(m);
            AssertNotMirrored(m, "trims");
            AssertNormalsMatchWinding(m, 0.2f);
            // the front is -Z for a wall along +X: face at 0.1, trim 3 cm more, sill 3 cm more than the trim
            Assert.AreEqual(-0.16f, m.bounds.min.z, 1e-4f, "the sill stands out furthest");
            Assert.AreEqual(0.13f, m.bounds.max.z, 1e-4f, "the door's trim on the back");
            Assert.Greater(mb.QuadCount, 10 * mb.TriangleCount);
        }

        [Test]
        public void DoorTrim_IsOpenAtTheBottom()
        {
            var spec = Straight(6f, 0.2f, 3f);
            spec.openings.Add(Trimmed(Hole(3f, 1f, 0f, 2.1f, OpeningKind.Door)));
            var m = Build(spec, out _, out var res);
            Assert.IsEmpty(res.warnings);
            var v = m.vertices;
            // nothing of the trim crosses the doorway at the floor
            foreach (var p in v)
                if (p.z < -0.1f + 1e-4f && p.y < 1e-4f) Assert.IsTrue(p.x <= 2.5f + 1e-4f || p.x >= 3.5f - 1e-4f, $"trim at the threshold {p}");
        }

        [Test]
        public void RoundTrim_AndOwnRevealMaterial_UseTheirSlots()
        {
            var spec = Straight(6f, 0.2f, 3f);
            var o = Trimmed(Hole(3f, 0.8f, 1.2f, 0.8f, OpeningKind.Window, OpeningShape.Circle));
            o.jambSlot = 4;
            o.trimSlot = 5;
            spec.openings.Add(o);
            var m = Build(spec, out _, out var res);
            Assert.IsEmpty(res.warnings);
            AssertClosed(m);
            Assert.AreEqual(0, m.GetTriangles(WallMesher.SlotJamb).Length, "the reveal uses the opening's own slot");
            Assert.Greater(m.GetTriangles(4).Length, 0);
            Assert.Greater(m.GetTriangles(5).Length, 0);
        }

        [Test]
        public void Trim_WithoutRoom_IsLeftOut()
        {
            var spec = Straight(6f, 0.2f, 3f);
            spec.openings.Add(Trimmed(Hole(0.45f, 0.8f, 1f, 1f), sill: true)); // the trim would pass the wall's start
            Build(spec, out _, out var res);
            Assert.AreEqual(1, res.warnings.Count);
            StringAssert.Contains("no room for its trim", res.warnings[0]);
        }

        [Test]
        public void Sill_WithoutRoom_IsLeftOut_AndTheTrimKept()
        {
            var bare = Straight(6f, 0.2f, 3f);
            bare.openings.Add(Trimmed(Hole(0.5f, 0.8f, 1f, 1f)));
            var trimOnly = Build(bare, out _, out var r0);
            Assert.IsEmpty(r0.warnings, "the trim alone fits");
            var spec = Straight(6f, 0.2f, 3f);
            spec.openings.Add(Trimmed(Hole(0.5f, 0.8f, 1f, 1f), sill: true)); // the sill's overhang would pass the wall's start
            var m = Build(spec, out _, out var res);
            Assert.AreEqual(1, res.warnings.Count);
            StringAssert.Contains("no room for its sill", res.warnings[0]);
            Assert.AreEqual(trimOnly.vertexCount, m.vertexCount, "the trim is kept, without the sill");
            AssertClosed(m);
        }
}
}
