using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    /// <summary>The spatial grid, and a boolean cutter followed by a local refresh (not by rebuilding everything).</summary>
    public class LargeSceneTests
    {
        // ------------------------------------------------------------------ the grid

        static Bounds Box(float x, float z, float size) => new Bounds(new Vector3(x, 1f, z), new Vector3(size, 2f, size));

        [Test]
        public void Grid_FindsWhatIsNear_OnceEach_AndFollowsAMove()
        {
            var g = new SpatialGrid<string>(10f);
            g.Register("a", Box(5f, 5f, 2f));
            g.Register("wide", Box(15f, 5f, 25f)); // over several cells
            g.Register("far", Box(500f, 500f, 2f));
            CollectionAssert.AreEquivalent(new[] { "a", "wide" }, g.QueryBounds(Box(6f, 6f, 4f)));
            Assert.AreEqual(1, g.QueryBounds(Box(15f, 5f, 30f)).Count(x => x == "wide"), "given once, though in several cells");
            g.UpdateBounds("a", Box(505f, 505f, 2f));
            CollectionAssert.AreEquivalent(new[] { "wide" }, g.QueryBounds(Box(6f, 6f, 4f)));
            CollectionAssert.AreEquivalent(new[] { "a", "far" }, g.QueryRadius(new Vector3(502f, 1f, 502f), 5f));
            g.Unregister("far");
            CollectionAssert.AreEquivalent(new[] { "a" }, g.QueryBounds(Box(500f, 500f, 20f)));
            Assert.AreEqual(2, g.Count);
        }

        [Test]
        public void Grid_KeepsAHugeThingAside_AndGivesItEverywhere()
        {
            var g = new SpatialGrid<string>(1f);
            g.Register("huge", Box(0f, 0f, 1000f));
            g.Register("small", Box(300f, 300f, 1f));
            CollectionAssert.AreEquivalent(new[] { "huge", "small" }, g.QueryBounds(Box(300f, 300f, 2f)));
            g.Unregister("huge");
            CollectionAssert.AreEquivalent(new[] { "small" }, g.QueryBounds(Box(300f, 300f, 2f)));
        }

        [Test]
        public void Grid_Frustum_LeavesOutWhatTheCameraDoesNotSee()
        {
            var g = new SpatialGrid<string>(10f);
            g.Register("ahead", Box(0f, 50f, 2f));
            g.Register("behind", Box(0f, -50f, 2f));
            var go = new GameObject("Grid Camera");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.transform.SetPositionAndRotation(new Vector3(0f, 1f, 0f), Quaternion.LookRotation(Vector3.forward));
                CollectionAssert.AreEquivalent(new[] { "ahead" }, g.QueryFrustum(GeometryUtility.CalculateFrustumPlanes(cam)));
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>
        /// 3000 house-sized boxes filed with 25, 50 and 100 m cells: every query gives what looking at all of them gives, and
        /// the times go to Logs/spatialgrid_bench.md (no real houses needed).
        /// </summary>
        [Test]
        public void Grid_GivesWhatLookingAtAllGives_AtEachCellSize()
        {
            var boxes = new List<Bounds>();
            for (int i = 0; i < 3000; i++)
                boxes.Add(new Bounds(new Vector3(i % 55 * 16f, 4f, i / 55 * 16f), new Vector3(12f, 8f, 12f)));
            var rnd = new System.Random(7);
            var points = Enumerable.Range(0, 300).Select(_ => new Vector3((float)rnd.NextDouble() * 880f, 2f, (float)rnd.NextDouble() * 880f)).ToList();
            var go = new GameObject("Grid Bench Camera");
            var md = new StringBuilder("# SpatialGrid, 3000 house-sized boxes (16 m apart)\n\n| cell m | register ms | update ms | radius 60 m x300 ms | bounds 100 m x300 ms | frustum x30 ms | mean found (radius) | mean cells looked at (bounds) |\n|---:|---:|---:|---:|---:|---:|---:|---:|\n");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.farClipPlane = 300f;
                foreach (float size in new[] { 25f, 50f, 100f })
                {
                    var g = new SpatialGrid<int>(size);
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < boxes.Count; i++) g.Register(i, boxes[i]);
                    double register = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    for (int i = 0; i < boxes.Count; i++) { var b = boxes[i]; b.center += Vector3.right; g.UpdateBounds(i, b); boxes[i] = b; }
                    double update = sw.Elapsed.TotalMilliseconds;

                    sw.Restart();
                    var radius = points.Select(p => g.QueryRadius(p, 60f)).ToList();
                    double radiusMs = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    var areas = points.Select(p => new Bounds(p, new Vector3(100f, 20f, 100f))).ToList();
                    var inAreas = areas.Select(a => g.QueryBounds(a)).ToList();
                    double boundsMs = sw.Elapsed.TotalMilliseconds;
                    var frusta = new List<(Plane[] planes, List<int> found)>();
                    sw.Restart();
                    for (int i = 0; i < 30; i++)
                    {
                        cam.transform.SetPositionAndRotation(points[i] + Vector3.up * 30f, Quaternion.Euler(30f, i * 12f, 0f));
                        var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                        frusta.Add((planes, g.QueryFrustum(planes)));
                    }
                    double frustumMs = sw.Elapsed.TotalMilliseconds;

                    for (int i = 0; i < points.Count; i++)
                    {
                        var all = Enumerable.Range(0, boxes.Count).Where(j => boxes[j].SqrDistance(points[i]) <= 3600f);
                        CollectionAssert.AreEquivalent(all, radius[i], $"radius, {size} m cells, point {i}");
                        CollectionAssert.AreEquivalent(Enumerable.Range(0, boxes.Count).Where(j => boxes[j].Intersects(areas[i])), inAreas[i], $"bounds, {size} m cells, point {i}");
                    }
                    foreach (var (planes, found) in frusta)
                        CollectionAssert.AreEquivalent(Enumerable.Range(0, boxes.Count).Where(j => GeometryUtility.TestPlanesAABB(planes, boxes[j])), found, $"frustum, {size} m cells");

                    int cellsLooked = (int)Math.Pow(Math.Ceiling(100f / size) + 1, 2);
                    string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
                    md.AppendLine($"| {size} | {F(register)} | {F(update)} | {F(radiusMs)} | {F(boundsMs)} | {F(frustumMs)} | {F(radius.Average(r => r.Count))} | {cellsLooked} |");
                    for (int i = 0; i < boxes.Count; i++) { var b = boxes[i]; b.center -= Vector3.right; boxes[i] = b; }
                }
            }
            finally { Object.DestroyImmediate(go); }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/spatialgrid_bench.md", md.ToString());
            UnityEngine.Debug.Log(md);
        }

        // ------------------------------------------------------------------ cutters, locally

        Building a, b, far;
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            a = Building("Large A", new Vector3(0f, 0f, 0f));
            b = Building("Large B", new Vector3(40f, 0f, 0f));
            far = Building("Large Far", new Vector3(200f, 0f, 0f));
            BuilderSystem.RefreshAll(true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var x in new Component[] { a, b, far }) if (x != null) Object.DestroyImmediate(x.gameObject);
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
        }

        static Building Building(string name, Vector3 at)
        {
            var bd = LevelOps.CreateBuilding(name, at);
            var g = bd.GetLevels()[0];
            g.height = 3f;
            LevelOps.Restack(bd);
            PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, g.transform, 0.2f);
            return bd;
        }

        static BuilderWall WallOf(Building x) => x.GetComponentInChildren<BuilderWall>();

        static Vector3[] Vertices(Building x) => WallOf(x).GetComponent<MeshFilter>().sharedMesh.vertices;

        BuilderBooleanCutter Cutter(Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(go);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = at;
            return go.AddComponent<BuilderBooleanCutter>();
        }

        /// <summary>Every wall now, then after rebuilding everything: the same.</summary>
        void AssertAsIfAllWereRebuilt()
        {
            var now = new[] { a, b, far }.Select(Vertices).ToList();
            BuilderSystem.RefreshAll(true);
            var all = new[] { a, b, far }.Select(Vertices).ToList();
            for (int i = 0; i < now.Count; i++) CollectionAssert.AreEqual(all[i], now[i], $"building {i}");
        }

        [Test]
        public void ACutterMovedToAnotherBuilding_RebuildsBothWalls_NotTheFarOne()
        {
            var c = Cutter(new Vector3(3f, 1.5f, 0f));
            BuilderSystem.RefreshChanged(new Object[] { c.gameObject });
            var aCut = Vertices(a);
            var bWhole = Vertices(b);
            c.transform.position = new Vector3(43f, 1.5f, 0f);
            string whyBefore = BuilderSystem.Why;
            int checkedBefore = BuilderSystem.Checked;
            BuilderSystem.RefreshChanged(new Object[] { c.transform });
            Assert.AreEqual(whyBefore, BuilderSystem.Why, "not a look at everything");
            CollectionAssert.AreNotEqual(aCut, Vertices(a), "A's wall is whole again");
            CollectionAssert.AreNotEqual(bWhole, Vertices(b), "B's wall is cut now");
            int nearParts = BakeOps.Collect(new[] { a.gameObject, b.gameObject }).Count;
            Assert.LessOrEqual(BuilderSystem.Checked - checkedBefore, nearParts, "the far building is not looked at");
            AssertAsIfAllWereRebuilt();
        }

        [Test]
        public void ACutterSwitchedOff_LetsItsWallGo_Locally()
        {
            var c = Cutter(new Vector3(3f, 1.5f, 0f));
            BuilderSystem.RefreshChanged(new Object[] { c.gameObject });
            var cut = Vertices(a);
            c.enabled = false;
            string whyBefore = BuilderSystem.Why;
            BuilderSystem.RefreshChanged(new Object[] { c });
            Assert.AreEqual(whyBefore, BuilderSystem.Why, "not a look at everything");
            CollectionAssert.AreNotEqual(cut, Vertices(a), "the wall is whole again");
            AssertAsIfAllWereRebuilt();
        }

        [Test]
        public void ACutterWhoseParentMoved_IsFollowedLocally()
        {
            var holder = new GameObject("Cutter Holder");
            made.Add(holder);
            var c = Cutter(new Vector3(3f, 1.5f, 0f));
            c.transform.SetParent(holder.transform, true);
            BuilderSystem.RefreshChanged(new Object[] { c.gameObject });
            var aCut = Vertices(a);
            var bWhole = Vertices(b);
            holder.transform.position = new Vector3(40f, 0f, 0f);
            string whyBefore = BuilderSystem.Why;
            BuilderSystem.RefreshChanged(new Object[] { holder.transform });
            Assert.AreEqual(whyBefore, BuilderSystem.Why, "not a look at everything");
            CollectionAssert.AreNotEqual(aCut, Vertices(a), "A's wall is whole again");
            CollectionAssert.AreNotEqual(bWhole, Vertices(b), "B's wall is cut now");
            AssertAsIfAllWereRebuilt();
        }

        [UnityTest]
        public IEnumerator UndoAndRedoOfACutterMove_PutTheCutBackAndAgain()
        {
            var c = Cutter(new Vector3(3f, 1.5f, 0f));
            BuilderSystem.RefreshChanged(new Object[] { c.gameObject });
            var cut = Vertices(a);
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(c.transform, "Move Cutter");
            c.transform.position = new Vector3(43f, 1.5f, 0f);
            BuilderSystem.RefreshChanged(new Object[] { c.transform });
            for (int i = 0; i < 6; i++) yield return null;
            var whole = Vertices(a);
            CollectionAssert.AreNotEqual(cut, whole, "moved away: A's wall is whole");
            Undo.PerformUndo();
            for (int i = 0; i < 6; i++) yield return null;
            CollectionAssert.AreEqual(cut, Vertices(a), "undone: A's wall is cut again");
            Undo.PerformRedo();
            for (int i = 0; i < 6; i++) yield return null;
            CollectionAssert.AreEqual(whole, Vertices(a), "redone: A's wall is whole again");
            AssertAsIfAllWereRebuilt();
        }

        [Test]
        public void TheCutterList_FollowsCuttersComingAndGoing()
        {
            int before = BooleanOps.Current().Count;
            var c = Cutter(new Vector3(3f, 1.5f, 0f));
            Assert.AreEqual(before + 1, BooleanOps.Current().Count);
            c.gameObject.SetActive(false);
            Assert.AreEqual(before, BooleanOps.Current().Count);
            c.gameObject.SetActive(true);
            Object.DestroyImmediate(c.gameObject);
            Assert.AreEqual(before, BooleanOps.Current().Count);
        }
    }
}
