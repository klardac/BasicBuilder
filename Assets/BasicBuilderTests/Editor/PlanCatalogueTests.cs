using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.5: the furniture catalogue (its layout, search, favourites, pictures) and what a click on a model does.</summary>
    public class PlanCatalogueTests
    {
        string favorites, recent;

        [SetUp]
        public void Open()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            favorites = EditorPrefs.GetString("BasicBuilder.Furniture.Favorites", "");
            recent = EditorPrefs.GetString("BasicBuilder.Furniture.Recent", "");
            EditorPrefs.SetString("BasicBuilder.Furniture.Favorites", "");
            EditorPrefs.SetString("BasicBuilder.Furniture.Recent", "");
        }

        [TearDown]
        public void Close()
        {
            EditorPrefs.SetString("BasicBuilder.Furniture.Favorites", favorites);
            EditorPrefs.SetString("BasicBuilder.Furniture.Recent", recent);
            DirectEdit.ClearSelection();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void TheGrid_FitsColumns_ToTheWidth()
        {
            var (one, s1) = FurnitureCatalog.Layout(120f);
            Assert.AreEqual(1, one);
            Assert.GreaterOrEqual(s1, FurnitureCatalog.MinTile);
            var (cols, size) = FurnitureCatalog.Layout(600f);
            Assert.GreaterOrEqual(cols, 3);
            Assert.That(size, Is.InRange(FurnitureCatalog.MinTile, FurnitureCatalog.MaxTile));
            Assert.LessOrEqual(cols * size + (cols - 1) * FurnitureCatalog.Gap, 600.5f, "within the width");
        }

        [Test]
        public void Search_Category_Favorites_AndRecent_Choose()
        {
            Assert.AreEqual(27, FurnitureCatalog.Shown(FurnitureCatalog.Shelf.All, -1, "").Count);
            CollectionAssert.Contains(FurnitureCatalog.Shown(FurnitureCatalog.Shelf.All, -1, "office"), FurnitureType.OfficeChair);
            CollectionAssert.Contains(FurnitureCatalog.Shown(FurnitureCatalog.Shelf.All, -1, "bathroom"), FurnitureType.Toilet, "by its category's name too");
            foreach (var t in FurnitureCatalog.Shown(FurnitureCatalog.Shelf.All, 2, "")) Assert.AreEqual(2, FurnitureMesher.Category(t), "the kitchen's only");
            CollectionAssert.IsEmpty(FurnitureCatalog.Shown(FurnitureCatalog.Shelf.Favorites, -1, ""));
            FurnitureCatalog.SetFavorite(FurnitureType.Sofa, true);
            CollectionAssert.AreEqual(new[] { FurnitureType.Sofa }, FurnitureCatalog.Shown(FurnitureCatalog.Shelf.Favorites, -1, ""));
            FurnitureCatalog.Used(FurnitureType.DoubleBed);
            FurnitureCatalog.Used(FurnitureType.Desk);
            Assert.AreEqual(FurnitureType.Desk, FurnitureCatalog.Recent()[0], "newest first");
        }

        [Test]
        public void APicture_IsMade_AndKept()
        {
            var a = FurnitureCatalog.Picture(FurnitureType.Armchair, 0);
            Assert.IsNotNull(a);
            Assert.Greater(a.width, 32);
            Assert.AreSame(a, FurnitureCatalog.Picture(FurnitureType.Armchair, 0));
            // not one flat colour: the model is in it
            var px = a.GetPixels();
            float lo = 1f, hi = 0f;
            foreach (var c in px) { lo = Mathf.Min(lo, c.grayscale); hi = Mathf.Max(hi, c.grayscale); }
            Assert.Greater(hi - lo, 0.1f);
        }

        [Test]
        public void AClick_AddsToTheRoom_OrReplacesTheSelectedPiece()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            DirectEdit.ClearSelection();
            Assert.AreEqual("Placing", FurnitureCatalog.Click(FurnitureType.Chair, 0, out var why), "nothing selected: placed by hand");
            Assert.IsNotNull(why);
            Assert.AreEqual((FurnitureType.Chair, 0), FurnitureCatalog.Placing);
            FurnitureCatalog.Placing = null;
            var room = d.Plan.rooms[0].id;
            DirectEdit.SelectId(d, room);
            Assert.AreEqual("Added", FurnitureCatalog.Click(FurnitureType.Chair, 1, out _));
            var f = d.Plan.furniture[d.Plan.furniture.Count - 1];
            Assert.AreEqual(FurnitureType.Chair, f.model.type);
            Assert.AreEqual(1, f.model.style, "in the style chosen");
            var id = f.id;
            Assert.IsTrue(DirectEdit.SelectedPart(out _, out var sel) && sel == id, "the new piece selected");
            // M10.9: a plain click with a piece selected adds one to its room; Shift+click replaces it
            int had = d.Plan.furniture.Count;
            Undo.IncrementCurrentGroup();
            Assert.AreEqual("Added", FurnitureCatalog.Click(FurnitureType.Nightstand, 0, out _));
            Assert.AreEqual(had + 1, d.Plan.furniture.Count);
            Assert.AreEqual(FurnitureType.Chair, BuildingPlanOps.Furniture(d.Plan, id).model.type, "the selected piece kept");
            Undo.PerformUndo();
            DirectEdit.SelectId(d, id);
            Undo.IncrementCurrentGroup();
            Assert.AreEqual("Replaced", FurnitureCatalog.Click(FurnitureType.Armchair, 2, out _, replace: true));
            var g = BuildingPlanOps.Furniture(d.Plan, id);
            Assert.AreEqual(FurnitureType.Armchair, g.model.type);
            Assert.AreEqual(f.position, g.position, "its place kept");
            Undo.PerformUndo();
            Assert.AreEqual(FurnitureType.Chair, BuildingPlanOps.Furniture(d.Plan, id).model.type, "one Undo step");
        }

        [Test]
        public void AFullRoom_AddsNothing_AndThePieceIsPlacedByHand()
        {
            // M10.5b (Astra): no free place never puts the piece at the room's middle (into the others)
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(5f, 4f, 1), "House");
            PlanMeshes.Build(d);
            float Area(PlanRoom r) { var b = new Bounds(); bool any = false; foreach (var q in PlanGeometry.RoomOutline(d.Plan, r)) { var v = new Vector3(q.position.x, 0f, q.position.y); if (!any) { b = new Bounds(v, Vector3.zero); any = true; } else b.Encapsulate(v); } return b.size.x * b.size.z; }
            var room = d.Plan.rooms.OrderByDescending(Area).First().id; // the largest (the hall takes no bed)
            PartId last = PartId.None;
            int added = 0;
            for (int i = 0; i < 40; i++)
            {
                Undo.IncrementCurrentGroup();
                last = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.DoubleBed);
                if (last.IsNone) break;
                added++;
            }
            Assert.IsTrue(last.IsNone, "the room fills up");
            Assert.Greater(added, 0);
            Assert.AreEqual(added, d.Plan.furniture.Count, "nothing added by the call that found no place");
            Assert.IsNotNull(PlanFurnitureRules.NoPlace);
            StringAssert.Contains("Click a floor", PlanFurnitureRules.NoPlace);
            DirectEdit.SelectId(d, room);
            Assert.AreEqual("Placing", FurnitureCatalog.Click(FurnitureType.DoubleBed, 0, out var why));
            Assert.AreEqual(PlanFurnitureRules.NoPlace, why, "the reason shown");
            Assert.AreEqual(added, d.Plan.furniture.Count);
            FurnitureCatalog.Placing = null;
        }
    }
}
