using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    public class PartTests
    {
        Building b;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Part Test Building", Vector3.zero);
            var g = b.GetLevels()[0];
            g.height = 3f;
            g.slabThickness = 0.2f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
        }

        BuildingLevel Ground => b.GetLevels()[0];

        [Test]
        public void Wall_GetsItsMesh_AndHeightFromTheLevel()
        {
            var l1 = LevelOps.AddLevel(b, true);
            l1.slabThickness = 0.25f;
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, Ground.transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var mesh = w.GetComponent<MeshFilter>().sharedMesh;
            Assert.IsNotNull(mesh);
            Assert.AreEqual(2.75f, mesh.bounds.max.y, 1e-4f, "up to the underside of the next slab");
            Assert.IsNotEmpty(w.GetComponentsInChildren<BoxCollider>(), "a simple collider by default");

            // a taller level: the wall follows
            Ground.height = 3.5f;
            LevelOps.Restack(b);
            Assert.IsTrue(BuilderSystem.Refresh(w));
            Assert.AreEqual(3.25f, w.GetComponent<MeshFilter>().sharedMesh.bounds.max.y, 1e-4f);
            Assert.IsFalse(BuilderSystem.Refresh(w), "nothing changed: no rebuild");
        }

        [Test]
        public void Opening_SnapsOntoTheWall_AndCutsIt()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(6, 0) }, false, Ground.transform, 0.2f);
            int before = w.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(2.5f, 1f, 0.7f); // off the wall's line
            var o = go.AddComponent<BuilderOpening>();
            BuilderSystem.Refresh(w);
            Assert.AreEqual(0f, go.transform.localPosition.z, 1e-4f, "centred in the wall's thickness");
            Assert.AreEqual(2.5f, go.transform.localPosition.x, 1e-4f);
            Assert.Greater(Vector3.Dot(go.transform.forward, Vector3.back), 0.999f, "faces out of the front (-Z for a wall along +X)");
            Assert.Greater(w.GetComponent<MeshFilter>().sharedMesh.vertexCount, before);
            Assert.IsEmpty(BuilderSystem.Warnings(w));

            // a door stands on the wall's bottom
            o.kind = OpeningKind.Door;
            BuilderSystem.Refresh(w);
            Assert.AreEqual(0f, go.transform.localPosition.y, 1e-4f);
        }

        [Test]
        public void Floor_UsesTheLevelSlab()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, Ground.transform);
            var m = f.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(0f, m.bounds.max.y, 1e-4f);
            Assert.AreEqual(-0.2f, m.bounds.min.y, 1e-4f);
        }

        [Test]
        public void FloorFromWall_ReachesTheOuterFace()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, true, Ground.transform, 0.2f);
            var f = PartOps.FloorFromWall(w);
            var bounds = f.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.AreEqual(-0.1f, bounds.min.x, 1e-4f);
            Assert.AreEqual(4.1f, bounds.max.x, 1e-4f);
            Assert.AreEqual(3.1f, bounds.max.z, 1e-4f);
        }

        [Test]
        public void DuplicatedWall_GetsItsOwnMesh()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, Ground.transform, 0.2f);
            var copy = Object.Instantiate(w.gameObject, Ground.transform).GetComponent<BuilderWall>();
            Assert.AreSame(w.GetComponent<MeshFilter>().sharedMesh, copy.GetComponent<MeshFilter>().sharedMesh);
            copy.thickness = 0.4f;
            BuilderSystem.Refresh(w);
            BuilderSystem.Refresh(copy);
            Assert.AreNotSame(w.GetComponent<MeshFilter>().sharedMesh, copy.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(0.2f, w.GetComponent<MeshFilter>().sharedMesh.bounds.size.z, 1e-4f, "the original keeps its shape");
        }

        [Test]
        public void Bake_KeepsTheMesh_AndRemovesTheSettings()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0) }, false, Ground.transform, 0.2f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(2f, 1f, 0f);
            go.AddComponent<BuilderOpening>();
            BuilderSystem.Refresh(w);
            int verts = w.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            var wallGo = w.gameObject;
            Assert.AreEqual(1, BakeOps.Bake(new[] { wallGo }));
            Assert.IsNull(wallGo.GetComponent<BuilderWall>());
            Assert.IsTrue(go == null, "the window object, left empty, goes too");
            Assert.AreEqual(verts, wallGo.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            StringAssert.StartsWith("Baked", wallGo.GetComponent<MeshFilter>().sharedMesh.name);
        }

        [Test]
        public void OffsetLoop_GrowsOuterRadii()
        {
            var loop = new List<PlanPoint> { new PlanPoint(0, 0, 1f, 8), new PlanPoint(4, 0), new PlanPoint(4, 4), new PlanPoint(0, 4) };
            var o = PlanOps.OffsetLoop(loop, 0.5f); // counter-clockwise: right of travel is outside
            Assert.AreEqual(1.5f, o[0].radius, 1e-5f);
            Assert.Less((o[0].position - new Vector2(-0.5f, -0.5f)).magnitude, 1e-5f);
            Assert.Greater(Mathf.Abs(PlanOps.Area(o)), Mathf.Abs(PlanOps.Area(loop)));
        }

        [Test]
        public void OpeningOps_DistributeAndAlign()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(0, 0), new PlanPoint(10, 0) }, false, Ground.transform, 0.2f);
            var list = new List<BuilderOpening>();
            foreach (var (x, y) in new[] { (1.5f, 1f), (3f, 0.8f), (8f, 1.2f) })
            {
                var go = new GameObject("W" + x);
                go.transform.SetParent(w.transform, false);
                go.transform.localPosition = new Vector3(x, y, 0f);
                var o = go.AddComponent<BuilderOpening>();
                o.width = 1f;
                list.Add(o);
            }
            BuilderSystem.Refresh(w);
            OpeningOps.DistributeEvenly(list);
            BuilderSystem.Refresh(w);
            Assert.AreEqual(4.75f, list[1].transform.localPosition.x, 1e-3f, "equal gaps between 1.5 and 8");
            OpeningOps.SetSillHeight(list, 0.9f);
            foreach (var o in list) Assert.AreEqual(0.9f, o.transform.localPosition.y, 1e-3f);
        }
    }
}
