using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M6.3: part presets (saved, applied, updated, duplicated), 2.43 part presets on 3.0 parts, building presets.</summary>
    public class PlanPresetTests
    {
        const string Folder = "Assets/__BBPresetTest";
        readonly List<Object> made = new List<Object>();
        string was;

        [SetUp]
        public void SetUp()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            was = PlanPresets.Folder;
            PlanPresets.Folder = Folder;
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            PlanPresets.Folder = was;
            AssetDatabase.DeleteAsset(Folder);
        }

        BuildingData Room(float x, float w = 8f)
        {
            var go = new GameObject("Preset Test");
            go.transform.position = new Vector3(x, 0f, 0f);
            var d = go.AddComponent<BuildingData>();
            made.Add(go);
            Selection.activeGameObject = go;
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            PlanDraw.Room(DrawTarget.Current(), go.transform.TransformPoint(Vector3.zero), go.transform.TransformPoint(new Vector3(w, 0f, 4f)), 0.2f, null, null, false);
            PlanMeshes.Build(d);
            Undo.IncrementCurrentGroup();
            return d;
        }

        static string Shape(PlanWall w) => string.Join(";", w.corners.Select(c => c.position.ToString("F4"))) + w.id;

        [Test]
        public void AWallPreset_GivesAnotherWallItsSettings_NotItsPlaceOrShape_InOneUndoStep()
        {
            var a = Room(0f);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GetAssetPath(BuilderSystem.DefaultMaterial(null)));
            Assert.IsTrue(PlanFields.Commit(a, "Set", q => { q.walls[0].thickness = 0.35f; q.walls[0].frontMaterial = mat; q.walls[0].baseOffset = 0.1f; }));
            var preset = PlanPresets.Save(a.Plan, PartKind.Wall, 0, "Thick");
            Assert.IsNotNull(preset);
            Assert.AreEqual(0, preset.wall.corners.Count, "no shape kept");
            Assert.IsTrue(preset.wall.id.IsNone, "no id kept");

            var b = Room(50f, 10f);
            string shape = Shape(b.Plan.walls[0]);
            Assert.IsTrue(PlanPresets.Fits(preset, b.Plan, PartKind.Wall, 0));
            Assert.IsTrue(PlanPresets.Apply(b, preset, PartKind.Wall, 0));
            Assert.AreEqual(0.35f, b.Plan.walls[0].thickness, 1e-5f);
            Assert.AreEqual(0.1f, b.Plan.walls[0].baseOffset, 1e-5f);
            Assert.AreSame(mat, b.Plan.walls[0].frontMaterial);
            Assert.AreEqual(shape, Shape(b.Plan.walls[0]), "its corners and id as they were");
            Undo.PerformUndo();
            Assert.AreEqual(0.2f, b.Plan.walls[0].thickness, 1e-5f, "one Undo step");

            // updated from another wall, duplicated
            Assert.IsTrue(PlanFields.Commit(b, "Thin", q => q.walls[0].thickness = 0.12f));
            PlanPresets.Update(preset, b.Plan, PartKind.Wall, 0);
            Assert.AreEqual(0.12f, preset.wall.thickness, 1e-5f);
            var copy = PlanPresets.Duplicate(preset);
            Assert.IsNotNull(copy);
            Assert.AreNotEqual(AssetDatabase.GetAssetPath(preset), AssetDatabase.GetAssetPath(copy));
            Assert.AreEqual(0.12f, copy.wall.thickness, 1e-5f);
            Assert.AreEqual(2, PlanPresets.All(PartKind.Wall).Count(x => AssetDatabase.GetAssetPath(x).StartsWith(Folder)));
        }

        [Test]
        public void AnOpeningPreset_FitsOnlyItsKind_AndKeepsWhereTheOpeningIs()
        {
            var d = Room(100f);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 1f };
            var door = PlanOpeningPlace.Place(h, OpeningKind.Door, 2f, 0.9f, 2.1f, 0f, o => o);
            var win = PlanOpeningPlace.Place(h, OpeningKind.Window, 5.5f, 1.2f, 1.2f, 0.9f, o => o);
            int di = d.Plan.openings.FindIndex(o => o.id == door), wi = d.Plan.openings.FindIndex(o => o.id == win);
            Assert.IsTrue(PlanFields.Commit(d, "Arch", q => { var o = q.openings[di]; o.shape = OpeningShape.Arch; o.trim = true; q.openings[di] = o; }));
            var preset = PlanPresets.Save(d.Plan, PartKind.Opening, di, "Arched Door");
            Assert.IsFalse(PlanPresets.Fits(preset, d.Plan, PartKind.Opening, wi), "a door's for doors only");
            var other = PlanOpeningPlace.Place(new PlanHover { valid = true, data = d, wall = 0, edge = 2, along = 3f, up = 1f }, OpeningKind.Door, 3f, 0.9f, 2.1f, 0f, o => o);
            int oi = d.Plan.openings.FindIndex(o => o.id == other);
            var before = d.Plan.openings[oi];
            Assert.IsTrue(PlanPresets.Apply(d, preset, PartKind.Opening, oi));
            var after = d.Plan.openings[oi];
            Assert.AreEqual(OpeningShape.Arch, after.shape);
            Assert.IsTrue(after.trim);
            Assert.AreEqual(before.id, after.id);
            Assert.AreEqual(before.edge, after.edge);
            Assert.AreEqual(before.along, after.along, 1e-5f, "where it is kept");
        }

        [Test]
        public void A243WallPreset_GivesA30WallItsSettingsOfTheSameName()
        {
            var go = new GameObject("2.43 Wall");
            made.Add(go);
            var legacy = go.AddComponent<BuilderWall>();
            var so = new SerializedObject(legacy);
            so.FindProperty("thickness").floatValue = 0.4f;
            so.FindProperty("alignment").enumValueIndex = (int)WallAlignment.Front;
            so.ApplyModifiedPropertiesWithoutUndo();
            var preset = new Preset(legacy);
            made.Add(preset);
            Assert.AreEqual(PartKind.Wall, PlanPresets.KindOf(preset));
            var d = Room(150f);
            string shape = Shape(d.Plan.walls[0]);
            Assert.IsTrue(PlanPresets.Apply(d, preset, PartKind.Wall, 0));
            Assert.AreEqual(0.4f, d.Plan.walls[0].thickness, 1e-5f);
            Assert.AreEqual(WallAlignment.Front, d.Plan.walls[0].alignment);
            Assert.AreEqual(shape, Shape(d.Plan.walls[0]), "its corners (2.43's points) not taken");
            Assert.IsFalse(PlanPresets.Apply(d, preset, PartKind.Floor, 0), "a wall's preset is not a floor's");
        }

        [Test]
        public void ABuildingPreset_PlacedTwice_MakesTwoBuildingsOfTheirOwn()
        {
            var a = Room(200f);
            Assert.IsTrue(PlanFields.Commit(a, "Thick", q => q.walls[0].thickness = 0.3f));
            var preset = PlanPresets.SaveBuilding(a, "Little House");
            Assert.IsNotNull(preset);
            Assert.IsTrue(preset.plan.building.IsNone, "not the building it came from");
            var b = PlanPresets.Place(preset, new Vector3(300f, 0f, 0f));
            var c = PlanPresets.Place(preset, new Vector3(320f, 0f, 0f));
            made.Add(b.gameObject);
            made.Add(c.gameObject);
            Assert.AreNotEqual(a.Id, b.Id);
            Assert.AreNotEqual(b.Id, c.Id);
            Assert.IsFalse(b.Id.IsNone);
            Assert.AreEqual(0.3f, b.Plan.walls[0].thickness, 1e-5f);
            Assert.AreEqual(a.Plan.walls.Count, c.Plan.walls.Count);
            Assert.IsTrue(BuildingPlanOps.Validate(b.Plan));
            Assert.IsNotNull(b.GetComponent<MeshFilter>().sharedMesh, "built");
            // changing one changes neither the other nor the preset
            Assert.IsTrue(PlanFields.Commit(b, "Thin", q => q.walls[0].thickness = 0.1f));
            Assert.AreEqual(0.3f, c.Plan.walls[0].thickness, 1e-5f);
            Assert.AreEqual(0.3f, preset.plan.walls[0].thickness, 1e-5f);
            Undo.PerformUndo();
            Undo.PerformUndo();
            Assert.IsTrue(c == null, "placing is one Undo step");
        }
    }
}
