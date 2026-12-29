using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A4.4: lightmap UVs, Bake (and its Undo), the player build's copies, nothing saved in the scene.</summary>
    public class PlanBakeTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        const string Folder = "Assets/BB3BakeTest";
        string scenePath;

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            if (scenePath != null) { AssetDatabase.DeleteAsset(scenePath); scenePath = null; }
        }

        BuildingData House(bool roof = true)
        {
            var d = DirectEdit.CreateSample();
            made.Add(d.gameObject);
            d.transform.position = Vector3.zero;
            if (roof) PlanEdits.Edit(d, "Roof", p => !BuildingPlanOps.AddRoofOn(p, p.walls[0].id).IsNone);
            PlanMeshes.Build(d);
            Undo.ClearAll();
            return d;
        }

        [Test]
        public void ABuildingInBakedLighting_GetsLightmapUVs_AndNoOtherDoes()
        {
            var lit = House();
            var plain = House();
            plain.transform.position = new Vector3(30f, 0f, 0f);
            Assert.AreSame(lit.GetComponent<MeshFilter>().sharedMesh, plain.GetComponent<MeshFilter>().sharedMesh);
            GameObjectUtility.SetStaticEditorFlags(lit.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
            lit.Changed();
            PlanMeshes.Build(lit);
            var m = lit.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(m.vertexCount, m.uv2.Length, "lightmap UVs");
            Assert.AreEqual(0, plain.GetComponent<MeshFilter>().sharedMesh.uv2.Length, "none for the other");
            Assert.AreNotSame(m, plain.GetComponent<MeshFilter>().sharedMesh);

            // none while it is dragged
            var drag = new PlanDrag(lit, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, corner = -1, opening = -1, local = new Vector3(0f, 1f, -3f) });
            drag.Move(new Vector2(-0.3f, 0f), true);
            drag.Show();
            Assert.AreEqual(0, lit.GetComponent<MeshFilter>().sharedMesh.uv2.Length, "no UV2 during a drag");
            drag.Commit();
            Assert.Greater(lit.GetComponent<MeshFilter>().sharedMesh.uv2.Length, 0, "again on release");
        }

        [Test]
        public void ABakeTooBigForTheUndoHistory_IsRefused_AndChangesNothing()
        {
            var a = House();
            var b = House();
            b.transform.position = new Vector3(30f, 0f, 0f);
            int was = PlanBake.UndoBudget;
            try
            {
                int one = PlanBake.UndoCost(new[] { a }, BakeMode.Copy);
                Assert.AreEqual(one * 2, PlanBake.UndoCost(new[] { a }, BakeMode.InPlace), "in place: the building and its baked object");
                PlanBake.UndoBudget = one * 2; // both fit as copies, not in place
                int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                Assert.AreEqual(0, PlanBake.Bake(new[] { a, b }, BakeMode.InPlace, BakeUv2.Disabled, Folder).Count);
                StringAssert.Contains("too big for one Undo", BuilderToolRouter.LastRefusal);
                StringAssert.Contains("As Copy", BuilderToolRouter.LastRefusal, "As Copy offered: it fits");
                Assert.IsTrue(a != null && b != null && a.gameObject.activeSelf && b.gameObject.activeSelf, "nothing changed");
                Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
                Assert.IsFalse(AssetDatabase.IsValidFolder(Folder), "nothing saved");
                var copies = PlanBake.Bake(new[] { a, b }, BakeMode.Copy, BakeUv2.Disabled, Folder);
                made.AddRange(copies);
                Assert.AreEqual(2, copies.Count, "as copies they fit");
                PlanBake.UndoBudget = one; // now not as copies either
                Assert.AreEqual(0, PlanBake.Bake(new[] { a, b }, BakeMode.Copy, BakeUv2.Disabled, Folder).Count);
                StringAssert.Contains("smaller selections", BuilderToolRouter.LastRefusal);
                StringAssert.DoesNotContain("As Copy", BuilderToolRouter.LastRefusal);
            }
            finally { PlanBake.UndoBudget = was; }
        }

        [Test]
        public void BakeLightmapUVs_Auto_OnlyForBakedLighting_Always_Every_Disabled_None()
        {
            var lit = House();
            var plain = House();
            plain.transform.position = new Vector3(30f, 0f, 0f);
            GameObjectUtility.SetStaticEditorFlags(lit.gameObject, StaticEditorFlags.ContributeGI);
            lit.Changed();
            PlanMeshes.Build(lit);
            bool was = BuilderSettings.instance.lightmapUvs;
            try
            {
                int Uv2(GameObject g) => g.GetComponent<MeshFilter>().sharedMesh.uv2.Length;
                BuilderSettings.instance.lightmapUvs = true;
                var auto = PlanBake.Bake(new[] { lit, plain }, BakeMode.Copy, BakeUv2.Auto, Folder);
                made.AddRange(auto);
                Assert.Greater(Uv2(auto[0]), 0, "Auto: the one in baked lighting");
                Assert.AreEqual(0, Uv2(auto[1]), "Auto: none for the other");
                var always = PlanBake.Bake(new[] { plain }, BakeMode.Copy, BakeUv2.Always, Folder);
                made.AddRange(always);
                Assert.AreEqual(always[0].GetComponent<MeshFilter>().sharedMesh.vertexCount, Uv2(always[0]), "Always: every one");
                var none = PlanBake.Bake(new[] { plain }, BakeMode.Copy, BakeUv2.Disabled, Folder);
                made.AddRange(none);
                Assert.AreEqual(0, Uv2(none[0]), "Disabled: none made");
                var kept = PlanBake.Bake(new[] { lit }, BakeMode.Copy, BakeUv2.Disabled, Folder);
                made.AddRange(kept);
                Assert.Greater(Uv2(kept[0]), 0, "a mesh's own lightmap UVs are kept");
                BuilderSettings.instance.lightmapUvs = false;
                var off = PlanBake.Bake(new[] { plain }, BakeMode.Copy, BakeUv2.Auto, Folder);
                made.AddRange(off);
                Assert.AreEqual(0, Uv2(off[0]), "Auto with Lightmap UVs off: none");
            }
            finally { BuilderSettings.instance.lightmapUvs = was; }
        }

        [Test]
        public void BakeInPlace_MakesThePlainObjectInItsPlace_AndUndoRedoUndo_LosesNothing()
        {
            var d = House();
            var picture = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(picture);
            picture.transform.position = new Vector3(0.2f, 1.6f, -3.15f);
            Anchors.Attach(picture, d, d.Plan.walls[0].corners[0].edge, false);
            Undo.ClearAll();
            var bounds = d.GetComponent<MeshRenderer>().bounds;
            var mats = d.GetComponent<MeshRenderer>().sharedMaterials;

            int id = d.gameObject.GetInstanceID();
            string name = d.name;
            var baked = PlanBake.Bake(new[] { d }, BakeMode.InPlace, BakeUv2.Always, Folder)[0];
            Assert.IsNotNull(baked);
            made.Add(baked);
            void Baked()
            {
                Assert.IsTrue(d == null, "the building made its baked object");
                Assert.AreEqual(name, baked.name, "in its place, by its name");
                var mesh = baked.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsTrue(AssetDatabase.Contains(mesh), "its mesh is an asset");
                Assert.AreEqual(mesh.vertexCount, mesh.uv2.Length, "with lightmap UVs");
                Assert.IsNull(baked.GetComponentInChildren<BuildingData>(), "a plain object");
                Assert.IsNull(baked.GetComponentInChildren<BuildingColliders>());
                CollectionAssert.AreEqual(mats, baked.GetComponent<MeshRenderer>().sharedMaterials);
                Assert.AreEqual(bounds.center, baked.GetComponent<MeshRenderer>().bounds.center);
                var colliders = baked.GetComponentsInChildren<Collider>();
                Assert.That(colliders.Length, Is.GreaterThan(10));
                foreach (var mc in baked.GetComponentsInChildren<MeshCollider>()) Assert.IsTrue(AssetDatabase.Contains(mc.sharedMesh), "collider meshes saved too");
                Assert.AreEqual(baked.transform, picture.transform.parent.parent, "the anchored picture goes with it");
            }
            Baked();

            Undo.PerformUndo();
            d = ((GameObject)EditorUtility.InstanceIDToObject(id)).GetComponent<BuildingData>();
            made.Add(d.gameObject);
            Assert.IsTrue(d.gameObject.activeSelf, "Undo: the building is back");
            Assert.IsTrue(baked == null, "and the baked object gone");
            Assert.AreEqual(d.transform, picture.transform.parent.parent, "the picture back on it");

            Undo.PerformRedo();
            baked = System.Array.Find(Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None), m => m.name == name && m.GetComponent<BuildingData>() == null)?.gameObject;
            Assert.IsNotNull(baked, "Redo");
            made.Add(baked);
            Baked();

            Undo.PerformUndo();
            d = ((GameObject)EditorUtility.InstanceIDToObject(id)).GetComponent<BuildingData>();
            Assert.IsTrue(d.gameObject.activeSelf);
            Assert.AreEqual(d.transform, picture.transform.parent.parent);
            Assert.IsTrue(d.Usable);
            PlanMeshes.Build(d);
            Assert.IsNotNull(d.GetComponent<MeshFilter>().sharedMesh, "made again");
        }

        [Test]
        public void BakeAsCopy_KeepsTheBuilding_CopiesItsAnchoredObjects_TwoHousesShareOneMesh()
        {
            var d = House();
            var e = House();
            e.transform.position = new Vector3(30f, 0f, 0f);
            Assume.That(e.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(d.GetComponent<MeshFilter>().sharedMesh));
            var picture = GameObject.CreatePrimitive(PrimitiveType.Cube);
            picture.name = "Picture";
            made.Add(picture);
            picture.transform.position = new Vector3(0.2f, 1.6f, -3.15f);
            Anchors.Attach(picture, d, d.Plan.walls[0].corners[0].edge, false);
            Undo.ClearAll();
            var baked = PlanBake.Bake(new[] { d, e }, BakeMode.Copy, Folder);
            Assert.AreEqual(2, baked.Count);
            made.AddRange(baked);
            Assert.IsTrue(d.gameObject.activeSelf && e.gameObject.activeSelf, "the buildings as they were");
            Assert.AreEqual(d.name + " (baked)", baked[0].name);
            Assert.AreEqual(d.transform, picture.transform.parent.parent, "the picture stays on the building");
            var copy = baked[0].transform.Find("Anchors/Picture");
            Assert.IsNotNull(copy, "a copy on the baked one");
            Assert.IsNull(copy.GetComponent<BuildingAnchor>(), "no link to the building");
            Assert.Less((copy.position - picture.transform.position).magnitude, 1e-4f);
            var m0 = baked[0].GetComponent<MeshFilter>().sharedMesh;
            Assert.IsTrue(AssetDatabase.Contains(m0));
            Assert.AreSame(m0, baked[1].GetComponent<MeshFilter>().sharedMesh, "the mesh they share: one asset");
            Assert.IsNull(baked[0].GetComponentInChildren<BuildingData>());
            Undo.PerformUndo();
            Assert.IsTrue(baked[0] == null && baked[1] == null, "one Undo step");
            Assert.IsTrue(d.gameObject.activeSelf);
            Undo.PerformRedo();
            Assert.IsNotNull(GameObject.Find(d.name + " (baked)"), "Redo");
            foreach (var g in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (g.name.EndsWith(" (baked)")) made.Add(g.gameObject);
        }

        [Test]
        public void ABakedBuilding_HasItsInteractiveDoors_AndItsArrayCells()
        {
            var d = House(false);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1.2f, up = 1f };
            var door = PlanOpeningPlace.Place(h, OpeningKind.Door, 1.2f, 0.9f, 2.1f, 0f, o =>
            {
                o.fill = OpeningFill.Generated;
                o.model = PlanOpeningModel.For(OpeningKind.Door);
                o.model.doorMode = DoorMode.Interactive;
                return o;
            });
            Assume.That(door.IsNone, Is.False);
            Assert.IsTrue(PlanFields.Commit(d, "Columns", q =>
            {
                var col = BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(-8f, 0f), new PlanColumn());
                BuildingPlanOps.AddArray(q, new[] { col }, 300, new Vector3(-0.5f, 0f, 0f));
            }));
            PlanMeshes.Build(d);
            Assume.That(d.transform.Find(PlanDoors.Holder), Is.Not.Null);
            var cells = d.transform.Find(PlanMeshes.ArraysHolder);
            var baked = PlanBake.Bake(d, Folder);
            made.Add(baked);
            var leaves = baked.transform.Find(PlanDoors.Holder);
            Assert.IsNotNull(leaves, "its Interactive doors");
            var bd = leaves.GetComponentInChildren<BuilderDoor>(true);
            Assert.IsNotNull(bd, "they turn in a Player");
            foreach (var mf in leaves.GetComponentsInChildren<MeshFilter>(true)) Assert.IsTrue(AssetDatabase.Contains(mf.sharedMesh), "their meshes saved");
            Assert.IsNotNull(cells, "300 columns: a big array, in cells");
            var bc = baked.transform.Find(PlanMeshes.ArraysHolder);
            Assert.IsNotNull(bc, "its array cells");
            Assert.Greater(bc.GetComponentsInChildren<MeshFilter>(true).Length, 0);
            foreach (var mf in bc.GetComponentsInChildren<MeshFilter>(true)) Assert.IsTrue(AssetDatabase.Contains(mf.sharedMesh));
            foreach (var t in baked.GetComponentsInChildren<Transform>(true)) Assert.AreNotEqual("EditorOnly", t.tag);
        }

        [Test]
        public void APlayerBuildsSceneCopy_KeepsOneMeshPerKind_AndTheOpenSceneKeepsNone()
        {
            var a = House();
            var b = House();
            b.transform.position = new Vector3(30f, 0f, 0f);
            Assert.AreEqual(HideFlags.HideAndDontSave, a.GetComponent<MeshFilter>().sharedMesh.hideFlags, "the editor's meshes are never saved");
            Assert.AreEqual(2, PlanBake.Prepare(a.gameObject.scene));
            var mesh = a.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(HideFlags.None, mesh.hideFlags, "the copy goes into the built scene");
            Assert.AreSame(mesh, b.GetComponent<MeshFilter>().sharedMesh, "one for both houses");
            foreach (var mc in a.GetComponentsInChildren<MeshCollider>()) Assert.AreEqual(HideFlags.None, mc.sharedMesh.hideFlags);
        }

        [Test]
        public void ASavedScene_HoldsNoMesh_AndItsBuildingsAreMadeAgainWhenOpened()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = DirectEdit.CreateSample();
            PlanEdits.Edit(d, "Roof", p => !BuildingPlanOps.AddRoofOn(p, p.walls[0].id).IsNone);
            PlanMeshes.Build(d);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            scenePath = AssetDatabase.GenerateUniqueAssetPath("Assets/PlanBakeTest_" + System.Guid.NewGuid().ToString("N") + ".unity");
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, scenePath));
            Assert.IsFalse(File.ReadAllText(scenePath).Contains("m_VertexData"), "no mesh in the scene file");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var back = scene.GetRootGameObjects()[0].GetComponent<BuildingData>();
            PlanMeshes.Build(back);
            Assert.AreEqual(vertices, back.GetComponent<MeshFilter>().sharedMesh.vertexCount, "made again from the plan");
            foreach (var mc in back.GetComponentsInChildren<MeshCollider>()) Assert.IsNotNull(mc.sharedMesh, "and its collider meshes");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // nothing of it left for the next tests
        }
    }

    /// <summary>A4.4 player build (run by name, minutes): a scene with a 3.0 house built for Windows and run; the probe's report is checked.</summary>
    [Explicit]
    public class PlanPlayerBuild
    {
        [Test]
        public void ABuiltPlayer_HasTheBuildingsMeshesCollidersAndAnchors()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var d = DirectEdit.CreateSample();
            PlanEdits.Edit(d, "Roof", p => !BuildingPlanOps.AddRoofOn(p, p.walls[0].id).IsNone);
            PlanMeshes.Build(d);
            var picture = GameObject.CreatePrimitive(PrimitiveType.Cube);
            picture.name = "Picture";
            picture.transform.localScale = new Vector3(0.6f, 0.4f, 0.02f);
            picture.transform.position = new Vector3(0.2f, 1.6f, -3.11f);
            Anchors.Attach(picture, d, d.Plan.walls[0].corners[0].edge, false);
            var probe = new GameObject("Probe").AddComponent<BB3PlayerProbe>();
            probe.transform.position = new Vector3(-2.5f, 1.6f, -10f); // looking through the south window at 2.5
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            string path = "Assets/PlanPlayerBuild.unity";
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            try
            {
                string exe = Path.GetFullPath("Temp/BB3Player/BB3.exe");
                var report = BuildPipeline.BuildPlayer(new[] { path }, exe, BuildTarget.StandaloneWindows64, BuildOptions.None);
                Assert.AreEqual(UnityEditor.Build.Reporting.BuildResult.Succeeded, report.summary.result, "the build");
                string output = Path.GetFullPath("Temp/BB3Player/probe.txt");
                File.Delete(output);
                var run = Process.Start(new ProcessStartInfo(exe, $"-batchmode -nographics -logFile \"{Path.GetFullPath("Temp/BB3Player/player.log")}\" -bb3probe \"{output}\"") { UseShellExecute = false });
                Assert.IsTrue(run.WaitForExit(120000), "the player ran and quit");
                string said = File.ReadAllText(output);
                Debug.Log("Player probe:\n" + said);
                File.WriteAllText(System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/alpha-a44-player.md",
                    $"# 3.0 alpha A4.4 player build\n\nWindows 64 player, size {new FileInfo(exe).Directory.GetFiles("*", SearchOption.AllDirectories).Length} files, build {report.summary.totalTime.TotalSeconds:0} s. The editor's mesh: {vertices} vertices.\n\n```\n{said}```\n");
                StringAssert.Contains($"usable True vertices {vertices}", said, "the house's mesh, as in the editor");
                StringAssert.Contains("anchor Picture lost False", said, "the anchor finds its part in the player");
                StringAssert.DoesNotContain("colliders 0", said);
                // through the south window: nothing, or something past the south wall (z -3.1)
                var ray = System.Array.Find(said.Split('\n'), l => l.StartsWith("ray "));
                if (ray != "ray none")
                {
                    var xyz = ray.Substring(5, ray.IndexOf(')') - 5).Split(',');
                    Assert.Greater(float.Parse(xyz[2], System.Globalization.CultureInfo.InvariantCulture), -3f, "the window is open in the player: " + ray);
                }
            }
            finally { AssetDatabase.DeleteAsset(path); EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
        }
    }
}
