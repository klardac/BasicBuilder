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
        public void SlopedRoofOnAnLShape_FallsBackToFlat_AndRoofOnWallSitsOnTop()
        {
            var spec = new RoofSpec
            {
                outline = PlanOps.ToNodes(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 2), new PlanPoint(2, 2), new PlanPoint(2, 4), new PlanPoint(0, 4) }, true),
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
