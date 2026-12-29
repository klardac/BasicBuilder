using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.9d: cutters through more levels: up to a level (both in), Manual Height or Span Levels, a level deleted.</summary>
    public class PlanCutterLevelsTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        // a house of three levels (3 m, 0.2 m slabs), a 2 x 2 box cutter at (5, 3) on the ground level
        (BuildingData d, PartId cutter) Three(float x, CutTargetMode mode = CutTargetMode.EntireLevel)
        {
            var d = PlanStairsTests.House(made, x, 10f, 6f, 3);
            var cut = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Cutter", q =>
                cut = BuildingPlanOps.AddCutter(q, q.levels.OrderBy(l => l.elevation).First().id, new PlanCutter { position = new Vector3(5f, 1.5f, 3f), size = new Vector3(2f, 1f, 2f), targetMode = mode })));
            PlanMeshes.Build(d);
            return (d, cut);
        }

        static List<PlanLevel> Up(BuildingData d) => d.Plan.levels.OrderBy(l => l.elevation).ToList();

        static bool Cuts(BuildingData d, PlanCutter c, PartKind kind, int index)
        {
            var box = new Bounds(new Vector3(5f, 0f, 3f), new Vector3(100f, 100f, 100f));
            var l = PlanCutters.For(d.Plan, kind, index, box);
            return l != null && l.Exists(x => x.id == c.id);
        }

        [Test]
        public void UpToALevel_ItReachesBothAndThoseBetween_SpanLevelsFollowsTheirHeights()
        {
            var (d, id) = Three(6000f);
            var up = Up(d);
            var c = BuildingPlanOps.Cutter(d.Plan, id);
            int floor1 = d.Plan.floors.FindIndex(f => f.level == up[1].id), floor2 = d.Plan.floors.FindIndex(f => f.level == up[2].id);
            Assume.That(floor1, Is.GreaterThanOrEqualTo(0));
            Assert.IsFalse(Cuts(d, c, PartKind.Floor, floor1), "its own level only, as before");
            Assert.IsFalse(PlanCutters.Reaches(d.Plan, c, up[1].id));

            Assert.IsTrue(PlanFields.Commit(d, "Span", q => { var x = BuildingPlanOps.Cutter(q, id); x.toLevel = up[1].id; x.heightMode = CutterHeight.SpanLevels; }));
            c = BuildingPlanOps.Cutter(d.Plan, id);
            Assert.IsTrue(PlanCutters.Reaches(d.Plan, c, up[0].id) && PlanCutters.Reaches(d.Plan, c, up[1].id));
            Assert.IsFalse(PlanCutters.Reaches(d.Plan, c, up[2].id), "not past it");
            PlanCutters.Span(d.Plan, c, out float y0, out float y1);
            Assert.AreEqual(up[0].elevation, y0, 2e-3f, "from its level's floor");
            Assert.AreEqual(up[1].elevation + PlanGeometry.ClearHeight(d.Plan, up[1]), y1, 2e-3f, "to the underside of the slab over its Up To");
            Assert.IsTrue(Cuts(d, c, PartKind.Floor, floor1), "through the floor between");
            if (floor2 >= 0) Assert.IsFalse(Cuts(d, c, PartKind.Floor, floor2));

            // the level higher: it follows
            Assert.IsTrue(PlanFields.Commit(d, "Taller", q => { int k = q.levels.FindIndex(l => l.id == up[1].id); var l = q.levels[k]; l.height = 4f; q.levels[k] = l; BuildingPlanOps.Stack(q); }));
            c = BuildingPlanOps.Cutter(d.Plan, id);
            var lv = d.Plan.levels.Find(l => l.id == up[1].id);
            PlanCutters.Span(d.Plan, c, out _, out y1);
            Assert.AreEqual(lv.elevation + PlanGeometry.ClearHeight(d.Plan, lv), y1, 2e-3f);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void SelectedParts_CutsOnlyThoseListed_OnAnyOfItsLevels_NoneNothing()
        {
            var (d, id) = Three(6040f, CutTargetMode.SelectedParts);
            var up = Up(d);
            int floor1 = d.Plan.floors.FindIndex(f => f.level == up[1].id);
            int wall0 = d.Plan.walls.FindIndex(w => w.level == up[0].id);
            Assert.IsTrue(PlanFields.Commit(d, "Span", q => { var x = BuildingPlanOps.Cutter(q, id); x.toLevel = up[1].id; x.heightMode = CutterHeight.SpanLevels; }));
            var c = BuildingPlanOps.Cutter(d.Plan, id);
            Assert.IsFalse(Cuts(d, c, PartKind.Floor, floor1), "none listed: nothing");
            Assert.IsFalse(Cuts(d, c, PartKind.Wall, wall0));
            var fid = d.Plan.floors[floor1].id;
            Assert.IsTrue(PlanFields.Commit(d, "Target", q => BuildingPlanOps.Cutter(q, id).targets.Add(fid)));
            c = BuildingPlanOps.Cutter(d.Plan, id);
            Assert.IsTrue(Cuts(d, c, PartKind.Floor, floor1));
            Assert.IsFalse(Cuts(d, c, PartKind.Wall, wall0), "not listed");
        }

        [Test]
        public void TheLevelItCutsUpToDeleted_TiedToTheNextOnTheWay_OrKeptAsManualHeight()
        {
            var (d, id) = Three(6080f);
            var up = Up(d);
            Assert.IsTrue(PlanFields.Commit(d, "Span", q => { var x = BuildingPlanOps.Cutter(q, id); x.toLevel = up[2].id; x.heightMode = CutterHeight.SpanLevels; }));
            CollectionAssert.AreEqual(new[] { id }, BuildingPlanOps.CuttersUpTo(d.Plan, up[2].id).Select(c => c.id).ToList());
            var before = JsonUtility.ToJson(d.Plan);
            PlanCutters.Span(d.Plan, BuildingPlanOps.Cutter(d.Plan, id), out float y0, out float y1);

            // Manual Height: the volume it cut kept
            Undo.IncrementCurrentGroup();
            Assert.IsNull(DirectEdit.DeleteLevel(d, up[2].id, relink: true, freezeCutters: true));
            var c = BuildingPlanOps.Cutter(d.Plan, id);
            Assert.AreEqual(CutterHeight.Manual, c.heightMode);
            Assert.AreEqual(up[1].id, c.toLevel, "up to the next level on the way back");
            PlanCutters.Span(d.Plan, c, out float m0, out float m1);
            Assert.AreEqual(y0, m0, 1e-4f); Assert.AreEqual(y1, m1, 1e-4f);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));

            // tied: still Span Levels, up to the next
            Undo.PerformUndo();
            Assert.AreEqual(before, JsonUtility.ToJson(d.Plan));
            Assert.IsNull(DirectEdit.DeleteLevel(d, up[2].id, relink: true, freezeCutters: false));
            c = BuildingPlanOps.Cutter(d.Plan, id);
            Assert.AreEqual(CutterHeight.SpanLevels, c.heightMode);
            Assert.AreEqual(up[1].id, c.toLevel);
            // and that one too: its own level only
            Assert.IsNull(DirectEdit.DeleteLevel(d, up[1].id, relink: true, freezeCutters: false));
            Assert.IsTrue(BuildingPlanOps.Cutter(d.Plan, id).toLevel.IsNone);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void ItsMesh_CutsTheFloorBetween_AndNoMore_WhenItGoesBack()
        {
            var (d, id) = Three(6120f);
            var up = Up(d);
            int Tris() => d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            int plain = Tris();
            Assert.IsTrue(PlanFields.Commit(d, "Span", q => { var x = BuildingPlanOps.Cutter(q, id); x.toLevel = up[1].id; x.heightMode = CutterHeight.SpanLevels; }));
            PlanMeshes.Build(d);
            Assert.AreNotEqual(plain, Tris(), "a hole in it");
            Assert.IsTrue(PlanFields.Commit(d, "Own", q => { var x = BuildingPlanOps.Cutter(q, id); x.toLevel = PartId.None; x.heightMode = CutterHeight.Manual; }));
            PlanMeshes.Build(d);
            Assert.AreEqual(plain, Tris(), "as it was: the old volume's part made again");
        }

        [Test]
        public void AnOldCutter_HasNoReachOfItsOwn_AndAGoneLevel_IsRefused()
        {
            var (d, id) = Three(6160f);
            var json = JsonUtility.ToJson(BuildingPlanOps.Cutter(d.Plan, id)).Replace(",\"toLevel\"", ",\"oldToLevel\"").Replace(",\"heightMode\":0", "");
            var old = JsonUtility.FromJson<PlanCutter>(json);
            Assert.IsTrue(old.toLevel.IsNone);
            Assert.AreEqual(CutterHeight.Manual, old.heightMode);
            Assert.IsFalse(PlanFields.Commit(d, "Gone", q => BuildingPlanOps.Cutter(q, id).toLevel = PartId.New()));
        }
    }
}
