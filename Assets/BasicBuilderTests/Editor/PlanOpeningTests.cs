using UnityEngine.TestTools;
using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M3: doors, windows and niches on 3.0 walls. Placing: the face under the mouse, where it goes, why it does not fit, one
    /// Undo step into the plan, no object made; a door on a wall two rooms share is a way through for a capsule.
    /// </summary>
    public class PlanOpeningTests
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
            var go = new GameObject("Opening Test");
            go.transform.position = new Vector3(x, 0f, 0f);
            var d = go.AddComponent<BuildingData>();
            made.Add(go);
            Selection.activeGameObject = go;
            BuilderContext.Refresh();
            Undo.IncrementCurrentGroup();
            return d;
        }

        static Vector3 W(BuildingData d, float x, float z) => d.transform.TransformPoint(new Vector3(x, 0f, z));

        PartId Room(BuildingData d, float x0, float z0, float x1, float z1)
        {
            Selection.activeGameObject = d.gameObject;
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            return PlanDraw.Room(DrawTarget.Current(), W(d, x0, z0), W(d, x1, z1), 0.2f, null, null, false);
        }

        // the wall's side (edge) facing +x of the first room: x = 4.9 from z 0.1 to 3.9
        static PlanHover Shared(BuildingData d, float along, bool back = false) =>
            new PlanHover { valid = true, data = d, wall = 0, edge = 1, along = along, up = 1f, back = back };

        [Test]
        public void AWindowOnA3Wall_IsOneUndoStep_AndNoObject()
        {
            var d = Empty(0f);
            Room(d, 0f, 0f, 5f, 4f);
            PlanMeshes.Build(d);
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            int legacy = Object.FindObjectsByType<BuilderOpening>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            var h = Shared(d, 1.3f);
            PlanOpeningPlace.Pose(h, OpeningKind.Window, 1.2f, 0.9f, 0.25f, out float along, out float bottom);
            Assert.AreEqual(1.25f, along, 1e-4f, "on the step");
            Assert.AreEqual(0.9f, bottom, 1e-4f);
            Assert.IsNull(PlanOpeningPlace.Check(h, along, 1.2f, 1.4f, bottom));
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var id = PlanOpeningPlace.Place(h, OpeningKind.Window, along, 1.2f, 1.4f, bottom, o => { o.trim = true; o.sill = true; return o; });
            Assert.IsFalse(id.IsNone);
            var op = d.Plan.openings.Single();
            Assert.AreEqual(d.Plan.walls[0].corners[1].edge, op.edge);
            Assert.IsTrue(op.trim && op.sill);
            Assert.IsFalse(op.faceBack);
            Assert.AreEqual(id, BuilderContext.ActivePlanPart.id, "the opening is selected");
            Assert.AreEqual(group + 1, Undo.GetCurrentGroup(), "its own Undo step");
            Assert.AreEqual(legacy, Object.FindObjectsByType<BuilderOpening>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no 2.x opening");
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no object for it");
            Undo.PerformUndo();
            Assert.AreEqual(0, d.Plan.openings.Count, "one undo");
        }

        [Test]
        public void WhatDoesNotFit_SaysWhy()
        {
            var d = Empty(40f);
            Room(d, 0f, 0f, 5f, 4f);
            var h = Shared(d, 1.9f);
            StringAssert.Contains("wider", PlanOpeningPlace.Check(h, 1.9f, 4.0f, 1.4f, 0.9f));
            StringAssert.Contains("taller", PlanOpeningPlace.Check(h, 1.9f, 1.0f, 2.5f, 0.9f));
            PlanOpeningPlace.Place(h, OpeningKind.Window, 1.9f, 1.0f, 1.2f, 0.9f);
            StringAssert.Contains("overlap", PlanOpeningPlace.Check(h, 2.3f, 1.0f, 1.2f, 0.9f));
            Assert.IsNull(PlanOpeningPlace.Check(h, 3.2f, 0.6f, 1.2f, 0.9f));
            // the pose keeps it on its side of the wall
            PlanOpeningPlace.Pose(Shared(d, 0f), OpeningKind.Door, 0.9f, 0.9f, 0f, out float along, out float bottom);
            Assert.AreEqual(0.5f, along, 1e-4f);
            Assert.AreEqual(0f, bottom, "a door stands on the floor");
        }

        [Test]
        public void ADoorOnASharedWall_IsAWayThrough()
        {
            var d = Empty(80f);
            Room(d, 0f, 0f, 5f, 4f);
            Room(d, 5f, 0f, 9f, 4f);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            // a person: 0.5 m wide, from 0.15 m over the floor (clear of it) to 1.85 m
            Vector3 from = W(d, 2.5f, 1.9f) + Vector3.up * 0.4f, to = W(d, 7f, 1.9f) + Vector3.up * 0.4f;
            string hitBy = null;
            bool Blocked()
            {
                Physics.SyncTransforms();
                bool hit = Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, out var h, (to - from).magnitude);
                hitBy = hit ? $"{h.collider.name} at {h.point}" : null;
                return hit;
            }
            Assert.IsTrue(Blocked(), "the shared wall stops it without a door");
            var id = PlanOpeningPlace.Place(Shared(d, 1.9f), OpeningKind.Door, 1.9f, 0.9f, 2.1f, 0f);
            Assert.IsFalse(id.IsNone);
            PlanMeshes.Build(d);
            Assert.IsFalse(Blocked(), "through the door from one room to the other: " + hitBy);
            Assert.AreEqual(1, d.Plan.openings.Count, "one door: one wall, one hole");
        }

        [Test]
        public void ADraggedOpening_StopsAtTheLastPlaceItFits_ClearOfOpeningsAndJoints()
        {
            var d = Empty(120f);
            Room(d, 0f, 0f, 5f, 4f);
            Room(d, 5f, 0f, 9f, 4f);
            // the second room's own wall (an open wall) ends on the shared side at z = 0.1 and 3.9; its bottom side runs along z = 0.1
            var bottom = d.Plan.walls[1];
            var h = new PlanHover { valid = true, data = d, wall = 1, edge = 0, along = 1f, up = 1f };
            PlanOpeningPlace.Place(h, OpeningKind.Window, 1.5f, 1.0f, 1.2f, 0.9f);
            PlanOpeningPlace.Place(h, OpeningKind.Window, 3.0f, 0.6f, 1.2f, 0.9f);
            PlanMeshes.Build(d);
            var p = d.Plan;
            Assert.IsNull(PlanOpeningRules.Clash(p, p.openings[0], 0));
            // drag the first towards the second: it stops before it
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Opening, wall = 1, edge = 0, corner = -1, opening = 0, floor = -1, floorHole = -1, roof = -1, local = new Vector3(6.4f, 1.5f, 0.1f) });
            drag.Move(new Vector2(1.0f, 0f), false);
            drag.Commit();
            float s1 = d.Plan.openings[0].along + 0.5f, other = d.Plan.openings[1].along - 0.3f;
            Assert.LessOrEqual(s1 + PlanOpeningRules.Gap, other + 1e-3f, "not over the other opening");
            Assert.Greater(d.Plan.openings[0].along, 1.5f, "but it did move as far as it fits");

            // a door on the shared side over the end of the second room's wall: refused, that would cut into it
            var shared = new PlanHover { valid = true, data = d, wall = 0, edge = 1, along = 0.3f, up = 1f };
            StringAssert.Contains("joining", PlanOpeningPlace.Check(shared, 0.5f, 0.9f, 2.1f, 0f));
            Assert.IsNull(PlanOpeningPlace.Check(shared, 1.9f, 0.9f, 2.1f, 0f));
        }

        [Test]
        public void Flip_Duplicate_Delete_EachOneUndoStep()
        {
            var d = Empty(160f);
            Room(d, 0f, 0f, 6f, 4f);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1.5f, up = 1f };
            var id = PlanOpeningPlace.Place(h, OpeningKind.Window, 1.5f, 1.0f, 1.2f, 0.9f);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(DirectEdit.FlipOpening(d, id));
            Assert.IsTrue(d.Plan.openings[0].faceBack);
            Undo.PerformUndo();
            Assert.IsFalse(d.Plan.openings[0].faceBack, "one undo");
            Undo.IncrementCurrentGroup();
            Assert.IsNull(DirectEdit.DuplicateOpening(d, id));
            Assert.AreEqual(2, d.Plan.openings.Count);
            Assert.AreEqual(2.8f, d.Plan.openings[1].along, 1e-4f, "beside it");
            Assert.AreNotEqual(id, d.Plan.openings[1].id);
            Assert.AreEqual(d.Plan.openings[1].id, BuilderContext.ActivePlanPart.id, "the copy is selected");
            Undo.PerformUndo();
            Assert.AreEqual(1, d.Plan.openings.Count);
            // no room beside it on a short side
            var small = new PlanHover { valid = true, data = d, wall = 0, edge = 1, along = 1.9f, up = 1f };
            var wide = PlanOpeningPlace.Place(small, OpeningKind.Window, 1.9f, 2.5f, 1.2f, 0.9f);
            StringAssert.Contains("No room", DirectEdit.DuplicateOpening(d, wide));
            // Delete
            DirectEdit.SelectId(d, id);
            Undo.IncrementCurrentGroup();
            Assert.IsNull(DirectEdit.DeleteSelected());
            Assert.AreEqual(1, d.Plan.openings.Count);
            Undo.PerformUndo();
            Assert.AreEqual(2, d.Plan.openings.Count);
        }

        [Test]
        public void AGeneratedWindow_IsPartOfTheBuildingsMesh_NoObject()
        {
            var d = Empty(200f);
            Room(d, 0f, 0f, 6f, 4f);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 1f };
            PlanOpeningPlace.Place(h, OpeningKind.Window, 2f, 1.2f, 1.4f, 0.9f);
            PlanMeshes.Build(d);
            int bare = d.GetComponent<MeshFilter>().sharedMesh.triangles.Length;
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            Assert.IsTrue(PlanEdits.Edit(d, "Model", q => { var o = q.openings[0]; o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Window); q.openings[0] = o; return true; }));
            PlanMeshes.Build(d);
            Assert.Greater(d.GetComponent<MeshFilter>().sharedMesh.triangles.Length, bare, "frame, bars and glass in the building's mesh");
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "no object for the window");
            Assert.IsTrue(PlanMeshes.TryPicking(d, out var pk));
            Assert.Contains(PartKind.Opening, pk.kindOf, "its own piece: picked as its opening");
            // moving the opening moves its model
            PlanGeometry.OpeningModel(d.Plan, d.Plan.openings[0], out var before, out _);
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Opening, wall = 0, edge = 0, corner = -1, opening = 0, floor = -1, floorHole = -1, roof = -1, local = new Vector3(2f, 1.5f, 0.1f) });
            drag.Move(new Vector2(1f, 0f), false);
            drag.Commit();
            PlanGeometry.OpeningModel(d.Plan, d.Plan.openings[0], out var after, out _);
            Assert.AreEqual(1f, Vector3.Distance(before, after), 1e-3f);
        }

        [Test]
        public void AGeneratedModel_IsThe2xModel_WithinATenthOfAMillimetre()
        {
            var d = Empty(240f);
            Room(d, 0f, 0f, 6f, 4f);
            foreach (var kind in new[] { OpeningKind.Window, OpeningKind.Door })
                foreach (var shape in new[] { OpeningShape.Rectangle, OpeningShape.Arch })
                {
                    // the 2.x opening model, on its own (a 0.2 m wall's middle)
                    var go = new GameObject("2.x model");
                    made.Add(go);
                    var o2 = go.AddComponent<BuilderOpening>();
                    var so = new SerializedObject(o2);
                    so.FindProperty("kind").enumValueIndex = (int)kind;
                    so.FindProperty("shape").enumValueIndex = (int)shape;
                    so.FindProperty("width").floatValue = 1.1f;
                    so.FindProperty("height").floatValue = kind == OpeningKind.Door ? 2.1f : 1.3f;
                    so.FindProperty("archRise").floatValue = 0.25f;
                    so.FindProperty("smoothness").intValue = 6;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    var m2 = go.AddComponent<BuilderOpeningModel>();
                    var sm = new SerializedObject(m2);
                    sm.FindProperty("style").enumValueIndex = (int)(kind == OpeningKind.Door ? OpeningModelStyle.Door : OpeningModelStyle.Window);
                    sm.FindProperty("columns").intValue = 3;
                    sm.FindProperty("leafDesign").enumValueIndex = (int)LeafDesign.Panels;
                    sm.FindProperty("handle").boolValue = kind == OpeningKind.Door;
                    sm.FindProperty("openable").boolValue = false;
                    sm.ApplyModifiedPropertiesWithoutUndo();
                    var mb2 = new MeshBuilder();
                    OpeningModelMesher.Build(mb2, BuilderSystem.Describe(m2));

                    // the same as a 3.0 opening
                    var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 3f, up = 1f };
                    var id = PlanOpeningPlace.Place(h, kind, 3f, 1.1f, kind == OpeningKind.Door ? 2.1f : 1.3f, 0.9f, o => PlanOpeningPlace.From(o2, o));
                    var o3 = d.Plan.openings.Find(x => x.id == id);
                    Assert.AreEqual(OpeningFill.Generated, o3.fill);
                    var spec = PlanGeometry.OpeningModel(d.Plan, o3, out var at, out var turn);
                    var mb3 = new MeshBuilder();
                    OpeningModelMesher.Build(mb3, spec); // in its own space: the same as 2.x's
                    Assert.AreEqual(mb2.VertexCount, mb3.VertexCount, $"{kind} {shape}: vertices");
                    float worst = 0f;
                    for (int i = 0; i < mb2.VertexCount; i++) worst = Mathf.Max(worst, Vector3.Distance(mb2.Position(i), mb3.Position(i)));
                    Assert.LessOrEqual(worst, 1e-4f, $"{kind} {shape}: within 0.1 mm");
                    PlanEdits.Edit(d, "Remove", q => BuildingPlanOps.RemoveOpening(q, id));
                }
        }

        [Test]
        public void ArchSmoothness_ReachesTheHole()
        {
            var d = Empty(280f);
            Room(d, 0f, 0f, 6f, 4f);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 1f };
            PlanOpeningPlace.Place(h, OpeningKind.Window, 2f, 1.0f, 1.4f, 0.9f, o => { o.shape = OpeningShape.Arch; o.smoothness = 9; return o; });
            Assert.AreEqual(9, PlanGeometry.Spec(d.Plan, 0).openings[0].quarterSegments);
            PlanOpeningPlace.Place(h, OpeningKind.Window, 4.5f, 1.0f, 1.4f, 0.9f, o => { o.shape = OpeningShape.Arch; return o; });
            Assert.AreEqual(4, PlanGeometry.Spec(d.Plan, 0).openings[1].quarterSegments, "not set: 2.43's 4");
        }

        [Test]
        public void YourOwnModel_IsAnchoredInTheHole()
        {
            var d = Empty(320f);
            Room(d, 0f, 0f, 6f, 4f);
            var src = GameObject.CreatePrimitive(PrimitiveType.Cube);
            src.transform.localScale = new Vector3(0.9f, 1.8f, 0.1f);
            var root = new GameObject("Own Door");
            src.transform.SetParent(root.transform, false);
            src.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            const string path = "Assets/BasicBuilderTests/OwnDoorTest.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            try
            {
                var size = PlanOpeningPlace.Size(prefab);
                Assert.AreEqual(0.9f, size.x, 1e-3f);
                Assert.AreEqual(1.8f, size.y, 1e-3f);
                var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 1f };
                var id = PlanOpeningPlace.Place(h, OpeningKind.Door, 2f, size.x, size.y, 0f, o => { o.fill = OpeningFill.Prefab; o.prefab = prefab; return o; });
                var go = PlanOpeningPlace.Instance(d, id, prefab);
                Assert.IsNotNull(go);
                made.Add(go);
                var a = go.GetComponent<BuildingAnchor>();
                Assert.IsNotNull(a, "anchored");
                Assert.AreEqual(id, a.target.id);
                // in the hole: its bottom middle on the wall's middle
                var o = d.Plan.openings.Find(x => x.id == id);
                var w = d.Plan.walls[0];
                var c0 = w.corners[0].position;
                Assert.AreEqual(d.transform.TransformPoint(new Vector3(c0.x + 2f, 0f, c0.y)).x, go.transform.position.x, 1e-3f);
                Assert.AreEqual(d.transform.TransformPoint(new Vector3(c0.x, 0f, c0.y)).z, go.transform.position.z, 1e-3f);
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test]
        public void AnInspectorChange_ThatBreaksAnOpeningsRules_IsRefusedWithWhy()
        {
            var d = Empty(360f);
            Room(d, 0f, 0f, 6f, 4f);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1.5f, up = 1f };
            PlanOpeningPlace.Place(h, OpeningKind.Window, 1.5f, 1.0f, 1.2f, 0.9f);
            PlanOpeningPlace.Place(h, OpeningKind.Window, 3.5f, 1.0f, 1.2f, 0.9f);
            // as wide as to reach the other one: refused, why under the field
            Assert.IsFalse(PlanFields.Commit(d, "Position", q => PlanInspector.Set(q, 0, (ref PlanOpening x) => x.along = 2.6f)));
            StringAssert.Contains("overlap", PlanFields.Refused);
            Assert.AreEqual(1.5f, d.Plan.openings[0].along, 1e-4f, "not changed");
            Assert.IsFalse(PlanFields.Commit(d, "Height", q => PlanInspector.Set(q, 0, (ref PlanOpening x) => x.height = 9f)));
            StringAssert.Contains("taller", PlanFields.Refused);
            Assert.IsTrue(PlanFields.Commit(d, "Width", q => PlanInspector.Set(q, 0, (ref PlanOpening x) => x.width = 1.2f)));
            Assert.AreEqual(1.2f, d.Plan.openings[0].width, 1e-4f);
        }

        [Test]
        public void TheOpeningInspector_DrawsEveryKindAndModel()
        {
            var d = Empty(400f);
            Room(d, 0f, 0f, 12f, 4f);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1f, up = 1f };
            var ids = new List<PartId>
            {
                PlanOpeningPlace.Place(h, OpeningKind.Window, 1f, 1f, 1.2f, 0.9f),
                PlanOpeningPlace.Place(h, OpeningKind.Window, 3f, 1f, 1.2f, 0.9f, o => { o.shape = OpeningShape.Arch; o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Window); o.model.shutters = true; o.sill = true; return o; }),
                PlanOpeningPlace.Place(h, OpeningKind.Door, 5f, 0.9f, 2.1f, 0f),
                PlanOpeningPlace.Place(h, OpeningKind.Door, 7f, 0.9f, 2.1f, 0f, o => { o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Door); o.model.handle = true; o.model.threshold = 0.02f; return o; }),
                PlanOpeningPlace.Place(h, OpeningKind.Niche, 9f, 0.6f, 0.8f, 1f, o => { o.shape = OpeningShape.Circle; o.height = 0.6f; return o; }),
            };
            PlanMeshes.Build(d);
            BasicBuilderInspector.Open();
            var window = Resources.FindObjectsOfTypeAll<BasicBuilderInspector>().First();
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assume.That(repaint, Is.Not.Null);
            foreach (var id in ids)
            {
                Assert.IsFalse(id.IsNone);
                DirectEdit.SelectId(d, id);
                repaint.Invoke(window, null);
            }
            DirectEdit.ClearSelection();
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ALibraryOpening_KeepsItsSettings_OnA3Wall()
        {
            var go = new GameObject("Preset");
            made.Add(go);
            var src = go.AddComponent<BuilderOpening>();
            var so = new SerializedObject(src);
            so.FindProperty("kind").enumValueIndex = (int)OpeningKind.Window;
            so.FindProperty("shape").enumValueIndex = (int)OpeningShape.Arch;
            so.FindProperty("archRise").floatValue = 0.3f;
            so.FindProperty("trim").boolValue = true;
            so.FindProperty("trimWidth").floatValue = 0.11f;
            so.FindProperty("sill").boolValue = true;
            so.FindProperty("sillDepth").floatValue = 0.05f;
            so.ApplyModifiedPropertiesWithoutUndo();
            var o = PlanOpeningPlace.From(src, new PlanOpening { kind = OpeningKind.Window });
            Assert.AreEqual(OpeningShape.Arch, o.shape);
            Assert.AreEqual(0.3f, o.archRise, 1e-5f);
            Assert.IsTrue(o.trim);
            Assert.AreEqual(0.11f, o.trimWidth, 1e-5f);
            Assert.IsTrue(o.sill);
            Assert.AreEqual(0.05f, o.sillDepth, 1e-5f);
        }
    }
}
