using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Wall edits from the Scene view's context menu, the room rectangle, Library search and recents, inspector drawings.</summary>
    public class UsabilityTests
    {
        Building b;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Usability Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
        }

        BuilderWall Wall(bool closed, params Vector2[] pts) =>
            PartOps.CreateWall(pts.Select(p => new PlanPoint(p)).ToList(), closed, b.GetLevels()[0].transform, 0.2f);

        [Test]
        public void InsertAndDeleteCorner_OnTheNearestSide()
        {
            var w = Wall(false, new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4));
            WallEdits.InsertCorner(w, new Vector2(2f, 0.1f));
            Assert.AreEqual(4, w.points.Count);
            Assert.AreEqual(new Vector2(2f, 0f), w.points[1].position, "on the side, between its corners");
            WallEdits.DeleteNearestCorner(w, new Vector2(5.9f, 3.8f));
            Assert.AreEqual(3, w.points.Count);
            Assert.AreEqual(new Vector2(6f, 0f), w.points[2].position);
            var two = Wall(false, new Vector2(0, 0), new Vector2(3, 0));
            WallEdits.DeleteNearestCorner(two, Vector2.zero);
            Assert.AreEqual(2, two.points.Count, "a wall keeps two corners");
        }

        [Test]
        public void Split_MakesTwoWalls_AndMovesTheOpeningsPastThePoint()
        {
            var w = Wall(false, new Vector2(0, 0), new Vector2(6, 0));
            var near = new GameObject("Near"); near.transform.SetParent(w.transform, false); near.transform.localPosition = new Vector3(1.5f, 1f, 0f);
            near.AddComponent<BuilderOpening>();
            var far = new GameObject("Far"); far.transform.SetParent(w.transform, false); far.transform.localPosition = new Vector3(4.5f, 1f, 0f);
            far.AddComponent<BuilderOpening>();
            BuilderSystem.RefreshAll();
            var nw = WallEdits.Split(w, new Vector2(3f, 0.05f));
            Assert.AreNotSame(w, nw);
            CollectionAssert.AreEqual(new[] { new Vector2(0, 0), new Vector2(3, 0) }, w.points.Select(p => p.position));
            CollectionAssert.AreEqual(new[] { new Vector2(3, 0), new Vector2(6, 0) }, nw.points.Select(p => p.position));
            Assert.AreSame(w.transform, near.transform.parent);
            Assert.AreSame(nw.transform, far.transform.parent);
            Assert.AreEqual(0.2f, nw.thickness, 1e-5f, "the new wall keeps the settings");
            BuilderSystem.RefreshAll();
            Assert.IsEmpty(BuilderSystem.Warnings(w));
            Assert.IsEmpty(BuilderSystem.Warnings(nw));
            Assert.AreNotSame(w.GetComponent<MeshFilter>().sharedMesh, nw.GetComponent<MeshFilter>().sharedMesh, "each its own mesh");
        }

        [Test]
        public void Split_OpensALoop()
        {
            var w = Wall(true, new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 4), new Vector2(0, 4));
            var same = WallEdits.Split(w, new Vector2(2f, 0f));
            Assert.AreSame(w, same);
            Assert.IsFalse(w.closed);
            Assert.AreEqual(6, w.points.Count);
            Assert.AreEqual(new Vector2(2, 0), w.points[0].position);
            Assert.AreEqual(new Vector2(2, 0), w.points[5].position);
        }

        [Test]
        public void RoomRectangle_IsCounterClockwise_FromAnyTwoCorners()
        {
            foreach (var (a, c) in new[] { (new Vector3(0, 0, 0), new Vector3(5, 0, 3)), (new Vector3(5, 0, 3), new Vector3(0, 0, 0)), (new Vector3(5, 0, 0), new Vector3(0, 0, 3)) })
            {
                var r = DrawTool.Rectangle(a, c);
                Assert.AreEqual(5, r.Count, "four corners, closed");
                Assert.AreEqual(r[0], r[4]);
                float area = 0f;
                for (int i = 0; i < 4; i++) area += r[i].x * r[i + 1].z - r[i + 1].x * r[i].z;
                Assert.AreEqual(30f, area, 1e-3f, "15 m², counter-clockwise");
            }
        }

        [Test]
        public void LibrarySearch_AndRecentMaterials()
        {
            Assert.IsTrue(LibraryWindow.Matches("Red Brick", "brick"));
            Assert.IsTrue(LibraryWindow.Matches("Arched Stone Window", "stone arch"));
            Assert.IsFalse(LibraryWindow.Matches("Oak Planks", "marble"));
            Assert.IsTrue(LibraryWindow.Matches("Oak Planks", ""));

            const string path = "Assets/__BBRecentTest.mat";
            var m = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
            string saved = EditorPrefs.GetString("BasicBuilder.Library.Recent", "");
            try
            {
                LibraryWindow.Remember(m);
                LibraryWindow.Remember(m);
                Assert.AreEqual(path, AssetDatabase.GetAssetPath(LibraryWindow.Recent()[0]));
                Assert.AreEqual(1, LibraryWindow.Recent().Count(x => AssetDatabase.GetAssetPath(x) == path), "once, however often picked");
            }
            finally
            {
                EditorPrefs.SetString("BasicBuilder.Library.Recent", saved);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void InspectorDrawings_FitTheirSquare_InProportion()
        {
            var lines = InspectorUI.Fit(new[] { new Vector2(-2f, 0f), new Vector2(2f, 0f), new Vector2(2f, 1f) });
            foreach (var p in lines[0]) Assert.IsTrue(p.x >= -1e-5f && p.x <= 1f + 1e-5f && p.y >= -1e-5f && p.y <= 1f + 1e-5f);
            Assert.AreEqual(1f, lines[0][1].x - lines[0][0].x, 1e-5f, "the long side fills the square");
            Assert.AreEqual(0.25f, lines[0][2].y - lines[0][1].y, 1e-5f, "the short side keeps its proportion");
        }

        [Test]
        public void BuilderComponents_SitRightUnderTheTransform()
        {
            var go = new GameObject("Order Test");
            try
            {
                go.AddComponent<BoxCollider>();
                go.AddComponent<BuilderWall>();   // brings its Mesh Filter and Mesh Renderer first
                go.AddComponent<BuilderUv>();
                ComponentOrder.Tidy(go);
                var c = go.GetComponents<Component>();
                Assert.IsInstanceOf<Transform>(c[0]);
                Assert.IsInstanceOf<BuilderWall>(c[1]);
                Assert.IsInstanceOf<BuilderUv>(c[2], "ours keep their own order");
                Assert.IsInstanceOf<BoxCollider>(c[3]);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void EverySetting_HasAHoverExplanation()
        {
            var missing = new System.Collections.Generic.List<string>();
            var go = new GameObject("Tooltip Test");
            try
            {
                foreach (var t in typeof(BuilderWall).Assembly.GetTypes().Where(t => typeof(MonoBehaviour).IsAssignableFrom(t) && !t.IsAbstract))
                {
                    var c = go.AddComponent(t);
                    if (c == null) continue;
                    var p = new SerializedObject(c).GetIterator();
                    for (bool enter = true; p.NextVisible(enter); enter = false)
                        if (p.name != "m_Script" && string.IsNullOrEmpty(p.tooltip)) missing.Add(t.Name + "." + p.name);
                }
            }
            finally { Object.DestroyImmediate(go); }
            Assert.IsEmpty(missing, string.Join(", ", missing));
        }

        [Test]
        public void Plus_FromAMiddleCorner_StartsAJoinedWall()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)) }, false, b.GetLevels()[0].transform, 0.2f);
            WallEdits.InsertCorner(w, w.transform.TransformPoint(new Vector3(2f, 0f, 0f)));
            Assert.AreEqual(3, w.points.Count);
            Assert.AreEqual(new Vector2(0f, -1f), WallHandles.Outward(w.points, 1, false), "square to the side");
            var t = WallHandles.Branch(w, w.points[1].position, new Vector2(2f, -3f));
            Assert.AreNotSame(w, t);
            Assert.AreEqual(w.transform.parent, t.transform.parent, "on the same level");
            Assert.AreEqual(w.thickness, t.thickness);
            BuilderSystem.Refresh(t, true);
            // a T: the new wall stops at the old one's face
            var bounds = t.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.AreEqual(-0.1f, bounds.max.z, 0.01f, "stops at the face, not the centre line");
            Assert.AreEqual(new Vector2(1f, 0f), WallHandles.Outward(w.points, 2, false), "straight on at an end");
        }
    }
}
