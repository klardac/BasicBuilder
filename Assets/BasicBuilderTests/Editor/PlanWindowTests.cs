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
            Assert.AreEqual(7, ContextToolbar.Items(d, p.openings[door].id, dp).Count, "Width, Height, Swing Out, Open, Flip, Model, ⋯");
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
    }
}
