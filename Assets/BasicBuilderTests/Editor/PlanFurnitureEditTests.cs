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
    /// <summary>M9.7c-d: furniture shown apart from the house (edits never make its mesh again), dragged, shown per camera, baked.</summary>
    public class PlanFurnitureEditTests
    {
        const string Folder = "Assets/__BBFurnitureTest";

        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close()
        {
            PlanFurnitureDraw.ShowNearby = false;
            PlanFurnitureRules.SnapDistance = 0.3f;
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
        }

        static BuildingData Furnished(Vector3 at, out PartId chair)
        {
            var d = PlanHouse.Create(at, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var room = d.Plan.rooms[0].id;
            chair = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair);
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Table);
            PlanMeshes.Update();
            return d;
        }

        [Test]
        public void EditingFurniture_NeverMakesTheHouseAgain_AndIsOneUndoStep()
        {
            var d = Furnished(Vector3.zero, out var chair);
            Assert.IsFalse(chair.IsNone);
            PlanTiming.Ms.Clear();
            PlanTiming.On = true;
            try
            {
                Undo.IncrementCurrentGroup(); // each edit its own step, as the user's are
                Assert.IsTrue(PlanEdits.Edit(d, "Move Chair", p => { BuildingPlanOps.Furniture(p, chair).position += Vector2.right; return true; }));
                PlanMeshes.Build(d); // as an edit's caller does
                PlanMeshes.Update();
                Assert.IsFalse(PlanTiming.Ms.Keys.Any(k => k.StartsWith("build") || k.StartsWith("pieces")), "nothing of the house made: " + string.Join(", ", PlanTiming.Ms.Keys));
                // a wall edit does make it again
                Undo.IncrementCurrentGroup();
                Assert.IsTrue(PlanEdits.Edit(d, "Thicker", p => { p.walls[0].thickness += 0.05f; return true; }));
                PlanMeshes.Build(d);
                Assert.IsTrue(PlanTiming.Ms.Keys.Any(k => k.StartsWith("build")), "a wall edit builds");
            }
            finally { PlanTiming.On = false; }
            var before = BuildingPlanOps.Furniture(d.Plan, chair).position;
            Undo.PerformUndo(); // the wall
            Undo.PerformUndo(); // the chair
            Assert.Less(Vector2.Distance(before - Vector2.right, BuildingPlanOps.Furniture(d.Plan, chair).position), 1e-4f, "one Undo step a move");
        }

        [Test]
        public void Drag_MovesOnlyTheFurniture_ThenOneUndoStep()
        {
            var d = Furnished(Vector3.zero, out var chair);
            var start = BuildingPlanOps.Furniture(d.Plan, chair).position;
            var mesh = d.GetComponent<MeshFilter>().sharedMesh;
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Part, part = chair, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1 });
            PlanFurnitureRules.SnapDistance = 0f; // M9.8: moved freely here (put against a wall: PlanFurnitureToolsTests); set back in Close
            Assert.IsTrue(drag.Move(new Vector2(0.5f, 0.25f), false));
            drag.Show();
            Assert.IsTrue(PlanFurnitureDraw.Dragging.ContainsKey((d, chair)), "drawn where it is dragged");
            Assert.AreSame(mesh, d.GetComponent<MeshFilter>().sharedMesh, "the house's mesh untouched while dragging");
            Assert.AreEqual(start, BuildingPlanOps.Furniture(d.Plan, chair).position, "the plan unchanged till let go");
            Assert.IsTrue(drag.Commit());
            Assert.IsFalse(PlanFurnitureDraw.Dragging.ContainsKey((d, chair)));
            Assert.AreEqual(start + new Vector2(0.5f, 0.25f), BuildingPlanOps.Furniture(d.Plan, chair).position);
            Undo.PerformUndo();
            Assert.AreEqual(start, BuildingPlanOps.Furniture(d.Plan, chair).position);
        }

        [Test]
        public void Shown_ForTheSelectedBuilding_NearbyByChoice_NeverAtLod1Size()
        {
            var d = Furnished(Vector3.zero, out _);
            var go = new GameObject("cam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = new Vector3(5f, 5f, -15f);
            cam.transform.LookAt(d.GetComponent<MeshRenderer>().bounds.center);
            Selection.activeObject = null;
            Assert.IsFalse(PlanFurnitureDraw.Shows(d, cam), "not selected: hidden by default");
            PlanFurnitureDraw.ShowNearby = true;
            Assert.IsTrue(PlanFurnitureDraw.Shows(d, cam), "nearby, on");
            cam.transform.position = new Vector3(5f, 5f, -35f);
            PlanFurnitureDraw.NearbyRadius = 1000f;
            try
            {
                cam.transform.position = d.GetComponent<MeshRenderer>().bounds.center + new Vector3(0f, 0f, -400f);
                Assert.IsFalse(PlanFurnitureDraw.Shows(d, cam), "as small as LOD1: hidden");
                Selection.activeGameObject = d.gameObject;
                Assert.IsTrue(PlanFurnitureDraw.Shows(d, cam), "selected: always");
                cam.targetTexture = new RenderTexture(64, 64, 16);
                cam.Render();
                Assert.AreEqual(2, PlanFurnitureDraw.DrawnItems, "drawn by the camera");
                Assert.Greater(PlanFurnitureDraw.DrawCalls, 2);
                var rt = cam.targetTexture;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
            }
            finally { PlanFurnitureDraw.NearbyRadius = 40f; }
            Object.DestroyImmediate(go);
        }

        [Test]
        public void Bake_IncludesTheFurniture_WithSavedMaterials_AndExteriorOnlyLeavesItOut()
        {
            var d = Furnished(Vector3.zero, out _);
            var baked = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, generateLods = true }, Folder)[0];
            var furniture = baked.transform.Find("Furniture");
            Assert.IsNotNull(furniture, "a Furniture child");
            var mr = furniture.GetComponentInChildren<MeshRenderer>();
            Assert.IsNotNull(mr);
            Assert.Greater(mr.GetComponent<MeshFilter>().sharedMesh.triangles.Length, 300);
            foreach (var r in baked.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials) Assert.IsTrue(m == null || EditorUtility.IsPersistent(m), r.name + ": " + (m != null ? m.name : "") + " is saved (the LOD glass, the furniture's defaults)");
            // M9.9: Shared Models (the default): a renderer a piece; their colliders made in a player near the players
            Assert.AreEqual(2, furniture.GetComponentsInChildren<MeshRenderer>(true).Length, "a renderer a piece");
            Assert.AreEqual(0, furniture.GetComponentsInChildren<BoxCollider>(true).Length, "no collider kept");
            var pool = furniture.GetComponent<BuildingFurnitureColliders>();
            Assert.IsNotNull(pool);
            Assert.AreEqual(2, pool.colliders.Count, "a box each, made when wanted");
            Assert.IsFalse(pool.permanent);
            // M9.8: gone at the house's LOD1 size, as in the editor
            var g = furniture.GetComponent<LODGroup>();
            Assert.IsNotNull(g, "a LOD group of its own");
            var lods = g.GetLODs();
            Assert.AreEqual(1, lods.Length);
            Assert.AreEqual(PlanLod.Lod1, lods[0].screenRelativeTransitionHeight, 1e-5f);
            CollectionAssert.Contains(lods[0].renderers, mr);
            Assert.AreEqual(d.GetComponent<MeshRenderer>().bounds.size.magnitude, g.size, 1e-3f, "the house's size");
            var outside = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, exteriorOnly = true }, Folder)[0];
            Assert.IsNull(outside.transform.Find("Furniture"), "the room's furniture is inside");
            var none = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, includeFurniture = false }, Folder)[0];
            Assert.IsNull(none.transform.Find("Furniture"));
            var excluded = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, furnitureMode = FurnitureBake.ExcludeFurniture }, Folder)[0];
            Assert.IsNull(excluded.transform.Find("Furniture"), "Exclude Furniture");
        }

        [Test]
        public void Bake_SharedModels_OneMeshAModel_Combined_OneAMaterial_PermanentColliders()
        {
            var d = Furnished(Vector3.zero, out _);
            var room = d.Plan.rooms[0].id;
            Undo.IncrementCurrentGroup();
            var second = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair);
            Undo.IncrementCurrentGroup();
            var chair = d.Plan.furniture.Find(f => f.model.type == FurnitureType.Chair && f.id != second);
            Assert.IsTrue(PlanEdits.Edit(d, "Same", q => { BuildingPlanOps.Furniture(q, second).model = JsonUtility.FromJson<PlanFurnitureModel>(JsonUtility.ToJson(chair.model)); return true; }));
            var other = PlanHouse.Create(new Vector3(40f, 0f, 0f), HouseOptions.Box(11f, 9f, 2), "Other");
            PlanMeshes.Build(other);
            PlanFurnitureRules.AddToRoom(other, other.Plan.rooms[0].id, FurnitureType.Chair);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanEdits.Edit(other, "Same", q => { q.furniture[0].model = JsonUtility.FromJson<PlanFurnitureModel>(JsonUtility.ToJson(chair.model)); return true; }));

            var baked = PlanBake.Bake(new[] { d, other }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled }, Folder);
            var chairs = baked.SelectMany(b => b.transform.Find("Furniture").GetComponentsInChildren<MeshFilter>()).Where(f => f.name == "Chair").ToList();
            Assert.AreEqual(3, chairs.Count);
            Assert.AreEqual(1, chairs.Select(f => f.sharedMesh).Distinct().Count(), "three chairs of one model, two buildings: one mesh");
            Assert.IsTrue(EditorUtility.IsPersistent(chairs[0].sharedMesh));
            Assert.IsTrue(chairs[0].GetComponent<MeshRenderer>().sharedMaterials.All(m => m == null || m.enableInstancing), "drawn instanced");

            var combined = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, furnitureMode = FurnitureBake.Combined }, Folder)[0];
            var cf = combined.transform.Find("Furniture");
            Assert.AreEqual(1, cf.GetComponentsInChildren<MeshRenderer>().Length, "Combined: one mesh, a submesh a material");
            Assert.Greater(cf.GetComponentInChildren<MeshFilter>().sharedMesh.subMeshCount, 1);

            var kept = PlanBake.Bake(new[] { d }, BakeMode.Copy, new BakeOptions { uv2 = BakeUv2.Disabled, permanentFurnitureColliders = true }, Folder)[0];
            var kf = kept.transform.Find("Furniture");
            Assert.AreEqual(3, kf.GetComponentsInChildren<BoxCollider>(true).Length, "all made and kept");
            Assert.IsNull(kf.GetComponent<BuildingFurnitureColliders>());
        }

        [Test]
        public void FloorFurniture_FollowsItsLevelsHeight_CeilingHangsFromIt()
        {
            var d = Furnished(Vector3.zero, out var chair);
            var p = d.Plan;
            float y0 = PlanFurnitureDraw.Pose(p, BuildingPlanOps.Furniture(p, chair)).GetColumn(3).y;
            Assert.IsTrue(PlanEdits.Edit(d, "Raise", q => { for (int i = 0; i < q.levels.Count; i++) { var l = q.levels[i]; l.elevation += 0.5f; q.levels[i] = l; } return true; }));
            Assert.AreEqual(y0 + 0.5f, PlanFurnitureDraw.Pose(d.Plan, BuildingPlanOps.Furniture(d.Plan, chair)).GetColumn(3).y, 1e-4f);
            var f = BuildingPlanOps.Furniture(d.Plan, chair);
            f.anchor = FurnitureAnchor.Ceiling; f.height = 0f;
            var level = d.Plan.levels.Find(l => l.id == f.level);
            Assert.AreEqual(level.elevation + PlanGeometry.ClearHeight(d.Plan, level) - f.model.size.y, PlanFurnitureDraw.Pose(d.Plan, f).GetColumn(3).y, 1e-4f);
        }
    }
}
