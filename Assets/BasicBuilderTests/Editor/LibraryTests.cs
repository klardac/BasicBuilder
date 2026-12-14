using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>The library: tiling 2K textures, materials, styles, prefabs, icons and dropping a prefab on a wall.</summary>
    public class LibraryTests
    {
        const string Folder = "Assets/__BBLibraryTest";
        static bool installed;
        readonly List<Object> created = new List<Object>();

        [OneTimeSetUp]
        public void Install()
        {
            Library.Install(Folder, false);
            installed = true;
        }

        [OneTimeTearDown]
        public void Remove()
        {
            if (installed) AssetDatabase.DeleteAsset(Folder);
            installed = false;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Materials/{name}.mat");

        [Test]
        public void EveryMaterial_IsMade_WithA2KTextureAtTheTexelDensity()
        {
            foreach (var d in Library.Materials)
            {
                var m = Mat(d.name);
                Assert.IsNotNull(m, d.name);
                if (d.surface == null && d.sharesTexture == null) continue;
                var t = m.mainTexture as Texture2D;
                Assert.IsNotNull(t, d.name + " has no texture");
                Assert.LessOrEqual(Mathf.Max(t.width, t.height), 2048, d.name);
                var s = d.surface ?? Library.Materials.First(x => x.name == d.sharesTexture).surface;
                Assert.AreEqual(Mathf.RoundToInt(s.width * 512f), t.width, d.name + ": the texture's width sets its size in metres");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/Textures/{(d.surface != null ? d.name : d.sharesTexture)} Normal.png");
                Assert.IsNotNull(normal, d.name);
                Assert.AreEqual(TextureImporterType.NormalMap, ((TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal))).textureType);
            }
        }

        [Test]
        public void Textures_Tile_WithoutSeams()
        {
            // every surface repeats exactly: a point and the same point one repeat over look the same
            foreach (var d in Library.Materials.Where(x => x.surface != null))
            {
                var s = d.surface;
                var c = new LibraryTextures.Ctx { W = s.width, H = s.height, seed = 5 };
                var rnd = new System.Random(1);
                for (int i = 0; i < 400; i++)
                {
                    float x = (float)rnd.NextDouble() * s.width, y = (float)rnd.NextDouble() * s.height;
                    var a = s.at(c, x, y);
                    foreach (var (dx, dy) in new[] { (s.width, 0f), (0f, s.height) })
                    {
                        var b = s.at(c, x + dx, y + dy);
                        float diff = Mathf.Abs(a.c.r - b.c.r) + Mathf.Abs(a.c.g - b.c.g) + Mathf.Abs(a.c.b - b.c.b);
                        Assert.Less(diff, 0.03f, $"{d.name} does not repeat at ({x:0.###}, {y:0.###}) + ({dx}, {dy})");
                        Assert.AreEqual(a.h, b.h, 2e-4f, $"{d.name}: height does not repeat at ({x:0.###}, {y:0.###}) + ({dx}, {dy})");
                    }
                }
            }
        }

        [Test]
        public void RoofTiles_StandOut()
        {
            // half of a roof's surface leans enough to catch the light, not only its joints
            foreach (var (name, least) in new[] { ("Clay Roof Tiles", 30f), ("Metal Roof Tiles", 24f), ("Slate Roof", 7f) })
            {
                LibraryTextures.Bake(Library.Materials.First(d => d.name == name).surface, 3, out _, out _, out _, out var normal);
                var lean = normal.Where((n, i) => i % 101 == 0).Select(n => Mathf.Acos(Mathf.Clamp01(n.b / 127.5f - 1f)) * Mathf.Rad2Deg).OrderBy(a => a).ToList();
                Assert.Greater(lean[lean.Count / 2], least, name);
            }
        }

        [Test]
        public void AnOlderLibrary_IsOutOfDate()
        {
            Assert.IsFalse(Library.OutOfDate(Folder), "just made");
            var stamp = AssetImporter.GetAtPath(Folder + "/Materials/Glass.mat");
            string now = stamp.userData;
            stamp.userData = "";
            Assert.IsTrue(Library.OutOfDate(Folder), "made before there was a stamp");
            stamp.userData = now;
            Assert.IsFalse(Library.OutOfDate("Assets/__BBNoSuchLibrary"), "none to update");
        }

        [Test]
        public void Themes_HaveEveryMaterial()
        {
            foreach (var d in Library.Themes)
            {
                var t = Library.Theme(d.name, Folder);
                Assert.IsNotNull(t, d.name);
                foreach (var f in typeof(BuildingTheme).GetFields()) Assert.IsNotNull(f.GetValue(t) as Material, $"{d.name}: {f.Name}");
            }
        }

        [Test]
        public void House_IsBuiltInsideItsArea_AndFollowsItsFront()
        {
            HouseOps.LibraryFolder = Folder;
            try
            {
                var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
                var h = HouseOps.Create(new Vector3(50f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
                created.Add(h.gameObject);
                var b = h.GetComponent<Building>();
                Assert.AreEqual(2, b.GetLevels().Count);
                // the walls' outer faces (window sills and trims stand out of them)
                foreach (var w in b.GetComponentsInChildren<BuilderWall>())
                    foreach (var p in w.points.Select(p => w.transform.TransformPoint(new Vector3(p.position.x, 0f, p.position.y))))
                    {
                        Assert.LessOrEqual(Mathf.Abs(p.x - 50f), 5.5f - w.thickness * 0.5f + 1e-3f, w.name);
                        Assert.LessOrEqual(Mathf.Abs(p.z), 4.5f - w.thickness * 0.5f + 1e-3f, w.name);
                    }
                foreach (var t in BuilderSystem.PartTypes)
                    foreach (Component p in b.GetComponentsInChildren(t))
                        Assert.IsEmpty(BuilderSystem.Warnings(p), p.name);
                foreach (var o in b.GetComponentsInChildren<BuilderOpening>())
                    Assert.IsFalse(BuilderSystem.OpeningIssues.TryGetValue(o, out string why), $"{o.name}: {why}");
                Assert.AreEqual(1, b.GetComponentsInChildren<BuilderRoof>().Length, "one roof over the top rooms");
                var stairs = b.GetComponentInChildren<BuilderStairs>();
                Assert.IsNotNull(stairs);
                // the bottom step can be reached: there is room in front of it
                Vector3 before = stairs.transform.position - stairs.transform.forward * 0.8f;
                Assert.Less(Mathf.Abs(before.x - 50f), 5.3f, "room in front of the bottom step");
                Assert.Less(Mathf.Abs(before.z), 4.3f, "room in front of the bottom step");
                // the upper floor's edges go on with the walls round them, not a band of their own
                foreach (var f in b.GetLevels()[1].GetComponentsInChildren<BuilderFloor>())
                {
                    var mesh = f.GetComponent<MeshFilter>().sharedMesh;
                    var all = f.GetComponent<MeshRenderer>().sharedMaterials;
                    var used = Enumerable.Range(0, Mathf.Min(all.Length, mesh.subMeshCount)).Where(i => mesh.GetTriangles(i).Length > 0).Select(i => all[i]).ToList();
                    CollectionAssert.Contains(used, theme.wallOutside, f.transform.parent.name);
                    if (FloorHoles.Collect(f, 0.2f).Count == 0) // a stairwell's sides keep the floor's own edge
                        CollectionAssert.DoesNotContain(used, theme.floorEdge, f.name);
                }
                Assert.IsTrue(b.GetComponentsInChildren<BuilderRailing>().Any(r => r.name == "Stairwell Railing"));
                Assert.Less(b.GetComponentsInChildren<BuilderOpening>().Single(o => o.name == "Oak Front Door").transform.position.z, -4f);
                Assert.IsFalse(HouseOps.Edited(h));

                Undo.RecordObject(h, "Front");
                h.front = HouseSide.PlusX;
                HouseOps.Build(h);
                Assert.Greater(b.GetComponentsInChildren<BuilderOpening>().Single(o => o.name == "Oak Front Door").transform.position.x, 55f, "the door moved to the new front");
                b.GetComponentInChildren<BuilderRoom>().width += 1f;
                Assert.IsTrue(HouseOps.Edited(h), "a change by hand is noticed");
            }
            finally { HouseOps.LibraryFolder = Library.Folder; }
        }

        static readonly List<Vector2> LShape = new List<Vector2>
        {
            new Vector2(-7f, -5f), new Vector2(7f, -5f), new Vector2(7f, 0f), new Vector2(0f, 0f), new Vector2(0f, 5f), new Vector2(-7f, 5f),
        };

        [Test]
        public void HousePlan_OfAnL_FillsIt_AndEveryRoomOpensOntoTheHall()
        {
            foreach (bool storeys in new[] { false, true })
            {
                var poly = HouseOps.CentreLine(LShape, 0.2f);
                var plan = HouseOps.Plan(poly, 0.2f, storeys);
                Assert.IsNotNull(plan.spine, "a hall from the front door");
                Assert.Greater(plan.halls.Count, 1, "with a corridor into the other wing");
                Assert.GreaterOrEqual(plan.rooms.Count, 4);
                var all = plan.halls.Concat(plan.rooms).ToList();
                Assert.AreEqual(HouseOps.SignedArea(poly), all.Sum(a => a.W * a.H), 0.01f, "rooms and halls fill the house without overlapping");
                foreach (var r in plan.rooms)
                {
                    Assert.GreaterOrEqual(Mathf.Min(r.W, r.H), 2.5f, "no room too narrow");
                    Assert.IsTrue(plan.halls.Any(h => HouseOps.Shared(r, h, out _, out _, out float lo, out float hi) && hi - lo >= 1.2f), $"a room at {r.U:0.0}, {r.V:0.0} opens onto the hall");
                }
                foreach (var (a, b) in plan.links) Assert.IsTrue(HouseOps.Shared(a, b, out _, out _, out float lo, out float hi) && hi - lo >= 1f, "the hall's pieces join");
            }
        }

        [Test]
        public void LShapedHouse_IsBuiltWithoutAWarning_StairsInTheHall()
        {
            HouseOps.LibraryFolder = Folder;
            try
            {
                var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
                var h = HouseOps.Create(new Vector3(80f, 0f, 0f), LShape, 2, 0.2f, theme, HouseSide.MinusZ);
                created.Add(h.gameObject);
                var b = h.GetComponent<Building>();
                foreach (var t in BuilderSystem.PartTypes)
                    foreach (Component p in b.GetComponentsInChildren(t))
                        Assert.IsEmpty(BuilderSystem.Warnings(p), p.name);
                foreach (var o in b.GetComponentsInChildren<BuilderOpening>())
                    Assert.IsFalse(BuilderSystem.OpeningIssues.TryGetValue(o, out string why), $"{o.name}: {why}");
                Assert.AreEqual(1, b.GetComponentsInChildren<BuilderRoof>().Length, "one roof over the L");
                var stairs = b.GetComponentInChildren<BuilderStairs>();
                Assert.AreEqual("Hall", stairs.transform.parent.name, "the stairs go up from the hall");
                Assert.IsTrue(b.GetComponentsInChildren<BuilderRailing>().Any(r => r.name == "Stairwell Railing"));
                // the walls stay inside the L (none in its missing corner)
                foreach (var w in b.GetComponentsInChildren<BuilderWall>())
                    foreach (var p in w.points.Select(p => w.transform.TransformPoint(new Vector3(p.position.x, 0f, p.position.y)) - new Vector3(80f, 0f, 0f)))
                        Assert.IsFalse(p.x > 0.05f && p.z > 0.05f, $"{w.name} at {p}");
                Assert.Less(b.GetComponentsInChildren<BuilderOpening>().Single(o => o.name == "Oak Front Door").transform.position.z, -4.5f);

                // a corner moved: built again on the new outline
                var outline = new List<Vector2>(LShape);
                outline[3] = new Vector2(2f, 0f);
                outline[4] = new Vector2(2f, 5f);
                Assert.IsNull(HouseOps.Problem(outline));
                HouseOps.SetOutline(h, outline);
                HouseOps.Build(h);
                Assert.AreEqual(1, b.GetComponentsInChildren<BuilderRoof>().Length);
                Assert.IsNotNull(HouseOps.Problem(new List<Vector2> { Vector2.zero, new Vector2(4f, 1f), new Vector2(4f, 4f), new Vector2(0f, 4f) }), "corners must be square");
            }
            finally { HouseOps.LibraryFolder = Library.Folder; }
        }

        [Test]
        public void ANewHouse_BuildsItself_NotTheOthers()
        {
            HouseOps.LibraryFolder = Folder;
            try
            {
                var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
                int before = BuilderSystem.Revision;
                created.Add(HouseOps.Create(new Vector3(120f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ).gameObject);
                int first = BuilderSystem.Revision - before;
                before = BuilderSystem.Revision;
                created.Add(HouseOps.Create(new Vector3(140f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ).gameObject);
                int second = BuilderSystem.Revision - before;
                Assert.LessOrEqual(second, first + 2, "the second house's meshes only, not the first's again");
            }
            finally { HouseOps.LibraryFolder = Library.Folder; }
        }

        [Test]
        public void SampleHouse_IsBuiltWithoutAWarning()
        {
            var b = SampleHouse.Build(Folder);
            created.Add(b.gameObject);
            foreach (var t in BuilderSystem.PartTypes)
                foreach (Component p in b.GetComponentsInChildren(t))
                {
                    Assert.IsEmpty(BuilderSystem.Warnings(p), p.name);
                    Assert.IsEmpty(BakeChecks.Part(p).ConvertAll(i => i.ToString()), "its mesh is clean");
                }
            foreach (var o in b.GetComponentsInChildren<BuilderOpening>())
                Assert.IsFalse(BuilderSystem.OpeningIssues.TryGetValue(o, out string why), $"{o.name}: {why}");
            var roof = b.GetComponentInChildren<BuilderRoof>();
            Assert.AreEqual(RoofType.Gable, RoofMesher.Build(new MeshBuilder(), BuilderSystem.Describe(roof)).built);
            foreach (var level in b.GetLevels()) Assert.AreEqual(3, RoomOps.FindRooms(level).Count, level.name + "'s rooms");
            Assert.IsEmpty(b.GetComponentsInChildren<MeshRenderer>().Where(r => r.sharedMaterials.Any(m => m == null)).Select(r => r.name), "every part has its materials");
        }

        [Test]
        public void Glass_IsSeeThrough()
        {
            var g = Mat("Glass");
            Assert.Less(g.GetColor(g.HasProperty("_BaseColor") ? "_BaseColor" : "_Color").a, 0.5f);
            if (g.HasProperty("_Surface") || g.HasProperty("_Mode")) Assert.GreaterOrEqual(g.renderQueue, 3000);
        }

        [Test]
        public void EveryOpening_HasAStyleAndAPrefab()
        {
            foreach (var d in Library.Openings)
            {
                var s = Library.Style(d.name, Folder);
                Assert.IsNotNull(s, d.name);
                var p = Library.Prefab(d.name, Folder);
                Assert.IsNotNull(p, d.name);
                var o = p.GetComponent<BuilderOpening>();
                Assert.IsNotNull(o, d.name);
                Assert.AreEqual(s.kind, o.kind, d.name);
                Assert.AreEqual(s.width, o.width, 1e-5f, d.name);
                Assert.AreEqual(s.model == StyleModel.Generated, p.GetComponent<BuilderOpeningModel>() != null, d.name);
                if (s.trim) Assert.IsNotNull(o.trimMaterial, d.name);
            }
        }

        [Test]
        public void DroppedPrefab_BecomesTheWallsOpening()
        {
            var b = LevelOps.CreateBuilding("Library Test", Vector3.zero);
            created.Add(b.gameObject);
            var g = b.GetLevels()[0];
            g.height = 3f;
            LevelOps.Restack(b);
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(6, 0)) }, false, g.transform, 0.25f);
            BuilderSystem.Refresh(w, true);
            int whole = w.GetComponent<MeshFilter>().sharedMesh.triangles.Length;

            var prefab = Library.Prefab("Casement Window", Folder);
            Assert.IsTrue(PlaceOpeningsTool.PickWall(new Ray(new Vector3(3f, 1.5f, -5f), Vector3.forward), out var hover));
            var go = OpeningDrop.Place(prefab, hover);
            Assert.AreSame(w.transform, go.transform.parent);
            var o = go.GetComponent<BuilderOpening>();
            Assert.AreSame(w, o.Wall);
            BuilderSystem.Refresh(w, true);
            Assert.AreNotEqual(whole, w.GetComponent<MeshFilter>().sharedMesh.triangles.Length, "the window cuts the wall");
            var spec = BuilderSystem.OpeningSpecOf(o, w, BuilderSystem.Describe(w));
            Assert.AreEqual(o.placeHeight, spec.v0 - BuilderSystem.Describe(w).Bottom, 1e-3f, "at its place height");
            Assert.AreEqual(3f, (spec.s0 + spec.s1) * 0.5f, 0.05f, "where it was dropped");
            Assert.IsNotNull(go.GetComponent<MeshFilter>().sharedMesh, "its window model is built");
        }

        [Test]
        public void Icon_IsRendered()
        {
            LibraryIcons.Render(Folder, "Casement Window", Library.Prefab("Casement Window", Folder));
            AssetDatabase.Refresh();
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/Icons/Casement Window.png");
            Assert.IsNotNull(icon);
            Assert.AreEqual(LibraryIcons.Width, icon.width);
        }
    }
}
