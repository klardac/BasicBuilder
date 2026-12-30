using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        static long Tris(GameObject go)
        {
            long n = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.name.StartsWith("LOD")) continue;
                bool other = false; // not the doors' leaves or the arrays' cells
                for (var t = mf.transform; t != null && t != go.transform; t = t.parent) other |= t.name == PlanDoors.Holder || t.name == PlanMeshes.ArraysHolder;
                if (other) continue;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) n += mf.sharedMesh.GetIndexCount(s) / 3;
            }
            return n;
        }

        static GameObject BakeWith(BuildingData d, CombineMode combine, bool exterior, bool lods)
        {
            var o = new BakeOptions { uv2 = BakeUv2.Disabled, combine = combine, exteriorOnly = exterior, generateLods = lods };
            var baked = PlanBake.Bake(new[] { d }, BakeMode.Copy, o, Folder);
            Assert.AreEqual(1, baked.Count, $"{combine} exterior {exterior}");
            return baked[0];
        }

        [Test]
        public void CombineExteriorOnlyAndLods_ShapeTheBakedHouse()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = House(Vector3.zero, "House");
            var whole = BakeWith(d, CombineMode.None, false, false);
            long all = Tris(whole);
            var mesh = whole.GetComponent<MeshFilter>().sharedMesh;
            Assert.Greater(all, 0);

            var outside = BakeWith(d, CombineMode.None, true, false);
            Assert.Less(Tris(outside), all, "Exterior Only: the inner walls and stairs left out");
            Assert.Greater(Tris(outside), all / 3, "the outside kept");
            var ob = outside.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(ob.size.x, Is.EqualTo(mesh.bounds.size.x).Within(0.01f), "as wide as the house");
            Assert.That(ob.size.y, Is.EqualTo(mesh.bounds.size.y).Within(0.01f), "and as tall");

            var byMaterial = BakeWith(d, CombineMode.ByMaterial, false, false);
            Assert.IsNull(byMaterial.GetComponent<MeshFilter>(), "By Material: the meshes on its children");
            Assert.AreEqual(mesh.subMeshCount, byMaterial.transform.Cast<Transform>().Count(t => t.GetComponent<MeshFilter>() != null), "one a material");
            Assert.AreEqual(all, Tris(byMaterial), "every triangle kept");

            var byLevel = BakeWith(d, CombineMode.ByLevel, false, false);
            Assert.AreEqual(d.Plan.levels.Count, byLevel.transform.Cast<Transform>().Count(t => t.GetComponent<MeshFilter>() != null), "By Level: one a level (the roof with the top one)");
            Assert.AreEqual(all, Tris(byLevel));

            var byRoom = BakeWith(d, CombineMode.ByRoom, false, false);
            Assert.GreaterOrEqual(byRoom.transform.Cast<Transform>().Count(t => t.GetComponent<MeshFilter>() != null), d.Plan.levels.Count, "By Room: at least one a level");
            Assert.AreEqual(all, Tris(byRoom));

            var lod = BakeWith(d, CombineMode.None, false, true);
            var group = lod.GetComponent<LODGroup>();
            Assert.IsNotNull(group, "Generate LODs: a LODGroup");
            var levels = group.GetLODs();
            Assert.AreEqual(3, levels.Length);
            Assert.AreSame(lod.GetComponent<MeshRenderer>(), levels[0].renderers[0]);
            foreach (var l in levels) Assert.IsTrue(EditorUtility.IsPersistent(l.renderers[0].GetComponent<MeshFilter>().sharedMesh), "its meshes saved");
            Assert.Less(levels[2].renderers[0].GetComponent<MeshFilter>().sharedMesh.vertexCount, levels[1].renderers[0].GetComponent<MeshFilter>().sharedMesh.vertexCount);
        }

        [Test]
        public void StaticMesh_KeepsTriggersAndBlockPassage_AndIdenticalHousesShareTheirMeshes()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var trig = House(Vector3.zero, "Trigger");
            var holder = trig.transform.Find(PlanColliders.HolderName);
            int boxes = holder.GetComponentsInChildren<BoxCollider>(true).Length;
            foreach (var c in holder.GetComponentsInChildren<BoxCollider>(true)) c.isTrigger = true;
            int meshes = holder.GetComponentsInChildren<MeshCollider>(true).Length; // the roof's (a concave mesh is never a trigger)
            var baked = PlanBake.Bake(new[] { trig }, BakeMode.Copy, BakeUv2.Disabled, Folder, BakeColliders.StaticMesh)[0];
            var h = baked.transform.Find(PlanColliders.HolderName);
            Assert.AreEqual(boxes, h.GetComponentsInChildren<BoxCollider>(true).Length, "triggers: kept as they are");
            foreach (var c in h.GetComponentsInChildren<BoxCollider>(true)) Assert.IsTrue(c.isTrigger);
            Assert.LessOrEqual(h.GetComponentsInChildren<MeshCollider>(true).Length, Mathf.Max(1, meshes), "the solid ones: one mesh collider");

            var a = House(new Vector3(40f, 0f, 0f), "A");
            int door = a.Plan.openings.FindIndex(o => o.kind == OpeningKind.Door);
            Assume.That(door >= 0, "the house has a door");
            Assert.IsTrue(PlanEdits.Edit(a, "Block", p =>
            {
                var o = p.openings[door];
                o.fill = OpeningFill.Generated;
                o.model.doorMode = DoorMode.Static;
                o.model.blockPassage = true;
                p.openings[door] = o;
                return true;
            }));
            PlanMeshes.Build(a);
            int blocks = PlanColliders.BlockBoxes(a.Plan).Count;
            Assert.Greater(blocks, 0, "a Static door that blocks");
            var b = PlanHouse.Create(new Vector3(80f, 0f, 0f), HouseOptions.Box(11f, 9f, 2), "B");
            b.SetPlan(JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(a.Plan)));
            PlanMeshes.Build(b);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh, "the same house");
            var both = PlanBake.Bake(new[] { a, b }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, colliders = BakeColliders.StaticMesh, exteriorOnly = true, generateLods = true }, Folder);
            Assert.AreEqual(2, both.Count);
            var ha = both[0].transform.Find(PlanColliders.HolderName);
            Assert.AreEqual(1, ha.GetComponentsInChildren<MeshCollider>(true).Length);
            Assert.AreEqual(blocks, ha.Find("Block Passage").GetComponentsInChildren<BoxCollider>(true).Length, "Block Passage kept");
            Assert.AreSame(both[0].GetComponent<MeshFilter>().sharedMesh, both[1].GetComponent<MeshFilter>().sharedMesh, "identical houses share their baked mesh");
            Assert.AreSame(ha.GetComponent<MeshCollider>().sharedMesh, both[1].transform.Find(PlanColliders.HolderName).GetComponent<MeshCollider>().sharedMesh, "and their collider mesh");
            Assert.AreSame(both[0].transform.Find("LOD1").GetComponent<MeshFilter>().sharedMesh, both[1].transform.Find("LOD1").GetComponent<MeshFilter>().sharedMesh, "and their LODs");
        }

        [Test]
        public void ByRoom_GroupsByThePlansRooms_AndExteriorOnlyKeepsAGardenWall()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = House(Vector3.zero, "House");
            Assume.That(d.Plan.rooms.Count > 1, "the house has rooms");
            var byRoom = BakeWith(d, CombineMode.ByRoom, false, false);
            var names = byRoom.transform.Cast<Transform>().Where(t => t.GetComponent<MeshFilter>() != null).Select(t => t.name).ToList();
            Assert.IsTrue(names.Exists(n => n.EndsWith("Shared")), "the walls between rooms: Shared " + string.Join(", ", names));
            Assert.IsTrue(names.Exists(n => n.EndsWith("Unassigned")), "the roof: Unassigned");
            foreach (var r in d.Plan.rooms) Assert.IsTrue(names.Exists(n => n.Contains(r.name)), "a group for " + r.name);

            // a free-standing garden wall (no room beside it) stays with Exterior Only
            var before = Tris(BakeWith(d, CombineMode.None, true, false));
            Assert.IsTrue(PlanEdits.Edit(d, "Garden wall", p => !BuildingPlanOps.AddWall(p, p.levels[0].id, new List<Vector2> { new Vector2(10f, -8f), new Vector2(16f, -8f) }, false, 0.2f).IsNone));
            PlanMeshes.Build(d);
            var after = Tris(BakeWith(d, CombineMode.None, true, false));
            Assert.Greater(after, before, "the garden wall is kept");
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
