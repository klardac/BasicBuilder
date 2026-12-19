using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A2: geometry made from the plan, the same as 2.43.1's, shared between same buildings, never saved.</summary>
    public class PlanMeshTests
    {
        readonly List<Object> made = new List<Object>();
        string path;

        [SetUp]
        public void SetUp() => Undo.ClearAll();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
            if (path != null)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
                path = null;
            }
        }

        T Keep<T>(T o) where T : Object { made.Add(o is Component c ? c.gameObject : o); return o; }

        BuildingData NewPlan(string name, float levelHeight = 3f)
        {
            var d = Keep(new GameObject(name).AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New(levelHeight));
            return d;
        }

        static PartId Wall(BuildingData d, bool closed, params Vector2[] pts)
        {
            PartId id = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Wall", p => !(id = BuildingPlanOps.AddWall(p, p.levels[0].id, pts, closed)).IsNone));
            return id;
        }

        static void Opening(BuildingData d, PartId wall, int edge, float along, float bottom, OpeningKind kind)
        {
            Assert.IsTrue(PlanEdits.Edit(d, "Opening", p =>
                !BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[edge].edge, along, kind == OpeningKind.Door ? 0.9f : 1.2f, kind == OpeningKind.Door ? 2.1f : 1.4f, bottom, kind).IsNone));
        }

        // 2.43.1: a building with walls on its ground floor, built the old way
        (Building b, BuildingLevel level) OldBuilding()
        {
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            return (b, b.GetLevels()[0]);
        }

        static void OldOpening(BuilderWall w, Vector3 at, OpeningKind kind)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = at;
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind;
            if (kind == OpeningKind.Door) { o.width = 0.9f; o.height = 2.1f; }
        }

        /// <summary>The same surface to 0.1 mm: every vertex (with its normal and UV) of one mesh is on the other, and the other way round.</summary>
        internal static void SameGeometry(IList<(Mesh mesh, Matrix4x4 toBuilding, Material[] mats)> old, Mesh plan, Material[] planMats)
        {
            var a = new List<(Vector3 p, Vector3 n, Vector2 uv, Material m)>();
            int tris = 0;
            var bounds = new Bounds();
            bool first = true;
            foreach (var (mesh, m, mats) in old)
            {
                var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
                for (int s = 0; s < mesh.subMeshCount; s++)
                    foreach (int i in mesh.GetTriangles(s))
                        a.Add((m.MultiplyPoint3x4(v[i]), m.MultiplyVector(n[i]).normalized, uv[i], mats[s]));
                tris += (int)(mesh.triangles.Length / 3);
                foreach (var x in v) { var w = m.MultiplyPoint3x4(x); if (first) { bounds = new Bounds(w, Vector3.zero); first = false; } else bounds.Encapsulate(w); }
            }
            var b = new List<(Vector3 p, Vector3 n, Vector2 uv, Material m)>();
            {
                var v = plan.vertices; var n = plan.normals; var uv = plan.uv;
                for (int s = 0; s < plan.subMeshCount; s++)
                    foreach (int i in plan.GetTriangles(s)) b.Add((v[i], n[i], uv[i], planMats[s]));
            }
            Assert.AreEqual(tris, plan.triangles.Length / 3, "triangles");
            Assert.That(Vector3.Distance(bounds.min, plan.bounds.min), Is.LessThan(1e-4f), "bounds min");
            Assert.That(Vector3.Distance(bounds.max, plan.bounds.max), Is.LessThan(1e-4f), "bounds max");
            void Covers(List<(Vector3 p, Vector3 n, Vector2 uv, Material m)> x, List<(Vector3 p, Vector3 n, Vector2 uv, Material m)> y, string what)
            {
                foreach (var q in x)
                    Assert.IsTrue(y.Exists(r => (r.p - q.p).sqrMagnitude < 1e-8f && Vector3.Dot(r.n, q.n) > 0.9999f && (r.uv - q.uv).sqrMagnitude < 1e-8f && r.m == q.m),
                        $"{what}: no match for {q.p.ToString("F4")} n{q.n.ToString("F3")} uv{q.uv.ToString("F4")} {(q.m ? q.m.name : "-")}");
            }
            Covers(a, b, "2.43.1 corner in the plan mesh");
            Covers(b, a, "plan mesh corner in 2.43.1");
        }

        static (Mesh, Matrix4x4, Material[]) Of(BuilderWall w) =>
            (w.GetComponent<MeshFilter>().sharedMesh, w.transform.localToWorldMatrix, w.GetComponent<MeshRenderer>().sharedMaterials);

        static (Mesh, Material[]) Of(BuildingData d) { PlanMeshes.Build(d); return (d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials); }

        [Test]
        public void AClosedRoomWithAWindowAndADoor_IsTheSameAs243()
        {
            var front = Keep(new Material(BuilderSystem.DefaultMaterial(null)) { name = "Plan front" });
            var back = Keep(new Material(BuilderSystem.DefaultMaterial(null)) { name = "Plan back" });
            var pts = new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 6), new Vector2(0, 6) };

            var (_, level) = OldBuilding();
            var w = PartOps.CreateWall(System.Array.ConvertAll(pts, p => new PlanPoint(p.x, p.y)), true, level.transform, 0.2f);
            w.frontMaterial = front; w.backMaterial = back;
            OldOpening(w, new Vector3(3f, 0.9f, 0f), OpeningKind.Window);
            OldOpening(w, new Vector3(10f, 0f, 2.5f), OpeningKind.Door);
            BuilderSystem.Refresh(w, true);

            var d = NewPlan("New", level.Height);
            var wall = Wall(d, true, pts);
            PlanEdits.Edit(d, "Materials", p => { var x = BuildingPlanOps.Wall(p, wall); x.frontMaterial = front; x.backMaterial = back; return true; });
            Opening(d, wall, 0, 3f, 0.9f, OpeningKind.Window);
            Opening(d, wall, 1, 2.5f, 0f, OpeningKind.Door);

            var (mesh, mats) = Of(d);
            CollectionAssert.AreEqual(w.GetComponent<MeshRenderer>().sharedMaterials, mats);
            SameGeometry(new[] { Of(w) }, mesh, mats);
        }

        [TestCase(false, TestName = "AnLJoint_IsTheSameAs243")]
        [TestCase(true, TestName = "ATJoint_IsTheSameAs243")]
        public void JoinedWalls_AreTheSameAs243(bool tee)
        {
            Vector2[] a = { new Vector2(0, 0), new Vector2(8, 0) };
            Vector2[] b = tee ? new[] { new Vector2(4, 0), new Vector2(4, 5) } : new[] { new Vector2(8, 0), new Vector2(8, 5) };

            var (_, level) = OldBuilding();
            var wa = PartOps.CreateWall(System.Array.ConvertAll(a, p => new PlanPoint(p.x, p.y)), false, level.transform, 0.2f);
            var wb = PartOps.CreateWall(System.Array.ConvertAll(b, p => new PlanPoint(p.x, p.y)), false, level.transform, 0.3f);
            OldOpening(wb, new Vector3(tee ? 4f : 8f, 0.9f, 2.5f), OpeningKind.Window);
            BuilderSystem.Refresh(wa, true);
            BuilderSystem.Refresh(wb, true);

            var d = NewPlan("New", level.Height);
            Wall(d, false, a);
            var idB = Wall(d, false, b);
            PlanEdits.Edit(d, "Thick", p => { BuildingPlanOps.Wall(p, idB).thickness = 0.3f; return true; });
            Opening(d, idB, 0, 2.5f, 0.9f, OpeningKind.Window);

            var (mesh, mats) = Of(d);
            SameGeometry(new[] { Of(wa), Of(wb) }, mesh, mats);
        }

        [Test]
        public void AHundredSameBuildings_ShareOneMesh_AndEditingOneLeavesTheOthersAlone()
        {
            var first = NewPlan("Same 0");
            var wall = Wall(first, true, new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 6), new Vector2(0, 6));
            Opening(first, wall, 0, 3f, 0.9f, OpeningKind.Window);
            string json = JsonUtility.ToJson(first.Plan);
            var all = new List<BuildingData> { first };
            for (int i = 1; i < 100; i++)
            {
                var d = NewPlan("Same " + i);
                d.SetPlan(JsonUtility.FromJson<BuildingPlan>(json));
                d.transform.position = new Vector3(i * 20f, 0f, 0f); // where it stands is not what it is made of
                all.Add(d);
            }
            foreach (var d in all) PlanMeshes.Build(d);
            var mesh = first.GetComponent<MeshFilter>().sharedMesh;
            Assert.IsNotNull(mesh);
            Assert.IsTrue(all.TrueForAll(d => d.GetComponent<MeshFilter>().sharedMesh == mesh), "one mesh for all");
            var before = mesh.vertices;

            var edited = all[42];
            var corner = edited.Plan.walls[0].corners[1];
            Assert.IsTrue(PlanEdits.Edit(edited, "Move", p => BuildingPlanOps.MoveCorner(p, wall, corner.id, corner.position + new Vector2(2f, 0f))));
            PlanMeshes.Build(edited);
            Assert.AreNotSame(mesh, edited.GetComponent<MeshFilter>().sharedMesh);
            Assert.That(edited.GetComponent<MeshFilter>().sharedMesh.bounds.size.x, Is.GreaterThan(mesh.bounds.size.x + 1.9f));
            Assert.AreEqual(99, all.FindAll(d => d.GetComponent<MeshFilter>().sharedMesh == mesh).Count);
            CollectionAssert.AreEqual(before, mesh.vertices, "the shared mesh is never changed");
        }

        [Test]
        public void ADraggedBuilding_DrawsAMeshOfItsOwn_AndSharesAgainWhenDone()
        {
            var a = NewPlan("Drag A");
            var wall = Wall(a, true, new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4));
            var b = NewPlan("Drag B");
            b.SetPlan(JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(a.Plan)));
            PlanMeshes.Build(a); PlanMeshes.Build(b);
            var shared = a.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(shared, b.GetComponent<MeshFilter>().sharedMesh);
            var before = shared.vertices;

            Mesh own = null;
            for (int i = 1; i <= 10; i++)
            {
                var preview = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(a.Plan));
                foreach (int k in new[] { 1, 2 }) // the east side out, square corners kept
                {
                    var c = preview.walls[0].corners[k];
                    BuildingPlanOps.MoveCorner(preview, wall, c.id, c.position + new Vector2(i * 0.1f, 0f));
                }
                PlanMeshes.Preview(a, preview);
                var now = a.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreNotSame(shared, now);
                if (own == null) own = now; else Assert.AreSame(own, now, "the same mesh, made again in place");
                Assert.That(now.bounds.size.x, Is.EqualTo(6.2f + i * 0.1f).Within(1e-3f));
            }
            CollectionAssert.AreEqual(before, shared.vertices);
            Assert.AreSame(shared, b.GetComponent<MeshFilter>().sharedMesh);

            PlanMeshes.EndPreview(a); // cancelled: the plan never changed
            Assert.AreSame(shared, a.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsTrue(own == null, "its own mesh is dropped");
        }

        [Test]
        public void ChangingOneWall_MeshesOnlyThatWall()
        {
            var d = NewPlan("Partial");
            var one = Wall(d, false, new Vector2(0, 0), new Vector2(4, 0));
            Wall(d, false, new Vector2(0, 10), new Vector2(4, 10));
            Wall(d, false, new Vector2(0, 20), new Vector2(4, 20));
            PlanMeshes.Build(d);
            int before = PlanMeshes.WallsMeshed;
            var c = BuildingPlanOps.Wall(d.Plan, one).corners[1];
            Assert.IsTrue(PlanEdits.Edit(d, "Move", p => BuildingPlanOps.MoveCorner(p, one, c.id, new Vector2(5, 0))));
            PlanMeshes.Build(d);
            Assert.AreEqual(1, PlanMeshes.WallsMeshed - before);
        }

        [Test]
        public void TheSceneKeepsThePlanOnly_AndTheMeshIsMadeAgainOnOpening()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = new GameObject("Saved").AddComponent<BuildingData>();
            d.SetPlan(BuildingPlanOps.New());
            Wall(d, true, new Vector2(0, 0), new Vector2(5, 0), new Vector2(5, 5), new Vector2(0, 5));
            PlanMeshes.Build(d);
            int verts = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            path = AssetDatabase.GenerateUniqueAssetPath("Assets/PlanMesh_" + System.Guid.NewGuid().ToString("N") + ".unity");
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            StringAssert.DoesNotContain("--- !u!43 ", File.ReadAllText(path), "no Mesh object in the scene file");

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var back = scene.GetRootGameObjects()[0].GetComponent<BuildingData>();
            PlanMeshes.Build(back);
            Assert.AreEqual(verts, back.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            Assert.AreEqual(1, back.GetComponentsInChildren<MeshRenderer>().Length);
        }
    }
}
