using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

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

        /// <summary>
        /// The sill's part of the wall's mesh (wall space): the vertices that come with it and the materials of the triangles
        /// they are in, from the wall built without it and with it.
        /// </summary>
        static (List<Vector3> verts, HashSet<string> mats) SillParts(BuilderWall w, BuilderOpening o)
        {
            static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 2000f), Mathf.RoundToInt(p.y * 2000f), Mathf.RoundToInt(p.z * 2000f));
            o.sill = false;
            BuilderSystem.RefreshAll();
            var old = new HashSet<Vector3Int>(w.GetComponent<MeshFilter>().sharedMesh.vertices.Select(Key));
            o.sill = true;
            BuilderSystem.RefreshAll();
            var m = w.GetComponent<MeshFilter>().sharedMesh;
            var v = m.vertices;
            var mats = w.GetComponent<MeshRenderer>().sharedMaterials;
            var fresh = v.Select(p => !old.Contains(Key(p))).ToArray();
            var used = new HashSet<string>();
            for (int sub = 0; sub < m.subMeshCount; sub++)
            {
                var t = m.GetTriangles(sub);
                for (int i = 0; i < t.Length; i += 3)
                    if (fresh[t[i]] && fresh[t[i + 1]] && fresh[t[i + 2]]) used.Add(sub < mats.Length && mats[sub] != null ? mats[sub].name : "none");
            }
            return (v.Where((p, i) => fresh[i]).ToList(), used);
        }

        /// <summary>Which side of the wall (wall space z) has its front face under an opening: +1 or -1 (a ray onto each face 0.3 m below the hole).</summary>
        static float FrontSide(BuilderWall w, Material front, BuilderOpening o)
        {
            var m = w.GetComponent<MeshFilter>().sharedMesh;
            var mats = w.GetComponent<MeshRenderer>().sharedMaterials;
            var v = m.vertices;
            var at = new Vector3(o.transform.localPosition.x, o.transform.localPosition.y - 0.3f, 0f);
            foreach (float side in new[] { 1f, -1f })
            {
                Vector3 from = at + Vector3.forward * side, dir = Vector3.back * side;
                float best = 9f; int hitSub = -1;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    var t = m.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], e1 = v[t[i + 1]] - a, e2 = v[t[i + 2]] - a, pv = Vector3.Cross(dir, e2);
                        float det = Vector3.Dot(e1, pv);
                        if (Mathf.Abs(det) < 1e-9f) continue;
                        Vector3 tv = from - a;
                        float u = Vector3.Dot(tv, pv) / det;
                        if (u < 0f || u > 1f) continue;
                        Vector3 q = Vector3.Cross(tv, e1);
                        float vv = Vector3.Dot(dir, q) / det, d = Vector3.Dot(e2, q) / det;
                        if (vv < 0f || u + vv > 1f || d <= 0f || d >= best) continue;
                        best = d; hitSub = sub;
                    }
                }
                if (hitSub >= 0 && hitSub < mats.Length && mats[hitSub] == front) return side;
            }
            Assert.Fail("no front face under the opening");
            return 0f;
        }

        /// <summary>The face a window looks at: its wall's front, or its back when it faces back.</summary>
        static float Facing(BuilderWall w, Material front, BuilderOpening o) => FrontSide(w, front, o) * (o.faceBack ? -1f : 1f);

        /// <summary>A sill on the side the window faces, under the hole, as wide as the hole, its trim and its overhang, in its material.</summary>
        static void AssertSill(BuilderWall w, BuilderOpening o, float side, string label)
        {
            var (verts, mats) = SillParts(w, o);
            Assert.IsFalse(BuilderSystem.OpeningIssues.ContainsKey(o), $"{label}: refused: {(BuilderSystem.OpeningIssues.TryGetValue(o, out var why) ? why : "")}");
            Assert.IsNotEmpty(verts, $"{label}: a sill is built");
            float half = w.thickness * 0.5f;
            var mm = w.GetComponent<MeshFilter>().sharedMesh; var vv = mm.vertices; var rm = w.GetComponent<MeshRenderer>().sharedMaterials;
            string subs = string.Join("; ", Enumerable.Range(0, mm.subMeshCount).Select(k => $"{(k < rm.Length && rm[k] ? rm[k].name : "-")}: z {mm.GetTriangles(k).Average(i => vv[i].z):0.###} n {mm.GetTriangles(k).Select(i => mm.normals[i].z).Average():0.##}"));
            Assert.IsTrue(verts.All(p => p.z * side >= half - 1e-3f), $"{label}: the sill is on the face the window looks at (z from {verts.Min(p => p.z):0.###} to {verts.Max(p => p.z):0.###}, that face at {side * half}; submeshes {subs}; opening forward {w.transform.InverseTransformDirection(o.transform.forward)})");
            float v0 = o.transform.localPosition.y, along = o.transform.localPosition.x;
            Assert.AreEqual(v0 - o.sillThickness, verts.Min(p => p.y), 2e-3f, $"{label}: the sill hangs under the hole by its thickness");
            float reach = o.width * 0.5f + (o.trim ? o.trimWidth : 0f) + o.sillOverhang;
            Assert.AreEqual(reach, verts.Max(p => Mathf.Abs(p.x - along)), 2e-3f, $"{label}: as wide as the hole, its trim and its overhang");
            var expected = o.trimMaterial != null ? o.trimMaterial : o.jambMaterial != null ? o.jambMaterial : w.jambMaterial;
            if (expected != null) CollectionAssert.AreEquivalent(new[] { expected.name }, mats, $"{label}: in the trim's material");
        }

        static Material Mat(string name) => new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };

        [Test]
        public void Sill_FollowsAFlip_ToTheOtherFace()
        {
            var w = Wall("Sill flip", 0f);
            w.frontMaterial = Mat("Test Front"); w.backMaterial = Mat("Test Back"); w.jambMaterial = Mat("Test Jamb");
            var o = Window(w);
            o.width = 1f; o.trim = true; o.trimSides = TrimSides.Both; o.trimMaterial = Mat("Test Trim");
            BuilderSystem.RefreshAll();
            Assert.IsFalse(o.faceBack);
            float front = Facing(w, w.frontMaterial, o);
            AssertSill(w, o, front, "facing the front");
            Undo.IncrementCurrentGroup();
            OpeningOps.Flip(o);
            AssertSill(w, o, -front, "flipped");
            Undo.PerformUndo();
            AssertSill(w, o, front, "the flip undone");
        }

        [Test]
        public void Sill_OfPresetWindows_IsWhereTheStyleSays()
        {
            float x = 200f;
            foreach (var style in new[] { "Casement Window", "Cottage Window", "Stone Surround Window", "Arched Window", "Ribbon Window" })
            {
                var w = Wall("Sill preset " + style, x += 10f);
                w.frontMaterial = Mat("Test Front"); w.backMaterial = Mat("Test Back");
                var o = Window(w);
                StyleOps.Apply(Library.Style(style, Folder), o, false);
                o.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                Assert.IsTrue(o.sill, $"{style} has a sill");
                BuilderSystem.RefreshAll();
                float front = Facing(w, w.frontMaterial, o);
                AssertSill(w, o, front, $"{style} (faces back: {o.faceBack})");
                OpeningOps.Flip(o);
                AssertSill(w, o, -front, style + " flipped");
            }
        }

        [Test]
        public void Sill_NearACorner_StopsShortOfIt_OrIsRefused()
        {
            BuilderWall Corner(string name, float x)
            {
                var b = LevelOps.CreateBuilding("Stability " + name, new Vector3(x, 0f, 0f));
                b.transform.SetParent(root.transform, true);
                b.GetLevels()[0].height = 3f;
                LevelOps.Restack(b);
                return PartOps.CreateWall(new[] { new PlanPoint(new Vector2(-3f, 0f)), new PlanPoint(new Vector2(0f, 0f)), new PlanPoint(new Vector2(0f, 3f)) }, false, b.GetLevels()[0].transform, 0.2f);
            }
            // clear of the corner: built, and it stops before it
            var w = Corner("Sill corner fits", 400f);
            w.frontMaterial = Mat("Test Front"); w.backMaterial = Mat("Test Back");
            var o = Window(w, -0.75f);
            o.width = 0.8f; o.trim = false; o.sillOverhang = 0.15f; o.snapToWall = false;
            BuilderSystem.RefreshAll();
            AssertSill(w, o, Facing(w, w.frontMaterial, o), "near the corner");
            // the overhang would pass the corner: the sill is refused, the window stays
            var w2 = Corner("Sill corner passes", 420f);
            var o2 = Window(w2, -0.52f);
            o2.width = 0.8f; o2.trim = false; o2.sillOverhang = 0.15f; o2.snapToWall = false;
            o2.sill = false;
            BuilderSystem.RefreshAll();
            Assert.IsFalse(BuilderSystem.OpeningIssues.ContainsKey(o2), "the window alone fits");
            int without = Verts(w2);
            o2.sill = true;
            BuilderSystem.RefreshAll();
            Assert.IsTrue(BuilderSystem.OpeningIssues.TryGetValue(o2, out string why), "the sill is refused");
            StringAssert.Contains("sill", why);
            Assert.AreEqual(without, Verts(w2), "and nothing of it is built");
        }

        // ------------------------------------------------------------------ S1.4: a door's leaf under a tall arch

        /// <summary>
        /// A door leaf's outline lies on its frame's inner edge, whatever the arch: under a tall one (rise 1.4 m on a 1 m door)
        /// a leaf made as the arch less the frame's width missed the frame corner by corner, so its top looked jagged.
        /// </summary>
        [Test]
        public void DoorLeaf_FollowsItsFramesInnerEdge_UnderAnyArch()
        {
            foreach (float rise in new[] { 0.5f, 1.0f, 1.4f, 1.8f })
                foreach (int q in new[] { 1, 2, 4, 8 })
                {
                    var spec = new OpeningModelSpec
                    {
                        shape = OpeningShape.Arch, door = true, x0 = -0.5f, x1 = 0.5f, y0 = 0f, y1 = 2.1f, rise = rise, quarterSegments = q,
                        style = OpeningModelStyle.Door, frameWidth = 0.07f, separateLeaves = true,
                    };
                    var mb = new MeshBuilder();
                    OpeningModelMesher.Build(mb, spec); // the frame only: the leaves are parts of their own
                    var frame = Enumerable.Range(0, mb.VertexCount).Select(i => (Vector2)mb.Position(i)).ToList();
                    foreach (var (outline, _, _) in OpeningModelMesher.Leaves(spec, DoorLeaves.HingeLeft))
                        foreach (var p in outline.Where(p => p.y > 0.05f)) // its foot stands on the threshold, not on the frame
                            Assert.Less(frame.Min(f => (f - p).magnitude), 1e-3f, $"rise {rise}, {q} segments: the leaf's corner {p} is on the frame's inner edge");
                }
        }

        /// <summary>The opening report reads the scene and leaves it as it was: no object, visibility or undo step changes.</summary>
        [Test]
        public void AnalyzeOpening_ReportsIt_AndChangesNothing()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(3100f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            var door = h.GetComponentsInChildren<BuilderOpening>().First(o => o.name == "Interior Door");
            door.shape = OpeningShape.Arch;
            BuilderSystem.RefreshAll();
            Undo.IncrementCurrentGroup();
            var earlier = new GameObject("Stability Earlier Work");
            Undo.RegisterCreatedObjectUndo(earlier, "Earlier Work");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            string State() => string.Join(",", Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(t => t.GetInstanceID()).Select(t => $"{t.name}{t.position}{t.gameObject.activeSelf}{(t.TryGetComponent<Renderer>(out var r) ? r.enabled : true)}"));
            string before = State();
            string path = OpeningDiagnostics.Analyze(door, true);
            Assert.AreEqual(before, State(), "the scene is as it was");
            Assert.AreEqual(group, Undo.GetCurrentGroup(), "nothing went on the undo history");
            Undo.PerformUndo();
            Assert.IsTrue(earlier == null, "the last undo step is still the earlier work");
            var report = System.IO.File.ReadAllText(path);
            foreach (var part in new[] { "other walls through it", "## Meshes", "## The wall built again", "- the same", "## What one sees", "## Pictures" })
                StringAssert.Contains(part, report);
            Assert.AreEqual(4, System.IO.Directory.GetFiles(OpeningDiagnostics.Folder, System.IO.Path.GetFileNameWithoutExtension(path) + "-*.png").Length, "four pictures");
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
            // off at the top: straight on, or beside the top step when they climb to a wall
            var offs = HouseOps.StairsOff(st).ToList();
            // the stairwell's railing must leave the way off open too: only the stairs' own parts are left out here
            bool Free(Vector3 p) => !Physics.OverlapCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.70f, 0.3f).Any(c => !c.transform.IsChildOf(stt)) &&
                                    Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, 0.6f); // and a floor to step on
            Assert.IsTrue(offs.Any(Free), $"{label}: no way off at the top ({string.Join(", ", offs)})");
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

        // ------------------------------------------------------------------ S3/S5: a house from an empty scene, used

        /// <summary>
        /// The morning goal: from an empty scene a two-storey house (the Draw tool's House), every room walked to and both
        /// flights walked, after inspector edits (an arched door, a flipped window, a room's wall thickness), undo and redo,
        /// and saving and opening the scene again.
        /// </summary>
        [Test]
        public void TwoStoreyHouse_FromAnEmptyScene_StaysUsable_ThroughEditsUndoAndSaving()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(Vector3.zero, 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            Assert.IsNotNull(h, HouseOps.LastProblem);
            var b = h.GetComponent<Building>();
            void Usable(string step)
            {
                BuilderSystem.RefreshAll();
                Assert.IsEmpty(Unreachable(b), $"{step}: cannot be reached{Ways}");
                var stairs = b.GetComponentsInChildren<BuilderStairs>();
                Assert.AreEqual(1, stairs.Length, step);
                foreach (var st in stairs) AssertWalkable(st, step);
                var issues = b.GetComponentsInChildren<BuilderOpening>().Where(o => BuilderSystem.OpeningIssues.ContainsKey(o)).Select(o => $"{o.name}: {BuilderSystem.OpeningIssues[o]}");
                Assert.IsEmpty(issues, step);
            }
            void Inspector(Object target, string label, System.Action<SerializedObject> change)
            {
                Undo.IncrementCurrentGroup();
                var so = new SerializedObject(target);
                change(so);
                so.ApplyModifiedProperties();
                Undo.SetCurrentGroupName(label);
            }
            Usable("built");

            var door = b.GetComponentsInChildren<BuilderOpening>().First(o => o.name == "Interior Door");
            Inspector(door, "Arch", so => so.FindProperty("shape").enumValueIndex = (int)OpeningShape.Arch);
            Usable("an interior door made an arch");
            Assert.AreEqual(OpeningShape.Arch, door.Shape);

            var window = b.GetComponentsInChildren<BuilderOpening>().First(o => o.kind == OpeningKind.Window);
            var facing = window.transform.forward;
            OpeningOps.Flip(window);
            Usable("a window flipped");
            Assert.Less(Vector3.Dot(facing, window.transform.forward), -0.99f, "the window faces the other way");

            var room = b.GetLevels()[0].GetComponentsInChildren<BuilderRoom>().First(r => r.name == "Living Room");
            float before = room.Thickness;
            Undo.IncrementCurrentGroup();
            BuilderWallEditor.SetRoomThickness(new[] { room }, 0.25f);
            Usable("a room's walls made thicker");
            Assert.AreEqual(0.25f, room.Thickness, 1e-4f);
            Undo.PerformUndo();
            BuilderSystem.RefreshAll();
            Assert.AreEqual(before, room.Thickness, 1e-4f, "undo");
            Undo.PerformRedo();
            Usable("redo");
            Assert.AreEqual(0.25f, room.Thickness, 1e-4f, "redo");

            int openings = b.GetComponentsInChildren<BuilderOpening>().Length, floors = b.GetComponentsInChildren<BuilderFloor>().Length;
            string path = $"{Folder}/Stability House.unity";
            Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), path));
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
            b = Object.FindObjectsByType<BuilderHouse>(FindObjectsSortMode.None).Single().GetComponent<Building>();
            Usable("saved and opened again");
            Assert.AreEqual(openings, b.GetComponentsInChildren<BuilderOpening>().Length);
            Assert.AreEqual(floors, b.GetComponentsInChildren<BuilderFloor>().Length);
            Assert.IsTrue(b.GetComponentsInChildren<BuilderOpening>().Any(o => o.Shape == OpeningShape.Arch), "the arched door is saved");
            Assert.AreEqual(0.25f, b.GetLevels()[0].GetComponentsInChildren<BuilderRoom>().First(r => r.name == "Living Room").Thickness, 1e-4f);
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
        }

        [Test]
        public void RoomMadeWider_ThenUndone_KeepsEveryDoorOnItsWall()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(900f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            BuilderSystem.RefreshAll();
            var b = h.GetComponent<Building>();
            var doors = b.GetComponentsInChildren<BuilderOpening>().Where(o => o.kind == OpeningKind.Door).ToList();
            var hall = b.GetLevels()[0].GetComponentsInChildren<BuilderRoom>().First(r => r.name == "Hall");
            Undo.IncrementCurrentGroup();
            var so = new SerializedObject(hall);
            so.FindProperty("width").floatValue += 0.2f; // over the rooms beside it: a door on a side cut away is kept hidden
            so.ApplyModifiedProperties();
            BuilderSystem.RefreshAll();
            Undo.PerformUndo();
            BuilderSystem.RefreshAll();
            foreach (var d in doors)
            {
                Assert.IsTrue(d.gameObject.activeInHierarchy, $"{d.name} is back after the undo (under {d.transform.parent.name})");
                Assert.IsNotNull(d.transform.parent.GetComponent<BuilderWall>(), $"{d.name} is on a wall");
            }
            Assert.IsEmpty(Unreachable(b), Ways);
        }

        [Test]
        public void StairsColliderNone_LeavesNoColliderOnTheSteps()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(3300f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            var st = h.GetComponentInChildren<BuilderStairs>();
            foreach (var (mode, want) in new[] { (StairCollider.Ramp, "Builder Stairs Ramp"), (StairCollider.None, null), (StairCollider.Mesh, "Builder Stairs "), (StairCollider.None, null) })
            {
                var so = new SerializedObject(st);
                so.FindProperty("colliderMode").enumValueIndex = (int)mode;
                so.ApplyModifiedProperties();
                BuilderSystem.RefreshAll();
                var mc = st.GetComponent<MeshCollider>();
                if (want == null) Assert.IsNull(mc, $"{mode}: no collider on the steps (an invisible one would stop a player)");
                else StringAssert.StartsWith(want, mc.sharedMesh.name, $"{mode}");
            }
        }

        // ------------------------------------------------------------------ S4: no inspector field quietly goes back

        /// <summary>
        /// Every field the inspector lets one change on a house's parts (and on a lone wall), changed as the inspector does
        /// and the parts built again, still holds what was set. Writes Logs/stability_fields.md.
        /// </summary>
        [Test]
        public void InspectorFields_HoldWhatIsSet()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(600f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            BuilderSystem.RefreshAll();
            var b = h.GetComponent<Building>();
            var lone = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0f, 0f)), new PlanPoint(new Vector2(4f, 0f)) }, false, root.transform, 0.2f, "Stability Lone Wall");
            var targets = new List<(string label, Object o, string[] off)>
            {
                ("lone wall", lone, new string[0]),
                // greyed out in the inspector for a room's wall (the room keeps them)
                ("room wall", b.GetComponentsInChildren<BuilderWall>().First(w => w.GetComponentInParent<BuilderRoom>() != null), new[] { "thickness", "alignment", "closed", "autoJoin", "points" }),
                ("room", b.GetComponentsInChildren<BuilderRoom>().First(), new string[0]),
                ("window", b.GetComponentsInChildren<BuilderOpening>().First(o => o.kind == OpeningKind.Window), new string[0]),
                ("door", b.GetComponentsInChildren<BuilderOpening>().First(o => o.name == "Interior Door"), new[] { "sillHeight" }),
                ("floor", b.GetComponentsInChildren<BuilderFloor>().First(), new string[0]),
                // a room's roof: its wall thickness is the room's (the inspector sets the room's instead, below)
                ("roof", b.GetComponentsInChildren<BuilderRoof>().First(), new[] { "gableThickness" }),
                ("stairs", b.GetComponentInChildren<BuilderStairs>(), new string[0]),
                ("railing", b.GetComponentInChildren<BuilderRailing>(), new string[0]),
            };
            var report = new System.Text.StringBuilder("# Stability: inspector fields\n");
            var back = new List<string>();
            var quiet = new List<string>();
            var parked = new HashSet<string>();
            // what the scene looks like: every mesh (its corners, triangles, normals, UVs and place), material and collider of the
            // house and the lone wall
            string Look() => Seen(b.gameObject, root);
            foreach (var (label, target, off) in targets)
            {
                if (target == null) { report.AppendLine($"- {label}: none in the house"); continue; }
                var tc = (Component)target;
                report.AppendLine($"- {label}: {tc.transform.parent?.parent?.name}/{tc.transform.parent?.name}/{tc.name} in the house {tc.transform.IsChildOf(b.transform) || tc.transform.IsChildOf(root.transform)} active {tc.gameObject.activeInHierarchy}");
                var names = new List<string>();
                var it = new SerializedObject(target).GetIterator();
                for (bool enter = true; it.NextVisible(enter); enter = false)
                    if (it.name != "m_Script" && !off.Contains(it.name)) names.Add(it.name);
                int changed = 0;
                foreach (var name in names)
                {
                    var so = new SerializedObject(target);
                    var prop = so.FindProperty(name);
                    var field = target.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    var range = field?.GetCustomAttributes(typeof(UnityEngine.RangeAttribute), true).OfType<UnityEngine.RangeAttribute>().FirstOrDefault();
                    var min = field?.GetCustomAttributes(typeof(MinAttribute), true).OfType<MinAttribute>().FirstOrDefault();
                    string want;
                    switch (prop.propertyType)
                    {
                        case SerializedPropertyType.Boolean: prop.boolValue = !prop.boolValue; want = prop.boolValue.ToString(); break;
                        case SerializedPropertyType.Float:
                        {
                            float v = prop.floatValue, n = range != null ? Mathf.Lerp(range.min, range.max, Mathf.Abs(v - Mathf.Lerp(range.min, range.max, 0.4f)) < 1e-3f ? 0.6f : 0.4f)
                                : Mathf.Max(min != null ? min.min : float.MinValue, v + Mathf.Max(0.05f, Mathf.Abs(v) * 0.1f));
                            n = Mathf.Round(n * 1000f) / 1000f;
                            prop.floatValue = n; want = n.ToString("0.###"); break;
                        }
                        case SerializedPropertyType.Integer:
                        {
                            int v = prop.intValue, n = range != null ? (v == (int)range.min ? (int)range.min + 1 : (int)range.min) : v + 1;
                            prop.intValue = n; want = n.ToString(); break;
                        }
                        case SerializedPropertyType.Enum:
                            if (prop.enumNames.Length < 2) continue;
                            prop.enumValueIndex = (prop.enumValueIndex + 1) % prop.enumNames.Length; want = prop.enumNames[prop.enumValueIndex]; break;
                        default: continue;
                    }
                    string look = Look();
                    Undo.IncrementCurrentGroup();
                    so.ApplyModifiedProperties();
                    BuilderSystem.RefreshAll();
                    string changedLook = Look();
                    if (changedLook == look) quiet.Add($"{label}.{name} ({want})");
                    else
                    {
                        // undo takes it all back, redo brings it all again
                        Undo.PerformUndo();
                        BuilderSystem.RefreshAll();
                        if (Look() is string undone && undone != look)
                        {
                            back.Add($"{label}.{name}: undo does not bring back what was");
                            if (!System.IO.File.Exists("Logs/stability_undo_a.txt"))
                            {
                                System.IO.File.WriteAllText("Logs/stability_undo_a.txt", look.Replace("|", "\n"));
                                System.IO.File.WriteAllText("Logs/stability_undo_b.txt", undone.Replace("|", "\n"));
                            }
                        }
                        Undo.PerformRedo();
                        BuilderSystem.RefreshAll();
                        if (Look() != changedLook) back.Add($"{label}.{name}: redo does not bring back the change");
                    }
                    var now = new SerializedObject(target).FindProperty(name);
                    string got = now.propertyType switch
                    {
                        SerializedPropertyType.Boolean => now.boolValue.ToString(),
                        SerializedPropertyType.Float => now.floatValue.ToString("0.###"),
                        SerializedPropertyType.Integer => now.intValue.ToString(),
                        _ => now.enumValueIndex >= 0 && now.enumValueIndex < now.enumNames.Length ? now.enumNames[now.enumValueIndex] : now.enumValueIndex.ToString(),
                    };
                    changed++;
                    if (got != want) back.Add($"{label}.{name}: set {want}, holds {got}");
                    Undo.PerformUndo();
                    BuilderSystem.RefreshAll();
                    foreach (var (l2, t2, _) in targets)
                        if (t2 is Component c2 && c2 != null && !c2.gameObject.activeInHierarchy && !parked.Contains(l2))
                        {
                            parked.Add(l2);
                            back.Add($"{l2} switched off (now under {c2.transform.parent?.name}) after {label}.{name} was set to {want} and undone");
                        }
                }
                report.AppendLine($"- {label}: {changed} field(s) changed");
            }
            // a room's roof keeps its gable walls as thick as its room's walls (the inspector shows that field greyed out)
            var roomRoof = b.GetComponentsInChildren<BuilderRoof>().First(x => RoomLayout.RoofOwner(x) != null);
            var owner = RoomLayout.RoofOwner(roomRoof);
            BuilderWallEditor.SetRoomThickness(b.GetLevels()[1].GetComponentsInChildren<BuilderRoom>(), 0.3f);
            BuilderSystem.RefreshAll();
            roomRoof = b.GetComponentsInChildren<BuilderRoof>().First(x => RoomLayout.RoofOwner(x) != null);
            if (Mathf.Abs(roomRoof.gableThickness - 0.3f) > 1e-4f) back.Add($"a room roof's wall thickness: rooms 0.3, roof {roomRoof.gableThickness}");
            // saved and opened again: the same to look at
            BuilderSystem.RefreshAll();
            string saved = Look();
            string path = $"{Folder}/Stability Fields.unity";
            Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), path));
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
            BuilderSystem.RefreshAll();
            var reopened = Seen(Object.FindObjectsByType<BuilderHouse>(FindObjectsSortMode.None).Single().gameObject, GameObject.Find("Stability Test Root"));
            if (reopened != saved) back.Add("saved and opened again, the house does not look the same");
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            foreach (var x in back) report.AppendLine("  - went back: " + x);
            report.AppendLine($"- no change to any mesh, material or collider (may be right: hidden until another field is on, or not in this house): {string.Join(", ", quiet)}");
            System.IO.File.WriteAllText("Logs/stability_fields.md", report.ToString());
            Assert.IsEmpty(back, string.Join("\n", back));
        }

        /// <summary>What one sees of some objects, as a string: each mesh's corners, triangles, normals and UVs (to 0.1 mm), its place, materials (the assets themselves) and colliders.</summary>
        static string Seen(params GameObject[] roots)
        {
            var sb = new System.Text.StringBuilder();
            static int R(float f) => Mathf.RoundToInt(f * 10000f);
            // a mesh's triangles as a set (the order they and their corners come in does not show): each one's corners with their
            // normals and UVs, its submesh
            static long Hash(Mesh m)
            {
                unchecked
                {
                    var v = m.vertices; var n = m.normals; var uv = m.uv;
                    long Corner(int i)
                    {
                        long h = 1469598103934665603;
                        void Add(int x) { h = (h ^ x) * 1099511628211; }
                        Add(R(v[i].x)); Add(R(v[i].y)); Add(R(v[i].z));
                        if (n.Length == v.Length) { Add(R(n[i].x)); Add(R(n[i].y)); Add(R(n[i].z)); }
                        if (uv.Length == v.Length) { Add(R(uv[i].x)); Add(R(uv[i].y)); }
                        return h;
                    }
                    long sum = 0;
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var t = m.GetTriangles(s);
                        for (int i = 0; i < t.Length; i += 3)
                        {
                            long a = Corner(t[i]), b = Corner(t[i + 1]), c = Corner(t[i + 2]);
                            // the same triangle whichever corner it starts at, not turned the other way
                            long lo = System.Math.Min(a, System.Math.Min(b, c));
                            long tri = lo == a ? a * 31 + b * 17 + c : lo == b ? b * 31 + c * 17 + a : c * 31 + a * 17 + b;
                            sum += (tri ^ (s * 7919L)) * 2654435761L;
                        }
                    }
                    return sum;
                }
            }
            foreach (var g in roots)
            {
                if (g == null) { sb.Append("none|"); continue; }
                var lines = new List<string>();
                foreach (var t in g.GetComponentsInChildren<Transform>(true))
                {
                    var keep = sb.Length;
                    sb.Append(t.name).Append(t.gameObject.activeSelf ? '+' : '-').Append(R(t.position.x)).Append(',').Append(R(t.position.y)).Append(',').Append(R(t.position.z)).Append(t.rotation.eulerAngles).Append(':');
                    if (t.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null) sb.Append(Hash(f.sharedMesh)).Append(';');
                    if (t.TryGetComponent<MeshRenderer>(out var r)) sb.Append(r.enabled).Append(string.Join(",", r.sharedMaterials.Select(m => m ? AssetDatabase.GetAssetPath(m) + "/" + m.name : "-"))).Append(';');
                    foreach (var c in t.GetComponents<Collider>())
                    {
                        sb.Append(c.GetType().Name).Append(c.enabled).Append(c.isTrigger).Append(c.sharedMaterial ? c.sharedMaterial.name : "-");
                        if (c is BoxCollider bc) sb.Append(bc.center).Append(bc.size);
                        if (c is MeshCollider mc) sb.Append(mc.convex).Append(mc.sharedMesh != null ? Hash(mc.sharedMesh) : 0);
                        sb.Append(';');
                    }
                    lines.Add(sb.ToString(keep, sb.Length - keep));
                    sb.Length = keep;
                }
                // the order of the objects under a parent does not show either
                lines.Sort(System.StringComparer.Ordinal);
                foreach (var l in lines) sb.Append(l).Append('|');
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ S1.2: every room can be reached

        /// <summary>
        /// The rooms a 1.80 m person (radius 0.30 m) cannot walk to from outside the front door: through door and doorway
        /// openings they fit through (door leaves open), and up the stairs, never through a bedroom or a bathroom. Found from
        /// the built scene, not the generator's plan.
        /// </summary>
        static string Ways;

        static List<string> Unreachable(Building b)
        {
            Ways = "";
            Physics.SyncTransforms();
            var rooms = b.GetComponentsInChildren<BuilderRoom>().ToList();
            BuilderRoom RoomAt(Vector3 p) => rooms.FirstOrDefault(r =>
            {
                var l = r.transform.InverseTransformPoint(p);
                return l.y > -0.3f && l.y < 2.5f && Mathf.Abs(l.x) < r.width * 0.5f + 0.05f && Mathf.Abs(l.z) < r.depth * 0.5f + 0.05f;
            });
            // feet on the floor, head at 1.99 m (a 2.00 m door leaves 2.00 m)
            bool Clear(Vector3 foot) => !Physics.OverlapCapsule(foot + Vector3.up * 0.35f, foot + Vector3.up * 1.69f, 0.3f)
                .Any(c => c.GetComponentInParent<BuilderOpeningModel>() == null && c.GetComponentInParent<BuilderRailing>() == null);
            var ways = new List<(BuilderRoom a, BuilderRoom b)>(); // null: outside
            foreach (var o in b.GetComponentsInChildren<BuilderOpening>())
            {
                if (o.kind != OpeningKind.Door || BuilderSystem.OpeningIssues.ContainsKey(o)) continue;
                Vector3 p = o.transform.position, n = o.transform.forward;
                var ra = RoomAt(p + n * 0.55f); var rb = RoomAt(p - n * 0.55f);
                // inside, where one stands beside the door must have a floor (not a stairwell)
                bool Floor(Vector3 q, BuilderRoom r) => r == null || Physics.Raycast(q + Vector3.up * 0.3f, Vector3.down, 0.6f);
                bool c0 = Clear(p), c1 = Clear(p + n * 0.55f) && Floor(p + n * 0.55f, ra), c2 = Clear(p - n * 0.55f) && Floor(p - n * 0.55f, rb);
                Ways += $"\n  {o.name} at {p} n {n} w {o.width}: clear {c0}/{c1}/{c2} rooms {(ra ? ra.name : "out")} | {(rb ? rb.name : "out")}";
                if (!c0) Ways += " hits " + string.Join(", ", Physics.OverlapCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.70f, 0.3f).Select(Path));
                if (!c0 || !c1 || !c2) continue;
                ways.Add((ra, rb));
            }
            foreach (var st in b.GetComponentsInChildren<BuilderStairs>())
            {
                var bottom = st.transform.TransformPoint(Vector3.back * 0.6f);
                var top = HouseOps.StairsOff(st).Where(Clear).Where(p => Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, 0.6f)).Select(RoomAt).FirstOrDefault(r => r != null);
                if (Clear(bottom) && top != null) ways.Add((RoomAt(bottom), top));
            }
            // from outside (null) in, a way at a time; a bedroom or a bathroom is gone into, never through to another room
            // (a bedroom's dressing room is gone into from it)
            static bool Private(BuilderRoom r) => r != null && (r.name.StartsWith("Bedroom") || r.name.StartsWith("Bathroom") || r.name == "Dressing Room");
            static bool Suite(BuilderRoom r) => r != null && r.name == "Dressing Room";
            var reached = new HashSet<BuilderRoom>();
            for (bool more = true; more;)
            {
                more = false;
                foreach (var (x, y) in ways)
                {
                    bool hx = x == null || reached.Contains(x) && (!Private(x) || Suite(y)), hy = y == null || reached.Contains(y) && (!Private(y) || Suite(x));
                    if (hx && y != null && reached.Add(y) || hy && x != null && reached.Add(x)) more = true;
                }
            }
            return rooms.Where(r => !reached.Contains(r)).Select(r => $"{r.transform.parent.name}/{r.name}").ToList();
        }

        static readonly (float w, float d)[] Sizes =
        {
            (6, 6), (7, 6), (8, 6), (8, 7), (9, 7), (9, 8), (10, 8), (10, 9), (11, 8), (11, 9), (12, 9), (12, 10), (14, 10), (14, 12), (16, 10), (16, 12),
        };

        /// <summary>
        /// Every upper storey keeps a bedroom, and its bathroom (three rooms or more) unless the two cannot both be had: a study
        /// made so a room can be walked through is never the bathroom, nor the last bedroom.
        /// </summary>
        static void AssertPrivateRoomsKept(Building b, string label)
        {
            var levels = b.GetLevels();
            for (int i = 1; i < levels.Count; i++)
            {
                var names = levels[i].GetComponentsInChildren<BuilderRoom>().Select(r => r.name)
                    .Where(n => n != "Landing" && n != "Corridor" && n != "Hall" && n != "Dressing Room").ToList();
                if (names.Count >= 1) Assert.IsTrue(names.Any(n => n.StartsWith("Bedroom")), $"{label}, storey {i + 1}: a bedroom is left ({string.Join(", ", names)})");
                // no bathroom only where it and the last bedroom cannot both be had (every other room walked through)
                if (names.Count >= 3 && !names.Contains("Bathroom"))
                    Assert.AreEqual(1, names.Count(n => n.StartsWith("Bedroom")), $"{label}, storey {i + 1}: the bathroom is kept ({string.Join(", ", names)})");
            }
        }

        [Test]
        public void EveryRoom_CanBeReached_OrTheHouseIsRefused()
        {
            LogAssert.ignoreFailingMessages = true; // a refused house logs why
            var report = new System.Text.StringBuilder("# Stability: every room reached\n");
            var refused = new List<string>();
            int built = 0;
            float x = 1000f;
            foreach (var themeName in new[] { "Brick", "Modern", "Rustic" })
                foreach (int floors in new[] { 1, 2 })
                    foreach (var (w, d) in Sizes)
                    {
                        string label = $"{themeName} {w}x{d} {floors} storey(s)";
                        var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/{themeName}.asset");
                        int housesBefore = Object.FindObjectsByType<BuilderHouse>(FindObjectsSortMode.None).Length;
                        var h = HouseOps.Create(new Vector3(x += 30f, 0f, 0f), w, d, floors, 0.2f, theme, HouseSide.MinusZ);
                        if (h == null)
                        {
                            refused.Add($"{label}: {HouseOps.LastProblem}");
                            Assert.AreEqual(housesBefore, Object.FindObjectsByType<BuilderHouse>(FindObjectsSortMode.None).Length, $"{label}: a refused house leaves nothing");
                            continue;
                        }
                        built++;
                        var b = h.GetComponent<Building>();
                        var missing = Unreachable(b);
                        Assert.IsEmpty(missing, $"{label}: cannot be reached{Ways}");
                        AssertPrivateRoomsKept(b, label);
                        var st = b.GetComponentInChildren<BuilderStairs>();
                        if (floors > 1) { Assert.IsNotNull(st, label); AssertWalkable(st, label); }
                        Object.DestroyImmediate(h.gameObject);
                    }
            report.AppendLine($"built {built}, refused {refused.Count}");
            foreach (var r in refused) report.AppendLine("- " + r);
            System.IO.File.WriteAllText("Logs/stability_reach.md", report.ToString());
            foreach (var (w, d) in new[] { (8f, 7f), (11f, 9f), (14f, 10f) })
                Assert.IsFalse(refused.Any(r => r.Contains($" {w}x{d} 2 storey")), $"{w}x{d} must be built: {string.Join("; ", refused)}");
            Assert.LessOrEqual(refused.Count, Sizes.Length / 4 * 3, string.Join("\n", refused));
        }

        [Test]
        public void ThreeStoreyHouses_EveryRoomCanBeReached_OrTheHouseIsRefused()
        {
            LogAssert.ignoreFailingMessages = true; // a refused house logs why
            var report = new System.Text.StringBuilder("# Stability: three storeys\n");
            var refused = new List<string>();
            float x = 3000f;
            foreach (var themeName in new[] { "Brick", "Modern", "Rustic" })
                foreach (var (w, d) in new[] { (8f, 7f), (9f, 8f), (10f, 9f), (11f, 9f), (12f, 10f), (14f, 10f), (16f, 12f) })
                {
                    string label = $"{themeName} {w}x{d}";
                    var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/{themeName}.asset");
                    var h = HouseOps.Create(new Vector3(x += 40f, 0f, 0f), w, d, 3, 0.2f, theme, HouseSide.MinusZ);
                    if (h == null)
                    {
                        StringAssert.Contains("three-storey house cannot fit", HouseOps.LastProblem, label);
                        refused.Add($"{label}: {HouseOps.LastProblem}");
                        continue;
                    }
                    var b = h.GetComponent<Building>();
                    Assert.AreEqual(3, b.GetLevels().Count, label);
                    var stairs = b.GetComponentsInChildren<BuilderStairs>();
                    Assert.AreEqual(2, stairs.Length, $"{label}: stairs up to each storey");
                    Assert.IsEmpty(Unreachable(b), $"{label}: cannot be reached{Ways}");
                    AssertPrivateRoomsKept(b, label);
                    foreach (var st in stairs) AssertWalkable(st, $"{label} {st.transform.parent.parent.name}");
                    report.AppendLine($"- {label}: built, stairs {string.Join(", ", stairs.Select(st => st.transform.parent.parent.name + "/" + st.transform.parent.name))}");
                    Object.DestroyImmediate(h.gameObject);
                }
            foreach (var r in refused) report.AppendLine("- refused " + r);
            System.IO.File.WriteAllText("Logs/stability_reach3.md", report.ToString());
            foreach (var size in new[] { "14x10", "16x12" })
                Assert.IsFalse(refused.Any(r => r.Contains(" " + size + ":")), $"{size} must be built: {string.Join("; ", refused)}");
        }

        [Test]
        public void LAndUHouses_EveryRoomCanBeReached()
        {
            var shapes = new[]
            {
                ("L", new List<Vector2> { new Vector2(-6, -4), new Vector2(6, -4), new Vector2(6, 0), new Vector2(0, 0), new Vector2(0, 4), new Vector2(-6, 4) }),
                ("U", new List<Vector2> { new Vector2(-7, -5), new Vector2(7, -5), new Vector2(7, 5), new Vector2(3, 5), new Vector2(3, 0), new Vector2(-3, 0), new Vector2(-3, 5), new Vector2(-7, 5) }),
            };
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            float x = 2000f;
            foreach (var (name, outline) in shapes)
                foreach (int floors in new[] { 1, 2 })
                {
                    var h = HouseOps.Create(new Vector3(x += 40f, 0f, 0f), outline, floors, 0.2f, theme, HouseSide.MinusZ);
                    Assert.IsNotNull(h, $"{name} {floors}: {HouseOps.LastProblem}");
                    made.Add(h.gameObject);
                    var b = h.GetComponent<Building>();
                    Assert.IsEmpty(Unreachable(b), $"{name} {floors} storey(s){Ways}");
                    AssertPrivateRoomsKept(b, $"{name} {floors}");
                    if (floors > 1) AssertWalkable(b.GetComponentInChildren<BuilderStairs>(), $"{name} {floors}");
                }
        }

        /// <summary>
        /// Fifty failed rebuilds one after another, then a good one: no crash, the house as it was after each failure (the
        /// user's own objects in it too), nothing left behind (objects, colliders, door leaves, roofs, meshes), and the undo
        /// history from before still there.
        /// </summary>
        [Test]
        public void FailedBuilds_InARow_LeaveNothing_AndKeepTheHistory()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(2700f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            var b = h.GetComponent<Building>();
            // the user's own objects: one in a room, one on the house
            var chair = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chair.name = "Stability User Chair";
            chair.transform.SetParent(b.GetLevels()[0].GetComponentsInChildren<BuilderRoom>().First(r => r.name == "Living Room").transform, false);
            var sign = new GameObject("Stability User Sign");
            sign.transform.SetParent(h.transform, false);
            // a mesh of the user's that nothing shows, named like ours: a failed build is not to take it
            var userMesh = new Mesh { name = "Builder Stability User Mesh" };
            Undo.IncrementCurrentGroup();
            var earlier = new GameObject("Stability Earlier Work");
            Undo.RegisterCreatedObjectUndo(earlier, "Earlier Work");
            Undo.IncrementCurrentGroup();

            string Shape() => string.Join(",", b.GetComponentsInChildren<Transform>(true).Select(c => c.name + "@" + c.position + (c.gameObject.activeSelf ? "" : "-")));
            int Objects() => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            // meshes of Basic Builder parts that nothing in the scene shows or collides with
            int Orphans()
            {
                var used = new HashSet<Mesh>(Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(f => f.sharedMesh)
                    .Concat(Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(c => c.sharedMesh)));
                return Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name.StartsWith("Builder ") && !EditorUtility.IsPersistent(m) && !used.Contains(m));
            }
            BuilderSystem.RefreshAll();
            string before = Shape();
            int objects = Objects();
            System.GC.Collect();
            int orphans = Orphans();
            HouseOps.LibraryFolder = "Assets/__BBNoSuchLibrary"; // no doors can be made, so no room can be reached
            LogAssert.ignoreFailingMessages = true;
            try
            {
                for (int i = 0; i < 50; i++)
                {
                    Assert.IsFalse(HouseOps.Build(h), $"try {i}");
                    if (i % 10 == 0 || i == 49)
                    {
                        BuilderSystem.RefreshAll();
                        Assert.AreEqual(before, Shape(), $"try {i}: the house is as it was");
                        Assert.AreEqual(objects, Objects(), $"try {i}: no object is left behind");
                    }
                }
            }
            finally { HouseOps.LibraryFolder = Folder; }
            Assert.IsTrue(chair != null && sign != null, "the user's objects stay");
            Assert.IsTrue(userMesh != null, "the user's mesh stays (only the meshes a try made are freed)");
            Assert.AreEqual(orphans, Orphans(), "no mesh is left behind");
            Object.DestroyImmediate(userMesh);

            // the undo history: the last step is still the earlier work
            Undo.PerformUndo();
            Assert.IsTrue(earlier == null, "undo takes back the earlier work");
            Undo.PerformRedo();
            Assert.IsTrue(earlier != null, "and redo brings it back");

            // a good build after them all
            Assert.IsTrue(HouseOps.Build(h), HouseOps.LastProblem);
            BuilderSystem.RefreshAll();
            Assert.IsEmpty(Unreachable(b), Ways);
            Object.DestroyImmediate(earlier);
        }

        [Test]
        public void FailedBuild_LeavesTheHouseAsItWas()
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
            var h = HouseOps.Create(new Vector3(2500f, 0f, 0f), 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
            made.Add(h.gameObject);
            var b = h.GetComponent<Building>();
            string Shape() => string.Join(",", b.GetComponentsInChildren<Component>(true).Where(c => c is BuilderRoom || c is BuilderOpening || c is BuilderStairs).Select(c => c.name + "@" + c.transform.position));
            string before = Shape();
            // no library: no doors can be made, so no room can be reached
            HouseOps.LibraryFolder = "Assets/__BBNoSuchLibrary";
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("was not built"));
            try { Assert.IsFalse(HouseOps.Build(h)); }
            finally { HouseOps.LibraryFolder = Folder; }
            StringAssert.Contains("no way in", HouseOps.LastProblem);
            Assert.AreEqual(before, Shape(), "the house is as it was");
        }
    }
}
