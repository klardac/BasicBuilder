using System.Collections.Generic;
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
        const string Folder = "Assets/__BBStabilityTest";
        GameObject root;
        readonly List<GameObject> made = new List<GameObject>();

        [OneTimeSetUp]
        public void Install()
        {
            Library.Install(Folder, false);
            HouseOps.LibraryFolder = Folder;
        }

        [OneTimeTearDown]
        public void Remove()
        {
            HouseOps.LibraryFolder = Library.Folder;
            AssetDatabase.DeleteAsset(Folder);
        }

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            root = new GameObject("Stability Test Root");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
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

        // ------------------------------------------------------------------ S1.1: stairwells

        /// <summary>Whether an upward face of the mesh lies over a point (world XZ) at about this height.</summary>
        static bool Covered(MeshFilter mf, Vector2 p, float y)
        {
            var m = mf.sharedMesh;
            if (m == null) return false;
            var v = m.vertices.Select(mf.transform.TransformPoint).ToArray();
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                if (Mathf.Abs(a.y - y) > 0.05f || Mathf.Abs(b.y - y) > 0.05f || Mathf.Abs(c.y - y) > 0.05f) continue;
                if (Vector3.Cross(b - a, c - a).y <= 0f) continue;
                Vector2 A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z), C = new Vector2(c.x, c.z);
                float d1 = Polyline.Cross(B - A, p - A), d2 = Polyline.Cross(C - B, p - B), d3 = Polyline.Cross(A - C, p - C);
                if (d1 >= 0f && d2 >= 0f && d3 >= 0f || d1 <= 0f && d2 <= 0f && d3 <= 0f) return true;
            }
            return false;
        }

        BuilderFloor Floor(string name, float x)
        {
            var b = LevelOps.CreateBuilding("Stability " + name, new Vector3(x, 0f, 0f));
            b.transform.SetParent(root.transform, true);
            return PartOps.CreateFloor(new[] { new PlanPoint(0, 0), new PlanPoint(4, 0), new PlanPoint(4, 3), new PlanPoint(0, 3) }, b.GetLevels()[0].transform);
        }

        static void Hole(BuilderFloor f, float x, float z, float w, float d)
        {
            var go = new GameObject("Hole");
            go.transform.SetParent(f.transform, false);
            go.transform.localPosition = new Vector3(x, 0f, z);
            var h = go.AddComponent<BuilderFloorHole>();
            h.width = w; h.depth = d;
        }

        /// <summary>Over each point (floor plan): open or not, in the mesh and in the collider.</summary>
        static void AssertOpen(BuilderFloor f, string label, params (float x, float z, bool open)[] at)
        {
            BuilderSystem.RefreshAll();
            Physics.SyncTransforms();
            Assert.IsEmpty(BuilderSystem.Warnings(f), label);
            float top = f.transform.TransformPoint(new Vector3(0f, f.topOffset, 0f)).y;
            foreach (var (x, z, open) in at)
            {
                var p = f.transform.TransformPoint(new Vector3(x, 0f, z));
                Assert.AreEqual(!open, Covered(f.GetComponent<MeshFilter>(), new Vector2(p.x, p.z), top), $"{label}: mesh at ({x}, {z})");
                bool hit = Physics.Raycast(new Vector3(p.x, top + 1f, p.z), Vector3.down, out var rh, 2f) && rh.collider.transform.IsChildOf(f.transform);
                Assert.AreEqual(!open, hit, $"{label}: collider at ({x}, {z})");
            }
        }

        [Test]
        public void FloorHole_OverTheEdge_IsCutAsANotch()
        {
            var f = Floor("Notch edge", 0f);
            Hole(f, 4f, 1.5f, 1f, 1f); // half of it past the east edge
            AssertOpen(f, "edge", (3.75f, 1.5f, true), (3.75f, 0.5f, false), (1f, 1.5f, false));
        }

        [Test]
        public void FloorHole_OverACorner_IsCutAsANotch()
        {
            var f = Floor("Notch corner", 10f);
            Hole(f, 4f, 3f, 1f, 1f);
            AssertOpen(f, "corner", (3.75f, 2.75f, true), (3.25f, 2.75f, false), (3.75f, 2.25f, false));
        }

        [Test]
        public void OverlappingHoles_AreCutAsOne()
        {
            var f = Floor("Overlap", 20f);
            Hole(f, 1.5f, 1.5f, 1f, 1f);
            Hole(f, 2.2f, 1.5f, 1f, 1f);
            AssertOpen(f, "overlap", (1.2f, 1.5f, true), (1.85f, 1.5f, true), (2.5f, 1.5f, true), (3.4f, 1.5f, false), (1.85f, 2.3f, false));
        }

        [Test]
        public void TouchingHoles_AreCutAsOne()
        {
            var f = Floor("Touch", 30f);
            Hole(f, 1f, 1.5f, 1f, 1f);
            Hole(f, 2f, 1.5f, 1f, 1f); // shares its west side with the first's east side
            AssertOpen(f, "touch", (0.75f, 1.5f, true), (1.5f, 1.5f, true), (2.25f, 1.5f, true), (3.25f, 1.5f, false));
        }

        /// <summary>
        /// A 1.80 m person (radius 0.30 m) goes up the stairs: nothing but the stairs and their railings is in their way, with
        /// 2.00 m over each tread, and they can step off at the top.
        /// </summary>
        static void AssertWalkable(BuilderStairs st, string label)
        {
            Physics.SyncTransforms();
            var spec = BuilderSystem.Describe(st);
            var lay = StairMesher.Plan(spec);
            var stt = st.transform;
            bool Ours(Collider c) => c.transform.IsChildOf(stt) || c.GetComponentInParent<BuilderRailing>() != null || c.GetComponentInParent<BuilderStairs>() == st;
            void Clear(Vector3 local, string where)
            {
                var foot = stt.TransformPoint(local);
                var hits = Physics.OverlapCapsule(foot + Vector3.up * 0.35f, foot + Vector3.up * 1.70f, 0.3f).Where(c => !Ours(c)).ToList();
                Assert.IsEmpty(hits.Select(c => c.name), $"{label}: in the way {where} at {foot} (stairs at {stt.position}, fwd {stt.forward}, width {spec.width}): {string.Join(", ", hits.Select(Path))}");
            }
            foreach (var pl in lay.modules)
            {
                float mid = (pl.acrossMin + pl.acrossMax) * 0.5f;
                if (pl.kind == StairModuleKind.Landing) { Clear(pl.Point(pl.length * 0.5f, mid, pl.y0), $"on landing {pl.module}"); continue; }
                for (int k = 1; k <= pl.steps; k++) Clear(pl.Point((k - 0.5f) * spec.going, mid, pl.y0 + k * lay.riser), $"on step {k} of flight {pl.module}");
            }
            Clear(lay.end + lay.endDir * 0.45f + Vector3.up * 0.02f, "stepping off at the top");
        }

        static string Path(Collider c)
        {
            var parts = new List<string>();
            for (var t = c.transform; t != null && t.GetComponent<Building>() == null; t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts) + $" {c.bounds.min}..{c.bounds.max}";
        }

        [Test]
        public void HouseStairs_CanBeWalkedUp_InEverySize()
        {
            float x = 100f;
            foreach (var (w, d) in new[] { (6f, 6f), (8f, 7f), (11f, 9f), (14f, 10f), (16f, 12f) })
            {
                var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
                var h = HouseOps.Create(new Vector3(x += 40f, 0f, 0f), w, d, 2, 0.2f, theme, HouseSide.MinusZ);
                made.Add(h.gameObject);
                BuilderSystem.RefreshAll();
                var b = h.GetComponent<Building>();
                var st = b.GetComponentInChildren<BuilderStairs>();
                Assert.IsNotNull(st, $"{w}x{d}: stairs");
                foreach (var f in b.GetLevels()[1].GetComponentsInChildren<BuilderFloor>())
                    Assert.IsEmpty(BuilderSystem.Warnings(f), $"{w}x{d}: {f.transform.parent.name}/{f.name}");
                AssertWalkable(st, $"{w}x{d}");
            }
        }

        [Test]
        public void MovingStairs_MovesTheirStairwell()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(300f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            BuilderSystem.RefreshAll();
            var b = h.GetComponent<Building>();
            var st = b.GetComponentInChildren<BuilderStairs>();
            int Wells() => b.GetLevels()[1].GetComponentsInChildren<BuilderFloor>().Sum(f => FloorHoles.Collect(f, 0.2f).Count(x => x.name.StartsWith("Stairwell")));
            Assert.Greater(Wells(), 0);
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(st.transform, "Move Stairs");
            st.transform.position += Vector3.up * 5f; // off the floor above: no well
            BuilderSystem.MarkDirty(st.transform);
            BuilderSystem.RefreshAll();
            Assert.AreEqual(0, Wells(), "the well goes with the stairs");
            Undo.PerformUndo();
            BuilderSystem.RefreshAll();
            Assert.Greater(Wells(), 0, "and comes back with undo");
            AssertWalkable(st, "after undo");
        }
    }
}
