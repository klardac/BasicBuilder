using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.4: the selected part's handles and what moving them does.</summary>
    public class PlanSmartHandleTests
    {
        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [Test]
        public void AFacesHeight_AndAnOpeningsSidesTopAndSill_Move()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            var p = d.Plan;
            Assert.IsTrue(d.TryFind(p.walls[0].corners[0].edge, out var face));
            var hs = SmartHandles.Of(d, face);
            Assert.AreEqual(2, hs.Count, "its height and its thickness");
            var copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, face, SmartHandles.Grip.WallHeight, 0.5f)(copy);
            Assert.AreEqual(PlanGeometry.WallHeight(p, p.walls[0]) + 0.5f, copy.walls[0].height, 1e-4f);
            Assert.IsFalse(copy.walls[0].autoHeight);
            Assert.IsNotNull(SmartHandles.Note(d, face, SmartHandles.Grip.WallHeight), "the view says Auto Height goes off");
            copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, face, SmartHandles.Grip.WallThickness, 0.05f)(copy);
            Assert.AreEqual(p.walls[0].thickness + 0.1f, copy.walls[0].thickness, 1e-4f, "both faces move");

            int wi = p.openings.FindIndex(o => o.kind == OpeningKind.Window);
            Assert.IsTrue(d.TryFind(p.openings[wi].id, out var win));
            Assert.AreEqual(4, SmartHandles.Of(d, win).Count, "left, right, top, sill");
            var o0 = p.openings[wi];
            copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, win, SmartHandles.Grip.OpeningRight, 0.4f)(copy);
            Assert.AreEqual(o0.width + 0.4f, copy.openings[wi].width, 1e-4f);
            Assert.AreEqual(o0.along - o0.width * 0.5f, copy.openings[wi].along - copy.openings[wi].width * 0.5f, 1e-4f, "its left side kept");
            copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, win, SmartHandles.Grip.OpeningSill, 0.2f)(copy);
            Assert.AreEqual(o0.bottom + o0.height, copy.openings[wi].bottom + copy.openings[wi].height, 1e-4f, "its top kept");
            Assert.AreEqual(o0.bottom - 0.2f, copy.openings[wi].bottom, 1e-4f);

            int di = p.openings.FindIndex(o => o.kind == OpeningKind.Door);
            Assert.IsTrue(d.TryFind(p.openings[di].id, out var door));
            Assert.AreEqual(3, SmartHandles.Of(d, door).Count, "no sill");
        }

        [Test]
        public void ARoofsStairsAndFurniture_HaveTheirSizes()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var p = d.Plan;
            BuildingPlan Copy() => JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));

            Assert.IsTrue(d.TryFind(p.roofs[0].id, out var roof));
            Assert.AreEqual(p.roofs[0].type == RoofType.Flat ? 1 : 2, SmartHandles.Of(d, roof).Count, "pitch and overhang");
            var copy = Copy();
            SmartHandles.Change(d, roof, SmartHandles.Grip.RoofOverhang, 0.2f)(copy);
            Assert.AreEqual(p.roofs[0].overhang + 0.2f, copy.roofs[0].overhang, 1e-4f);
            copy = Copy();
            SmartHandles.Change(d, roof, SmartHandles.Grip.RoofPitch, 0.5f)(copy);
            Assert.Greater(copy.roofs[0].pitch, p.roofs[0].pitch, "higher: steeper");

            Assert.Greater(p.stairs.Count, 0);
            Assert.IsTrue(d.TryFind(p.stairs[0].id, out var stairs));
            Assert.AreEqual(2, SmartHandles.Of(d, stairs).Count, "width and length");
            copy = Copy();
            SmartHandles.Change(d, stairs, SmartHandles.Grip.StairsWidth, 0.1f)(copy);
            Assert.AreEqual(p.stairs[0].width + 0.2f, copy.stairs[0].width, 1e-4f);
            copy = Copy();
            SmartHandles.Change(d, stairs, SmartHandles.Grip.StairsLength, 0.5f)(copy);
            Assert.Greater(copy.stairs[0].going, p.stairs[0].going, "longer: a longer going");

            var room = p.rooms[0];
            var f = PlanFurnitureRules.AddToRoom(d, room.id, FurnitureType.Table);
            Assert.IsTrue(d.TryFind(f, out var table));
            Assert.AreEqual(3, SmartHandles.Of(d, table).Count, "width, depth, height");
            int fi = table.index;
            copy = Copy();
            SmartHandles.Change(d, table, SmartHandles.Grip.FurnitureHeight, 0.1f)(copy);
            Assert.AreEqual(d.Plan.furniture[fi].model.size.y + 0.1f, copy.furniture[fi].model.size.y, 1e-4f);
            copy = Copy();
            SmartHandles.Change(d, table, SmartHandles.Grip.FurnitureWidth, 0.1f)(copy);
            Assert.AreEqual(d.Plan.furniture[fi].model.size.x + 0.2f, copy.furniture[fi].model.size.x, 1e-4f);
        }

        [Test]
        public void AColumnASpiralAndAnArray_HaveTheirHandles()
        {
            // M10.6 (Astra): the regression tests the column's, the spiral's and the array's handles had not
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            BuildingPlan Copy() => JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
            var level = d.Plan.levels[0].id;
            var col = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Column", p => !(col = BuildingPlanOps.AddColumn(p, level, new Vector2(1f, 1f))).IsNone));
            Assert.IsTrue(d.TryFind(col, out var column));
            var hs = SmartHandles.Of(d, column);
            Assert.AreEqual(2, hs.Count, "height and width");
            var c = d.Plan.columns[column.index];
            float drawn = c.autoHeight ? PlanGeometry.ClearHeight(d.Plan, d.Plan.levels[0]) - c.baseOffset : c.height;
            var copy = Copy();
            SmartHandles.Change(d, column, SmartHandles.Grip.ColumnHeight, 0.5f)(copy);
            Assert.AreEqual(drawn + 0.5f, copy.columns[column.index].height, 1e-3f);
            Assert.IsFalse(copy.columns[column.index].autoHeight, "a dragged height is kept: Auto Height off");
            if (c.autoHeight) Assert.IsNotNull(SmartHandles.Note(d, column, SmartHandles.Grip.ColumnHeight), "the view says so");
            copy = Copy();
            SmartHandles.Change(d, column, SmartHandles.Grip.ColumnWidth, 0.05f)(copy);
            Assert.AreEqual(c.width + 0.1f, copy.columns[column.index].width, 1e-4f, "both sides move");
            if (Mathf.Approximately(c.width, c.depth)) Assert.AreEqual(copy.columns[column.index].width, copy.columns[column.index].depth, 1e-4f, "a square stays square");

            var sp = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Spiral", p => !(sp = BuildingPlanOps.AddSpiralStairs(p, level, new Vector2(3f, 3f))).IsNone));
            Assert.IsTrue(d.TryFind(sp, out var spiral));
            hs = SmartHandles.Of(d, spiral);
            Assert.AreEqual(1, hs.Count);
            Assert.AreEqual(SmartHandles.Grip.SpiralRadius, hs[0].grip);
            float outer = d.Plan.stairs[spiral.index].spiral.outerRadius;
            copy = Copy();
            SmartHandles.Change(d, spiral, SmartHandles.Grip.SpiralRadius, 0.2f)(copy);
            Assert.AreEqual(outer + 0.2f, copy.stairs[spiral.index].spiral.outerRadius, 1e-4f);
            copy = Copy();
            SmartHandles.Change(d, spiral, SmartHandles.Grip.SpiralRadius, -50f)(copy);
            Assert.Greater(copy.stairs[spiral.index].spiral.outerRadius, copy.stairs[spiral.index].spiral.innerRadius, "never inside its middle");

            var arr = PlanInspector.MakeArray(d, col, ArrayType.Linear);
            Assert.IsFalse(arr.IsNone);
            Assert.IsTrue(d.TryFind(arr, out var array));
            hs = SmartHandles.Of(d, array);
            Assert.AreEqual(2, hs.Count, "spacing and count");
            var a = d.Plan.arrays[array.index];
            copy = Copy();
            SmartHandles.Change(d, array, SmartHandles.Grip.ArraySpacing, 0.5f)(copy);
            Assert.AreEqual(a.step.magnitude + 0.5f, copy.arrays[array.index].step.magnitude, 1e-4f);
            Assert.AreEqual(0f, Vector3.Angle(a.step, copy.arrays[array.index].step), 1e-3f, "its way kept");
            copy = Copy();
            SmartHandles.Change(d, array, SmartHandles.Grip.ArrayCount, a.step.magnitude * 2f)(copy);
            Assert.AreEqual(a.countX + 2, copy.arrays[array.index].countX, "a step's length: one more");
            copy = Copy();
            SmartHandles.Change(d, array, SmartHandles.Grip.ArrayCount, -1000f)(copy);
            Assert.AreEqual(1, copy.arrays[array.index].countX, "never under one");
        }

        [Test]
        public void ASmallPartsLabels_KeepOffItsHandles_AndTheToolbarOffTheOverlays()
        {
            // M10.6: a label over a handle moves (below first); one with room stays
            var taken = new System.Collections.Generic.List<Rect> { new Rect(90f, 90f, 20f, 20f) };
            var over = new Rect(66f, 90f, 68f, 20f);
            var moved = DimensionLabels.Clear(over, taken);
            Assert.IsFalse(moved.Overlaps(taken[0]));
            Assert.AreEqual(over.y + 24f, moved.y, 1e-4f, "below first");
            var free = new Rect(300f, 300f, 68f, 20f);
            Assert.AreEqual(free, DimensionLabels.Clear(free, taken));
            // the Tools column at the left moves the toolbar's room right; a bar at the top moves its top down
            var view = new Rect(4f, 4f, 640f, 400f);
            var left = ContextToolbar.Around(view, new Rect(0f, 40f, 34f, 260f));
            Assert.AreEqual(38f, left.xMin, 1e-4f);
            Assert.AreEqual(view.xMax, left.xMax, 1e-4f);
            var top = ContextToolbar.Around(view, new Rect(300f, 0f, 330f, 30f));
            Assert.AreEqual(34f, top.yMin, 1e-4f);
            Assert.AreEqual(view, ContextToolbar.Around(view, new Rect(900f, 0f, 30f, 30f)), "one outside: no change");
        }
    }
}
