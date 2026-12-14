using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// Parts built the same way share one mesh: a changed one gets its own and the others stay as they were, one left
    /// alone writes into it again, a face's material field stays the part's own, duplicates, undo, cuts and scenes.
    /// </summary>
    public class SharedMeshTests
    {
        Building b;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Shared Mesh Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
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

        /// <summary>The same 4 m wall, its object moved along z (its own corners do not change).</summary>
        BuilderWall Wall(float z, Transform parent = null)
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, parent ?? Ground.transform, 0.2f);
            w.transform.localPosition = new Vector3(0f, 0f, z);
            return w;
        }

        static Mesh MeshOf(Component c) => c.GetComponent<MeshFilter>().sharedMesh;

        [Test]
        public void SameParts_ShareOneMesh_AChangedOneGetsItsOwn()
        {
            var a = Wall(0f);
            var c = Wall(10f);
            BuilderSystem.RefreshAll(true);
            var shared = MeshOf(a);
            Assert.AreSame(shared, MeshOf(c), "built the same way: one mesh");
            var points = shared.vertices;

            c.thickness = 0.3f;
            BuilderSystem.RefreshAll();
            Assert.AreNotSame(shared, MeshOf(c), "the changed one gets its own");
            Assert.AreSame(shared, MeshOf(a));
            CollectionAssert.AreEqual(points, shared.vertices, "and the other's is untouched");

            c.thickness = 0.2f;
            BuilderSystem.RefreshAll();
            Assert.AreSame(shared, MeshOf(c), "the same again: shared again");

            a.thickness = 0.25f;
            BuilderSystem.RefreshAll();
            Assert.AreSame(shared, MeshOf(c), "the first one changed: its twin keeps the mesh");
            CollectionAssert.AreEqual(points, MeshOf(c).vertices);
            Assert.AreNotSame(shared, MeshOf(a));
        }

        [Test]
        public void OneLeftAlone_WritesIntoTheMeshAgain()
        {
            var a = Wall(0f);
            var c = Wall(10f);
            BuilderSystem.RefreshAll();
            var shared = MeshOf(c);
            Assert.AreSame(shared, MeshOf(a));
            Object.DestroyImmediate(a.gameObject);
            BuilderSystem.RefreshAll();
            Assert.AreSame(shared, MeshOf(c), "the mesh stays with the one left");
            Assert.Greater(shared.vertexCount, 0);
            Assert.AreEqual(0, BuilderSystem.Users(shared, c), "nobody else uses it");
            var points = shared.vertices;
            c.thickness = 0.341f; // no other wall is built so (it would lend its mesh)
            BuilderSystem.RefreshAll();
            Assert.AreSame(shared, MeshOf(c), "its only user writes into it");
            CollectionAssert.AreNotEqual(points, shared.vertices);
        }

        [Test]
        public void AFace_KeepsItsOwnMaterialField()
        {
            var a = Wall(0f);
            var c = Wall(10f);
            BuilderSystem.RefreshAll();
            Assert.AreSame(MeshOf(a), MeshOf(c));
            foreach (var w in new[] { a, c })
            {
                var map = BuilderSystem.SlotsOf(w.gameObject);
                Assert.IsNotNull(map);
                Assert.IsTrue(map.Find(0, 0, out var owner, out _));
                Assert.AreSame(w, owner, "a material dropped on " + w.name + " goes to it, not to its twin");
            }
        }

        [Test]
        public void ADuplicate_SharesUntilOneChanges()
        {
            var a = Wall(0f);
            BuilderSystem.RefreshAll();
            var d = Object.Instantiate(a.gameObject, a.transform.parent).GetComponent<BuilderWall>();
            d.transform.localPosition = new Vector3(0f, 0f, 20f);
            BuilderSystem.RefreshAll();
            var shared = MeshOf(a);
            Assert.AreSame(shared, MeshOf(d));
            var points = shared.vertices;
            a.thickness = 0.3f;
            BuilderSystem.RefreshAll();
            Assert.AreSame(shared, MeshOf(d), "the copy keeps the mesh");
            CollectionAssert.AreEqual(points, MeshOf(d).vertices, "as it was");
            Assert.AreNotSame(shared, MeshOf(a));
        }

        [Test]
        public void Undo_GivesTheSharedMeshBack()
        {
            var a = Wall(0f);
            var c = Wall(10f);
            BuilderSystem.RefreshAll();
            var points = MeshOf(a).vertices;
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(c, "Thicker");
            c.thickness = 0.3f;
            Undo.IncrementCurrentGroup();
            BuilderSystem.RefreshAll();
            Assert.AreNotSame(MeshOf(a), MeshOf(c));
            Undo.PerformUndo();
            BuilderSystem.RefreshAll();
            Assert.AreEqual(0.2f, c.thickness, 1e-6f);
            Assert.AreSame(MeshOf(a), MeshOf(c), "shared again");
            CollectionAssert.AreEqual(points, MeshOf(c).vertices);
        }

        [Test]
        public void ACutPart_HasAMeshOfItsOwn()
        {
            var a = Wall(0f);
            var c = Wall(10f);
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            created.Add(go);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = new Vector3(2f, 1.5f, 10f);
            go.transform.localScale = Vector3.one * 0.8f;
            go.AddComponent<BuilderBooleanCutter>().mode = CutterMode.Boolean;
            BuilderSystem.RefreshAll(true);
            Assert.AreNotSame(MeshOf(a), MeshOf(c), "the cut one is cut in its own mesh");
            Assert.Greater(MeshOf(c).vertexCount, MeshOf(a).vertexCount);
        }

        [Test]
        public void PartsInTwoScenes_DoNotShare()
        {
            var a = Wall(0f);
            BuilderSystem.RefreshAll(true);
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var other = LevelOps.CreateBuilding("Other Scene Building", new Vector3(50f, 0f, 0f));
                SceneManager.MoveGameObjectToScene(other.gameObject, scene);
                other.GetLevels()[0].height = 3f;
                LevelOps.Restack(other);
                var c = Wall(0f, other.GetLevels()[0].transform);
                BuilderSystem.Refresh(c, true);
                Assert.AreNotSame(MeshOf(a), MeshOf(c), "a scene keeps only its own meshes");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void ARowOfWindows_SharesItsModelMesh()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(12, 0) }, false, Ground.transform, 0.2f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(1.5f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            OpeningOps.AddModel(o);
            var array = ArrayOps.Add(go);
            array.count = 4;
            array.spacing = 2.5f;
            BuilderSystem.RefreshAll();
            var meshes = w.GetComponentsInChildren<BuilderOpeningModel>().Select(MeshOf).ToList();
            Assert.AreEqual(4, meshes.Count);
            Assert.AreEqual(1, meshes.Distinct().Count(), "four windows, one mesh");
        }

        [Test]
        public void SameDoors_ShareTheirLeaves_AChangedOneGetsItsOwn()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(12, 0) }, false, Ground.transform, 0.2f);
            var doors = new List<BuilderOpeningModel>();
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Door " + i);
                go.transform.SetParent(w.transform, false);
                go.transform.localPosition = new Vector3(2f + i * 5f, 0f, 0f);
                var o = go.AddComponent<BuilderOpening>();
                o.kind = OpeningKind.Door;
                o.height = 2.1f;
                var m = OpeningOps.AddModel(o);
                m.style = OpeningModelStyle.Door;
                m.openable = true;
                m.frameWidth = 0.0713f; // its own, so no door left by another test shares with these
                doors.Add(m);
            }
            BuilderSystem.RefreshAll();
            Mesh Leaf(BuilderOpeningModel m) => m.GetComponent<BuilderDoor>().leaves[0].GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(Leaf(doors[0]), Leaf(doors[1]), "two same doors, one leaf mesh");
            var shared = Leaf(doors[0]);
            var before = shared.vertices;
            doors[1].leafThickness += 0.02f;
            BuilderSystem.RefreshAll();
            Assert.AreNotSame(Leaf(doors[0]), Leaf(doors[1]), "the changed door's leaf gets its own mesh");
            CollectionAssert.AreEqual(before, Leaf(doors[0]).vertices, "the other door's leaf is as it was");
        }
    }
}
