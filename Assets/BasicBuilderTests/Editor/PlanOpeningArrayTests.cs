using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.9b: an opening's arrays: a Linear row along its side and a Fill Wall spread between margins, both live.</summary>
    public class PlanOpeningArrayTests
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

        // a 12 x 6 house, a 1.2 m window on its first side and an array of it
        (BuildingData d, PartId window, PartId array) Window(float x, ArrayType type, bool trim = false)
        {
            var d = PlanStairsTests.House(made, x, 12f, 6f, 1);
            var win = PartId.None; var arr = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Window", q =>
            {
                var w = q.walls[0];
                win = BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 3f, 1.2f, 1.2f, 0.9f, OpeningKind.Window);
                if (trim) { var o = q.openings[0]; o.trim = true; o.trimWidth = 0.1f; q.openings[0] = o; }
            }));
            Assert.IsTrue(PlanFields.Commit(d, "Array", q =>
            {
                arr = BuildingPlanOps.AddArray(q, new[] { win }, 4, Vector3.zero);
                var a = BuildingPlanOps.Array(q, arr);
                a.type = type; a.fitByCount = true; a.startMargin = a.endMargin = 1f; a.spacing = 2f;
            }));
            return (d, win, arr);
        }

        static List<float> Alongs(BuildingData d, PartId edge) => PlanArrays.Resolved(d).openings.Where(o => o.edge == edge).Select(o => o.along).OrderBy(v => v).ToList();

        static float Side(BuildingData d) => BuildingPlanOps.EdgeLength(d.Plan.walls[0], 0);

        [Test]
        public void AFilledWall_SpreadsBetweenItsMargins_TheSourceAmongThem_AgainWhenTheWallChanges()
        {
            var (d, win, arr) = Window(4000f, ArrayType.FillWall);
            var edge = d.Plan.walls[0].corners[0].edge;
            float L = Side(d);
            var at = Alongs(d, edge);
            Assert.AreEqual(4, at.Count);
            Assert.AreEqual(1.6f, at[0], 1e-4f, "the first one's outer edge on the margin");
            Assert.AreEqual(L - 1.6f, at[3], 1e-4f);
            Assert.AreEqual(1.6f, PlanArrays.Resolved(d).openings.Find(o => o.id == win).along, 1e-4f, "the source is the first");

            // the wall longer: spread again
            Assert.IsTrue(PlanFields.Commit(d, "Longer", q => { var w = q.walls[0]; for (int k = 0; k < w.corners.Count; k++) { var c = w.corners[k]; if (c.position.x > 1f) { c.position.x += 2f; w.corners[k] = c; } } }));
            Assert.AreEqual(Side(d) - 1.6f, Alongs(d, edge)[3], 1e-4f);

            // spaced: as many as fit
            Assert.IsTrue(PlanFields.Commit(d, "Spaced", q => { var a = BuildingPlanOps.Array(q, arr); a.fitByCount = false; a.spacing = 2f; }));
            int fit = Mathf.FloorToInt((Side(d) - 3.2f) / 2f + 1e-4f) + 1;
            Assert.AreEqual(fit, Alongs(d, edge).Count);

            // too many to fit: refused, the plan as it was
            Assert.IsTrue(PlanFields.Commit(d, "Fit", q => { var a = BuildingPlanOps.Array(q, arr); a.fitByCount = true; a.countX = 4; }));
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsFalse(PlanFields.Commit(d, "Many", q => BuildingPlanOps.Array(q, arr).countX = 40));
            Assert.AreEqual(4, BuildingPlanOps.Array(d.Plan, arr).countX);
            StringAssert.Contains("does not fit", BuilderToolRouter.LastRefusal);
        }

        [Test]
        public void ItsMargins_AreFromTheOuterEdges_TrimIncluded()
        {
            var (d, win, arr) = Window(4040f, ArrayType.FillWall, trim: true);
            var at = Alongs(d, d.Plan.walls[0].corners[0].edge);
            Assert.AreEqual(1f + 0.7f, at[0], 1e-4f);
        }

        [Test]
        public void ALinearRow_StaysOnItsSide_SpacingApart_ItsIdsKept()
        {
            var (d, win, arr) = Window(4080f, ArrayType.Linear);
            Assert.IsTrue(PlanFields.Commit(d, "Count", q => BuildingPlanOps.Array(q, arr).countX = 3));
            var edge = d.Plan.walls[0].corners[0].edge;
            CollectionAssert.AreEqual(new[] { 3f, 5f, 7f }, Alongs(d, edge));
            var ids = PlanArrays.Resolved(d).openings.Select(o => o.id).ToList();
            Assert.IsTrue(PlanFields.Commit(d, "Move", q => { var o = q.openings[0]; o.along = 2.5f; q.openings[0] = o; }));
            CollectionAssert.AreEqual(ids, PlanArrays.Resolved(d).openings.Select(o => o.id).ToList());
            CollectionAssert.AreEqual(new[] { 2.5f, 4.5f, 6.5f }, Alongs(d, edge));
            // a copy picked: its source is the window
            Assert.IsTrue(PlanArrays.CopyOf(d, ids[ids.Count - 1], out var c));
            Assert.AreEqual(win, c.source);
            Assert.AreEqual(0, PlanArrays.SourceIndex(d, PartKind.Opening, PlanArrays.Resolved(d).openings.Count - 1));
        }

        [Test]
        public void SplittingItsSide_KeepsTheArray_OrIsRefusedWithWhy()
        {
            var (d, win, arr) = Window(4120f, ArrayType.FillWall);
            Assert.IsTrue(PlanFields.Commit(d, "Two", q => BuildingPlanOps.Array(q, arr).countX = 2));
            var edge = d.Plan.walls[0].corners[0].edge;
            // split at 8 m: the source's part is 8 m long, two fit on it
            Assert.IsTrue(PlanEdits.Edit(d, "Split", q => !BuildingPlanOps.InsertCorner(q, q.walls[0].id, edge, 8f).IsNone));
            Assert.AreEqual(2, Alongs(d, edge).Count, "on the source's part of the side");
            Assert.AreEqual(8f - 1.6f, Alongs(d, edge)[1], 1e-4f);
            Assert.IsNotNull(BuildingPlanOps.Array(d.Plan, arr), "still its array");
            // split at 4 m: no room for two on its part: refused, said why
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsFalse(PlanEdits.Edit(d, "Split", q => !BuildingPlanOps.InsertCorner(q, q.walls[0].id, edge, 4f).IsNone));
            StringAssert.Contains("does not fit", BuilderToolRouter.LastRefusal);
        }

        [Test]
        public void AnOpeningsArray_IsLinearOrFillWall_OfItAlone_NotOfAUsersPrefab()
        {
            var (d, win, arr) = Window(4160f, ArrayType.Linear);
            Assert.IsFalse(PlanFields.Commit(d, "Grid", q => BuildingPlanOps.Array(q, arr).type = ArrayType.Grid));
            Assert.IsFalse(PlanFields.Commit(d, "Two", q => BuildingPlanOps.Array(q, arr).sources.Add(q.walls[0].id)));
            var prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(prefab);
            Assert.IsFalse(PlanFields.Commit(d, "Prefab", q => { var o = q.openings[0]; o.fill = OpeningFill.Prefab; o.prefab = prefab; q.openings[0] = o; }));
            Assert.IsTrue(PlanArrays.Copies(d.Plan, win));
            Assert.IsTrue(PlanInspector.MakeArray(d, win, ArrayType.Grid).IsNone, "no grid of openings");
        }
    }
}
