using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// A change rebuilds its building (or top object) and the ones near it, and the result is what rebuilding everything gives.
    /// Walls join only on their own level, so the neighbours that join are loose walls, each under a top object of its own.
    /// </summary>
    public class PartialRefreshTests
    {
        GameObject a, b;
        Building far;

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        [SetUp]
        public void SetUp()
        {
            a = new GameObject("Partial A");
            b = new GameObject("Partial B");
            far = LevelOps.CreateBuilding("Partial Far", new Vector3(60f, 0f, 0f));
            // A's wall ends where B's starts: they join at a corner across the two top objects
            PartOps.CreateWall(new[] { P(0, 0), P(4, 0) }, false, a.transform, 0.2f);
            PartOps.CreateWall(new[] { P(4, 0), P(4, 3) }, false, b.transform, 0.2f);
            PartOps.CreateWall(new[] { P(0, 0), P(4, 0), P(4, 3), P(0, 3) }, true, far.GetLevels()[0].transform, 0.2f);
            BuilderSystem.RefreshAll(true);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var x in new Object[] { a, b, far }) if (x != null) Object.DestroyImmediate(x is Component c ? c.gameObject : x);
        }

        static BuilderWall WallOf(Object o) => (o is Component c ? c.gameObject : (GameObject)o).GetComponentInChildren<BuilderWall>();

        static Vector3[] Vertices(BuilderWall w) => w.GetComponent<MeshFilter>().sharedMesh.vertices;

        /// <summary>Every wall's vertices now, then after rebuilding everything: the same.</summary>
        void AssertAsIfAllWereRebuilt()
        {
            var now = new Object[] { a, b, far }.Select(x => Vertices(WallOf(x))).ToList();
            BuilderSystem.RefreshAll(true);
            var all = new Object[] { a, b, far }.Select(x => Vertices(WallOf(x))).ToList();
            for (int i = 0; i < now.Count; i++) CollectionAssert.AreEqual(all[i], now[i], $"building {i}");
        }

        [Test]
        public void AChangedWall_RebuildsItsNeighbour_NotTheFarBuilding()
        {
            var wall = WallOf(a);
            var neighbourBefore = Vertices(WallOf(b));
            wall.thickness = 0.4f;
            int checkedBefore = BuilderSystem.Checked;
            BuilderSystem.RefreshChanged(new Object[] { wall });
            int looked = BuilderSystem.Checked - checkedBefore;
            CollectionAssert.AreNotEqual(neighbourBefore, Vertices(WallOf(b)), "the joined wall under the other top object follows");
            Assert.AreEqual(2, looked, "only the two joined walls are looked at, not the far building's"); 
            AssertAsIfAllWereRebuilt();
        }

        [Test]
        public void AMarkedWall_RebuildsItsNeighbour_NotTheFarBuilding()
        {
            var wall = WallOf(a);
            var neighbourBefore = Vertices(WallOf(b));
            wall.thickness = 0.4f;
            BuilderSystem.MarkDirty(wall);
            int checkedBefore = BuilderSystem.Checked;
            BuilderSystem.RefreshPending();
            CollectionAssert.AreNotEqual(neighbourBefore, Vertices(WallOf(b)), "the joined wall under the other top object follows");
            Assert.AreEqual(2, BuilderSystem.Checked - checkedBefore, "only the two joined walls are looked at; all because: " + BuilderSystem.Why);
            AssertAsIfAllWereRebuilt();
        }

        [Test]
        public void ABuildingMovedAway_ItsOldNeighbourLetsGo()
        {
            var joined = Vertices(WallOf(a));
            b.transform.position = new Vector3(0f, 0f, 20f);
            BuilderSystem.RefreshChanged(new Object[] { b.transform });
            CollectionAssert.AreNotEqual(joined, Vertices(WallOf(a)), "A's wall no longer meets B's");
            AssertAsIfAllWereRebuilt();
        }

        [Test]
        public void ADeletedObject_LooksAtEverything()
        {
            var gone = new GameObject("Gone");
            Object.DestroyImmediate(gone);
            int checkedBefore = BuilderSystem.Checked;
            BuilderSystem.RefreshChanged(new Object[] { gone });
            Assert.GreaterOrEqual(BuilderSystem.Checked - checkedBefore, 3);
        }

        static Dictionary<Component, Vector3[]> AllVertices(IEnumerable<GameObject> roots)
        {
            var r = new Dictionary<Component, Vector3[]>();
            foreach (var root in roots)
                foreach (var t in BuilderSystem.PartTypes)
                    foreach (var p in root.GetComponentsInChildren(t))
                    {
                        var mf = p.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null) r[p] = mf.sharedMesh.vertices;
                    }
            return r;
        }

        /// <summary>Random edits in a building of walls and floors and in one of rooms: after each, what the editor built is what rebuilding everything gives.</summary>
        [UnityTest]
        public IEnumerator RandomEdits_BuildWhatAFullRebuildBuilds()
        {
            var walls = LevelOps.CreateBuilding("Partial Walls", new Vector3(0f, 0f, 80f));
            var rooms = LevelOps.CreateBuilding("Partial Rooms", new Vector3(40f, 0f, 80f));
            try
            {
                var ground = walls.GetLevels()[0].transform;
                var upper = LevelOps.AddLevel(walls, true).transform;
                var w = new List<BuilderWall>
                {
                    PartOps.CreateWall(new[] { P(0, 0), P(8, 0) }, false, ground, 0.2f),
                    PartOps.CreateWall(new[] { P(8, 0), P(8, 6) }, false, ground, 0.2f),
                    PartOps.CreateWall(new[] { P(8, 6), P(0, 6) }, false, ground, 0.2f),
                    PartOps.CreateWall(new[] { P(0, 6), P(0, 0) }, false, ground, 0.2f),
                    PartOps.CreateWall(new[] { P(20, 0), P(24, 0), P(24, 4), P(20, 4) }, true, ground, 0.2f),
                };
                PartOps.CreateFloor(new[] { P(-0.1f, -0.1f), P(8.1f, -0.1f), P(8.1f, 6.1f), P(-0.1f, 6.1f) }, upper);
                PartOps.CreateFloor(new[] { P(19.9f, -0.1f), P(24.1f, -0.1f), P(24.1f, 4.1f), P(19.9f, 4.1f) }, upper);
                var level = rooms.GetLevels()[0].transform;
                var r = new List<BuilderRoom>();
                for (int i = 0; i < 4; i++) r.Add(RoomLayout.Create(level, new Vector3(i * 4.2f, 0f, 0f), Quaternion.identity, 4f, 3f, 0.2f, true));
                r.Add(RoomLayout.Create(level, new Vector3(30f, 0f, 0f), Quaternion.identity, 4f, 3f, 0.2f, true));
                BuilderSystem.RefreshAll(true);
                for (int i = 0; i < 3; i++) yield return null;

                void Compare(int step, string what)
                {
                    var editor = AllVertices(new[] { walls.gameObject, rooms.gameObject });
                    BuilderSystem.RefreshAll(true);
                    var full = AllVertices(new[] { walls.gameObject, rooms.gameObject });
                    foreach (var kv in full)
                    {
                        Assert.IsTrue(editor.ContainsKey(kv.Key), $"step {step} ({what}): {kv.Key.name} was built");
                        CollectionAssert.AreEqual(kv.Value, editor[kv.Key], $"step {step} ({what}): {kv.Key.name} under {kv.Key.transform.parent.name}");
                    }
                }

                var random = new System.Random(7);
                for (int step = 0; step < 12; step++)
                {
                    Undo.IncrementCurrentGroup();
                    string what;
                    switch (step % 4)
                    {
                        case 0:
                        {
                            var x = w[random.Next(w.Count)];
                            what = "thickness of " + x.name;
                            var so = new SerializedObject(x);
                            so.FindProperty("thickness").floatValue = 0.15f + (float)random.NextDouble() * 0.3f;
                            so.ApplyModifiedProperties();
                            break;
                        }
                        case 1:
                        {
                            var x = w[random.Next(w.Count)];
                            what = "a point of " + x.name;
                            Undo.RecordObject(x, "Move Point");
                            x.points[0] = new PlanPoint(x.points[0].position + new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f));
                            break;
                        }
                        case 2:
                        {
                            var x = r[random.Next(r.Count)];
                            what = "width of " + x.name;
                            var so = new SerializedObject(x);
                            so.FindProperty("width").floatValue = 3f + (float)random.NextDouble() * 2f;
                            so.ApplyModifiedProperties();
                            break;
                        }
                        default:
                        {
                            var x = r[random.Next(r.Count)];
                            what = "place of " + x.name;
                            Undo.RecordObject(x.transform, "Move Room");
                            x.transform.localPosition += new Vector3((float)random.NextDouble() - 0.5f, 0f, 0f);
                            break;
                        }
                    }
                    for (int i = 0; i < 6; i++) yield return null;
                    Compare(step, what);
                    for (int i = 0; i < 3; i++) yield return null;
                    // every other edit: undone, then done again
                    if (step % 2 == 1)
                    {
                        Undo.PerformUndo();
                        for (int i = 0; i < 6; i++) yield return null;
                        Compare(step, "undo of " + what);
                        for (int i = 0; i < 3; i++) yield return null;
                        Undo.PerformRedo();
                        for (int i = 0; i < 6; i++) yield return null;
                        Compare(step, "redo of " + what);
                        for (int i = 0; i < 3; i++) yield return null;
                    }
                }

                // an undo of a change to one wall looks at that wall and what is near it, not the whole building
                Undo.IncrementCurrentGroup();
                var far = new SerializedObject(w[4]);
                far.FindProperty("thickness").floatValue = 0.27f;
                far.ApplyModifiedProperties();
                for (int i = 0; i < 6; i++) yield return null;
                int beforeUndo = BuilderSystem.Checked;
                Undo.PerformUndo();
                for (int i = 0; i < 6; i++) yield return null;
                Assert.Less(BuilderSystem.Checked - beforeUndo, AllVertices(new[] { walls.gameObject }).Count, "the undo looked at the whole building; because: " + BuilderSystem.Why);
                Compare(99, "undo of the lone wall");

                // a wall away from the rest: only it and what is near it is looked at
                int checkedBefore = BuilderSystem.Checked;
                var lone = w[4];
                var lso = new SerializedObject(lone);
                lso.FindProperty("thickness").floatValue = 0.33f;
                lso.ApplyModifiedProperties();
                for (int i = 0; i < 6; i++) yield return null;
                int total = AllVertices(new[] { walls.gameObject }).Count;
                Assert.Less(BuilderSystem.Checked - checkedBefore, total, "not every part of the building is looked at; all because: " + BuilderSystem.Why);
            }
            finally
            {
                Object.DestroyImmediate(walls.gameObject);
                Object.DestroyImmediate(rooms.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator AnUndo_RebuildsOnlyTheBuildingItChanged()
        {
            var many = LevelOps.CreateBuilding("Partial Many", new Vector3(0f, 0f, 30f));
            try
            {
                for (int i = 0; i < 20; i++) PartOps.CreateWall(new[] { P(i * 2, 0), P(i * 2 + 1, 0) }, false, many.GetLevels()[0].transform, 0.2f);
                var wall = WallOf(far);
                BuilderSystem.RefreshAll(true);
                for (int i = 0; i < 3; i++) yield return null;
                var before = Vertices(wall);
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(wall, "Thicker");
                wall.thickness = 0.5f;
                for (int i = 0; i < 3; i++) yield return null;
                CollectionAssert.AreNotEqual(before, Vertices(wall), "the change is built");
                int checkedBefore = BuilderSystem.Checked;
                Undo.PerformUndo();
                for (int i = 0; i < 5; i++) yield return null;
                Assert.AreEqual(0.2f, wall.thickness, 1e-5f);
                CollectionAssert.AreEqual(before, Vertices(wall), "the undone wall is built again");
                Assert.Less(BuilderSystem.Checked - checkedBefore, 20, "the other building's 20 walls are not looked at; all because: " + BuilderSystem.Why);
            }
            finally { Object.DestroyImmediate(many.gameObject); }
        }

        [UnityTest]
        public IEnumerator AnEditInTheInspector_IsPickedUpFromTheChangeEvents()
        {
            var wall = WallOf(a);
            var neighbourBefore = Vertices(WallOf(b));
            yield return null;
            var so = new SerializedObject(wall);
            so.FindProperty("thickness").floatValue = 0.45f;
            so.ApplyModifiedProperties();
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(0.45f, wall.thickness, 1e-5f);
            CollectionAssert.AreNotEqual(neighbourBefore, Vertices(WallOf(b)), "the neighbour followed without a full refresh call");
            AssertAsIfAllWereRebuilt();
        }
    }
}
