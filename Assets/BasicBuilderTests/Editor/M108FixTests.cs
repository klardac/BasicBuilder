using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M10.8 (seen in the video): the grips of a selected part were metres wide on a building away from the world's
    /// origin, because the grip's point was turned to the world twice (once by the code, once by the DrawingScope).
    /// </summary>
    public class M108FixTests
    {
        GameObject building, eye;

        [TearDown]
        public void TearDown()
        {
            if (building != null) Object.DestroyImmediate(building);
            if (eye != null) Object.DestroyImmediate(eye);
        }

        [Test]
        public void AGrip_OnABuildingFarFromTheOrigin_IsAsSmallAsOneAtTheOrigin()
        {
            building = new GameObject("M108 building");
            building.transform.position = new Vector3(487f, 0f, 439f);
            eye = new GameObject("M108 eye");
            var cam = eye.AddComponent<Camera>();
            Vector3 local = new Vector3(2f, 1.5f, 0f);
            Vector3 world = building.transform.TransformPoint(local);
            eye.transform.position = world + new Vector3(0f, 2f, -8f);
            eye.transform.LookAt(world);
            Camera.SetupCurrent(cam);
            try
            {
                float expected = HandleUtility.GetHandleSize(world) * 0.09f;
                float size;
                using (new Handles.DrawingScope(building.transform.localToWorldMatrix))
                    size = SmartHandles.GripSize(local);
                Assert.That(size, Is.EqualTo(expected).Within(1e-4f), "the grip's size is that of its own point, seen from the camera");
                Assert.That(size, Is.LessThan(0.5f), "a grip 8 m from the camera is a small cube, not metres wide");
            }
            finally { Camera.SetupCurrent(null); }
        }
    }
}
