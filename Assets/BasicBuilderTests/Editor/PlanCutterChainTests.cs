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
    /// M7.3b: the cutter edited cut alone on the others' cut (made on a worker thread when it is selected): the same solid as
    /// a whole cut (0.1 mm), the same cut faces' materials (overlapping cutters, faces on one plane); one cut a drag frame, none
    /// on letting go or for an edit elsewhere; a drag ended as it was changes nothing; a failed cut keeps the last good one.
    /// </summary>
    public class PlanCutterChainTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Material> mats = new List<Material>();

        [TearDown]
        public void TearDown()
        {
            PlanCutters.FailAll = false;
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) PlanMeshes.Prepare(g.GetComponent<BuildingData>(), PartId.None);
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            foreach (var m in mats) Object.DestroyImmediate(m);
            mats.Clear();
            BuilderContext.Refresh();
        }

        Material Colour(string name)
        {
            var m = new Material(BuilderSystem.DefaultMaterial(null)) { name = name };
            mats.Add(m);
            return m;
        }

        static bool Solid(BuildingData d, Vector3 local)
        {
            Physics.SyncTransforms();
            var world = d.transform.TransformPoint(local);
            if (Physics.CheckSphere(world, 0.05f)) return true;
            bool was = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                bool Hit(Vector3 dir) => Physics.Raycast(world, dir, 0.35f);
                return Hit(Vector3.right) && Hit(Vector3.left) || Hit(Vector3.forward) && Hit(Vector3.back);
            }
            finally { Physics.queriesHitBackfaces = was; }
        }

        // four cutters through the first wall (0,0)-(6,0): B and C overlap, on the same planes (top, bottom, sides), in other materials
        List<PartId> Cutters(BuildingData d)
        {
            var ids = new List<PartId>();
            var red = Colour("Red"); var blue = Colour("Blue");
            Assert.IsTrue(PlanFields.Commit(d, "Cutters", q =>
            {
                var lid = q.levels[0].id;
                PlanCutter C(float x, Material m) => new PlanCutter { position = new Vector3(x, 1.2f, 0f), size = new Vector3(0.8f, 1f, 0.6f), targetMode = CutTargetMode.AllWalls, material = m };
                ids.Add(BuildingPlanOps.AddCutter(q, lid, C(1.5f, null)));
                ids.Add(BuildingPlanOps.AddCutter(q, lid, C(3f, red)));
                ids.Add(BuildingPlanOps.AddCutter(q, lid, C(3.4f, blue)));
                ids.Add(BuildingPlanOps.AddCutter(q, lid, C(4.5f, null)));
            }));
            return ids;
        }

        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }

        // how far a's surface gets from b's (each of a's vertices and triangle middles to b's nearest triangle)
        static float Apart(Mesh a, Mesh b)
        {
            var bv = b.vertices; var bt = b.triangles; var av = a.vertices; var at = a.triangles;
            var points = new List<Vector3>(av);
            for (int i = 0; i < at.Length; i += 3) points.Add((av[at[i]] + av[at[i + 1]] + av[at[i + 2]]) / 3f);
            float worst = 0f;
            foreach (var p in points)
            {
                float best = float.MaxValue;
                for (int i = 0; i < bt.Length && best > 1e-9f; i += 3) best = Mathf.Min(best, (Closest(p, bv[bt[i]], bv[bt[i + 1]], bv[bt[i + 2]]) - p).sqrMagnitude);
                worst = Mathf.Max(worst, best);
            }
            return Mathf.Sqrt(worst);
        }

        static Dictionary<int, double> Areas(Mesh m)
        {
            var r = new Dictionary<int, double>();
            var v = m.vertices;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                double a = 0;
                for (int i = 0; i < t.Length; i += 3) a += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5;
                if (a > 1e-9) r[s] = a;
            }
            return r;
        }

        [Test]
        public void TheCutterEdited_CutAloneOnTheOthers_IsTheWholeCut_OneCutAFrame_NoneOnLettingGo()
        {
            var d = PlanStairsTests.House(made, 0f, 6f, 4f, 1);
            var ids = Cutters(d);
            var b = ids[1];
            PlanMeshes.Prepare(d, b);
            PlanMeshes.WaitPrepared();
            Assert.AreEqual(0, PlanMeshes.Preparing);

            // dragged: one cut a frame (the wall it is in), the plan unchanged
            string plan = JsonUtility.ToJson(d.Plan);
            var moved = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(BuildingPlanOps.Cutter(d.Plan, b)));
            int cuts = PlanCutters.Made;
            foreach (float x in new[] { 2.95f, 2.9f, 2.8f }) { moved.position.x = x; PlanMeshes.PreviewCutter(d, moved); PlanMeshes.WaitPrepared(); }
            Assert.AreEqual(3, PlanCutters.Made - cuts, "one cut a frame");
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan));

            // let go: found made
            cuts = PlanCutters.Made;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Move Cutter", q => BuildingPlanOps.Cutter(q, b).position.x = 2.8f));
            PlanMeshes.EndPreview(d);
            Assert.AreEqual(0, PlanCutters.Made - cuts, "none on letting go");

            // the same as all four cut at once
            Assert.IsTrue(PlanMeshes.CutOf(d, PartKind.Wall, 0, out var chained, out var plain, out int first, out var cutters));
            Assert.AreEqual(4, cutters.Count);
            var whole = PlanCutters.Cut(plain, PlanArrays.Resolved(d), cutters, first, out string why);
            Assert.IsNotNull(whole, why);
            var a = chained.ToMesh("chained", null, false);
            var w = whole.ToMesh("whole", null, false);
            try
            {
                Assert.LessOrEqual(Apart(a, w), 1e-4f, "within 0.1 mm");
                Assert.LessOrEqual(Apart(w, a), 1e-4f, "within 0.1 mm");
                var x = Areas(a); var y = Areas(w);
                CollectionAssert.AreEquivalent(y.Keys, x.Keys, "the same slots");
                foreach (var kv in y) Assert.AreEqual(kv.Value, x[kv.Key], 1e-4 + kv.Value * 1e-5, $"slot {kv.Key}: its material's area");
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(w); }
            Assert.IsFalse(Solid(d, new Vector3(2.8f, 1.2f, 0f)));

            // an edit elsewhere: no cut
            cuts = PlanCutters.Made;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Floor", q => q.floors[0].thickness = 0.25f));
            Assert.AreEqual(0, PlanCutters.Made - cuts);
        }

        [Test]
        public void ADragEndedAsItWas_ChangesNothing_NoUndo()
        {
            var d = PlanStairsTests.House(made, 40f, 6f, 4f, 1);
            var ids = Cutters(d);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            int revision = d.Revision;
            string plan = JsonUtility.ToJson(d.Plan);
            int group = Undo.GetCurrentGroup();
            PlanMeshes.Prepare(d, ids[0]);
            PlanMeshes.WaitPrepared();
            var moved = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(BuildingPlanOps.Cutter(d.Plan, ids[0])));
            moved.position.x = 2.2f;
            PlanMeshes.PreviewCutter(d, moved);
            PlanMeshes.WaitPrepared();
            Assert.IsFalse(Solid(d, new Vector3(2.2f, 1.2f, 0f)) && Solid(d, new Vector3(1.5f, 1.2f, 0f)), "previewed (colliders wait for the edit)");
            PlanMeshes.EndPreview(d); // Esc
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            Assert.AreEqual(revision, d.Revision);
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan));
            Assert.AreEqual(group, Undo.GetCurrentGroup(), "no Undo step");
            Assert.IsFalse(Solid(d, new Vector3(1.5f, 1.2f, 0f)), "its hole where it was");
        }

        PlanCutter Moved(BuildingData d, PartId id, float x)
        {
            var m = JsonUtility.FromJson<PlanCutter>(JsonUtility.ToJson(BuildingPlanOps.Cutter(d.Plan, id)));
            m.position.x = x;
            return m;
        }

        static bool Editing(BuildingData d) => d.GetComponent<MeshFilter>().sharedMesh.name.EndsWith("(editing)");

        [Test]
        public void LetGoBeforeTheOthersCutIsReady_IsTheWholeCut_WhatLandsLaterChangesNothing()
        {
            var d = PlanStairsTests.House(made, 60f, 6f, 4f, 1);
            var ids = Cutters(d);
            PlanMeshes.Prepare(d, ids[0]); // selected: not waited for
            PlanMeshes.PreviewCutter(d, Moved(d, ids[0], 2.2f));
            Assert.IsTrue(PlanFields.Commit(d, "Move Cutter", q => BuildingPlanOps.Cutter(q, ids[0]).position.x = 2.2f));
            PlanMeshes.EndPreview(d);
            var shown = d.GetComponent<MeshFilter>().sharedMesh;
            int revision = d.Revision;
            PlanMeshes.WaitPrepared();
            Assert.AreSame(shown, d.GetComponent<MeshFilter>().sharedMesh, "the cuts landing later show nothing");
            Assert.AreEqual(revision, d.Revision);
            Assert.IsFalse(Editing(d));
            Assert.IsFalse(Solid(d, new Vector3(2.2f, 1.2f, 0f)), "its hole where it was let go");
            Assert.IsTrue(Solid(d, new Vector3(1.5f, 1.2f, 0.05f)), "none where it was");
        }

        [Test]
        public void ACutInFlight_LandingAfterEscUndoOrTheBuildingGone_IsNotShown()
        {
            var d = PlanStairsTests.House(made, 80f, 6f, 4f, 1);
            var ids = Cutters(d);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            // Esc: the drag's cut still being made
            PlanMeshes.Prepare(d, ids[0]);
            PlanMeshes.WaitPrepared();
            PlanMeshes.PreviewCutter(d, Moved(d, ids[0], 2.2f));
            Assert.Greater(PlanMeshes.Preparing, 0, "in flight");
            int group = Undo.GetCurrentGroup(), revision = d.Revision;
            PlanMeshes.EndPreview(d);
            PlanMeshes.WaitPrepared();
            Assert.IsFalse(Editing(d));
            Assert.AreEqual((vertices, revision, group), (d.GetComponent<MeshFilter>().sharedMesh.vertexCount, d.Revision, Undo.GetCurrentGroup()));

            // Undo mid-drag: the plan undone shown (the gizmo ends the drag), never the drag on it
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Move Cutter", q => BuildingPlanOps.Cutter(q, ids[3]).position.x = 5f));
            PlanMeshes.Prepare(d, ids[0]);
            PlanMeshes.WaitPrepared();
            PlanMeshes.PreviewCutter(d, Moved(d, ids[0], 2.3f));
            Assert.Greater(PlanMeshes.Preparing, 0, "in flight");
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d); // the revision is the undone plan's now: a cut landing does not show the drag again
            PlanMeshes.WaitPrepared();
            Assert.AreEqual(4.5f, BuildingPlanOps.Cutter(d.Plan, ids[3]).position.x, 1e-5f);
            PlanMeshes.EndPreview(d);
            Assert.IsFalse(Editing(d));
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount);

            // the building gone (its scene closed) with a cut in flight: nothing shown, nothing thrown
            PlanMeshes.Prepare(d, ids[0]);
            PlanMeshes.WaitPrepared();
            PlanMeshes.PreviewCutter(d, Moved(d, ids[0], 2.4f));
            Object.DestroyImmediate(d.gameObject);
            PlanMeshes.WaitPrepared();
            PlanMeshes.WaitPrepared();
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AFailedCut_KeepsTheLastGoodOne_MeshAndCollidersAlike()
        {
            var d = PlanStairsTests.House(made, 80f, 6f, 4f, 1);
            var ids = Cutters(d);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var wall = d.Plan.walls[0].id;
            PlanCutters.FailAll = true;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Move Cutter", q => BuildingPlanOps.Cutter(q, ids[0]).position.x = 0.9f));
            Assert.IsTrue(PlanCutters.Failed.ContainsKey(wall));
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount, "the last good cut");
            Assert.IsFalse(Solid(d, new Vector3(1.5f, 1.2f, 0f)), "its holes stay (colliders too)");
            Assert.IsTrue(Solid(d, new Vector3(0.75f, 1.6f, 0f)) || Solid(d, new Vector3(0.75f, 1.2f, 0f)));
            PlanCutters.FailAll = false;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Move Cutter", q => BuildingPlanOps.Cutter(q, ids[0]).position.x = 0.95f));
            Assert.IsFalse(PlanCutters.Failed.ContainsKey(wall));
            Assert.IsFalse(Solid(d, new Vector3(0.95f, 1.2f, 0f)));
        }
    }
}
