using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A3: picking on the real geometry and direct edits of walls, corners and openings.</summary>
    public class PlanEditTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp() => Undo.ClearAll();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
        }

        // the sample: closed 10 x 6 outer wall (corners -5,-3 / 5,-3 / 5,3 / -5,3), windows at 2.5 and 7.5 on the south edge,
        // a door on the east edge, a wide window on the north edge, a partition at x = 0.8 with a door
        BuildingData House()
        {
            var d = DirectEdit.CreateSample();
            made.Add(d.gameObject);
            d.transform.position = Vector3.zero;
            PlanMeshes.Build(d);
            return d;
        }

        static string Json(BuildingData d) => JsonUtility.ToJson(d.Plan);

        static bool Pick(Vector3 from, Vector3 to, out BuildingData d, out PlanTarget t) =>
            PlanPicking.Pick(new Ray(from, (to - from).normalized), null, out d, out t, out _);

        [Test]
        public void APress_FindsTheWallEdgeCornerOrOpening_OnTheRealGeometry()
        {
            var d = House();
            Assert.IsTrue(Pick(new Vector3(0, 1.5f, -10), new Vector3(0, 1.5f, 0), out var hit, out var t));
            Assert.AreSame(d, hit);
            Assert.AreEqual(DragKind.Edge, t.kind);
            Assert.AreEqual(0, t.wall); Assert.AreEqual(0, t.edge, "the south edge");

            Assert.IsTrue(Pick(new Vector3(4.9f, 1.5f, -10), new Vector3(4.9f, 1.5f, 0), out _, out t));
            Assert.AreEqual(DragKind.Corner, t.kind); Assert.AreEqual(1, t.corner, "near the south-east corner");

            // through the middle of a window: on to the partition behind it (or a wall further in), not the window's edge
            Assert.IsTrue(Pick(new Vector3(-2.5f, 1.6f, -10), new Vector3(-2.5f, 1.6f, 0), out _, out t));
            Assert.IsFalse(t.wall == 0 && t.edge == 0, "the hole lets the ray through");

            // on the window's reveal, near its side: sizing it
            Assert.IsTrue(Pick(new Vector3(-2.5f, 1.6f, -3.5f), new Vector3(-3.2f, 1.6f, -2.9f), out _, out t)); // slanting in onto its west reveal
            Assert.AreEqual(0, t.opening);
            Assert.AreEqual(DragKind.OpeningLeft, t.kind);
        }

        [Test]
        public void ARotatedScaledBuilding_AndOneSharingAMesh_ArePickedAsThemselves()
        {
            var a = House();
            var b = House();
            b.transform.SetPositionAndRotation(new Vector3(40, 2, 10), Quaternion.Euler(0, 37, 0));
            b.transform.localScale = new Vector3(2f, 1.5f, 0.5f);
            PlanMeshes.Build(b);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh, "one mesh");
            var top = b.transform.TransformPoint(new Vector3(5f, 5f, 0f));
            var foot = b.transform.TransformPoint(new Vector3(5f, 1f, 0f));
            Assert.IsTrue(Pick(top, foot, out var hit, out var t));
            Assert.AreSame(b, hit, "the building under the mouse, not the first with that mesh");
            Assert.AreEqual(DragKind.Edge, t.kind); Assert.AreEqual(1, t.edge, "the east edge, in its own space");
            Assert.IsTrue(b.TryFind(b.Plan.walls[t.wall].id, out var part) && part.kind == PartKind.Wall);
        }

        [Test]
        public void DraggingAWall_SnapsTo10cm_MovesOnlyThePreview_AndIsOneUndo()
        {
            var d = House();
            string before = Json(d);
            var shared = d.GetComponent<MeshFilter>().sharedMesh;
            Assert.IsTrue(Pick(new Vector3(10, 1.5f, 2), new Vector3(0, 1.5f, 2), out _, out var t));
            Assert.AreEqual(1, t.edge);
            var drag = new PlanDrag(d, t);
            Mesh own = null;
            for (int i = 1; i <= 12; i++)
            {
                if (drag.Move(new Vector2(i * 0.103f, 0f), true)) drag.Show();
                var now = d.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreNotSame(shared, now);
                if (own == null) own = now; else Assert.AreSame(own, now, "no new mesh while dragging");
            }
            Assert.AreEqual(1.2f, drag.Delta.x, 1e-5f);
            Assert.AreEqual(before, Json(d), "the plan waits for the release");
            Assert.AreEqual(6.2f, drag.preview.walls[0].corners[1].position.x, 1e-4f);

            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(6.2f, d.Plan.walls[0].corners[1].position.x, 1e-4f);
            Assert.AreEqual(6.2f, d.Plan.walls[0].corners[2].position.x, 1e-4f);
            string after = Json(d);
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d));
            Undo.PerformRedo();
            Assert.AreEqual(after, Json(d));
        }

        [Test]
        public void AClick_OrEsc_LeavesThePlanAndAddsNoUndo()
        {
            var d = House();
            Undo.ClearAll(); // the house's creation is not what is checked here
            string before = Json(d);
            Pick(new Vector3(10, 1.5f, 2), new Vector3(0, 1.5f, 2), out _, out var t);
            var click = new PlanDrag(d, t);
            Assert.IsFalse(click.Move(Vector2.zero, true));
            Assert.IsFalse(click.Commit());
            var esc = new PlanDrag(d, t);
            Assert.IsTrue(esc.Move(new Vector2(2f, 0f), true));
            esc.Show();
            esc.Cancel();
            Assert.AreEqual(before, Json(d));
            Undo.PerformUndo(); // nothing of ours to undo
            Assert.AreEqual(before, Json(d));
            PlanMeshes.Build(d);
            Assert.AreEqual(10.2f, d.GetComponent<MeshFilter>().sharedMesh.bounds.size.x, 1e-3f);
        }

        [Test]
        public void AWallStops_WhereAnOpeningWouldNoLongerFit_AndTheOpeningKeepsItsSize()
        {
            var d = House();
            // the west edge (corner 3 to 0) inward: the south edge shrinks from the west towards its window at 2.5 (1.2 wide)
            var t = new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 3, corner = -1, opening = -1, local = new Vector3(-5, 1, 0) };
            var drag = new PlanDrag(d, t);
            drag.Move(new Vector2(-4f, 0f), true); // the edge's front side faces out: minus is inward
            Assert.That(drag.misfits, Does.Contain(0), "the window in the way is named");
            var w = drag.preview.openings[0];
            Assert.AreEqual(1.2f, w.width, 1e-5f, "no opening is resized");
            float west = drag.preview.walls[0].corners[0].position.x;
            Assert.That(west, Is.LessThanOrEqualTo(-5f + 2.5f - 0.6f - 0.05f + 1e-3f), "stopped before the window");
            Assert.AreEqual(0f, Mathf.Repeat(west * 10f + 1e-3f, 1f), 2e-3f, "on the 10 cm grid");
            Vector2 at = BuildingPlanOps.OpeningPoint(drag.preview.walls[0], w);
            Assert.AreEqual(-2.5f, at.x, 1e-3f, "the window stays where it is");
            drag.Cancel();
        }

        [Test]
        public void OpeningsSlideAndSize_WithinTheirEdge()
        {
            var d = House();
            var t = new PlanTarget { kind = DragKind.Opening, wall = 0, edge = 0, corner = -1, opening = 0, local = new Vector3(-2.5f, 1.5f, -3f) };
            var slide = new PlanDrag(d, t);
            slide.Move(new Vector2(-5f, 0f), true);
            Assert.AreEqual(0.6f + 0.05f, slide.preview.openings[0].along, 0.1f, "stops at the corner, 5 cm clear");
            Assert.That(slide.preview.openings[0].along - 0.6f, Is.GreaterThanOrEqualTo(0.05f - 1e-4f));
            Assert.IsTrue(slide.Commit());
            Undo.PerformUndo();

            t.kind = DragKind.OpeningLeft;
            var size = new PlanDrag(d, t);
            size.Move(new Vector2(-0.3f, 0f), true);
            Assert.AreEqual(1.5f, size.preview.openings[0].width, 1e-4f);
            Assert.AreEqual(2.5f + 0.6f, size.preview.openings[0].along + size.preview.openings[0].width * 0.5f, 1e-4f, "the other side stays");
            size.Move(new Vector2(5f, 0f), true);
            Assert.AreEqual(PlanDrag.MinOpening, size.preview.openings[0].width, 0.1f + 1e-4f, "never below its smallest width");
            Assert.That(size.preview.openings[0].width, Is.GreaterThanOrEqualTo(PlanDrag.MinOpening - 1e-4f));
            size.Cancel();

            t.kind = DragKind.OpeningTop;
            var tall = new PlanDrag(d, t);
            tall.Move(new Vector2(5f, 0f), true);
            Assert.That(tall.preview.openings[0].bottom + tall.preview.openings[0].height, Is.LessThanOrEqualTo(PlanPicking.WallHeight(d.Plan, d.Plan.walls[0]) - 0.02f + 1e-4f));
            tall.Cancel();
        }

        [Test]
        public void ACorner_IsAddedAndRemovedByDoubleClick_UnlessAnOpeningWouldNotFit()
        {
            var d = House();
            int corners = d.Plan.walls[0].corners.Count;
            var t = new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, local = new Vector3(0.03f, 1f, -3f) };
            Assert.IsTrue(DirectEdit.InsertCorner(d, t));
            Assert.AreEqual(corners + 1, d.Plan.walls[0].corners.Count);
            Assert.AreEqual(0f, d.Plan.walls[0].corners[1].position.x, 1e-4f, "on the 10 cm grid");
            Assert.IsTrue(DirectEdit.RemoveCorner(d, new PlanTarget { kind = DragKind.Corner, wall = 0, corner = 1 }));
            Assert.AreEqual(corners, d.Plan.walls[0].corners.Count);

            // an L wall whose window sits near the end of its second edge: joining the two edges would push it off the end
            var l = House();
            PartId wall = default;
            PlanEdits.Edit(l, "L", p =>
            {
                wall = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(20, 0), new Vector2(24, 0), new Vector2(24, 4) }, false);
                return !BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[1].edge, 3.3f, 1.2f, 1.4f, 0.9f).IsNone;
            });
            string before = Json(l);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("refused"));
            Assert.IsFalse(DirectEdit.RemoveCorner(l, new PlanTarget { kind = DragKind.Corner, wall = l.Plan.walls.Count - 1, corner = 1 }));
            Assert.AreEqual(before, Json(l));
        }

        [TestCase("Corner", TestName = "DraggingACorner_PartialMeshEqualsAFullRebuild")]
        [TestCase("Edge", TestName = "DraggingAJoinedPartition_PartialMeshEqualsAFullRebuild")]
        public void PartialUpdate_IsTheSameAsAFullRebuild(string gesture)
        {
            var kind = (DragKind)System.Enum.Parse(typeof(DragKind), gesture); // DragKind is internal
            var d = House();
            var twin = House();
            var t = kind == DragKind.Corner
                ? new PlanTarget { kind = DragKind.Corner, wall = 0, edge = 0, corner = 1, opening = -1 }
                : new PlanTarget { kind = DragKind.Edge, wall = 1, edge = 0, corner = -1, opening = -1 };
            var drag = new PlanDrag(d, t);
            int meshed = PlanMeshes.WallsMeshed;
            Assert.IsTrue(drag.Move(kind == DragKind.Corner ? new Vector2(0.7f, -0.4f) : new Vector2(1.3f, 0f), true));
            drag.Show();
            Assert.LessOrEqual(PlanMeshes.WallsMeshed - meshed, 2, "the moved wall and what joins it");
            var partial = d.GetComponent<MeshFilter>().sharedMesh;

            var full = House();
            full.SetPlan(JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(drag.preview)));
            PlanMeshes.Build(full);
            var whole = full.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(whole.vertexCount, partial.vertexCount);
            Assert.AreEqual(whole.triangles.Length, partial.triangles.Length);
            var pv = new List<Vector3>(partial.vertices);
            foreach (var v in whole.vertices) Assert.IsTrue(pv.Exists(x => (x - v).sqrMagnitude < 1e-8f), "vertex " + v.ToString("F4"));
            Assert.AreNotSame(twin.GetComponent<MeshFilter>().sharedMesh, partial, "the other house keeps the shared mesh");
            drag.Cancel();
        }
    }
}
