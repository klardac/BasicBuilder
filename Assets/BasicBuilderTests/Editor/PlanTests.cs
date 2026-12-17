using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A1: the building plan, its ids, its edits and their Undo.</summary>
    public class PlanTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        string path;

        BuildingData Make(string name = "Plan Test")
        {
            var go = new GameObject(name);
            made.Add(go);
            return go.AddComponent<BuildingData>();
        }

        // a closed 10 x 6 room on the ground floor, a window 7 m along its first edge
        static (PartId wall, PartId window) Room(BuildingData d)
        {
            PartId wall = default, window = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Room", p =>
            {
                wall = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 6), new Vector2(0, 6) }, true);
                window = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[0].edge, 7f, 1.2f, 1.4f, 0.9f);
                return !window.IsNone;
            }));
            return (wall, window);
        }

        static PlanOpening Opening(BuildingData d, PartId id) => d.Plan.openings.Find(o => o.id == id);
        static Vector2 Where(BuildingData d, PartId id) { var o = Opening(d, id); return BuildingPlanOps.OpeningPoint(BuildingPlanOps.Wall(d.Plan, o.wall), o); }

        [SetUp]
        public void SetUp() => Undo.ClearAll();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
            if (path != null)
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
                path = null;
            }
        }

        [Test]
        public void ANewBuilding_HasAGroundFloor_AndEveryPartIsFoundByItsId()
        {
            var d = Make();
            var (wall, window) = Room(d);
            Assert.IsTrue(d.Usable);
            Assert.IsFalse(d.Id.IsNone);
            Assert.IsTrue(d.TryFind(wall, out var w) && w.kind == PartKind.Wall);
            Assert.IsTrue(d.TryFind(window, out var o) && o.kind == PartKind.Opening);
            var corner = d.Plan.walls[0].corners[2];
            Assert.IsTrue(d.TryFind(corner.id, out var c) && c.kind == PartKind.Corner && c.index == 2 && c.wall == 0);
            Assert.IsTrue(d.TryFind(corner.edge, out var e) && e.kind == PartKind.Edge && e.index == 2);
            Assert.IsFalse(d.TryFind(PartId.New(), out _));
        }

        [Test]
        public void AHundredEdits_UndoAndRedo_StepByStep_WithNothingLost()
        {
            var d = Make();
            var (wall, _) = Room(d);
            var states = new List<string> { JsonUtility.ToJson(d.Plan) };
            for (int i = 0; i < 100; i++)
            {
                Undo.IncrementCurrentGroup();
                var w = BuildingPlanOps.Wall(d.Plan, wall);
                bool ok;
                switch (i % 4)
                {
                    case 0: ok = PlanEdits.Edit(d, "Move", p => BuildingPlanOps.MoveCorner(p, wall, w.corners[1].id, w.corners[1].position + new Vector2(0.1f, 0))); break;
                    case 1:
                        int longest = 0;
                        for (int k = 1; k < w.EdgeCount; k++) if (BuildingPlanOps.EdgeLength(w, k) > BuildingPlanOps.EdgeLength(w, longest)) longest = k;
                        ok = PlanEdits.Edit(d, "Split", p => !BuildingPlanOps.InsertCorner(p, wall, w.corners[longest].edge, BuildingPlanOps.EdgeLength(w, longest) / 2).IsNone);
                        break;
                    case 2: ok = PlanEdits.Edit(d, "Window", p => !BuildingPlanOps.AddOpening(p, wall, w.corners[w.corners.Count - 1].edge, 0.3f, 0.2f, 0.2f).IsNone); break;
                    default: ok = PlanEdits.Edit(d, "Turn", p => BuildingPlanOps.Reverse(p, wall)); break;
                }
                Assert.IsTrue(ok, "edit " + i);
                states.Add(JsonUtility.ToJson(d.Plan));
            }
            for (int i = 100; i > 0; i--)
            {
                Undo.PerformUndo();
                Assert.AreEqual(states[i - 1], JsonUtility.ToJson(d.Plan), "undo to " + (i - 1));
                Assert.IsTrue(d.Usable);
            }
            for (int i = 1; i <= 100; i++)
            {
                Undo.PerformRedo();
                Assert.AreEqual(states[i], JsonUtility.ToJson(d.Plan), "redo to " + i);
            }
            Assert.IsTrue(d.TryFind(d.Plan.openings[d.Plan.openings.Count - 1].id, out _), "the index follows Undo and Redo");
        }

        [Test]
        public void SaveAndReopen_KeepsEveryIdExactly()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = new GameObject("Saved Plan").AddComponent<BuildingData>();
            Room(d);
            string json = JsonUtility.ToJson(d.Plan);
            path = AssetDatabase.GenerateUniqueAssetPath("Assets/PlanTest_" + System.Guid.NewGuid().ToString("N") + ".unity");
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var back = scene.GetRootGameObjects()[0].GetComponent<BuildingData>();
            Assert.AreEqual(json, JsonUtility.ToJson(back.Plan));
            Assert.IsTrue(back.Usable);
        }

        [Test]
        public void ACopy_GetsABuildingIdOfItsOwn_KeepsItsPartIds_AndIsEditedAlone()
        {
            var d = Make();
            var (wall, _) = Room(d);
            var copy = Object.Instantiate(d.gameObject).GetComponent<BuildingData>();
            made.Add(copy.gameObject);
            Assert.IsTrue(BuildingIds.Claim(copy));
            Assert.AreNotEqual(d.Id, copy.Id);
            Assert.IsFalse(BuildingIds.Claim(d), "the first keeps its id");
            Assert.AreEqual(wall, copy.Plan.walls[0].id);

            string before = JsonUtility.ToJson(d.Plan);
            var c = copy.Plan.walls[0].corners[1];
            Assert.IsTrue(PlanEdits.Edit(copy, "Move", p => BuildingPlanOps.MoveCorner(p, wall, c.id, new Vector2(14, 0))));
            Assert.IsTrue(PlanEdits.Edit(copy, "Remove", p => BuildingPlanOps.RemoveWall(p, wall)));
            Assert.AreEqual(before, JsonUtility.ToJson(d.Plan));
            Assert.AreEqual(0, copy.Plan.walls.Count);
        }

        [Test]
        public void AddingAndRemovingCorners_KeepsAnOpeningWhereItIs()
        {
            var d = Make();
            var (wall, window) = Room(d);
            var first = Opening(d, window).edge;
            var at = Where(d, window);

            PartId added = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Split", p => !(added = BuildingPlanOps.InsertCorner(p, wall, first, 5f)).IsNone));
            var moved = Opening(d, window);
            Assert.AreNotEqual(first, moved.edge, "past the new corner: on the second part");
            Assert.AreEqual(2f, moved.along, 1e-4f);
            Assert.That(Vector2.Distance(at, Where(d, window)), Is.LessThan(1e-4f));

            Assert.IsTrue(PlanEdits.Edit(d, "Join", p => BuildingPlanOps.RemoveCorner(p, wall, added)));
            Assert.AreEqual(first, Opening(d, window).edge);
            Assert.AreEqual(7f, Opening(d, window).along, 1e-4f);

            Assert.IsTrue(PlanEdits.Edit(d, "Turn", p => BuildingPlanOps.Reverse(p, wall)));
            Assert.AreEqual(first, Opening(d, window).edge, "an edge keeps its id when the wall turns round");
            Assert.IsTrue(Opening(d, window).faceBack);
            Assert.That(Vector2.Distance(at, Where(d, window)), Is.LessThan(1e-4f));

            // a corner off the line: the opening stays on the joined edge, at the nearest place
            var w = BuildingPlanOps.Wall(d.Plan, wall);
            int start = BuildingPlanOps.EdgeStart(w, first);
            var far = w.corners[(start + 1) % w.corners.Count].id;
            Assert.IsTrue(PlanEdits.Edit(d, "Join", p => BuildingPlanOps.RemoveCorner(p, wall, far)));
            Assert.IsTrue(d.TryFind(Opening(d, window).edge, out var e) && e.kind == PartKind.Edge);
            Assert.AreEqual(3, BuildingPlanOps.Wall(d.Plan, wall).corners.Count);
        }

        [Test]
        public void AnOpenWallsEndCorner_WithAnOpeningOnItsEdge_IsNotRemoved()
        {
            var d = Make();
            PartId wall = default, door = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Wall", p =>
            {
                wall = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 4) }, false);
                door = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[0].edge, 2f, 0.9f, 2.1f, 0f, OpeningKind.Door);
                return true;
            }));
            string before = JsonUtility.ToJson(d.Plan);
            var w = BuildingPlanOps.Wall(d.Plan, wall);
            Assert.IsFalse(PlanEdits.Edit(d, "Remove", p => BuildingPlanOps.RemoveCorner(p, wall, w.corners[0].id)));
            Assert.AreEqual(before, JsonUtility.ToJson(d.Plan));
            Assert.IsTrue(PlanEdits.Edit(d, "Remove", p => BuildingPlanOps.RemoveCorner(p, wall, w.corners[2].id)), "the other end has none");
            Assert.IsTrue(BuildingPlanOps.Wall(d.Plan, wall).corners[1].edge.IsNone);
            Assert.IsTrue(d.TryFind(door, out _));
        }

        [Test]
        public void APlanOfAnotherVersion_OrBroken_IsRefusedAndLeftAsItIs()
        {
            var d = Make();
            var (wall, _) = Room(d);
            d.Plan.schema = BuildingPlan.Current + 1;
            d.Changed();
            string newer = JsonUtility.ToJson(d.Plan);
            Assert.IsFalse(d.Usable);
            Assert.IsFalse(d.TryFind(wall, out _));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("another version or broken"));
            Assert.IsFalse(PlanEdits.Edit(d, "Move", p => BuildingPlanOps.RemoveWall(p, wall)));
            Assert.AreEqual(newer, JsonUtility.ToJson(d.Plan));

            d.Plan.schema = BuildingPlan.Current;
            d.Plan.openings.Add(d.Plan.openings[0]); // the same id twice
            d.Changed();
            var problems = new List<string>();
            Assert.IsFalse(BuildingPlanOps.Validate(d.Plan, problems));
            StringAssert.Contains("already taken", problems[0]);
            Assert.IsFalse(d.Usable);
        }

        [Test]
        public void AnEditThatWouldBreakThePlan_ChangesNothing()
        {
            var d = Make();
            var (wall, _) = Room(d);
            string before = JsonUtility.ToJson(d.Plan);
            Assert.IsFalse(PlanEdits.Edit(d, "Bad", p => { BuildingPlanOps.Wall(p, wall).thickness = -1f; return true; }));
            Assert.AreEqual(before, JsonUtility.ToJson(d.Plan));
            Assert.IsTrue(d.Usable);
        }

        [Test]
        public void APartRef_FindsItsPartAgainAfterUndo_AndNeverAnother()
        {
            var d = Make();
            var (wall, window) = Room(d);
            var r = new PartRef(d, window);
            Assert.IsTrue(r.TryResolve(out var part) && part.kind == PartKind.Opening);

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanEdits.Edit(d, "Delete", p => BuildingPlanOps.RemoveOpening(p, window)));
            Assert.IsFalse(r.TryResolve(out _));
            Undo.IncrementCurrentGroup();
            PartId other = default;
            Assert.IsTrue(PlanEdits.Edit(d, "New", p => !(other = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[1].edge, 3f, 1f, 1f)).IsNone));
            Assert.AreNotEqual(window, other);
            Assert.IsFalse(r.TryResolve(out _), "a new opening is not the deleted one");

            Undo.PerformUndo();
            Undo.PerformUndo();
            Assert.IsTrue(r.TryResolve(out part) && part.kind == PartKind.Opening);
            Assert.AreEqual(window, d.Plan.openings[part.index].id);
        }
    }
}
