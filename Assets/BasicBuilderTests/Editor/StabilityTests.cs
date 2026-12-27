using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// Stabilization (S0-S1): regressions for the problems found by hand in the alpha. Each test fails on the code before
    /// its fix.
    /// </summary>
    public class StabilityTests
    {
        GameObject root;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            root = new GameObject("Stability Test Root");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var b in Object.FindObjectsByType<Building>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (b != null && b.name.StartsWith("Stability")) Object.DestroyImmediate(b.gameObject);
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (d != null) Object.DestroyImmediate(d.gameObject);
            if (root != null) Object.DestroyImmediate(root);
            Undo.ClearAll();
        }

        // ------------------------------------------------------------------ S0: the sample keeps the undo history

        [Test]
        public void RoofedSample_KeepsTheUndoHistory_AndUndoesInOneStep()
        {
            var earlier = new GameObject("Stability Earlier Work");
            Undo.RegisterCreatedObjectUndo(earlier, "Earlier Work");
            Undo.IncrementCurrentGroup();
            var d = DirectEdit.CreateRoofedSample();
            Assert.IsNotNull(d);
            Assert.IsNotNull(GameObject.Find("Basic Builder 3 • Own roof"));

            Undo.PerformUndo();
            Assert.IsTrue(d == null, "one undo removes the sample house");
            Assert.IsNull(GameObject.Find("Basic Builder 3 • Own roof"), "and its own roof with it");
            Assert.IsTrue(earlier != null, "the work before it stays");

            Undo.PerformUndo();
            Assert.IsTrue(earlier == null, "the work before it can still be undone");
        }

        // ------------------------------------------------------------------ S1.5: a room's wall settings

        [Test]
        public void RoomWallThickness_SetFromTheWall_ChangesTheRoom_AndStays()
        {
            var b = LevelOps.CreateBuilding("Stability Room Walls", Vector3.zero);
            var r = RoomLayout.Create(b.GetLevels()[0].transform, Vector3.zero, Quaternion.identity, 5f, 4f, 0.2f, false);
            BuilderSystem.RefreshAll();
            var walls = b.GetComponentsInChildren<BuilderWall>();
            Assert.Greater(walls.Length, 0);
            Assert.AreSame(r, BuilderRoomEditor.Owner(walls[0]), "the inspector sees the wall as the room's");
            Undo.IncrementCurrentGroup();

            // two walls of the same room selected: the room is set once
            BuilderWallEditor.SetRoomThickness(walls.Select(BuilderRoomEditor.Owner).ToArray(), 0.4f);
            BuilderSystem.RefreshAll();
            Assert.AreEqual(0.4f, r.Thickness, 1e-5f);
            foreach (var w in b.GetComponentsInChildren<BuilderWall>()) Assert.AreEqual(0.4f, w.thickness, 1e-5f, $"{w.name} follows the room and keeps it");

            Undo.PerformUndo();
            BuilderSystem.RefreshAll();
            Assert.AreEqual(0.2f, r.Thickness, 1e-5f, "one undo step brings it back");
            foreach (var w in b.GetComponentsInChildren<BuilderWall>()) Assert.AreEqual(0.2f, w.thickness, 1e-5f);
        }

        // ------------------------------------------------------------------ S1.3: sill

        BuilderWall Wall(string name, float x, float length = 5f)
        {
            var b = LevelOps.CreateBuilding("Stability " + name, new Vector3(x, 0f, 0f));
            b.transform.SetParent(root.transform, true);
            b.GetLevels()[0].height = 3f;
            LevelOps.Restack(b);
            return PartOps.CreateWall(new[] { new PlanPoint(new Vector2(-length * 0.5f, 0)), new PlanPoint(new Vector2(length * 0.5f, 0)) }, false, b.GetLevels()[0].transform, 0.2f);
        }

        static BuilderOpening Window(BuilderWall w, float along = 0f)
        {
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Window;
            go.transform.localPosition = new Vector3(along, 0.9f, 0f);
            return o;
        }

        static int Verts(BuilderWall w) => w.GetComponent<MeshFilter>().sharedMesh.vertexCount;

        static int SillVerts(BuilderWall w, BuilderOpening o)
        {
            o.sill = false;
            BuilderSystem.RefreshAll();
            int without = Verts(w);
            o.sill = true;
            BuilderSystem.RefreshAll();
            return Verts(w) - without;
        }

        [Test]
        public void Sill_IsBuilt_WhateverSidesTheTrimIsOn()
        {
            float x = 0f;
            foreach (var shape in new[] { OpeningShape.Rectangle, OpeningShape.Arch, OpeningShape.Circle })
                foreach (var (trim, sides) in new[] { (false, TrimSides.Outside), (true, TrimSides.Outside), (true, TrimSides.Inside), (true, TrimSides.Both) })
                    foreach (bool back in new[] { false, true })
                    {
                        var w = Wall($"Sill {shape} {trim} {sides} {back}", x += 10f);
                        var o = Window(w);
                        o.shape = shape; o.trim = trim; o.trimSides = sides; o.faceBack = back;
                        int added = SillVerts(w, o);
                        string label = $"{shape}, trim {trim} {sides}, back {back}";
                        Assert.IsFalse(BuilderSystem.OpeningIssues.ContainsKey(o), $"{label}: refused: {(BuilderSystem.OpeningIssues.TryGetValue(o, out var why) ? why : "")}");
                        Assert.Greater(added, 0, $"{label}: the sill adds to the wall");
                    }
        }

        [Test]
        public void Sill_ThatDoesNotFit_KeepsTheTrim()
        {
            // a window near the wall's end: its trim fits, its sill's overhang would pass the end
            var w = Wall("Sill near the end", 0f, 3f);
            var o = Window(w, 1.5f - 0.6f - 0.09f);
            o.trim = true; o.trimSides = TrimSides.Outside; o.trimWidth = 0.08f;
            o.snapToWall = false;
            o.sill = false;
            BuilderSystem.RefreshAll();
            Assert.IsFalse(BuilderSystem.OpeningIssues.ContainsKey(o), "the trim alone fits");
            int withTrim = Verts(w);
            o.sillOverhang = 0.1f;
            o.sill = true;
            BuilderSystem.RefreshAll();
            Assert.IsTrue(BuilderSystem.OpeningIssues.TryGetValue(o, out string why), "the sill is refused");
            StringAssert.Contains("sill", why);
            Assert.AreEqual(withTrim, Verts(w), "and the trim is kept as it was");
        }
    }
}
