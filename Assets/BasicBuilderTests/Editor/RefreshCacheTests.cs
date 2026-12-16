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
    /// <summary>The kept list of parts and the roots remembered between refreshes follow what is made, deleted and undone.</summary>
    public class RefreshCacheTests
    {
        GameObject root;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            root = new GameObject("Refresh Cache Root");
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
            Undo.ClearAll();
        }

        static IEnumerator FromUpdate()
        {
            yield return null;
            BuilderSystem.MarkDirty();
            BuilderSystem.RefreshPending();
            yield return null;
        }

        void AssertKept(string when)
        {
            Assert.IsTrue(BuilderSystem.KeptPartsMatch(out int kept, out int found), $"{when}: kept {kept}, found {found}");
        }

        static BuilderFloor Floor(Transform under, float x) =>
            PartOps.CreateFloor(new[] { new PlanPoint(x, 0), new PlanPoint(x + 4, 0), new PlanPoint(x + 4, 3), new PlanPoint(x, 3) }, under);

        [UnityTest]
        public IEnumerator TheKeptPartList_FollowsMakingDeletingUndoAndSwitchingOff()
        {
            var a = Floor(root.transform, 1200f);
            Undo.RegisterCreatedObjectUndo(a.gameObject, "Make");
            yield return FromUpdate();
            AssertKept("made");
            var b = Floor(root.transform, 1210f);
            Undo.RegisterCreatedObjectUndo(b.gameObject, "Make Another");
            yield return FromUpdate();
            AssertKept("another made");
            Undo.IncrementCurrentGroup();
            Undo.DestroyObjectImmediate(b.gameObject);
            yield return FromUpdate();
            AssertKept("deleted");
            Undo.PerformUndo();
            yield return FromUpdate();
            AssertKept("undone");
            a.gameObject.SetActive(false);
            yield return FromUpdate();
            AssertKept("switched off");
            a.gameObject.SetActive(true);
            var moved = new GameObject("Other Root");
            Undo.SetTransformParent(a.transform, moved.transform, "Move");
            yield return FromUpdate();
            AssertKept("moved to another root");
            Object.DestroyImmediate(moved);
            yield return FromUpdate();
            AssertKept("root deleted");
        }

        [Test]
        public void APartMadeBeforeItsChangeEventCame_IsInTheKeptList()
        {
            BuilderSystem.MarkDirty();
            BuilderSystem.RefreshPending();
            var f = Floor(root.transform, 1400f);
            // no frame in between: no change event yet
            BuilderSystem.MarkDirty();
            BuilderSystem.RefreshPending();
            Assert.IsNotNull(f.GetComponent<MeshFilter>().sharedMesh, "built by the refresh of everything");
            AssertKept("made in the same frame");
        }

        static string Boxes(GameObject g) => string.Join(";", g.GetComponentsInChildren<BoxCollider>(true)
            .Select(c => c.transform.TransformPoint(c.center).ToString("F3") + c.size.ToString("F3") + c.transform.rotation.eulerAngles.ToString("F1") + c.gameObject.layer));

        [Test]
        public void RebuildAll_MeshesEachWayOnce_SharesIt_AndGivesTheSameBoxes()
        {
            var a = LevelOps.CreateBuilding("Twin A", new Vector3(1800f, 0f, 0f));
            var c = LevelOps.CreateBuilding("Twin B", new Vector3(1830f, 0f, 0f));
            a.transform.SetParent(root.transform, true);
            c.transform.SetParent(root.transform, true);
            foreach (var h in new[] { a, c })
            {
                RoomLayout.Create(h.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
                foreach (var w in h.GetComponentsInChildren<BuilderWall>()) w.colliderType = PartCollider.Simple;
            }
            BuilderSystem.RefreshAll();
            string before = Boxes(a.gameObject);
            BuilderSystem.Timing = new Dictionary<string, double>();
            try
            {
                BuilderSystem.RefreshAll(true);
                BuilderSystem.Timing.TryGetValue("count wall meshers skipped (twin in this pass)", out double skipped);
                Assert.Greater(skipped, 0, "the second house's walls take the first's");
            }
            finally { BuilderSystem.Timing = null; }
            var wa = a.GetComponentsInChildren<BuilderWall>();
            var wb = c.GetComponentsInChildren<BuilderWall>();
            for (int i = 0; i < wa.Length; i++)
                Assert.AreSame(wa[i].GetComponent<MeshFilter>().sharedMesh, wb[i].GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(before, Boxes(a.gameObject), "the boxes taken again stand where they did");
            BuilderSystem.RefreshAll(true);
            Assert.AreEqual(before, Boxes(a.gameObject), "and again");
            Assert.IsTrue(a.GetComponentsInChildren<BoxCollider>(true).All(b => b.gameObject.name == "Box" && b.GetComponents<Component>().Length == 2));
        }

        [Test]
        public void MeshChecksTakenFromATwin_AreThePartsOwn()
        {
            var a = LevelOps.CreateBuilding("Check A", new Vector3(1900f, 0f, 0f));
            var c = LevelOps.CreateBuilding("Check B", new Vector3(1930f, 0f, 7f));
            c.transform.rotation = Quaternion.Euler(0f, 37f, 0f);
            a.transform.SetParent(root.transform, true);
            c.transform.SetParent(root.transform, true);
            foreach (var h in new[] { a, c }) RoomLayout.Create(h.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            BuilderSystem.RefreshAll(true);
            // one wall with a face of its mesh turned the wrong way: an issue to find, the same for both
            var wa = a.GetComponentsInChildren<BuilderWall>()[0];
            var wb = c.GetComponentsInChildren<BuilderWall>()[0];
            var mesh = wa.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(mesh, wb.GetComponent<MeshFilter>().sharedMesh);
            var tris = mesh.GetTriangles(0);
            (tris[0], tris[1]) = (tris[1], tris[0]);
            mesh.SetTriangles(tris, 0);
            foreach (var w in new[] { wa, wb })
            {
                var own = BakeChecks.Part(w);
                var twin = BakeChecks.Part(w, "test signature");
                Assert.IsNotEmpty(own);
                Assert.AreEqual(string.Join(",", own.Select(i => i.kind + ":" + i.count).OrderBy(x => x)), string.Join(",", twin.Select(i => i.kind + ":" + i.count).OrderBy(x => x)));
                foreach (var i in twin)
                {
                    Assert.AreSame(w, i.part);
                    var o = own.First(x => x.kind == i.kind);
                    Assert.Less((o.at - i.at).magnitude, 1e-3f, "where it is: on this part, not on the other");
                }
            }
        }

        [UnityTest]
        public IEnumerator ARootMovedWithoutARebuild_IsRememberedWhereItIsNow()
        {
            var a = Floor(root.transform, 1300f);
            yield return FromUpdate();
            root.transform.position += new Vector3(50f, 0f, 0f);
            BuilderSystem.RefreshAll();
            Assert.IsTrue(BuilderSystem.RootIndex.TryGetBounds(root, out var bounds));
            Assert.Greater(bounds.min.x, 1340f, "its place now, not where it was");
        }
    }
}
