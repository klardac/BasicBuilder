using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A6: parts' geometry shared by signature, the per-frame budget (camera first, proxies), few collider objects.</summary>
    public class PlanScaleTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        double budget;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            PlanMeshes.HideRoofs = false;
            budget = PlanMeshes.BudgetMs;
            PlanMeshes.Update(); // nothing of another test left waiting
        }

        [TearDown]
        public void TearDown()
        {
            PlanMeshes.BudgetMs = budget;
            Selection.activeObject = null;
            foreach (var go in made) if (go) Object.DestroyImmediate(go);
            made.Clear();
            Undo.ClearAll();
        }

        BuildingData House(Vector3 at, float width = 10f)
        {
            var d = new GameObject("House").AddComponent<BuildingData>();
            made.Add(d.gameObject);
            d.transform.position = at;
            d.SetPlan(PlanBench.FullHouse(width));
            return d;
        }

        [Test]
        public void TheSameParts_InAnotherBuilding_AreNotMeshedAgain()
        {
            var a = House(Vector3.zero, 10.37f);
            PlanMeshes.Build(a);
            int made0 = PlanMeshes.GeometryMade, found0 = PlanMeshes.GeometryFound;
            var b = House(new Vector3(30f, 0f, 0f), 10.37f);
            PlanMeshes.Build(b);
            Assert.AreEqual(made0, PlanMeshes.GeometryMade, "nothing meshed for the second house");
            Assert.Greater(PlanMeshes.GeometryFound, found0);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);

            // one wall changed on the second: only what that reaches is made, and the first keeps its mesh
            var wall = b.Plan.walls[0];
            Assert.IsTrue(PlanEdits.Edit(b, "Thicker", p => { p.walls[0].thickness = 0.25f; return true; }));
            PlanMeshes.Build(b);
            Assert.Greater(PlanMeshes.GeometryMade, made0);
            Assert.AreNotSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsTrue(PlanMeshes.TryPicking(a, out _), "the first still picks");
        }

        [Test]
        public void ATown_IsMadeAFewAFrame_NearestFirst_TheRestShowingProxies()
        {
            var town = new List<BuildingData>();
            for (int i = 0; i < 12; i++) town.Add(House(new Vector3(200f - i * 15f, 0f, 0f), 9f + i * 0.01f)); // the last is nearest the origin
            PlanMeshes.BudgetMs = 0; // one a frame
            PlanMeshes.Update();
            Assert.AreEqual(11, PlanMeshes.Waiting);
            var nearest = town[11];
            Assert.IsFalse(PlanMeshes.ShowsProxy(nearest), "the nearest (no Scene view: to the origin) first");
            Assert.IsTrue(PlanMeshes.TryPicking(nearest, out _));
            for (int i = 0; i < 11; i++)
            {
                Assert.IsTrue(PlanMeshes.ShowsProxy(town[i]), "a box until it is made");
                Assert.IsFalse(PlanMeshes.TryPicking(town[i], out _), "and not pickable");
            }
            var proxy = town[0].GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.AreEqual(9f, proxy.size.x, 0.01f, "round its plan");

            // the selected one next, then the nearest
            Selection.activeGameObject = town[0].gameObject;
            PlanMeshes.Update();
            Assert.IsFalse(PlanMeshes.ShowsProxy(town[0]), "the selected comes before the nearer");
            PlanMeshes.Update();
            Assert.IsFalse(PlanMeshes.ShowsProxy(town[10]));

            // a building edited comes before those not made yet
            Assert.IsTrue(PlanEdits.Edit(nearest, "Thicker", p => { p.walls[0].thickness = 0.25f; return true; }));
            var was = nearest.GetComponent<MeshFilter>().sharedMesh;
            PlanMeshes.Update();
            Assert.AreNotSame(was, nearest.GetComponent<MeshFilter>().sharedMesh, "the edit first");
            Assert.IsTrue(PlanMeshes.ShowsProxy(town[9]));

            PlanMeshes.BudgetMs = 1e6;
            PlanMeshes.Update();
            Assert.AreEqual(0, PlanMeshes.Waiting);
            foreach (var d in town) Assert.IsFalse(PlanMeshes.ShowsProxy(d));
        }

        [Test]
        public void AHousesBoxColliders_ShareTheirObjects()
        {
            var d = House(Vector3.zero);
            PlanMeshes.Build(d);
            var holder = d.transform.Find(PlanColliders.HolderName);
            int boxes = holder.GetComponentsInChildren<BoxCollider>().Length;
            Assert.Greater(boxes, 10);
            Assert.LessOrEqual(holder.GetComponentsInChildren<Transform>().Length, 4, "the holder, one object for the square boxes, one for the roof and stairs (and a turned railing's)");
            Assert.IsTrue(Physics.Raycast(new Vector3(5f, 1.5f, -5f), Vector3.forward, out var hit, 10f), "the front wall stops a ray");
            Assert.AreEqual(-0.1f, hit.point.z, 0.02f);
            Assert.IsTrue(Physics.Raycast(new Vector3(10f + 5f, 1.5f, 1f), Vector3.left, out hit, 10f), "and the side wall (a quarter turn)");
            Assert.AreEqual(10.1f, hit.point.x, 0.02f);
        }
    }
}
