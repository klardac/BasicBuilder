using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.1 and M10.2: the Basic Builder window and the context toolbar over the selected part.</summary>
    public class PlanWindowTests
    {
        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close()
        {
            DirectEdit.ClearSelection();
            Selection.activeObject = null;
            foreach (var w in Resources.FindObjectsOfTypeAll<BasicBuilderWindow>()) w.Close();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void TheWindow_OpensOnItsLastTool_AndSnapCanBeTurnedOff()
        {
            bool snap = BasicBuilderWindow.Snap;
            try
            {
                BasicBuilderWindow.Open();
                var w = EditorWindow.GetWindow<BasicBuilderWindow>();
                Assert.AreEqual("Basic Builder", w.titleContent.text);
                w.tool = BasicBuilderWindow.Tool.Furniture;
                BasicBuilderWindow.Snap = false;
                Assert.IsFalse(BasicBuilderWindow.Snap);
            }
            finally { BasicBuilderWindow.Snap = snap; }
        }

        [Test]
        public void TheContextToolbar_HasItsKindsItems_OverThePart()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var p = d.Plan;
            var w = p.walls[0];
            var edge = w.corners[0].edge;
            Assert.IsTrue(d.TryFind(edge, out var face));
            var items = ContextToolbar.Items(d, edge, face);
            Assert.AreEqual(6, items.Count, "Thickness, Height, Material, +Door, +Window, ⋯");
            Assert.IsTrue(ContextToolbar.Anchor(d, face, out var at));
            var mid = (w.corners[0].position + w.corners[1].position) * 0.5f;
            Assert.Less(Vector2.Distance(new Vector2(at.x, at.z), mid), 1e-3f, "over the face's middle");
            Assert.Greater(at.y, 2f, "at its top");

            var window = p.openings.FindIndex(o => o.kind == OpeningKind.Window);
            var door = p.openings.FindIndex(o => o.kind == OpeningKind.Door);
            Assert.IsTrue(window >= 0 && door >= 0);
            Assert.IsTrue(d.TryFind(p.openings[window].id, out var wp));
            Assert.AreEqual(7, ContextToolbar.Items(d, p.openings[window].id, wp).Count, "Width, Height, Sill, Arch, Flip, Model, ⋯");
            Assert.IsTrue(d.TryFind(p.openings[door].id, out var dp));
            // M10.9: Opens for a door with a leaf; Preview and Start Open only for one that opens in Play
            var dr = p.openings[door];
            int expect = 7 + (PlanGeometry.CanOpen(dr.model) && dr.fill == OpeningFill.Generated ? 1 : 0) + (PlanGeometry.Interactive(dr) ? 2 : 0);
            Assert.AreEqual(expect, ContextToolbar.Items(d, p.openings[door].id, dp).Count, "Width, Height, (Opens, (Preview, Start Open)), Hinge, Direction, Flip, Model, ⋯");
            float full = 0f, small = 0f;
            foreach (var it in ContextToolbar.Items(d, p.openings[door].id, dp)) full += it.width;
            foreach (var it in ContextToolbar.Items(d, p.openings[door].id, dp, true)) small += it.width;
            Assert.Less(small, full, "compact: narrower");
            var pts = new System.Collections.Generic.List<Vector3>();
            Assert.IsTrue(ContextToolbar.Points(d, dp, pts));
            Assert.AreEqual(4, pts.Count, "the door's four corners");
            Assert.IsTrue(ContextToolbar.Anchor(d, wp, out _));

            var chair = PlanFurnitureRules.AddToRoom(d, d.Plan.rooms[0].id, FurnitureType.Chair);
            Assert.IsTrue(d.TryFind(chair, out var cp));
            Assert.AreEqual(5, ContextToolbar.Items(d, chair, cp).Count, "Turn, Duplicate, Mirror, Style, ⋯");
            Assert.IsTrue(ContextToolbar.Anchor(d, cp, out var over));
            Assert.Greater(over.y, PlanFurnitureDraw.Pose(d.Plan, BuildingPlanOps.Furniture(d.Plan, chair)).GetColumn(3).y, "above it");

            if (d.Plan.roofs.Count > 0)
            {
                Assert.IsTrue(d.TryFind(d.Plan.roofs[0].id, out var rp));
                Assert.AreEqual(5, ContextToolbar.Items(d, d.Plan.roofs[0].id, rp).Count, "Type, Pitch, Overhang, Material, ⋯");
                Assert.IsTrue(ContextToolbar.Anchor(d, rp, out _));
            }
            Assert.IsFalse(DirectEdit.Busy, "nothing dragged");
        }

        [Test]
        public void TheToolbar_GoesAboveThePart_ElseBelowOrBeside_OffTheHandle()
        {
            var view = new Rect(0f, 0f, 800f, 600f);
            var size = new Vector2(300f, 26f);
            var above = ContextToolbar.Place(new Rect(300f, 200f, 200f, 100f), size, view, Rect.zero);
            Assert.AreEqual(200f - 8f - 26f, above.y, 1e-3f, "above, in the free room there");
            var below = ContextToolbar.Place(new Rect(300f, 10f, 200f, 100f), size, view, Rect.zero);
            Assert.AreEqual(118f, below.y, 1e-3f, "no room above: below");
            var tall = ContextToolbar.Place(new Rect(100f, 10f, 200f, 580f), size, view, Rect.zero);
            Assert.AreEqual(308f, tall.x, 1e-3f, "no room above or below: beside");
            var handle = new Rect(330f, 150f, 160f, 60f);
            var off = ContextToolbar.Place(new Rect(300f, 220f, 200f, 100f), size, view, handle);
            Assert.IsFalse(off.Overlaps(handle), "off the handle");
            Assert.IsFalse(off.Overlaps(new Rect(300f, 220f, 200f, 100f)), "off the part");
        }

        [Test]
        public void DragsSnap_ToTheGridSetting()
        {
            var s = BuilderSettings.instance;
            float was = s.gridSize;
            try
            {
                s.gridSize = 0.5f;
                Assert.AreEqual(0.5f, PlanDrag.Grid, 1e-6f);
                Assert.AreEqual(1.5f, PlanDrag.Snap(1.37f), 1e-5f);
                s.gridSize = 0.1f;
                Assert.AreEqual(1.4f, PlanDrag.Snap(1.37f), 1e-5f);
            }
            finally { s.gridSize = was; }
        }
    }
}
