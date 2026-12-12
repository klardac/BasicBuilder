using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Ramp colliders, reflection probes, occlusion portals and the foundation skirt.</summary>
    public class ExtrasTests
    {
        Building b;
        Transform level;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Extras Test", Vector3.zero);
            level = b.GetLevels()[0].transform;
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
        }

        BuilderWall Room() => PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, true, level, 0.2f);

        [Test]
        public void NewStairs_HaveARampCollider()
        {
            var st = StairOps.Create(StairPreset.Straight, level, Vector3.zero);
            Assert.AreEqual(StairCollider.Ramp, st.colliderMode);
            var sp = StairOps.CreateSpiral(level, new Vector3(6f, 0f, 0f));
            Assert.AreEqual(StairCollider.Ramp, sp.colliderMode);
            BuilderSystem.Refresh(sp, true);
            var ramp = sp.GetComponent<MeshCollider>().sharedMesh;
            StringAssert.Contains("Spiral Ramp", ramp.name);
            Assert.AreEqual(BuilderSystem.Describe(sp).rise, ramp.bounds.max.y, 0.01f, "it climbs to the top");
        }

        [Test]
        public void ReflectionProbes_FillTheRooms()
        {
            Room();
            BuilderSystem.RefreshAll(true);
            Assert.AreEqual(1, ProbeOps.AddReflectionProbes(b));
            var p = b.GetComponentInChildren<ReflectionProbe>();
            Assert.IsTrue(p.boxProjection);
            Assert.AreEqual(3.8f, p.size.x, 1e-3f);
            Assert.AreEqual(2.8f, p.size.z, 1e-3f);
            Assert.AreEqual(1, ProbeOps.AddReflectionProbes(b));
            Assert.AreEqual(1, b.GetComponentsInChildren<ReflectionProbe>().Length, "a second press replaces the first");
        }

        [Test]
        public void OcclusionPortals_FitTheOpenings()
        {
            var w = Room();
            foreach (var (kind, x) in new[] { (OpeningKind.Window, 1f), (OpeningKind.Door, 3f) })
            {
                var go = new GameObject(kind.ToString());
                go.transform.SetParent(w.transform, false);
                go.transform.localPosition = new Vector3(x, kind == OpeningKind.Door ? 0f : 0.9f, 0f);
                var o = go.AddComponent<BuilderOpening>();
                o.kind = kind; o.width = 0.9f; o.height = kind == OpeningKind.Door ? 2.1f : 1.2f;
            }
            BuilderSystem.RefreshAll(true);
            Assert.AreEqual(2, ProbeOps.AddOcclusionPortals(b));
            var portals = b.GetComponentsInChildren<OcclusionPortal>();
            Assert.AreEqual(2, portals.Length);
            Assert.IsTrue(portals.All(p => p.open), "without a door leaf they stay open");
            var size = new UnityEditor.SerializedObject(portals[0]).FindProperty("m_Size").vector3Value;
            Assert.AreEqual(0.9f, size.x, 1e-4f);
        }

        [Test]
        public void SelectSimilar_FindsTheKindTheLevelAndTheMaterial()
        {
            var up = LevelOps.AddLevel(b, true).transform;
            var red = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "Red" };
            var blue = new Material(red) { name = "Blue" };
            try
            {
                BuilderWall W(Transform l, float z, Material m)
                {
                    var w = PartOps.CreateWall(new[] { new PlanPoint(0, z), new PlanPoint(4, z) }, false, l, 0.2f);
                    w.frontMaterial = w.backMaterial = w.edgeMaterial = w.jambMaterial = m;
                    BuilderSystem.Refresh(w, true);
                    return w;
                }
                var a = W(level, 0f, red);
                var a2 = W(level, 2f, red);
                var c = W(level, 4f, blue);
                var d = W(up, 0f, red);
                var all = SelectSimilar.All(a);
                CollectionAssert.IsSubsetOf(new Component[] { a, a2, c, d }, all);
                CollectionAssert.AreEquivalent(new Component[] { a, a2, c }, SelectSimilar.OnLevel(a).Where(x => x.transform.IsChildOf(b.transform)));
                CollectionAssert.AreEquivalent(new Component[] { a, a2, d }, SelectSimilar.WithMaterial(a, red).Where(x => x.transform.IsChildOf(b.transform)));
            }
            finally { Object.DestroyImmediate(blue); Object.DestroyImmediate(red); }
        }

        [Test]
        public void ThePalette_FindsToolsAndTheSelectionsActions()
        {
            Assert.AreEqual("Draw Walls", CommandPalette.Find("draw wall").First().name);
            var w = Room();
            UnityEditor.Selection.activeGameObject = w.gameObject;
            try { Assert.IsTrue(CommandPalette.Find("selection opening").Any(c => c.name == "Selection: Add Opening")); }
            finally { UnityEditor.Selection.activeObject = null; }
        }

        [Test]
        public void LibraryFavorites_AreKept()
        {
            string was = UnityEditor.EditorPrefs.GetString("BasicBuilder.Library.Favorites", "");
            try
            {
                LibraryWindow.SetFavorite("Red Brick", true);
                Assert.IsTrue(LibraryWindow.Favorites.Contains("Red Brick"));
                LibraryWindow.SetFavorite("Red Brick", false);
                Assert.IsFalse(LibraryWindow.Favorites.Contains("Red Brick"));
            }
            finally { UnityEditor.EditorPrefs.SetString("BasicBuilder.Library.Favorites", was); }
        }

        [Test]
        public void TheFoundation_HangsUnderTheGroundFloorsOutside()
        {
            var w = Room();
            var f = PartOps.FloorFromWall(w);
            BuilderSystem.RefreshAll(true);
            float without = f.GetComponent<MeshFilter>().sharedMesh.bounds.min.y;
            b.foundationDepth = 1.2f;
            BuilderSystem.Refresh(f, true);
            Assert.AreEqual(-1.2f, f.GetComponent<MeshFilter>().sharedMesh.bounds.min.y, 1e-3f);
            Assert.Greater(without, -0.5f);
        }
    }
}
