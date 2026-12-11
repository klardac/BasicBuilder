using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Floor holes and stairwells, wall joins, roofs, mouldings, opening models, spiral stairs, rooms, cut targets, styles, material slots.</summary>
    public class FeatureTests
    {
        readonly List<Object> created = new List<Object>();
        Building b;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Feature Test Building", Vector3.zero);
            var g = b.GetLevels()[0];
            g.height = 3f;
            g.slabThickness = 0.2f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        BuildingLevel Ground => b.GetLevels()[0];

        static Mesh MeshOf(Component c) => c.GetComponent<MeshFilter>().sharedMesh;

        static Mesh ToMesh(MeshBuilder mb, List<Object> keep)
        {
            var m = mb.ToMesh("Test", null, false);
            keep.Add(m);
            return m;
        }

        /// <summary>Each edge is used as often in one direction as in the other (a union of closed solids).</summary>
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

        static void AssertNotMirrored(Mesh m)
        {
            var uv = m.uv; var t = m.triangles; var v = m.vertices;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector2 a = uv[t[i]], c1 = uv[t[i + 1]], c2 = uv[t[i + 2]];
                float signed = (c1.x - a.x) * (c2.y - a.y) - (c1.y - a.y) * (c2.x - a.x);
                Assert.LessOrEqual(signed, 1e-6f, $"mirrored texture at {v[t[i]]}");
            }
        }

        static float TopArea(Mesh m, float y)
        {
            var v = m.vertices; var t = m.triangles; var n = m.normals;
            float a = 0f;
            for (int i = 0; i < t.Length; i += 3)
                if (n[t[i]].y > 0.99f && Mathf.Abs(v[t[i]].y - y) < 1e-4f)
                    a += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f;
            return a;
        }

        // ------------------------------------------------------------------ floors

        [Test]
        public void FloorHole_CutsTheSlab_AndStaysClosed()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(6, 4), new PlanPoint(0, 4) }, Ground.transform);
            Assert.AreEqual(24f, TopArea(MeshOf(f), 0f), 1e-3f);
            var hole = PartOps.AddFloorHole(f);
            hole.width = 2f;
            hole.depth = 1f;
            BuilderSystem.Refresh(f, true);
            Assert.AreEqual(22f, TopArea(MeshOf(f), 0f), 1e-3f);
            AssertClosed(MeshOf(f));
            AssertNotMirrored(MeshOf(f));

            // a hole outside the floor is refused
            hole.transform.localPosition = new Vector3(20f, 0f, 20f);
            BuilderSystem.Refresh(f, true);
            Assert.AreEqual(24f, TopArea(MeshOf(f), 0f), 1e-3f);
            Assert.AreEqual(1, BuilderSystem.Warnings(f).Count);
        }

        [Test]
        public void StairsArrivingAtAFloor_CutTheirStairwell()
        {
            var upper = LevelOps.AddLevel(b, true);
            var f = PartOps.CreateFloor(new[] { new PlanPoint(-3, -1), new PlanPoint(3, -1), new PlanPoint(3, 8), new PlanPoint(-3, 8) }, upper.transform);
            float full = TopArea(MeshOf(f), 0f);
            var st = StairOps.Create(StairPreset.Straight, Ground.transform, Vector3.zero);
            BuilderSystem.Refresh(f);
            float cut = TopArea(MeshOf(f), 0f);
            Assert.Less(cut, full - 2f, "a stairwell of several square metres");
            Assert.IsEmpty(BuilderSystem.Warnings(f));
            AssertClosed(MeshOf(f));

            f.stairwells = false;
            BuilderSystem.Refresh(f);
            Assert.AreEqual(full, TopArea(MeshOf(f), 0f), 1e-3f);
        }

        // ------------------------------------------------------------------ wall joins

        [Test]
        public void WallsMeetingAtTheirEnds_AreMitred()
        {
            var a = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, Ground.transform, 0.2f);
            var c = PartOps.CreateWall(new[] { new PlanPoint(4, 0), new PlanPoint(4, 3) }, false, Ground.transform, 0.2f);
            BuilderSystem.Refresh(a, true);
            BuilderSystem.Refresh(c, true);
            // the outer corner is closed: both walls reach (4.1, -0.1)
            Assert.AreEqual(4.1f, MeshOf(a).bounds.max.x, 1e-4f);
            Assert.AreEqual(-0.1f, MeshOf(c).bounds.min.z, 1e-4f);
            AssertClosed(MeshOf(a));

            a.autoJoin = false;
            BuilderSystem.Refresh(a, true);
            Assert.AreEqual(4f, MeshOf(a).bounds.max.x, 1e-4f, "a square end");
        }

        [Test]
        public void WallEndingOnAnotherWall_StopsAtItsFace()
        {
            var main = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.3f);
            var tee = PartOps.CreateWall(new[] { new PlanPoint(3, 4), new PlanPoint(3, 0) }, false, Ground.transform, 0.2f);
            BuilderSystem.Refresh(tee, true);
            Assert.AreEqual(0.15f, MeshOf(tee).bounds.min.z, 1e-4f, "stops at the main wall's face");
            AssertClosed(MeshOf(tee));
            Assert.AreEqual(6f, MeshOf(main).bounds.size.x, 1e-4f, "the main wall is unchanged");
        }

        // ------------------------------------------------------------------ roofs

        [Test]
        public void EveryRoofType_IsClosedAndNotMirrored([Values(0, 1, 2, 3)] int type)
        {
            var spec = new RoofSpec
            {
                outline = PlanOps.ToNodes(new[] { new PlanPoint(-3, -2), new PlanPoint(3, -2), new PlanPoint(3, 2), new PlanPoint(-3, 2) }, true),
                type = (RoofType)type,
            };
            var mb = new MeshBuilder();
            var res = RoofMesher.Build(mb, spec);
            Assert.IsEmpty(res.warnings);
            var m = ToMesh(mb, created);
            AssertClosed(m);
            AssertNotMirrored(m);
            if (spec.type == RoofType.Gable)
                Assert.AreEqual(2f * Mathf.Tan(30f * Mathf.Deg2Rad) + 0.15f / Mathf.Cos(30f * Mathf.Deg2Rad), res.ridgeHeight, 1e-3f, "half the span times the slope, plus the thickness");
        }

        [Test]
        public void SlopedRoofWithoutSquareCorners_FallsBackToFlat_AndRoofOnWallSitsOnTop()
        {
            var spec = new RoofSpec
            {
                outline = PlanOps.ToNodes(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 2), new PlanPoint(2, 4), new PlanPoint(0, 4) }, true),
                type = RoofType.Hip,
            };
            var res = RoofMesher.Build(new MeshBuilder(), spec);
            Assert.AreEqual(RoofType.Flat, res.built);
            Assert.AreEqual(1, res.warnings.Count);

            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(5, 0), new PlanPoint(5, 4), new PlanPoint(0, 4) }, true, Ground.transform, 0.2f);
            var roof = RoofOps.OnWall(w);
            Assert.AreEqual(BuilderSystem.Describe(w).Top, roof.transform.localPosition.y, 1e-4f);
            Assert.AreEqual(RoofType.Gable, roof.type);
            AssertClosed(MeshOf(roof));
        }

        static readonly Dictionary<string, Vector2[]> Plans = new Dictionary<string, Vector2[]>
        {
            ["L"] = Corners(0, 0, 10, 0, 10, 4, 4, 4, 4, 9, 0, 9),
            ["L, unequal wings"] = Corners(0, 0, 10, 0, 10, 5, 3, 5, 3, 9, 0, 9),
            ["T"] = Corners(0, 0, 12, 0, 12, 4, 8, 4, 8, 9, 4, 9, 4, 4, 0, 4),
            ["U"] = Corners(0, 0, 12, 0, 12, 8, 9, 8, 9, 4, 3, 4, 3, 8, 0, 8),
            ["cross"] = Corners(4, 0, 8, 0, 8, 4, 12, 4, 12, 8, 8, 8, 8, 12, 4, 12, 4, 8, 0, 8, 0, 4, 4, 4),
            ["bay"] = Corners(0, 0, 10, 0, 10, 6, 6, 6, 6, 6.5f, 4, 6.5f, 4, 6, 0, 6),
        };

        static Vector2[] Corners(params float[] xz)
        {
            var r = new Vector2[xz.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = new Vector2(xz[2 * i], xz[2 * i + 1]);
            return r;
        }

        static RoofSpec Roof(string plan, RoofType type, float turn = 0f, float overhang = 0.3f)
        {
            var outline = new List<Node2>();
            foreach (var p in Plans[plan]) outline.Add(new Node2(Polyline.Rotate(p, turn * Mathf.Deg2Rad), true));
            return new RoofSpec { outline = outline, type = type, pitch = 45f, overhang = overhang };
        }

        [Test]
        public void RoofOverWings_IsClosed(
            [Values("L", "L, unequal wings", "T", "U", "cross", "bay")] string plan, [Values(RoofType.Hip, RoofType.Gable)] RoofType type,
            [Values(0f, 33f)] float turn, [Values(0f, 0.3f)] float overhang)
        {
            var mb = new MeshBuilder();
            var res = RoofMesher.Build(mb, Roof(plan, type, turn, overhang));
            Assert.IsEmpty(res.warnings);
            Assert.AreEqual(type, res.built);
            AssertClosed(ToMesh(mb, created));
        }

        [Test]
        public void RoofOverAnL_HasAHipOrAGable_AndAValley()
        {
            // how high the underside of the eaves' plane is over a point: 45 degrees, so as far as the point is in
            float Height(RoofType type, float x, float z)
            {
                var mb = new MeshBuilder();
                var spec = Roof("L", type);
                RoofMesher.Build(mb, spec);
                var go = new GameObject("Roof");
                created.Add(go);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = ToMesh(mb, created);
                Physics.SyncTransforms();
                Assert.IsTrue(mc.Raycast(new Ray(new Vector3(x, 50f, z), Vector3.down), out var hit, 100f), $"a roof over {x}, {z}");
                return hit.point.y - 0.15f / Mathf.Cos(45f * Mathf.Deg2Rad);
            }
            foreach (var type in new[] { RoofType.Hip, RoofType.Gable })
            {
                Assert.AreEqual(2f, Height(type, 6f, 2.0001f), 2e-3f, "the ridge of one wing");
                Assert.AreEqual(2f, Height(type, 2.0001f, 6f), 2e-3f, "and of the other");
                Assert.AreEqual(0.5f, Height(type, 3.5f, 3.5f), 2e-3f, "a valley from the inner corner");
                Assert.AreEqual(0.5f, Height(type, 0.5f, 0.7f), 2e-3f, "a hip at the outer corner");
            }
            Assert.AreEqual(0.5f, Height(RoofType.Hip, 9.5f, 2.0001f), 2e-3f, "hip: the wing's end slopes");
            Assert.AreEqual(2f, Height(RoofType.Gable, 9.5f, 2.0001f), 2e-3f, "gable: the ridge goes on to the wing's end");
        }

        BuilderRoof RoofOn(out BuilderWall w, RoofType type = RoofType.Gable)
        {
            w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(8, 0), new PlanPoint(8, 5), new PlanPoint(0, 5) }, true, Ground.transform, 0.2f);
            var r = RoofOps.OnWall(w);
            r.type = type;
            BuilderSystem.Refresh(r, true);
            return r;
        }

        /// <summary>The roof's own surface is hit straight down at a point of its plan.</summary>
        static bool Covered(BuilderRoof r, float x, float z)
        {
            Physics.SyncTransforms();
            return r.GetComponent<MeshCollider>().Raycast(new Ray(r.transform.TransformPoint(new Vector3(x, 50f, z)), Vector3.down), out _, 100f);
        }

        [Test]
        public void RoofWindow_CutsTheRoof_AndLiesOnIt([Values(RoofType.Gable, RoofType.Hip, RoofType.Shed, RoofType.Flat)] RoofType type)
        {
            var r = RoofOn(out _, type);
            Assert.IsTrue(Covered(r, 4f, 1.2f));
            var w = RoofOps.AddWindow(r, new Vector2(4f, 1.2f));
            Assert.IsEmpty(BuilderSystem.Warnings(r));
            Assert.IsFalse(Covered(r, 4f, 1.2f), "open in the middle");
            Assert.IsFalse(Covered(r, 4.35f, 1.2f), "and out to its sides");
            Assert.IsTrue(Covered(r, 4.5f, 1.2f), "closed beside it");
            AssertClosed(MeshOf(r));
            AssertClosed(MeshOf(w));
            float lean = Vector3.Angle(w.transform.forward, Vector3.up);
            Assert.AreEqual(type == RoofType.Flat ? 0f : 30f, lean, 0.1f, "it leans like the roof");
            // moved, its hole goes along and it settles on the roof there
            w.transform.localPosition = new Vector3(2.5f, 9f, 1.2f);
            BuilderSystem.RefreshAll();
            Assert.IsTrue(Covered(r, 4f, 1.2f), "the old hole is closed");
            Assert.IsFalse(Covered(r, 2.5f, 1.2f));
            Assert.Less(w.transform.localPosition.y, 4f, "back on the roof");
            // a window across the ridge is not cut
            if (type != RoofType.Gable) return;
            w.transform.localPosition = new Vector3(4f, 0f, 2.5f);
            BuilderSystem.RefreshAll();
            Assert.AreEqual(1, BuilderSystem.Warnings(r).Count);
            Assert.IsTrue(Covered(r, 4f, 2.4f));
        }

        [Test]
        public void RoofWindow_IsKeptByABake()
        {
            var r = RoofOn(out _);
            var w = RoofOps.AddWindow(r, new Vector2(4f, 1.2f)).gameObject;
            var c = RoofOps.AddChimney(r, new Vector2(2f, 3.2f)).gameObject;
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            foreach (var go in new[] { w, c })
            {
                Assert.IsTrue(go.GetComponent<BuilderRoofWindow>() == null && go.GetComponent<BuilderChimney>() == null);
                Assert.Greater(go.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);
            }
        }

        [Test]
        public void Ceiling_ClosesTheRoomOnTheWalls()
        {
            var r = RoofOn(out var w);
            float Over(float x, float z)
            {
                Physics.SyncTransforms();
                Assert.IsTrue(r.GetComponent<MeshCollider>().Raycast(new Ray(w.transform.TransformPoint(new Vector3(x, 1f, z)), Vector3.up), out var hit, 50f));
                return hit.point.y - r.transform.position.y;
            }
            Assert.Greater(Over(4f, 2.4f), 1f, "open up to the ridge");
            r.ceiling = true;
            BuilderSystem.Refresh(r);
            Assert.AreEqual(0f, Over(4f, 2.4f), 1e-3f);
            Assert.AreEqual(0f, Over(0.15f, 0.15f), 1e-3f, "into the corners");
            AssertClosed(MeshOf(r));
        }

        [Test]
        public void Chimney_RisesOverTheRidge()
        {
            var r = RoofOn(out _);
            var c = RoofOps.AddChimney(r, new Vector2(2f, 3.2f));
            c.pots = 0;
            foreach (float pitch in new[] { 30f, 50f })
            {
                r.pitch = pitch;
                BuilderSystem.RefreshAll();
                AssertClosed(MeshOf(c));
                float ridge = MeshOf(r).bounds.max.y + r.transform.position.y, top = MeshOf(c).bounds.max.y + c.transform.position.y;
                Assert.AreEqual(ridge + c.overRidge + 0.08f, top, 2e-3f, $"over the ridge and its cap, at {pitch}");
                Assert.Less(MeshOf(c).bounds.min.y, 0f, "its foot is in the roof");
                Assert.AreEqual(0f, Vector3.Angle(c.transform.up, Vector3.up), 1e-2f, "upright");
            }
        }

        [Test]
        public void RoofOnAWallThatHasOne_IsTheSameRoof()
        {
            var r = RoofOn(out var w);
            Assert.AreSame(r, RoofOps.OnWall(w));
            r.wall = null; // an older roof, not tied to its wall
            Assert.AreSame(r, RoofOps.OnWall(w));
        }

        [Test]
        public void SlabWithHolesSideBySide_IsClosed()
        {
            List<Node2> Box(float x0, float z0, float x1, float z1) => new List<Node2> { Node2.Hard(x0, z0), Node2.Hard(x1, z0), Node2.Hard(x1, z1), Node2.Hard(x0, z1) };
            var mb = new MeshBuilder();
            Shapes.Slab(mb, Box(0, 0, 8, 5), new List<List<Node2>> { Box(1, 1, 2, 2.5f), Box(4, 1.7f, 5, 3) }, 0f, 0.2f, 2, 0, 1);
            AssertClosed(ToMesh(mb, created));
        }

        Material Mat(string name)
        {
            var m = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            created.Add(m);
            return m;
        }

        static string[] Materials(Component c)
        {
            var r = c.GetComponent<MeshRenderer>().sharedMaterials;
            return System.Array.ConvertAll(r, m => m != null ? m.name : "none");
        }

        [Test]
        public void Theme_ColoursWhatHasNoMaterialOfItsOwn()
        {
            var theme = ScriptableObject.CreateInstance<BuildingTheme>();
            created.Add(theme);
            theme.wallOutside = Mat("outside"); theme.wallInside = Mat("inside"); theme.floor = Mat("floor");
            b.theme = theme;
            var room = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(8, 0), new PlanPoint(8, 5), new PlanPoint(0, 5) }, true, Ground.transform, 0.2f);
            var clockwise = PartOps.CreateWall(new[] { new PlanPoint(20, 0), new PlanPoint(20, 5), new PlanPoint(28, 5), new PlanPoint(28, 0) }, true, Ground.transform, 0.2f);
            var partition = PartOps.CreateWall(new[] { new PlanPoint(4, 0.5f), new PlanPoint(4, 4) }, false, Ground.transform, 0.1f);
            var mine = PartOps.CreateWall(new[] { new PlanPoint(40, 0), new PlanPoint(44, 0) }, false, Ground.transform, 0.1f);
            mine.frontMaterial = Mat("mine");
            BuilderSystem.RefreshAll();
            Assert.AreEqual("outside", Materials(room)[0], "a room's front is out");
            CollectionAssert.Contains(Materials(room), "inside");
            Assert.AreEqual("inside", Materials(clockwise)[0], "drawn the other way round its front is in");
            CollectionAssert.DoesNotContain(Materials(partition), "outside");
            Assert.AreEqual("mine", Materials(mine)[0], "its own material stays");
            theme.wallInside = Mat("new inside");
            BuilderSystem.RefreshAll();
            CollectionAssert.Contains(Materials(partition), "new inside", "changing the theme changes the parts");
            Assert.AreEqual(1, ThemeOps.UseEverywhere(b));
            BuilderSystem.RefreshAll();
            Assert.AreEqual("new inside", Materials(mine)[0]);
        }

        /// <summary>The heights of the triangles of a submesh that shows this material.</summary>
        static (float low, float high) Heights(Component c, string material)
        {
            var mesh = MeshOf(c);
            int s = System.Array.IndexOf(Materials(c), material);
            Assert.GreaterOrEqual(s, 0, material + " is on it");
            float low = float.MaxValue, high = float.MinValue;
            var v = mesh.vertices;
            foreach (int i in mesh.GetTriangles(s)) { low = Mathf.Min(low, v[i].y); high = Mathf.Max(high, v[i].y); }
            return (low, high);
        }

        [Test]
        public void WallsLowerPart_EndsAtItsHeight()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(8, 0), new PlanPoint(8, 5), new PlanPoint(0, 5) }, true, Ground.transform, 0.2f);
            w.frontMaterial = w.backMaterial = Mat("paint");
            w.wainscotMaterial = Mat("tiles");
            w.wainscotHeight = 1.2f;
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(4f, 0.9f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 1.2f; o.height = 1.2f;
            BuilderSystem.Refresh(w, true);
            AssertClosed(MeshOf(w));
            var (low, high) = Heights(w, "tiles");
            Assert.AreEqual(0f, low, 1e-4f);
            Assert.AreEqual(1.2f, high, 1e-4f);
            Assert.Greater(Heights(w, "paint").high, 2f);
        }

        [Test]
        public void PaintRoom_UpToAHeight_LeavesTheRest()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(8, 0), new PlanPoint(8, 5), new PlanPoint(0, 5) }, true, Ground.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            Assert.Greater(RoomOps.PaintRoom(Ground, new Vector2(4f, 2f), Mat("paint")), 0);
            Assert.Greater(RoomOps.PaintRoom(Ground, new Vector2(4f, 2f), Mat("tiles"), 1f), 0);
            BuilderSystem.Refresh(w, true);
            Assert.AreEqual(1f, Heights(w, "tiles").high, 1e-4f);
            Assert.Greater(Heights(w, "paint").high, 2f, "the paint over the tiles stays");
            RoomOps.PaintRoom(Ground, new Vector2(4f, 2f), Mat("white"));
            BuilderSystem.Refresh(w, true);
            CollectionAssert.DoesNotContain(Materials(w), "tiles", "painted all the way, the tiles go");
        }

        [Test]
        public void RoofDetails_AreClosed([Values(RoofType.Flat, RoofType.Shed, RoofType.Gable, RoofType.Hip)] RoofType type)
        {
            var r = RoofOn(out _, type);
            int plain = MeshOf(r).triangles.Length;
            r.gutters = r.ridgeTiles = true;
            r.parapet = 0.5f;
            BuilderSystem.Refresh(r);
            AssertClosed(MeshOf(r));
            Assert.Greater(MeshOf(r).triangles.Length, plain);
            if (type == RoofType.Flat) Assert.AreEqual(r.thickness + 0.5f, MeshOf(r).bounds.max.y, 1e-3f, "the parapet's top");
            else Assert.AreEqual(b.transform.position.y, r.transform.TransformPoint(MeshOf(r).bounds.min).y, 1e-3f, "the downpipes reach the ground");
        }

        [Test]
        public void DoorLeaf_HasItsDesign([Values(LeafDesign.Plain, LeafDesign.Panels, LeafDesign.Glazed)] LeafDesign design)
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            var go = new GameObject("Door");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 0f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = 1f; o.height = 2.1f;
            BuilderSystem.Refresh(w, true);
            var m = OpeningOps.AddModel(o);
            m.leafDesign = design;
            m.handle = true;
            m.glassMaterial = Mat("glass"); m.handleMaterial = Mat("handle"); m.leafMaterial = Mat("leaf");
            BuilderSystem.Refresh(m, true);
            var leaf = m.GetComponent<BuilderDoor>().leaves[0];
            AssertClosed(leaf.GetComponent<MeshFilter>().sharedMesh);
            CollectionAssert.AreEqual(design == LeafDesign.Glazed ? new[] { "glass", "leaf", "handle" } : new[] { "leaf", "handle" }, Materials(leaf));
            Assert.AreEqual(leaf.GetComponent<MeshFilter>().sharedMesh.subMeshCount, Materials(leaf).Length);
            Assert.AreEqual(m.leafThickness, leaf.GetComponent<BoxCollider>().size.z, 1e-4f, "its collider is the leaf alone, not the handles");
            // and when the leaf is part of the model
            m.openable = false;
            BuilderSystem.Refresh(m);
            AssertClosed(MeshOf(m));
            CollectionAssert.Contains(Materials(m), "handle");
        }

        [Test]
        public void WindowExtras_AreClosed_AndOutsideTheWall()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.3f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 0.9f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 1.2f; o.height = 1.4f;
            BuilderSystem.Refresh(w, true);
            var m = OpeningOps.AddModel(o);
            m.frameMaterial = Mat("frame");
            m.shutters = m.flowerBox = true;
            m.shutterMaterial = Mat("shutter");
            m.sashAngle = 60f;
            BuilderSystem.Refresh(m, true);
            AssertClosed(MeshOf(m));
            var mesh = MeshOf(m);
            foreach (int i in mesh.GetTriangles(System.Array.IndexOf(Materials(m), "shutter")))
                Assert.GreaterOrEqual(mesh.vertices[i].z, 0.15f - 1e-4f, "on the wall's outer face");
        }

        [Test]
        public void RailingDetails_AreClosed([Values(PostCap.Flat, PostCap.Pyramid, PostCap.Ball)] PostCap cap)
        {
            var r = RailingOps.Create(new[] { new PlanPoint(0, 0), new PlanPoint(3, 0), new PlanPoint(3, 2) }, false, Ground.transform, Vector3.zero);
            float before = MeshOf(r).bounds.max.y;
            r.postCap = cap;
            r.turnedBalusters = true;
            BuilderSystem.Refresh(r);
            AssertClosed(MeshOf(r));
            Assert.Greater(MeshOf(r).bounds.max.y, before + 0.03f, "the caps rise over the handrail");
        }

        [Test]
        public void SizeCube_StretchesItsSide_OrBothWithCtrl()
        {
            // a 2 m size; the +end dragged 0.5 m out (1.5 m from the middle)
            Assert.AreEqual(2.5f, PartHandles.Resize(2f, 1.5f, false, 0.05f, 0.1f, out float shift), 1e-5f);
            Assert.AreEqual(0.25f, shift, 1e-5f, "the middle follows by half: the other end stays");
            Assert.AreEqual(3f, PartHandles.Resize(2f, 1.5f, true, 0.05f, 0.1f, out shift), 1e-5f);
            Assert.AreEqual(0f, shift, 1e-5f, "both ends: the middle stays");
            Assert.AreEqual(0.1f, PartHandles.Resize(2f, -5f, false, 0.05f, 0.1f, out _), 1e-5f, "never under the smallest");
        }

        [Test]
        public void FloorEdges_CarryOnTheTopsTiles()
        {
            var mb = new MeshBuilder();
            var box = new List<Node2> { Node2.Hard(2.2f, -2f), Node2.Hard(4.2f, -2f), Node2.Hard(4.2f, -0.1f), Node2.Hard(2.2f, -0.1f) };
            Shapes.Slab(mb, box, new List<List<Node2>>(), -0.15f, 0f, 2, 0, 1);
            var m = ToMesh(mb, created);
            AssertClosed(m);
            AssertNotMirrored(m);
            var v = m.vertices; var uv = m.uv; var n = m.normals;
            foreach (int i in m.GetTriangles(2))
            {
                if (Mathf.Abs(v[i].y) > 1e-4f) continue; // the edges' top
                if (n[i].z < -0.9f) Assert.AreEqual(v[i].x, uv[i].x, 1e-4f, "the front edge goes on with the top's x");
                if (n[i].x > 0.9f) Assert.AreEqual(v[i].z, uv[i].x, 1e-4f, "the side edge with its z");
                Assert.AreEqual(0f, uv[i].y, 1e-4f, "from the top down");
            }
        }

        [Test]
        public void Moulding_StopsAtShutters()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(8, 0) }, false, Ground.transform, 0.25f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(4f, 0.9f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 1.2f; o.height = 1.4f;
            BuilderSystem.Refresh(w, true);
            var model = OpeningOps.AddModel(o);
            model.shutters = true;
            var md = MouldingOps.Add(w, MouldingPreset.StringCourse, MouldingSides.Front);
            md.anchor = MouldingAnchor.Bottom; md.height = 1.2f;
            BuilderSystem.RefreshAll();
            float near = 4f - 0.6f - 0.6f, far = 4f + 0.6f + 0.6f; // the shutters reach half the window's width out
            Assert.IsFalse(MeshOf(md).vertices.Any(p => p.x > near + 0.01f && p.x < far - 0.01f), "nothing over the shutters");
            Assert.IsTrue(MeshOf(md).vertices.Any(p => p.x < 1f), "it runs on beside them");
        }

        [Test]
        public void Solar_LiesOnTheRoof([Values(RoofType.Gable, RoofType.Flat)] RoofType type, [Values(SolarKind.Panels, SolarKind.WaterHeater)] SolarKind kind)
        {
            var r = RoofOn(out _, type);
            var s = RoofOps.AddSolar(r, kind, new Vector2(4f, 1.2f));
            AssertClosed(MeshOf(s));
            float lean = Vector3.Angle(s.transform.forward, Vector3.up);
            Assert.AreEqual(type == RoofType.Flat ? 0f : 30f, lean, 0.1f);
            Assert.Greater(r.transform.InverseTransformPoint(s.transform.position).y, 0.1f, "on the roof's surface");
            if (type == RoofType.Flat) Assert.Greater(MeshOf(s).bounds.size.z, 0.5f, "tilted up on legs");
            if (kind == SolarKind.WaterHeater && type != RoofType.Flat) Assert.Greater(MeshOf(s).bounds.size.y, s.rows * s.panelLength + 0.4f, "the tank along the top");
        }

        [Test]
        public void Rug_LiesOnItsFloor()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(6, 4), new PlanPoint(0, 4) }, Ground.transform);
            f.topOffset = 0.05f;
            BuilderSystem.Refresh(f, true);
            var rug = PartOps.AddRug(f, new Vector2(2f, 2f));
            rug.cornerRadius = 0.3f;
            rug.transform.localPosition = new Vector3(2f, 1f, 2f); // lifted: it falls back
            rug.transform.localRotation = Quaternion.Euler(20f, 30f, 0f); // tipped: it lies flat, still turned
            BuilderSystem.RefreshAll();
            AssertClosed(MeshOf(rug));
            Assert.AreEqual(0.05f, rug.transform.localPosition.y, 1e-4f);
            Assert.AreEqual(0f, Vector3.Angle(rug.transform.up, Vector3.up), 1e-2f);
            Assert.AreEqual(30f, rug.transform.localEulerAngles.y, 0.1f);
            Assert.AreEqual(rug.thickness, MeshOf(rug).bounds.size.y, 1e-4f);
        }

        [Test]
        public void RoofFollowsItsWall()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(8, 0), new PlanPoint(8, 5), new PlanPoint(0, 5) }, true, Ground.transform, 0.2f);
            var roof = RoofOps.OnWall(w);
            Assert.AreSame(w, roof.Wall);
            // an L, thicker, moved and on a higher level
            w.points = new List<PlanPoint> { new PlanPoint(0, 0), new PlanPoint(8, 0), new PlanPoint(8, 5), new PlanPoint(4, 5), new PlanPoint(4, 9), new PlanPoint(0, 9) };
            w.thickness = 0.3f;
            w.transform.localPosition = new Vector3(2f, 0f, 1f);
            Ground.height += 0.5f;
            BuilderSystem.RefreshAll();
            Assert.AreEqual(6, roof.points.Count);
            Assert.AreEqual(0.3f, roof.gableThickness, 1e-5f);
            Assert.IsEmpty(BuilderSystem.Warnings(roof), "an L slopes too");
            float left = float.MaxValue;
            foreach (var p in roof.points) left = Mathf.Min(left, p.position.x);
            Assert.AreEqual(-0.15f, left, 1e-4f, "out to the outer face");
            Assert.AreEqual(w.transform.TransformPoint(Vector3.up * BuilderSystem.Describe(w).Top).y, roof.transform.position.y, 1e-4f);
            Assert.AreEqual(2f, roof.transform.localPosition.x, 1e-4f);
            // set free it stays
            roof.wall = null;
            w.thickness = 0.5f;
            BuilderSystem.RefreshAll();
            Assert.AreEqual(0.3f, roof.gableThickness, 1e-5f);
            Assert.AreSame(w, RoofOps.WallUnder(roof), "and finds its wall again");
        }

        // ------------------------------------------------------------------ mouldings

        [Test]
        public void Skirting_StopsAtDoors_AndIsClosed()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            var door = new GameObject("Door");
            door.transform.SetParent(w.transform, false);
            door.transform.localPosition = new Vector3(3f, 0f, 0f);
            var o = door.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door;
            o.width = 1f;
            o.height = 2.1f;
            BuilderSystem.Refresh(w, true);
            var md = MouldingOps.Add(w, MouldingPreset.Skirting, MouldingSides.Both);
            var m = MeshOf(md);
            AssertClosed(m);
            AssertNotMirrored(m);
            foreach (var p in m.vertices) Assert.IsTrue(p.x <= 2.5f + 1e-4f || p.x >= 3.5f - 1e-4f, $"skirting in the doorway at {p}");
            Assert.AreEqual(0.1f, m.bounds.max.y, 1e-4f);

            var cornice = MouldingOps.Add(w, MouldingPreset.Cornice);
            Assert.AreEqual(BuilderSystem.Describe(w).Top, MeshOf(cornice).bounds.max.y, 1e-4f, "under the wall's top");
        }

        // ------------------------------------------------------------------ opening models

        [Test]
        public void GeneratedModel_FollowsTheHole()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.25f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 1.2f;
            o.height = 1.4f;
            var m = OpeningOps.AddModel(o);
            BuilderSystem.Refresh(w, true);
            var mesh = MeshOf(m);
            AssertClosed(mesh);
            Assert.AreEqual(1.2f, mesh.bounds.size.x, 1e-4f);
            Assert.AreEqual(1.4f, mesh.bounds.size.y, 1e-4f);

            o.width = 2f;
            BuilderSystem.Refresh(m);
            Assert.AreEqual(2f, MeshOf(m).bounds.size.x, 1e-4f);

            // bake keeps the model's mesh
            Assert.Greater(BakeOps.Bake(new[] { w.gameObject }), 1);
            Assert.IsNull(go.GetComponent<BuilderOpeningModel>());
            StringAssert.StartsWith("Baked", go.GetComponent<MeshFilter>().sharedMesh.name);
        }

        // ------------------------------------------------------------------ spiral stairs, rooms

        [Test]
        public void SpiralStairs_ReachTheNextLevel()
        {
            var st = StairOps.CreateSpiral(Ground.transform, Vector3.zero);
            var mesh = MeshOf(st);
            AssertClosed(mesh);
            AssertNotMirrored(mesh);
            var spec = BuilderSystem.Describe(st);
            Assert.AreEqual(3f, spec.rise, 1e-4f);
            Assert.AreEqual(16, SpiralMesher.Steps(spec), "3 m at about 19 cm");
            Assert.AreEqual(3f + spec.railingHeight, mesh.bounds.max.y, 1e-3f, "the column reaches the handrail");
        }

        [Test]
        public void Rooms_AreFound_AndGetFloors()
        {
            foreach (var (a, c) in new[] { ((0f, 0f), (6f, 0f)), ((6f, 0f), (6f, 4f)), ((6f, 4f), (0f, 4f)), ((0f, 4f), (0f, 0f)), ((3f, 0f), (3f, 4f)) })
                PartOps.CreateWall(new[] { new PlanPoint(a.Item1, a.Item2), new PlanPoint(c.Item1, c.Item2) }, false, Ground.transform, 0.2f);
            var rooms = RoomOps.FindRooms(Ground);
            Assert.AreEqual(2, rooms.Count);
            Assert.AreEqual(2, RoomOps.AddFloors(Ground));
            Assert.AreEqual(0, RoomOps.AddFloors(Ground), "rooms with a floor are left alone");
        }

        // ------------------------------------------------------------------ imported meshes

        [Test]
        public void CutTarget_CutsAnImportedMesh_AndRestoresIt()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(cube);
            cube.transform.localScale = new Vector3(4f, 3f, 0.3f);
            var original = cube.GetComponent<MeshFilter>().sharedMesh;
            var o = OpeningOps.AddToMesh(cube);
            Assert.IsNotNull(o);
            var cut = cube.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreNotSame(original, cut);
            Assert.Greater(cut.triangles.Length, original.triangles.Length);
            Assert.IsEmpty(BuilderSystem.Warnings(cube.GetComponent<BuilderCutTarget>()));

            Object.DestroyImmediate(o.gameObject);
            BuilderSystem.Refresh(cube.GetComponent<BuilderCutTarget>());
            Assert.AreSame(original, cube.GetComponent<MeshFilter>().sharedMesh, "no openings: the original again");
        }

        // ------------------------------------------------------------------ styles, material slots, scene warnings

        [Test]
        public void Styles_ApplyToOpeningsAndWalls()
        {
            var os = ScriptableObject.CreateInstance<OpeningStyle>();
            created.Add(os);
            os.width = 0.9f; os.height = 1.1f; os.trim = true; os.sill = true; os.model = StyleModel.Generated; os.columns = 3;
            var ws = ScriptableObject.CreateInstance<WallStyle>();
            created.Add(ws);
            ws.thickness = 0.35f; ws.skirting = true;

            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            StyleOps.Apply(ws, w);
            Assert.AreEqual(0.35f, w.thickness, 1e-5f);
            Assert.AreEqual(1, w.GetComponentsInChildren<BuilderMoulding>().Length);

            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            StyleOps.Apply(os, o);
            Assert.IsTrue(o.trim && o.sill);
            Assert.AreEqual(0.9f, o.width, 1e-5f);
            Assert.AreEqual(3, go.GetComponent<BuilderOpeningModel>().columns);

            os.model = StyleModel.None;
            StyleOps.Apply(os, o);
            Assert.IsNull(go.GetComponent<BuilderOpeningModel>());
        }

        [Test]
        public void MaterialSlots_NameTheFieldOfEveryTriangle()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.trim = true;
            BuilderSystem.Refresh(w, true);
            var mesh = MeshOf(w);
            var map = BuilderSystem.SlotsOf(mesh);
            Assert.IsNotNull(map);
            var fields = new HashSet<string>();
            for (int s = 0; s < mesh.subMeshCount; s++)
                for (int t = 0; t < mesh.GetTriangles(s).Length / 3; t++)
                {
                    Assert.IsTrue(map.Find(s, t, out var owner, out string field), $"triangle {t} of submesh {s} has no field");
                    fields.Add(owner.name + "." + field);
                }
            CollectionAssert.IsSupersetOf(fields, new[] { w.name + ".frontMaterial", w.name + ".backMaterial", w.name + ".edgeMaterial", w.name + ".jambMaterial", "Window.trimMaterial" });
        }

        [Test]
        public void RefusedOpening_IsListedForTheSceneView()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 4) }, false, Ground.transform, 0.2f);
            var go = new GameObject("Corner Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(4f, 1f, 0f); // on the sharp corner
            var o = go.AddComponent<BuilderOpening>();
            o.snapToWall = false;
            o.width = 1f;
            BuilderSystem.Refresh(w, true);
            Assert.IsTrue(BuilderSystem.OpeningIssues.ContainsKey(o.GetInstanceID()));
        }
    
        [Test]
        public void RoundColumnCaps_AreQuads()
        {
            foreach (var section in new[] { ColumnSection.Round, ColumnSection.Polygon })
            {
                var spec = new ColumnSpec { section = section, sides = section == ColumnSection.Round ? 24 : 8, height = 3f };
                var mb = new MeshBuilder();
                var res = ColumnMesher.Build(mb, spec);
                Assert.AreEqual(0, res.triangles, $"{section}: the caps are strips of quads, not a fan of triangles");
                AssertClosed(ToMesh(mb, created));
            }
        }

        [Test]
        public void SlopedRoof_BackToARectangle()
        {
            var r = RoofOps.Create(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(7, 4), new PlanPoint(0, 4) }, Ground.transform, Vector3.up * 3f);
            Assert.IsFalse(RoofOps.IsRectangle(r));
            Assert.AreEqual(RoofType.Flat, RoofMesher.Build(new MeshBuilder(), BuilderSystem.Describe(r)).built);
            RoofOps.MakeRectangle(r);
            Assert.IsTrue(RoofOps.IsRectangle(r));
            Assert.IsEmpty(BuilderSystem.Warnings(r));
            Assert.AreEqual(RoofType.Gable, RoofMesher.Build(new MeshBuilder(), BuilderSystem.Describe(r)).built);
        }
}
}
