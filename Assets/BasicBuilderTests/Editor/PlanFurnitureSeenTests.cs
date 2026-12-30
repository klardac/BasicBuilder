using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.2a P0: generated furniture is seen (pixels, not a count) by every camera that shows it.</summary>
    public class PlanFurnitureSeenTests
    {
        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        [TearDown]
        public void Close()
        {
            DirectEdit.ClearSelection();
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static Color32[] Shot(Camera cam)
        {
            var rt = RenderTexture.GetTemporary(256, 256, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
            t.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        static int Differ(Color32[] a, Color32[] b)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) > 24) n++;
            return n;
        }

        [TestCase(FurnitureType.Sofa)]
        [TestCase(FurnitureType.Chair)]
        [TestCase(FurnitureType.Table)]
        public void AGameCamera_InTheRoom_SeesThePiece(FurnitureType type)
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            var sofa = PlanFurnitureRules.AddToRoom(d, d.Plan.rooms[0].id, type);
            Undo.IncrementCurrentGroup();
            var at = d.transform.TransformPoint(PlanFurnitureDraw.Pose(d.Plan, BuildingPlanOps.Furniture(d.Plan, sofa)).GetColumn(3));
            var cam = new GameObject("Look").AddComponent<Camera>();
            var c = d.GetComponent<MeshRenderer>().bounds.center;
            var from = new Vector3(c.x, 1.6f, c.z);
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at + Vector3.up * 0.4f - from));
            Selection.activeObject = null; // a selected building shows its furniture to every camera
            DirectEdit.ClearSelection();
            bool was = PlanFurnitureDraw.ShowNearby;
            try
            {
                PlanFurnitureDraw.ShowNearby = false;
                var without = Shot(cam);
                PlanFurnitureDraw.ShowNearby = true;
                var with = Shot(cam);
                Assert.Greater(PlanFurnitureDraw.DrawnItems, 0, "drawn");
                Assert.Greater(Differ(without, with), 200, $"its pixels seen (not only counted); at {at}, camera {from}");
                // each camera by its own distance: one 300 m away draws none of it
                var far = new GameObject("Far").AddComponent<Camera>();
                far.transform.SetPositionAndRotation(at + new Vector3(300f, 20f, 0f), Quaternion.LookRotation(-Vector3.right));
                Shot(far);
                Assert.AreEqual(0, PlanFurnitureDraw.DrawnItems, "too far for that camera");
                Shot(cam);
                Assert.Greater(PlanFurnitureDraw.DrawnItems, 0, "still drawn for the near one");
            }
            finally { PlanFurnitureDraw.ShowNearby = was; }
        }
    }
}
