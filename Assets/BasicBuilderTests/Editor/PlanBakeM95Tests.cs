using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.5: a bake's Collider Mode, and Bake To New Scene (the open scene and its Undo unchanged).</summary>
    public class PlanBakeM95Tests
    {
        const string Folder = "Assets/__BBBakeM95";

        [SetUp] public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearAll();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            if (AssetDatabase.IsValidFolder(PlanBake.Folder + "M95")) AssetDatabase.DeleteAsset(PlanBake.Folder + "M95");
        }

        static BuildingData House(Vector3 at, string name)
        {
            var d = PlanHouse.Create(at, HouseOptions.Box(11f, 9f, 2), name);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            return d;
        }

        static int Count<T>(GameObject go, string holder) where T : Component
        {
            var t = go.transform.Find(holder);
            return t == null ? 0 : t.GetComponentsInChildren<T>(true).Length;
        }

        [Test]
        public void EachColliderMode_GivesTheBakedHouseItsColliders_AndTheDoorsKeepTheirs()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = House(Vector3.zero, "House");
            int boxes = Count<BoxCollider>(d.gameObject, PlanColliders.HolderName);
            int doors = Count<Collider>(d.gameObject, PlanDoors.Holder);
            Assert.Greater(boxes, 1);
            var got = new Dictionary<BakeColliders, GameObject>();
            foreach (BakeColliders mode in System.Enum.GetValues(typeof(BakeColliders)))
            {
                var baked = PlanBake.Bake(new[] { d }, BakeMode.Copy, BakeUv2.Disabled, Folder, mode);
                Assert.AreEqual(1, baked.Count, mode.ToString());
                got[mode] = baked[0];
                Assert.AreEqual(doors, Count<Collider>(baked[0], PlanDoors.Holder), mode + ": the doors' own colliders kept");
            }
            Assert.AreEqual(boxes, Count<BoxCollider>(got[BakeColliders.Preserve], PlanColliders.HolderName), "Preserve: as they were");
            int merged = Count<BoxCollider>(got[BakeColliders.MergeBoxes], PlanColliders.HolderName);
            Assert.That(merged, Is.InRange(1, boxes), "Merge Boxes: never more");
            var mesh = got[BakeColliders.StaticMesh].transform.Find(PlanColliders.HolderName);
            Assert.AreEqual(0, mesh.GetComponentsInChildren<BoxCollider>(true).Length, "Static Mesh: no boxes");
            var mcs = mesh.GetComponentsInChildren<MeshCollider>(true);
            Assert.AreEqual(1, mcs.Length, "Static Mesh: one mesh collider");
            Assert.IsTrue(EditorUtility.IsPersistent(mcs[0].sharedMesh), "its mesh saved with the bake");
            Assert.Greater(mcs[0].sharedMesh.vertexCount, 0);
            Assert.IsNull(got[BakeColliders.None].transform.Find(PlanColliders.HolderName), "None: no colliders");

            // the same space blocked: rays at the house stop where Preserve's colliders stop them
            d.gameObject.SetActive(false);
            var bounds = got[BakeColliders.Preserve].GetComponent<MeshRenderer>().bounds;
            float[] Hits(BakeColliders mode)
            {
                foreach (var kv in got) kv.Value.SetActive(kv.Key == mode);
                Physics.SyncTransforms();
                var z = new float[5];
                for (int i = 0; i < z.Length; i++)
                {
                    var from = new Vector3(Mathf.Lerp(bounds.min.x + 0.5f, bounds.max.x - 0.5f, i / 4f), 0.5f, bounds.min.z - 5f);
                    z[i] = Physics.Raycast(from, Vector3.forward, out var hit, 40f) ? hit.point.z : float.NaN;
                }
                return z;
            }
            var want = Hits(BakeColliders.Preserve);
            foreach (var z in want) Assert.IsFalse(float.IsNaN(z), "Preserve: the rays meet the house");
            foreach (var mode in new[] { BakeColliders.MergeBoxes, BakeColliders.StaticMesh })
            {
                var z = Hits(mode);
                for (int i = 0; i < z.Length; i++)
                    if (i != 2) // the middle one meets the front steps: a sloped box in Preserve, the steps themselves in Static Mesh
                        Assert.That(z[i], Is.EqualTo(want[i]).Within(0.02f), $"{mode}: ray {i} stopped where Preserve's does");
            }
        }

        [Test]
        public void BakeToNewScene_BakesACopy_AndLeavesTheSceneAndItsUndoAsTheyWere()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "__BBBakeM95");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, Folder + "/Town.unity"));
            var a = House(Vector3.zero, "A");
            var b = House(new Vector3(20f, 0f, 0f), "B");
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(a.gameObject, "Rename");
            a.name = "A renamed"; // the user's last step
            Undo.IncrementCurrentGroup();
            string plan = JsonUtility.ToJson(a.Plan);

            string path = Folder + "/Town (baked).unity";
            Assert.AreEqual(2, PlanBake.BakeToNewScene(scene, path, Folder));

            Assert.AreEqual(1, EditorSceneManager.sceneCount, "the new scene closed again");
            Assert.IsTrue(a != null && b != null && a.Usable && b.Usable, "the buildings here stay buildings");
            Assert.AreEqual(plan, JsonUtility.ToJson(a.Plan));
            Assert.AreEqual(Folder + "/Town.unity", scene.path, "this scene keeps its file");
            Undo.PerformUndo();
            Assert.AreEqual("A", a.name, "the user's last step is still the one undone");

            var baked = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int buildings = 0, drawn = 0;
            foreach (var root in baked.GetRootGameObjects())
            {
                buildings += root.GetComponentsInChildren<BuildingData>(true).Length;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null && EditorUtility.IsPersistent(mf.sharedMesh)) drawn++;
            }
            Assert.AreEqual(0, buildings, "no plans in the baked scene");
            Assert.GreaterOrEqual(drawn, 2, "the baked houses, their meshes saved");
        }
    }
}
