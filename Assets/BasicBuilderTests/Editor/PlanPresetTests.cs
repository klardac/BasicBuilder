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
    
        [Test]
        public void MaterialsThatAreNotAssets_AreSavedAsAssets_SkippedOrTheSaveCancelled_NeverLostUnsaid()
        {
            var d = Room(400f);
            var loose = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Loose" };
            made.Add(loose);
            Assert.IsTrue(PlanFields.Commit(d, "Loose", q => q.walls[0].frontMaterial = loose));
            CollectionAssert.AreEqual(new[] { loose }, PlanPresets.Unsaved(d.Plan, PartKind.Wall, 0));
            Assert.IsNull(PlanPresets.Save(d.Plan, PartKind.Wall, 0, "Cancelled", UnsavedMaterials.Cancel), "cancelled: nothing saved");
            Assert.AreEqual(0, PlanPresets.All(PartKind.Wall).Count(x => AssetDatabase.GetAssetPath(x).StartsWith(Folder)));
            var skipped = PlanPresets.Save(d.Plan, PartKind.Wall, 0, "Skipped", UnsavedMaterials.Skip);
            Assert.IsNull(skipped.wall.frontMaterial, "skipped: left out");
            var saved = new List<Material>();
            var kept = PlanPresets.Save(d.Plan, PartKind.Wall, 0, "Kept", UnsavedMaterials.SaveAsAssets, saved);
            Assert.AreEqual(1, saved.Count);
            Assert.IsTrue(EditorUtility.IsPersistent(loose), "made an asset");
            StringAssert.StartsWith(Folder + "/Materials/", AssetDatabase.GetAssetPath(loose));
            Assert.AreSame(loose, kept.wall.frontMaterial);
            made.Remove(loose);
            // an opening's (a struct, its model nested) and a whole building's too
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 1f };
            var glass = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Loose Glass" };
            made.Add(glass);
            var win = PlanOpeningPlace.Place(h, OpeningKind.Window, 2f, 1.2f, 1.2f, 0.9f, o => { o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Window); o.model.glassMaterial = glass; return o; });
            int wi = d.Plan.openings.FindIndex(o => o.id == win);
            CollectionAssert.AreEqual(new[] { glass }, PlanPresets.Unsaved(d.Plan, PartKind.Opening, wi));
            var op = PlanPresets.Save(d.Plan, PartKind.Opening, wi, "Window", UnsavedMaterials.Skip);
            Assert.IsNull(op.opening.model.glassMaterial);
            Assert.AreSame(glass, d.Plan.openings[wi].model.glassMaterial, "the building's own kept");
            var b = PlanPresets.SaveBuilding(d, "House", UnsavedMaterials.Skip);
            Assert.IsNull(b.plan.openings.Single(o => o.id == win).model.glassMaterial);
            Assert.AreEqual(AssetDatabase.GetAssetPath(loose), AssetDatabase.GetAssetPath(b.plan.walls[0].frontMaterial), "an asset kept");
        }

        [Test]
        public void A243Preset_SaysWhichOfItsSettingsA30PartHasNot()
        {
            var go = new GameObject("2.43 Wall");
            made.Add(go);
            var legacy = go.AddComponent<BuilderWall>();
            var preset = new Preset(legacy);
            made.Add(preset);
            var d = Room(500f);
            Assert.IsTrue(PlanPresets.Apply(d, preset, PartKind.Wall, 0, out var left));
            Assert.IsFalse(left.Contains("Points"), "its shape is no setting");
            Assert.IsFalse(left.Contains("Thickness"));
            TestContext.WriteLine("left out: " + string.Join(", ", left));
        }

        [Test]
        public void MouldingRugCutterAndArrayPresets_CarryTheirSettings_NotWhatTheyHangOn()
        {
            var a = Room(100f);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GetAssetPath(BuilderSystem.DefaultMaterial(null)));
            var wall = a.Plan.walls[0].id;
            var m1 = PlanInspector.AddMoulding(a, wall, MouldingPreset.Skirting);
            var m2 = PlanInspector.AddMoulding(a, wall, MouldingPreset.Cornice);
            Assert.IsTrue(PlanFields.Commit(a, "Set", q => { var m = q.walls[0].mouldings[0]; m.heightOffset = 0.3f; m.material = mat; m.edges.Add(q.walls[0].corners[0].edge); }));
            var mp = PlanPresets.Save(a.Plan, PartKind.Moulding, PlanPresets.IndexOf(a.Plan, PartKind.Moulding, m1), "Skirt");
            Assert.AreEqual(0, mp.moulding.edges.Count, "not the sides it ran on");
            int i2 = PlanPresets.IndexOf(a.Plan, PartKind.Moulding, m2);
            Assert.AreEqual(1, i2);
            Assert.IsTrue(PlanPresets.Apply(a, mp, PartKind.Moulding, i2));
            var got = BuildingPlanOps.Moulding(a.Plan, m2, out _);
            Assert.AreEqual(0.3f, got.heightOffset, 1e-5f);
            Assert.AreSame(mat, got.material);
            Assert.AreEqual(m2, got.id, "its id kept");
            Assert.AreEqual(0, got.edges.Count, "its sides as they were (all)");

            // a rug's size, not its place
            var fl = a.Plan.floors[0].id;
            var r1 = PlanInspector.AddRug(a, fl, new Vector2(2f, 2f));
            var r2 = PlanInspector.AddRug(a, fl, new Vector2(5f, 2f));
            Assert.IsTrue(PlanFields.Commit(a, "Rug", q => { q.floors[0].rugs[0].width = 3f; q.floors[0].rugs[0].border = 0.3f; }));
            var rp = PlanPresets.Save(a.Plan, PartKind.Rug, PlanPresets.IndexOf(a.Plan, PartKind.Rug, r1), "Big");
            Assert.IsTrue(PlanPresets.Apply(a, rp, PartKind.Rug, PlanPresets.IndexOf(a.Plan, PartKind.Rug, r2)));
            var rug = BuildingPlanOps.Rug(a.Plan, r2, out _);
            Assert.AreEqual((3f, 0.3f), (rug.width, rug.border));
            Assert.AreEqual(5f, rug.at.x, 1e-4f, "where it was");

            // a cutter's shape and size, not its parts or place
            PlanInspector.AddCutter(a, wall);
            PlanInspector.AddCutter(a, wall);
            Assert.IsTrue(PlanFields.Commit(a, "Cut", q => { q.cutters[0].shape = PlanCutterShape.Cylinder; q.cutters[0].size = new Vector3(0.6f, 0.6f, 1f); q.cutters[1].position = new Vector3(3f, 1f, 0f); }));
            var cp = PlanPresets.Save(a.Plan, PartKind.Cutter, 0, "Round");
            Assert.AreEqual(0, cp.cutter.targets.Count);
            Assert.IsTrue(PlanPresets.Apply(a, cp, PartKind.Cutter, 1));
            Assert.AreEqual(PlanCutterShape.Cylinder, a.Plan.cutters[1].shape);
            Assert.AreEqual(3f, a.Plan.cutters[1].position.x, 1e-4f);
            Assert.Contains(wall, a.Plan.cutters[1].targets);

            // an array's layout, on arrays of its type
            Assert.IsTrue(PlanFields.Commit(a, "Cols", q => { for (int k = 0; k < 3; k++) BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(1f + k, 1f), new PlanColumn()); }));
            var cid = a.Plan.columns[1].id;
            PlanInspector.MakeArray(a, a.Plan.columns[0].id, ArrayType.Linear);
            var a2 = PlanInspector.MakeArray(a, cid, ArrayType.Linear);
            var a3 = PlanInspector.MakeArray(a, a.Plan.columns[2].id, ArrayType.Mirror);
            Assert.IsTrue(PlanFields.Commit(a, "Count", q => { q.arrays[0].countX = 5; q.arrays[0].step = new Vector3(0f, 0f, 1.5f); }));
            var ap = PlanPresets.Save(a.Plan, PartKind.Array, 0, "Row");
            Assert.IsTrue(PlanPresets.Fits(ap, a.Plan, PartKind.Array, PlanPresets.IndexOf(a.Plan, PartKind.Array, a2)));
            Assert.IsFalse(PlanPresets.Fits(ap, a.Plan, PartKind.Array, PlanPresets.IndexOf(a.Plan, PartKind.Array, a3)), "not on a mirror");
            Assert.IsTrue(PlanPresets.Apply(a, ap, PartKind.Array, PlanPresets.IndexOf(a.Plan, PartKind.Array, a2)));
            var arr = BuildingPlanOps.Array(a.Plan, a2);
            Assert.AreEqual(5, arr.countX);
            Assert.AreEqual(1.5f, arr.step.z, 1e-5f);
            CollectionAssert.AreEqual(new[] { cid }, arr.sources, "its sources as they were");
        }

        [Test]
        public void ARoomPreset_GivesTheFloorFollowingARoomItsSettings_ItsNameOnlyIfAsked()
        {
            var a = Room(200f);
            var b = Room(250f, 10f);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GetAssetPath(BuilderSystem.DefaultMaterial(null)));
            Assume.That(a.Plan.rooms.Count, Is.EqualTo(1));
            var ra = a.Plan.rooms[0].id;
            Assert.IsTrue(PlanFields.Commit(a, "Set", q =>
            {
                q.rooms[0].name = "Kitchen";
                var fl = q.floors.Find(x => x.source == OutlineSource.FollowRoom && x.follow == ra);
                fl.topMaterial = mat; fl.autoThickness = false; fl.thickness = 0.33f; fl.uv = new PlanUv { on = true, scale = new Vector2(2f, 2f) };
            }));
            var preset = PlanPresets.Save(a.Plan, PartKind.Room, 0, "Kitchen");
            Assert.IsNotNull(preset.roomFloor);
            var rb = b.Plan.rooms[0].id;
            var fb = b.Plan.floors.Find(x => x.follow == rb).id;
            var rug = PlanInspector.AddRug(b, fb);
            string outline = string.Join(";", b.Plan.walls[0].corners.Select(c => c.position.ToString("F3")));
            Assert.IsTrue(PlanPresets.Apply(b, preset, PartKind.Room, 0));
            var got = BuildingPlanOps.Floor(b.Plan, fb);
            Assert.AreSame(mat, got.topMaterial);
            Assert.AreEqual(0.33f, got.thickness, 1e-5f);
            Assert.IsTrue(got.uv.on);
            Assert.AreEqual(OutlineSource.FollowRoom, got.source, "still following its room");
            Assert.AreEqual(rb, got.follow);
            Assert.AreEqual(1, got.rugs.Count, "its rug kept");
            Assert.AreNotEqual("Kitchen", b.Plan.rooms[0].name, "its name kept");
            Assert.AreEqual(outline, string.Join(";", b.Plan.walls[0].corners.Select(c => c.position.ToString("F3"))), "its walls as they were");
            Assert.IsTrue(PlanPresets.Apply(b, preset, PartKind.Room, 0, renameRoom: true));
            Assert.AreEqual("Kitchen", b.Plan.rooms[0].name);
        }

        [Test]
        public void AWallsMouldings_AndAFloorsRugs_StayWithThem_NotInTheirPresets()
        {
            var a = Room(300f);
            var b = Room(350f);
            PlanInspector.AddMoulding(a, a.Plan.walls[0].id, MouldingPreset.Skirting);
            PlanInspector.AddRug(a, a.Plan.floors[0].id);
            var wp = PlanPresets.Save(a.Plan, PartKind.Wall, 0, "W");
            var fp = PlanPresets.Save(a.Plan, PartKind.Floor, 0, "F");
            Assert.IsTrue(PlanPresets.Apply(b, wp, PartKind.Wall, 0), "no moulding id twice");
            Assert.IsTrue(PlanPresets.Apply(b, fp, PartKind.Floor, 0), "no rug id twice");
            Assert.AreEqual(0, b.Plan.walls[0].mouldings.Count);
            Assert.AreEqual(0, b.Plan.floors[0].rugs.Count);
        }
    }
}
