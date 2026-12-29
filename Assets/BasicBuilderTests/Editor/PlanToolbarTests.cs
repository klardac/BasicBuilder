using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.7: the toolbar's and menus' 3.0 ways (Create Building, Cutter) and new spiral stairs no one can walk up.</summary>
    public class PlanToolbarTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            BuilderContext.Refresh();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        [Test]
        public void CreateBuilding_FollowsTheNewBuildingSystem()
        {
            var was = BuilderContext.NewBuildingSystem;
            try
            {
                BuilderContext.NewBuildingSystem = BackendKind.Plan;
                var go = BasicBuilderMenu.NewBuilding(new Vector3(900f, 0f, 0f), null);
                made.Add(go);
                Assert.IsNotNull(go.GetComponent<BuildingData>(), "a 3.0 building");
                Assert.IsNull(go.GetComponent<Building>());
                Assert.AreEqual(1, go.GetComponent<BuildingData>().Plan.levels.Count);
                BuilderContext.NewBuildingSystem = BackendKind.Legacy;
                var old = BasicBuilderMenu.NewBuilding(new Vector3(920f, 0f, 0f), null);
                made.Add(old);
                Assert.IsNotNull(old.GetComponent<Building>(), "a 2.x one");
            }
            finally { BuilderContext.NewBuildingSystem = was; }
        }

        [Test]
        public void TheToolbarsCutter_GoesThroughTheSelected3Part()
        {
            var d = PlanStairsTests.House(made, 940f, 6f, 4f, 1);
            DirectEdit.SelectId(d, d.Plan.walls[0].id);
            BuilderContext.Refresh();
            Assert.AreEqual(BackendKind.Plan, BuilderContext.ActiveBackend);
            AddCutter.PlanCutter();
            Assert.AreEqual(1, d.Plan.cutters.Count);
            Assert.Contains(d.Plan.walls[0].id, d.Plan.cutters[0].targets);
        }

        [Test]
        public void NewSpiralStairs_NoOneCanWalkUp_AreRefused_WithWhy()
        {
            var d = PlanStairsTests.House(made, 960f, 8f, 8f, 2);
            var s = PlanSpiralSettings.Default;
            s.totalAngle = 720f; // two turns up one 3 m level: too little headroom
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var id = DirectEdit.AddSpiralStairs(d, d.Plan.levels[0].id, new Vector2(4f, 4f), s);
            Assert.IsTrue(id.IsNone, "not made");
            Assert.AreEqual(0, d.Plan.stairs.Count);
            StringAssert.Contains("headroom", BuilderToolRouter.LastRefusal);
            // walkable settings: made
            Assert.IsFalse(DirectEdit.AddSpiralStairs(d, d.Plan.levels[0].id, new Vector2(4f, 4f), PlanSpiralSettings.Default).IsNone);
        }

        [Test]
        public void LengthAndRoomLabels_Show3Buildings()
        {
            var d = PlanStairsTests.House(made, 980f, 6f, 4f, 1);
            Assert.IsTrue(PlanFields.Commit(d, "Room", q => BuildingPlanOps.AddRoomIn(q, q.walls[0].id, "Kitchen")));
            var lengths = LengthLabels.Of(d);
            Assert.AreEqual(4, lengths.Count, "one over each edge");
            Assert.IsTrue(lengths.Exists(l => l.Item2 == Units.Length(6f)));
            var rooms = RoomLabels.Labels(d);
            Assert.AreEqual(1, rooms.Count);
            StringAssert.StartsWith("Kitchen", rooms[0].text);
            float inner = (6f - 0.2f) * (4f - 0.2f);
            StringAssert.Contains($"{inner:0.0} m²", rooms[0].text, "inside its walls");
        }

        [Test]
        public void ASpiralPreset_FitsSpiralStairsOnly()
        {
            var d = PlanStairsTests.House(made, 1000f, 8f, 8f, 2);
            var sp = DirectEdit.AddSpiralStairs(d, d.Plan.levels[0].id, new Vector2(4f, 4f));
            var preset = ScriptableObject.CreateInstance<PlanPartPreset>();
            try
            {
                preset.kind = PartKind.Stairs;
                preset.stairs = new PlanStairs { kind = StairsKind.Spiral, spiral = PlanSpiralSettings.Default };
                int i = d.Plan.stairs.FindIndex(s => s.id == sp);
                Assert.IsTrue(PlanPresets.Fits(preset, d.Plan, PartKind.Stairs, i));
                preset.stairs.kind = StairsKind.Straight;
                Assert.IsFalse(PlanPresets.Fits(preset, d.Plan, PartKind.Stairs, i), "a straight stairs' preset: not on spiral stairs");
            }
            finally { Object.DestroyImmediate(preset); }
        }
    }
}
