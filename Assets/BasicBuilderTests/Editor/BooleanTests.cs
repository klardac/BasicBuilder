using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// Boolean cutters: woven into walls and floors (rectangles, diamonds, cylinders, niches, doors), true booleans with
    /// the quad pass (spheres, roofs, forced mode), imported meshes, moving and removing cutters, undo, slots and bake.
    /// </summary>
    public class BooleanTests
    {
        readonly List<Object> created = new List<Object>();
        Building b;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            b = LevelOps.CreateBuilding("Boolean Test Building", Vector3.zero);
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
            Undo.ClearAll();
        }

        BuildingLevel Ground => b.GetLevels()[0];

        static Mesh MeshOf(Component c) => c.GetComponent<MeshFilter>().sharedMesh;

        BuilderBooleanCutter Cutter(PrimitiveType shape, Vector3 position, Vector3 scale, Quaternion rotation, CutterMode mode = CutterMode.Auto)
        {
            var go = GameObject.CreatePrimitive(shape);
            created.Add(go);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            var c = go.AddComponent<BuilderBooleanCutter>();
            c.mode = mode;
            Assert.IsFalse(go.GetComponent<Renderer>().enabled, "a cutter hides its own renderer");
            return c;
        }

        BuilderWall Wall()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            return w;
        }

        static string How(BuilderBooleanCutter c, Object part) => BuilderSystem.ReportOf(c).Where(r => r.part == part).Select(r => r.how).FirstOrDefault();

        // ------------------------------------------------------------------ measuring

        static void AssertClosed(Mesh m)
        {
            var v = m.vertices; var t = m.triangles;
            var directed = new Dictionary<(Vector3Int, Vector3Int), int>();
            for (int i = 0; i < t.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    var k = (Vector3Int.RoundToInt(v[t[i + j]] * 1000f), Vector3Int.RoundToInt(v[t[i + (j + 1) % 3]] * 1000f));
                    if (k.Item1 == k.Item2) continue;
                    directed[k] = directed.TryGetValue(k, out int c) ? c + 1 : 1;
                }
            int open = 0;
            string first = null;
            foreach (var kv in directed)
            {
                directed.TryGetValue((kv.Key.Item2, kv.Key.Item1), out int back);
                if (kv.Value != back) { open++; first ??= $"{(Vector3)kv.Key.Item1 / 1000f} - {(Vector3)kv.Key.Item2 / 1000f}"; }
            }
            Assert.AreEqual(0, open, $"{open} open edges, the first {first}");
        }

        /// <summary>The area of the triangles that face this way (in the mesh's space).</summary>
        static float Facing(Mesh m, Vector3 dir, float? at = null)
        {
            var v = m.vertices; var t = m.triangles;
            float a = 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (at.HasValue && Mathf.Abs(Vector3.Dot(v[t[i]], dir) - at.Value) > 1e-3f) continue; // only the plane at this distance
                if (n.magnitude > 1e-9f && Vector3.Dot(n.normalized, dir) > 0.99f) a += n.magnitude * 0.5f;
            }
            return a;
        }

        /// <summary>The share of triangles that pair up with the next one into a flat quad (as the meshers write quads).</summary>
        static float QuadShare(Mesh m)
        {
            var v = m.vertices;
            int paired = 0, total = 0;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                int n = t.Length / 3;
                total += n;
                for (int i = 0; i + 1 < n;)
                {
                    var a = new[] { v[t[3 * i]], v[t[3 * i + 1]], v[t[3 * i + 2]] };
                    var c = new[] { v[t[3 * i + 3]], v[t[3 * i + 4]], v[t[3 * i + 5]] };
                    int shared = a.Count(p => c.Any(q => (p - q).sqrMagnitude < 1e-10f));
                    Vector3 na = Vector3.Cross(a[1] - a[0], a[2] - a[0]).normalized, nc = Vector3.Cross(c[1] - c[0], c[2] - c[0]).normalized;
                    if (shared == 2 && Vector3.Dot(na, nc) > 0.999f) { paired += 2; i += 2; }
                    else i++;
                }
            }
            return total == 0 ? 0f : (float)paired / total;
        }

        static int Tris(Mesh m) => m.triangles.Length / 3;

        // ------------------------------------------------------------------ way 1: woven into walls

        [Test]
        public void Box_ThroughAWall_IsWovenAsARectangle()
        {
            var w = Wall();
            float front = Facing(MeshOf(w), Vector3.back), back = Facing(MeshOf(w), Vector3.forward);
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 1.5f, 0f), new Vector3(1f, 1f, 1f), Quaternion.identity);
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("woven", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - 1f, Facing(m, Vector3.back), 0.01f);
            Assert.AreEqual(back - 1f, Facing(m, Vector3.forward), 0.01f);
            Assert.AreEqual(1f, QuadShare(m), 1e-4f, "all quads");
            Assert.IsEmpty(BuilderSystem.Warnings(w));
        }

        [Test]
        public void Diamond_ThroughAWall_IsWovenWithQuadRings()
        {
            var w = Wall();
            float front = Facing(MeshOf(w), Vector3.back);
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 1.5f, 0f), new Vector3(0.8f, 0.8f, 1f), Quaternion.Euler(0f, 0f, 45f));
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("woven", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - 0.64f, Facing(m, Vector3.back), 0.01f);
            Assert.Greater(QuadShare(m), 0.9f);
        }

        [Test]
        public void Cylinder_ThroughAWall_IsWovenRound()
        {
            var w = Wall();
            float front = Facing(MeshOf(w), Vector3.back);
            // a cylinder's axis is its y: turned to run through the wall (z)
            var c = Cutter(PrimitiveType.Cylinder, new Vector3(3f, 1.5f, 0f), new Vector3(1f, 0.5f, 1f), Quaternion.Euler(90f, 0f, 0f));
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("woven", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - Mathf.PI * 0.25f, Facing(m, Vector3.back), 0.03f);
            Assert.Greater(QuadShare(m), 0.8f);
        }

        [Test]
        public void Box_IntoOneFace_IsAWovenNiche()
        {
            var w = Wall();
            var m0 = MeshOf(w);
            float front = Facing(m0, Vector3.back, 0.1f), back = Facing(m0, Vector3.forward, 0.1f);
            // from z = -0.4 to z = 0: into the face at z = -0.1 only
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 1.5f, -0.2f), new Vector3(1f, 1f, 0.4f), Quaternion.identity);
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("woven", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - 1f, Facing(m, Vector3.back, 0.1f), 0.01f, "open on the front");
            Assert.AreEqual(1f, Facing(m, Vector3.back, 0f), 0.01f, "the niche's back, halfway into the wall");
            Assert.AreEqual(back, Facing(m, Vector3.forward, 0.1f), 0.01f, "the back stays whole");
            Assert.AreEqual(1f, QuadShare(m), 1e-4f);
        }

        [Test]
        public void Box_FromTheFloorUp_IsAWovenDoor()
        {
            var w = Wall();
            float front = Facing(MeshOf(w), Vector3.back);
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 0.75f, 0f), new Vector3(1f, 2.5f, 1f), Quaternion.identity);
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("woven", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - 2f, Facing(m, Vector3.back), 0.01f, "1 m wide, 2 m high from the wall's bottom");
        }

        [Test]
        public void Cylinder_DownThroughAFloor_IsWovenAsAHole()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(6, 4), new PlanPoint(0, 4) }, Ground.transform);
            BuilderSystem.Refresh(f, true);
            float top = Facing(MeshOf(f), Vector3.up);
            var c = Cutter(PrimitiveType.Cylinder, new Vector3(3f, 0f, 2f), new Vector3(1f, 1f, 1f), Quaternion.identity);
            BuilderSystem.Refresh(f);
            var m = MeshOf(f);
            Assert.AreEqual("woven", How(c, f));
            AssertClosed(m);
            Assert.AreEqual(top - Mathf.PI * 0.25f, Facing(m, Vector3.up), 0.03f);
            Assert.AreEqual(top - Mathf.PI * 0.25f, Facing(m, Vector3.down), 0.03f);
        }

        // ------------------------------------------------------------------ way 2: booleans with the quad pass

        [Test]
        public void Sphere_IntoAWall_IsABooleanThatStaysClosed()
        {
            var w = Wall();
            var m0 = MeshOf(w);
            int before = Tris(m0);
            float front = Facing(m0, Vector3.back);
            var c = Cutter(PrimitiveType.Sphere, new Vector3(3f, 1.5f, -0.1f), new Vector3(0.8f, 0.8f, 0.8f), Quaternion.identity);
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("boolean", How(c, w));
            AssertClosed(m);
            Assert.Greater(Tris(m), before);
            Assert.AreEqual(front - Mathf.PI * 0.16f, Facing(m, Vector3.back), 0.05f, "a round hole of the sphere's size in the front");
            Assert.Greater(QuadShare(m), 0.5f, "the flat faces are filled with quads again");
        }

        [Test]
        public void Box_ForcedToBoolean_CutsTheSameHole()
        {
            var w = Wall();
            float front = Facing(MeshOf(w), Vector3.back);
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 1.5f, 0f), Vector3.one, Quaternion.identity, CutterMode.Boolean);
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("boolean", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - 1f, Facing(m, Vector3.back), 0.01f);
            Assert.Greater(QuadShare(m), 0.7f);
        }

        [Test]
        public void Box_ThroughARoof_IsABoolean()
        {
            var r = RoofOps.Create(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(6, 4), new PlanPoint(0, 4) }, Ground.transform, new Vector3(0f, 3f, 0f));
            BuilderSystem.Refresh(r, true);
            var m0 = MeshOf(r);
            int before = Tris(m0);
            var c = Cutter(PrimitiveType.Cube, new Vector3(1.5f, 3.5f, 2f), new Vector3(0.6f, 3f, 0.6f), Quaternion.identity);
            BuilderSystem.Refresh(r);
            var m = MeshOf(r);
            Assert.AreEqual("boolean", How(c, r));
            Assert.AreNotEqual(before, Tris(m));
            AssertClosed(m);
        }

        [Test]
        public void Box_ThroughAnImportedMesh_CutsTheCutTarget()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(cube);
            cube.transform.position = new Vector3(20f, 1.5f, 0f);
            cube.transform.localScale = new Vector3(4f, 3f, 0.3f);
            var original = cube.GetComponent<MeshFilter>().sharedMesh;
            var t = cube.AddComponent<BuilderCutTarget>();
            var c = Cutter(PrimitiveType.Cube, new Vector3(20f, 1.5f, 0f), new Vector3(1f, 1f, 1f), Quaternion.identity);
            BuilderSystem.Refresh(t);
            var m = cube.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreNotSame(original, m);
            Assert.AreEqual("boolean", How(c, t));
            AssertClosed(m);
            // the cube's front (local -z) loses 1 m x 1 m: 1/4 x 1/3 of its local unit face
            Assert.AreEqual(1f - 1f / 12f, Facing(m, Vector3.back), 0.01f);

            c.transform.position = new Vector3(40f, 0f, 0f);
            BuilderSystem.Refresh(t);
            Assert.AreSame(original, cube.GetComponent<MeshFilter>().sharedMesh, "the cutter has gone: the original again");
        }

        [Test]
        public void Box_OverAnOpening_FallsBackToABoolean()
        {
            var w = Wall();
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 1f, 0f);
            go.AddComponent<BuilderOpening>();
            BuilderSystem.Refresh(w, true);
            // overlaps the window's right side: the grid cannot take both
            var c = Cutter(PrimitiveType.Cube, new Vector3(3.6f, 1.5f, 0f), new Vector3(0.8f, 0.8f, 1f), Quaternion.identity);
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            StringAssert.StartsWith("boolean", How(c, w));
            AssertClosed(m);
            Assert.IsFalse(BuilderSystem.OpeningIssues.ContainsKey(c.GetInstanceID()), "a cutter the grid refuses is not an issue");
        }

        [Test]
        public void Box_IntoTheTopOfAFloor_IsABooleanPocket()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(6, 4), new PlanPoint(0, 4) }, Ground.transform);
            BuilderSystem.Refresh(f, true);
            float bottom = Facing(MeshOf(f), Vector3.down);
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 0.45f, 2f), new Vector3(1f, 1f, 1f), Quaternion.identity); // y -0.05 .. 0.95
            BuilderSystem.Refresh(f);
            var m = MeshOf(f);
            Assert.AreEqual("boolean", How(c, f));
            AssertClosed(m);
            Assert.AreEqual(bottom, Facing(m, Vector3.down), 0.01f, "the underside stays whole");
        }

        [Test]
        public void Diamond_InATurnedBuilding_IsStillWoven()
        {
            b.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
            b.transform.position = new Vector3(5f, 2f, -3f);
            var w = Wall();
            float front = Facing(MeshOf(w), Vector3.back);
            var wt = w.transform;
            var c = Cutter(PrimitiveType.Cube, wt.TransformPoint(new Vector3(3f, 1.5f, 0f)), new Vector3(0.8f, 0.8f, 1f), wt.rotation * Quaternion.Euler(0f, 0f, 45f));
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            Assert.AreEqual("woven", How(c, w));
            AssertClosed(m);
            Assert.AreEqual(front - 0.64f, Facing(m, Vector3.back), 0.01f);
        }

        [Test]
        public void Cylinder_AtAWallCorner_IsABoolean()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 4) }, false, Ground.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var c = Cutter(PrimitiveType.Cylinder, new Vector3(4f, 1.5f, 0f), new Vector3(0.8f, 1f, 0.8f), Quaternion.Euler(90f, 45f, 0f));
            BuilderSystem.Refresh(w);
            var m = MeshOf(w);
            StringAssert.StartsWith("boolean", How(c, w));
            AssertClosed(m);
        }

        [Test]
        public void Box_IntoAColumn_IsABoolean()
        {
            var col = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Pillar, Ground.transform, new Vector3(10f, 0f, 0f));
            BuilderSystem.Refresh(col, true);
            int before = Tris(MeshOf(col));
            var c = Cutter(PrimitiveType.Cube, new Vector3(10.2f, 1.5f, 0f), new Vector3(0.3f, 0.3f, 1f), Quaternion.identity);
            BuilderSystem.Refresh(col);
            var m = MeshOf(col);
            Assert.AreEqual("boolean", How(c, col));
            Assert.AreNotEqual(before, Tris(m));
            AssertClosed(m);
        }

        // ------------------------------------------------------------------ changes, undo, slots, bake

        [Test]
        public void MovingOrRemovingTheCutter_RestoresTheWall()
        {
            var w = Wall();
            int whole = Tris(MeshOf(w));
            float front = Facing(MeshOf(w), Vector3.back);
            var c = Cutter(PrimitiveType.Sphere, new Vector3(3f, 1.5f, 0f), Vector3.one * 0.8f, Quaternion.identity);
            BuilderSystem.Refresh(w);
            Assert.AreNotEqual(whole, Tris(MeshOf(w)));

            c.transform.position = new Vector3(3f, 1.5f, 5f); // away from the wall
            BuilderSystem.Refresh(w);
            Assert.AreEqual(whole, Tris(MeshOf(w)));
            Assert.AreEqual(front, Facing(MeshOf(w), Vector3.back), 1e-3f);

            c.transform.position = new Vector3(1.5f, 1.5f, 0f); // back in, somewhere else
            BuilderSystem.Refresh(w);
            Assert.AreNotEqual(whole, Tris(MeshOf(w)));
            Object.DestroyImmediate(c.gameObject);
            BuilderSystem.Refresh(w);
            Assert.AreEqual(whole, Tris(MeshOf(w)));
        }

        [Test]
        public void UndoingACutterMove_BringsTheCutBack()
        {
            var w = Wall();
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 1.5f, 0f), Vector3.one, Quaternion.identity);
            BuilderSystem.Refresh(w);
            float cut = Facing(MeshOf(w), Vector3.back);
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(c.transform, "Move Cutter");
            c.transform.position = new Vector3(3f, 1.5f, 6f);
            Undo.FlushUndoRecordObjects();
            BuilderSystem.Refresh(w);
            Assert.Greater(Facing(MeshOf(w), Vector3.back), cut + 0.5f, "moved away: whole");
            Undo.PerformUndo();
            BuilderSystem.Refresh(w);
            Assert.AreEqual(cut, Facing(MeshOf(w), Vector3.back), 1e-3f, "undone: cut again");
        }

        [Test]
        public void BooleanCut_KeepsAFieldForEveryTriangle()
        {
            var w = Wall();
            Cutter(PrimitiveType.Sphere, new Vector3(3f, 1.5f, 0f), Vector3.one * 0.8f, Quaternion.identity);
            BuilderSystem.Refresh(w);
            var mesh = MeshOf(w);
            var map = BuilderSystem.SlotsOf(mesh);
            Assert.IsNotNull(map);
            var fields = new HashSet<string>();
            for (int s = 0; s < mesh.subMeshCount; s++)
                for (int t = 0; t < mesh.GetTriangles(s).Length / 3; t++)
                {
                    Assert.IsTrue(map.Find(s, t, out var owner, out string field), $"triangle {t} of submesh {s} has no field");
                    fields.Add(field);
                }
            CollectionAssert.IsSupersetOf(fields, new[] { "frontMaterial", "backMaterial", "jambMaterial" });
        }

        [Test]
        public void TargetsFlags_LeaveOtherPartsAlone()
        {
            var w = Wall();
            int whole = Tris(MeshOf(w));
            var c = Cutter(PrimitiveType.Cube, new Vector3(3f, 1.5f, 0f), Vector3.one, Quaternion.identity);
            c.targets = CutterTargets.Floors;
            BuilderSystem.Refresh(w);
            Assert.AreEqual(whole, Tris(MeshOf(w)));
            c.targets = CutterTargets.Everything;
            BuilderSystem.Refresh(w);
            Assert.AreNotEqual(whole, Tris(MeshOf(w)));
        }

        [Test]
        public void Bake_KeepsTheCut_AndRemovesTheCutter()
        {
            var w = Wall();
            var c = Cutter(PrimitiveType.Sphere, new Vector3(3f, 1.5f, 0f), Vector3.one * 0.8f, Quaternion.identity);
            c.transform.SetParent(Ground.transform, true);
            BuilderSystem.Refresh(w);
            float cut = Facing(MeshOf(w), Vector3.back);
            var go = w.gameObject;
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Assert.IsTrue(c == null, "the cutter is gone");
            Assert.IsNull(go.GetComponent<BuilderWall>());
            Assert.AreEqual(cut, Facing(go.GetComponent<MeshFilter>().sharedMesh, Vector3.back), 1e-3f);
        }

        [Test]
        public void Bake_KeepsACutter_ThatStillCutsAnUnbakedPart()
        {
            var a = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            var c2 = PartOps.CreateWall(new[] { new PlanPoint(0, 0.6f), new PlanPoint(6, 0.6f) }, false, Ground.transform, 0.2f);
            BuilderSystem.Refresh(a, true);
            BuilderSystem.Refresh(c2, true);
            int whole = Tris(MeshOf(c2));
            var c = Cutter(PrimitiveType.Sphere, new Vector3(3f, 1.5f, 0.3f), Vector3.one * 1.2f, Quaternion.identity); // through both walls
            c.transform.SetParent(a.transform, true);
            BuilderSystem.Refresh(a);
            BuilderSystem.Refresh(c2);
            Assert.AreNotEqual(whole, Tris(MeshOf(c2)));
            BakeOps.Bake(new[] { a.gameObject }, new BakeOptions()); // only the first wall
            Assert.IsTrue(c != null, "the cutter still cuts the second wall: it stays");
            BuilderSystem.Refresh(c2);
            Assert.AreNotEqual(whole, Tris(MeshOf(c2)), "the second wall keeps its cut");
        }
    }
}
