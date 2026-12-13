using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Openable doors, room labels, the clear width, plan images and the problems list.</summary>
    public class DoorAndToolsTests
    {
        Building b;
        BuildingLevel G => b.GetLevels()[0];

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Door Test Building", Vector3.zero);
            G.height = 3f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var img in Object.FindObjectsByType<BuilderPlanImage>(FindObjectsSortMode.None)) Object.DestroyImmediate(img.gameObject);
        }

        BuilderOpeningModel Door(BuilderWall w, float x, float width = 1f)
        {
            var go = new GameObject("Door");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(x, 0f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = width; o.height = 2.1f;
            var m = OpeningOps.AddModel(o);
            BuilderSystem.Refresh(w, true);
            BuilderSystem.Refresh(m, true);
            return m;
        }

        /// <summary>Where the leaf's middle is (in the opening's space) with the door turned fully open.</summary>
        static Vector3 OpenLeafCentre(BuilderDoor door, int i)
        {
            var leaf = door.leaves[i];
            leaf.localRotation = Quaternion.Euler(0f, door.directions[i] * door.openAngle, 0f);
            var c = leaf.parent.InverseTransformPoint(leaf.TransformPoint(leaf.GetComponent<MeshFilter>().sharedMesh.bounds.center));
            leaf.localRotation = Quaternion.identity;
            return c;
        }

        [Test]
        public void AThreshold_RaisesTheLeafFromBelow()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)) }, false, G.transform, 0.2f);
            var m = Door(w, 2f);
            var leaf = m.GetComponent<BuilderDoor>().leaves[0];
            Bounds Leaf() { var mb = leaf.GetComponent<MeshFilter>().sharedMesh.bounds; return new Bounds(m.transform.InverseTransformPoint(leaf.TransformPoint(mb.center)), mb.size); }
            var before = Leaf();
            var frameMin = m.GetComponent<MeshFilter>().sharedMesh.bounds.min.y;

            m.threshold = 0.05f;
            BuilderSystem.Refresh(m);
            var after = Leaf();
            Assert.AreEqual(before.min.y + 0.05f, after.min.y, 1e-3f, "the leaf starts higher by the threshold");
            Assert.AreEqual(before.max.y, after.max.y, 1e-3f, "its top stays");
            var frame = m.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual(frameMin, frame.bounds.min.y, 1e-3f, "the threshold sits on the floor");
            Assert.Greater(frame.vertices.Count(v => Mathf.Abs(v.y - 0.05f) < 1e-3f && Mathf.Abs(v.z) > 0.09f), 3, "with its top at the threshold height, across the wall");

            var style = ScriptableObject.CreateInstance<OpeningStyle>();
            style.modelStyle = OpeningModelStyle.Door;
            style.threshold = 0.03f;
            StyleOps.CopyModel(style, m);
            Assert.AreEqual(0.03f, m.threshold, 1e-5f, "a style brings its threshold");
            Object.DestroyImmediate(style);
        }

        [Test]
        public void OpenableDoor_HasALeafOnItsHinge_ThatSwingsTheChosenWay()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)) }, false, G.transform, 0.2f);
            var m = Door(w, 2f);
            var door = m.GetComponent<BuilderDoor>();
            Assert.IsNotNull(door, "an openable door gets a Door component");
            Assert.AreEqual(1, door.leaves.Length);
            var leaf = door.leaves[0];
            Assert.IsNotNull(leaf.GetComponent<BoxCollider>(), "a closed door blocks");
            Assert.Less(leaf.localPosition.x, -0.3f, "hinged on the left");
            float z = m.depthOffset;
            Assert.Less(OpenLeafCentre(door, 0).z, z - 0.3f, "swings to the back by default");

            m.swingsToFront = true;
            BuilderSystem.Refresh(m);
            Assert.Greater(OpenLeafCentre(door, 0).z, z + 0.3f, "or to the front");

            m.leaves = DoorLeaves.Double;
            BuilderSystem.Refresh(m);
            Assert.AreEqual(2, door.leaves.Length);
            Assert.AreEqual(2, m.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith(BuilderSystem.LeafName)), "the single leaf went");
            foreach (int i in new[] { 0, 1 }) Assert.Greater(OpenLeafCentre(door, i).z, z + 0.2f, "both swing the same way");

            m.openable = false;
            BuilderSystem.Refresh(m);
            Assert.IsNull(m.GetComponent<BuilderDoor>());
            Assert.AreEqual(0, m.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith(BuilderSystem.LeafName)));
        }

        [Test]
        public void Door_OpensInPlay_AndStaysAfterABake()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)) }, false, G.transform, 0.2f);
            var m = Door(w, 2f);
            var door = m.GetComponent<BuilderDoor>();
            int opened = 0;
            door.opened.AddListener(() => opened++);
            door.Toggle();
            Assert.IsTrue(door.IsOpen);
            Assert.AreEqual(1, opened);
            door.Close();
            Assert.IsFalse(door.IsOpen);

            BakeOps.Bake(new[] { w.gameObject });
            Assert.IsTrue(m == null, "the model is baked away");
            Assert.AreEqual(1, Object.FindObjectsByType<BuilderDoor>(FindObjectsSortMode.None).Length, "the Door stays");
            Assert.IsNotNull(door.leaves[0], "with its leaf");
        }

        [Test]
        public void RoomLabels_GiveTheFloorAreaBetweenTheWalls()
        {
            PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)), new PlanPoint(new Vector2(4, 3)), new PlanPoint(new Vector2(0, 3)) }, true, G.transform, 0.2f);
            var labels = RoomLabels.Labels(G);
            Assert.AreEqual(1, labels.Count);
            // centre lines 4 x 3, faces 3.8 x 2.8 = 10.64 (the corners counted once: 10.6)
            StringAssert.Contains("10.6 m²", labels[0].text.Replace(',', '.'));
            var f = PartOps.CreateFloor(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)), new PlanPoint(new Vector2(4, 3)), new PlanPoint(new Vector2(0, 3)) }, G.transform);
            f.name = "Kitchen";
            StringAssert.StartsWith("Kitchen", RoomLabels.Labels(G)[0].text, "a renamed floor names its room");
        }

        [Test]
        public void ClearWidth_IsFaceToFace()
        {
            PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(5, 0)) }, false, G.transform, 0.2f);
            PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 4)), new PlanPoint(new Vector2(5, 4)) }, false, G.transform, 0.3f);
            Assert.IsTrue(MeasureTool.ClearWidth(new Vector3(2.5f, 0f, 1.5f), 1f, false, out var a, out var c));
            Assert.AreEqual(4f - 0.1f - 0.15f, (a - c).magnitude, 1e-3f);
        }

        [Test]
        public void PlanImage_ScalesFromTwoPoints_AndStaysOutOfTheBuilding()
        {
            var tex = new Texture2D(200, 100);
            var img = PlanImageOps.Create(G, tex);
            Assert.IsNull(img.GetComponentInParent<Building>(), "outside the building: bakes and exports leave it out");
            Assert.AreEqual("EditorOnly", img.gameObject.tag);
            var quad = img.transform.Find("Quad");
            Assert.AreEqual(new Vector3(10f, 5f, 1f), quad.localScale, "10 m wide, half as deep");
            // two points 2 m apart on the image are really 3 m apart
            PlanImageOps.SetScale(img, new Vector3(1f, 0f, 1f), new Vector3(3f, 0f, 1f), 3f);
            Assert.AreEqual(15f, img.width, 1e-4f);
            Assert.AreEqual(new Vector3(15f, 7.5f, 1f), quad.localScale);
            Assert.AreEqual(1f - 1.5f, img.transform.position.x, 1e-4f, "scaled about the first point");
            Object.DestroyImmediate(tex);
        }

        [Test]
        public void Problems_ListAnOpeningThatDoesNotFit()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(2, 0)) }, false, G.transform, 0.2f);
            var go = new GameObject("Too Wide");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(1f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 5f;
            BuilderSystem.Refresh(w, true);
            var problems = ProblemsWindow.Collect();
            Assert.IsTrue(problems.Any(p => p.part == o), "the opening is listed");
        }
    }
}
