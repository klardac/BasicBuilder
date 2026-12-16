using System.Collections.Generic;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BasicBuilder.Tests
{
    /// <summary>The Library mesh cache (parts with no mesh get it back by signature) and the box collider tidying.</summary>
    public class MeshCacheTests
    {
        const string Path = "Assets/__BBMeshCacheTest.unity";
        Scene scene;
        Building b;
        bool cacheWas;
        ColliderMerge mergeWas;

        [SetUp]
        public void SetUp()
        {
            cacheWas = BuilderSettings.instance.meshCache;
            mergeWas = BuilderSettings.instance.colliderMerge;
            BuilderSettings.instance.meshCache = true;
            MeshCache.ClearAll();
            // a scene of its own, saved (its objects then have lasting ids); the test runner's untitled one is replaced
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            b = LevelOps.CreateBuilding("Cached House", new Vector3(700f, 0f, 0f));
            RoomLayout.Create(b.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            BuilderSystem.RefreshAll();
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, Path));
        }

        [TearDown]
        public void TearDown()
        {
            BuilderSettings.instance.meshCache = cacheWas;
            BuilderSettings.instance.colliderMerge = mergeWas;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Path);
            MeshCache.ClearAll();
        }

        List<MeshFilter> Filters() => b.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null && f.sharedMesh.name.StartsWith("Builder ")).ToList();

        [Test]
        public void SavingWritesTheFile_AndAPartWithNoMeshGetsItBack()
        {
            var (files, bytes) = MeshCache.Size();
            Assert.GreaterOrEqual(files, 1);
            Assert.Greater(bytes, 0);
            Assert.IsFalse(Directory.GetFiles(MeshCache.Folder, "*.tmp").Any(), "nothing half written left");
            var filters = Filters();
            Assert.Greater(filters.Count, 0);
            var counts = filters.Select(f => f.sharedMesh.vertexCount).ToList();
            foreach (var f in filters) f.sharedMesh = null;
            MeshCache.ForgetSession();
            int restored = MeshCache.Restored;
            BuilderSystem.RefreshAll();
            Assert.Greater(MeshCache.Restored - restored, 0, "meshes from the Library");
            CollectionAssert.AreEqual(counts, filters.Select(f => f.sharedMesh != null ? f.sharedMesh.vertexCount : -1).ToList());
        }

        [Test]
        public void AChangedPart_IsBuilt_NotTakenFromTheLibrary()
        {
            var wall = b.GetComponentInChildren<BuilderWall>();
            var mf = wall.GetComponent<MeshFilter>();
            var before = mf.sharedMesh.bounds.size.y;
            mf.sharedMesh = null;
            MeshCache.ForgetSession();
            wall.autoHeight = false;
            wall.height = before + 1f;
            BuilderSystem.RefreshAll();
            Assert.IsNotNull(mf.sharedMesh);
            Assert.Greater(mf.sharedMesh.bounds.size.y, before + 0.5f, "the signature worked out now does not match the kept one");
        }

        [Test]
        public void ABrokenFile_IsIgnoredAndThrownAway()
        {
            var packs = Directory.GetFiles(MeshCache.Folder, "*.bbpack");
            foreach (var file in packs) File.WriteAllBytes(file, new byte[] { 1, 2, 3, 4, 5 });
            var filters = Filters();
            foreach (var f in filters) f.sharedMesh = null;
            MeshCache.ForgetSession();
            int restored = MeshCache.Restored;
            BuilderSystem.RefreshAll();
            Assert.AreEqual(restored, MeshCache.Restored, "nothing taken from it");
            Assert.IsTrue(filters.All(f => f.sharedMesh != null), "built again");
            Assert.IsFalse(packs.Any(File.Exists), "the broken files are deleted");
        }

        [Test]
        public void RebuildAll_NeverReadsTheCache()
        {
            int restored = MeshCache.Restored;
            BuilderSystem.RefreshAll(true);
            Assert.AreEqual(restored, MeshCache.Restored);
        }

        [Test]
        public void AMesh_ComesBackExactly_WithItsEmptySubmeshesColoursAndIndexFormat()
        {
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.one };
            m.colors32 = new[] { new Color32(1, 2, 3, 4), new Color32(5, 6, 7, 8), new Color32(9, 10, 11, 12), new Color32(13, 14, 15, 16) };
            m.uv2 = new[] { Vector2.zero, Vector2.one, Vector2.up, Vector2.right };
            m.subMeshCount = 3;
            m.SetIndices(new[] { 0, 1, 2 }, MeshTopology.Triangles, 0);
            m.SetIndices(new int[0], MeshTopology.Triangles, 1);
            m.SetIndices(new[] { 0, 3 }, MeshTopology.Lines, 2);
            var back = MeshCache.Make(MeshCache.DataOf(m));
            Assert.AreEqual(IndexFormat.UInt32, back.indexFormat);
            Assert.AreEqual(3, back.subMeshCount, "the empty one too, so the materials stay in place");
            Assert.AreEqual(0, back.GetIndexCount(1));
            Assert.AreEqual(MeshTopology.Lines, back.GetTopology(2));
            CollectionAssert.AreEqual(m.colors32, back.colors32);
            CollectionAssert.AreEqual(m.uv2, back.uv2);
            Object.DestroyImmediate(m);
            Object.DestroyImmediate(back);
        }

        // ------------------------------------------------------------------ compact storage

        static int Meshes(string scenePath) => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(scenePath), "--- !u!43 ").Count;

        [Test]
        public void CompactStorage_SavesNoMeshes_KeepsThemOpen_AndGetsThemBackOnOpen()
        {
            Assert.Greater(Meshes(Path), 0, "a standard save keeps the meshes");
            long standard = new FileInfo(Path).Length;
            bool compactWas = BuilderSettings.instance.compactStorage;
            try
            {
                BuilderSettings.instance.compactStorage = true;
                var filters = Filters();
                var counts = filters.Select(f => f.sharedMesh.vertexCount).ToList();
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, Path));
                Assert.AreEqual(0, Meshes(Path), "no mesh in the file");
                Assert.Less(new FileInfo(Path).Length, standard);
                Assert.IsTrue(filters.All(f => f.sharedMesh != null), "the open scene keeps them");
                Assert.IsFalse(scene.isDirty, "and is not changed by that");

                // opened again: from the Library (memory forgotten: from disk)
                MeshCache.ForgetSession();
                scene = EditorSceneManager.OpenScene(Path, OpenSceneMode.Single);
                b = Object.FindFirstObjectByType<Building>();
                filters = Filters().Concat(b.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh == null)).ToList();
                Assert.IsTrue(b.GetComponentsInChildren<BuilderWall>().All(w => w.GetComponent<MeshFilter>().sharedMesh == null), "opened without meshes");
                int restored = MeshCache.Restored;
                // as a player build does with its copy of the scene
                Assert.Greater(CompactStorage.Fill(scene), 0);
                Assert.Greater(MeshCache.Restored, restored);
                CollectionAssert.AreEquivalent(counts, Filters().Select(f => f.sharedMesh.vertexCount).ToList());
            }
            finally { BuilderSettings.instance.compactStorage = compactWas; }
        }

        // ------------------------------------------------------------------ colliders

        [Test]
        public void Boxes_MergeOnlyWithTheSameSection_WhenTheyMeet()
        {
            var a = (new Vector3(0, 0, 0), new Vector3(1, 2, 0.2f));
            var touching = (new Vector3(1, 0, 0), new Vector3(3, 2, 0.2f));
            var gap = (new Vector3(4, 0, 0), new Vector3(5, 2, 0.2f));
            var lower = (new Vector3(5, 0, 0), new Vector3(6, 1, 0.2f));
            var merged = SimpleColliders.Merge(new List<(Vector3, Vector3)> { a, touching, gap, lower }, 1e-4f);
            Assert.AreEqual(3, merged.Count, "a and touching become one; the one past a gap and the lower one stay apart");
            Assert.IsTrue(merged.Contains((new Vector3(0, 0, 0), new Vector3(3, 2, 0.2f))));
        }

        static float Volume(Component part) => part.GetComponentsInChildren<BoxCollider>().Sum(c => c.size.x * c.size.y * c.size.z);

        [Test]
        public void OptimizedColliders_KeepTheDoorOpen_AndTheSameVolume()
        {
            var level = b.GetLevels()[0];
            var wall = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(10f, 0f)), new PlanPoint(new Vector2(16f, 0f)) }, false, level.transform, 0.2f, "Door Wall");
            wall.colliderType = PartCollider.Simple;
            var door = new GameObject("Door");
            door.transform.SetParent(wall.transform, false);
            door.transform.localPosition = new Vector3(13f, 0f, 0f);
            var o = door.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = 1f; o.height = 2f;
            BuilderSettings.instance.colliderMerge = ColliderMerge.Standard;
            BuilderSystem.RefreshAll(true);
            float standard = Volume(wall);
            int standardBoxes = wall.GetComponentsInChildren<BoxCollider>().Length;
            BuilderSettings.instance.colliderMerge = ColliderMerge.Optimized;
            BuilderSystem.RefreshAll(true);
            var boxes = wall.GetComponentsInChildren<BoxCollider>();
            Assert.LessOrEqual(boxes.Length, standardBoxes);
            Assert.AreEqual(standard, Volume(wall), 1e-3f, "no volume added or lost");
            var doorMiddle = wall.transform.TransformPoint(new Vector3(13f, 1f, 0f));
            Assert.IsFalse(boxes.Any(c => c.bounds.Contains(doorMiddle)), "the door stays open (the wall runs along x: its boxes are their bounds)");
            Assert.IsFalse(boxes.Any(c => c.isTrigger));
        }

        [Test]
        public void OptimizedColliders_StayUnderTheBuildingsRigidbody_WithItsLayer()
        {
            var level = b.GetLevels()[0];
            var wall = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(20f, 0f)), new PlanPoint(new Vector2(26f, 0f)), new PlanPoint(new Vector2(26f, 4f)) }, false, level.transform, 0.2f, "Body Wall");
            wall.colliderType = PartCollider.Simple;
            wall.gameObject.layer = 4;
            var body = b.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            try
            {
                BuilderSettings.instance.colliderMerge = ColliderMerge.Optimized;
                BuilderSystem.RefreshAll(true);
                var boxes = wall.GetComponentsInChildren<BoxCollider>();
                Assert.IsNotEmpty(boxes);
                foreach (var c in boxes)
                {
                    Assert.AreSame(body, c.attachedRigidbody, "a compound collider of the building's body, as before");
                    Assert.AreEqual(4, c.gameObject.layer, "the part's layer kept");
                    Assert.IsTrue(c.transform.IsChildOf(wall.transform), "under the part: a script on it still finds them");
                }
                wall.gameObject.layer = 2;
                BuilderSystem.RefreshAll();
                Assert.IsTrue(wall.GetComponentsInChildren<BoxCollider>().All(c => c.gameObject.layer == 2), "and follow it to another layer");
            }
            finally { Object.DestroyImmediate(body); }
        }
    }
}
