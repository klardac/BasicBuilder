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
    
        internal static readonly (float w, float d)[] Sizes =
        {
            (6, 6), (7, 6), (8, 6), (8, 7), (9, 7), (9, 8), (10, 8), (10, 9), (11, 8), (11, 9), (12, 9), (12, 10), (14, 10), (14, 12), (16, 10), (16, 12),
        };

        static BuildingTheme Theme(string name) => AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/{name}.asset");

        // every upper storey keeps a bedroom, and its bathroom (three rooms or more) unless the two cannot both be had
        internal static void AssertPrivateRoomsKept(BuildingPlan p, string label)
        {
            for (int i = 1; i < p.levels.Count; i++)
            {
                var names = p.rooms.Where(r => r.level == p.levels[i].id).Select(r => r.name)
                    .Where(n => n != "Landing" && n != "Corridor" && n != "Hall" && n != "Dressing Room").ToList();
                if (names.Count >= 1) Assert.IsTrue(names.Any(n => n.StartsWith("Bedroom")), $"{label}, storey {i + 1}: a bedroom is left ({string.Join(", ", names)})");
                if (names.Count >= 3 && !names.Contains("Bathroom"))
                    Assert.AreEqual(1, names.Count(n => n.StartsWith("Bedroom")), $"{label}, storey {i + 1}: the bathroom is kept ({string.Join(", ", names)})");
            }
        }

        // no door or window of a storey over stairs starting there (but a door in the wall under a hall flight's high end)
        static void AssertClearOfStairs(HouseLayout L, BuildingPlan p, string label)
        {
            foreach (var s in L.storeys)
                foreach (var h in s.openings)
                {
                    var po = p.openings.Find(x => x.id == h.id);
                    Assert.IsNull(PlanOpeningRules.Clash(p, po, p.openings.IndexOf(po)), $"{label}: {h.style} fits its wall");
                    foreach (var fl in L.flights.Where(f => f.level == h.level))
                    {
                        if (h.door && !h.alongU && L.under.Exists(u => u.level == h.level && Mathf.Abs(u.at - h.at) < 1e-3f)) continue;
                        var r = fl.foot;
                        float half = po.width * 0.5f;
                        bool over = h.alongU ? h.pos + half > r.xMin && h.pos - half < r.xMax && h.at > r.yMin - 0.05f && h.at < r.yMax + 0.05f
                                             : h.pos + half > r.yMin && h.pos - half < r.yMax && h.at > r.xMin - 0.05f && h.at < r.xMax + 0.05f;
                        Assert.IsFalse(over, $"{label}: {h.style} on storey {h.level + 1} over the stairs");
                    }
                }
        }

        [Test]
        public void The96HouseMatrix_AllBuilt_EveryRoomReached_PrivateRoomsKept_NoClash()
        {
            var refused = new List<string>();
            var times = new List<double>();
            foreach (var themeName in new[] { "Brick", "Modern", "Rustic" })
                foreach (int floors in new[] { 1, 2 })
                    foreach (var (w, d) in Sizes)
                    {
                        string label = $"{themeName} {w}x{d} {floors} storey(s)";
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        var p = PlanHouse.Generate(HouseOptions.Box(w, d, floors, Theme(themeName)), out var L);
                        times.Add(sw.Elapsed.TotalMilliseconds);
                        if (p == null) { refused.Add($"{label}: {PlanHouse.LastProblem}"); continue; }
                        Assert.IsNull(HouseValidator.Check(L, p), label);
                        AssertPrivateRoomsKept(p, label);
                        AssertClearOfStairs(L, p, label);
                        foreach (var lv in p.levels) Assert.AreEqual(0f, OnTop(p, lv.id), 1e-3f, $"{label}: no double wall");
                        // every room a door
                        for (int li = 0; li < L.storeys.Count; li++)
                            for (int k = 0; k < L.areas.Count; k++)
                                Assert.IsTrue(L.storeys[li].openings.Any(h => h.door && (h.a == k || h.b == k)) || L.flights.Any(f => f.level + 1 == li && f.area == k) || L.areas.Count == 1,
                                    $"{label}: storey {li + 1} {L.storeys[li].rooms[k].name} has a way in");
                        if (floors > 1) Assert.AreEqual(1, p.stairs.Count, label);
                    }
            times.Sort();
            System.IO.File.WriteAllText("Logs/house3_matrix.md", $"# 3.0 house matrix\nbuilt {96 - refused.Count}/96, median {times[times.Count / 2]:F1} ms, P95 {times[(int)(times.Count * 0.95f)]:F1} ms\n" + string.Join("\n", refused));
            Assert.IsEmpty(refused, string.Join("\n", refused));
        }

        [Test]
        public void TheHousesDoors_StaticInteractivePassageOrPrefab_AndShutDoorsAreJudgedApart()
        {
            var prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(prefab);
            foreach (var mode in new[] { HouseDoors.Static, HouseDoors.Interactive, HouseDoors.Passage, HouseDoors.Prefab })
            {
                var o = HouseOptions.Box(11f, 9f, 2);
                o.doors = mode;
                o.doorPrefab = prefab;
                o.blockPassage = mode == HouseDoors.Static;
                var p = PlanHouse.Generate(o, out var L);
                Assert.IsNotNull(p, $"{mode}: {PlanHouse.LastProblem}");
                var doors = p.openings.Where(x => x.kind == OpeningKind.Door && x.fill != OpeningFill.None).ToList();
                if (mode == HouseDoors.Passage) Assert.AreEqual(0, doors.Count, "passages only");
                else Assert.Greater(doors.Count, 3, mode.ToString());
                if (mode == HouseDoors.Static) Assert.IsTrue(doors.All(x => x.model.doorMode == DoorMode.Static && x.model.blockPassage), "Block Passage as asked");
                if (mode == HouseDoors.Interactive) Assert.IsTrue(doors.All(x => x.model.doorMode == DoorMode.Interactive));
                if (mode == HouseDoors.Prefab) Assert.IsTrue(doors.All(x => x.fill == OpeningFill.Prefab && x.prefab == prefab));
                foreach (var h in L.storeys.SelectMany(x => x.openings).Where(x => x.doorway))
                    Assert.AreEqual(OpeningFill.None, p.openings.Find(x => x.id == h.id).fill, "an open doorway stays a doorway");
            }
            // shut Interactive doors stop a capsule, open ones let it through: the house's way round counts them open
            var io = HouseOptions.Box(11f, 9f, 1);
            io.doors = HouseDoors.Interactive;
            var d = PlanHouse.Create(new Vector3(500f, 0f, 0f), io);
            Assert.IsNotNull(d, PlanHouse.LastProblem);
            made.Add(d.gameObject);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            var holder = d.transform.Find(PlanDoors.Holder);
            Assert.IsNotNull(holder);
            var all = holder.GetComponentsInChildren<BuilderDoor>();
            Assert.Greater(all.Length, 3);
            bool Through(BuilderDoor door)
            {
                var part = door.GetComponent<BuildingDoorPart>();
                var po = d.Plan.openings.Find(x => x.id == part.opening);
                var w = BuildingPlanOps.Wall(d.Plan, po.wall);
                var at = BuildingPlanOps.OpeningPoint(w, po);
                int e = BuildingPlanOps.EdgeStart(w, po.edge);
                Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position, n = new Vector2(-(b - a).normalized.y, (b - a).normalized.x);
                Vector3 from = d.transform.TransformPoint(new Vector3(at.x + n.x * 0.8f, 0.4f, at.y + n.y * 0.8f)), to = d.transform.TransformPoint(new Vector3(at.x - n.x * 0.8f, 0.4f, at.y - n.y * 0.8f));
                return !Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, (to - from).magnitude);
            }
            Physics.SyncTransforms();
            foreach (var door in all) Assert.IsFalse(Through(door), $"{door.name} shut: in the way");
            foreach (var door in all) door.SetOpen(true, true);
            Physics.SyncTransforms();
            foreach (var door in all) Assert.IsTrue(Through(door), $"{door.name} open: through");
        }
    
        static BuildingData Built(List<Object> made, Vector3 at, HouseOptions o)
        {
            var d = PlanHouse.Create(at, o);
            Assert.IsNotNull(d, PlanHouse.LastProblem);
            made.Add(d.gameObject);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            return d;
        }

        [Test]
        public void TwoAndThreeStoreyHouses_StairsWalkable_WellsOnlyOverThem_RailedRound()
        {
            var cases = new List<(string, HouseOptions)>
            {
                ("8x7 2", HouseOptions.Box(8f, 7f, 2)), ("11x9 2", HouseOptions.Box(11f, 9f, 2)), ("14x10 2", HouseOptions.Box(14f, 10f, 2)),
                ("14x10 3", HouseOptions.Box(14f, 10f, 3)), ("16x12 3", HouseOptions.Box(16f, 12f, 3)),
                ("L 2", new HouseOptions { outline = Shapes[0].outline, floors = 2 }), ("U 2", new HouseOptions { outline = Shapes[1].outline, floors = 2 }),
            };
            float x = 1000f;
            foreach (var (label, o) in cases)
            {
                var d = Built(made, new Vector3(x += 40f, 0f, 0f), o);
                var p = d.Plan;
                Assert.AreEqual(o.floors - 1, p.stairs.Count, label);
                foreach (var st in p.stairs)
                {
                    PlanStairsTests.Walk(d, st.id, label);
                    Assert.AreEqual(PlanGeometry.StairsTarget(p, st), BuildingPlanOps.LevelAbove(p, st.level), label);
                    Assert.AreEqual(o.levelHeight, PlanGeometry.StairsRise(p, st), 1e-3f, $"{label}: up to the next storey's floor");
                    // the stairwell: only in the floors over the stairs, and a railing round it on that storey
                    var above = BuildingPlanOps.LevelAbove(p, st.level);
                    var cut = Enumerable.Range(0, p.floors.Count).Where(i => p.floors[i].level == above && PlanGeometry.Floor(p, i).wells.Count > 0).ToList();
                    Assert.GreaterOrEqual(cut.Count, 1, $"{label}: a stairwell over the stairs");
                    var (min, max) = HouseLayoutSolver.Footprint(p, HouseOps.Frame.For(HouseOps.Simplify(o.outline), o.front), st);
                    foreach (int i in cut)
                    {
                        var room = BuildingPlanOps.Room(p, p.floors[i].follow);
                        Assert.IsNotNull(room, label);
                    }
                    Assert.Greater(p.railings.Count(r => r.level == above && r.stairs.IsNone), 0, $"{label}: a railing round the stairwell");
                    Assert.AreEqual(1, p.railings.Count(r => r.stairs == st.id), $"{label}: a railing on the stairs");
                }
                Assert.AreEqual(1, p.roofs.Count, label);
                var roof = p.roofs[0];
                Assert.AreEqual(OutlineSource.FollowWall, roof.source);
                Assert.AreEqual(p.walls.First(w => w.closed && w.level == p.levels[p.levels.Count - 1].id).id, roof.follow, $"{label}: the roof on the top storey's outer walls");
            }
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void TheRoofOfAnLOrU_IsTheRoofOfItsOutline()
        {
            float x = 1500f;
            foreach (var (name, outline) in Shapes)
            {
                var d = Built(made, new Vector3(x += 40f, 0f, 0f), new HouseOptions { outline = outline, floors = 1 });
                var p = d.Plan;
                var roof = p.roofs[0];
                var from = PlanGeometry.RoofOutline(p, roof).Select(q => q.position).ToList();
                // the same roof on the outline's own corners (no corner where rooms meet the wall)
                var own = HouseOps.Simplify(from);
                Assert.LessOrEqual(own.Count, from.Count, name);
                var copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
                var r2 = copy.roofs[0];
                r2.source = OutlineSource.Independent;
                r2.corners = own.Select(q => new PlanCorner { id = PartId.New(), edge = PartId.New(), position = q }).ToList();
                var a = new MeshBuilder(); var sa = PlanGeometry.Roof(p, 0, out float ba); PlanGeometry.MeshRoof(a, sa, ba);
                var b = new MeshBuilder(); var sb = PlanGeometry.Roof(copy, 0, out float bb); PlanGeometry.MeshRoof(b, sb, bb);
                var ma = a.ToMesh("a", null, false); var mb = b.ToMesh("b", null, false);
                made.Add(ma); made.Add(mb);
                Assert.AreEqual(mb.bounds.size.y, ma.bounds.size.y, 1e-3f, $"{name}: as high");
                Assert.AreEqual(mb.bounds.size.x, ma.bounds.size.x, 1e-3f, name);
                Assert.AreEqual(mb.bounds.size.z, ma.bounds.size.z, 1e-3f, name);
                Assert.AreEqual(Area(mb), Area(ma), 0.01f * Area(mb), $"{name}: the same roof");
            }
        }

        static float Area(Mesh m)
        {
            var v = m.vertices; var t = m.triangles; float a = 0f;
            for (int i = 0; i < t.Length; i += 3) a += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f;
            return a;
        }

        [Test]
        public void AStoreysHeightChanged_EverythingAboveFollows_AndTheStairsStillClimbToIt()
        {
            var d = Built(made, new Vector3(1700f, 0f, 0f), HouseOptions.Box(11f, 9f, 2));
            var lv = d.Plan.levels[0].id;
            Assert.IsTrue(PlanEdits.Edit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, lv, 3.4f)));
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            var p = d.Plan;
            Assert.AreEqual(3.4f, p.levels[1].elevation, 1e-4f);
            var st = p.stairs.Single();
            Assert.AreEqual(3.4f, PlanGeometry.StairsRise(p, st), 1e-3f);
            PlanStairsTests.Walk(d, st.id, "11x9 at 3.4 m");
            Assert.IsTrue(BuildingPlanOps.Validate(p));
            Undo.PerformUndo();
            Assert.AreEqual(3f, d.Plan.levels[1].elevation, 1e-4f, "one Undo step");
        }
    
        [Test]
        public void TheHouseTool_PreviewsAsLines_ExplainsARefusal_NewLayout_ThenCreateAndDragAWallAtOnce()
        {
            int before = Objects();
            PlanHousePreview.Start(new Vector3(1900f, 0f, 0f), new HouseOptions { outline = HouseOps.Rectangle(2.5f, 9f) });
            Assert.IsTrue(PlanHousePreview.Active);
            Assert.IsNotNull(PlanHousePreview.Problem, "too narrow: why, before anything is made");
            Assert.IsNull(PlanHousePreview.Create(), "nothing made");
            Assert.AreEqual(before, Objects());
            PlanHousePreview.Cancel();
            Assert.IsFalse(PlanHousePreview.Active);

            PlanHousePreview.Start(new Vector3(1900f, 0f, 0f), HouseOptions.Box(14f, 10f, 2));
            Assert.IsNull(PlanHousePreview.Problem, PlanHousePreview.Problem);
            Assert.IsNotNull(PlanHousePreview.Layout);
            Assert.AreEqual(1, PlanHousePreview.Layout.flights.Count, "the stairs shown");
            Assert.AreEqual(before, Objects(), "the preview is lines: nothing in the scene");
            var first = PlanHousePreview.Layout.areas.Select(a => (a.u0, a.u1, a.v0, a.v1)).ToList();
            bool changed = false;
            for (int i = 0; i < 6 && !changed; i++)
            {
                PlanHousePreview.NewLayout();
                Assert.AreNotEqual(0, PlanHousePreview.Options.seed);
                changed = !PlanHousePreview.Layout.areas.Select(a => (a.u0, a.u1, a.v0, a.v1)).SequenceEqual(first);
            }
            Assert.IsTrue(changed, "New Layout: another layout of the outline");
            int seed = PlanHousePreview.Options.seed;
            var expected = Geometry(PlanHouse.Generate(PlanHousePreview.Options.Copy()));
            Undo.IncrementCurrentGroup();
            var d = PlanHousePreview.Create();
            Assert.IsNotNull(d);
            made.Add(d.gameObject);
            PlanHousePreview.Finished(d);
            Assert.IsFalse(PlanHousePreview.Active);
            Assert.AreEqual(expected, Geometry(d.Plan), $"the house previewed (seed {seed})");
            Assert.AreSame(d.gameObject, Selection.activeGameObject);
            Assert.AreEqual(Tool.Move, Tools.current, "the Move tool: its walls can be dragged at once");
            // a partition dragged straight away
            var inner = d.Plan.walls.First(w => !w.closed && w.level == d.Plan.levels[0].id);
            var c = inner.corners[0];
            var dir = (inner.corners[1].position - c.position).normalized;
            var side = new Vector2(-dir.y, dir.x) * 0.3f;
            Assert.IsTrue(PlanEdits.Edit(d, "Move Wall", q =>
                BuildingPlanOps.MoveCorner(q, inner.id, inner.corners[0].id, inner.corners[0].position + side) &&
                BuildingPlanOps.MoveCorner(q, inner.id, inner.corners[1].id, inner.corners[1].position + side)), "dragged");
            PlanMeshes.Build(d);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }
    
        [Test]
        public void AGeneratedHouse_SurvivesARealSceneSavedClosedAndOpened()
        {
            const string path = "Assets/BasicBuilderTests/House3Scene.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var o = HouseOptions.Box(14f, 10f, 2);
                o.doors = HouseDoors.Interactive;
                var d = PlanHouse.Create(Vector3.zero, o);
                Assert.IsNotNull(d, PlanHouse.LastProblem);
                string plan = JsonUtility.ToJson(d.Plan);
                int leaves = d.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().Length;
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan), "geometry and ids as saved");
                PlanMeshes.Build(back);
                Assert.AreEqual(leaves, back.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().Length, "its doors found again");
                Assert.IsTrue(BuildingPlanOps.Validate(back.Plan));
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void AfterGenerating_WallsDragged_ThicknessClosedLoopSillArchDoorsMoved_LevelHeight()
        {
            var d = Built(made, new Vector3(2100f, 0f, 0f), HouseOptions.Box(11f, 9f, 2));
            var p = d.Plan;
            // a partition dragged by its side, as DirectEdit does
            int wi = p.walls.FindIndex(w => !w.closed && w.level == p.levels[0].id);
            var before = JsonUtility.ToJson(p.walls[wi]);
            var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Edge, wall = wi, edge = 0, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1, local = new Vector3(0f, 1f, 0f) });
            drag.Move(new Vector2(0.25f, 0.25f), false);
            drag.Show();
            drag.Commit();
            Assert.AreNotEqual(before, JsonUtility.ToJson(d.Plan.walls[wi]), "the wall moved");
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            // thickness
            Assert.IsTrue(PlanFields.Commit(d, "Thickness", q => q.walls[wi].thickness = 0.3f));
            // closed loop off on the outer wall: the rooms on its last side would lose it, so it is refused, or made sound
            int outer = d.Plan.walls.FindIndex(w => w.closed);
            string plan = JsonUtility.ToJson(d.Plan);
            bool opened = PlanFields.Commit(d, "Closed Loop", q => q.walls[outer].closed = false);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            if (!opened) Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan), "refused: nothing changed");
            else Undo.PerformUndo();
            // a window's sill, an arch
            int win = d.Plan.openings.FindIndex(o => o.kind == OpeningKind.Window);
            Assert.IsTrue(PlanFields.Commit(d, "Sill", q => PlanInspector.Set(q, win, (ref PlanOpening x) => x.sill = true)));
            Assert.IsTrue(PlanFields.Commit(d, "Shape", q => PlanInspector.Set(q, win, (ref PlanOpening x) => { x.shape = OpeningShape.Arch; x.archRise = 0.3f; })));
            Assert.IsTrue(d.Plan.openings[win].sill && d.Plan.openings[win].shape == OpeningShape.Arch);
            // a door moved along its wall (where it fits)
            int moved = 0;
            for (int i = 0; i < d.Plan.openings.Count; i++)
            {
                if (d.Plan.openings[i].kind != OpeningKind.Door) continue;
                float was = d.Plan.openings[i].along;
                int k = i;
                if (PlanFields.Commit(d, "Position", q => PlanInspector.Set(q, k, (ref PlanOpening x) => x.along += 0.1f))) { moved++; Assert.AreEqual(was + 0.1f, d.Plan.openings[i].along, 1e-4f); }
            }
            Assert.Greater(moved, 0, "doors can be moved");
            // the storey's height
            var lv = d.Plan.levels[0].id;
            Assert.IsTrue(PlanEdits.Edit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, lv, 3.3f)));
            PlanMeshes.Build(d);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }
    
        [Test]
        public void AStackedStairwell_IsGuarded_ButWhereTheNextFlightClimbsAcrossIt()
        {
            int crossed = 0;
            foreach (var (w, dd) in new[] { (14f, 10f), (16f, 12f), (14f, 11f) })
            {
                var o = HouseOptions.Box(w, dd, 3);
                var p = PlanHouse.Generate(o, out var L);
                Assert.IsNotNull(p, PlanHouse.LastProblem);
                var f = L.frame;
                foreach (var fl in L.flights)
                {
                    var upper = L.flights.Where(x => x.level == fl.level + 1).ToList();
                    if (upper.Count == 0) continue;
                    var above = L.storeys[fl.level + 1].level;
                    var well = HouseLayoutSolver.Well(L, p, above);
                    if (well.width <= 0f) continue;
                    var segs = p.railings.Where(r => r.level == above && r.stairs.IsNone)
                        .SelectMany(r => Enumerable.Range(0, r.points.Count - 1).Select(k => (a: f.Front(r.points[k]), b: f.Front(r.points[k + 1])))).ToList();
                    bool Covered(Vector2 q) => segs.Any(s => DistanceTo(q, s.a, s.b) < 0.01f);
                    // nothing in the way of the next flight up
                    foreach (var up in upper)
                    {
                        var foot = HouseOps.Grow(up.foot, -0.02f);
                        foreach (var s in segs)
                            for (float t = 0f; t <= 1f; t += 0.02f) Assert.IsFalse(foot.Contains(Vector2.Lerp(s.a, s.b, t)), $"{w}x{dd}: a railing across the stairs up");
                    }
                    // a side the next flight climbs across: guarded beyond it, if guarded at all
                    Vector2 min = well.min - Vector2.one * 0.05f, max = well.max + Vector2.one * 0.05f;
                    var c = new[] { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) };
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 a = c[i], b = c[(i + 1) % 4];
                        var crossing = upper.Where(u => { var r = HouseOps.Grow(u.foot, 0.05f); return Mathf.Abs(a.y - b.y) < 1e-4f ? a.y > r.yMin && a.y < r.yMax : a.x > r.xMin && a.x < r.xMax; }).ToList();
                        if (crossing.Count == 0) continue;
                        crossed++;
                        var free = new List<Vector2>();
                        float len = (b - a).magnitude;
                        for (float s = 1.05f; s < len - 1.05f; s += 0.1f)
                        {
                            var q = Vector2.MoveTowards(a, b, s);
                            if (crossing.All(u => !HouseOps.Grow(u.foot, 0.15f).Contains(q))) free.Add(q);
                        }
                        if (free.Count == 0 || !free.Any(Covered)) continue;
                        Assert.IsTrue(free.All(Covered), $"{w}x{dd}: the well side beyond the stairs up is guarded all along");
                    }
                }
            }
            // (in these houses the flight up is as wide as the well less 10 cm: it covers the side it crosses, nothing is left)
            Assert.Greater(crossed, 0, "stacked: a flight up across a well side");
        }

        static string Describe(Collider c) => c == null ? "none" : c is BoxCollider bx ? $"{c.transform.parent?.name}/{c.name} box {bx.center} {bx.size} rot {c.transform.localEulerAngles}" : $"{c.transform.parent?.name}/{c.name} {c.GetType().Name}";

        static float DistanceTo(Vector2 q, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-8f ? 0f : Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
            return (a + ab * t - q).magnitude;
        }
    
        [Test]
        public void MergedColliders_AreTheSameShape_WithFewerBoxes_DoorsAndSettingsAsTheyWere()
        {
            var two = new[] { (1f, 2f), (2f, 3f) };
            Assert.AreEqual(1, PlanColliders.Merge(two.Select(x => new Bounds(new Vector3((x.Item1 + x.Item2) * 0.5f, 0.5f, 0f), new Vector3(1f, 1f, 0.2f))).ToList()).Count, "side by side, one section: one box");
            Assert.AreEqual(2, PlanColliders.Merge(new List<Bounds> { new Bounds(Vector3.zero, Vector3.one), new Bounds(new Vector3(1f, 0f, 0f), new Vector3(1f, 0.5f, 1f)) }).Count, "another section: two");
            Assert.AreEqual(2, PlanColliders.Merge(new List<Bounds> { new Bounds(Vector3.zero, Vector3.one), new Bounds(new Vector3(1.5f, 0f, 0f), Vector3.one) }).Count, "apart: two");

            var o = HouseOptions.Box(14f, 10f, 2);
            o.doors = HouseDoors.Interactive;
            var a = Built(made, new Vector3(2200f, 0f, 0f), o);
            var b = Built(made, new Vector3(2300f, 0f, 0f), o);
            foreach (var x in new[] { a, b }) { x.Plan.mergeColliders = false; x.Changed(); PlanMeshes.Build(x); } // M9.9: new buildings merge; these start as before
            b.transform.Find(PlanColliders.HolderName).gameObject.layer = 2;
            var settings = b.transform.Find(PlanColliders.HolderName).GetComponent<BuildingColliders>();
            settings.material = new PhysicsMaterial("Merge Test");
            Assert.IsTrue(PlanFields.Commit(b, "Merge Boxes", q => q.mergeColliders = true));
            PlanMeshes.Build(b);
            Physics.SyncTransforms();
            int na = a.GetComponentsInChildren<BoxCollider>(true).Length, nb = b.GetComponentsInChildren<BoxCollider>(true).Length;
            Assert.Less(nb, na, "fewer boxes");
            foreach (var c in b.GetComponentsInChildren<Collider>(true).Where(c => c.GetComponentInParent<BuilderDoor>() == null))
            {
                Assert.AreEqual(2, c.gameObject.layer, "its layer kept");
                Assert.AreSame(settings.material, c.sharedMaterial, "its physics material kept");
            }
            // the same shape: every point of a 10 cm grid at five heights is inside a collider of both or of neither, and rays
            // from above stop at the same place
            int rays = 0;
            for (float x = -8f; x <= 8f; x += 0.1f)
                for (float z = -6f; z <= 6f; z += 0.1f)
                    foreach (float y in new[] { 0.1f, 0.5f, 1.2f, 2.2f, 3.1f, 4.1f })
                    {
                        var local = new Vector3(x, y, z);
                        bool ia = Physics.CheckSphere(a.transform.TransformPoint(local), 1e-3f, ~0, QueryTriggerInteraction.Ignore);
                        bool ib = Physics.CheckSphere(b.transform.TransformPoint(local), 1e-3f, ~0, QueryTriggerInteraction.Ignore);
                        Assert.AreEqual(ia, ib, $"inside at {local}");
                        rays++;
                    }
            for (float x = -8f; x <= 8f; x += 0.5f)
                for (float z = -6f; z <= 6f; z += 0.5f)
                {
                    var local = new Vector3(x, 14f, z);
                    bool ha = Physics.Raycast(a.transform.TransformPoint(local), Vector3.down, out var hitA, 20f, ~0, QueryTriggerInteraction.Ignore);
                    bool hb = Physics.Raycast(b.transform.TransformPoint(local), Vector3.down, out var hitB, 20f, ~0, QueryTriggerInteraction.Ignore);
                    Assert.AreEqual(ha, hb, $"down from {local}");
                    if (ha) Assert.AreEqual(hitA.distance, hitB.distance, 2e-3f, $"down from {local}: {Describe(hitA.collider)} / {Describe(hitB.collider)}");
                }
            Assert.Greater(rays, 100000);
            // its doors still open the way, and shut it
            var door = b.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().First();
            door.SetOpen(true, true);
            Physics.SyncTransforms();
            Assert.IsTrue(door.GetComponent<Collider>().enabled);
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
            Object.DestroyImmediate(settings.material);
        }
    }
}
