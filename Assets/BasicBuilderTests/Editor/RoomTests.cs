using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Rooms: their parts, sharing a wall where they meet, cutting where they overlap, giving way when moved, one roof.</summary>
    public class RoomTests
    {
        Building b;
        Transform level;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Room Test", Vector3.zero);
            level = b.GetLevels()[0].transform;
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
        }

        BuilderRoom Room(float x, float z, bool roof = false) => RoomLayout.Create(level, new Vector3(x, 0f, z), Quaternion.identity, 4f, 3f, 0.2f, roof);

        static List<T> Parts<T>(BuilderRoom r) where T : Component =>
            r.transform.Cast<Transform>().Select(c => c.GetComponent<T>()).Where(c => c != null && c.gameObject.activeSelf).ToList();

        static IEnumerable<Vector2> WallPoints(BuilderRoom r) => Parts<BuilderWall>(r).SelectMany(w => w.points.Select(p => p.position));

        [Test]
        public void ARoomsWall_ChangedByHand_IsPutBack_EvenWhenTheRoomIsUnchanged()
        {
            var a = Room(0f, 0f);
            RoomLayout.UpdateAll();
            RoomLayout.UpdateAll(); // settled: nothing changed since, so the room is not laid out again
            var w = Parts<BuilderWall>(a).Single();
            var was = w.points.Select(p => p.position).ToList();
            w.points[0] = new PlanPoint(new Vector2(-5f, -5f));
            UnityEditor.EditorUtility.SetDirty(w);
            RoomLayout.UpdateAll();
            CollectionAssert.AreEqual(was, w.points.Select(p => p.position).ToList(), "a change under the room lays it out again");
        }

        [Test]
        public void FarRooms_AreNotCompared_NearOnesStillMeet()
        {
            var a = Room(0f, 0f);
            var near = Room(4.2f, 0f);
            var far = Room(40f, 0f);
            RoomLayout.UpdateAll();
            Assert.AreEqual(1, Parts<BuilderWall>(far).Count, "a room on its own keeps its whole wall");
            Assert.IsTrue(Parts<BuilderWall>(far).Single().closed);
            Assert.IsFalse(Parts<BuilderWall>(near).All(w => w.closed), "the room beside the first one shares its wall");
        }

        [Test]
        public void Room_HasItsWallsFloorAndRoof_InsideItsSize()
        {
            var r = Room(0f, 0f, true);
            var w = Parts<BuilderWall>(r).Single();
            Assert.IsTrue(w.closed);
            CollectionAssert.AreEquivalent(new[] { new Vector2(-2.1f, -1.6f), new Vector2(2.1f, -1.6f), new Vector2(2.1f, 1.6f), new Vector2(-2.1f, 1.6f) }, w.points.Select(p => p.position));
            Assert.AreEqual(4.4f, Parts<BuilderFloor>(r).Single().points.Max(p => p.position.x) * 2f, 1e-4f);
            var roof = Parts<BuilderRoof>(r).Single();
            Assert.AreEqual(BuilderSystem.WallHeight(w), roof.transform.localPosition.y, 1e-4f);
            BuilderSystem.RefreshAll(true);
            Assert.AreEqual(4.4f, w.GetComponent<MeshRenderer>().bounds.size.x, 1e-3f, "the walls stay inside the outer size");
        }

        [Test]
        public void RoomsThatMeet_ShareOneWall()
        {
            var a = Room(0f, 0f);
            var r = Room(4.2f, 0f); // its left wall on a's right one
            var w = Parts<BuilderWall>(r).Single();
            Assert.IsFalse(w.closed);
            Assert.AreEqual(4, w.points.Count);
            Assert.IsTrue(w.points.All(p => p.position.x + r.transform.localPosition.x >= 2.1f - 1e-3f), "its own wall there is gone");
            var spans = Parts<BuilderWall>(a).Single().insideSpans;
            Assert.AreEqual(3.2f, spans.Sum(s => s.y - s.x), 1e-3f, "the shared wall's face into the new room takes the inside material");
            Assert.AreEqual(2.2f, Parts<BuilderFloor>(r).Single().points.Min(p => p.position.x) + 4.2f, 1e-3f, "its floor starts at the other's outer face");
            BuilderSystem.RefreshAll(true);
            Assert.IsEmpty(BuilderSystem.Warnings(w));
        }

        [Test]
        public void ARoomOverlapping_IsCutAtTheOthersWall()
        {
            Room(0f, 0f);
            var r = Room(3f, 0.5f);
            Assert.AreEqual(1, Parts<BuilderWall>(r).Count);
            foreach (var p in WallPoints(r).Select(p => p + new Vector2(3f, 0.5f)))
                Assert.IsFalse(p.x < 2.1f - 1e-3f && Mathf.Abs(p.y) < 1.6f - 1e-3f, $"{p} is inside the other room");
            Assert.AreEqual(6, Parts<BuilderFloor>(r).Single().points.Count, "an L of floor: what lies inside the other room is left out");
        }

        [Test]
        public void TheRoomMovedLast_GivesWay()
        {
            var a = Room(0f, 0f);
            var r = Room(4.2f, 0f);
            RoomLayout.UpdateAll();
            a.transform.position += new Vector3(0f, 0f, 0.5f);
            RoomLayout.UpdateAll();
            Assert.Greater(a.order, r.order);
            Assert.IsTrue(Parts<BuilderWall>(r).Single().closed);
            Assert.IsFalse(Parts<BuilderWall>(a).Single().closed);
        }

        [Test]
        public void AnOpeningOnACutAwayWall_IsKept_AndComesBack()
        {
            Room(0f, 0f);
            var r = Room(10f, 0f);
            var go = new GameObject("Window");
            go.transform.SetParent(Parts<BuilderWall>(r).Single().transform, false);
            go.transform.position = new Vector3(10f - 2.1f, 0.9f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            RoomLayout.UpdateAll();
            r.transform.position = new Vector3(4.2f, 0f, 0f);
            RoomLayout.UpdateAll();
            Assert.IsFalse(go.activeSelf);
            CollectionAssert.Contains(r.hidden, o);
            r.transform.position = new Vector3(10f, 0f, 0f);
            RoomLayout.UpdateAll();
            Assert.IsTrue(go.activeSelf);
            Assert.IsNotNull(go.transform.parent.GetComponent<BuilderWall>());
            CollectionAssert.IsEmpty(r.hidden);
        }

        [Test]
        public void ARoomNearlyLinedUp_StillSharesTheWall_WithoutStubs()
        {
            var a = Room(0f, 0f);
            var r = Room(4.3f, 0.05f); // 10 cm off the other's wall, 5 cm along it
            var walls = Parts<BuilderWall>(r);
            Assert.IsTrue(walls.All(w => !w.closed), "its side by the other's wall is gone");
            foreach (var w in walls)
            {
                float len = 0f;
                for (int i = 0; i + 1 < w.points.Count; i++) len += (w.points[i + 1].position - w.points[i].position).magnitude;
                Assert.Greater(len, r.thickness + 0.05f, "no stubs");
            }
        }

        [Test]
        public void AnOpeningThatNoLongerFits_IsHidden_NotPushedAlong()
        {
            Room(0f, 0f);
            var r = Room(10f, 0f);
            var go = new GameObject("Window");
            go.transform.SetParent(Parts<BuilderWall>(r).Single().transform, false);
            go.transform.position = new Vector3(10f - 1.2f, 0.9f, -1.6f);
            go.AddComponent<BuilderOpening>();
            BuilderSystem.Refresh(Parts<BuilderWall>(r).Single(), true);
            Vector3 local = r.transform.InverseTransformPoint(go.transform.position);
            RoomLayout.UpdateAll();
            r.transform.position = new Vector3(3.6f, 0f, 0f); // its front wall now starts 30 cm from the window
            RoomLayout.UpdateAll();
            BuilderSystem.RefreshAll();
            Assert.IsFalse(go.activeSelf, "kept hidden");
            r.transform.position = new Vector3(10f, 0f, 0f);
            RoomLayout.UpdateAll();
            BuilderSystem.RefreshAll();
            Assert.IsTrue(go.activeSelf);
            Assert.AreEqual(local.x, r.transform.InverseTransformPoint(go.transform.position).x, 1e-3f, "back where it was");
        }

        [Test]
        public void RoomsWithRoofsThatTouch_ShareOne()
        {
            var a = Room(0f, 0f, true);
            var r = Room(4.2f, 1f, true);
            Assert.AreEqual(0, Parts<BuilderRoof>(r).Count);
            Assert.AreEqual(8, Parts<BuilderRoof>(a).Single().points.Count, "one outline round both");
            r.transform.position = new Vector3(20f, 0f, 0f);
            RoomLayout.UpdateAll();
            Assert.AreEqual(1, Parts<BuilderRoof>(r).Count);
            Assert.AreEqual(4, Parts<BuilderRoof>(a).Single().points.Count);
        }

        [Test]
        public void ARoomOutFromUnderTheFloorAbove_GetsALeanTo()
        {
            var up = LevelOps.AddLevel(b, true).transform;
            var low = RoomLayout.Create(level, Vector3.zero, Quaternion.identity, 6f, 3f, 0.2f, false);
            var high = RoomLayout.Create(up, new Vector3(-1f, 0f, 0f), Quaternion.identity, 4f, 3f, 0.2f, true);
            RoomLayout.UpdateAll();
            var lean = low.GetComponentsInChildren<BuilderRoof>();
            Assert.AreEqual(1, lean.Length, "a roof over the part out from under the room above");
            var r = lean[0];
            Assert.AreEqual(RoofType.Shed, r.type);
            Assert.AreEqual(1.2f + r.overhang, r.points.Min(p => p.position.x), 1e-3f, "its high side stops at the wall above, less the overhang");
            Assert.AreEqual(3.2f, r.points.Max(p => p.position.x), 1e-3f);
            Assert.AreEqual(1.2f + r.overhang, r.points[2].position.x, 1e-3f, "it rises towards the room above");
            high.transform.localPosition = Vector3.zero;
            high.width = 6f;
            RoomLayout.UpdateAll();
            Assert.AreEqual(0, low.GetComponentsInChildren<BuilderRoof>().Length, "covered again: no lean-to");
        }

        [Test]
        public void TheSameRoomAbove_TakesTheRoofUp()
        {
            var r = Room(1f, 2f, true);
            var roof = Parts<BuilderRoof>(r).Single();
            roof.pitch = 42f;
            Parts<BuilderWall>(r).Single().thickness = 0.2f;
            var up = RoomLayout.AddAbove(r);
            Assert.AreEqual(2, b.GetLevels().Count, "a level was added");
            Assert.AreEqual(b.GetLevels()[1].transform, up.transform.parent);
            Assert.AreEqual(r.width, up.width); Assert.AreEqual(r.depth, up.depth); Assert.AreEqual(r.thickness, up.thickness);
            Assert.AreEqual(r.transform.position.x, up.transform.position.x, 1e-4f);
            Assert.AreEqual(r.transform.position.z, up.transform.position.z, 1e-4f);
            Assert.IsFalse(r.roof);
            Assert.IsTrue(up.roof);
            Assert.AreEqual(0, Parts<BuilderRoof>(r).Count);
            Assert.AreEqual(42f, Parts<BuilderRoof>(up).Single().pitch, "the roof's settings went up with it");
        }

        [Test]
        public void RoomsAtAnAngle_DoNotJoin()
        {
            var a = Room(0f, 0f);
            var r = RoomLayout.Create(level, new Vector3(3f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f), 4f, 3f, 0.2f, false);
            Assert.IsTrue(Parts<BuilderWall>(r).Single().closed);
            Assert.AreEqual(a, RoomLayout.Crossing(r));
        }

        [Test]
        public void ADraggedRoom_LandsOnTheWallNearIt()
        {
            Room(0f, 0f);
            var r = Room(10f, 0f);
            Vector3 at = BuilderRoomEditor.Snap(r, new Vector3(4.33f, 0f, 0.02f));
            Assert.AreEqual(4.2f, at.x, 1e-3f, "its left wall on the other's right one");
        }
    }
}
