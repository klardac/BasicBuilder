using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A7 evaluation: rooms found from a level's walls (nothing changed in the plan).</summary>
    public class PlanRoomDiscoveryTests
    {
        static readonly Vector2[] Box = { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 6), new Vector2(0, 6) };

        static float Area(BuildingPlan p, List<RoomSide> sides) =>
            Mathf.Abs(PlanOps.Area(PlanGeometry.RoomOutline(p, new PlanRoom { sides = sides })));

        [Test]
        public void AClosedWall_IsOneRoom_TheInsideOfItsFaces()
        {
            var p = BuildingPlanOps.New();
            var outer = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
            string before = JsonUtility.ToJson(p);
            var rooms = RoomDiscovery.Find(p, p.levels[0].id);
            Assert.AreEqual(before, JsonUtility.ToJson(p), "nothing changed");
            Assert.AreEqual(1, rooms.Count);
            Assert.AreEqual(4, rooms[0].sides.Count);
            Assert.AreEqual(9.8f * 5.8f, Area(p, rooms[0].sides), 1e-3f);
            Assert.IsFalse(RoomDiscovery.Known(p, rooms[0].sides));
            BuildingPlanOps.AddRoomIn(p, outer);
            Assert.IsTrue(RoomDiscovery.Known(p, rooms[0].sides), "the same as the room made on the wall");
        }

        [Test]
        public void APartition_MakesTwoRooms_ThatShareIt()
        {
            var p = BuildingPlanOps.New();
            var outer = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
            var part = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(5, 0), new Vector2(5, 6) }, false, 0.12f);
            var rooms = RoomDiscovery.Find(p, p.levels[0].id);
            Assert.AreEqual(2, rooms.Count);
            foreach (var (sides, _) in rooms)
            {
                Assert.AreEqual(4, sides.Count);
                Assert.AreEqual(1, sides.FindAll(s => s.wall == part).Count, "each has the partition as a side");
                Assert.AreEqual((5f - 0.1f - 0.06f) * 5.8f, Area(p, sides), 1e-3f);
            }
            var a = rooms[0].sides.Find(s => s.wall == part);
            var b = rooms[1].sides.Find(s => s.wall == part);
            Assert.AreNotEqual(a.left, b.left, "one on each side of it");
        }

        [Test]
        public void AWallEndingInsideARoom_IsNotASide_AndOtherLevelsAreLeftOut()
        {
            var p = BuildingPlanOps.New();
            BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
            BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(5, 0), new Vector2(5, 3) }, false, 0.12f);
            var up = BuildingPlanOps.AddLevel(p, 1, 3f);
            BuildingPlanOps.AddWall(p, up, new[] { new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 4), new Vector2(0, 4) }, true);
            var rooms = RoomDiscovery.Find(p, p.levels[0].id);
            Assert.AreEqual(1, rooms.Count);
            Assert.AreEqual(4, rooms[0].sides.Count);
            Assert.AreEqual(1, RoomDiscovery.Find(p, up).Count);
        }

        [Test]
        public void ThreeRooms_FromATAndACross()
        {
            // a partition across, and one from it to the back: three rooms
            var p = BuildingPlanOps.New();
            BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
            BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(0, 3), new Vector2(10, 3) }, false, 0.12f);
            BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(5, 3), new Vector2(5, 6) }, false, 0.12f);
            var rooms = RoomDiscovery.Find(p, p.levels[0].id);
            Assert.AreEqual(3, rooms.Count);
            float total = 0f;
            foreach (var (sides, _) in rooms) total += Area(p, sides);
            Assert.AreEqual(9.8f * 5.8f - 9.8f * 0.12f - (3f - 0.1f - 0.06f) * 0.12f, total, 1e-2f, "the inside less the partitions");
        }
    }
}
