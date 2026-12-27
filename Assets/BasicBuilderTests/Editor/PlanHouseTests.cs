using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M5: 3.0's House Generator. A house straight into a plan (no 2.x object, not even for a moment), the same for the same
    /// options and seed, one Undo step, nothing left by a house that cannot be built, rooms side by side on one wall, every
    /// room reached.
    /// </summary>
    public class PlanHouseTests
    {
        readonly List<Object> made = new List<Object>();
        internal const string Folder = "Assets/__BBHouse3Test";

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

        internal static readonly (string name, List<Vector2> outline)[] Shapes =
        {
            ("L", new List<Vector2> { new Vector2(-6, -4), new Vector2(6, -4), new Vector2(6, 0), new Vector2(0, 0), new Vector2(0, 4), new Vector2(-6, 4) }),
            ("U", new List<Vector2> { new Vector2(-7, -5), new Vector2(7, -5), new Vector2(7, 5), new Vector2(3, 5), new Vector2(3, 0), new Vector2(-3, 0), new Vector2(-3, 5), new Vector2(-7, 5) }),
        };

        [SetUp]
        public void SetUp() { Selection.objects = new Object[0]; DirectEdit.ClearSelection(); }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o is Component c ? c.gameObject : o);
            made.Clear();
        }

        static int Objects() => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        // what a plan looks like, ids left out: walls' corners, openings' places and sizes, stairs, rooms' names
        internal static string Geometry(BuildingPlan p)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var w in p.walls) { sb.Append('W').Append(w.closed ? 'c' : 'o'); foreach (var c in w.corners) sb.Append(c.position.ToString("F3")); sb.Append('\n'); }
            foreach (var o in p.openings) sb.Append($"O{o.kind}{o.along:F3},{o.width:F3},{o.height:F3},{o.bottom:F3},{o.fill}\n");
            foreach (var s in p.stairs) sb.Append($"S{s.position:F3},{s.rotation:F1},{s.modules.Count}\n");
            foreach (var r in p.rooms) sb.Append($"R{r.name},{r.sides.Count}\n");
            return sb.ToString();
        }

        // how much the wall edges of a level on one line lie on top of one another (two walls where one is): 0
        internal static float OnTop(BuildingPlan p, PartId level)
        {
            var edges = new List<(Vector2 a, Vector2 b)>();
            foreach (var w in p.walls.Where(w => w.level == level))
                for (int e = 0; e < w.EdgeCount; e++) edges.Add((w.corners[e].position, w.corners[(e + 1) % w.corners.Count].position));
            float over = 0f;
            for (int i = 0; i < edges.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    var (a, b) = edges[i];
                    var (c, d) = edges[j];
                    bool x = Mathf.Abs(a.y - b.y) < 1e-3f, x2 = Mathf.Abs(c.y - d.y) < 1e-3f;
                    if (x != x2) continue;
                    if (x ? Mathf.Abs(a.y - c.y) > 0.05f : Mathf.Abs(a.x - c.x) > 0.05f) continue;
                    float lo = x ? Mathf.Max(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)) : Mathf.Max(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y));
                    float hi = x ? Mathf.Min(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x)) : Mathf.Min(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y));
                    over += Mathf.Max(0f, hi - lo);
                }
            return over;
        }

        [Test]
        public void AHouse_GoesStraightIntoAPlan_WithNoObject_SharedWalls_AndEveryRoomReached()
        {
            int before = Objects();
            int legacy = Object.FindObjectsByType<BuilderWall>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            var p = PlanHouse.Generate(HouseOptions.Box(8f, 7f, 2), out var L);
            Assert.IsNotNull(p, PlanHouse.LastProblem);
            Assert.AreEqual(before, Objects(), "no object made, not even for a moment");
            Assert.AreEqual(legacy, Object.FindObjectsByType<BuilderWall>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length);
            Assert.IsTrue(BuildingPlanOps.Validate(p));
            Assert.AreEqual(2, p.levels.Count);
            foreach (var lv in p.levels)
            {
                Assert.AreEqual(0f, OnTop(p, lv.id), 1e-3f, "one wall where two rooms meet");
                Assert.AreEqual(1, p.walls.Count(w => w.level == lv.id && w.closed), "one closed outer wall a storey");
                Assert.AreEqual(L.areas.Count, p.rooms.Count(r => r.level == lv.id));
            }
            Assert.AreEqual(p.rooms.Count, p.floors.Count, "a floor following each room");
            Assert.IsTrue(p.floors.All(f => f.source == OutlineSource.FollowRoom));
            Assert.AreEqual(1, p.stairs.Count);
            Assert.AreEqual(1, p.roofs.Count);
            Assert.IsTrue(p.rooms.Any(r => r.name == "Living Room") && p.rooms.Any(r => r.name.StartsWith("Bedroom")));
            Assert.Greater(p.openings.Count(o => o.kind == OpeningKind.Door), L.areas.Count - 1, "every room a way in");
            Assert.IsNull(HouseValidator.Check(L, p), "every room reached");
        }

        [Test]
        public void TheSameOptionsAndSeed_GiveTheSameHouse_AnotherSeedAnotherOne()
        {
            var o = HouseOptions.Box(14f, 10f, 2);
            string a = Geometry(PlanHouse.Generate(o)), b = Geometry(PlanHouse.Generate(o.Copy()));
            Assert.AreEqual(a, b);
            var other = new HashSet<string>();
            for (int seed = 1; seed <= 6; seed++)
            {
                var s = o.Copy();
                s.seed = seed;
                var p = PlanHouse.Generate(s);
                Assert.IsNotNull(p, $"seed {seed}: {PlanHouse.LastProblem}");
                Assert.AreEqual(Geometry(p), Geometry(PlanHouse.Generate(s.Copy())), $"seed {seed} twice");
                other.Add(Geometry(p));
            }
            Assert.Greater(other.Count(g => g != a), 0, "another seed, another layout");
        }

        [Test]
        public void AHouseThatCannotBeBuilt_LeavesTheSceneAsItWas()
        {
            int before = Objects();
            Assert.IsNull(PlanHouse.Create(Vector3.zero, new HouseOptions { outline = HouseOps.Rectangle(2f, 2f) }));
            StringAssert.Contains("3 m across", PlanHouse.LastProblem);
            Assert.IsNull(PlanHouse.Create(Vector3.zero, new HouseOptions { outline = new List<Vector2> { new Vector2(0, 0), new Vector2(5, 0), new Vector2(5, 5), new Vector2(1, 6) } }));
            StringAssert.Contains("square", PlanHouse.LastProblem);
            Assert.AreEqual(before, Objects());
        }

        [Test]
        public void CreatingAHouse_IsOneUndoStep()
        {
            Undo.IncrementCurrentGroup();
            int before = Objects();
            var d = PlanHouse.Create(new Vector3(200f, 0f, 0f), HouseOptions.Box(11f, 9f, 2));
            Assert.IsNotNull(d, PlanHouse.LastProblem);
            made.Add(d.gameObject);
            Assert.Greater(Objects(), before);
            Assert.IsNotNull(d.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreSame(d.gameObject, Selection.activeGameObject);
            Undo.PerformUndo();
            Assert.IsTrue(d == null, "gone in one step");
            Assert.AreEqual(before, Objects());
        }
    
        [Test]
        public void Rectangles_LsAndUs_OneToThreeStoreys_EveryFront_ThicknessAndHeight()
        {
            var cases = new List<(string label, HouseOptions o)>();
            foreach (var (name, outline) in Shapes)
                foreach (int floors in new[] { 1, 2 })
                    cases.Add(($"{name} {floors}", new HouseOptions { outline = outline, floors = floors }));
            foreach (var front in new[] { HouseSide.MinusZ, HouseSide.PlusZ, HouseSide.MinusX, HouseSide.PlusX })
                cases.Add(($"11x9 2 {front}", HouseOptions.Box(11f, 9f, 2, null, front)));
            var thick = HouseOptions.Box(10f, 9f, 2); thick.thickness = 0.3f; thick.levelHeight = 3.2f;
            cases.Add(("10x9 0.3 3.2", thick));
            var low = HouseOptions.Box(9f, 8f, 2); low.levelHeight = 2.8f;
            cases.Add(("9x8 h2.8", low));
            cases.Add(("14x10 3", HouseOptions.Box(14f, 10f, 3)));
            cases.Add(("16x12 3", HouseOptions.Box(16f, 12f, 3)));
            foreach (var (label, o) in cases)
            {
                var p = PlanHouse.Generate(o, out var L);
                Assert.IsNotNull(p, $"{label}: {PlanHouse.LastProblem}");
                Assert.AreEqual(o.floors, p.levels.Count, label);
                for (int i = 0; i < p.levels.Count; i++)
                {
                    var lv = p.levels[i];
                    Assert.AreEqual(i * o.levelHeight, lv.elevation, 1e-4f, label);
                    Assert.AreEqual(o.levelHeight, lv.height, 1e-4f, label);
                    Assert.AreEqual(0f, OnTop(p, lv.id), 1e-3f, $"{label} storey {i + 1}: no wall on top of another");
                }
                Assert.IsTrue(p.walls.All(w => Mathf.Abs(w.thickness - o.thickness) < 1e-4f), label);
                Assert.AreEqual(o.floors - 1, p.stairs.Count, label);
                // the outer walls' outside faces on the outline
                var outer = p.walls.First(w => w.closed && w.level == p.levels[0].id);
                var c = HouseOps.CentreLine(o.outline, o.thickness);
                Assert.GreaterOrEqual(outer.corners.Count, c.Count, $"{label}: its corners (and where rooms meet it, M2.5b)");
                foreach (var q in c) Assert.IsTrue(outer.corners.Any(k => (k.position - q).magnitude < 1e-3f), $"{label}: corner {q}");
                // the front door on the front
                var door = L.storeys[0].entrance;
                Assert.IsNotNull(door, label);
                var at = L.Plan(door.Point.x, door.Point.y);
                Vector2 min = o.outline[0], max = o.outline[0];
                foreach (var q in o.outline) { min = Vector2.Min(min, q); max = Vector2.Max(max, q); }
                float t = o.thickness * 0.5f + 1e-3f;
                Assert.IsTrue(o.front == HouseSide.MinusZ ? at.y < min.y + t : o.front == HouseSide.PlusZ ? at.y > max.y - t : o.front == HouseSide.MinusX ? at.x < min.x + t : at.x > max.x - t,
                    $"{label}: the front door on {o.front} ({at})");
            }
        }

        [Test]
        public void AGeneratedHouse_IsTheUsers_ItsChangesStay()
        {
            var d = PlanHouse.Create(new Vector3(300f, 0f, 0f), HouseOptions.Box(11f, 9f, 2));
            Assert.IsNotNull(d, PlanHouse.LastProblem);
            made.Add(d.gameObject);
            var p = d.Plan;
            var inner = p.walls.First(w => !w.closed);
            int wi = p.walls.IndexOf(inner);
            Assert.IsTrue(PlanFields.Commit(d, "Thickness", q => q.walls[wi].thickness = 0.35f));
            PlanMeshes.Build(d);
            PlanMeshes.Build(d);
            Assert.AreEqual(0.35f, d.Plan.walls[wi].thickness, 1e-5f, "kept after building again");
            // a wall corner dragged: the rooms on it follow, nothing puts it back
            var outer = d.Plan.walls.First(w => w.closed);
            var corner = outer.corners[1];
            Assert.IsTrue(PlanEdits.Edit(d, "Move", q => BuildingPlanOps.MoveCorner(q, outer.id, corner.id, corner.position + new Vector2(0.5f, 0f))));
            PlanMeshes.Build(d);
            Assert.AreEqual(corner.position.x + 0.5f, BuildingPlanOps.Wall(d.Plan, outer.id).corners[1].position.x, 1e-4f);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            Assert.IsFalse(d.TryGetComponent<BuilderHouse>(out _), "no 2.x house on it: nothing to build it again");
        }
    }
}
