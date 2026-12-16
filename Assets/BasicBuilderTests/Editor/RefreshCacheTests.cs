using System.Collections;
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
