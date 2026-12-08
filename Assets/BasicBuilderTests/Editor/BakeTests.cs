using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class BakeTests
    {
        const string Folder = "Assets/BasicBuilderTestBake";
        Building b;
        Material red, blue;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Bake Test Building", Vector3.zero);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            red = new Material(shader) { name = "Red" };
            blue = new Material(shader) { name = "Blue" };
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            Object.DestroyImmediate(red);
            Object.DestroyImmediate(blue);
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        BuildingLevel Ground => b.GetLevels()[0];

        /// <summary>A wall (red), a floor (blue) and a column (red) on the ground floor. Returns their total vertex count.</summary>
        int Furnish(BuildingLevel level)
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, level.transform, 0.2f);
            w.frontMaterial = red;
            BuilderSystem.Refresh(w, true);
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, level.transform);
            f.topMaterial = blue;
            BuilderSystem.Refresh(f, true);
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Plain, level.transform, new Vector3(2f, 0f, 2f));
            c.material = red;
            BuilderSystem.Refresh(c, true);
            return new Component[] { w, f, c }.Sum(p => p.GetComponent<MeshFilter>().sharedMesh.vertexCount);
        }

        [Test]
        public void CombinePerLevel_MakesOneMeshPerLevel_WithASubmeshPerMaterial()
        {
            int verts = Furnish(Ground);
            var r = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = BakeCombine.PerLevel, keepPartColliders = false });
            Assert.AreEqual(3, r.parts);
            Assert.AreEqual(1, r.combined);
            var combined = Ground.transform.Find("Combined Mesh");
            Assert.IsNotNull(combined);
            var mesh = combined.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(verts, mesh.vertexCount, "every part's vertices");
            Assert.AreEqual(2, mesh.subMeshCount, "red and blue");
            CollectionAssert.AreEquivalent(new[] { red, blue }, combined.GetComponent<MeshRenderer>().sharedMaterials);
            Assert.IsNotNull(combined.GetComponent<MeshCollider>(), "one collider for the level");
            Assert.AreEqual(1, Ground.transform.childCount, "the emptied parts are gone");
        }

        [Test]
        public void CombinePerBuilding_KeepsPartColliders()
        {
            Furnish(Ground);
            var upper = LevelOps.AddLevel(b, true);
            Furnish(upper);
            var r = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = BakeCombine.PerBuilding, keepPartColliders = true });
            Assert.AreEqual(6, r.parts);
            Assert.AreEqual(1, r.combined);
            Assert.IsNotNull(b.transform.Find("Combined Mesh"));
            var colliders = b.GetComponentsInChildren<MeshCollider>();
            Assert.AreEqual(6, colliders.Length, "every part keeps its collider");
            Assert.AreEqual(1, b.GetComponentsInChildren<MeshRenderer>().Length, "one renderer for the building");
        }

        [Test]
        public void SaveAssets_AndMarkStatic()
        {
            Furnish(Ground);
            var r = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { saveAssets = true, assetFolder = Folder, markStatic = true });
            Assert.AreEqual(3, r.parts);
            Assert.AreEqual(3, r.assets);
            foreach (var mf in b.GetComponentsInChildren<MeshFilter>())
            {
                Assert.IsTrue(EditorUtility.IsPersistent(mf.sharedMesh), $"{mf.name} uses a mesh asset");
                StringAssert.StartsWith(Folder, AssetDatabase.GetAssetPath(mf.sharedMesh));
                Assert.IsTrue(GameObjectUtility.GetStaticEditorFlags(mf.gameObject).HasFlag(StaticEditorFlags.BatchingStatic));
            }
        }

        [Test]
        public void PartsOutsideABuilding_KeepTheirOwnMesh()
        {
            var go = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Plain, null, Vector3.zero).gameObject;
            try
            {
                var r = BakeOps.Bake(new[] { go }, new BakeOptions { combine = BakeCombine.PerLevel });
                Assert.AreEqual(1, r.parts);
                Assert.AreEqual(0, r.combined);
                Assert.IsNotNull(go.GetComponent<MeshRenderer>());
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
