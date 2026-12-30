using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.3: sizes typed into the Scene view's labels.</summary>
    public class PlanDimensionTests
    {
        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close()
        {
            DirectEdit.ClearSelection();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void TypedLengths_InMetresCentimetresMillimetres_OrByHowMuch()
        {
            bool cm = BuilderSettings.instance.centimetres;
            try
            {
                BuilderSettings.instance.centimetres = false;
                float v;
                Assert.IsTrue(DimensionLabels.Parse("4.5", 3f, out v)); Assert.AreEqual(4.5f, v, 1e-5f);
                Assert.IsTrue(DimensionLabels.Parse("4,5", 3f, out v)); Assert.AreEqual(4.5f, v, 1e-5f);
                Assert.IsTrue(DimensionLabels.Parse("450cm", 3f, out v)); Assert.AreEqual(4.5f, v, 1e-5f);
                Assert.IsTrue(DimensionLabels.Parse("4500 mm", 3f, out v)); Assert.AreEqual(4.5f, v, 1e-5f);
                Assert.IsTrue(DimensionLabels.Parse("+0.5", 3f, out v)); Assert.AreEqual(3.5f, v, 1e-5f);
                Assert.IsTrue(DimensionLabels.Parse("-20cm", 3f, out v)); Assert.AreEqual(2.8f, v, 1e-5f);
                Assert.IsTrue(DimensionLabels.Parse("4.5m", 3f, out v)); Assert.AreEqual(4.5f, v, 1e-5f);
                Assert.IsFalse(DimensionLabels.Parse("abc", 3f, out _));
                Assert.IsFalse(DimensionLabels.Parse("-5", 3f, out _), "not below nothing");
                Assert.IsFalse(DimensionLabels.Parse("", 3f, out _));
                BuilderSettings.instance.centimetres = true;
                Assert.IsTrue(DimensionLabels.Parse("450", 3f, out v)); Assert.AreEqual(4.5f, v, 1e-5f, "a bare number in the unit shown");
            }
            finally { BuilderSettings.instance.centimetres = cm; }
        }

        [Test]
        public void AWallsLength_AndAnOpeningsSize_Typed_AreOneUndoEach()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            Undo.IncrementCurrentGroup();
            var w = d.Plan.walls[0];
            var edge = w.corners[0].edge;
            Assert.IsTrue(d.TryFind(edge, out var face));
            var labels = DimensionLabels.Of(d, edge, face);
            Assert.AreEqual(1, labels.Count);
            float was = labels[0].value;
            Assert.IsFalse(DimensionLabels.Apply(d, edge, DimensionLabels.Size.WallLength, was + 5f), "too long for what joins it: refused, not half done");
            Assert.IsNotNull(DimensionLabels.Refused);
            Assert.AreEqual(was, Vector2.Distance(d.Plan.walls[0].corners[0].position, d.Plan.walls[0].corners[1].position), 1e-3f, "unchanged");
            Assert.IsTrue(DimensionLabels.Apply(d, edge, DimensionLabels.Size.WallLength, was + 0.1f));
            var w2 = d.Plan.walls[0];
            Assert.AreEqual(was + 0.1f, Vector2.Distance(w2.corners[0].position, w2.corners[1].position), 1e-3f, "the face as long as typed");
            Undo.PerformUndo();
            var w3 = d.Plan.walls[0];
            Assert.AreEqual(was, Vector2.Distance(w3.corners[0].position, w3.corners[1].position), 1e-3f, "one Undo step");

            Undo.IncrementCurrentGroup();
            int oi = d.Plan.openings.FindIndex(o => o.kind == OpeningKind.Window);
            var id = d.Plan.openings[oi].id;
            Assert.IsTrue(d.TryFind(id, out var op));
            Assert.AreEqual(2, DimensionLabels.Of(d, id, op).Count, "width and height");
            float wide = d.Plan.openings[oi].width;
            Assert.IsTrue(DimensionLabels.Apply(d, id, DimensionLabels.Size.Width, wide - 0.2f));
            Assert.AreEqual(wide - 0.2f, d.Plan.openings[oi].width, 1e-4f);
            Undo.PerformUndo();
            Assert.AreEqual(wide, d.Plan.openings[oi].width, 1e-4f, "one Undo step");
        }
    }
}
