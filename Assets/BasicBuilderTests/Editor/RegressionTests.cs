using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Things that went wrong once: bakes that lost faces or colliders, colliders that disagreed with what is
    /// seen, rooms without width, doors, exported textures.</summary>
    public class RegressionTests
    {
        const string Temp = "Assets/__BBRegressionTest";
        Building b;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Regression Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.AddLevel(b, true);
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
            AssetDatabase.DeleteAsset(Temp);
        }

        BuildingLevel G => b.GetLevels()[0];

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        BuilderWall Wall(params PlanPoint[] pts) => PartOps.CreateWall(pts, pts.Length > 2, G.transform, 0.2f);

        Material Mat(string name)
        {
            var m = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            created.Add(m);
            return m;
        }

        BuilderOpening Opening(BuilderWall w, OpeningKind kind, float x, float y, float width, float height)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(x, y, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind; o.width = width; o.height = height;
            return o;
        }

        static int Tris(GameObject root) => root.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null).Sum(f => f.sharedMesh.triangles.Length / 3);

        // ------------------------------------------------------------------ bake

        [Test]
        public void CombinePerMaterial_KeepsEveryFace_WhateverTheBuildingIsCalled()
        {
            b.name = "Ev-1 - yeni";
            var w = Wall(P(0, 0), P(6, 0));
            // two materials of one name
            w.frontMaterial = w.backMaterial = Mat("Plaster");
            w.edgeMaterial = w.jambMaterial = Mat("Plaster");
            BuilderSystem.Refresh(w, true);
            int tris = Tris(b.gameObject);
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = CombineMode.ByMaterial });
            Assert.AreEqual(tris, Tris(b.gameObject), "nothing lost");
            Assert.AreEqual(2, b.GetComponentsInChildren<MeshRenderer>().Length, "one object per material");
        }

        [Test]
        public void Combine_KeepsEachPartsCollider()
        {
            var w = Wall(P(0, 0), P(6, 0));
            w.colliderType = PartCollider.None;
            var boxed = Wall(P(0, 4), P(6, 4));
            boxed.colliderType = PartCollider.Simple;
            var st = StairOps.Create(StairPreset.Straight, G.transform, new Vector3(10f, 0f, 0f));
            st.colliderMode = StairCollider.Ramp;
            foreach (var p in new Component[] { w, boxed, st }) BuilderSystem.Refresh(p, true);
            int ramp = st.GetComponent<MeshCollider>().sharedMesh.triangles.Length;
            Assert.AreNotEqual(ramp, st.GetComponent<MeshFilter>().sharedMesh.triangles.Length, "the ramp is not the steps");
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = CombineMode.ByLevel });
            var meshes = b.GetComponentsInChildren<MeshCollider>();
            Assert.AreEqual(1, meshes.Length, "only the stairs had a mesh collider");
            Assert.AreEqual(ramp, meshes[0].sharedMesh.triangles.Length, "and it is still the ramp");
            Assert.AreEqual(1, b.GetComponentsInChildren<BoxCollider>().Length, "the simple wall keeps its box");
        }

        [Test]
        public void HiddenFaces_AreNotHiddenByWhatIsSwitchedOff()
        {
            var w = Wall(P(0, 0), P(4, 0), P(4, 3), P(0, 3));
            var up = PartOps.CreateFloor(new[] { P(-0.1f, -0.1f), P(4.1f, -0.1f), P(4.1f, 3.1f), P(-0.1f, 3.1f) }, b.GetLevels()[1].transform);
            BuilderSystem.Refresh(w, true);
            BuilderSystem.Refresh(up, true);
            b.GetLevels()[1].gameObject.SetActive(false);
            var go = w.gameObject;
            int tris = Tris(go);
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Assert.AreEqual(tris, Tris(go), "the slab over it is off: the wall keeps its top");
        }

        // ------------------------------------------------------------------ colliders

        [Test]
        public void CopiedFloor_LeavesTheFirstOnesColliderWhole()
        {
            var f = PartOps.CreateFloor(new[] { P(0, 0), P(4, 0), P(4, 2), P(2, 4), P(0, 2) }, G.transform);
            BuilderSystem.Refresh(f, true);
            Assert.Greater(f.GetComponentsInChildren<MeshCollider>().Length, 0, "a sloped floor has convex pieces");
            var copy = Object.Instantiate(f.gameObject, f.transform.parent).GetComponent<BuilderFloor>();
            copy.topOffset = 0.5f;
            BuilderSystem.Refresh(copy, true);
            Assert.IsTrue(f.GetComponentsInChildren<MeshCollider>().All(c => c.sharedMesh != null), "the first floor's meshes are still there");
            copy.gameObject.SetActive(false);
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Raycast(new Vector3(1f, 5f, 1f), Vector3.down, 10f), "and it still carries");
        }

        [Test]
        public void SimpleCollider_IsOpenWhereACutterIs()
        {
            var w = Wall(P(0, 0), P(6, 0));
            w.colliderType = PartCollider.Simple;
            var cut = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            created.Add(cut);
            Object.DestroyImmediate(cut.GetComponent<Collider>());
            cut.transform.position = new Vector3(3f, 1.5f, 0f);
            cut.transform.localScale = Vector3.one * 1.6f;
            cut.AddComponent<BuilderBooleanCutter>().mode = CutterMode.Boolean;
            BuilderSystem.Refresh(w, true);
            Physics.SyncTransforms();
            Assert.IsFalse(Physics.Raycast(new Vector3(3f, 1.5f, -3f), Vector3.forward, 6f), "through the hole");
            Assert.IsTrue(Physics.Raycast(new Vector3(0.5f, 1.5f, -3f), Vector3.forward, 6f), "not through the wall");
        }

        [Test]
        public void SimpleCollider_IsClosedWhereAnOpeningWasLeftOut()
        {
            var w = Wall(P(0, 0), P(4, 0));
            w.colliderType = PartCollider.Simple;
            Opening(w, OpeningKind.Window, 1.6f, 0.9f, 1.2f, 1.2f);
            Opening(w, OpeningKind.Window, 2.2f, 0.9f, 1.2f, 1.2f); // over the first: left out
            BuilderSystem.Refresh(w, true);
            Assert.AreEqual(1, w.GetComponentsInChildren<BuilderOpening>().Count(o => BuilderSystem.OpeningIssues.ContainsKey(o.GetInstanceID())));
            Physics.SyncTransforms();
            Assert.IsFalse(Physics.Raycast(new Vector3(1.6f, 1.5f, -3f), Vector3.forward, 6f), "the window is open");
            Assert.IsTrue(Physics.Raycast(new Vector3(2.6f, 1.5f, -3f), Vector3.forward, 6f), "the one left out is wall");
        }

        // ------------------------------------------------------------------ roofs

        [Test]
        public void SlopedRoof_StartsAtTheWallsInnerTopEdge([Values(RoofType.Gable, RoofType.Hip, RoofType.Shed)] RoofType type, [Values(30f, 70f)] float pitch)
        {
            var w = Wall(P(0, 0), P(8, 0), P(8, 5), P(0, 5));
            BuilderSystem.Refresh(w, true);
            var r = RoofOps.OnWall(w);
            r.type = type;
            r.pitch = pitch;
            BuilderSystem.Refresh(r, true);
            Physics.SyncTransforms();
            // up beside the long walls' inner faces (0.1 m from their lines): the roof starts there, at their top
            var roof = r.GetComponent<MeshCollider>();
            float rise = 0.02f * Mathf.Tan(pitch * Mathf.Deg2Rad);
            var over = new[] { 0.12f, 4.88f }.Select(z =>
            {
                Assert.IsTrue(roof.Raycast(new Ray(b.transform.TransformPoint(new Vector3(4f, 1f, z)), Vector3.up), out var hit, 30f), $"a roof over z = {z}");
                return hit.point.y - r.transform.position.y;
            }).OrderBy(y => y).ToList();
            Assert.AreEqual(rise, over[0], 0.002f, "no ledge over the wall");
            if (type != RoofType.Shed) Assert.AreEqual(rise, over[1], 0.002f, "on both sides"); // a shed is low on one
            // outside it still starts at the outer face
            Assert.IsTrue(roof.Raycast(new Ray(b.transform.TransformPoint(new Vector3(4f, 1f, -0.1f)), Vector3.up), out var eave, 30f));
            if (type != RoofType.Shed) Assert.AreEqual(0f, eave.point.y - r.transform.position.y, 0.002f, "the eaves stay");
        }

        // ------------------------------------------------------------------ tools

        [Test]
        public void Room_NeedsSpaceInside()
        {
            Assert.IsTrue(DrawTool.RoomFits(new Vector3(1f, 0f, 1f), new Vector3(5f, 0f, 4f)));
            Assert.IsTrue(DrawTool.RoomFits(new Vector3(5f, 0f, 4f), new Vector3(1f, 0f, 1f)), "from any corner");
            Assert.IsFalse(DrawTool.RoomFits(new Vector3(1f, 0f, 1f), new Vector3(5f, 0f, 1f)), "corners in line");
            Assert.IsFalse(DrawTool.RoomFits(new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, 1f)), "the same corner");
        }

        [Test]
        public void DoorsMiddle_IsTheDoorways_HoweverTheLeafIsTurned()
        {
            var w = Wall(P(0, 0), P(6, 0));
            var o = Opening(w, OpeningKind.Door, 3f, 0f, 2f, 2.1f);
            var m = OpeningOps.AddModel(o);
            BuilderSystem.Refresh(w, true);
            BuilderSystem.Refresh(m, true);
            var door = m.GetComponent<BuilderDoor>();
            Assert.AreEqual(3f, door.Centre.x, 0.02f, "not on its hinge");
            door.leaves[0].localRotation = Quaternion.Euler(0f, 90f, 0f);
            Assert.AreEqual(3f, door.Centre.x, 0.02f, "nor where the leaf has gone");
        }

        [Test]
        public void ExportedTextures_StayOutOfYourFiles()
        {
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(Temp));
            var t = new Texture2D(8, 8);
            File.WriteAllBytes(Temp + "/Brick.png", t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(Temp + "/Brick.png");
            var m = Mat("Brick");
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Temp + "/Brick.png");
            var w = Wall(P(0, 0), P(4, 0));
            w.frontMaterial = w.backMaterial = w.edgeMaterial = w.jambMaterial = m;
            BuilderSystem.Refresh(w, true);
            string dir = Path.Combine(Path.GetTempPath(), "bb_tex_test");
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "Brick.png"), "mine");
                ExportOps.WriteObj(Path.Combine(dir, "wall.obj"), new[] { w.gameObject });
                Assert.AreEqual("mine", File.ReadAllText(Path.Combine(dir, "Brick.png")), "your picture is untouched");
                Assert.IsTrue(File.Exists(Path.Combine(dir, "wall_textures", "Brick.png")));
                StringAssert.Contains("map_Kd wall_textures/Brick.png", File.ReadAllText(Path.Combine(dir, "wall.mtl")));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void EveryPart_IsInTheListOfParts()
        {
            // what is built remembers what it was built from
            var parts = typeof(BuilderWall).Assembly.GetTypes().Where(t => typeof(MonoBehaviour).IsAssignableFrom(t) &&
                t.GetField("signature", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) != null);
            CollectionAssert.AreEquivalent(parts, BuilderSystem.PartTypes);
        }
    }
}
