using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.6b: with a 3.0 building worked on, 2.x tools do not act on it, nor on a 2.x building in its place.</summary>
    public class PlanRoutingTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            PlanFields.Drag.Cancel();
            Selection.objects = new Object[0];
            BuilderContext.Refresh();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        [Test]
        public void ABuildingsOwnSlider_Dragged_IsKept()
        {
            var d = PlanStairsTests.House(made, 800f, 6f, 4f, 1);
            Undo.IncrementCurrentGroup();
            PlanFields.Drag.Move(d, "Foundation Depth", q => q.foundationDepth = 0.7f, PartKind.None, -1, PartId.None);
            PlanFields.Drag.Commit();
            Assert.AreEqual(0.7f, d.Plan.foundationDepth, 1e-5f, "not dropped as the release of a part that is gone");
        }

        [Test]
        public void APlanImage_IsIn3sContext_AndNo2xBuildingStandsInForA3One()
        {
            var d = PlanStairsTests.House(made, 820f, 6f, 4f, 1);
            var old = LevelOps.CreateBuilding("Only 2.x", new Vector3(860f, 0f, 0f));
            made.Add(old.gameObject);
            var img = PlanImageOps.Create(d, d.Plan.levels[0].id);
            made.Add(img.gameObject);
            Assert.IsFalse(BuilderContext.Legacy.Owns(img.gameObject, out _), "not a 2.x part");
            Assert.IsTrue(BuilderContext.Plan.Owns(img.gameObject, out var b));
            Assert.AreSame(d, b);

            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            Assert.IsNull(LevelOps.FindBuilding(), "the scene's only 2.x building is not the selection's");
            Assert.IsNull(PresetOps.PartOf(d.gameObject), "a Unity preset does not write over its plan");
        }

        [Test]
        public void ACopysDeleteArray_AndAnArrayOrCutter_AreDeletedAsParts()
        {
            var d = PlanStairsTests.House(made, 840f, 6f, 4f, 1);
            var col = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Column", q => col = BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(1f, 1f))));
            var arr = PlanInspector.MakeArray(d, col, ArrayType.Linear);
            Assert.IsTrue(PlanArrays.CopyOf(d, PartId.Derive(arr, col, 1, 0), out var c));
            Assert.AreEqual(arr, c.array);
            Assert.IsTrue(DirectEdit.RemovePart(d, arr));
            Assert.IsNull(BuildingPlanOps.Array(d.Plan, arr));
            var cut = PlanInspector.AddCutter(d, d.Plan.walls[0].id);
            Assert.IsFalse(cut.IsNone);
            Assert.IsTrue(DirectEdit.RemovePart(d, cut));
            Assert.AreEqual(0, d.Plan.cutters.Count);
        }
    }
}
