using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.4: the foundation skirt round the first level's floors (2.43's foundationDepth / foundationMaterial).</summary>
    public class PlanFoundationTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        Material stone;

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            if (stone != null) Object.DestroyImmediate(stone);
        }

        static Bounds Box(BuildingData d) => d.GetComponent<MeshFilter>().sharedMesh.bounds;

        [Test]
        public void AFoundation_HangsFromTheFirstLevelsFloor_InItsMaterial_PickedAndPainted_UndoneInOneStep()
        {
            var d = PlanStairsTests.House(made, 0f, 6f, 4f, 2);
            float bottom = Box(d).min.y;
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            stone = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Stone" };
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Foundation", q => { q.foundationDepth = 0.6f; q.foundationMaterial = stone; }));
            Assert.AreEqual(-0.6f, Box(d).min.y, 1e-4f, "down to 0.6 m below the first level's floor");
            Assert.AreEqual(vertices + 4 * 4, d.GetComponent<MeshFilter>().sharedMesh.vertexCount, "a quad under each of the ground floor's 4 edges, none on the floor above");
            Assert.Contains(stone, d.GetComponent<MeshRenderer>().sharedMaterials);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));

            // picked as the floor, in its foundation slot; painted, it is the building's foundation material
            var ray = new Ray(d.transform.TransformPoint(new Vector3(3f, -0.4f, -3f)), Vector3.forward);
            Assert.IsTrue(PlanPicking.Raycast(d, ray, out _, out var kind, out int index, out _, out int slot));
            Assert.AreEqual((PartKind.Floor, 3), (kind, slot));
            Assert.AreEqual(d.Plan.levels[0].id, d.Plan.floors[index].level);

            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreEqual(bottom, Box(d).min.y, 1e-5f);
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount);
        }

        [Test]
        public void TwoFloorsSideBySide_HaveNoSkirtBetweenThem_AndTheThemesWallMaterialByDefault()
        {
            var d = PlanStairsTests.House(made, 20f, 6f, 4f, 1);
            Assert.IsTrue(PlanEdits.Edit(d, "Floors", q =>
            {
                q.floors.Clear();
                return !BuildingPlanOps.AddFloor(q, q.levels[0].id, new List<Vector2> { new Vector2(0f, 0f), new Vector2(6f, 0f), new Vector2(6f, 4f), new Vector2(0f, 4f) }).IsNone
                    && !BuildingPlanOps.AddFloor(q, q.levels[0].id, new List<Vector2> { new Vector2(6f, 0f), new Vector2(9f, 0f), new Vector2(9f, 4f), new Vector2(6f, 4f) }).IsNone;
            }));
            PlanMeshes.Build(d);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Foundation", q => q.foundationDepth = 0.5f));
            var p = PlanArrays.Resolved(d);
            var shapes = Enumerable.Range(0, p.floors.Count).Select(i => PlanGeometry.Floor(p, i)).ToList();
            Assert.IsTrue(shapes.All(s => s.skirt != null));
            Assert.AreEqual(3 + 3, shapes.Sum(s => s.skirt.Count), "the shared edge x = 6 has none");
            Assert.AreEqual(4, PlanGeometry.FloorMaterials(p, p.floors[0]).Length);
            Assert.AreEqual(BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial), PlanGeometry.FloorMaterials(p, p.floors[0])[3]);
        }
    }
}
