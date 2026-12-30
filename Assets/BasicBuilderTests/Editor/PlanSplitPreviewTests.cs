using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    internal static class Shown
    {
        /// <summary>M9.5: what a building shows during a drag as one new mesh (its own and its moving child's); destroy it after.</summary>
        internal static Mesh Of(BuildingData d)
        {
            var parts = new System.Collections.Generic.List<CombineInstance> { new CombineInstance { mesh = d.GetComponent<MeshFilter>().sharedMesh, transform = Matrix4x4.identity } };
            var moving = d.transform.Find(PlanMeshes.MovingName);
            if (moving != null && moving.GetComponent<MeshFilter>().sharedMesh != null && moving.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0)
                parts.Add(new CombineInstance { mesh = moving.GetComponent<MeshFilter>().sharedMesh, transform = Matrix4x4.identity });
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(parts.ToArray(), true, false);
            return m;
        }
    }

    /// <summary>M9.5: a drag's preview in two meshes (what it does not change, combined once; what it makes again, each move), the shared mesh never touched, nothing left after it.</summary>
    public class PlanSplitPreviewTests
    {
        [TearDown] public void TearDown() { Undo.ClearAll(); }

        static (BuildingData d, PlanDrag pd) House()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            int oi = d.Plan.openings.FindIndex(o => true);
            int ow = d.Plan.walls.FindIndex(w => w.id == d.Plan.openings[oi].wall);
            return (d, new PlanDrag(d, new PlanTarget { kind = DragKind.Opening, wall = ow, edge = 0, corner = -1, opening = oi, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero }));
        }

        static Transform Moving(BuildingData d) => d.transform.Find(PlanMeshes.MovingName);
        static int Vertices(Mesh m) => m != null ? m.vertexCount : 0;

        [Test]
        public void AnOpeningDragged_MovesInAMeshOfItsOwn_TheRestCombinedOnce_AndNothingIsLeft()
        {
            var (d, pd) = House();
            var twin = PlanHouse.Create(new Vector3(30f, 0f, 0f), HouseOptions.Box(11f, 9f, 2), "Twin");
            PlanMeshes.Build(twin);
            var shared = d.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreSame(shared, twin.GetComponent<MeshFilter>().sharedMesh, "the two share a mesh");
            int sharedVertices = shared.vertexCount;
            pd.Move(new Vector2(0.05f, 0f), false); pd.Show();
            var still = d.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreNotSame(shared, still, "the building shows a mesh of its own while dragged");
            var moving = Moving(d);
            Assert.IsNotNull(moving, "the moving part has its own renderer");
            Assert.IsTrue((moving.gameObject.hideFlags & HideFlags.DontSave) != 0, "never saved");
            var movingMesh = moving.GetComponent<MeshFilter>().sharedMesh;
            Assert.Greater(Vertices(movingMesh), 0, "the wall and the opening are in it");
            Assert.That(Vertices(still) + Vertices(movingMesh), Is.EqualTo(sharedVertices).Within(5).Percent, "the two halves are the whole house");
            int stillVertices = Vertices(still);
            pd.Move(new Vector2(0.1f, 0f), false); pd.Show();
            Assert.AreSame(still, d.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(stillVertices, Vertices(still), "the rest is not combined again");
            Assert.AreSame(shared, twin.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(sharedVertices, shared.vertexCount, "the shared mesh is never touched");
            Undo.IncrementCurrentGroup();
            pd.Commit();
            Assert.IsNull(Moving(d), "let go: gone");
            Assert.AreEqual(1, d.GetComponentsInChildren<MeshRenderer>(true).Length - CountOthers(d), "one renderer again");
        }

        static int CountOthers(BuildingData d)
        {
            int n = 0;
            foreach (var r in d.GetComponentsInChildren<MeshRenderer>(true)) if (r.gameObject != d.gameObject) n++;
            return n;
        }

        [Test]
        public void ACancelledDrag_AndACancelledSlider_LeaveNoMovingMesh()
        {
            var (d, pd) = House();
            pd.Move(new Vector2(0.05f, 0f), false); pd.Show();
            Assert.IsNotNull(Moving(d));
            pd.Cancel();
            Assert.IsNull(Moving(d), "Esc: gone");

            var wid = d.Plan.walls[0].id;
            float was = d.Plan.walls[0].thickness;
            PlanFields.Drag.Move(d, "Thickness", q => q.walls[0].thickness = was + 0.02f, PartKind.Wall, 0, wid);
            Assert.IsNotNull(Moving(d), "the Inspector's slider uses it too");
            PlanFields.Drag.Cancel(); // what Undo, a selection change or a scene change call
            Assert.IsNull(Moving(d), "cancelled: gone");
        }
    }
}
