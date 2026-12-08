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
        public void EveryPartStaysItsOwnObject()
        {
            int verts = Furnish(Ground);
            int before = Ground.transform.childCount;
            var r = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Assert.AreEqual(3, r.parts);
            Assert.AreEqual(before, Ground.transform.childCount, "no object added or removed");
            Assert.AreEqual(verts, b.GetComponentsInChildren<MeshFilter>().Sum(mf => mf.sharedMesh.vertexCount));
            Assert.AreEqual(3, b.GetComponentsInChildren<MeshRenderer>().Length);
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

    }
}
