using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.5: a niche's depth (either face, never through) and an opening's hole offset from its anchor (2.43's).</summary>
    public class PlanNicheTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        // the first edge runs (0,0)-(6,0): its front face at z = -0.1 (outside), the back at +0.1
        static PartId Niche(BuildingData d, float depth, bool back)
        {
            var id = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Niche", q =>
            {
                var w = q.walls[0];
                id = BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 3f, 0.6f, 0.8f, 1f, OpeningKind.Niche);
                int k = q.openings.FindIndex(o => o.id == id);
                var o = q.openings[k]; o.nicheDepth = depth; o.faceBack = back; q.openings[k] = o;
            }));
            return id;
        }

        // how deep the wall (t thick) is hollow at the niche's middle, from the face it faces: a ray on the building's mesh
        // (the colliders are boxes, as 2.43's simple ones: a niche is no hole in them)
        float Hollow(BuildingData d, bool back, float t)
        {
            var probe = new GameObject("Probe");
            made.Add(probe);
            probe.transform.SetPositionAndRotation(d.transform.position, d.transform.rotation);
            var mc = probe.AddComponent<MeshCollider>();
            mc.sharedMesh = d.GetComponent<MeshFilter>().sharedMesh;
            var from = d.transform.TransformPoint(new Vector3(3f, 1.4f, back ? 1f : -1f));
            Assert.IsTrue(mc.Raycast(new Ray(from, back ? Vector3.back : Vector3.forward), out var hit, 2f), "the niche's back is there");
            Object.DestroyImmediate(probe);
            return hit.distance - (1f - t * 0.5f);
        }

        [Test]
        public void ANichesDepth_IntoTheFaceItFaces_NeverThrough_OldOnesTheirTenCentimetres()
        {
            var d = PlanStairsTests.House(made, 160f, 6f, 4f, 1);
            Assert.IsTrue(PlanFields.Commit(d, "Thick", q => q.walls[0].thickness = 0.3f));
            var id = Niche(d, 0.15f, false);
            Assert.AreEqual(0.15f, Hollow(d, false, 0.3f), 2e-3f);
            // flipped: into the other face, as deep
            Assert.IsTrue(PlanFields.Commit(d, "Flip", q => { int k = q.openings.FindIndex(o => o.id == id); var o = q.openings[k]; o.faceBack = true; q.openings[k] = o; }));
            Assert.AreEqual(0.15f, Hollow(d, true, 0.3f), 2e-3f);
            Assert.AreEqual(0f, Hollow(d, false, 0.3f), 2e-3f, "the front face whole");
            // the wall made thinner than the niche is deep: 1 cm of it left, not a hole
            Assert.IsTrue(PlanFields.Commit(d, "Thin", q => q.walls[0].thickness = 0.12f));
            Assert.AreEqual(0.11f, Hollow(d, true, 0.12f), 2e-3f);
            // a plan from before (no depth): 2.43's 0.1 m
            Assert.IsTrue(PlanFields.Commit(d, "Old", q => { q.walls[0].thickness = 0.3f; int k = q.openings.FindIndex(o => o.id == id); var o = q.openings[k]; o.nicheDepth = 0f; q.openings[k] = o; }));
            Assert.AreEqual(0.1f, Hollow(d, true, 0.3f), 2e-3f);
            Assert.IsFalse(PlanFields.Commit(d, "Bad", q => { int k = q.openings.FindIndex(o => o.id == id); var o = q.openings[k]; o.nicheDepth = -1f; q.openings[k] = o; }), "refused");
        }

        [Test]
        public void TheHoleOffset_MovesTheHole_TheAnchorStays_AndAMirrorTurnsIt()
        {
            var d = PlanStairsTests.House(made, 180f, 6f, 4f, 1);
            var id = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Window", q => { var w = q.walls[0]; id = BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 3f, 1f, 1.2f, 0.9f, OpeningKind.Window); }));
            Assert.IsTrue(Anchors.Frame(d.Plan, id, false, out var before, out _, out _, out _));
            // as the Inspector sets it: the hole moves by the offset, its anchor stays
            Assert.IsTrue(PlanFields.Commit(d, "Hole Offset", q =>
            {
                int k = q.openings.FindIndex(o => o.id == id); var o = q.openings[k];
                o.along += 0.4f - o.holeOffset.x; o.holeOffset.x = 0.4f;
                o.bottom += 0.1f - o.holeOffset.y; o.holeOffset.y = 0.1f;
                q.openings[k] = o;
            }));
            var po = d.Plan.openings.Find(o => o.id == id);
            Assert.AreEqual((3.4f, 1f), (po.along, po.bottom));
            Assert.IsTrue(Anchors.Frame(d.Plan, id, false, out var after, out _, out _, out _));
            Assert.Less(Vector3.Distance(before, after), 1e-4f, "the anchor where it was");
            var spec = PlanGeometry.Spec(d.Plan, 0);
            Assert.AreEqual(2.9f, spec.openings[0].s0, 1e-4f, "the hole moved");
        }
    }
}
