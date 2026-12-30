using System.Collections;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>M9.7c: in Play Mode, without a bake, a near house's prefab furniture is there as instances and its generated furniture has colliders.</summary>
    public class PlanFurniturePlayTests
    {
        const string PrefabPath = "Assets/__BBFurniturePlay.prefab";

        [UnityTest]
        public IEnumerator PlayMode_PrefabsAndCollidersWithoutABake()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.AddComponent<Rigidbody>().isKinematic = true; // a prefab with physics of its own
            PrefabUtility.SaveAsPrefabAsset(cube, PrefabPath);
            Object.DestroyImmediate(cube);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var room = d.Plan.rooms[0].id;
            var chair = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair);
            var lamp = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Table);
            Assert.IsTrue(PlanEdits.Edit(d, "Prefab", p =>
            {
                var f = BuildingPlanOps.Furniture(p, lamp);
                f.source = FurnitureSource.Prefab;
                f.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                f.collider = FurnitureCollider.Prefab;
                return true;
            }));
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 6f, -14f);
            cam.transform.LookAt(Vector3.up * 2f);
            Selection.activeObject = null;
            Assert.IsNull(d.transform.Find(PlanFurnitureDraw.HolderName), "the editor: no objects for generated furniture (none selected)");
            yield return new EnterPlayMode();
            for (int i = 0; i < 10; i++) yield return null;
            var house = Object.FindFirstObjectByType<BuildingData>();
            var holder = house.transform.Find(PlanFurnitureDraw.HolderName);
            Assert.IsNotNull(holder, "Play Mode: the near house's furniture made");
            Assert.IsNotNull(holder.GetComponentInChildren<Rigidbody>(), "the prefab, as an instance, with its own physics");
            Assert.IsNotNull(holder.GetComponentInChildren<BoxCollider>(), "the generated chair's box collider");
            var instance = holder.GetComponentInChildren<Rigidbody>().gameObject;
            instance.name = "changed by play"; // its state
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual("changed by play", holder.GetComponentInChildren<Rigidbody>().gameObject.name, "kept, never made again while playing");
            yield return new ExitPlayMode();
            AssetDatabase.DeleteAsset(PrefabPath);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}
