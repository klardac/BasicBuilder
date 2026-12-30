using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.8: pieces of buildings not used lately are let go and made again from the plan when needed.</summary>
    public class PlanHeldTests
    {
        int cap, pickCap;

        [SetUp] public void SetUp() { cap = PlanMeshes.HeldCap; pickCap = PlanMeshes.PickingCap; }
        [TearDown] public void TearDown() { PlanMeshes.HeldCap = cap; PlanMeshes.PickingCap = pickCap; Selection.activeObject = null; }

        [Test]
        public void PiecesLetGo_AreMadeAgainForPickingLodsBakesAndEdits_AndTheSelectedKeepTheirs()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var houses = new List<BuildingData>();
            for (int i = 0; i < 10; i++)
            {
                var d = PlanHouse.Create(new Vector3(i * 30f, 0f, 0f), HouseOptions.Box(9f + i, 8f, 1), "House " + i);
                PlanMeshes.Build(d);
                houses.Add(d);
            }
            Selection.activeGameObject = houses[0].gameObject; // the first built: let go first, but selected
            PlanMeshes.HeldCap = 4;
            int letGo = PlanMeshes.PiecesLetGo;
            PlanMeshes.LetGo();
            Assert.AreEqual(7, PlanMeshes.PiecesLetGo - letGo, "down to 3 of 10 (three quarters of the cap), the selected kept");
            Assert.AreEqual(3, PlanMeshes.Held);
            Assert.IsNotNull(PlanMeshes.ColliderMesh(houses[0]), "the selected kept its pieces");

            var far = houses[1];
            Assert.AreSame(houses[1].GetComponent<MeshFilter>().sharedMesh, far.GetComponent<MeshFilter>().sharedMesh);
            int remade = PlanMeshes.PiecesRemade;
            var ray = new Ray(far.transform.position + new Vector3(0f, 1.5f, -20f), Vector3.forward);
            Assert.IsTrue(PlanPicking.Raycast(far, ray, out _, out var kind, out _, out _), "picked: its pieces made again");
            Assert.AreNotEqual(PartKind.None, kind);
            Assert.AreEqual(remade + 1, PlanMeshes.PiecesRemade);

            var lod = new Mesh();
            Assert.IsNotNull(PlanMeshes.LodMesh(houses[2], 2, lod), "a LOD of a building let go");
            Assert.Greater(lod.vertexCount, 0);
            Object.DestroyImmediate(lod);
            var baked = PlanMeshes.BakeMeshes(houses[3], CombineMode.ByLevel, false, false);
            Assert.IsNotNull(baked, "a bake of a building let go");
            foreach (var (_, m, _) in baked) Object.DestroyImmediate(m);

            // an edit of a building let go: built as before
            var edited = houses[4];
            var was = edited.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            PlanEdits.Edit(edited, "Move", p => { return BuildingPlanOps.MoveCornerAt(p, 0, 0, p.walls[0].corners[0].position + new Vector2(-1f, 0f)); });
            PlanMeshes.Build(edited);
            Assert.Greater(edited.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);
            Assert.IsNotNull(PlanMeshes.ColliderMesh(edited));
            foreach (var d in houses) Object.DestroyImmediate(d.gameObject);
        }

        [Test]
        public void PickingData_IsMadeAtTheFirstRay_AndTheLeastLatelyUsedIsLetGoOverTheCap()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            PlanMeshes.PickingCap = 4;
            var houses = new List<BuildingData>();
            for (int i = 0; i < 6; i++)
            {
                var d = PlanHouse.Create(new Vector3(i * 30f, 0f, 0f), HouseOptions.Box(9f + i, 8f, 1), "House " + i);
                PlanMeshes.Build(d);
                houses.Add(d);
            }
            int before = PlanMeshes.Pickings;
            foreach (var d in houses)
                Assert.IsTrue(PlanPicking.Raycast(d, new Ray(d.transform.position + new Vector3(0f, 1.5f, -20f), Vector3.forward), out _, out _, out _, out _));
            Assert.LessOrEqual(PlanMeshes.Pickings, 4, "never more than the cap");
            Assert.IsTrue(PlanMeshes.TryPicking(houses[5], out _), "the last used kept");
            Assert.IsTrue(PlanPicking.Raycast(houses[0], new Ray(houses[0].transform.position + new Vector3(0f, 1.5f, -20f), Vector3.forward), out _, out _, out _, out _), "one let go is made again");
            foreach (var d in houses) Object.DestroyImmediate(d.gameObject);
        }
    }
}
