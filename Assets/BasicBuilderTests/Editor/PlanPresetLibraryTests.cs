using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>G20 (M9.5): the Library's 3.0 part presets, applied to the selected part or dropped on a part.</summary>
    public class PlanPresetLibraryTests
    {
        string was;

        [SetUp] public void SetUp() { Undo.ClearAll(); was = PlanPresets.Folder; PlanPresets.Folder = "Assets/__BBPresetLibrary"; }

        [TearDown]
        public void TearDown()
        {
            if (AssetDatabase.IsValidFolder(PlanPresets.Folder)) AssetDatabase.DeleteAsset(PlanPresets.Folder);
            PlanPresets.Folder = was;
            DirectEdit.ClearSelection();
            Undo.ClearAll();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // no house left for the next tests' picking
        }

        [Test]
        public void APresetDroppedOnAPart_IsAppliedWhenItFits_AndListed()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            Assert.IsTrue(PlanEdits.Edit(d, "Thick", p => { p.walls[0].thickness = 0.37f; return true; }));
            var wall = PlanPresets.Save(d.Plan, PartKind.Wall, 0, "Thick Wall");
            Assert.IsNotNull(wall);
            CollectionAssert.Contains(PlanPresets.All(), wall, "listed with every kind");

            int other = d.Plan.walls.FindIndex(w => w.thickness != 0.37f);
            Assert.GreaterOrEqual(other, 0);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanPresetDrop.Drop(new PaintHit { data = d, kind = PartKind.Wall, index = other }, wall));
            Assert.AreEqual(0.37f, d.Plan.walls[other].thickness, 1e-5f, "dropped on a wall: its settings");
            Undo.PerformUndo();
            Assert.AreNotEqual(0.37f, d.Plan.walls[other].thickness, "one Undo step");

            int opening = d.Plan.openings.FindIndex(o => o.kind != OpeningKind.Door);
            int door = d.Plan.openings.FindIndex(o => o.kind == OpeningKind.Door);
            Assume.That(opening >= 0 && door >= 0, "the house has a door and a window");
            var doorPreset = PlanPresets.Save(d.Plan, PartKind.Opening, door, "Front Door");
            Assert.IsFalse(PlanPresetDrop.Drop(new PaintHit { data = d, kind = PartKind.Opening, index = opening }, doorPreset), "a door's preset not on a window");
            Assert.IsFalse(PlanPresetDrop.Drop(new PaintHit { data = d, kind = PartKind.Floor, index = 0 }, wall), "a wall's not on a floor");
        }
    }
}
