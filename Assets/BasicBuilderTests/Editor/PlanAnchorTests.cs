using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A4.1: objects anchored to a wall face, an opening or a floor go with it, in the edit's Undo step.</summary>
    public class PlanAnchorTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
        }

        // the sample: closed 10 x 6 outer wall (corners -5,-3 / 5,-3 / 5,3 / -5,3), 0.2 thick on its line, windows at 2.5 and
        // 7.5 along the south edge, a partition at x = 0.8 with a door
        BuildingData House()
        {
            var d = DirectEdit.CreateSample();
            made.Add(d.gameObject);
            d.transform.position = Vector3.zero;
            PlanMeshes.Build(d);
            Undo.ClearAll();
            return d;
        }

        GameObject Thing(string name, Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = at;
            made.Add(go);
            return go;
        }

        static PartId South(BuildingData d) => d.Plan.walls[0].corners[0].edge;

        static PlanDrag SouthDrag(BuildingData d) =>
            new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, corner = -1, opening = -1, local = new Vector3(0f, 1f, -3f) });

        [Test]
        public void APictureOnAWall_GoesWithItsFace_WhenTheWallMoves_AndUndoPutsBothBack()
        {
            var d = House();
            var picture = Thing("Picture", new Vector3(0.2f, 1.6f, -3.15f)); // 5 cm out of the south face (at z -3.1)
            picture.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var a = Anchors.Attach(picture, d, South(d), false);
            Assert.IsNotNull(a);
            Assert.AreEqual(0.05f, a.local.z, 1e-4f, "5 cm out of the face");
            Assert.AreEqual(5.2f, a.local.x, 1e-4f, "5.2 m from the south-west corner");
            Assert.AreEqual(d.transform.Find("Anchors"), picture.transform.parent, "kept under the building's Anchors");
            Undo.ClearAll();

            var drag = SouthDrag(d);
            drag.Move(new Vector2(-0.5f, 0f), true); // inward
            drag.Show();
            Assert.AreEqual(-2.65f, picture.transform.position.z, 1e-4f, "it goes with the preview");
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(-2.65f, picture.transform.position.z, 1e-4f);
            Assert.AreEqual(0.2f, picture.transform.position.x, 1e-4f, "along the wall it stays");
            Assert.AreEqual(1.6f, picture.transform.position.y, 1e-4f);
            Assert.AreEqual(180f, picture.transform.eulerAngles.y, 1e-3f, "its turn kept");

            Undo.PerformUndo();
            Assert.AreEqual(-3f, d.Plan.walls[0].corners[0].position.y, 1e-5f, "one Undo: the wall");
            Assert.AreEqual(-3.15f, picture.transform.position.z, 1e-4f, "and the picture");
            Undo.PerformRedo();
            Assert.AreEqual(-2.65f, picture.transform.position.z, 1e-4f);
        }

        [Test]
        public void ADraggedWall_PutsItsAnchorsBack_WhenTheDragIsCancelled()
        {
            var d = House();
            var socket = Thing("Socket", new Vector3(-1f, 0.3f, -2.9f)); // on the inside (back) face
            Assert.IsNotNull(Anchors.Attach(socket, d, South(d), true));
            var drag = SouthDrag(d);
            drag.Move(new Vector2(-0.5f, 0f), true);
            drag.Show();
            Assert.AreEqual(-2.4f, socket.transform.position.z, 1e-4f);
            drag.Cancel();
            Assert.AreEqual(-2.9f, socket.transform.position.z, 1e-4f, "back where it was");
        }

        [Test]
        public void AWindowModel_FollowsItsOpening_AndStaysPut_WhenTheOpeningIsDeleted()
        {
            var d = House();
            var o = d.Plan.openings[0]; // the south window at 2.5 (x -2.5), 0.9 up
            var model = Thing("Window model", new Vector3(-2.5f, 0.9f, -3.1f));
            Assert.IsTrue(Anchors.Nearest(d, model.transform.position, out var part, out bool back));
            Assert.AreEqual(o.id, part, "in front of the window: the window");
            Assert.IsFalse(back);
            var a = Anchors.Attach(model, d, part, back);
            Assert.AreEqual(Vector3.zero, a.local, "at the middle of its bottom");
            Undo.ClearAll();

            Assert.IsTrue(PlanEdits.Edit(d, "Slide", p => { var x = p.openings[0]; x.along = 3.5f; p.openings[0] = x; return true; }));
            Assert.AreEqual(-1.5f, model.transform.position.x, 1e-4f, "it slides with the window");

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanEdits.Edit(d, "Delete", p => BuildingPlanOps.RemoveOpening(p, o.id)));
            Assert.IsTrue(a.Lost, "it says its part is gone");
            Assert.AreEqual(-1.5f, model.transform.position.x, 1e-4f, "and stays where it was, on no other part");
            Undo.PerformUndo();
            Assert.IsFalse(a.Lost, "the window back: found again");
        }

        [Test]
        public void AnObjectMovedByHand_StaysWhereItWasPut_WhenTheWallIsEditedNext()
        {
            var d = House();
            var lamp = Thing("Lamp", new Vector3(0f, 2f, -3.1f));
            Anchors.Attach(lamp, d, South(d), false);
            lamp.transform.position = new Vector3(1.5f, 2.2f, -3.1f); // moved along the face by hand
            Assert.IsTrue(PlanEdits.Edit(d, "Thicker", p => { p.walls[0].thickness = 0.4f; return true; }));
            Assert.AreEqual(1.5f, lamp.transform.position.x, 1e-4f, "where it was put");
            Assert.AreEqual(2.2f, lamp.transform.position.y, 1e-4f);
            Assert.AreEqual(-3.2f, lamp.transform.position.z, 1e-4f, "on the thicker wall's face");
        }

        [Test]
        public void ATableOnAFloor_GoesUpWithItsLevel_AndACopiedHouseKeepsItsOwnAnchors()
        {
            var d = House();
            float top = PlanGeometry.Floor(d.Plan, 0).top;
            var table = Thing("Table", new Vector3(2f, top + 0.4f, 1f));
            Assert.IsTrue(Anchors.Nearest(d, table.transform.position, out var part, out _));
            Assert.AreEqual(d.Plan.floors[0].id, part, "away from the walls: the floor");
            Anchors.Attach(table, d, part, false);
            Assert.IsTrue(PlanEdits.Edit(d, "Up", p => { var l = p.levels[0]; l.elevation = 1f; p.levels[0] = l; return true; }));
            Assert.AreEqual(top + 1.4f, table.transform.position.y, 1e-4f);
            Assert.AreEqual(2f, table.transform.position.x, 1e-4f);

            var copy = Object.Instantiate(d.gameObject);
            made.Add(copy);
            var copied = copy.GetComponentInChildren<BuildingAnchor>();
            Assert.AreSame(copy.GetComponent<BuildingData>(), copied.target.building, "the copy's table is on the copy");
        }
    }
}
