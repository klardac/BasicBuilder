using System.Collections;
using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>M9.4c: picking walks the grid of buildings; a building moved, re-parented, deleted or brought back is picked where it is.</summary>
    public class PlanPickIndexTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g) Object.DestroyImmediate(g);
            made.Clear();
            Undo.ClearAll();
        }

        BuildingData House(Vector3 at)
        {
            var d = DirectEdit.CreateSample();
            d.transform.position = at;
            made.Add(d.gameObject);
            PlanMeshes.Build(d);
            return d;
        }

        // a ray from above that meets the building's own geometry
        static Ray Onto(BuildingData d)
        {
            var b = d.GetComponent<MeshRenderer>().bounds;
            for (int i = 1; i < 10; i++)
                for (int j = 1; j < 10; j++)
                {
                    var ray = new Ray(new Vector3(Mathf.Lerp(b.min.x, b.max.x, i / 10f), b.max.y + 20f, Mathf.Lerp(b.min.z, b.max.z, j / 10f)), Vector3.down);
                    if (PlanPicking.Raycast(d, ray, out _, out _, out _, out _)) return ray;
                }
            Assert.Fail("no ray meets " + d.name);
            return default;
        }

        static BuildingData Picked(Ray ray) => PlanPicking.Pick(ray, null, out var d, out _, out _) ? d : null;

        [UnityTest]
        public IEnumerator ABuildingMoved_Reparented_Deleted_AndUndone_IsPickedWhereItIs()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var a = House(Vector3.zero);
            var b = House(new Vector3(500f, 0f, 0f)); // in another cell
            yield return null;
            Assert.AreSame(a, Picked(Onto(a)));
            Assert.AreSame(b, Picked(Onto(b)));
            Assert.IsTrue(PlanPickIndex.Filed(b, out _));

            var before = Onto(b);
            Undo.RecordObject(b.transform, "Move");
            b.transform.position += new Vector3(300f, 0f, 120f);
            Undo.IncrementCurrentGroup();
            yield return null;
            Assert.AreSame(b, Picked(Onto(b)), "moved: picked where it is now");
            Assert.AreNotSame(b, Picked(before), "and not where it was");

            var parent = new GameObject("Block");
            made.Add(parent);
            Undo.RegisterCreatedObjectUndo(parent, "Block");
            Undo.SetTransformParent(b.transform, parent.transform, "Parent");
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(parent.transform, "Move Block");
            parent.transform.position += new Vector3(0f, 0f, 400f);
            Undo.IncrementCurrentGroup();
            yield return null;
            Assert.AreSame(b, Picked(Onto(b)), "its parent moved: picked where it is now");
            var moved = Onto(b);
            Undo.PerformUndo();
            yield return null;
            Assert.AreSame(b, Picked(Onto(b)), "undone: picked back where it was");
            Assert.AreNotSame(b, Picked(moved));

            var at = Onto(b);
            Undo.DestroyObjectImmediate(b.gameObject);
            Undo.IncrementCurrentGroup();
            yield return null;
            Assert.IsNull(Picked(at), "deleted: nothing there");
            Undo.PerformUndo();
            yield return null;
            var back = Picked(at);
            Assert.IsNotNull(back, "brought back: picked again");
            made.Add(back.gameObject);
            Assert.AreSame(a, Picked(Onto(a)), "the other untouched");
        }

        [Test]
        public void ARayFromOutsideTheTown_AndAStraightDownOne_FindTheirBuildings_AndPickingMakesNoGarbage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var houses = new List<BuildingData>();
            for (int i = 0; i < 25; i++) houses.Add(House(new Vector3(i % 5 * 60f, 0f, i / 5 * 60f)));
            var far = houses[24];
            var ray = Onto(far);
            Assert.AreSame(far, Picked(ray), "straight down");
            Assert.IsTrue(PlanPicking.Raycast(far, ray, out float t, out _, out _, out _));
            var target = ray.origin + ray.direction * t; // a point on its geometry
            var from = target + new Vector3(-300f, 400f, -300f); // outside the town, steep over the others
            Assert.AreSame(far, Picked(new Ray(from, (target - from).normalized)), "from outside the town");
            // warm, then no garbage
            for (int i = 0; i < 5; i++) Picked(ray);
            long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            int gc = System.GC.CollectionCount(0);
            for (int i = 0; i < 50; i++) Picked(ray);
            if (System.GC.CollectionCount(0) == gc)
                Assert.Less(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before, 50 * 1024, "next to nothing per pick");
        }
    }
}
