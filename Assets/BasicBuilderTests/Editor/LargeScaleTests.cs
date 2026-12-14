using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Large-scale work: repeating levels, building presets, room templates, exterior-only bakes, LODs, the building manager.</summary>
    public class LargeScaleTests
    {
        Building b;
        readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Large Scale Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        BuildingLevel L(int i) => b.GetLevels()[i];

        // ------------------------------------------------------------------ repeating levels

        [Test]
        public void RepeatLevels_StacksCopies_RoofOnlyOnTop_OneUndo()
        {
            RoomLayout.Create(L(0).transform, new Vector3(3f, 0f, 2f), Quaternion.identity, 6f, 4f, 0.2f, false);
            var upper = LevelOps.AddLevel(b, true);
            RoomLayout.Create(upper.transform, new Vector3(3f, 0f, 2f), Quaternion.identity, 6f, 4f, 0.2f, true);
            BuilderSystem.RefreshAll();
            int revision = BuilderSystem.Revision;

            var copies = LevelOps.RepeatLevels(upper, upper, 3);
            Assert.AreEqual(3, copies.Count);
            Assert.AreEqual(0, BuilderSystem.Revision - revision, "nothing is rebuilt until the one refresh after");
            var levels = b.GetLevels();
            Assert.AreEqual(5, levels.Count);
            for (int i = 1; i < levels.Count; i++)
                Assert.AreEqual(levels[i - 1].elevation + levels[i - 1].height, levels[i].elevation, 1e-4f, "stacked one on another");
            BuilderSystem.RefreshAll();
            var withRoof = levels.Where(l => l.GetComponentsInChildren<BuilderRoom>().Any(r => r.Roof)).ToList();
            CollectionAssert.AreEqual(new[] { levels[4] }, withRoof, "only the new top keeps the roof");
            Assert.AreEqual(1, b.GetComponentsInChildren<BuilderRoof>().Length);

            Undo.PerformUndo();
            Assert.AreEqual(2, b.GetLevels().Count, "one undo takes it all back");
            Assert.IsTrue(upper.GetComponentInChildren<BuilderRoom>().Roof, "and gives the roof back");
        }

        // ------------------------------------------------------------------ presets and templates

        const string PresetFolder = "Assets/__BBPresetTest";

        void WithPresetFolder(System.Action test)
        {
            BuildingPresets.Folder = PresetFolder;
            try { test(); }
            finally
            {
                BuildingPresets.Folder = "Assets/Basic Builder Presets";
                AssetDatabase.DeleteAsset(PresetFolder);
            }
        }

        [Test]
        public void ABuildingPreset_IsPlacedOnItsOwn_WithEverything() => WithPresetFolder(() =>
        {
            RoomLayout.Create(L(0).transform, new Vector3(3f, 0f, 2f), Quaternion.identity, 6f, 4f, 0.2f, true);
            BuilderSystem.RefreshAll();
            int parts = BuilderSystem.PartTypes.Sum(t => b.GetComponentsInChildren(t).Length);
            string path = BuildingPresets.SaveBuilding(b, "Test House");
            var preset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(preset);
            Assert.IsNotNull(BuildingPresets.PictureOf(preset), "with a picture");
            StringAssert.Contains("1 room(s)", BuildingPresets.Info(preset));
            CollectionAssert.Contains(BuildingPresets.All(BuildingPresets.Buildings), preset);

            var placed = BuildingPresets.PlaceBuilding(preset, new Vector3(40f, 0f, 0f));
            created.Add(placed);
            Assert.IsFalse(PrefabUtility.IsPartOfAnyPrefab(placed), "not linked to the preset");
            Assert.AreEqual(parts, BuilderSystem.PartTypes.Sum(t => placed.GetComponentsInChildren(t).Length));
            foreach (var f in placed.GetComponentsInChildren<MeshFilter>()) Assert.IsNotNull(f.sharedMesh, f.name + " is built");
            Assert.AreEqual(new Vector3(40f, 0f, 0f), placed.transform.position);
            var wall = placed.GetComponentInChildren<BuilderWall>();
            wall.thickness = 0.35f;
            BuilderSystem.RefreshAll();
            Assert.AreEqual(0.2f, b.GetComponentInChildren<BuilderWall>().thickness, 1e-6f, "the source is its own");
        });

        [Test]
        public void ARoomTemplate_IsPlacedOnALevel_AndJoinsItsWalls() => WithPresetFolder(() =>
        {
            var a = RoomLayout.Create(L(0).transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, false);
            var c = RoomLayout.Create(L(0).transform, new Vector3(6f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, false);
            BuilderSystem.RefreshAll();
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(BuildingPresets.SaveRooms(new[] { a, c }, "Two Rooms"));
            Assert.IsNotNull(template);
            var upper = LevelOps.AddLevel(b, true);
            var rooms = BuildingPresets.PlaceRooms(template, upper, new Vector3(4f, 0f, 2f));
            Assert.AreEqual(2, rooms.Count);
            foreach (var r in rooms) Assert.AreSame(upper.transform, r.transform.parent, "the level's own rooms");
            Assert.AreEqual(4f, rooms.Average(r => r.transform.position.x), 1e-3f, "round the point");
            Assert.AreEqual(upper.transform.position.y, rooms[0].transform.position.y, 1e-4f, "on the level");
            Assert.AreEqual(L(0).GetComponentsInChildren<BuilderWall>().Length, upper.GetComponentsInChildren<BuilderWall>().Length, "the shared wall is shared again");
            Undo.PerformUndo();
            Assert.IsEmpty(upper.GetComponentsInChildren<BuilderRoom>(), "one undo takes them away");
        });

        // ------------------------------------------------------------------ inside and outside

        /// <summary>Two rooms side by side (their middle wall shared), with or without a roof over them.</summary>
        void TwoRooms(bool roof)
        {
            RoomLayout.Create(L(0).transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, roof);
            RoomLayout.Create(L(0).transform, new Vector3(6f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, roof);
            BuilderSystem.RefreshAll();
        }

        static bool Across(BuilderWall w) // the wall between the two rooms runs along z at x = 4
        {
            var ends = w.points.Select(p => w.transform.TransformPoint(new Vector3(p.position.x, 0f, p.position.y))).ToList();
            return ends.All(e => Mathf.Abs(e.x - 4f) < 0.2f);
        }

        /// <summary>A wall drawn by hand inside the first room, with a door: all inside.</summary>
        (BuilderWall wall, BuilderOpeningModel door) Partition()
        {
            var w = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0.8f, 2f)), new PlanPoint(new Vector2(3.2f, 2f)) }, false, L(0).transform, 0.1f, "Partition");
            var go = new GameObject("Door");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(2f, 0f, 2f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = 0.8f; o.height = 2f;
            var m = OpeningOps.AddModel(o);
            BuilderSystem.RefreshAll();
            return (w, m);
        }

        [Test]
        public void AWallAndDoorInsideARoofedRoom_AreInside_TheRoomsWallsAreNot()
        {
            TwoRooms(true);
            var (wall, door) = Partition();
            var parts = BuilderSystem.PartTypes.SelectMany(t => b.GetComponentsInChildren(t)).ToList();
            var inside = InteriorOps.Interior(parts);
            CollectionAssert.AreEquivalent(new Component[] { wall, door }, inside, string.Join(", ", inside.Select(p => p.name)));
            // a Bake Scope says otherwise
            wall.gameObject.AddComponent<BuilderBakeScope>().scope = BakeScope.Exterior;
            CollectionAssert.DoesNotContain(InteriorOps.Interior(parts), wall);
        }

        [Test]
        public void WithNothingOverThem_NothingIsInside()
        {
            TwoRooms(false);
            Partition();
            var parts = BuilderSystem.PartTypes.SelectMany(t => b.GetComponentsInChildren(t)).ToList();
            Assert.IsEmpty(InteriorOps.Interior(parts), "open to the sky: a yard, not a room");
        }

        [Test]
        public void AnExteriorOnlyBake_LeavesTheInsideOut_KeepsTheOuterWallsInnerFaces()
        {
            TwoRooms(true);
            Partition();
            int floors = b.GetComponentsInChildren<BuilderFloor>().Length;
            var report = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { exteriorOnly = true, removeHiddenFaces = false });
            Assert.AreEqual(2, report.interiorParts, "the partition and its door");
            Assert.IsNull(GameObject.Find("Partition"));
            Assert.Greater(report.interiorFaces, 0, "the faces of the wall the rooms share");
            Assert.GreaterOrEqual(b.GetComponentsInChildren<MeshFilter>().Count(f => f.name.StartsWith("Floor")), floors, "the floors stay");
            int middle = 0, innerFaces = 0;
            foreach (var f in b.GetComponentsInChildren<MeshFilter>().Where(f => f.name.StartsWith("Wall") && f.sharedMesh != null))
            {
                var v = f.sharedMesh.vertices; var t = f.sharedMesh.triangles; var m = f.transform.localToWorldMatrix;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[t[i]]), c1 = m.MultiplyPoint3x4(v[t[i + 1]]), c2 = m.MultiplyPoint3x4(v[t[i + 2]]);
                    var mid = (a + c1 + c2) / 3f; var n = Vector3.Cross(c1 - a, c2 - a).normalized;
                    if (Mathf.Abs(mid.x - 4f) < 0.3f && mid.z > 0.8f && mid.z < 3.2f && Mathf.Abs(n.x) > 0.9f) middle++;
                    if (Mathf.Abs(mid.x) < 0.3f && mid.z > 0.8f && mid.z < 3.2f && n.x > 0.9f) innerFaces++;
                }
            }
            Assert.AreEqual(0, middle, "the shared wall's faces are gone");
            Assert.Greater(innerFaces, 0, "an outer wall keeps its inner face (seen through windows)");
        }

        [Test]
        public void GeneratedLods_DropTheInsideLast_AndKeepTheColliders()
        {
            TwoRooms(true);
            Partition();
            int colliders = b.GetComponentsInChildren<Collider>().Length;
            var report = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { generateLods = true });
            Assert.AreEqual(1, report.lodGroups);
            var lods = b.GetComponent<LODGroup>().GetLODs();
            Assert.AreEqual(3, lods.Length);
            Assert.Less(lods[2].renderers.Length, lods[0].renderers.Length, "the lowest LOD has less");
            Assert.AreEqual(b.GetComponentsInChildren<MeshRenderer>().Length, lods[0].renderers.Length, "LOD0 has everything");
            Assert.AreEqual(colliders, b.GetComponentsInChildren<Collider>().Length, "colliders are not touched");
        }

        // ------------------------------------------------------------------ building manager

        [Test]
        public void ABatch_GoesOnPastAFailure_AndListsIt()
        {
            var other = LevelOps.CreateBuilding("Second Building", new Vector3(30f, 0f, 0f));
            created.Add(other.gameObject);
            var done = new List<Building>();
            var errors = BuildingManager.Batch("Test", new List<Building> { b, other }, x =>
            {
                if (x == b) throw new System.Exception("broken");
                done.Add(x);
            });
            CollectionAssert.AreEqual(new[] { other }, done);
            Assert.AreEqual(1, errors.Count);
            StringAssert.Contains("broken", errors[0]);
        }

        [Test]
        public void SetColliders_SetsEveryPart_InOneUndo()
        {
            TwoRooms(true);
            Undo.IncrementCurrentGroup();
            BuildingManager.SetColliders(b, PartCollider.None);
            BuilderSystem.RefreshAll();
            Assert.IsTrue(b.GetComponentsInChildren<BuilderWall>().All(w => w.colliderType == PartCollider.None));
            Assert.IsTrue(b.GetComponentsInChildren<BuilderFloor>().All(f => f.colliderType == PartCollider.None));
            Undo.PerformUndo();
            Assert.IsTrue(b.GetComponentsInChildren<BuilderWall>().All(w => w.colliderType != PartCollider.None));
        }

        [Test]
        public void RepeatLevels_ARunInTheMiddle_PushesTheLevelsAboveUp()
        {
            var one = LevelOps.AddLevel(b, true);
            var two = LevelOps.AddLevel(b, true);
            var top = LevelOps.AddLevel(b, true);
            RoomLayout.Create(top.transform, new Vector3(3f, 0f, 2f), Quaternion.identity, 6f, 4f, 0.2f, true);
            var copies = LevelOps.RepeatLevels(one, two, 2);
            Assert.AreEqual(4, copies.Count);
            var levels = b.GetLevels();
            Assert.AreEqual(8, levels.Count);
            Assert.AreSame(top, levels[7], "the top moved up above the copies");
            Assert.IsTrue(top.GetComponentInChildren<BuilderRoom>().Roof, "a run under the top leaves the roof alone");
        }
    }
}
