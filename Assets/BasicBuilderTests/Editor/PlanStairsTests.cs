using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M4: stairs on 3.0 buildings. Drawn by their foot and the way up, tied to the level they arrive at by its id (their
    /// rise follows its height), stairwells made from the plan in every floor they come up through, railings that follow them.
    /// </summary>
    public class PlanStairsTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        BackendKind pref;

        [SetUp]
        public void SetUp()
        {
            pref = BuilderContext.NewBuildingSystem;
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            BuilderContext.NewBuildingSystem = pref;
            BuilderContext.Refresh();
        }

        // a w x d house of `storeys` levels (3 m apart, 0.2 m slabs): a closed wall and a floor following it on each
        internal static BuildingData House(List<GameObject> made, float x, float w, float d, int storeys)
        {
            var go = new GameObject("Stairs test house");
            go.transform.position = new Vector3(x, 0f, 0f);
            made.Add(go);
            var b = go.AddComponent<BuildingData>();
            PlanEdits.Edit(b, "House", p =>
            {
                while (p.levels.Count < storeys) BuildingPlanOps.AddLevel(p, p.levels.Count, p.levels.Count * 3f, 3f, 0.2f);
                foreach (var l in p.levels.ToList())
                {
                    var wall = BuildingPlanOps.AddWall(p, l.id, new[] { new Vector2(0f, 0f), new Vector2(w, 0f), new Vector2(w, d), new Vector2(0f, d) }, true, 0.2f);
                    BuildingPlanOps.AddFloorUnder(p, wall);
                }
                return true;
            });
            for (int i = 0; i < b.Plan.levels.Count; i++) { var l = b.Plan.levels[i]; l.height = 3f; b.Plan.levels[i] = l; }
            PlanMeshes.Build(b);
            Undo.IncrementCurrentGroup();
            return b;
        }

        DrawTarget On(BuildingData d)
        {
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            Assume.That(t.IsPlan && t.data == d);
            return t;
        }

        [Test]
        public void DrawnStairs_GoUpToTheNextLevel_ByItsId_OneUndoStep()
        {
            var d = House(made, 0f, 6f, 6f, 2);
            var t = On(d);
            var foot = d.transform.TransformPoint(new Vector3(1f, 0f, 1f));
            var id = PlanDraw.Stairs(t, foot, foot + Vector3.right * 2f, StairPreset.Straight);
            Assert.IsFalse(id.IsNone, PlanDraw.Refusal);
            var p = d.Plan;
            var st = BuildingPlanOps.Stairs(p, id);
            Assert.AreEqual(p.levels[1].id, st.toLevel, "tied to the level above by its id");
            Assert.AreEqual(90f, st.rotation, 1e-3f, "going up towards the second click");
            Assert.AreEqual(new Vector2(1f, 1f), st.position);
            Assert.AreEqual(3f, PlanGeometry.StairsRise(p, st), 1e-4f);
            Assert.AreEqual(1, p.railings.Count(r => r.stairs == id), "a railing on them");
            Assert.AreEqual(id, BuilderContext.ActivePlanPart.id, "selected");
            Undo.PerformUndo();
            Assert.AreEqual(0, d.Plan.stairs.Count, "one undo");
            Assert.AreEqual(0, d.Plan.railings.Count);
        }

        [Test]
        public void TheirRise_FollowsTheLevelsHeight_AndTheLevelTheyGoTo()
        {
            var d = House(made, 40f, 8f, 7f, 3);
            var p0 = d.Plan;
            var id = DirectEdit.AddStairs(d, p0.levels[0].id, new Vector2(1f, 1f));
            Assert.AreEqual(3f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // the ground floor 3.4 m high: the levels above move up, the stairs rise with it
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, q.levels[0].id, 3.4f)));
            Assert.AreEqual(3.4f, d.Plan.levels[1].elevation, 1e-4f);
            Assert.AreEqual(6.4f, d.Plan.levels[2].elevation, 1e-4f, "every level above moves");
            Assert.AreEqual(3.4f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // up two storeys
            Assert.IsTrue(PlanFields.Commit(d, "To", q => BuildingPlanOps.Stairs(q, id).toLevel = q.levels[2].id));
            Assert.AreEqual(6.4f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // the level they went to is gone: up to the next one
            Assert.IsTrue(PlanFields.Commit(d, "To", q => BuildingPlanOps.Stairs(q, id).toLevel = PartId.New()));
            Assert.AreEqual(3.4f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // the mesh is as high
            Assert.IsTrue(PlanMeshes.TryPicking(d, out var pk));
            float top = float.MinValue;
            foreach (var v in d.GetComponent<MeshFilter>().sharedMesh.vertices) top = Mathf.Max(top, v.y);
            Assert.GreaterOrEqual(top, 3.4f - 1e-3f);
        }

        [Test]
        public void OldFloors_CutStairwells()
        {
            var f = JsonUtility.FromJson<PlanFloor>("{}");
            Assert.IsTrue(f.stairwells, "a floor saved before M4 cuts its stairwells");
            Assert.AreEqual(2.1f, f.headroom, 1e-4f);
        }
    }
}
