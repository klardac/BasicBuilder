using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.5: a generated window's sash turned open (2.43's Open Sash), in or out; rectangular windows only.</summary>
    public class PlanSashTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        // how far the window's model reaches out of (+) and into (-) the wall's middle, in its own space
        static (float front, float back) Depth(BuildingPlan p, PlanOpening o)
        {
            var spec = PlanGeometry.OpeningModel(p, o, out _, out _);
            var mb = new MeshBuilder();
            PlanGeometry.MeshOpeningModel(mb, spec, Vector3.zero, Quaternion.identity);
            float z0 = float.MaxValue, z1 = float.MinValue;
            for (int k = 0; k < mb.VertexCount; k++) { z0 = Mathf.Min(z0, mb.Position(k).z); z1 = Mathf.Max(z1, mb.Position(k).z); }
            return (z1, z0);
        }

        [Test]
        public void AnOpenSash_TurnsOutOrIn_ARoundWindowsStaysShut_OneChangeOneMesh()
        {
            var d = PlanStairsTests.House(made, 300f, 6f, 4f, 1);
            var id = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Window", q =>
            {
                var w = q.walls[0];
                id = BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 3f, 1.2f, 1.2f, 0.9f, OpeningKind.Window);
                int k = q.openings.FindIndex(x => x.id == id); var o = q.openings[k];
                o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Window); q.openings[k] = o;
            }));
            PlanOpening O() => d.Plan.openings.Find(x => x.id == id);
            var shut = Depth(d.Plan, O());
            var before = d.GetComponent<MeshFilter>().sharedMesh;
            void Set(System.Action<PlanOpening[]> m) => Assert.IsTrue(PlanFields.Commit(d, "Sash", q => { int k = q.openings.FindIndex(x => x.id == id); var a = new[] { q.openings[k] }; m(a); q.openings[k] = a[0]; }));

            Set(a => a[0].model.sashAngle = 60f);
            var inward = Depth(d.Plan, O());
            Assert.Less(inward.back, shut.back - 0.2f, "turned in, to the wall's back");
            Assert.AreEqual(shut.front, inward.front, 0.05f);
            Assert.AreNotSame(before, d.GetComponent<MeshFilter>().sharedMesh, "made again");

            Set(a => a[0].model.swingsOut = true);
            var outward = Depth(d.Plan, O());
            Assert.Greater(outward.front, shut.front + 0.2f, "turned out, to the face it faces");

            Set(a => a[0].shape = OpeningShape.Arch);
            var arch = O();
            var archShut = arch; archShut.model.sashAngle = 0f;
            Assert.AreEqual(Depth(d.Plan, archShut).front, Depth(d.Plan, arch).front, 1e-4f, "an arched window's sash stays shut");
            Assert.IsTrue(PlanGeometry.OpeningModelSignature(PlanGeometry.OpeningModel(d.Plan, arch, out var at, out var turn), at, turn, new Material[0])
                != PlanGeometry.OpeningModelSignature(PlanGeometry.OpeningModel(d.Plan, archShut, out at, out turn), at, turn, new Material[0]), "the angle in the signature");
        }
    }
}
