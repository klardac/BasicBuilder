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
    }
}
