using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A3.1b: rooms as groups of wall faces, sharing walls, with floors following them.</summary>
    public class PlanRoomTests
    {
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() => Undo.ClearAll();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
        }

        // the sample house: outer wall -5,-3 .. 5,3 (0.2 thick), partition at x 0.8 (0.12 thick); West room and East room share it
        BuildingData House()
        {
            var d = DirectEdit.CreateSample();
            made.Add(d.gameObject);
            d.transform.position = Vector3.zero;
            // each room gets a floor following it
            PlanEdits.Edit(d, "Room floors", p =>
            {
                foreach (var r in p.rooms) if (BuildingPlanOps.AddFloorIn(p, r.id).IsNone) return false;
                return true;
            });
            PlanMeshes.Build(d);
            Undo.ClearAll();
            return d;
        }

        static string Json(BuildingData d) => JsonUtility.ToJson(d.Plan);

        static Rect Box(List<PlanPoint> pts)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var q in pts) { x0 = Mathf.Min(x0, q.position.x); z0 = Mathf.Min(z0, q.position.y); x1 = Mathf.Max(x1, q.position.x); z1 = Mathf.Max(z1, q.position.y); }
            return Rect.MinMaxRect(x0, z0, x1, z1);
        }

        static Rect Room(BuildingData d, int i) => Box(PlanGeometry.RoomOutline(d.Plan, d.Plan.rooms[i]));

        static void Near(Rect want, Rect got, string what)
        {
            Assert.AreEqual(want.xMin, got.xMin, 1e-4f, what + " west"); Assert.AreEqual(want.xMax, got.xMax, 1e-4f, what + " east");
            Assert.AreEqual(want.yMin, got.yMin, 1e-4f, what + " south"); Assert.AreEqual(want.yMax, got.yMax, 1e-4f, what + " north");
        }

        [Test]
        public void ARoom_IsBoundedByTheWallsInnerFaces_EachRoomOnItsSideOfASharedWall()
        {
            var d = House();
            Assert.AreEqual(4, PlanGeometry.RoomOutline(d.Plan, d.Plan.rooms[0]).Count);
            Near(Rect.MinMaxRect(-4.9f, -2.9f, 0.74f, 2.9f), Room(d, 0), "West room");
            Near(Rect.MinMaxRect(0.86f, -2.9f, 4.9f, 2.9f), Room(d, 1), "East room");
            var floor = PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[1]);
            Assert.That(PlanOps.Area(floor), Is.GreaterThan(0f), "anticlockwise");
            Assert.AreEqual(5.64f * 5.8f, PlanOps.Area(floor), 1e-3f, "the West room's floor is the room");
        }

        [Test]
        public void MovingTheSharedWall_ChangesBothRoomsAndTheirFloors_InOneUndo()
        {
            var d = House();
            string before = Json(d);
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 1, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(0.8f, 1f, 2f) });
            // the partition runs north: its front (right) side is east
            Assert.IsTrue(drag.Move(new Vector2(1f, 0f), true));
            drag.Show();
            // the preview made only the parts the move reaches, the same as a full build of the moved plan
            var part = Shown.Of(d); // M9.5: the building's mesh and its moving child's
            var partVerts = part.vertices;
            Object.DestroyImmediate(part);
            Assert.IsTrue(drag.Commit());
            Near(Rect.MinMaxRect(-4.9f, -2.9f, 1.74f, 2.9f), Room(d, 0), "West room grew");
            Near(Rect.MinMaxRect(1.86f, -2.9f, 4.9f, 2.9f), Room(d, 1), "East room shrank");
            Assert.AreEqual(Box(PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[1])), Room(d, 0), "the West floor followed");
            Assert.AreEqual(Box(PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[2])), Room(d, 1), "the East floor followed");
            PlanMeshes.Build(d);
            var full = d.GetComponent<MeshFilter>().sharedMesh.vertices;
            Assert.AreEqual(full.Length, partVerts.Length, "partial update = full rebuild");
            var set = new HashSet<Vector3>();
            foreach (var v in full) set.Add(new Vector3(Mathf.Round(v.x * 1e4f), Mathf.Round(v.y * 1e4f), Mathf.Round(v.z * 1e4f)));
            foreach (var v in partVerts) Assert.IsTrue(set.Contains(new Vector3(Mathf.Round(v.x * 1e4f), Mathf.Round(v.y * 1e4f), Mathf.Round(v.z * 1e4f))), "vertex " + v);
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d), "one Undo step: wall, both rooms, both floors");
        }

        [Test]
        public void CornersAddedRemovedOrAWallTurnedRound_KeepTheRooms()
        {
            var d = House();
            var west = Room(d, 0);
            var east = Room(d, 1);
            var t = new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(-0.5f, 1f, -3f) }; // clear of the windows
            Assert.IsTrue(DirectEdit.InsertCorner(d, t));
            Near(west, Room(d, 0), "after a corner is added");
            Assert.IsTrue(DirectEdit.RemoveCorner(d, new PlanTarget { kind = DragKind.Corner, wall = 0, corner = 1 }));
            Assert.IsTrue(d.Usable, "the rooms moved to the merged edge");
            Near(west, Room(d, 0), "after it is removed");
            Near(east, Room(d, 1), "the other room too");
            Assert.IsTrue(PlanEdits.Edit(d, "Turn round", p => BuildingPlanOps.Reverse(p, p.walls[1].id)));
            Near(west, Room(d, 0), "the partition turned round: each room stays on its side");
            Near(east, Room(d, 1), "east");
        }

        [Test]
        public void DeletingASharedWall_IsRefused_UnlessItsRoomsAndFloorsLetGo()
        {
            var d = House();
            var partition = d.Plan.walls[1].id;
            var westFloor = PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[1]).ConvertAll(q => q.position);
            string before = Json(d);
            Assert.IsFalse(DirectEdit.DeleteWall(d, partition, false));
            Assert.AreEqual(before, Json(d));
            Assert.IsTrue(DirectEdit.DeleteWall(d, partition, true));
            Assert.AreEqual(0, d.Plan.rooms.Count, "both rooms were on it");
            Assert.AreEqual(OutlineSource.Independent, d.Plan.floors[1].source);
            CollectionAssert.AreEqual(westFloor, PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[1]).ConvertAll(q => q.position), "the floor keeps its shape");
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d));
        }

        [Test]
        public void TheRoomTool_MakesFreeWallsRoundTheSizeAsked()
        {
            var d = DirectEdit.CreateRoomBox();
            made.Add(d.gameObject);
            Assert.AreEqual(1, d.Plan.walls.Count);
            Assert.AreEqual(1, d.Plan.rooms.Count);
            Near(Rect.MinMaxRect(-2f, -1.5f, 2f, 1.5f), Room(d, 0), "4 x 3 inside");
            Assert.AreEqual(OutlineSource.FollowRoom, d.Plan.floors[0].source);
            // its walls are ordinary walls: drag one and the room and its floor follow
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(2.1f, 1f, 0f) });
            Assert.IsTrue(drag.Move(new Vector2(0.5f, 0f), true));
            Assert.IsTrue(drag.Commit());
            Near(Rect.MinMaxRect(-2f, -1.5f, 2.5f, 1.5f), Room(d, 0), "wider");
            Assert.AreEqual(Box(PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[0])), Room(d, 0));
        }
    }
}
