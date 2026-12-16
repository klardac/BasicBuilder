using System.Collections;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>An undo looks first at the roots its step was seen changing, then at every other root, a few a frame.</summary>
    public class FastUndoTests
    {
        GameObject a, b;
        BuilderFloor fa, fb;

        static BuilderFloor Floor(GameObject root, float x)
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(x, 0), new PlanPoint(x + 4, 0), new PlanPoint(x + 4, 3), new PlanPoint(x, 3) }, root.transform);
            f.autoThickness = false;
            return f;
        }

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            a = new GameObject("Fast Undo A");
            b = new GameObject("Fast Undo B");
            fa = Floor(a, 900f);
            fb = Floor(b, 950f);
            BuilderSystem.RefreshAll();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Undo.ClearAll();
        }

        static void Move(BuilderFloor f, float x)
        {
            Undo.RecordObject(f, "Move Corner");
            var p = f.points[1]; p.position = new Vector2(x, 0f); f.points[1] = p;
        }

        [UnityTest]
        public IEnumerator AStepChangeSeenOnlyInPart_IsStillFollowed_ByTheLookAtEveryRoot()
        {
            yield return null;
            BuilderSystem.RefreshPending();
            Undo.IncrementCurrentGroup();
            Move(fa, 906f);
            Move(fb, 956f);
            Undo.FlushUndoRecordObjects();
            yield return null;
            BuilderSystem.RefreshPending();
            Undo.IncrementCurrentGroup();
            Assert.AreEqual(906f, fa.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f);
            Assert.AreEqual(956f, fb.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f);

            // b's change as if missed: the undo answers from a at once, and finds b after
            BuilderSystem.Unsee(fb);
            BuilderSystem.Unsee(fb.gameObject);
            Undo.PerformUndo();
            BuilderSystem.RefreshPending();
            Assert.AreEqual(904f, fa.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f, "the root seen changing, at once");
            for (int i = 0; i < 200 && (BuilderSystem.VerifyLeft > 0 || fb.GetComponent<MeshFilter>().sharedMesh.bounds.max.x > 955f); i++)
            {
                yield return null;
                BuilderSystem.RefreshPending();
            }
            Assert.AreEqual(954f, fb.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f, "the other root, a few frames later");
        }

        [UnityTest]
        public IEnumerator ASave_LooksAtWhatAnUndoLeftForLater_First()
        {
            yield return null;
            BuilderSystem.RefreshPending();
            Undo.IncrementCurrentGroup();
            Move(fa, 906f);
            Move(fb, 956f);
            Undo.FlushUndoRecordObjects();
            yield return null;
            BuilderSystem.RefreshPending();
            Undo.IncrementCurrentGroup();
            BuilderSystem.Unsee(fb);
            BuilderSystem.Unsee(fb.gameObject);
            BuilderSystem.VerifyBudgetMs = 0; // nothing looked at in the frames, only by Settle
            try
            {
                Undo.PerformUndo();
                BuilderSystem.RefreshPending();
                Assert.AreEqual(955f, fb.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1.5f, "not yet: left for later");
                BuilderSystem.Settle();
                Assert.AreEqual(954f, fb.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f, "settled: as it is now");
                Assert.AreEqual(0, BuilderSystem.VerifyLeft);
            }
            finally { BuilderSystem.VerifyBudgetMs = 4.0; }
        }

        [UnityTest]
        public IEnumerator UndoRedoUndo_InOneGo_EndsAsTheSceneIs()
        {
            yield return null;
            BuilderSystem.RefreshPending();
            Undo.IncrementCurrentGroup();
            Move(fa, 906f);
            Move(fb, 956f);
            Undo.FlushUndoRecordObjects();
            yield return null;
            BuilderSystem.RefreshPending();
            Undo.IncrementCurrentGroup();
            BuilderSystem.Unsee(fb);
            BuilderSystem.Unsee(fb.gameObject);
            Undo.PerformUndo();
            BuilderSystem.RefreshPending();
            Undo.PerformRedo();
            BuilderSystem.RefreshPending();
            Undo.PerformUndo();
            BuilderSystem.RefreshPending();
            for (int i = 0; i < 200 && BuilderSystem.VerifyLeft > 0; i++)
            {
                yield return null;
                BuilderSystem.RefreshPending();
            }
            yield return null;
            BuilderSystem.RefreshPending();
            Assert.AreEqual(904f, fa.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f);
            Assert.AreEqual(954f, fb.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f, "the queue of the first undo never put back an older state");
        }

        [Test]
        public void AnUndoOfAStepNeverSeen_LooksAtEveryRoot()
        {
            Undo.IncrementCurrentGroup();
            Move(fa, 907f);
            Undo.FlushUndoRecordObjects();
            BuilderSystem.Refresh(fa, false);
            BuilderSystem.RefreshAll();
            Undo.IncrementCurrentGroup();
            BuilderSystem.Unsee(fa);
            BuilderSystem.Unsee(fa.gameObject);
            Undo.PerformUndo();
            BuilderSystem.RefreshPending();
            Assert.AreEqual(904f, fa.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-3f);
        }
    }
}
