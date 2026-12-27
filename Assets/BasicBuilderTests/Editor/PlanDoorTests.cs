using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M4.5: doors that open on 3.0 walls. Static doors stay in the building's mesh (no object); an Interactive door's
    /// leaves are objects of their own under one holder, sharing one mesh per shape, kept (moved, not made again) as the
    /// plan changes, turned by a <see cref="BuilderDoor"/> that only runs while it moves.
    /// </summary>
    public class PlanDoorTests
    {
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() { Selection.objects = new Object[0]; DirectEdit.ClearSelection(); }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o is Component c ? c.gameObject : o);
            made.Clear();
        }

        BuildingData Empty(float x)
        {
            var go = new GameObject("Door Test");
            go.transform.position = new Vector3(x, 0f, 0f);
            var d = go.AddComponent<BuildingData>();
            made.Add(go);
            Selection.activeGameObject = go;
            BuilderContext.Refresh();
            Undo.IncrementCurrentGroup();
            return d;
        }

        static Vector3 W(BuildingData d, float x, float z) => d.transform.TransformPoint(new Vector3(x, 0f, z));

        static PartId Room(BuildingData d, float x0, float z0, float x1, float z1)
        {
            Selection.activeGameObject = d.gameObject;
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            return PlanDraw.Room(DrawTarget.Current(), W(d, x0, z0), W(d, x1, z1), 0.2f, null, null, false);
        }

        // a door on the room's first side (z = 0.1, facing out to -z), its middle at along
        static PartId Door(BuildingData d, float along, DoorMode mode, DoorLeaves leaves = DoorLeaves.HingeLeft, float width = 0.9f)
        {
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = along, up = 1f };
            return PlanOpeningPlace.Place(h, OpeningKind.Door, along, width, 2.1f, 0f, o =>
            {
                o.fill = OpeningFill.Generated;
                o.model = PlanOpeningModel.For(OpeningKind.Door);
                o.model.handle = true;
                o.model.doorMode = mode;
                o.model.leaves = leaves;
                return o;
            });
        }

        static Transform Holder(BuildingData d) => d.transform.Find(PlanDoors.Holder);

        static BuilderDoor DoorOf(BuildingData d, PartId opening) =>
            Holder(d).GetComponentsInChildren<BuilderDoor>().Single(x => x.GetComponent<BuildingDoorPart>().opening == opening);

        static void Awake(BuilderDoor door) =>
            typeof(BuilderDoor).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(door, null);

        [Test]
        public void StaticDoors_MakeNoObject_AndOldDoorsReadAsStatic()
        {
            var d = Empty(0f);
            Room(d, 0f, 0f, 14f, 4f);
            for (int i = 0; i < 10; i++) Assert.IsFalse(Door(d, 1f + 1.3f * i, DoorMode.Static).IsNone, PlanDraw.Refusal);
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            PlanMeshes.Build(d);
            Assert.IsNull(Holder(d), "no holder without an Interactive door");
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no object for a Static door");
            // a plan saved before M4.5 has no door mode: Static
            string json = JsonUtility.ToJson(d.Plan).Replace("\"doorMode\":0,", "");
            Assert.IsFalse(json.Contains("doorMode"));
            var old = JsonUtility.FromJson<BuildingPlan>(json);
            Assert.IsTrue(old.openings.All(o => o.model.doorMode == DoorMode.Static && !o.model.blockPassage));
        }

        [Test]
        public void AHundredInteractiveLeaves_ShareOneMesh_AndOpeningMakesNoMesh()
        {
            var ds = new List<BuildingData>();
            for (int b = 0; b < 10; b++)
            {
                var d = Empty(20f * b);
                ds.Add(d);
                Room(d, 0f, 0f, 14f, 4f);
                for (int i = 0; i < 10; i++) Assert.IsFalse(Door(d, 1f + 1.3f * i, DoorMode.Interactive).IsNone, PlanDraw.Refusal);
            }
            int before = PlanDoors.MeshesMade;
            foreach (var d in ds) PlanMeshes.Build(d);
            var leaves = ds.SelectMany(d => Holder(d).GetComponentsInChildren<BuilderDoor>()).ToList();
            Assert.AreEqual(100, leaves.Count, "one object a door");
            Assert.AreEqual(1, leaves.Select(l => l.GetComponent<MeshFilter>().sharedMesh).Distinct().Count(), "one leaf mesh");
            Assert.LessOrEqual(PlanDoors.MeshesMade - before, 1);
            foreach (var l in leaves) Assert.AreEqual(0, l.transform.childCount, "a single leaf has no parent of its own");
            // open and shut a thousand times: no mesh made, none left behind, the plan untouched
            string plan = JsonUtility.ToJson(ds[0].Plan);
            int meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            int made = PlanDoors.MeshesMade;
            var door = leaves[0];
            float t = 0f;
            for (int i = 0; i < 1000; i++)
            {
                door.SetOpen(i % 2 == 0);
                for (int k = 0; k < 4; k++) door.Step(0.2f, t += 0.2f);
            }
            Assert.AreEqual(made, PlanDoors.MeshesMade, "opening makes no mesh");
            Assert.AreEqual(meshes, Resources.FindObjectsOfTypeAll<Mesh>().Length, "no mesh left behind");
            Assert.AreEqual(plan, JsonUtility.ToJson(ds[0].Plan), "its being open is not in the plan");
        }

        [Test]
        public void IdleDoors_RunNoUpdate_OnlyMovingOnesDo()
        {
            var d = Empty(300f);
            Room(d, 0f, 0f, 8f, 4f);
            var a = Door(d, 2f, DoorMode.Interactive);
            var b = Door(d, 5f, DoorMode.Interactive);
            Assert.IsTrue(PlanEdits.Edit(d, "Auto Close", q => { int i = q.openings.FindIndex(o => o.id == b); var o = q.openings[i]; o.model.autoClose = true; o.model.autoCloseDelay = 1f; q.openings[i] = o; return true; }));
            PlanMeshes.Build(d);
            var da = DoorOf(d, a); var db = DoorOf(d, b);
            Assert.IsTrue(db.autoClose);
            Awake(da); Awake(db);
            Assert.IsFalse(da.enabled, "a shut door waits without a frame");
            Assert.IsFalse(db.enabled);
            da.SetOpen(true);
            Assert.IsTrue(da.enabled, "moving");
            float t = 0f;
            for (int k = 0; k < 20 && da.enabled; k++) da.Step(0.1f, t += 0.1f);
            Assert.AreEqual(90f, da.Angle, 1e-3f);
            Assert.IsFalse(da.enabled, "open and still: no more frames");
            // it may turn back half way
            da.SetOpen(false);
            da.Step(0.1f, t += 0.1f);
            float half = da.Angle;
            da.SetOpen(true);
            da.Step(0.1f, t += 0.1f);
            Assert.Greater(da.Angle, half, "turned back the way it came");
            // instant, and auto close
            da.SetOpen(false, true);
            Assert.AreEqual(0f, da.Angle);
            Assert.IsFalse(da.enabled);
            db.SetOpen(true, true);
            Assert.IsTrue(db.enabled, "waiting to close");
            db.Step(0.1f, t += 0.1f);
            Assert.IsTrue(db.IsOpen);
            for (int k = 0; k < 40 && db.enabled; k++) db.Step(0.1f, t += 0.1f);
            Assert.IsFalse(db.IsOpen, "shut by itself");
            Assert.AreEqual(0f, db.Angle, 1e-3f);
            Assert.IsFalse(db.enabled);
        }

        [Test]
        public void AShutInteractiveDoor_StopsACapsule_AnOpenOneLetsItThrough_AStaticOneOnlyWithBlockPassage()
        {
            var d = Empty(400f);
            Room(d, 0f, 0f, 8f, 4f);
            var a = Door(d, 2f, DoorMode.Interactive);
            var s = Door(d, 6f, DoorMode.Static);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            bool Through(float x)
            {
                Vector3 from = W(d, x, -2f) + Vector3.up * 0.4f, to = W(d, x, 2f) + Vector3.up * 0.4f;
                return !Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, (to - from).magnitude);
            }
            Assert.IsFalse(Through(2f), "shut: in the way");
            Assert.IsTrue(Through(6f), "a Static door lets you through, as before");
            var door = DoorOf(d, a);
            door.SetOpen(true, true);
            Physics.SyncTransforms();
            Assert.AreEqual(90f, Vector3.Angle(door.transform.forward, d.transform.forward) % 180f, 1e-2f, "turned on its hinge");
            Assert.IsTrue(Through(2f), "open: through");
            var box = door.GetComponent<BoxCollider>();
            Assert.IsTrue(box.enabled, "its collider moves with it, it is not turned off");
            // Block Passage on the Static one
            Assert.IsTrue(PlanEdits.Edit(d, "Block", q => { int i = q.openings.FindIndex(o => o.id == s); var o = q.openings[i]; o.model.blockPassage = true; q.openings[i] = o; return true; }));
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            Assert.IsFalse(Through(6f), "Block Passage: in the way");
        }

        [Test]
        public void MovingAnInteractiveDoor_MovesItsObject_AndTurningItStaticTakesItAway_InOneUndo()
        {
            var d = Empty(500f);
            Room(d, 0f, 0f, 8f, 4f);
            var a = Door(d, 2f, DoorMode.Interactive);
            PlanMeshes.Build(d);
            var t = DoorOf(d, a).transform;
            Vector3 was = t.position;
            Assert.IsTrue(PlanEdits.Edit(d, "Move", q => { var o = q.openings[0]; o.along += 1.5f; q.openings[0] = o; return true; }));
            PlanMeshes.Build(d);
            Assert.AreSame(t, DoorOf(d, a).transform, "the same object, moved");
            Assert.AreEqual(1.5f, Vector3.Distance(was, t.position), 1e-3f);
            // the hinge is the pivot: at the leaf's end, by the frame
            float off = Mathf.Abs(d.transform.InverseTransformPoint(t.position).x - 3.6f);
            Assert.That(off, Is.InRange(0.3f, 0.45f), "its pivot on the hinge, at one side of the hole");
            // Interactive to Static and back: one Undo step each
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Assert.IsTrue(PlanEdits.Edit(d, "Door Mode", q => { var o = q.openings[0]; o.model.doorMode = DoorMode.Static; q.openings[0] = o; return true; }));
            PlanMeshes.Build(d);
            Assert.IsNull(Holder(d), "no Interactive door: no holder");
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreEqual(DoorMode.Interactive, d.Plan.openings[0].model.doorMode);
            Assert.IsNotNull(DoorOf(d, a));
            // a double door: a parent and its two leaves
            Assert.IsTrue(PlanEdits.Edit(d, "Leaves", q => { var o = q.openings[0]; o.model.leaves = DoorLeaves.Double; o.width = 1.4f; q.openings[0] = o; return true; }));
            PlanMeshes.Build(d);
            var dd = DoorOf(d, a);
            Assert.AreEqual(2, dd.transform.childCount);
            CollectionAssert.AreEquivalent(new[] { "Left Leaf", "Right Leaf" }, dd.transform.Cast<Transform>().Select(c => c.name));
            Assert.AreEqual(2, dd.leaves.Length);
            Assert.AreEqual(-dd.directions[0], dd.directions[1], "they open apart");
        }

        [Test]
        public void TurnedBuildings_OpenOnTheHinge_MirroredOrStretchedOnesAreWarnedAbout()
        {
            var d = Empty(600f);
            d.transform.rotation = Quaternion.Euler(0f, 37f, 0f);
            Room(d, 0f, 0f, 8f, 4f);
            var a = Door(d, 3f, DoorMode.Interactive);
            PlanMeshes.Build(d);
            var door = DoorOf(d, a);
            var mf = door.GetComponent<MeshFilter>();
            Vector3 hinge = door.transform.position, far = door.transform.TransformPoint(mf.sharedMesh.bounds.center);
            door.SetOpen(true, true);
            Assert.AreEqual(0f, Vector3.Distance(hinge, door.transform.position), 1e-4f, "it turns on its hinge");
            Vector3 open = door.transform.TransformPoint(mf.sharedMesh.bounds.center);
            Assert.AreEqual(far.y, open.y, 1e-4f, "about up");
            Assert.AreEqual(Vector3.Distance(hinge, far), Vector3.Distance(hinge, open), 1e-4f);
            // out of the room, to -z of the building (the side the door faces is out): Inward by default
            Assert.Greater(d.transform.InverseTransformPoint(open).z, d.transform.InverseTransformPoint(far).z, "Inward: into the room");
            Assert.IsNull(PlanDoors.TransformProblem(d), "turned and scaled evenly: fine");
            d.transform.localScale = new Vector3(2f, 2f, 2f);
            Assert.IsNull(PlanDoors.TransformProblem(d));
            d.transform.localScale = new Vector3(-1f, 1f, 1f);
            StringAssert.Contains("mirrored", PlanDoors.TransformProblem(d));
            d.transform.localScale = new Vector3(1f, 1.5f, 1f);
            StringAssert.Contains("unevenly", PlanDoors.TransformProblem(d));
        }

        [Test]
        public void TheDoorInspector_DrawsBothModes_AndPreviewOpenChangesNothingInTheScene()
        {
            var d = Empty(700f);
            Room(d, 0f, 0f, 8f, 4f);
            var a = Door(d, 2f, DoorMode.Interactive);
            var s = Door(d, 5f, DoorMode.Static);
            Assert.IsTrue(PlanEdits.Edit(d, "Auto Close", q => { var o = q.openings[0]; o.model.autoClose = true; q.openings[0] = o; return true; }));
            PlanMeshes.Build(d);
            BasicBuilderInspector.Open();
            var window = Resources.FindObjectsOfTypeAll<BasicBuilderInspector>().First();
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assume.That(repaint, Is.Not.Null);
            foreach (var id in new[] { a, s })
            {
                DirectEdit.SelectId(d, id);
                repaint.Invoke(window, null);
            }
            d.transform.localScale = new Vector3(-1f, 1f, 1f);
            DirectEdit.SelectId(d, a);
            repaint.Invoke(window, null); // with its warning
            d.transform.localScale = Vector3.one;
            DirectEdit.ClearSelection();
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
            // preview: drawn open, nothing in the scene moved or changed
            var door = DoorOf(d, a);
            var shut = door.transform.localRotation;
            bool dirty = d.gameObject.scene.isDirty;
            string plan = JsonUtility.ToJson(d.Plan);
            int undo = Undo.GetCurrentGroup();
            string undoName = Undo.GetCurrentGroupName();
            PlanDoors.Preview(d, a, true);
            Assert.IsFalse(SceneVisibilityManager.instance.IsHidden(door.gameObject, false), "the user's Scene visibility not used");
            Assert.AreEqual(undo, Undo.GetCurrentGroup(), "no Undo step");
            Assert.AreEqual(undoName, Undo.GetCurrentGroupName());
            Assert.IsTrue(PlanDoors.Previewing(d, a));
            Assert.IsTrue(PlanDoors.Hidden(door.transform), "the shut leaf is not drawn as well as the open one");
            var pose = PlanDoors.OpenPose(door).Single();
            SceneView.RepaintAll();
            Assert.AreEqual(shut, door.transform.localRotation, "not moved");
            Assert.AreEqual(dirty, d.gameObject.scene.isDirty, "the scene not changed");
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan));
            // the pose it draws is the one Play mode opens it to
            door.SetOpen(true, true);
            Matrix4x4 played = door.transform.localToWorldMatrix;
            for (int k = 0; k < 16; k++) Assert.AreEqual(played[k], pose.Item1[k], 1e-4f);
            door.SetOpen(false, true);
            PlanDoors.Preview(d, a, false);
            Assert.IsFalse(PlanDoors.Previewing(d, a));
            Assert.IsFalse(PlanDoors.Hidden(door.transform), "shown again");
            // a leaf the user hid stays hidden after a preview; a preview ends before the scene is saved, and when rebuilt it stays
            SceneVisibilityManager.instance.Hide(door.gameObject, false);
            PlanDoors.Preview(d, a, true);
            PlanMeshes.Build(d);
            d.Changed();
            PlanMeshes.Build(d);
            Assert.IsTrue(PlanDoors.Hidden(DoorOf(d, a).transform), "kept hidden while previewed, after a rebuild");
            PlanDoors.EndPreviews();
            Assert.IsFalse(PlanDoors.Previewing(d, a));
            Assert.IsFalse(PlanDoors.Hidden(DoorOf(d, a).transform));
            Assert.IsTrue(SceneVisibilityManager.instance.IsHidden(DoorOf(d, a).gameObject, false), "the user's hiding kept");
            SceneVisibilityManager.instance.Show(DoorOf(d, a).gameObject, false);
            // a leaf a script had hidden itself: put back hidden after a preview
            var leafRenderer = DoorOf(d, a).GetComponent<MeshRenderer>();
            leafRenderer.forceRenderingOff = true;
            PlanDoors.Preview(d, a, true);
            PlanDoors.Preview(d, a, false);
            Assert.IsTrue(leafRenderer.forceRenderingOff, "as it was before the preview");
            leafRenderer.forceRenderingOff = false;
            // 100 doors previewed open and shut: time
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 100; k++) { PlanDoors.Preview(d, a, true); PlanDoors.Preview(d, a, false); }
            Assert.Less(sw.Elapsed.TotalMilliseconds / 100.0, 5.0, "a preview opened and closed in under 5 ms");
        }

        [Test]
        public void InteractiveDoors_SurviveARealSceneSavedAndOpened_AndAPlayerBuildKeepsTheirMeshes()
        {
            const string path = "Assets/BasicBuilderTests/DoorsScene.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var go = new GameObject("Doors House");
                var d = go.AddComponent<BuildingData>();
                Selection.activeGameObject = go;
                BuilderContext.Refresh();
                Room(d, 0f, 0f, 8f, 4f);
                var a = Door(d, 2f, DoorMode.Interactive);
                var b = Door(d, 5.5f, DoorMode.Interactive, DoorLeaves.Double, 1.4f);
                PlanMeshes.Build(d);
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                var parts = Holder(back).GetComponentsInChildren<BuildingDoorPart>();
                Assert.AreEqual(1 + 3, parts.Length, "the door, the double door and its two leaves");
                var objects = parts.Select(p => p.gameObject).ToList();
                PlanMeshes.Build(back);
                CollectionAssert.AreEquivalent(objects, Holder(back).GetComponentsInChildren<BuildingDoorPart>().Select(p => p.gameObject), "found again by id, not made again");
                var leaf = DoorOf(back, a);
                Assert.IsNotNull(leaf.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreEqual(2, DoorOf(back, b).leaves.Count(l => l != null), "its leaves linked");
                // a player build: the leaves' meshes kept with the scene
                PlanBake.Prepare(scene);
                foreach (var mf in Holder(back).GetComponentsInChildren<MeshFilter>())
                {
                    Assert.IsNotNull(mf.sharedMesh);
                    Assert.AreEqual(HideFlags.None, mf.sharedMesh.hideFlags & HideFlags.DontSave, mf.name);
                }
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }
    
        [Test]
        public void AGlassDoor_OpensToo_AModelWithNoLeafSaysWhy()
        {
            var d = Empty(700f);
            Room(d, 0f, 0f, 8f, 4f);
            var g = Door(d, 2f, DoorMode.Interactive);
            Assert.IsTrue(PlanEdits.Edit(d, "Glass", q => { int i = q.openings.FindIndex(o => o.id == g); var o = q.openings[i]; o.model.style = OpeningModelStyle.GlassDoor; q.openings[i] = o; return true; }));
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            var o = d.Plan.openings.Single(x => x.id == g);
            Assert.IsTrue(PlanGeometry.Interactive(o));
            Assert.IsNull(PlanGeometry.NotInteractive(o));
            var door = DoorOf(d, g);
            Assert.Greater(door.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0, "its leaf: a pane in a frame");
            bool Through()
            {
                Vector3 from = W(d, 2f, -2f) + Vector3.up * 0.4f, to = W(d, 2f, 2f) + Vector3.up * 0.4f;
                return !Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, (to - from).magnitude);
            }
            Assert.IsFalse(Through(), "shut: in the way");
            door.SetOpen(true, true);
            Physics.SyncTransforms();
            Assert.IsTrue(Through(), "open: through");
            // a model with no leaf, asked to open: it is told why, it does not turn Static by itself
            Assert.IsTrue(PlanEdits.Edit(d, "Window", q => { int i = q.openings.FindIndex(x => x.id == g); var x = q.openings[i]; x.model.style = OpeningModelStyle.Window; q.openings[i] = x; return true; }));
            o = d.Plan.openings.Single(x => x.id == g);
            Assert.AreEqual(DoorMode.Interactive, o.model.doorMode);
            Assert.IsFalse(PlanGeometry.Interactive(o));
            StringAssert.Contains("no leaf", PlanGeometry.NotInteractive(o));
            PlanMeshes.Build(d);
            Assert.IsFalse(Holder(d) != null && Holder(d).GetComponentsInChildren<BuilderDoor>().Any(x => x.GetComponent<BuildingDoorPart>().opening == g));
        }
    }
}
