using System.Collections;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.8 item 6: furniture's Play Mode lifecycles (generated colliders and stateless prefabs back to a pool when the camera
    /// and the players are far, persistent prefabs kept; a player keeps its house's when the camera goes) and the meshes'
    /// cache, which lets go of the least used models no building has.
    /// </summary>
    public class PlanFurnitureLifeTests
    {
        const string Stateless = "Assets/__BBFurnitureStateless.prefab", Persistent = "Assets/__BBFurniturePersistent.prefab";

        static GameObject Prefab<T>(string path) where T : Collider
        {
            var go = new GameObject(typeof(T).Name);
            go.AddComponent<T>();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        static int Active<T>(Transform holder) where T : Collider => holder == null ? 0 : holder.GetComponentsInChildren<T>(false).Length;

        [UnityTest]
        public IEnumerator PlayMode_FarFurnitureGoesBackToThePool_PersistentKept_APlayerKeepsItsHouses()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stateless = Prefab<SphereCollider>(Stateless);
            var persistent = Prefab<CapsuleCollider>(Persistent);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            // M10.5b: the ground floor's largest room (the first, the stairs' hall, has no free place for all three)
            float Area(PlanRoom r) { var b = new Bounds(); bool any = false; foreach (var q in PlanGeometry.RoomOutline(d.Plan, r)) { var v = new Vector3(q.position.x, 0f, q.position.y); if (!any) { b = new Bounds(v, Vector3.zero); any = true; } else b.Encapsulate(v); } return b.size.x * b.size.z; }
            var ground = d.Plan.levels[0].id;
            var room = d.Plan.rooms.Where(r => r.level == ground).OrderByDescending(Area).First().id;
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair); // a box collider
            var a = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Table);
            var b = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Sofa);
            Assert.IsTrue(PlanEdits.Edit(d, "Prefabs", p =>
            {
                var f = BuildingPlanOps.Furniture(p, a);
                f.source = FurnitureSource.Prefab; f.prefab = stateless; f.life = FurnitureLife.Stateless; f.collider = FurnitureCollider.Prefab;
                var g = BuildingPlanOps.Furniture(p, b);
                g.source = FurnitureSource.Prefab; g.prefab = persistent; g.life = FurnitureLife.Persistent; g.collider = FurnitureCollider.Prefab;
                return true;
            }));
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 6f, -14f);
            cam.transform.LookAt(Vector3.up * 2f);
            Selection.activeObject = null;
            yield return new EnterPlayMode();

            var house = Object.FindFirstObjectByType<BuildingData>();
            Transform holder = null;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 5f && Active<BoxCollider>(holder) == 0; ) { holder = house.transform.Find(PlanFurnitureDraw.HolderName); yield return null; }
            Assert.AreEqual(1, Active<BoxCollider>(holder), "near the camera: the chair's collider");
            Assert.AreEqual(1, Active<SphereCollider>(holder), "the stateless prefab");
            Assert.AreEqual(1, Active<CapsuleCollider>(holder), "the persistent prefab");
            var kept = holder.GetComponentInChildren<CapsuleCollider>().gameObject;
            kept.name = "its state";

            Camera.main.transform.position = new Vector3(5000f, 6f, 0f); // the camera goes, no player
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 5f && Active<BoxCollider>(holder) > 0; ) yield return null;
            Assert.AreEqual(0, Active<BoxCollider>(holder), "far: the collider back in the pool");
            Assert.AreEqual(0, Active<SphereCollider>(holder), "the stateless prefab too");
            Assert.AreEqual(1, Active<CapsuleCollider>(holder), "the persistent one kept");
            Assert.AreSame(kept, holder.GetComponentInChildren<CapsuleCollider>().gameObject);
            Assert.AreEqual("its state", kept.name);

            int made = PlanFurnitureDraw.PoolMade, reused = PlanFurnitureDraw.PoolReused;
            var player = new GameObject("Player") { tag = "Player" };
            player.transform.position = new Vector3(0f, 1f, 0f); // in the house, the camera still far
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 5f && Active<BoxCollider>(holder) == 0; ) yield return null;
            Assert.AreEqual(1, Active<BoxCollider>(holder), "a player: the collider under it");
            Assert.AreEqual(1, Active<SphereCollider>(holder));
            Assert.AreEqual(made, PlanFurnitureDraw.PoolMade, "taken from the pool, none made");
            Assert.AreEqual(reused + 2, PlanFurnitureDraw.PoolReused);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 0.5f; ) yield return null; // several checks
            Assert.AreEqual(1, Active<BoxCollider>(holder), "kept while the player is there");

            yield return new ExitPlayMode();
            AssetDatabase.DeleteAsset(Stateless);
            AssetDatabase.DeleteAsset(Persistent);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [UnityTest]
        public IEnumerator Player_ABakedHousesFurnitureColliders_NearAPlayerOnly_FromAPool()
        {
            const string folder = "Assets/__BBFurnitureLife";
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var room = d.Plan.rooms[0].id;
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair);
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Table);
            var baked = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled }, folder)[0];
            baked.transform.position = new Vector3(200f, 0f, 0f);
            Object.DestroyImmediate(d.gameObject); // the baked house alone, as in a player
            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.transform.position = new Vector3(-3000f, 50f, 0f);
            yield return new EnterPlayMode();

            var pool = Object.FindFirstObjectByType<BuildingFurnitureColliders>();
            Assert.IsNotNull(pool);
            int Active() => pool.GetComponentsInChildren<BoxCollider>(false).Length;
            yield return null; yield return null;
            Assert.AreEqual(0, Active(), "nobody near: none made");
            var player = new GameObject("Player") { tag = "Player" };
            player.transform.position = new Vector3(200f, 1f, 0f);
            BuildingFurnitureColliders.Tick(); // as a game does after moving its player far: there at once
            Assert.AreEqual(2, Active(), "a player in the house: its pieces' colliders");
            int made = BuildingFurnitureColliders.Made;
            player.transform.position = new Vector3(200f + 6f + 66f, 1f, 0f); // past 60 m, within 75 m of the house
            yield return null; yield return null;
            Assert.AreEqual(2, Active(), "kept till 75 m");
            player.transform.position = new Vector3(5000f, 1f, 0f); // moved far at once
            yield return null; yield return null;
            Assert.AreEqual(0, Active(), "far: back in the pool");
            int reused = BuildingFurnitureColliders.Reused;
            player.transform.position = new Vector3(200f, 1f, 0f);
            yield return null; yield return null;
            Assert.AreEqual(2, Active());
            Assert.AreEqual(made, BuildingFurnitureColliders.Made, "from the pool, none made");
            Assert.AreEqual(reused + 2, BuildingFurnitureColliders.Reused);
            yield return new ExitPlayMode();
            AssetDatabase.DeleteAsset(folder);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void TheMeshCache_StaysNearItsCap_NeverLettingGoOfAShownModel()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            int cap = PlanFurnitureDraw.MeshCap;
            PlanFurnitureDraw.MeshCap = 64;
            try
            {
                var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
                PlanMeshes.Build(d);
                PlanFurnitureRules.AddToRoom(d, d.Plan.rooms[0].id, FurnitureType.Sofa);
                var shown = PlanFurnitureDraw.Items(d).First().mesh;
                int let = PlanFurnitureDraw.MeshesLetGo;
                for (int i = 0; i < 400; i++)
                {
                    var t = (FurnitureType)(i % 27);
                    PlanFurnitureDraw.MeshOf(new PlanFurnitureModel { type = t, size = FurnitureMesher.DefaultSize(t) + Vector3.one * (0.001f * (i + 1)) });
                    Assert.LessOrEqual(PlanFurnitureDraw.MeshCount, 65);
                }
                Assert.Greater(PlanFurnitureDraw.MeshesLetGo, let, "some let go");
                Assert.IsTrue(shown != null, "the house's sofa kept");
                Assert.AreSame(shown, PlanFurnitureDraw.Items(d).First().mesh);
            }
            finally
            {
                PlanFurnitureDraw.MeshCap = cap;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
