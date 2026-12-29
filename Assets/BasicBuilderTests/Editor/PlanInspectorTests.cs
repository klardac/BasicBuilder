using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M1: the shared selection (ids, not triangles; no Undo step; Unity's selection unchanged) and the 3.0 inspector (one
    /// drawing for both ways in; every change one Undo step through PlanEdits; a drag previews and commits once; Esc and bad
    /// values leave the plan whole; a material swap makes no geometry again).
    /// </summary>
    public class PlanInspectorTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
        }

        [TearDown]
        public void TearDown()
        {
            PlanFields.Drag.Cancel();
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            foreach (var w in Resources.FindObjectsOfTypeAll<BasicBuilderInspector>()) w.Close();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        BuildingData Sample(float x)
        {
            var d = DirectEdit.CreateRoofedSample();
            d.transform.position = new Vector3(x, 0f, 0f);
            made.Add(d.gameObject);
            foreach (var o in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None)) if (!made.Contains(o.gameObject)) made.Add(o.gameObject);
            return d;
        }

        static PartId Edge(BuildingData d, int wall = 0) => d.Plan.walls[wall].corners[0].edge;

        [Test]
        public void Selection_IsIds_WithThePartAndThePiecePicked()
        {
            var d = Sample(0f);
            var p = d.Plan;
            var s = BuilderSelection.Of(d, Edge(d));
            Assert.AreEqual(PartKind.Wall, s.PartKind);
            Assert.AreEqual(p.walls[0].id, s.PartId);
            Assert.AreEqual(SubElementKind.WallFace, s.SubElementKind);
            Assert.AreEqual(Edge(d), s.SubElementId);
            Assert.AreEqual(p.walls[0].level, s.LevelId);
            s = BuilderSelection.Of(d, p.walls[0].corners[1].id);
            Assert.AreEqual(SubElementKind.Corner, s.SubElementKind);
            if (p.openings.Count > 0)
            {
                s = BuilderSelection.Of(d, p.openings[0].id);
                Assert.AreEqual(PartKind.Opening, s.PartKind);
            }
            if (p.roofs.Count > 0)
            {
                s = BuilderSelection.Of(d, p.roofs[0].corners.Count > 0 ? p.roofs[0].corners[0].edge : p.roofs[0].id);
                Assert.AreEqual(PartKind.Roof, s.PartKind);
            }
            Assert.IsTrue(BuilderSelection.Of(d, PartId.New()).IsNone, "an id not in the plan selects nothing");
        }

        [Test]
        public void DeletingTheSelectedPart_IsOneUndoStep_AndAWallOthersNeedIsKept()
        {
            var d = Sample(40f);
            var p = d.Plan;
            Assume.That(p.openings.Count, Is.GreaterThan(0));
            var opening = p.openings[0].id;
            int count = p.openings.Count;
            Undo.IncrementCurrentGroup();
            DirectEdit.SelectId(d, opening);
            Assert.IsNull(DirectEdit.DeleteSelected());
            Assert.AreEqual(count - 1, d.Plan.openings.Count);
            Assert.IsFalse(DirectEdit.SelectedPart(out _, out _), "the selection goes with the part");
            Assert.IsTrue(BuilderSelection.Current.IsNone, "and the inspector shows nothing of it");
            Undo.PerformUndo();
            Assert.AreEqual(count, d.Plan.openings.Count, "one undo brings it back");
            Assert.IsTrue(d.TryFind(opening, out _), "with its id");

            // a wall a floor, roof or room follows is not deleted by Delete
            var linked = d.Plan.walls.First(w => d.Plan.floors.Any(f => f.follow == w.id) || d.Plan.roofs.Any(r => r.follow == w.id) || d.Plan.rooms.Any(r => r.sides.Any(x => x.wall == w.id)));
            int walls = d.Plan.walls.Count;
            DirectEdit.SelectId(d, linked.corners[0].edge);
            StringAssert.Contains("depend on this wall", DirectEdit.DeleteSelected());
            Assert.AreEqual(walls, d.Plan.walls.Count);
        }

        [Test]
        public void ATypedChange_IsOneUndoStep()
        {
            var d = Sample(80f);
            float was = d.Plan.walls[0].thickness;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Thickness", q => q.walls[0].thickness = 0.35f));
            Assert.AreEqual(0.35f, d.Plan.walls[0].thickness, 1e-5f);
            Undo.PerformUndo();
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f, "one undo takes it back");
            Assert.LessOrEqual(Undo.GetCurrentGroup(), group + 1);
        }

        [Test]
        public void ADrag_PreviewsWithoutChangingThePlan_AndCommitsOnce()
        {
            var d = Sample(120f);
            float was = d.Plan.walls[0].thickness;
            int rev = d.Revision;
            Undo.IncrementCurrentGroup();
            var id = d.Plan.walls[0].id;
            var times = new List<double>();
            var sw = new System.Diagnostics.Stopwatch();
            // M9.0: which steps a garbage collection ran in, and how much managed memory each step took
            var collected = new List<int>();
            long heap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(), grew = 0;
            for (int k = 1; k <= 40; k++)
            {
                float v = was + k * 0.005f;
                int gc = System.GC.CollectionCount(0);
                long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                sw.Restart();
                PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = v, PartKind.Wall, 0, id);
                sw.Stop();
                times.Add(sw.Elapsed.TotalMilliseconds);
                if (System.GC.CollectionCount(0) != gc) collected.Add(k - 1);
                else grew += System.Math.Max(0, UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before);
            }
            var steps = new List<double>(times);
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f, "the plan is unchanged while dragging");
            Assert.AreEqual(rev, d.Revision, "and no change was made");
            Assert.AreEqual(was + 0.2f, PlanFields.Drag.plan.walls[0].thickness, 1e-4f, "the preview follows the slider");
            StringAssert.Contains("(editing)", d.GetComponent<MeshFilter>().sharedMesh.name, "the building shows the preview");

            PlanFields.Drag.Commit(); // the mouse let go
            Assert.AreEqual(was + 0.2f, d.Plan.walls[0].thickness, 1e-4f);
            Assert.IsFalse(PlanFields.Drag.Active);
            Undo.PerformUndo();
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f, "the whole drag is one undo step");

            times.Sort();
            double p95 = times[(int)(times.Count * 0.95)];
            string slow = string.Join(", ", Enumerable.Range(0, steps.Count).Where(i => steps[i] >= p95).Select(i => $"step {i + 1} {steps[i]:0.000} ms{(collected.Contains(i) ? " (GC)" : "")}"));
            System.IO.File.AppendAllText("Logs/inspector_drag_timing.md", $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss} wall thickness drag, roofed sample: P50 {times[times.Count / 2]:0.000} ms, P95 {p95:0.000} ms, max {times[times.Count - 1]:0.000} ms; GC in {collected.Count} of 40 steps; {grew / 40 / 1024.0:0.0} KB managed per step without GC; slowest: {slow}\n");
            Assert.LessOrEqual(p95, 5.0, "a drag step within 5 ms");
        }

        [Test]
        public void Esc_DropsTheDrag_AndABadValueStopsAtTheLastGoodOne()
        {
            var d = Sample(160f);
            float was = d.Plan.walls[0].thickness;
            var id = d.Plan.walls[0].id;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = 0.4f, PartKind.Wall, 0, id);
            PlanFields.Drag.Cancel();
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f, "Esc: as it was");
            Assert.AreEqual(group, Undo.GetCurrentGroup(), "and no undo step");
            Assert.IsFalse(d.GetComponent<MeshFilter>().sharedMesh.name.Contains("(editing)"), "the preview is gone");

            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = 0.3f, PartKind.Wall, 0, id);
            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = 0f, PartKind.Wall, 0, id); // a wall of no thickness
            Assert.AreEqual(0.3f, PlanFields.Drag.plan.walls[0].thickness, 1e-5f, "stays at the last good value");
            StringAssert.Contains("would break", PlanFields.Refused);
            PlanFields.Drag.Commit();
            Assert.AreEqual(0.3f, d.Plan.walls[0].thickness, 1e-5f);
        }

        [Test]
        public void ADrag_IsNeverAppliedToABuildingThatChangedUnderIt()
        {
            var d = Sample(280f);
            float was = d.Plan.walls[0].thickness;
            var id = d.Plan.walls[0].id;
            Undo.IncrementCurrentGroup();
            // another change while dragging (a script, another window): the drag is dropped, not applied over it
            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = 0.4f, PartKind.Wall, 0, id);
            PlanFields.Commit(d, "Height", q => { q.walls[0].autoHeight = false; q.walls[0].height = 2.5f; });
            PlanFields.Drag.Commit();
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f);
            Assert.AreEqual(2.5f, d.Plan.walls[0].height, 1e-5f);

            // Undo / Redo ends it
            Undo.IncrementCurrentGroup();
            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = 0.4f, PartKind.Wall, 0, id);
            Undo.PerformUndo();
            Assert.IsFalse(PlanFields.Drag.Active, "undo ends the drag");
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f);

            // so does another selection, with no Undo step
            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = 0.4f, PartKind.Wall, 0, id);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            DirectEdit.SelectId(d, d.Plan.walls[0].corners[0].edge);
            Assert.IsFalse(PlanFields.Drag.Active, "a selection change ends the drag");
            Assert.AreEqual(was, d.Plan.walls[0].thickness, 1e-5f);
            Assert.AreEqual(group, Undo.GetCurrentGroup());
            Assert.IsFalse(d.GetComponent<MeshFilter>().sharedMesh.name.Contains("(editing)"), "and its preview is gone");
        }

        [Test]
        public void AMaterialSwap_MakesNoGeometryAgain()
        {
            var d = Sample(200f);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var a = new Material(shader) { name = "Inspector Test A" };
            var b = new Material(shader) { name = "Inspector Test B" };
            try
            {
                PlanFields.Commit(d, "Front", q => q.walls[0].frontMaterial = a);
                int meshed = PlanMeshes.WallsMeshed;
                PlanFields.Commit(d, "Front", q => q.walls[0].frontMaterial = b);
                Assert.AreEqual(meshed, PlanMeshes.WallsMeshed, "the same geometry, another material");
                Assert.IsTrue(d.GetComponent<MeshRenderer>().sharedMaterials.Contains(b), "the renderer has the new material");
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void TheInspector_DrawsEveryPart_AndMakesNoObject()
        {
            var d = Sample(240f);
            // every kind of part: a roof window, stairs (with their railing), a floor hole
            var level = d.Plan.levels[0].id;
            if (d.Plan.roofs.Count > 0) DirectEdit.AddRoofPart(d, d.Plan.roofs[0].id, RoofPartKind.Window, Vector2.zero);
            DirectEdit.AddStairs(d, level, new Vector2(0.5f, 0.5f));
            if (d.Plan.floors.Count > 0) DirectEdit.AddHole(d, d.Plan.floors[0].id, new Vector2(-1f, -0.5f));
            if (d.Plan.railings.Count == 0 && d.Plan.stairs.Count > 0)
                PlanFields.Commit(d, "Railing", q => q.railings.Add(new PlanRailing { id = PartId.New(), level = level, stairs = q.stairs[0].id }));
            var p = d.Plan;
            BasicBuilderInspector.Open();
            var window = Resources.FindObjectsOfTypeAll<BasicBuilderInspector>().First();
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assume.That(repaint, Is.Not.Null);
            var ids = new List<PartId> { p.levels[0].id, p.walls[0].id, p.walls[0].corners[0].edge, p.walls[0].corners[0].id };
            ids.AddRange(p.openings.Select(o => o.id));
            ids.AddRange(p.floors.Select(f => f.id));
            ids.AddRange(p.floors.SelectMany(f => f.holes).Select(h => h.id));
            ids.AddRange(p.rooms.Select(r => r.id));
            ids.AddRange(p.roofs.Select(r => r.id));
            ids.AddRange(p.roofs.SelectMany(r => r.parts).Select(r => r.id));
            ids.AddRange(p.stairs.Select(s => s.id));
            ids.AddRange(p.railings.Select(r => r.id));
            int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            var kinds = new HashSet<PartKind>();
            foreach (var id in ids)
            {
                DirectEdit.SelectId(d, id);
                Assert.AreEqual(id, BuilderContext.ActivePlanPart.id);
                kinds.Add(BuilderSelection.Current.PartKind);
                repaint.Invoke(window, null);
            }
            DirectEdit.ClearSelection();
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            repaint.Invoke(window, null);
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length, "drawing makes no object");
            LogAssert.NoUnexpectedReceived();
            System.IO.File.WriteAllText("Logs/inspector_parts.md", "# Inspector: parts drawn\n" + string.Join(", ", kinds));
            foreach (var k in new[] { PartKind.Level, PartKind.Wall, PartKind.Opening, PartKind.Floor, PartKind.Room, PartKind.Roof, PartKind.RoofPart, PartKind.Stairs, PartKind.Railing })
                Assert.IsTrue(kinds.Contains(k), $"{k} drawn");
        }
    }
}
