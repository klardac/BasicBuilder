using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Wall joints: L joints of different thicknesses, Y and X joints with a filled hub, too sharp a V, the walls found by place.</summary>
    public class JoinTests
    {
        Building b;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Join Test Building", Vector3.zero);
            var g = b.GetLevels()[0];
            g.height = 3f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        BuilderWall Wall(float t, params Vector2[] pts)
        {
            var l = new List<PlanPoint>();
            foreach (var p in pts) l.Add(new PlanPoint(p));
            return PartOps.CreateWall(l, false, b.GetLevels()[0].transform, t);
        }

        [Test]
        public void JoinsFoundByPlace_AreTheJoinsFoundByLookingAtEveryWall()
        {
            b.transform.rotation = Quaternion.Euler(0f, 30f, 0f); // the cells are in world space
            var rnd = new System.Random(7);
            var walls = new List<BuilderWall>();
            while (walls.Count < 40)
            {
                var a = new Vector2(rnd.Next(0, 16), rnd.Next(0, 16));
                var d = new Vector2(rnd.Next(-6, 7), rnd.Next(-6, 7));
                if (d.sqrMagnitude < 1f) continue;
                walls.Add(Wall(0.1f + 0.05f * (walls.Count % 4), a, a + d));
            }
            BuilderSystem.RefreshAll(true); // one pass: each wall looks only at the walls in its cells
            var byPlace = walls.ConvertAll(w => w.GetComponent<MeshFilter>().sharedMesh.vertices);
            foreach (var w in walls) BuilderSystem.Refresh(w, true); // one at a time: each looks at every wall
            for (int i = 0; i < walls.Count; i++)
                CollectionAssert.AreEqual(byPlace[i], walls[i].GetComponent<MeshFilter>().sharedMesh.vertices, walls[i].name + " " + i);
        }

        void RefreshAll(params BuilderWall[] walls)
        {
            for (int i = 0; i < 2; i++) foreach (var w in walls) BuilderSystem.Refresh(w, true);
        }

        /// <summary>How many of the walls' top faces cover the plan point (world x, z).</summary>
        static int Cover(Vector2 q, BuilderWall[] walls)
        {
            int n = 0;
            foreach (var w in walls)
            {
                var m = w.GetComponent<MeshFilter>().sharedMesh;
                var v = m.vertices; var t = m.triangles; var nr = m.normals;
                float top = 0f;
                foreach (var p in v) top = Mathf.Max(top, p.y);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = w.transform.TransformPoint(v[t[i]]), bb = w.transform.TransformPoint(v[t[i + 1]]), c = w.transform.TransformPoint(v[t[i + 2]]);
                    if (Mathf.Abs(v[t[i]].y - top) > 1e-4f || Mathf.Abs(v[t[i + 1]].y - top) > 1e-4f || Mathf.Abs(v[t[i + 2]].y - top) > 1e-4f) continue;
                    if (Vector3.Cross(bb - a, c - a).y > -1e-9f && Vector3.Cross(bb - a, c - a).y < 1e-9f) continue;
                    if (Inside(q, new Vector2(a.x, a.z), new Vector2(bb.x, bb.z), new Vector2(c.x, c.z))) n++;
                }
            }
            return n;
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        /// <summary>Points on a grid are covered by the walls' tops at most once; points well inside a wall exactly once.</summary>
        void AssertTiled(BuilderWall[] walls, Vector2[][] centreLines, float[] thickness, Vector2 joint)
        {
            for (float x = joint.x - 1f; x <= joint.x + 1f; x += 0.013f)
                for (float z = joint.y - 1f; z <= joint.y + 1f; z += 0.013f)
                {
                    var q = new Vector2(x, z);
                    int n = Cover(q, walls);
                    Assert.LessOrEqual(n, 1, $"the tops overlap at {q}");
                    for (int i = 0; i < centreLines.Length; i++)
                    {
                        Vector2 a = centreLines[i][0], e = centreLines[i][1], u = (e - a).normalized;
                        float along = Vector2.Dot(q - a, u), across = Mathf.Abs(Cross(u, q - a));
                        if (along > thickness[i] * 2f + 0.05f && along < (e - a).magnitude - 0.05f && across < thickness[i] * 0.5f - 0.01f)
                            Assert.AreEqual(1, n, $"a gap in wall {i} at {q}");
                    }
                }
        }

        [Test]
        public void LJoint_OfDifferentThicknesses_MeetsAtBothFaces()
        {
            var a = Wall(0.4f, new Vector2(0, 0), new Vector2(4, 0));
            var c = Wall(0.2f, new Vector2(4, 0), new Vector2(4, 3));
            RefreshAll(a, c);
            var walls = new[] { a, c };
            AssertTiled(walls, new[] { new[] { new Vector2(4, 0), new Vector2(0, 0) }, new[] { new Vector2(4, 0), new Vector2(4, 3) } }, new[] { 0.4f, 0.2f }, new Vector2(4, 0));
            // the outer and the inner corners are covered (no notch, no step)
            Assert.AreEqual(1, Cover(new Vector2(4.09f, -0.19f), walls), "outer corner");
            Assert.AreEqual(1, Cover(new Vector2(3.91f, 0.19f), walls), "inner corner");
            Assert.AreEqual(0, Cover(new Vector2(3.85f, 0.25f), walls), "nothing past the inner corner");
        }

        [Test]
        public void LJoint_OfFrontAlignedWalls_OfDifferentThicknesses()
        {
            // the lines are the walls' front faces: the bodies lie to their left, so the cut does not cross the lines' corner
            var a = Wall(0.4f, new Vector2(0, 0), new Vector2(4, 0));
            var c = Wall(0.2f, new Vector2(4, 0), new Vector2(4, 3));
            a.alignment = WallAlignment.Front;
            c.alignment = WallAlignment.Front;
            RefreshAll(a, c);
            var walls = new[] { a, c };
            AssertTiled(walls, new[] { new[] { new Vector2(4, 0.2f), new Vector2(0, 0.2f) }, new[] { new Vector2(3.9f, 0), new Vector2(3.9f, 3) } }, new[] { 0.4f, 0.2f }, new Vector2(3.9f, 0.2f));
            Assert.AreEqual(1, Cover(new Vector2(3.99f, 0.01f), walls), "outer corner");
            Assert.AreEqual(1, Cover(new Vector2(3.81f, 0.39f), walls), "inner corner");
            Assert.AreEqual(0, Cover(new Vector2(3.7f, 0.5f), walls), "nothing past the inner corner");
            Assert.AreEqual(0, Cover(new Vector2(4.05f, 0.1f), walls), "nothing past the outer corner");
        }

        [Test]
        public void YJoint_WithTwoNearlyParallelWalls_LeavesTheEndsSquare()
        {
            var walls = new[]
            {
                Wall(0.25f, Vector2.zero, new Vector2(3, 0)),
                Wall(0.25f, Vector2.zero, new Vector2(3, 0.26f)), // 5 degrees from the first
                Wall(0.25f, Vector2.zero, new Vector2(-3, 0)),
            };
            RefreshAll(walls);
            foreach (var w in walls) Assert.IsNull(BuilderSystem.Describe(w).spec.startCap);
        }

        [Test]
        public void YJoint_FillsItsHub()
        {
            var dirs = new[] { new Vector2(1, 0), new Vector2(-0.5f, 0.866f), new Vector2(-0.5f, -0.866f) };
            var walls = new BuilderWall[3];
            for (int i = 0; i < 3; i++) walls[i] = Wall(0.25f, Vector2.zero, dirs[i] * 3f);
            RefreshAll(walls);
            AssertTiled(walls, new[] { new[] { Vector2.zero, dirs[0] * 3f }, new[] { Vector2.zero, dirs[1] * 3f }, new[] { Vector2.zero, dirs[2] * 3f } },
                new[] { 0.25f, 0.25f, 0.25f }, Vector2.zero);
            Assert.AreEqual(1, Cover(Vector2.zero, walls), "the hub is filled once");
        }

        [Test]
        public void XJoint_OfFourWalls_FillsItsHub()
        {
            var dirs = new[] { new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(0, -1) };
            var walls = new BuilderWall[4];
            for (int i = 0; i < 4; i++) walls[i] = Wall(i % 2 == 0 ? 0.3f : 0.2f, Vector2.zero, dirs[i] * 2f);
            RefreshAll(walls);
            // off the hub quad's diagonal (a point on a shared edge counts for both triangles)
            Assert.AreEqual(1, Cover(new Vector2(0.031f, 0.017f), walls), "the hub is filled once");
            Assert.AreEqual(1, Cover(new Vector2(0.12f, 0.08f), walls));
            Assert.AreEqual(1, Cover(new Vector2(1f, 0.14f), walls));
            Assert.AreEqual(0, Cover(new Vector2(0.5f, 0.5f), walls));
        }

        [Test]
        public void TooSharpAV_LeavesTheEndsSquare()
        {
            var a = Wall(0.3f, new Vector2(0, 0), new Vector2(4, 0));
            var c = Wall(0.3f, new Vector2(0, 0), new Vector2(4, 0.2f)); // about 3 degrees apart
            RefreshAll(a, c);
            Assert.IsNull(BuilderSystem.Describe(a).spec.startCap);
            Assert.IsNull(BuilderSystem.Describe(c).spec.startCap);
        }

        // ------------------------------------------------------------------ bake checks

        [Test]
        public void BakeChecks_FindWallsOverEachOther_AndPassCleanParts()
        {
            var a = Wall(0.25f, new Vector2(0, 0), new Vector2(4, 0));
            var c = Wall(0.25f, new Vector2(4, 0), new Vector2(4, 3));
            var go = new GameObject("Window");
            go.transform.SetParent(a.transform, false);
            go.transform.localPosition = new Vector3(2f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.trim = true; o.sill = true;
            RefreshAll(a, c);
            var parts = new List<Component> { a, c };
            Assert.IsEmpty(BakeChecks.Run(parts), "a clean L with a window");

            var twin = Wall(0.25f, new Vector2(1, 0), new Vector2(3, 0)); // inside the first wall, its faces over the first's
            RefreshAll(a, c, twin);
            parts.Add(twin);
            var issues = BakeChecks.Run(parts);
            Assert.IsTrue(issues.Exists(i => i.kind == BakeChecks.Kind.OverlappingFaces && (i.part == twin || i.other == twin)));
        }

        /// <summary>A clean box made the way the parts are, on an object of its own, to spoil.</summary>
        Mesh Cube(out GameObject g)
        {
            var mb = new MeshBuilder();
            Shapes.Prism(mb, new List<Node2> { Node2.Hard(0, 0), Node2.Hard(1, 0), Node2.Hard(1, 1), Node2.Hard(0, 1) }, 0f, 1f);
            var m = mb.ToMesh("Box", null, false);
            g = new GameObject("Box");
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var mat = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit"));
            g.AddComponent<MeshRenderer>().sharedMaterial = mat;
            created.Add(g); created.Add(m); created.Add(mat);
            return m;
        }

        static List<BakeChecks.Kind> Kinds(GameObject g) => BakeChecks.Part(g.transform).ConvertAll(i => i.kind);

        [Test]
        public void MeshChecks_FindWhatIsWrong()
        {
            var m = Cube(out var g);
            CollectionAssert.IsEmpty(Kinds(g), "a clean box");

            var tris = m.triangles;
            (tris[0], tris[1]) = (tris[1], tris[0]);
            m.triangles = tris;
            CollectionAssert.IsSupersetOf(Kinds(g), new[] { BakeChecks.Kind.FlippedNormals, BakeChecks.Kind.NonManifold });

            m = Cube(out g);
            m.uv = new Vector2[m.vertexCount];
            CollectionAssert.Contains(Kinds(g), BakeChecks.Kind.UvErrors, "UVs all in one point");

            m = Cube(out g);
            g.GetComponent<MeshRenderer>().sharedMaterials = new Material[0];
            CollectionAssert.Contains(Kinds(g), BakeChecks.Kind.MissingMaterials);

            m = Cube(out g);
            var more = new List<int>(m.triangles) { m.triangles[0], m.triangles[1], m.triangles[2] }; // a third face on its edges
            m.triangles = more.ToArray();
            CollectionAssert.Contains(Kinds(g), BakeChecks.Kind.NonManifold);
            Assert.IsTrue(BakeChecks.Part(g.transform).TrueForAll(i => i.marks != null), "every issue can be marked");
        }

        [Test]
        public void EveryMesh_IsCheckedAsItIsBuilt()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, b.GetLevels()[0].transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            CollectionAssert.IsEmpty(BuilderSystem.MeshIssues(w));
            w.GetComponent<MeshRenderer>().sharedMaterials = new Material[0];
            var mesh = w.GetComponent<MeshFilter>().sharedMesh;
            Assert.Greater(mesh.subMeshCount, 0);
            Assert.IsNotEmpty(BakeChecks.Part(w), "found when looked for");
        }

        [Test]
        public void BakeChecks_FindOpenEdges()
        {
            var g = new GameObject("Open Quad");
            try
            {
                var m = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, new Vector3(1, 0, 1), Vector3.forward }, triangles = new[] { 0, 2, 1, 0, 3, 2 } };
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var issues = BakeChecks.Run(new List<Component> { g.transform });
                Assert.IsTrue(issues.Exists(i => i.kind == BakeChecks.Kind.OpenEdges && i.count == 4));
            }
            finally { Object.DestroyImmediate(g); }
        }
    }
}
