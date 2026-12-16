using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>The City Preview and its proxies: shared, cached in the Library, nothing added to the scene.</summary>
    public class CityPreviewTests
    {
        Building a, b;

        static Building House(string name, Vector3 at)
        {
            var h = LevelOps.CreateBuilding(name, at);
            RoomLayout.Create(h.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            return h;
        }

        [SetUp]
        public void SetUp()
        {
            ProxyCache.ClearAll();
            a = House("City House A", new Vector3(500f, 0f, 0f));
            b = House("City House B", new Vector3(520f, 0f, 0f));
            BuilderSystem.RefreshAll();
        }

        [TearDown]
        public void TearDown()
        {
            ProxyCache.ClearAll();
            CityRegions.Clear();
            if (a != null) Object.DestroyImmediate(a.gameObject);
            if (b != null) Object.DestroyImmediate(b.gameObject);
        }

        [Test]
        public void TwoEqualHouses_ShareOneProxy_InTheirOwnSpace()
        {
            var la = BuildingLook.Of(a);
            var lb = BuildingLook.Of(b);
            Assert.AreEqual(la.proxyKey, lb.proxyKey, "where a house stands is not part of its proxy");
            var pa = ProxyCache.Get(a, la);
            var pb = ProxyCache.Get(b, lb);
            Assert.AreSame(pa, pb);
            Assert.AreEqual(1, ProxyCache.Made);
            Assert.AreEqual(1, ProxyCache.Shared);
            Assert.Greater(pa.mesh.vertexCount, 0);
            Assert.AreEqual(HideFlags.HideAndDontSave, pa.mesh.hideFlags & HideFlags.HideAndDontSave, "never saved");
            Assert.Less(Vector3.Distance(pa.mesh.bounds.center, la.local.center), la.local.extents.magnitude, "in the house's own space");
        }

        [Test]
        public void AProxy_ComesBackFromTheLibrary_AndABrokenFileIsMadeAgain()
        {
            var la = BuildingLook.Of(a);
            int verts = ProxyCache.Get(a, la).mesh.vertexCount;
            var file = Directory.GetFiles(ProxyCache.Folder, "*.proxy").Single();
            ProxyCache.ClearMemory();
            Assert.AreEqual(verts, ProxyCache.Get(a, BuildingLook.Of(a)).mesh.vertexCount);
            Assert.AreEqual(1, ProxyCache.Loaded);
            ProxyCache.ClearMemory();
            File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
            Assert.AreEqual(verts, ProxyCache.Get(a, BuildingLook.Of(a)).mesh.vertexCount, "made again");
            Assert.AreEqual(2, ProxyCache.Made);
        }

        [Test]
        public void AChangedHouse_GetsANewProxyKey()
        {
            var before = BuildingLook.Of(a).proxyKey;
            var wall = a.GetComponentInChildren<BuilderWall>();
            wall.autoHeight = false;
            wall.height = 4f;
            BuilderSystem.RefreshAll();
            BuildingLook.Touched(wall);
            Assert.AreNotEqual(before, BuildingLook.Of(a).proxyKey);
        }

        [Test]
        public void ThePreview_DrawsEveryLevel_AndAddsNothingToTheScene()
        {
            var scene = a.gameObject.scene;
            int roots = scene.rootCount;
            bool dirty = scene.isDirty;
            var w = ScriptableObject.CreateInstance<CityPreviewWindow>();
            try
            {
                var rect = new Rect(0, 0, 320, 240);
                // near: whole; then far: boxes, merged by region
                w.pivot = a.transform.position; w.distance = 15f; w.pitch = 20f;
                w.Draw(rect, false);
                Assert.Greater(w.last.full, 0, "near");
                foreach (var far in new[] { CityPreviewWindow.Far.Boxes, CityPreviewWindow.Far.Instanced, CityPreviewWindow.Far.Regions })
                {
                    w.far = far;
                    w.distance = 2000f; w.pitch = 60f;
                    w.Draw(rect, false);
                    w.Draw(rect, false);
                    var f = w.last;
                    Assert.AreEqual(0, f.full + f.exterior, far + ": nothing near");
                    if (far == CityPreviewWindow.Far.Regions) Assert.Greater(f.regions, 0, "merged by region");
                    else Assert.Greater(f.box, 0, far.ToString());
                }
                w.far = CityPreviewWindow.Far.Instanced;
                w.distance = 70f; w.pitch = 45f;
                for (int i = 0; i < 3; i++) w.Draw(rect, false);
                Assert.Greater(w.last.proxy, 0, "middle distance: proxies");
            }
            finally { Object.DestroyImmediate(w); }
            Assert.AreEqual(roots, scene.rootCount, "no object added");
            Assert.AreEqual(dirty, scene.isDirty, "the scene is not changed");
        }

        [Test]
        public void Regions_MergeProxiesOrBoxes_EachBuildingOnce_AndAreMadeAgainWhenOneMoves()
        {
            var w = ScriptableObject.CreateInstance<CityPreviewWindow>();
            float size = CityRegions.Size;
            try
            {
                var rect = new Rect(0, 0, 320, 240);
                w.far = CityPreviewWindow.Far.Regions;
                w.pivot = a.transform.position; w.distance = 100f; w.pitch = 45f;
                for (int i = 0; i < 4; i++) w.Draw(rect, false);
                var f = w.last;
                Assert.AreEqual(2, f.merged + f.full + f.exterior + f.proxy + f.box, "each building drawn once");
                Assert.AreEqual(1, f.regions, $"both houses in one 200 m region, from their proxies: full {f.full}, outside {f.exterior}, proxy {f.proxy}, box {f.box}, merged {f.merged}, left {CityRegions.LeftToMake}, proxies {ProxyCache.InMemory}");
                Assert.AreEqual(2, f.merged);
                CityRegions.Size = 10f;
                for (int i = 0; i < 4; i++) w.Draw(rect, false);
                Assert.AreEqual(2, w.last.regions, "10 m regions: one each");
                int made = CityRegions.Made;
                b.transform.position += new Vector3(1f, 0f, 0f);
                CityRegions.MembersChanged();
                w.Draw(rect, false);
                Assert.AreEqual(made + 1, CityRegions.Made, "only the moved house's region made again");
            }
            finally
            {
                CityRegions.Size = size;
                Object.DestroyImmediate(w);
            }
        }

        [Test]
        public void ASelectedBuilding_IsNeverMergedIntoItsRegion()
        {
            var w = ScriptableObject.CreateInstance<CityPreviewWindow>();
            try
            {
                Selection.activeGameObject = a.gameObject;
                w.far = CityPreviewWindow.Far.Regions;
                w.pivot = a.transform.position; w.distance = 2000f; w.pitch = 60f;
                w.Draw(new Rect(0, 0, 320, 240), false);
                Assert.AreEqual(BuildingLook.Of(a).all.Length > 0 ? 1 : 0, w.last.full, "the selected one is drawn whole");
            }
            finally
            {
                Selection.activeObject = null;
                Object.DestroyImmediate(w);
            }
        }
    }
}
