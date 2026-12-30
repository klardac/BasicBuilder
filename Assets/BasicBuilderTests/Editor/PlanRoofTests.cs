using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A3.1c: flat, shed, gable and hip roofs, of their own or following a wall or a room.</summary>
    public class PlanRoofTests
    {
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
        }

        T Keep<T>(T o) where T : Object { made.Add(o is Component c ? c.gameObject : o); return o; }

        static readonly Vector2[] Box = { new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4) };

        // a 6 x 4 closed wall with a floor under it and a roof on it, all following the wall
        BuildingData House(RoofType type = RoofType.Gable)
        {
            var d = Keep(new GameObject("Roofed").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            PartId wall = default;
            Assert.IsTrue(PlanEdits.Edit(d, "House", p =>
            {
                wall = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
                return !BuildingPlanOps.AddFloorUnder(p, wall).IsNone && !BuildingPlanOps.AddRoofOn(p, wall, type).IsNone;
            }));
            PlanMeshes.Build(d);
            Undo.ClearAll();
            return d;
        }

        static string Json(BuildingData d) => JsonUtility.ToJson(d.Plan);

        static List<Vector2> Outline(BuildingData d, int roof = 0) => PlanGeometry.RoofOutline(d.Plan, d.Plan.roofs[roof]).ConvertAll(q => q.position);

        static Mesh MeshOf(BuildingData d) { PlanMeshes.Build(d); return d.GetComponent<MeshFilter>().sharedMesh; }

        static HashSet<Vector3> Rounded(Vector3[] vs)
        {
            var set = new HashSet<Vector3>();
            foreach (var v in vs) set.Add(new Vector3(Mathf.Round(v.x * 1e4f), Mathf.Round(v.y * 1e4f), Mathf.Round(v.z * 1e4f)));
            return set;
        }

        [Test]
        public void TheRoofsAddButtons_PutEachPartOnItsLargestSlope_OneUndoStepEach_Selected()
        {
            var d = House();
            var roof = d.Plan.roofs[0].id;
            foreach (var (kind, solar) in new[] { (RoofPartKind.Window, SolarKind.Panels), (RoofPartKind.Solar, SolarKind.Panels), (RoofPartKind.Solar, SolarKind.WaterHeater), (RoofPartKind.Chimney, SolarKind.Panels) })
            {
                Undo.IncrementCurrentGroup();
                int before = d.Plan.roofs[0].parts.Count;
                var id = DirectEdit.AddRoofPartOnSlope(d, roof, kind, solar);
                Assert.IsFalse(id.IsNone, kind.ToString());
                var rp = d.Plan.roofs[0].parts.Find(x => x.id == id);
                Assert.AreEqual(kind, rp.kind);
                if (kind == RoofPartKind.Solar) Assert.AreEqual(solar, rp.solar);
                // on a slope of the 6 x 4 gable: inside the outline, off the ridge (y = 2)
                Assert.IsTrue(rp.at.x > 0f && rp.at.x < 6f && rp.at.y > 0f && rp.at.y < 4f, $"{kind} at {rp.at}");
                Assert.Greater(Mathf.Abs(rp.at.y - 2f), 0.5f, "on a slope, not the ridge");
                Assert.IsTrue(DirectEdit.SelectedPart(out var sd, out var selected) && sd == d && selected == id, "selected");
                Undo.IncrementCurrentGroup();
                Undo.PerformUndo();
                Assert.AreEqual(before, d.Plan.roofs[0].parts.Count, "one Undo step");
                Undo.PerformRedo();
            }
            DirectEdit.ClearSelection();
        }

        [Test]
        public void ARoofOfItsOwn_FollowsTheWallUnderIt_AndASkewedOneIsMadeARectangle()
        {
            var d = House();
            var roof = d.Plan.roofs[0].id;
            var outline = Outline(d);
            Assert.IsTrue(DirectEdit.UnlinkRoof(d, roof));
            Assert.AreEqual(OutlineSource.Independent, d.Plan.roofs[0].source);
            Assert.IsNull(DirectEdit.FollowWallUnder(d, roof));
            Assert.AreEqual((OutlineSource.FollowWall, d.Plan.walls[0].id), (d.Plan.roofs[0].source, d.Plan.roofs[0].follow));
            var back = Outline(d);
            Assert.AreEqual(outline.Count, back.Count);
            for (int i = 0; i < back.Count; i++) Assert.Less(Vector2.Distance(outline[i], back[i]), 1e-4f, "its wall's outline again");
            Assert.IsNotNull(DirectEdit.FollowWallUnder(d, roof), "already follows it");

            // a skewed outline of its own: no gable on it, until made a rectangle
            PartId own = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Skewed", p => !(own = BuildingPlanOps.AddRoof(p, p.levels[0].id, new[] { new Vector2(10, 0), new Vector2(16, 0), new Vector2(17, 4), new Vector2(10, 4) }, RoofType.Gable)).IsNone));
            var r = BuildingPlanOps.Roof(d.Plan, own);
            Assert.IsFalse(RoofMesher.CanSlope(PlanOps.ToNodes(PlanGeometry.RoofOutline(d.Plan, r), true), RoofType.Gable));
            Assert.IsTrue(DirectEdit.RectangleRoof(d, own));
            r = BuildingPlanOps.Roof(d.Plan, own);
            Assert.AreEqual(4, r.corners.Count);
            Assert.IsTrue(RoofMesher.CanSlope(PlanOps.ToNodes(PlanGeometry.RoofOutline(d.Plan, r), true), RoofType.Gable));
            Assert.AreEqual(new Vector2(17, 4), r.corners[2].position, "its bounding rectangle");
            Assert.IsNotNull(DirectEdit.FollowWallUnder(d, own), "no wall under it");
        }

        [TestCase(RoofType.Flat)]
        [TestCase(RoofType.Shed)]
        [TestCase(RoofType.Gable)]
        [TestCase(RoofType.Hip)]
        public void ARoofOnAWall_IsTheSameAs243(RoofType type)
        {
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            var w = PartOps.CreateWall(System.Array.ConvertAll(Box, q => new PlanPoint(q.x, q.y)), true, level.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var r = RoofOps.OnWall(w);
            r.type = type;
            BuilderSystem.Refresh(r, true);

            var d = Keep(new GameObject("Plan").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            Assert.IsTrue(PlanEdits.Edit(d, "House", p => !BuildingPlanOps.AddRoofOn(p, BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true), type).IsNone));
            PlanMeshes.Build(d);
            PlanMeshTests.SameGeometry(new[]
            {
                (w.GetComponent<MeshFilter>().sharedMesh, w.transform.localToWorldMatrix, w.GetComponent<MeshRenderer>().sharedMaterials),
                (r.GetComponent<MeshFilter>().sharedMesh, r.transform.localToWorldMatrix, r.GetComponent<MeshRenderer>().sharedMaterials),
            }, d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials);
        }

        // A3.1d: the roof's details, as 2.43.1 builds them
        [TestCase(RoofType.Gable, true, true, true, false, 0f)]
        [TestCase(RoofType.Hip, true, true, true, true, 0f)]
        [TestCase(RoofType.Shed, true, false, false, true, 0f)]
        [TestCase(RoofType.Flat, false, false, false, false, 0.6f)]
        public void ARoofsDetails_AreTheSameAs243(RoofType type, bool gutters, bool downpipes, bool ridgeTiles, bool ceiling, float parapet)
        {
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            var w = PartOps.CreateWall(System.Array.ConvertAll(Box, q => new PlanPoint(q.x, q.y)), true, level.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var r = RoofOps.OnWall(w);
            r.type = type; r.gutters = gutters; r.downpipes = downpipes; r.ridgeTiles = ridgeTiles; r.ceiling = ceiling; r.parapet = parapet;
            BuilderSystem.Refresh(r, true);

            var d = Keep(new GameObject("Plan").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            Assert.IsTrue(PlanEdits.Edit(d, "House", p =>
            {
                var id = BuildingPlanOps.AddRoofOn(p, BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true), type);
                var x = BuildingPlanOps.Roof(p, id);
                x.gutters = gutters; x.downpipes = downpipes; x.ridgeTiles = ridgeTiles; x.ceiling = ceiling; x.parapet = parapet;
                return true;
            }));
            PlanMeshes.Build(d);
            PlanMeshTests.SameGeometry(new[]
            {
                (w.GetComponent<MeshFilter>().sharedMesh, w.transform.localToWorldMatrix, w.GetComponent<MeshRenderer>().sharedMaterials),
                (r.GetComponent<MeshFilter>().sharedMesh, r.transform.localToWorldMatrix, r.GetComponent<MeshRenderer>().sharedMaterials),
            }, d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials);
        }

        [Test]
        public void RoofDetails_FollowTheWall_InOneUndo_AndSurviveSaving()
        {
            var d = House();
            Assert.IsTrue(PlanEdits.Edit(d, "Details", p => { var r = p.roofs[0]; r.gutters = true; r.downpipes = true; r.ridgeTiles = true; return true; }));
            PlanMeshes.Build(d);
            Undo.ClearAll();
            string before = Json(d);
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(6, 1, 2) });
            Assert.IsTrue(drag.Move(new Vector2(1f, 0f), true));
            drag.Show();
            var both = Shown.Of(d); // M9.5: the building's mesh and its moving child's
            var shown = Rounded(both.vertices);
            Object.DestroyImmediate(both);
            Assert.IsTrue(drag.Commit());
            CollectionAssert.AreEquivalent(Rounded(MeshOf(d).vertices), shown, "the gutters and ridge moved with the drag as a full build makes them");
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d));

            var back = Keep(new GameObject("Back").AddComponent<BuildingData>());
            back.SetPlan(JsonUtility.FromJson<BuildingPlan>(before));
            Assert.IsTrue(back.Usable);
            Assert.AreEqual(before, Json(back), "every roof detail and id kept");
        }

        [Test]
        public void WallFloorAndRoof_MoveTogether_InOneUndo_AndTheDragEqualsAFullBuild()
        {
            var d = House();
            string before = Json(d);
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(6, 1, 2) });
            Assert.IsTrue(drag.Move(new Vector2(1f, 0f), true));
            drag.Show();
            var both = Shown.Of(d); // M9.5: the building's mesh and its moving child's
            var shown = Rounded(both.vertices);
            int shownCount = both.vertexCount;
            Object.DestroyImmediate(both);
            Assert.IsTrue(drag.Commit());
            float maxX = float.MinValue; foreach (var q in Outline(d)) maxX = Mathf.Max(maxX, q.x);
            Assert.AreEqual(7.1f, maxX, 1e-4f, "the roof reaches the moved wall's outer face");
            float floorX = float.MinValue; foreach (var q in PlanGeometry.FloorOutline(d.Plan, d.Plan.floors[0])) floorX = Mathf.Max(floorX, q.position.x);
            Assert.AreEqual(7.1f, floorX, 1e-4f, "and so does the floor");
            var full = MeshOf(d);
            Assert.AreEqual(full.vertexCount, shownCount, "the drag's partial update = a full rebuild");
            CollectionAssert.AreEquivalent(Rounded(full.vertices), shown);
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d), "one Undo step: wall, floor and roof");
        }

        [Test]
        public void ACornerDragThatWouldBreakAGableRoof_StopsAtTheLastValidState()
        {
            var d = House();
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Corner, wall = 0, corner = 2, edge = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(6, 1, 4) });
            drag.Move(new Vector2(0.5f, 0.3f), true); // the corner off square: a gable cannot be built on it
            Assert.IsTrue(drag.Stopped);
            Assert.IsTrue(PlanGeometry.RoofFits(drag.preview, 0));
            drag.Cancel();

            // a flat roof takes any outline
            Assert.IsTrue(DirectEdit.SetRoofType(d, d.Plan.roofs[0].id, RoofType.Flat));
            drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Corner, wall = 0, corner = 2, edge = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(6, 1, 4) });
            Assert.IsTrue(drag.Move(new Vector2(0.5f, 0.3f), true));
            Assert.IsFalse(drag.Stopped);
            Assert.IsTrue(drag.Commit());
            Assert.IsFalse(DirectEdit.SetRoofType(d, d.Plan.roofs[0].id, RoofType.Hip), "not square any more: refused");
            Assert.AreEqual(RoofType.Flat, d.Plan.roofs[0].type);
        }

        [Test]
        public void Unlinking_KeepsTheRoof_AndItStaysWhenTheWallMoves()
        {
            var d = House(RoofType.Hip);
            var m0 = MeshOf(d);
            var v0 = m0.vertices;
            var outline = Outline(d);
            Assert.IsTrue(DirectEdit.UnlinkRoof(d, d.Plan.roofs[0].id));
            Assert.AreEqual(OutlineSource.Independent, d.Plan.roofs[0].source);
            var v1 = MeshOf(d).vertices;
            Assert.AreEqual(v0.Length, v1.Length);
            for (int i = 0; i < v0.Length; i++) Assert.That((v0[i] - v1[i]).sqrMagnitude, Is.LessThan(1e-10f), "nothing visible changes");
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(6, 1, 2) });
            drag.Move(new Vector2(1f, 0f), true);
            Assert.IsTrue(drag.Commit());
            CollectionAssert.AreEqual(outline, Outline(d), "an unlinked roof does not follow the wall");
        }

        [Test]
        public void DeletingAWallUnderARoof_IsRefused_UnlessTheRoofAndFloorAreUnlinked()
        {
            var d = House();
            var wall = d.Plan.walls[0].id;
            var outline = Outline(d);
            string before = Json(d);
            Assert.IsFalse(DirectEdit.DeleteWall(d, wall, false));
            Assert.AreEqual(before, Json(d));
            Assert.IsTrue(DirectEdit.DeleteWall(d, wall, true));
            Assert.AreEqual(OutlineSource.Independent, d.Plan.roofs[0].source);
            CollectionAssert.AreEqual(outline, Outline(d), "the roof keeps its shape");
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d));
        }

        [Test]
        public void ARoofOverARoom_CoversItsWallsAndFollowsThem()
        {
            var d = DirectEdit.CreateRoomBox(); // 4 x 3 inside, walls 0.2
            Keep(d);
            PartId roof = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Roof", p => !(roof = BuildingPlanOps.AddRoofOver(p, p.rooms[0].id, RoofType.Hip)).IsNone));
            var o = Outline(d);
            Assert.AreEqual(-2.2f, Mathf.Min(o[0].x, o[2].x), 1e-4f); Assert.AreEqual(2.2f, Mathf.Max(o[0].x, o[2].x), 1e-4f);
            Assert.AreEqual(-1.7f, Mathf.Min(o[0].y, o[2].y), 1e-4f); Assert.AreEqual(1.7f, Mathf.Max(o[0].y, o[2].y), 1e-4f);
            Assert.AreEqual(PlanGeometry.Spec(d.Plan, 0).top, PlanGeometry.RoofBase(d.Plan, d.Plan.roofs[0]), 1e-5f, "on the walls' top");
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 1, corner = -1, opening = -1, floor = -1, floorHole = -1, local = new Vector3(2.1f, 1f, 0f) });
            Assert.IsTrue(drag.Move(new Vector2(0.5f, 0f), true));
            Assert.IsTrue(drag.Commit());
            float maxX = float.MinValue; foreach (var q in Outline(d)) maxX = Mathf.Max(maxX, q.x);
            Assert.AreEqual(2.7f, maxX, 1e-4f);
        }

        [Test]
        public void Picking_TheRoofFromAbove_SelectsItAndDoesNotDragIt()
        {
            var d = House();
            d.transform.position = Vector3.zero;
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(3f, 20f, 1f), Vector3.down), null, out var hit, out var t, out _));
            Assert.AreSame(d, hit);
            Assert.AreEqual(DragKind.Roof, t.kind);
            Assert.AreEqual(0, t.roof);
            var drag = new PlanDrag(d, t);
            Assert.IsFalse(drag.Move(new Vector2(1f, 0f), true));
            drag.Cancel();
            DirectEdit.Select(d, t);
            Assert.IsTrue(DirectEdit.Selected(out var sd, out var st));
            Assert.AreSame(d, sd);
            Assert.AreEqual(DragKind.Roof, st.kind);
            DirectEdit.ClearSelection();
        }

        // ------------------------------------------------------------------ A3.1e: independent roofs and holes edited directly

        BuildingData IndependentRoof(RoofType type)
        {
            var d = Keep(new GameObject("Own roof").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            Assert.IsTrue(PlanEdits.Edit(d, "Roof", p => !BuildingPlanOps.AddRoof(p, p.levels[0].id, Box, type).IsNone));
            PlanMeshes.Build(d);
            Undo.ClearAll();
            return d;
        }

        static float MaxX(IEnumerable<Vector2> pts) { float m = float.MinValue; foreach (var q in pts) m = Mathf.Max(m, q.x); return m; }

        [Test]
        public void AnIndependentRoofsEdge_IsPickedAtItsEaves_AndDragsIn10cmSteps_AsOneUndo()
        {
            var d = IndependentRoof(RoofType.Hip);
            string before = Json(d);
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(6.2f, 20f, 2f), Vector3.down), null, out var hit, out var t, out _));
            Assert.AreSame(d, hit);
            Assert.AreEqual(DragKind.RoofEdge, t.kind);
            Assert.AreEqual(1, t.edge, "the east edge");
            var drag = new PlanDrag(d, t);
            Assert.IsTrue(drag.Move(new Vector2(0.73f, 0f), true));
            drag.Show();
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(6.7f, MaxX(Outline(d)), 1e-4f);
            Assert.IsTrue(PlanGeometry.RoofFits(d.Plan, 0), "still a hip roof");
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d), "one Undo step");
        }

        [Test]
        public void AnIndependentRoofsCorner_StopsBeforeBreakingASlope_AndMovesFreelyOnAFlatRoof()
        {
            var d = IndependentRoof(RoofType.Hip);
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(6.1f, 20f, 4.1f), Vector3.down), null, out _, out var t, out _));
            Assert.AreEqual(DragKind.RoofCorner, t.kind);
            Assert.AreEqual(2, t.corner);
            var drag = new PlanDrag(d, t);
            drag.Move(new Vector2(0.5f, 0.3f), true);
            Assert.IsTrue(drag.Stopped);
            Assert.IsTrue(PlanGeometry.RoofFits(drag.preview, 0));
            drag.Cancel();

            Assert.IsTrue(DirectEdit.SetRoofType(d, d.Plan.roofs[0].id, RoofType.Flat));
            drag = new PlanDrag(d, t);
            Assert.IsTrue(drag.Move(new Vector2(0.5f, 0.3f), true));
            Assert.IsFalse(drag.Stopped);
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(new Vector2(6.5f, 4.3f), d.Plan.roofs[0].corners[2].position);
        }

        [Test]
        public void ALinkedRoof_IsNotEditedOnItsOwn_ItsEdgesBelongToItsWall()
        {
            var d = House(RoofType.Hip);
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(6.25f, 20f, 2f), Vector3.down), null, out _, out var t, out _));
            Assert.AreEqual(DragKind.Roof, t.kind, "a roof that follows its wall is only selected");
            Assert.IsFalse(new PlanDrag(d, t).Move(new Vector2(1f, 0f), true));
            PlanMeshes.EndPreview(d);
            Assert.AreEqual(OutlineSource.FollowWall, d.Plan.roofs[0].source, "never unlinked without the user");
        }

        [Test]
        public void AHolesRim_ResizesIt_DownToItsSmallestSize_KeepingItsId_AsOneUndo()
        {
            var d = DirectEdit.CreateSample(); // a floor under the outer wall with a hole (2.4, 0.4) .. (3.6, 2.4)
            Keep(d);
            d.transform.position = Vector3.zero;
            PlanMeshes.Build(d);
            Undo.ClearAll();
            string before = Json(d);
            var hole = d.Plan.floors[0].holes[0].id;
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(3.65f, 5f, 1.4f), Vector3.down), null, out _, out var t, out _));
            Assert.AreEqual(DragKind.HoleEdge, t.kind, "its rim");
            var drag = new PlanDrag(d, t);
            Assert.IsTrue(drag.Move(new Vector2(0.5f * Mathf.Sign(drag.axis.x), 0f), true));
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(4.1f, MaxX(d.Plan.floors[0].holes[0].corners.ConvertAll(c => c.position)), 1e-4f, "wider");
            Assert.AreEqual(hole, d.Plan.floors[0].holes[0].id);
            Undo.PerformUndo();
            Assert.AreEqual(before, Json(d), "one Undo step");
            PlanMeshes.Build(d);

            drag = new PlanDrag(d, t);
            drag.Move(new Vector2(-3f * Mathf.Sign(drag.axis.x), 0f), true); // past its other side
            Assert.IsTrue(drag.Stopped);
            float x = MaxX(drag.preview.floors[0].holes[0].corners.ConvertAll(c => c.position));
            Assert.That(x, Is.InRange(2.4f + PlanDrag.MinHole - 1e-3f, 2.4f + PlanDrag.MinHole + 0.1f + 1e-3f), "no smaller than its smallest size");
            drag.Cancel();
        }

        [Test]
        public void HidingRoofs_LetsThePartsUnderThemBePicked_AndLeavesThePlanAlone()
        {
            var d = House();
            string before = Json(d);
            var ray = new Ray(new Vector3(3f, 20f, 1f), Vector3.down);
            Assert.IsTrue(PlanPicking.Pick(ray, null, out _, out var t, out _));
            Assert.AreEqual(DragKind.Roof, t.kind);
            bool was = PlanMeshes.HideRoofs;
            try
            {
                PlanMeshes.HideRoofs = true;
                PlanMeshes.Build(d);
                Assert.IsTrue(PlanPicking.Pick(ray, null, out _, out t, out _));
                Assert.AreEqual(DragKind.Floor, t.kind, "the floor under the roof");
                Assert.AreEqual(before, Json(d));
            }
            finally
            {
                PlanMeshes.HideRoofs = was;
                PlanMeshes.Build(d);
            }
            Assert.IsTrue(PlanPicking.Pick(ray, null, out _, out t, out _));
            Assert.AreEqual(DragKind.Roof, t.kind, "back");
        }

        [Test]
        public void SameRoofedHouses_ShareOneMesh()
        {
            var a = House();
            var b = House();
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
        }
    }
}
