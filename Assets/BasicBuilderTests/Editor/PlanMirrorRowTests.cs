using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.8: the Mirror tool on 3.0 parts (a part of its own, a copy or in place) and rows of openings on a 3.0 wall.</summary>
    public class PlanMirrorRowTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        [Test]
        public void AMirrorCopy_IsAPartOfItsOwn_AcrossItsSide_InOneUndoStep()
        {
            var d = PlanStairsTests.House(made, 1100f, 10f, 8f, 1);
            Assert.IsTrue(PlanFields.Commit(d, "Col", q => BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(3f, 2f), new PlanColumn { width = 0.4f, depth = 0.4f })));
            var src = d.Plan.columns[0].id;
            Undo.IncrementCurrentGroup();
            var id = PlanMirror.Mirror(d, src, false, false, out var why);
            Assert.IsFalse(id.IsNone, why);
            Assert.AreEqual(2, d.Plan.columns.Count);
            Assert.AreEqual(0, d.Plan.arrays.Count, "no array left");
            var copy = BuildingPlanOps.Column(d.Plan, id);
            Assert.Greater(copy.position.x, 3f, "beside it, across X");
            Assert.AreEqual(2f, copy.position.y, 1e-4f);
            // across Z: beside it the other way
            var z = PlanMirror.Mirror(d, src, false, true, out why);
            Assert.Greater(BuildingPlanOps.Column(d.Plan, z).position.y, 2f);
            Assert.AreEqual(3f, BuildingPlanOps.Column(d.Plan, z).position.x, 1e-4f);
            Undo.PerformUndo();
            Undo.PerformUndo();
            Assert.AreEqual(1, d.Plan.columns.Count, "one Undo step each");
        }

        [Test]
        public void MirroredInPlace_StairsTurnTheOtherWay_WhereTheyWere_AWallFloorsFollowIsRefused()
        {
            var d = PlanStairsTests.House(made, 1120f, 10f, 8f, 2);
            var src = DirectEdit.AddStairs(d, d.Plan.levels[0].id, new Vector2(3f, 3f));
            Assert.IsTrue(PlanFields.Commit(d, "L", q => { var s = BuildingPlanOps.Stairs(q, src); s.modules = new List<StairModule> { StairModule.Flight(8), StairModule.Landing(StairTurn.Left), StairModule.Flight(8) }; }));
            var at = BuildingPlanOps.Stairs(d.Plan, src).position;
            var id = PlanMirror.Mirror(d, src, true, false, out var why);
            Assert.IsFalse(id.IsNone, why);
            Assert.AreEqual(1, d.Plan.stairs.Count, "in its place");
            Assert.IsNull(BuildingPlanOps.Stairs(d.Plan, src), "the old one went");
            var st = BuildingPlanOps.Stairs(d.Plan, id);
            Assert.AreEqual(at.x, st.position.x, 1e-4f, "through its middle");
            Assert.AreEqual(at.y, st.position.y, 1e-4f);
            Assert.AreEqual(StairTurn.Right, st.modules[1].turn, "turning the other way");

            var wall = d.Plan.walls[0].id;
            Assert.IsTrue(PlanMirror.Mirror(d, wall, true, false, out why).IsNone);
            StringAssert.Contains("follow", why);
            Assert.IsFalse(PlanMirror.Mirror(d, wall, false, false, out why).IsNone, why);
        }

        [Test]
        public void ARowOfWindows_AndTheSideFilled_AreOpeningsOfTheirOwn_InOneUndoStep()
        {
            var d = PlanStairsTests.House(made, 1160f, 12f, 6f, 1);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 0f };
            var row = PlanOpeningPlace.Row(h, false, 3, 2f, 2.5f, 1f, 1.2f);
            CollectionAssert.AreEqual(new[] { 2f, 4.5f, 7f }, row);
            Undo.IncrementCurrentGroup();
            var ids = PlanOpeningPlace.Place(h, OpeningKind.Window, row, 1.2f, 1.4f, 0.9f);
            Assert.AreEqual(3, ids.Count);
            Assert.AreEqual(3, d.Plan.openings.Count);
            Assert.AreEqual(0, d.Plan.arrays.Count, "no array");
            Undo.PerformUndo();
            Assert.AreEqual(0, d.Plan.openings.Count, "one Undo step");

            // filled: spread between margins of 1 m
            var fill = PlanOpeningPlace.Row(h, true, 4, 0f, 0f, 1f, 1.2f);
            Assert.AreEqual(4, fill.Count);
            float length = (d.Plan.walls[0].corners[1].position - d.Plan.walls[0].corners[0].position).magnitude;
            Assert.AreEqual(1.6f, fill[0], 1e-4f);
            Assert.AreEqual(length - 1.6f, fill[3], 1e-4f);
            Assert.AreEqual(4, PlanOpeningPlace.Place(h, OpeningKind.Window, fill, 1.2f, 1.4f, 0.9f).Count);
            // overlapping ones: none placed
            Assert.AreEqual(0, PlanOpeningPlace.Place(h, OpeningKind.Window, new List<float> { 5f, 5.3f }, 1.2f, 1.4f, 0.9f).Count);
            Assert.AreEqual(4, d.Plan.openings.Count);
        }
    }
}
