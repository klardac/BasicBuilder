using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Every edit can be undone and the mesh follows; a bake cannot be undone.</summary>
    public class UndoTests
    {
        GameObject root;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            root = new GameObject("Undo Test Root");
        }

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
            Undo.ClearAll();
        }

        static void Step(string name)
        {
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(name);
        }

        [Test]
        public void UndoingACornerMove_BringsTheMeshBack()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, root.transform);
            f.autoThickness = false;
            BuilderSystem.Refresh(f, true);
            Step("Setup");
            var mesh = f.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(4f, mesh.bounds.max.x, 1e-4f);

            // drag a corner, as the handles do
            Undo.RecordObject(f, "Move Corner");
            var p = f.points[1]; p.position = new Vector2(6f, 0f); f.points[1] = p;
            BuilderSystem.Refresh(f);
            Step("Move");
            Assert.AreEqual(6f, f.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-4f);

            Undo.PerformUndo();
            Assert.AreEqual(4f, f.points[1].position.x, 1e-4f, "the corner is back");
            Assert.IsTrue(BuilderSystem.Refresh(f), "the mesh is rebuilt although the saved signature matches again");
            Assert.AreEqual(4f, f.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-4f, "and so is the mesh");

            Undo.PerformRedo();
            Assert.IsTrue(BuilderSystem.Refresh(f));
            Assert.AreEqual(6f, f.GetComponent<MeshFilter>().sharedMesh.bounds.max.x, 1e-4f, "redo too");
        }

        [Test]
        public void UndoingARingMove_BringsTheColumnBack()
        {
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, root.transform, Vector3.zero);
            Step("Setup");
            float before = c.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x;
            int ring = c.rings.FindIndex(r => r.anchor == RingAnchor.Bottom && r.height == 0f);
            ColumnOps.MoveRing(c, ring, 0f, 0.3f);
            Step("Move Ring");
            Assert.Greater(c.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x, before + 0.1f);
            Undo.PerformUndo();
            BuilderSystem.Refresh(c);
            Assert.AreEqual(before, c.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x, 1e-4f);
        }

        [Test]
        public void UndoingAPreset_BringsTheStairsBack()
        {
            var st = StairOps.Create(StairPreset.Straight, root.transform, Vector3.zero);
            Step("Setup");
            var size = st.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            StairOps.ApplyPreset(st, StairPreset.UShape);
            Step("Preset");
            Assert.AreNotEqual(size, st.GetComponent<MeshFilter>().sharedMesh.bounds.size);
            Undo.PerformUndo();
            BuilderSystem.Refresh(st);
            Assert.AreEqual(size, st.GetComponent<MeshFilter>().sharedMesh.bounds.size);
        }

        [Test]
        public void Bake_CannotBeUndone()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, root.transform, 0.2f);
            Step("Create");
            Undo.RecordObject(w, "Wall Thickness");
            w.thickness = 0.3f;
            BuilderSystem.Refresh(w);
            Step("Edit");
            var go = w.gameObject;
            var window = new GameObject("Window");
            window.transform.SetParent(go.transform, false);
            window.AddComponent<BuilderOpening>();
            BuilderSystem.Refresh(w);
            Step("Window");

            Assert.AreEqual(1, BakeOps.Bake(new[] { go }));
            Step("After Bake");
            for (int i = 0; i < 5; i++) Undo.PerformUndo();

            Assert.IsTrue(go != null, "undo does not remove the baked object");
            Assert.IsNull(go.GetComponent<BuilderWall>(), "nor bring its settings back");
            Assert.IsTrue(window == null, "the empty window object is not brought back either");
            StringAssert.StartsWith("Baked", go.GetComponent<MeshFilter>().sharedMesh.name);
            Assert.AreEqual(0.3f, go.GetComponent<MeshFilter>().sharedMesh.bounds.size.z, 1e-4f, "the baked shape stays");
        }
    }
}
