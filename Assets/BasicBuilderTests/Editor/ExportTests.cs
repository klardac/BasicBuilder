using System.Collections.Generic;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Bake clean-up, sharing and combining, OBJ export, copying and moving levels, preset export, own materials, align, Select Similar.</summary>
    public class ExportTests
    {
        const string Temp = "Assets/__BBExportTest";
        Building b;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Export Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.AddLevel(b, true);
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
            AssetDatabase.DeleteAsset(Temp);
        }

        BuildingLevel L(int i) => b.GetLevels()[i];

        BuilderWall Wall(BuildingLevel l, params Vector2[] pts) =>
            PartOps.CreateWall(pts.Select(p => new PlanPoint(p)).ToList(), pts.Length > 2, l.transform, 0.2f);

        static int Tris(GameObject root) => root.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null).Sum(f => f.sharedMesh.triangles.Length / 3);

        // ------------------------------------------------------------------ bake

        [Test]
        public void Bake_RemovesTheEmptyOpeningAndHoleObjects()
        {
            var w = Wall(L(0), new Vector2(0, 0), new Vector2(6, 0));
            var plain = new GameObject("Plain Window");
            plain.transform.SetParent(w.transform, false);
            plain.transform.localPosition = new Vector3(1.5f, 1f, 0f);
            plain.AddComponent<BuilderOpening>();
            var withModel = new GameObject("Window With Model");
            withModel.transform.SetParent(w.transform, false);
            withModel.transform.localPosition = new Vector3(4.5f, 1f, 0f);
            OpeningOps.AddModel(withModel.AddComponent<BuilderOpening>());
            var f = PartOps.CreateFloor(new[] { new PlanPoint(new Vector2(0, 1)), new PlanPoint(new Vector2(6, 1)), new PlanPoint(new Vector2(6, 5)), new PlanPoint(new Vector2(0, 5)) }, L(0).transform);
            var hole = PartOps.AddFloorHole(f);
            hole.transform.localPosition = new Vector3(3f, 0f, 3f);
            BuilderSystem.RefreshAll();
            var holeGo = hole.gameObject;
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Assert.IsTrue(plain == null, "an opening without a model leaves nothing behind");
            Assert.IsTrue(holeGo == null, "nor does a floor hole");
            Assert.IsTrue(withModel != null && withModel.GetComponent<MeshRenderer>() != null, "a window model stays, baked");
        }

        [Test]
        public void Bake_LeavesNoArrayOrMirroredOpeningsBehind()
        {
            var w = Wall(L(0), new Vector2(0, 0), new Vector2(12, 0));
            GameObject Window(float x, bool model)
            {
                var go = new GameObject(model ? "Window With Model" : "Plain Window");
                go.transform.SetParent(w.transform, false);
                go.transform.localPosition = new Vector3(x, 1f, 0f);
                var o = go.AddComponent<BuilderOpening>();
                o.width = 0.8f;
                if (model) OpeningOps.AddModel(o);
                return go;
            }
            var plain = Window(1f, false);
            var a = ArrayOps.Add(plain);
            a.count = 3;
            a.spacing = 1.5f;
            var withModel = Window(7f, true);
            var b2 = ArrayOps.Add(withModel);
            b2.count = 2;
            b2.spacing = 1.5f;
            BuilderSystem.RefreshAll();
            var mirrored = MirrorOps.Mirror(new[] { plain }, new Vector3(6f, 0f, 0f), Vector3.right, true);
            BuilderSystem.RefreshAll();
            Assert.GreaterOrEqual(w.GetComponentsInChildren<BuilderArrayCopy>().Length, 3, "the arrays made their copies");

            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Assert.IsEmpty(b.GetComponentsInChildren<BuilderArray>(true), "no array is left");
            Assert.IsEmpty(b.GetComponentsInChildren<BuilderArrayCopy>(true), "no copy marker is left");
            Assert.IsEmpty(b.GetComponentsInChildren<BuilderOpening>(true), "no opening is left");
            Assert.IsTrue(plain == null && mirrored.All(m => m == null), "openings without a model leave nothing behind, copies and mirrors included");
            Assert.AreEqual(2, b.GetComponentsInChildren<MeshRenderer>(true).Count(r => r.name.StartsWith("Window With Model")), "both window models stay, baked");
        }

        [Test]
        public void Bake_SharesTheMeshOfIdenticalWindows()
        {
            var w = Wall(L(0), new Vector2(0, 0), new Vector2(12, 0));
            var go = new GameObject("Window With Model");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(1.5f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 0.8f;
            OpeningOps.AddModel(o);
            var a = ArrayOps.Add(go);
            a.count = 3;
            a.spacing = 2f;
            BuilderSystem.RefreshAll();
            var wall = w.gameObject; // the bake takes the wall component off

            var report = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { removeHiddenFaces = false });
            var meshes = b.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Window With Model")).Select(f => f.sharedMesh).ToList();
            Assert.AreEqual(3, meshes.Count, "three windows baked");
            Assert.AreEqual(1, meshes.Distinct().Count(), "they share one mesh");
            Assert.GreaterOrEqual(report.sharedMeshes, 2);
            Assert.AreNotEqual(wall.GetComponent<MeshFilter>().sharedMesh, meshes[0], "the wall keeps its own");
        }

        [Test]
        public void SelectSimilar_BySizeOrByEverySetting()
        {
            var square = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Plain, L(0).transform, new Vector3(0f, 0f, 0f));
            var round = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Plain, L(0).transform, new Vector3(2f, 0f, 0f));
            var wide = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Plain, L(0).transform, new Vector3(4f, 0f, 0f));
            round.width = square.width;
            wide.width = square.width + 0.1f;
            CollectionAssert.AreEquivalent(new Component[] { square, round }, SelectSimilar.Same(square, true), "same size: the round one too");
            CollectionAssert.AreEquivalent(new Component[] { square }, SelectSimilar.Same(square, false), "same settings: not the round one");
        }

        [Test]
        public void Bake_CombinesPerLevel_KeepingEveryTriangle()
        {
            Wall(L(0), new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4));
            PartOps.CreateFloor(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(6, 0)), new PlanPoint(new Vector2(6, 4)), new PlanPoint(new Vector2(0, 4)) }, L(0).transform);
            Wall(L(1), new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4));
            BuilderSystem.RefreshAll();
            int tris = Tris(b.gameObject);
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = CombineMode.ByLevel });
            Assert.AreEqual(tris, Tris(b.gameObject), "no triangle lost or doubled");
            foreach (var l in b.GetLevels())
            {
                var rs = l.GetComponentsInChildren<MeshRenderer>();
                Assert.AreEqual(1, rs.Length, $"{l.name}: one object");
                var mf = rs[0].GetComponent<MeshFilter>();
                Assert.AreEqual(rs[0].sharedMaterials.Distinct().Count(), mf.sharedMesh.subMeshCount, "a submesh per material");
                Assert.AreEqual(rs[0].sharedMaterials.Length, rs[0].sharedMaterials.Distinct().Count());
            }
        }

        [Test]
        public void Bake_CombinesPerMaterial()
        {
            var a = Mat("A"); var c = Mat("B");
            var w1 = Wall(L(0), new Vector2(0, 0), new Vector2(6, 0));
            var w2 = Wall(L(0), new Vector2(0, 3), new Vector2(6, 3));
            foreach (var w in new[] { w1, w2 }) { w.frontMaterial = w.backMaterial = a; w.edgeMaterial = w.jambMaterial = c; }
            BuilderSystem.RefreshAll();
            int tris = Tris(b.gameObject);
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = CombineMode.ByMaterial });
            var rs = b.GetComponentsInChildren<MeshRenderer>();
            Assert.AreEqual(2, rs.Length, "one object per material");
            Assert.IsTrue(rs.All(r => r.sharedMaterials.Length == 1));
            Assert.AreEqual(tris, Tris(b.gameObject));
        }

        [Test]
        public void Bake_CombinesPerMaterial_WithADoorWhoseLeafIsApart()
        {
            var w = Wall(L(0), new Vector2(0, 0), new Vector2(6, 0));
            var go = new GameObject("Door");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(3f, 0f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = 1f; o.height = 2.1f;
            var m = OpeningOps.AddModel(o);
            m.frameMaterial = Mat("Frame"); m.leafMaterial = Mat("Leaf"); // only the leaf uses it: an empty slot of the model
            BuilderSystem.RefreshAll();
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = CombineMode.ByMaterial });
            Assert.IsTrue(b.GetComponentsInChildren<MeshFilter>().All(mf => mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0), "no empty meshes");
        }

        [Test]
        public void Bake_CombinesPerRoom_WallsInTheShell()
        {
            Wall(L(0), new Vector2(0, 0), new Vector2(8, 0), new Vector2(8, 4), new Vector2(0, 4));
            Wall(L(0), new Vector2(4, 0), new Vector2(4, 4));
            RoomOps.AddFloors(L(0));
            BuilderSystem.RefreshAll();
            int tris = Tris(b.gameObject);
            // the combine alone keeps every triangle (the T joint's hidden wall ends would go otherwise)
            BakeOps.Bake(new[] { L(0).gameObject }, new BakeOptions { combine = CombineMode.ByRoom, removeHiddenFaces = false });
            var names = L(0).GetComponentsInChildren<MeshRenderer>().Select(r => r.name).ToList();
            Assert.AreEqual(3, names.Count, string.Join(", ", names));
            Assert.AreEqual(2, names.Count(n => n.Contains("Room")), "a floor per room");
            Assert.AreEqual(1, names.Count(n => n.Contains("Shell")), "the walls together");
            Assert.AreEqual(tris, Tris(b.gameObject));
        }

        Material Mat(string name)
        {
            var m = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            created.Add(m);
            return m;
        }

        // ------------------------------------------------------------------ OBJ

        [Test]
        public void Obj_HasEveryVertex_AndQuadsAsQuads()
        {
            var w = Wall(L(0), new Vector2(0, 0), new Vector2(6, 0));
            BuilderSystem.Refresh(w, true);
            var mesh = w.GetComponent<MeshFilter>().sharedMesh;
            string dir = Path.Combine(Path.GetTempPath(), "bb_obj_test");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "wall.obj");
            Assert.AreEqual(1, ExportOps.WriteObj(path, new[] { w.gameObject }));
            var lines = File.ReadAllLines(path);
            Assert.AreEqual(mesh.vertexCount, lines.Count(l => l.StartsWith("v ")));
            Assert.AreEqual(mesh.vertexCount, lines.Count(l => l.StartsWith("vn ")));
            Assert.AreEqual(mesh.subMeshCount, lines.Count(l => l.StartsWith("usemtl ")));
            var faces = lines.Where(l => l.StartsWith("f ")).Select(l => l.Split(' ').Length - 1).ToList();
            Assert.AreEqual(mesh.triangles.Length / 3, faces.Sum(n => n - 2), "every triangle is in a face");
            Assert.Greater(faces.Count(n => n == 4), faces.Count / 2, "mostly quads");
            Assert.IsTrue(File.Exists(Path.Combine(dir, "wall.mtl")));
            // mirrored for OBJ's right-handed axes: x is negated
            Assert.IsTrue(lines.Where(l => l.StartsWith("v ")).All(l => float.Parse(l.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture) <= 1e-4f));
            Directory.Delete(dir, true);
        }

        // ------------------------------------------------------------------ levels

        [Test]
        public void DuplicateLevel_CopiesItAbove_AndMoveLevelSwaps()
        {
            var g = L(0);
            var u = L(1);
            Wall(g, new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4));
            BuilderSystem.RefreshAll();
            var gMesh = g.GetComponentInChildren<BuilderWall>().GetComponent<MeshFilter>().sharedMesh;
            var copy = LevelOps.DuplicateLevel(g);
            BuilderSystem.RefreshAll();
            var levels = b.GetLevels();
            Assert.AreEqual(3, levels.Count);
            Assert.AreSame(copy, levels[1], "right above");
            Assert.AreEqual(2, u.index, "the level above moved up");
            Assert.AreEqual(3f, copy.elevation, 1e-4f);
            Assert.AreEqual(6f, u.elevation, 1e-4f);
            var copyWall = copy.GetComponentInChildren<BuilderWall>();
            Assert.IsNotNull(copyWall);
            Assert.AreSame(gMesh, copyWall.GetComponent<MeshFilter>().sharedMesh, "the same wall: one mesh until one changes");
            var points = gMesh.vertices;
            copyWall.thickness = 0.3f;
            BuilderSystem.RefreshAll();
            Assert.AreNotSame(gMesh, copyWall.GetComponent<MeshFilter>().sharedMesh, "the changed copy has its own mesh");
            Assert.AreSame(gMesh, g.GetComponentInChildren<BuilderWall>().GetComponent<MeshFilter>().sharedMesh, "the original is untouched");
            CollectionAssert.AreEqual(points, gMesh.vertices);

            LevelOps.MoveLevel(copy, 1);
            levels = b.GetLevels();
            Assert.AreSame(copy, levels[2]);
            Assert.AreSame(u, levels[1]);
            Assert.AreEqual(6f, copy.elevation, 1e-4f, "the copy is on top now");
        }

        // ------------------------------------------------------------------ presets, materials, align

        [Test]
        public void Presets_ExportToAPackage()
        {
            UvTestScene.EnsureFolder(Temp);
            var w = Wall(L(0), new Vector2(0, 0), new Vector2(6, 0));
            AssetDatabase.CreateAsset(new Preset(w), Temp + "/Test Wall.preset");
            string file = Path.Combine(Path.GetTempPath(), "bb_presets_test.unitypackage");
            if (File.Exists(file)) File.Delete(file);
            PresetOps.Export(file);
            Assert.IsTrue(File.Exists(file));
            Assert.Greater(new FileInfo(file).Length, 100);
            File.Delete(file);
        }

        [Test]
        public void MaterialFromTexture_FindsItsNormalMap()
        {
            UvTestScene.EnsureFolder(Temp);
            void Png(string name, Color c)
            {
                var t = new Texture2D(8, 8);
                t.SetPixels(Enumerable.Repeat(c, 64).ToArray());
                File.WriteAllBytes($"{Temp}/{name}.png", t.EncodeToPNG());
                Object.DestroyImmediate(t);
            }
            Png("Tiles", Color.gray);
            Png("Tiles_Normal", new Color(0.5f, 0.5f, 1f));
            AssetDatabase.Refresh();
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(Temp + "/Tiles.png");
            var m = Library.MaterialFromTexture(albedo, Temp + "/Mine");
            Assert.AreSame(albedo, m.mainTexture);
            string bump = m.HasProperty("_BumpMap") ? "_BumpMap" : "_NormalMap";
            if (m.HasProperty(bump)) Assert.AreEqual("Tiles_Normal", m.GetTexture(bump).name);
            Assert.AreEqual(TextureImporterType.NormalMap, ((TextureImporter)AssetImporter.GetAtPath(Temp + "/Tiles_Normal.png")).textureType);
            CollectionAssert.Contains(Library.MyMaterials(Temp + "/Mine"), m);
        }

        [Test]
        public void AlignAndDistribute_ByPivots()
        {
            var ts = new[] { new Vector3(0, 0, 1), new Vector3(5, 0, 0), new Vector3(1, 0, 3) }.Select(p =>
            {
                var go = new GameObject("Part");
                created.Add(go);
                go.transform.position = p;
                return go.transform;
            }).ToArray();
            AlignOps.Align(ts, 2, -1);
            Assert.IsTrue(ts.All(t => Mathf.Abs(t.position.z) < 1e-5f), "all at the lowest Z");
            AlignOps.Distribute(ts, 0);
            var xs = ts.Select(t => t.position.x).OrderBy(x => x).ToArray();
            Assert.AreEqual(new[] { 0f, 2.5f, 5f }, xs, "even gaps between the first and the last");
        }
    }
}
