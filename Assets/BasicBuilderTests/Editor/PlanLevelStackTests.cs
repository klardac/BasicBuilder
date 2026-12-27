using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.4: Auto Elevation (2.43's stack of levels) and the building's new-level height and slab.</summary>
    public class PlanLevelStackTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        static PlanLevel L(BuildingData d, PartId id) => d.Plan.levels.Find(l => l.id == id);

        [Test]
        public void NewLevels_TakeTheBuildingsHeightAndSlab_StackedAboveAndBelow_OneUndoStepEach()
        {
            var d = PlanStairsTests.House(made, 0f, 6f, 4f, 1);
            var ground = d.Plan.levels[0].id;
            Undo.IncrementCurrentGroup();
            var first = PlanInspector.AddLevel(d, true);
            Assert.AreEqual((1, 3f, 3f, 0.2f), (L(d, first).index, L(d, first).elevation, L(d, first).height, L(d, first).slab));
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Defaults", q => { q.defaultLevelHeight = 2.8f; q.defaultSlab = 0.25f; }));
            Undo.IncrementCurrentGroup();
            var second = PlanInspector.AddLevel(d, true);
            Assert.AreEqual((2, 6f, 2.8f, 0.25f), (L(d, second).index, L(d, second).elevation, L(d, second).height, L(d, second).slab));
            Undo.IncrementCurrentGroup();
            var basement = PlanInspector.AddLevel(d, false);
            Assert.AreEqual(-1, L(d, basement).index);
            Assert.AreEqual(-2.8f, L(d, basement).elevation, 1e-5f);
            Assert.AreEqual(0f, L(d, ground).elevation);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            Assert.AreEqual(3, d.Plan.levels.Count, "the basement undone alone");
        }

        [Test]
        public void ALevelsHeight_MovesTheAutoLevelsAbove_NotOneSetByHand_RemovingALevelKeepsTheGap_TillStacked()
        {
            var d = PlanStairsTests.House(made, 20f, 6f, 4f, 3);
            var ids = d.Plan.levels.OrderBy(l => l.index).Select(l => l.id).ToList();
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, ids[0], 3.5f)));
            Assert.AreEqual((3.5f, 6.5f), (L(d, ids[1]).elevation, L(d, ids[2]).elevation));
            // the top one set by hand: it stays
            Assert.IsTrue(PlanFields.Commit(d, "Manual", q => { int i = q.levels.FindIndex(l => l.id == ids[2]); var l = q.levels[i]; l.manualElevation = true; q.levels[i] = l; }));
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, ids[0], 3f)));
            Assert.AreEqual((3f, 6.5f), (L(d, ids[1]).elevation, L(d, ids[2]).elevation));
            // on again: stacked
            Assert.IsTrue(PlanFields.Commit(d, "Auto", q => { int i = q.levels.FindIndex(l => l.id == ids[2]); var l = q.levels[i]; l.manualElevation = false; q.levels[i] = l; BuildingPlanOps.Stack(q); }));
            Assert.AreEqual(6f, L(d, ids[2]).elevation);
            // the middle one gone: the top one stays where it was, the gap kept, through the next height change too
            Assert.IsTrue(PlanEdits.Edit(d, "Remove", q => BuildingPlanOps.RemoveLevel(q, ids[1], true)));
            Assert.AreEqual((1, 6f, true), (L(d, ids[2]).index, L(d, ids[2]).elevation, L(d, ids[2]).manualElevation));
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, ids[0], 3.2f)));
            Assert.AreEqual(6f, L(d, ids[2]).elevation, 1e-5f, "not moved down unasked");
            // Stack Levels, asked: the gap closed
            Assert.IsTrue(PlanFields.Commit(d, "Stack Levels", BuildingPlanOps.StackAll));
            Assert.AreEqual((3.2f, false), (L(d, ids[2]).elevation, L(d, ids[2]).manualElevation));
        }
    }
}
