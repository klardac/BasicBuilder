using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.5: a wall's mouldings (2.43's): swept along its faces, broken at openings, a piece of the building's mesh.</summary>
    public class PlanMouldingTests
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

        // the moulding's own vertices, in the building's space
        static Vector3[] Vertices(BuildingData d, PartId id)
        {
            var m = BuildingPlanOps.Moulding(d.Plan, id, out var w);
            var s = PlanGeometry.Moulding(d.Plan, d.Plan.walls.IndexOf(w), m);
            if (s == null) return new Vector3[0];
            var mb = new MeshBuilder();
            PlanGeometry.MeshMoulding(mb, s);
            var mesh = mb.ToMesh("moulding", null, false);
            var v = mesh.vertices;
            Object.DestroyImmediate(mesh);
            return v;
        }

        static Bounds Box(Vector3[] v)
        {
            var b = new Bounds(v[0], Vector3.zero);
            foreach (var x in v) b.Encapsulate(x);
            return b;
        }

        [Test]
        public void ASkirting_RunsAroundTheWallAtItsBottom_APieceOfTheMesh_SelectedAsAMoulding()
        {
            var d = PlanStairsTests.House(made, 300f, 6f, 4f, 1);
            int before = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var id = PlanInspector.AddMoulding(d, d.Plan.walls[0].id, MouldingPreset.Skirting);
            Assert.IsFalse(id.IsNone);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            Assert.Greater(d.GetComponent<MeshFilter>().sharedMesh.vertexCount, before, "in the building's mesh");

            var b = Box(Vertices(d, id));
            Assert.AreEqual(0.05f, b.center.y, 1e-3f, "its 10 cm profile on the wall's bottom");
            Assert.AreEqual(0.1f, b.size.y, 1e-3f);
            Assert.Greater(b.size.x, 6f, "all four sides, on a face");
            Assert.Greater(b.size.z, 4f);

            var sel = BuilderSelection.Of(d, id);
            Assert.AreEqual(PartKind.Moulding, sel.PartKind);
            Assert.AreEqual(d.Plan.walls[0].level, BuilderContext.LevelOf(d, id));

            // a cornice: under the wall's top
            var top = PlanInspector.AddMoulding(d, d.Plan.walls[0].id, MouldingPreset.Cornice);
            float wallTop = PlanGeometry.Spec(d.Plan, 0).top;
            Assert.AreEqual(wallTop, Box(Vertices(d, top)).max.y, 1e-3f);
        }

        [Test]
        public void ADoor_BreaksIt_UnlessItRunsOn_AndItRunsAlongOnlyTheSidesItIsGiven()
        {
            var d = PlanStairsTests.House(made, 320f, 6f, 4f, 1);
            var w = d.Plan.walls[0];
            var edge = w.corners[0].edge; // (0,0) to (6,0)
            Assert.IsTrue(PlanFields.Commit(d, "Door", q => BuildingPlanOps.AddOpening(q, w.id, edge, 3f, 1f, 2.1f, 0f, OpeningKind.Door)));
            var id = PlanInspector.AddMoulding(d, w.id, MouldingPreset.Skirting);
            // a straight run has vertices at its ends only: broken, at the door's sides (with nothing between them)
            bool Along(Vector3 v) => v.x > 0.4f && v.x < 5.6f && Mathf.Abs(v.z) < 0.3f;
            var broken = System.Array.FindAll(Vertices(d, id), Along);
            Assert.IsNotEmpty(broken, "broken at the door");
            Assert.IsFalse(System.Array.Exists(broken, v => v.x > 2.6f && v.x < 3.4f), "nothing in the doorway");
            Assert.IsTrue(PlanFields.Commit(d, "Run On", q => BuildingPlanOps.Moulding(q, id, out _).stopAtOpenings = false));
            Assert.IsEmpty(System.Array.FindAll(Vertices(d, id), Along), "one run across it");

            Assert.IsTrue(PlanFields.Commit(d, "One Side", q => BuildingPlanOps.Moulding(q, id, out _).edges.Add(edge)));
            var b = Box(Vertices(d, id));
            Assert.Less(b.size.z, 0.5f, "the first side only");
            Assert.Greater(b.size.x, 5.5f);
        }

        [Test]
        public void ItsSides_FollowTheWall_SplitAndJoined_ItIsPainted_DeletedAndUndone()
        {
            var d = PlanStairsTests.House(made, 340f, 6f, 4f, 1);
            var w = d.Plan.walls[0];
            var edge = w.corners[0].edge;
            var id = PlanInspector.AddMoulding(d, w.id, MouldingPreset.ChairRail);
            Assert.IsTrue(PlanFields.Commit(d, "One Side", q => BuildingPlanOps.Moulding(q, id, out _).edges.Add(edge)));

            var corner = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Split", q => corner = BuildingPlanOps.InsertCorner(q, w.id, edge, 2f)));
            Assert.AreEqual(2, BuildingPlanOps.Moulding(d.Plan, id, out _).edges.Count, "both halves");
            Assert.IsTrue(PlanFields.Commit(d, "Join", q => BuildingPlanOps.RemoveCorner(q, w.id, d.Plan.walls[0].corners[1].id)));
            Assert.AreEqual(1, BuildingPlanOps.Moulding(d.Plan, id, out _).edges.Count, "one again");
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));

            var oak = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Oak" };
            mats.Add(oak);
            var hit = new PaintHit { data = d, kind = PartKind.Moulding, index = 0, slot = 0, edge = -1 };
            Assert.IsTrue(PlanPaint.Paint(hit, oak, PaintScope.Part));
            Assert.AreEqual(oak, BuildingPlanOps.Moulding(d.Plan, id, out _).material);
            Assert.AreEqual(oak, PlanPaint.Shown(d.Plan, hit));
            Assert.Contains(oak, d.GetComponent<MeshRenderer>().sharedMaterials);

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(DirectEdit.RemovePart(d, id));
            Assert.IsNull(BuildingPlanOps.Moulding(d.Plan, id, out _));
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.IsNotNull(BuildingPlanOps.Moulding(d.Plan, id, out _), "back with Undo");
        }

        [Test]
        public void Picked_ItIsTheMoulding_AndItsColliderIsMadeOnlyWhenAskedFor()
        {
            var d = PlanStairsTests.House(made, 360f, 6f, 4f, 1);
            var w = d.Plan.walls[0];
            var id = PlanInspector.AddMoulding(d, w.id, MouldingPreset.StringCourse);
            var b = Box(Vertices(d, id));
            // down onto its top, at the middle of the first side: just inside its outer edge, off the wall's face
            float outer = 0f;
            foreach (var x in Vertices(d, id)) if (x.x > -0.5f && x.x < 6.5f && Mathf.Abs(x.z) < 0.4f && Mathf.Abs(x.z) > Mathf.Abs(outer)) outer = x.z;
            Assert.Greater(Mathf.Abs(outer), 0.15f, "out of the wall's face");
            var from = d.transform.TransformPoint(new Vector3(3f, b.max.y + 0.5f, outer - Mathf.Sign(outer) * 0.02f));
            Assert.IsTrue(PlanPicking.Raycast(d, new Ray(from, Vector3.down), out _, out var kind, out int index, out _));
            Assert.AreEqual(PartKind.Moulding, kind);
            Assert.IsTrue(PlanGeometry.MouldingAt(d.Plan, index, out int mw, out int mk));
            Assert.AreEqual(id, d.Plan.walls[mw].mouldings[mk].id);

            Assert.IsTrue(PlanFields.Commit(d, "Simple Colliders", q => q.colliders = PartCollider.Simple));
            var holder = d.transform.Find(PlanColliders.HolderName);
            Assert.IsNotNull(holder);
            Assert.IsNull(holder.Find("Mouldings"), "off by default");
            Assert.IsTrue(PlanFields.Commit(d, "Collider", q => BuildingPlanOps.Moulding(q, id, out _).generateCollider = true));
            var mc = holder.Find("Mouldings");
            Assert.IsNotNull(mc);
            Assert.Greater(mc.GetComponent<MeshCollider>().sharedMesh.vertexCount, 0);
        }
        [Test]
        public void AnArraysCopies_HaveTheirSourcesMoulding_OfTheirOwnIds()
        {
            var d = PlanStairsTests.House(made, 380f, 6f, 4f, 1);
            var wall = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Wall", q => wall = BuildingPlanOps.AddWall(q, q.levels[0].id, new[] { new Vector2(0f, 8f), new Vector2(4f, 8f) }, false, 0.2f)));
            Assert.IsTrue(PlanFields.Commit(d, "Array", q => BuildingPlanOps.AddArray(q, new[] { wall }, 3, new Vector3(0f, 0f, 2f))));
            int without = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var id = PlanInspector.AddMoulding(d, wall, MouldingPreset.Skirting);
            int one = Vertices(d, id).Length;
            Assert.AreEqual(without + 3 * one, d.GetComponent<MeshFilter>().sharedMesh.vertexCount, "the source's and its two copies'");
            var ids = new HashSet<PartId>();
            foreach (var w in PlanArrays.Resolved(d).walls) foreach (var m in w.mouldings) Assert.IsTrue(ids.Add(m.id), "an id of its own");
            Assert.AreEqual(3, ids.Count);
        }
    }
}
