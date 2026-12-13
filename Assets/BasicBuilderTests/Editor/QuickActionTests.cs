using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>The Quick Actions for a selection, the toolbar's order and the building's counts.</summary>
    public class QuickActionTests
    {
        Building b;

        [SetUp]
        public void SetUp() => b = LevelOps.CreateBuilding("Quick Test", Vector3.zero);

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            var s = BuilderSettings.instance;
            s.toolbarOrder.Clear(); s.toolbarHidden.Clear(); s.toolbarShown.Clear(); s.toolbarIconsOnly = false;
        }

        [Test]
        public void AWall_GetsItsActions()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, true, b.GetLevels()[0].transform, 0.2f);
            var a = QuickActions.For(new[] { w.gameObject });
            CollectionAssert.AreEqual(new[] { "Add Opening", "Add Moulding", "Add Floor", "Materials", "Reverse", "Bake" }, a.Select(x => x.label));
            Assert.AreEqual("Wall Selected", QuickActions.Title(new[] { w.gameObject }));
            int floors = b.GetComponentsInChildren<BuilderFloor>().Length;
            a.Single(x => x.label == "Add Floor").run();
            Assert.AreEqual(floors + 1, b.GetComponentsInChildren<BuilderFloor>().Length, "Add Floor puts a floor under it");
            CollectionAssert.IsEmpty(QuickActions.For(new GameObject[0]));
        }

        [Test]
        public void TheToolbar_FollowsItsSettings()
        {
            var s = BuilderSettings.instance;
            var ids = ToolbarItems.Ordered();
            CollectionAssert.Contains(ids, PartsMenu.Id);
            CollectionAssert.Contains(ids, DetailsMenu.Id);
            CollectionAssert.DoesNotContain(ids, AddStairs.Id, "the Parts menu holds the stairs");
            CollectionAssert.DoesNotContain(ids, MeasureButton.Id, "the Details menu holds Measure");
            s.toolbarOrder.Add(Bake.Id);
            s.toolbarHidden.Add(Styles.Id);
            s.toolbarShown.Add(MeasureButton.Id);
            ids = ToolbarItems.Ordered();
            Assert.AreEqual(Bake.Id, ids[0], "a button moved to the front");
            CollectionAssert.DoesNotContain(ids, Styles.Id, "a hidden button");
            CollectionAssert.Contains(ids, MeasureButton.Id, "a menu's button shown on the bar too");
            s.toolbarIconsOnly = true;
            Assert.AreEqual(ToolbarItems.Icon(DrawWalls.Id) != null ? "" : "Walls", ToolbarItems.Text(DrawWalls.Id, "Walls"));
        }

        [Test]
        public void Painting_SetsTheFacesOwnMaterial_AndUndoes()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, b.GetLevels()[0].transform, 0.2f);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            try
            {
                UnityEditor.Undo.IncrementCurrentGroup();
                Assert.IsTrue(PaintTool.Set(w, "backMaterial", m));
                Assert.AreEqual(m, w.backMaterial);
                UnityEditor.Undo.PerformUndo();
                Assert.IsNull(w.backMaterial, "one undo step");
                Assert.IsFalse(PaintTool.Set(w, "noSuchField", m));
            }
            finally { Object.DestroyImmediate(m); }
        }

        [Test]
        public void TheBakeWindow_EstimatesWhatABakeLeaves()
        {
            var g = b.GetLevels()[0].transform;
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, true, g, 0.2f);
            PartOps.FloorFromWall(w);
            BuilderSystem.RefreshAll(true);
            var parts = BakeOps.Collect(new[] { b.gameObject });
            var now = MeshStats.Of(parts, out int objects);
            Assert.AreEqual(2, objects);
            Assert.Greater(now.tris, 0);
            Assert.AreEqual(objects, BakeOps.EstimateObjects(parts, CombineMode.None, objects));
            Assert.AreEqual(1, BakeOps.EstimateObjects(parts, CombineMode.ByLevel, objects), "one object for the level");
            int mats = parts.SelectMany(p => p.GetComponent<MeshRenderer>().sharedMaterials).Distinct().Count();
            Assert.AreEqual(mats, BakeOps.EstimateObjects(parts, CombineMode.ByMaterial, objects), "one per material");
            Assert.AreEqual(2, BakeOps.EstimateObjects(parts, CombineMode.ByRoom, objects), "the room and the level's walls");
        }

        [Test]
        public void QuickSettings_NameRealFields()
        {
            foreach (var (type, _, fields) in QuickActions.Settings)
            {
                var go = new GameObject("Quick Settings Probe");
                go.transform.SetParent(b.transform, false);
                {
                    var so = new SerializedObject(go.AddComponent(type));
                    foreach (var (field, _, offWhen) in fields)
                    {
                        Assert.IsNotNull(so.FindProperty(field), $"{type.Name}.{field}");
                        if (offWhen != null) Assert.AreEqual(SerializedPropertyType.Boolean, so.FindProperty(offWhen)?.propertyType, $"{type.Name}.{offWhen}");
                    }
                }
            }
        }

        [Test]
        public void DirtMasks_MarkBottomsAndCorners()
        {
            var s = BuilderSettings.instance;
            bool was = s.dirtMasks;
            s.dirtMasks = true;
            try
            {
                var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0), new PlanPoint(6, 4), new PlanPoint(0, 4) }, true, b.GetLevels()[0].transform, 0.2f);
                BuilderSystem.Refresh(w, true);
                var m = w.GetComponent<MeshFilter>().sharedMesh;
                var c = m.colors32;
                var v = m.vertices;
                Assert.AreEqual(v.Length, c.Length);
                float low = v.Min(p => p.y), high = v.Max(p => p.y);
                for (int i = 0; i < v.Length; i++)
                {
                    if (Mathf.Abs(v[i].y - low) < 1e-4f) Assert.AreEqual(255, c[i].r, "dirt at the bottom");
                    if (Mathf.Abs(v[i].y - high) < 1e-4f) Assert.AreEqual(0, c[i].r, "none at the top");
                    Assert.AreEqual(0, c[i].b, "blue 0: the mesh has masks");
                }
                int corner = Enumerable.Range(0, v.Length).OrderBy(i => new Vector2(v[i].x - 6f, v[i].z - 4f).magnitude).First();
                Assert.Greater(c[corner].g, 100, "shade in a corner");
                var f = PartOps.FloorFromWall(w);
                Assert.AreEqual(f.GetComponent<MeshFilter>().sharedMesh.vertexCount, f.GetComponent<MeshFilter>().sharedMesh.colors32.Length);
                s.dirtMasks = false;
                BuilderSystem.Refresh(w, true);
                Assert.AreEqual(0, w.GetComponent<MeshFilter>().sharedMesh.colors32.Length, "off: no colours");
            }
            finally { s.dirtMasks = was; }
        }

        [Test]
        public void TheDirtShader_Compiles()
        {
            var sh = Shader.Find("Basic Builder/Lit Dirt");
            Assert.IsNotNull(sh);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(sh), "it compiles");
            Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/BasicBuilder/Runtime/Shaders/Lit Dirt Sample.mat"));
        }

        [Test]
        public void TheBuildingsCounts_AreItsMeshes()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, b.GetLevels()[0].transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var c = MeshStats.Of(b.gameObject);
            Assert.AreEqual(w.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3, c.tris);
            Assert.AreEqual(c.tris, c.quads * 2, "a plain wall is all quads");
            Assert.AreEqual(1, c.meshes);
        }
    }
}
