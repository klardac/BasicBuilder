using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A5: a 2.43 building to a 3.0 one: analysis first, a checked backup, one Undo, nothing lost.</summary>
    public class PlanConvertTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<string> backups = new List<string>();

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
            foreach (var path in backups) if (path != null) AssetDatabase.DeleteAsset(path);
            backups.Clear();
        }

        T Keep<T>(T o) where T : Component { made.Add(o.gameObject); return o; }

        static readonly Vector2[] Box = { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 6), new Vector2(0, 6) };

        static BuilderOpening OldOpening(BuilderWall w, Vector3 at, OpeningKind kind)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = at;
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind;
            if (kind == OpeningKind.Door) { o.width = 0.9f; o.height = 2.1f; }
            return o;
        }

        sealed class Old
        {
            public Building b;
            public BuilderWall wall;
            public BuilderOpening window, door;
            public BuilderRoof roof;
            public BuilderChimney chimney;
        }

        // a 2.43 house: a 10 x 6 room with a window and a door, a gable roof with a chimney
        Old OldHouse(string name = "Old", float x = 0f)
        {
            var o = new Old { b = Keep(LevelOps.CreateBuilding(name, new Vector3(x, 0f, 0f))) };
            o.b.foundationDepth = 0f;
            var level = o.b.GetLevels()[0];
            o.wall = PartOps.CreateWall(System.Array.ConvertAll(Box, q => new PlanPoint(q.x, q.y)), true, level.transform, 0.2f);
            o.window = OldOpening(o.wall, new Vector3(3f, 0.9f, 0f), OpeningKind.Window);
            o.door = OldOpening(o.wall, new Vector3(10f, 0f, 2.5f), OpeningKind.Door);
            BuilderSystem.Refresh(o.wall, true);
            o.roof = RoofOps.OnWall(o.wall);
            var go = new GameObject("Chimney");
            go.transform.SetParent(o.roof.transform, false);
            go.transform.position = new Vector3(x + 7f, 6f, 4.4f);
            o.chimney = go.AddComponent<BuilderChimney>();
            BuilderSystem.Refresh(o.roof, true);
            BuilderSystem.Refresh(o.chimney, true);
            return o;
        }

        BuildingData Convert(Building b)
        {
            var d = PlanConvert.Convert(b, out var r);
            backups.Add(r.backup);
            Assert.IsNotNull(d, r.ToMarkdown());
            Assert.IsTrue(r.converted);
            return d;
        }

        static (Mesh, Matrix4x4, Material[]) Copy(Component c, Transform root) =>
            (Object.Instantiate(c.GetComponent<MeshFilter>().sharedMesh), root.worldToLocalMatrix * c.transform.localToWorldMatrix, c.GetComponent<MeshRenderer>().sharedMaterials);

        [Test]
        public void AHouse_BecomesTheSame3Building_InPlace_WithABackup()
        {
            var o = OldHouse();
            var root = o.b.gameObject;
            root.tag = "EditorOnly";
            root.layer = 4;
            var old = new[] { Copy(o.wall, root.transform), Copy(o.roof, root.transform), Copy(o.chimney, root.transform) };
            var report = PlanConvert.Analyze(o.b);
            Assert.IsTrue(report.Supported, report.ToMarkdown());
            Assert.AreEqual((1, 1, 2, 1, 1), (report.levels, report.walls, report.openings, report.roofs, report.roofParts));
            Assert.IsNotNull(o.wall, "analysing changes nothing");

            var d = Convert(o.b);
            Assert.AreSame(root, d.gameObject, "the same object: what refers to it still does");
            Assert.AreEqual(("EditorOnly", 4), (root.tag, root.layer));
            Assert.IsNull(root.GetComponent<Building>());
            Assert.AreEqual(0, root.GetComponentsInChildren<BuilderWall>(true).Length, "no 2.x part left");
            Assert.IsTrue(d.Usable);
            Assert.AreEqual(1, d.Plan.walls.Count);
            Assert.AreEqual(2, d.Plan.openings.Count);
            Assert.AreEqual(1, d.Plan.roofs[0].parts.Count);
            PlanMeshes.Build(d);
            PlanMeshTests.SameGeometry(old, d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials);

            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(backups[0]);
            Assert.IsNotNull(saved, "the backup");
            Assert.AreEqual(1, saved.GetComponentsInChildren<BuilderWall>(true).Length);
            Assert.AreEqual(2, saved.GetComponentsInChildren<BuilderOpening>(true).Length);
        }

        [Test]
        public void Converting_IsOneUndoStep_AndUndoRedoUndo_LosesNothing()
        {
            var o = OldHouse();
            var root = o.b.gameObject;
            Undo.ClearAll();
            var d = Convert(o.b);
            string plan = JsonUtility.ToJson(d.Plan);

            Undo.PerformUndo();
            Assert.IsNotNull(root.GetComponent<Building>(), "Undo: the 2.x building is back");
            Assert.IsNull(root.GetComponent<BuildingData>());
            Assert.IsNull(root.GetComponent<MeshRenderer>());
            Assert.AreEqual(1, root.GetComponentsInChildren<BuilderWall>(true).Length);
            Assert.AreEqual(2, root.GetComponentsInChildren<BuilderOpening>(true).Length);
            Assert.AreEqual(1, root.GetComponentsInChildren<BuilderChimney>(true).Length);

            Undo.PerformRedo();
            var back = root.GetComponent<BuildingData>();
            Assert.IsNotNull(back, "Redo");
            Assert.IsNull(root.GetComponent<Building>());
            Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan));

            Undo.PerformUndo();
            Assert.IsNotNull(root.GetComponent<Building>());
            Assert.AreEqual(1, root.GetComponentsInChildren<BuilderWall>(true).Length);
        }

        [Test]
        public void WhatIt_CannotHold_Blocks_AndTheBuildingIsLeftAsItIs()
        {
            var o = OldHouse();
            var mo = new GameObject("Moulding");
            mo.transform.SetParent(o.b.GetLevels()[0].transform, false);
            mo.AddComponent<BuilderMoulding>(); // M7.5: a moulding converts on its wall; on no wall it blocks
            int before = o.b.GetComponentsInChildren<Component>(true).Length;
            var report = PlanConvert.Analyze(o.b);
            Assert.IsFalse(report.Supported);
            StringAssert.Contains("moulding", string.Join("\n", report.blockers));
            Assert.IsNull(PlanConvert.Convert(o.b, out var r));
            Assert.IsNull(r.backup, "nothing written either");
            Assert.AreEqual(before, o.b.GetComponentsInChildren<Component>(true).Length, "nothing changed");
            Assert.IsNull(o.b.GetComponent<BuildingData>());
        }

        [Test]
        public void A243Column_IsConverted_WithItsSettingsPlaceAndHeightFromItsLevel()
        {
            var o = OldHouse();
            var level = o.b.GetLevels()[0];
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, level.transform, new Vector3(5f, 0f, 3f));
            c.transform.localRotation = Quaternion.Euler(0f, 30f, 0f);
            c.trimMaterial = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:Material", new[] { "Assets/BasicBuilder" })[0]));
            BuilderSystem.Refresh(c, true);
            var oldMesh = c.GetComponent<MeshFilter>().sharedMesh;
            var bounds = oldMesh.bounds;
            int rings = c.rings.Count;
            var d = Convert(o.b);
            var pc = d.Plan.columns.Single();
            Assert.AreEqual(5f, pc.position.x, 1e-4f);
            Assert.AreEqual(3f, pc.position.y, 1e-4f);
            Assert.AreEqual(30f, pc.rotation, 1e-3f);
            Assert.AreEqual(ColumnSection.Round, pc.section);
            Assert.AreEqual(rings, pc.rings.Count);
            Assert.IsNotNull(pc.trimMaterial);
            Assert.IsTrue(pc.autoHeight);
            Assert.AreEqual(bounds.size.y, PlanGeometry.Column(d.Plan, pc).height, 0.01f, "as high as it was: up to the next slab");
            var mb = new MeshBuilder();
            PlanGeometry.MeshColumn(mb, d.Plan, pc);
            var mesh = mb.ToMesh("c", null, false);
            Assert.AreEqual(bounds.size.x, mesh.bounds.size.x, 0.01f, "its base and capital as they were");
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void AReferenceFromOutside_ToAPart_Blocks()
        {
            var o = OldHouse();
            var other = OldHouse("Other", 30f);
            other.roof.wall = o.wall; // a part of another building refers to this one's wall
            var report = PlanConvert.Analyze(o.b);
            Assert.IsFalse(report.Supported);
            StringAssert.Contains("refers to Wall", string.Join("\n", report.blockers));
        }

        [Test]
        public void AWindowModel_AndTheUsersObjects_AreKept_TheModelFollowingItsOpening()
        {
            var o = OldHouse();
            OpeningOps.AddModel(o.window);
            int vertices = o.window.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var plant = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plant.name = "Plant";
            plant.transform.SetParent(o.b.GetLevels()[0].transform, false);
            plant.transform.localPosition = new Vector3(5f, 0.5f, 3f);
            var sign = new GameObject("Sign");
            sign.transform.SetParent(o.door.transform, false);
            sign.transform.localPosition = new Vector3(0f, 2.3f, 0.15f);

            var root = o.b.gameObject;
            var d = Convert(o.b);
            Assert.AreEqual(root.transform, plant.transform.parent, "kept, under the building");
            Assert.AreEqual(new Vector3(5f, 0.5f, 3f), plant.transform.position);

            var anchors = root.transform.Find("Anchors");
            Assert.IsNotNull(anchors);
            var model = anchors.Find("Window");
            Assert.IsNotNull(model, "the window model");
            Assert.IsNull(model.GetComponent<BuilderOpeningModel>(), "a plain object now");
            var mesh = model.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(vertices, mesh.vertexCount);
            Assert.AreEqual(HideFlags.None, mesh.hideFlags, "saved with the scene");
            Assert.AreEqual(new Vector3(3f, 0.9f, 0f), model.position);
            Assert.AreEqual(anchors.Find("Door"), sign.transform.parent, "what was in the door goes with it");

            Assert.IsTrue(PlanEdits.Edit(d, "Move window", p => { var x = p.openings[0]; x.along = 5f; p.openings[0] = x; return true; }));
            Assert.AreEqual(5f, model.position.x, 1e-4f, "it follows its opening");
            Assert.IsFalse(model.GetComponent<BuildingAnchor>().Lost);
        }

        [Test]
        public void AFloorStairsAndTheirRailing_AreConverted()
        {
            var o = OldHouse();
            var level = o.b.GetLevels()[0];
            PartOps.FloorFromWall(o.wall);
            var st = StairOps.Create(StairPreset.Straight, level.transform, new Vector3(1f, 0f, 1f));
            st.autoRise = false; st.rise = 2.8f;
            BuilderSystem.Refresh(st, true);
            var rl = RailingOps.ForStairs(st, RailingSide.Left);
            BuilderSystem.Refresh(rl, true);

            var d = Convert(o.b);
            Assert.AreEqual((1, 1, 1), (d.Plan.floors.Count, d.Plan.stairs.Count, d.Plan.railings.Count));
            Assert.AreEqual(d.Plan.stairs[0].id, d.Plan.railings[0].stairs, "the railing follows its stairs");
            Assert.AreEqual(new Vector2(1f, 1f), d.Plan.stairs[0].position);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        /// <summary>
        /// The houses 2.43's generator makes (1 to 3 storeys, a rectangle and an L), analysed and converted: the report says
        /// what each has, what blocks it and what changes (written to BB_BENCH_OUT when set).
        /// </summary>
        [Test]
        public void TheGeneratorsHouses_AreAnalysed_AndThoseWithNothingBlocking_Convert()
        {
            var sb = new System.Text.StringBuilder("# 3.0 alpha A5: 2.43 generator houses\n\n");
            int converted = 0, total = 0;
            var shapes = new[]
            {
                ("rectangle", new List<Vector2> { new Vector2(-5, -4), new Vector2(5, -4), new Vector2(5, 4), new Vector2(-5, 4) }),
                ("L", new List<Vector2> { new Vector2(-5, -4), new Vector2(5, -4), new Vector2(5, 0), new Vector2(0, 0), new Vector2(0, 4), new Vector2(-5, 4) }),
            };
            foreach (var (shape, outline) in shapes)
                for (int floors = 1; floors <= 3; floors++)
                {
                    var h = HouseOps.Create(new Vector3(total * 30f, 0f, 0f), outline, floors, 0.2f, null, HouseSide.MinusZ);
                    var b = Keep(h.GetComponent<Building>());
                    b.name = $"{shape}, {floors} storey(s)";
                    total++;
                    var analysis = PlanConvert.Analyze(b);
                    if (!analysis.Supported) { sb.Append(analysis.ToMarkdown()).Append('\n'); continue; }
                    var d = PlanConvert.Convert(b, out var r);
                    backups.Add(r.backup);
                    sb.Append(r.ToMarkdown()).Append('\n');
                    if (d != null)
                    {
                        converted++;
                        Assert.IsTrue(d.Usable);
                        Assert.AreEqual(0, r.kept, "a generator's house has nothing of the user's: " + r.ToMarkdown());
                        Assert.AreEqual(0, d.GetComponentsInChildren<Transform>(true).Length - 1 - CountOf(d.transform, PlanColliders.HolderName) - CountOf(d.transform, "Anchors"), "nothing of 2.x left under it");
                    }
                }
            sb.Insert(0, $"{converted} of {total} converted.\n\n");
            Debug.Log(sb.ToString());
            var path = System.Environment.GetEnvironmentVariable("BB_BENCH_OUT");
            if (!string.IsNullOrEmpty(path)) System.IO.File.WriteAllText(path, sb.ToString());
            Assert.Greater(converted, 0, sb.ToString());
        }

        [Test]
        public void A243Foundation_IsThe3Foundation_NoBlocker()
        {
            var h = HouseOps.Create(new Vector3(-60f, 0f, 0f), new List<Vector2> { new Vector2(-5, -4), new Vector2(5, -4), new Vector2(5, 4), new Vector2(-5, 4) }, 1, 0.2f, null, HouseSide.MinusZ);
            var b = Keep(h.GetComponent<Building>());
            b.foundationDepth = 0.5f;
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>()) BuilderSystem.Refresh(f, true); // 2.43's skirt made
            Assert.AreEqual(-0.5f, b.GetComponentsInChildren<MeshRenderer>().Min(r => r.bounds.min.y), 1e-3f);
            var report = PlanConvert.Analyze(b);
            Assert.IsTrue(report.Supported, report.ToMarkdown());
            var d = Convert(b);
            Assert.AreEqual(0.5f, d.Plan.foundationDepth);
            Assert.AreEqual(-0.5f, d.GetComponent<MeshFilter>().sharedMesh.bounds.min.y, 1e-4f, "the skirt made");
        }

        [Test]
        public void A243BuildingsNewLevelSettings_AndALevelSetByHand_AreCarriedOver()
        {
            var o = OldHouse("Levels", 80f);
            var so = new SerializedObject(o.b);
            so.FindProperty("defaultLevelHeight").floatValue = 2.7f;
            so.FindProperty("defaultSlabThickness").floatValue = 0.3f;
            so.ApplyModifiedPropertiesWithoutUndo();
            var lo = new SerializedObject(o.b.GetLevels()[0]);
            lo.FindProperty("autoElevation").boolValue = false;
            lo.ApplyModifiedPropertiesWithoutUndo();
            var d = Convert(o.b);
            Assert.AreEqual((2.7f, 0.3f), (d.Plan.defaultLevelHeight, d.Plan.defaultSlab));
            Assert.IsTrue(d.Plan.levels[0].manualElevation);
        }

        [Test]
        public void A243WallThatDoesNotJoin_IsA3WallWithoutAutoJoin()
        {
            var o = OldHouse("Join", 120f);
            var open = PartOps.CreateWall(new[] { new PlanPoint(12f, 0f), new PlanPoint(16f, 0f) }, false, o.b.GetLevels()[0].transform, 0.2f);
            open.autoJoin = false;
            BuilderSystem.Refresh(open, true);
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var d = Convert(o.b);
            Assert.IsFalse(d.Plan.walls.Find(w => !w.closed).autoJoin);
            Assert.IsTrue(d.Plan.walls.Find(w => w.closed).autoJoin);
        }

        [Test]
        public void A243NichesDepth_AndAHoleOffset_AreCarriedOver_TheHoleAndAnchorWhereTheyWere()
        {
            var o = OldHouse("Niche", 200f);
            var niche = OldOpening(o.wall, new Vector3(6f, 1f, 0f), OpeningKind.Niche);
            niche.nicheDepth = 0.15f;
            o.window.holeOffset = new Vector2(0.3f, 0.1f);
            BuilderSystem.Refresh(o.wall, true);
            var wt = o.window.transform;
            Vector3 hole = wt.TransformPoint(new Vector3(0.3f, 0.1f, 0f)), pivot = wt.position;
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var d = Convert(o.b);
            var pn = d.Plan.openings.Find(x => x.kind == OpeningKind.Niche);
            Assert.AreEqual(0.15f, pn.nicheDepth, 1e-5f);
            var pw = d.Plan.openings.Find(x => x.kind == OpeningKind.Window);
            Assert.AreEqual(0.3f, Mathf.Abs(pw.holeOffset.x), 1e-4f);
            Assert.AreEqual(0.1f, pw.holeOffset.y, 1e-4f);
            var at = BuildingPlanOps.OpeningPoint(d.Plan.walls.Find(w => w.id == pw.wall), pw);
            var local = d.transform.InverseTransformPoint(hole);
            Assert.AreEqual(local.x, at.x, 1e-3f, "the hole where it was");
            Assert.AreEqual(local.y, pw.bottom, 1e-3f);
            Assert.IsTrue(Anchors.Frame(d.Plan, pw.id, pw.faceBack, out var origin, out _, out _, out _));
            var lp = d.transform.InverseTransformPoint(pivot);
            Assert.AreEqual((lp.x, lp.y), (origin.x, origin.y), "its anchor where the 2.43 opening was");
        }

        [Test]
        public void A243TextureTiling_OnTheBuildingAWallAndTheRoof_IsTheirUvOverride_OnAWindowABlocker()
        {
            var o = OldHouse("Uv", 280f);
            var bu = o.b.gameObject.AddComponent<BuilderUv>(); bu.scale = new Vector2(1.5f, 1.5f);
            var wu = o.wall.gameObject.AddComponent<BuilderUv>(); wu.scale = new Vector2(2f, 1f); wu.rotation = 90f; wu.offset = new Vector2(0.5f, 0f);
            var ru = o.roof.gameObject.AddComponent<BuilderUv>(); ru.scale = new Vector2(3f, 3f);
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var window = o.window.gameObject.AddComponent<BuilderUv>();
            Assert.IsFalse(PlanConvert.Analyze(o.b).Supported, "on a window: no 3.0 override there");
            Object.DestroyImmediate(window);
            var d = Convert(o.b);
            Assert.AreEqual((true, new Vector2(1.5f, 1.5f)), (d.Plan.uv.on, d.Plan.uv.scale));
            var w = d.Plan.walls[0].uv;
            Assert.AreEqual((true, new Vector2(2f, 1f), 90f, new Vector2(0.5f, 0f)), (w.on, w.scale, w.rotation, w.offset));
            Assert.AreEqual(new Vector2(3f, 3f), d.Plan.roofs[0].uv.scale);
            Assert.IsFalse(d.Plan.floors.Exists(f => f.uv.on));
        }

        [Test]
        public void A243Moulding_OnItsWall_IsConverted_WithItsProfileHeightAndSides()
        {
            var o = OldHouse("Moulding", 300f);
            var md = MouldingOps.Add(o.wall, MouldingPreset.Cornice, MouldingSides.Both);
            md.stopAtOpenings = false;
            int points = md.profile.Count;
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var d = Convert(o.b);
            var m = d.Plan.walls[0].mouldings;
            Assert.AreEqual(1, m.Count);
            Assert.AreEqual((MouldingAnchor.Top, 0f, MouldingSides.Both, false, points), (m[0].anchor, m[0].heightOffset, m[0].sides, m[0].stopAtOpenings, m[0].profile.Count));
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            Assert.IsNotNull(PlanGeometry.Moulding(d.Plan, 0, m[0]), "made");
        }

        [Test]
        public void A243SpiralStairs_AreConverted_TheirStepsPostAndRailingWithin0_1Mm()
        {
            var o = OldHouse("Spiral", 320f);
            var level = o.b.GetLevels()[0];
            var sp = StairOps.CreateSpiral(level.transform, new Vector3(5f, 0f, 4f));
            sp.transform.localRotation = Quaternion.Euler(0f, 30f, 0f);
            sp.turn = 270f; sp.clockwise = true; sp.radius = 1.2f; sp.columnRadius = 0.12f; sp.railingHeight = 0.95f;
            BuilderSystem.Refresh(sp, true);
            var (mesh, m, _) = Copy(sp, o.b.transform);
            var old = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            Object.DestroyImmediate(mesh);
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var d = Convert(o.b);
            var st = d.Plan.stairs.Single(x => x.kind == StairsKind.Spiral);
            Assert.AreEqual((270f, true, 1.2f, 0.12f), (st.spiral.totalAngle, st.spiral.clockwise, st.spiral.outerRadius, st.spiral.innerRadius));
            var rl = d.Plan.railings.Single(x => x.stairs == st.id);
            Assert.IsTrue(PlanGeometry.SpiralOuter(st, rl.side));
            var mb = new MeshBuilder();
            PlanGeometry.MeshStairs(mb, d.Plan, st);
            var spec = PlanGeometry.Railing(d.Plan, rl, out var turn, out var at);
            var rail = new MeshBuilder();
            PlanGeometry.MeshRailing(rail, spec, turn, at);
            mb.Append(rail, new int[rail.SubmeshCount]);
            var made = mb.ToMesh("t", null, false);
            var now = made.vertices;
            Object.DestroyImmediate(made);
            float Worst(Vector3[] a, Vector3[] b) { float w = 0f; foreach (var x in a) { float best = float.MaxValue; foreach (var y in b) best = Mathf.Min(best, (x - y).sqrMagnitude); w = Mathf.Max(w, best); } return Mathf.Sqrt(w); }
            Assert.Less(Worst(now, old), 1e-4f, "every 3.0 vertex on 2.43's");
            Assert.Less(Worst(old, now), 1e-4f, "and every 2.43 vertex on 3.0's");
        }

        [Test]
        public void A243SpiralStairs_NoOneCanWalkUp_AreKeptAsTheyWere_AndSaidSo()
        {
            var o = OldHouse("Steep Spiral", 360f);
            var level = o.b.GetLevels()[0];
            var sp = StairOps.CreateSpiral(level.transform, new Vector3(5f, 0f, 4f));
            sp.turn = 720f; // two turns up one level: too little headroom
            BuilderSystem.Refresh(sp, true);
            var r = PlanConvert.Analyze(o.b);
            Assert.IsTrue(r.Supported, r.ToMarkdown());
            StringAssert.Contains("headroom", string.Join("\n", r.notes));
            var d = Convert(o.b);
            Assert.AreEqual(720f, d.Plan.stairs.Single(x => x.kind == StairsKind.Spiral).spiral.totalAngle, "kept");
        }

        // a 2.x boolean cutter: a primitive's mesh, no renderer or collider
        static BuilderBooleanCutter OldCutter(Transform parent, PrimitiveType shape, Vector3 local, Vector3 scale, Vector3 euler)
        {
            var go = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = local; go.transform.localScale = scale; go.transform.localEulerAngles = euler;
            return go.AddComponent<BuilderBooleanCutter>();
        }

        [Test]
        public void A243BoxAndCylinderCutter_Upright_OnTheirLevel_AreConverted_CornerForCorner()
        {
            var o = OldHouse("Cutters", 380f);
            var level = o.b.GetLevels()[0].transform;
            OldCutter(level, PrimitiveType.Cube, new Vector3(5f, 1.2f, 0f), new Vector3(1f, 1.2f, 1f), new Vector3(0f, 20f, 0f));
            var cy = OldCutter(level, PrimitiveType.Cylinder, new Vector3(2f, 1.5f, 6f), new Vector3(0.8f, 0.5f, 0.8f), new Vector3(0f, 10f, 0f));
            cy.targets = CutterTargets.Walls;
            BuilderSystem.Refresh(o.wall, true);
            var r = PlanConvert.Analyze(o.b);
            Assert.IsTrue(r.Supported, r.ToMarkdown());
            Assert.AreEqual(2, r.cutters);
            var d = Convert(o.b);
            Assert.AreEqual(2, d.Plan.cutters.Count);
            var box = d.Plan.cutters.Single(c => c.shape == PlanCutterShape.Box);
            Assert.Less((box.size - new Vector3(1f, 1.2f, 1f)).magnitude, 1e-4f);
            Assert.AreEqual(5f, box.position.x, 1e-4f); Assert.AreEqual(1.2f, box.position.y, 1e-4f);
            Assert.AreEqual(CutTargetMode.EntireLevel, box.targetMode, "everything");
            var cyl = d.Plan.cutters.Single(c => c.shape == PlanCutterShape.Cylinder);
            Assert.AreEqual(1f, cyl.size.y, 1e-4f, "as tall as Unity's 2 m cylinder, halved");
            Assert.AreEqual(0.8f, cyl.size.x, 1e-4f);
            Assert.GreaterOrEqual(cyl.sides, 16);
            Assert.AreEqual(CutTargetMode.AllWalls, cyl.targetMode);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void A243Cutter_Tilted_OrOutsideTheBuilding_Blocks_WithWhy_OnTwoLevels_IsCutUpToTheNext()
        {
            var o = OldHouse("Bad Cutters", 400f);
            var level = o.b.GetLevels()[0].transform;
            var tilted = OldCutter(level, PrimitiveType.Cylinder, new Vector3(5f, 1.2f, 0f), new Vector3(0.6f, 0.3f, 0.6f), new Vector3(90f, 0f, 0f));
            BuilderSystem.Refresh(o.wall, true);
            var r = PlanConvert.Analyze(o.b);
            Assert.IsFalse(r.Supported);
            StringAssert.Contains("tilted", string.Join("\n", r.blockers));
            Object.DestroyImmediate(tilted.gameObject);
            var outside = OldCutter(null, PrimitiveType.Cube, new Vector3(400f + 3f, 1.2f, 0f), Vector3.one, Vector3.zero);
            try { StringAssert.Contains("from outside it", string.Join("\n", PlanConvert.Analyze(o.b).blockers)); }
            finally { Object.DestroyImmediate(outside.gameObject); }
            // up through the next level's floor (M7.9d): a 3.0 cutter up to it, its volume kept (Manual Height: not the levels' span)
            var two = OldHouse("Tall Cutter", 420f);
            LevelOps.AddLevel(two.b, true);
            OldCutter(two.b.GetLevels()[0].transform, PrimitiveType.Cube, new Vector3(5f, 2.5f, 3f), new Vector3(1f, 1.5f, 1f), Vector3.zero);
            var r2 = PlanConvert.Analyze(two.b);
            Assert.IsFalse(string.Join("\n", r2.blockers).Contains("cutter"), string.Join("\n", r2.blockers));
            var d2 = Convert(two.b);
            var tall = d2.Plan.cutters.Single();
            var up = d2.Plan.levels.OrderBy(l => l.elevation).ToList();
            Assert.AreEqual(up[0].id, tall.level);
            Assert.AreEqual(up[1].id, tall.toLevel);
            Assert.AreEqual(CutterHeight.Manual, tall.heightMode);
            PlanCutters.Span(d2.Plan, tall, out float y0, out float y1);
            Assert.AreEqual(2.5f - 0.75f, y0, 1e-3f); Assert.AreEqual(2.5f + 0.75f, y1, 1e-3f);
        }

        [Test]
        public void A243FillWallArrays_TheirCopiesBecomePartsOfTheirOwn_PathArraysArePathArrays()
        {
            var o = OldHouse("Fill", 440f);
            var fill = o.window.gameObject.AddComponent<BuilderArray>();
            fill.mode = ArrayMode.FillWall; fill.count = 3;
            var level = o.b.GetLevels()[0];
            var col = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, level.transform, new Vector3(2f, 0f, 3f));
            var path = col.gameObject.AddComponent<BuilderArray>();
            path.mode = ArrayMode.Path; path.count = 3; path.path = new List<Vector3> { new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, 2f) };
            ArrayOps.UpdateAll();
            int openings = o.b.GetComponentsInChildren<BuilderOpening>(true).Length, columns = o.b.GetComponentsInChildren<BuilderColumn>(true).Length;
            Assume.That(openings, Is.GreaterThan(2), "the window filled along its wall");
            Assume.That(columns, Is.GreaterThan(1), "the column copied along its path");
            var r = PlanConvert.Analyze(o.b);
            Assert.IsTrue(r.Supported, r.ToMarkdown());
            StringAssert.Contains("become parts of their own", string.Join("\n", r.notes));
            // M7.9a: the path array is a 3.0 path array, its copies where 2.43 put them
            var where = o.b.GetComponentsInChildren<BuilderColumn>(true).Select(c => { var w = o.b.transform.InverseTransformPoint(c.transform.position); return new Vector2(w.x, w.z); }).OrderBy(v => v.x).ThenBy(v => v.y).ToList();
            var d = Convert(o.b);
            Assert.AreEqual(openings, d.Plan.openings.Count, "every opening, the copies too");
            Assert.AreEqual(1, d.Plan.columns.Count, "the column, its copies made by its array");
            Assert.AreEqual(1, d.Plan.arrays.Count);
            Assert.AreEqual(ArrayType.Path, d.Plan.arrays[0].type);
            var got = PlanArrays.Resolved(d).columns.Select(c => c.position).OrderBy(v => v.x).ThenBy(v => v.y).ToList();
            Assert.AreEqual(where.Count, got.Count, "every column, the copies too");
            for (int i = 0; i < got.Count; i++) Assert.Less((where[i] - got[i]).magnitude, 1e-3f, $"copy {i}: {where[i]} / {got[i]}");
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void A243MirroredWall_IsConverted_AsTheWallItIs()
        {
            var o = OldHouse("Mirror", 460f);
            var level = o.b.GetLevels()[0];
            var w = PartOps.CreateWall(new[] { new PlanPoint(12f, 0f), new PlanPoint(14f, 0f), new PlanPoint(14f, 2f) }, false, level.transform, 0.2f);
            var copy = MirrorOps.Mirror(new[] { w.gameObject }, o.b.transform.TransformPoint(new Vector3(16f, 0f, 0f)), o.b.transform.right, true).Single();
            BuilderSystem.Refresh(copy.GetComponent<BuilderWall>(), true);
            var d = Convert(o.b);
            // the mirrored wall: (20,0) (18,0) (18,2), in some order
            var mirrored = d.Plan.walls.Single(x => x.corners.Exists(c => (c.position - new Vector2(20f, 0f)).sqrMagnitude < 1e-6f));
            Assert.AreEqual(3, mirrored.corners.Count);
            Assert.IsTrue(mirrored.corners.Exists(c => (c.position - new Vector2(18f, 2f)).sqrMagnitude < 1e-6f));
        }

        [Test]
        public void ABuildingInAPrefabInstance_Blocks()
        {
            var o = OldHouse("Prefabbed", 480f);
            const string path = "Assets/BasicBuilderTests/__ConvertPrefab.prefab";
            try
            {
                PrefabUtility.SaveAsPrefabAssetAndConnect(o.b.gameObject, path, InteractionMode.AutomatedAction);
                StringAssert.Contains("prefab instance", string.Join("\n", PlanConvert.Analyze(o.b).blockers));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        // M7.6d: buildings with several kinds of part at once
        [Test]
        public void A243Building_WithAnArray_AMirroredWall_AndACutter_Converts_AllOfThem()
        {
            var o = OldHouse("Array Mirror Cutter", 500f);
            var level = o.b.GetLevels()[0];
            var col = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, level.transform, new Vector3(2f, 0f, 3f));
            var line = col.gameObject.AddComponent<BuilderArray>();
            line.count = 3; line.spacing = 2f;
            var w = PartOps.CreateWall(new[] { new PlanPoint(12f, 0f), new PlanPoint(14f, 0f) }, false, level.transform, 0.2f);
            MirrorOps.Mirror(new[] { w.gameObject }, o.b.transform.TransformPoint(new Vector3(16f, 0f, 0f)), o.b.transform.right, true);
            OldCutter(level.transform, PrimitiveType.Cube, new Vector3(7f, 1.2f, 0f), new Vector3(0.8f, 0.8f, 1f), Vector3.zero);
            ArrayOps.UpdateAll();
            var r = PlanConvert.Analyze(o.b);
            Assert.IsTrue(r.Supported, r.ToMarkdown());
            var d = Convert(o.b);
            Assert.AreEqual(1, d.Plan.arrays.Count, "the line of columns: a 3.0 array");
            Assert.AreEqual(3, PlanArrays.Resolved(d).columns.Count);
            Assert.AreEqual(3, d.Plan.walls.Count, "the house's, the wall and its mirror");
            Assert.AreEqual(1, d.Plan.cutters.Count);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void A243Building_WithAMoulding_ARug_AndItsOwnMaterials_Converts_KeepingThem()
        {
            var o = OldHouse("Moulding Rug Materials", 520f);
            var red = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Own Red" };
            try
            {
                o.wall.frontMaterial = red;
                var mo = new GameObject("Skirting");
                mo.transform.SetParent(o.wall.transform, false);
                var md = mo.AddComponent<BuilderMoulding>();
                md.profile = new List<MouldingPoint> { new MouldingPoint(0f, 0f), new MouldingPoint(0.02f, 0f), new MouldingPoint(0.02f, 0.1f), new MouldingPoint(0f, 0.1f) };
                var fl = PartOps.FloorFromWall(o.wall);
                PartOps.AddRug(fl, new Vector2(4f, 3f));
                BuilderSystem.Refresh(o.wall, true);
                var r = PlanConvert.Analyze(o.b);
                Assert.IsTrue(r.Supported, r.ToMarkdown());
                var d = Convert(o.b);
                Assert.AreSame(red, d.Plan.walls[0].frontMaterial, "its own material");
                Assert.AreEqual(1, d.Plan.walls[0].mouldings.Count);
                Assert.AreEqual(1, d.Plan.floors.Sum(x => x.rugs.Count));
                Assert.IsTrue(d.GetComponent<MeshRenderer>().sharedMaterials.Contains(red), "on the building's mesh");
            }
            finally { Object.DestroyImmediate(red); }
        }

        [Test]
        public void A243Building_WithAnInteractiveDoor_AndAnOutsidePrefab_Converts_TheDoorStillOpening_ThePrefabKept()
        {
            var o = OldHouse("Door Prefab", 540f);
            var model = OpeningOps.AddModel(o.door);
            model.openable = true;
            BuilderSystem.Refresh(o.wall, true);
            Assume.That(o.door.GetComponent<BuilderDoor>(), Is.Not.Null, "a door with leaves that open");
            const string path = "Assets/BasicBuilderTests/__ConvertUserPrefab.prefab";
            var src = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                var asset = PrefabUtility.SaveAsPrefabAsset(src, path);
                var lamp = (GameObject)PrefabUtility.InstantiatePrefab(asset, o.b.GetLevels()[0].transform);
                lamp.transform.localPosition = new Vector3(5f, 0.5f, 3f);
                var d = Convert(o.b);
                Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(lamp), "still the user's prefab");
                Assert.AreEqual(d.transform, lamp.transform.parent, "kept, under the building");
                var door = d.transform.Find("Anchors/Door");
                Assert.IsNotNull(door);
                Assert.IsNotNull(door.GetComponent<BuilderDoor>(), "it still opens");
                Assert.Greater(door.GetComponent<BuilderDoor>().leaves.Length, 0);
            }
            finally
            {
                // the backup holds the prefab: it goes first
                foreach (var b in backups) if (b != null) AssetDatabase.DeleteAsset(b);
                backups.Clear();
                Object.DestroyImmediate(src);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void A243Rug_OnItsFloor_IsConverted_Within0_1Mm()
        {
            var o = OldHouse("Rug", 340f);
            var fl = PartOps.FloorFromWall(o.wall);
            var ru = PartOps.AddRug(fl, new Vector2(4f, 3f));
            ru.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
            ru.cornerRadius = 0.3f; ru.width = 2.4f;
            BuilderSystem.Refresh(ru, true);
            var (mesh, m, _) = Copy(ru, o.b.transform);
            var old = mesh.vertices.Select(v => m.MultiplyPoint3x4(v)).ToArray();
            Object.DestroyImmediate(mesh);
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var d = Convert(o.b);
            var pf = d.Plan.floors.Single(x => x.rugs.Count > 0);
            var rug = pf.rugs.Single();
            Assert.AreEqual((2.4f, 0.3f, 25f), (rug.width, rug.cornerRadius, Mathf.Round(rug.rotation)));
            var mb = new MeshBuilder();
            PlanGeometry.MeshRug(mb, PlanGeometry.FloorTop(d.Plan, pf), rug);
            var made = mb.ToMesh("t", null, false);
            var now = made.vertices;
            Object.DestroyImmediate(made);
            float Worst(Vector3[] a, Vector3[] b) { float w = 0f; foreach (var x in a) { float best = float.MaxValue; foreach (var y in b) best = Mathf.Min(best, (x - y).sqrMagnitude); w = Mathf.Max(w, best); } return Mathf.Sqrt(w); }
            Assert.Less(Worst(now, old), 1e-4f, "every 3.0 vertex on 2.43's");
            Assert.Less(Worst(old, now), 1e-4f, "and every 2.43 vertex on 3.0's");
        }

        static int CountOf(Transform root, string holder)
        {
            var h = root.Find(holder);
            return h == null ? 0 : h.GetComponentsInChildren<Transform>(true).Length;
        }

        [Test]
        public void A2xAnd3Building_AreBothEditedInOneScene()
        {
            var a = OldHouse();
            var b = OldHouse("Still 2.x", 30f);
            var d = Convert(a.b);
            Assert.IsTrue(PlanEdits.Edit(d, "Thicker", p => { p.walls[0].thickness = 0.3f; return true; }));
            var before = b.wall.GetComponent<MeshFilter>().sharedMesh.bounds;
            b.wall.thickness = 0.3f;
            BuilderSystem.Refresh(b.wall, true);
            Assert.AreNotEqual(before.size, b.wall.GetComponent<MeshFilter>().sharedMesh.bounds.size, "the 2.x one is still made by 2.x");
            Assert.IsNotNull(b.b.GetComponent<Building>());
        }

        [Test]
        public void A243TextureTiling_OnAColumn_IsItsUvOverride()
        {
            var o = OldHouse("Column Uv", 1340f);
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Plain, o.b.ActiveLevel.transform, new Vector3(2f, 0f, 2f));
            var u = c.gameObject.AddComponent<BuilderUv>(); u.scale = new Vector2(2f, 3f);
            Assert.IsTrue(PlanConvert.Analyze(o.b).Supported, PlanConvert.Analyze(o.b).ToMarkdown());
            var d = Convert(o.b);
            Assert.AreEqual(1, d.Plan.columns.Count);
            Assert.AreEqual((true, new Vector2(2f, 3f)), (d.Plan.columns[0].uv.on, d.Plan.columns[0].uv.scale));
        }
    }
}
