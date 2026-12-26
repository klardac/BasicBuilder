using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A4.3: a building's colliders, made from its plan on release, its openings open, its settings kept.</summary>
    public class PlanColliderTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
        }

        // the sample: closed 10 x 6 outer wall (corners -5,-3 / 5,-3 / 5,3 / -5,3) with windows and a door, a partition, a floor with a hole
        BuildingData House(bool roof = false)
        {
            var d = DirectEdit.CreateSample();
            made.Add(d.gameObject);
            d.transform.position = Vector3.zero;
            if (roof) PlanEdits.Edit(d, "Roof", p => !BuildingPlanOps.AddRoofOn(p, p.walls[0].id).IsNone);
            PlanMeshes.Build(d);
            Undo.ClearAll();
            Physics.SyncTransforms();
            return d;
        }

        static Transform Holder(BuildingData d) => d.transform.Find(PlanColliders.HolderName);

        static bool Hit(Vector3 from, Vector3 dir, out RaycastHit hit, float far = 50f)
        {
            Physics.SyncTransforms();
            return Physics.Raycast(from, dir, out hit, far, ~0, QueryTriggerInteraction.Collide);
        }

        [Test]
        public void EveryOpening_StaysOpen_AndTheWallsAroundThemAreSolid()
        {
            var d = House();
            Assert.IsNotNull(Holder(d), "a Colliders child");
            int checkedOpenings = 0;
            foreach (var o in d.Plan.openings)
            {
                Assert.IsTrue(Anchors.Frame(d.Plan, o.id, false, out var origin, out var along, out var facing, out _));
                var start = origin + facing * 2f + Vector3.up * (o.height * 0.5f);
                bool hit = Hit(start, -facing, out var h);
                Assert.IsTrue(!hit || h.distance > 2.25f, $"{o.kind} at {o.along} m is open (hit at {(hit ? h.distance : 0f)} m)");
                // beside it, the wall
                var beside = start + along * (o.width * 0.5f + 0.3f);
                Assert.IsTrue(Hit(beside, -facing, out h), "the wall beside it");
                Assert.AreEqual(2f, h.distance, 0.02f, "on its face");
                checkedOpenings++;
            }
            Assert.That(checkedOpenings, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void AFloorIsSolidRoundItsHole_AndARoofIsSolidOverThem()
        {
            var d = House(roof: true);
            var hole = d.Plan.floors[0].holes[0].corners;
            Vector2 mid = Vector2.zero;
            foreach (var c in hole) mid += c.position;
            mid /= hole.Count;
            float top = PlanGeometry.Floor(d.Plan, 0).top;
            bool down = Hit(new Vector3(mid.x, top + 1f, mid.y), Vector3.down, out var h);
            Assert.IsTrue(!down || h.point.y < top - 0.05f, "through the hole (nothing under it)");
            Assert.IsTrue(Hit(new Vector3(-3.5f, top + 1f, 0f), Vector3.down, out h));
            Assert.AreEqual(top, h.point.y, 1e-3f, "on the floor beside it");
            Assert.IsTrue(Hit(new Vector3(-3.5f, 30f, 0f), Vector3.down, out h));
            Assert.Greater(h.point.y, PlanGeometry.RoofBase(d.Plan, d.Plan.roofs[0]), "the roof from above");
        }

        [Test]
        public void ItsRigidbodyLayerAndTrigger_Stay_WhenTheWallsMove()
        {
            var d = House();
            var body = d.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            var holder = Holder(d);
            holder.gameObject.layer = 8;
            var settings = holder.GetComponent<BuildingColliders>();
            settings.isTrigger = true;
            d.Changed(); // settings changed: made again on the next edit only
            Assert.IsTrue(PlanEdits.Edit(d, "Thicker", p => { p.walls[0].thickness = 0.3f; return true; }));
            PlanMeshes.Build(d);
            Assert.AreSame(holder, Holder(d), "the same child");
            Assert.AreSame(body, d.GetComponent<Rigidbody>());
            var colliders = holder.GetComponentsInChildren<Collider>();
            Assert.That(colliders.Length, Is.GreaterThan(10));
            foreach (var c in colliders)
            {
                Assert.IsTrue(c.isTrigger, c.name);
                Assert.AreEqual(8, c.gameObject.layer, c.name);
            }
            Assert.IsTrue(Hit(new Vector3(0f, 1.6f, -10f), Vector3.forward, out var h));
            Assert.AreEqual(-3.15f, h.point.z, 1e-3f, "on the thicker wall's face");
        }

        [Test]
        public void ADrag_MakesNoColliders_UntilItsRelease()
        {
            var d = House();
            int before = PlanColliders.Made;
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = 0, edge = 0, corner = -1, opening = -1, local = new Vector3(0f, 1f, -3f) });
            for (int i = 1; i <= 5; i++) { drag.Move(new Vector2(-0.1f * i, 0f), true); drag.Show(); }
            Assert.AreEqual(before, PlanColliders.Made, "none during the drag");
            Assert.IsTrue(Hit(new Vector3(0f, 1.6f, -10f), Vector3.forward, out var h));
            Assert.AreEqual(-3.1f, h.point.z, 1e-3f, "where the wall was");
            Assert.IsTrue(drag.Commit());
            Assert.AreEqual(before + 1, PlanColliders.Made, "once, on release");
            Assert.IsTrue(Hit(new Vector3(0f, 1.6f, -10f), Vector3.forward, out h));
            Assert.AreEqual(-2.6f, h.point.z, 1e-3f, "where it is now");
        }

        [Test]
        public void MeshAndNone_GiveTheExactMeshOrNothing()
        {
            var d = House(roof: true);
            Assert.IsTrue(PlanEdits.Edit(d, "Mesh", p => { p.colliders = PartCollider.Mesh; return true; }));
            PlanMeshes.Build(d);
            var all = Holder(d).GetComponentsInChildren<Collider>();
            Assert.AreEqual(1, all.Length);
            Assert.AreSame(d.GetComponent<MeshFilter>().sharedMesh, ((MeshCollider)all[0]).sharedMesh, "the building's own mesh");
            Assert.IsTrue(PlanEdits.Edit(d, "None", p => { p.colliders = PartCollider.None; return true; }));
            PlanMeshes.Build(d);
            Assert.AreEqual(0, Holder(d).GetComponentsInChildren<Collider>().Length);
        }

        [Test]
        public void ColliderMeshesLostOnAReload_AreMadeAgain_AndCopiesShareThem()
        {
            var d = House(roof: true);
            var mc = Holder(d).Find("Roofs and Stairs").GetComponent<MeshCollider>();
            var copy = Object.Instantiate(d.gameObject);
            made.Add(copy);
            var c = copy.GetComponent<BuildingData>();
            PlanMeshes.Build(c);
            Assert.AreSame(mc.sharedMesh, copy.transform.Find(PlanColliders.HolderName + "/Roofs and Stairs").GetComponent<MeshCollider>().sharedMesh, "one mesh for both");

            Object.DestroyImmediate(mc.sharedMesh); // as after a reload: meshes are not saved
            d.Changed();
            PlanMeshes.Build(d);
            var again = Holder(d).Find("Roofs and Stairs").GetComponent<MeshCollider>();
            Assert.IsNotNull(again.sharedMesh, "made again");
            Assert.Greater(again.sharedMesh.vertexCount, 0);
        }
    }
}
