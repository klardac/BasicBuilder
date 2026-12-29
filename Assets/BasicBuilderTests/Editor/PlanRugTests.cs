using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.5: rugs on 3.0 floors (2.43's, for 2.x buildings; no furniture system): a piece of the building's mesh.</summary>
    public class PlanRugTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Material> mats = new List<Material>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            foreach (var m in mats) Object.DestroyImmediate(m);
            mats.Clear();
        }

        static Vector3[] Vertices(BuildingPlan p, PartId id)
        {
            var r = BuildingPlanOps.Rug(p, id, out var f);
            var mb = new MeshBuilder();
            PlanGeometry.MeshRug(mb, PlanGeometry.FloorTop(p, f), r);
            var mesh = mb.ToMesh("t", null, false);
            var v = mesh.vertices;
            Object.DestroyImmediate(mesh);
            return v;
        }

        [Test]
        public void ARug_LiesOnTheFloorsTop_InTheMiddle_Selected_Painted_Moved_Deleted()
        {
            var d = PlanStairsTests.House(made, 600f, 6f, 4f, 2);
            int upper = d.Plan.floors.FindIndex(f => f.level == d.Plan.levels[1].id);
            var floor = d.Plan.floors[upper].id;
            int before = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var id = PlanInspector.AddRug(d, floor);
            Assert.IsFalse(id.IsNone);
            Assert.Greater(d.GetComponent<MeshFilter>().sharedMesh.vertexCount, before, "in the building's mesh");
            var v = Vertices(d.Plan, id);
            float top = PlanGeometry.FloorTop(d.Plan, d.Plan.floors[upper]);
            Assert.AreEqual(3f, top, 1e-4f);
            Assert.AreEqual(top, v.Min(x => x.y), 1e-4f, "on the floor's top");
            Assert.AreEqual(top + 0.012f, v.Max(x => x.y), 1e-4f, "as thick as 2.43's");
            Assert.AreEqual(3f, (v.Min(x => x.x) + v.Max(x => x.x)) * 0.5f, 1e-3f, "in the middle");
            Assert.AreEqual(2f, v.Max(x => x.x) - v.Min(x => x.x), 1e-3f, "2 m wide");
            Assert.AreEqual(PartKind.Rug, BuilderSelection.Of(d, id).PartKind);
            Assert.AreEqual(d.Plan.levels[1].id, BuilderContext.LevelOf(d, id));

            // picked from above
            var from = d.transform.TransformPoint(new Vector3(3f, top + 1f, 2f));
            Assert.IsTrue(PlanPicking.Raycast(d, new Ray(from, Vector3.down), out _, out var kind, out int index, out _));
            Assert.AreEqual(PartKind.Rug, kind);
            Assert.IsTrue(PlanGeometry.RugAt(d.Plan, index, out int rf, out int rk));
            Assert.AreEqual(id, d.Plan.floors[rf].rugs[rk].id);

            var wool = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Wool" };
            mats.Add(wool);
            var hit = new PaintHit { data = d, kind = PartKind.Rug, index = index, slot = 1, edge = -1 };
            Assert.IsTrue(PlanPaint.Paint(hit, wool, PaintScope.Part));
            Assert.AreEqual(wool, BuildingPlanOps.Rug(d.Plan, id, out _).borderMaterial);

            Assert.IsTrue(PlanFields.Commit(d, "Turn", q => { var r = BuildingPlanOps.Rug(q, id, out _); r.rotation = 90f; r.at = new Vector2(2f, 2f); }));
            v = Vertices(d.Plan, id);
            Assert.AreEqual(2f, v.Max(x => x.z) - v.Min(x => x.z), 1e-3f, "turned");

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(DirectEdit.RemovePart(d, id));
            Assert.IsNull(BuildingPlanOps.Rug(d.Plan, id, out _));
            Undo.PerformUndo();
            Assert.IsNotNull(BuildingPlanOps.Rug(d.Plan, id, out _), "back with Undo");
        }

        [Test]
        public void TheLevelMoves_TheRugWithIt_AndAnInvalidSizeIsRefused()
        {
            var d = PlanStairsTests.House(made, 620f, 6f, 4f, 2);
            int upper = d.Plan.floors.FindIndex(f => f.level == d.Plan.levels[1].id);
            var id = PlanInspector.AddRug(d, d.Plan.floors[upper].id);
            var l0 = d.Plan.levels[0].id;
            Assert.IsTrue(PlanFields.Commit(d, "Taller", q => BuildingPlanOps.SetLevelHeight(q, l0, 3.5f)));
            Assert.AreEqual(3.5f, Vertices(d.Plan, id).Min(x => x.y), 1e-4f);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Assert.IsFalse(PlanFields.Commit(d, "Bad", q => BuildingPlanOps.Rug(q, id, out _).width = -1f), "refused");
        }

        [Test]
        public void ItsId_IsKept_OverSavesAndMoves_AndIsAPartsIdOfItsOwn()
        {
            var d = PlanStairsTests.House(made, 760f, 6f, 4f, 2);
            var floor = d.Plan.floors[0].id;
            var id = PlanInspector.AddRug(d, floor);
            Assert.IsFalse(id.IsNone);
            var saved = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
            Assert.IsNotNull(BuildingPlanOps.Rug(saved, id, out _), "the same id after a save");
            Assert.IsTrue(PlanFields.Commit(d, "Move", q => BuildingPlanOps.Rug(q, id, out _).at += new Vector2(0.5f, 0.2f)));
            Assert.IsNotNull(BuildingPlanOps.Rug(d.Plan, id, out _), "and after a move");
            Assert.IsTrue(d.TryFind(id, out var part));
            Assert.AreEqual(PartKind.Rug, part.kind);
            // an id taken twice, or none, is refused
            var twice = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
            BuildingPlanOps.Rug(twice, id, out _).id = twice.walls[0].id;
            Assert.IsFalse(BuildingPlanOps.Validate(twice));
            var none = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
            BuildingPlanOps.Rug(none, id, out _).id = PartId.None;
            Assert.IsFalse(BuildingPlanOps.Validate(none));
        }
    }
}
