using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M4: stairs on 3.0 buildings. Drawn by their foot and the way up, tied to the level they arrive at by its id (their
    /// rise follows its height), stairwells made from the plan in every floor they come up through, railings that follow them.
    /// </summary>
    public class PlanStairsTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        BackendKind pref;

        [SetUp]
        public void SetUp()
        {
            pref = BuilderContext.NewBuildingSystem;
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            BuilderContext.NewBuildingSystem = pref;
            BuilderContext.Refresh();
        }

        // a w x d house of `storeys` levels (3 m apart, 0.2 m slabs): a closed wall and a floor following it on each
        internal static BuildingData House(List<GameObject> made, float x, float w, float d, int storeys)
        {
            var go = new GameObject("Stairs test house");
            go.transform.position = new Vector3(x, 0f, 0f);
            made.Add(go);
            var b = go.AddComponent<BuildingData>();
            PlanEdits.Edit(b, "House", p =>
            {
                while (p.levels.Count < storeys) BuildingPlanOps.AddLevel(p, p.levels.Count, p.levels.Count * 3f, 3f, 0.2f);
                foreach (var l in p.levels.ToList())
                {
                    var wall = BuildingPlanOps.AddWall(p, l.id, new[] { new Vector2(0f, 0f), new Vector2(w, 0f), new Vector2(w, d), new Vector2(0f, d) }, true, 0.2f);
                    BuildingPlanOps.AddFloorUnder(p, wall);
                }
                return true;
            });
            for (int i = 0; i < b.Plan.levels.Count; i++) { var l = b.Plan.levels[i]; l.height = 3f; b.Plan.levels[i] = l; }
            PlanMeshes.Build(b);
            Undo.IncrementCurrentGroup();
            return b;
        }

        DrawTarget On(BuildingData d)
        {
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            Assume.That(t.IsPlan && t.data == d);
            return t;
        }

        [Test]
        public void DrawnStairs_GoUpToTheNextLevel_ByItsId_OneUndoStep()
        {
            var d = House(made, 0f, 6f, 6f, 2);
            var t = On(d);
            var foot = d.transform.TransformPoint(new Vector3(1f, 0f, 1f));
            var id = PlanDraw.Stairs(t, foot, foot + Vector3.right * 2f, StairPreset.Straight);
            Assert.IsFalse(id.IsNone, PlanDraw.Refusal);
            var p = d.Plan;
            var st = BuildingPlanOps.Stairs(p, id);
            Assert.AreEqual(p.levels[1].id, st.toLevel, "tied to the level above by its id");
            Assert.AreEqual(90f, st.rotation, 1e-3f, "going up towards the second click");
            Assert.AreEqual(new Vector2(1f, 1f), st.position);
            Assert.AreEqual(3f, PlanGeometry.StairsRise(p, st), 1e-4f);
            Assert.AreEqual(1, p.railings.Count(r => r.stairs == id), "a railing on them");
            Assert.AreEqual(id, BuilderContext.ActivePlanPart.id, "selected");
            Undo.PerformUndo();
            Assert.AreEqual(0, d.Plan.stairs.Count, "one undo");
            Assert.AreEqual(0, d.Plan.railings.Count);
        }

        [Test]
        public void TheirRise_FollowsTheLevelsHeight_AndTheLevelTheyGoTo()
        {
            var d = House(made, 40f, 8f, 7f, 3);
            var p0 = d.Plan;
            var id = DirectEdit.AddStairs(d, p0.levels[0].id, new Vector2(1f, 1f));
            Assert.AreEqual(3f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // the ground floor 3.4 m high: the levels above move up, the stairs rise with it
            Assert.IsTrue(PlanFields.Commit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, q.levels[0].id, 3.4f)));
            Assert.AreEqual(3.4f, d.Plan.levels[1].elevation, 1e-4f);
            Assert.AreEqual(6.4f, d.Plan.levels[2].elevation, 1e-4f, "every level above moves");
            Assert.AreEqual(3.4f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // up two storeys
            Assert.IsTrue(PlanFields.Commit(d, "To", q => BuildingPlanOps.Stairs(q, id).toLevel = q.levels[2].id));
            Assert.AreEqual(6.4f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // the level they went to is gone: up to the next one
            Assert.IsTrue(PlanFields.Commit(d, "To", q => BuildingPlanOps.Stairs(q, id).toLevel = PartId.New()));
            Assert.AreEqual(3.4f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f);
            // the mesh is as high
            Assert.IsTrue(PlanMeshes.TryPicking(d, out var pk));
            float top = float.MinValue;
            foreach (var v in d.GetComponent<MeshFilter>().sharedMesh.vertices) top = Mathf.Max(top, v.y);
            Assert.GreaterOrEqual(top, 3.4f - 1e-3f);
        }

        // stairs on a level of d at a plan point, going up along +x (rotation 90) or -x (270), one Undo step
        static PartId Stairs(BuildingData d, int level, Vector2 at, float rotation, StairPreset kind = StairPreset.Straight)
        {
            var id = DirectEdit.AddStairs(d, d.Plan.levels[level].id, at);
            Assert.IsFalse(id.IsNone);
            Assert.IsTrue(PlanFields.Commit(d, "Stairs", q => { var st = BuildingPlanOps.Stairs(q, id); st.rotation = rotation; st.modules = StairOps.Modules(kind); }));
            return id;
        }

        static int Wells(BuildingData d, int level)
        {
            int n = 0;
            for (int i = 0; i < d.Plan.floors.Count; i++)
                if (d.Plan.floors[i].level == d.Plan.levels[level].id) n += PlanGeometry.Floor(d.Plan, i).wells.Count;
            return n;
        }

        // up every flight of the stairs: under each tread nothing within 2 m over it, and a 1.80 x 0.30 m person fits on
        // it (clear of walls and floors) until the last half metre, where they step onto the floor above
        internal static void Walk(BuildingData d, PartId id, string house)
        {
            var p = d.Plan;
            var st = BuildingPlanOps.Stairs(p, id);
            var spec = PlanGeometry.Stairs(p, st);
            var lay = StairMesher.Plan(spec);
            var origin = PlanGeometry.StairsOrigin(p, st);
            var turn = PlanGeometry.StairsTurn(st);
            Vector3 W(Vector3 local) => d.transform.TransformPoint(origin + turn * local);
            int checkedAt = 0;
            foreach (var pl in lay.modules)
            {
                float across = (pl.acrossMin + pl.acrossMax) * 0.5f;
                for (float a = 0.15f; a < pl.length - 0.05f; a += 0.25f)
                {
                    float y = pl.y0 + (pl.y1 - pl.y0) * a / Mathf.Max(1e-3f, pl.length);
                    if (y > spec.rise - 0.5f) break;
                    var above = W(pl.Point(a, across, y + 0.6f));
                    Assert.IsTrue(Physics.Raycast(above, Vector3.down, out var ground, 1.5f), $"{house}: no stairs under {above}");
                    Assert.IsFalse(Physics.Raycast(ground.point + Vector3.up * 0.05f, Vector3.up, out var head, 2.0f),
                        $"{house}: {Units.Length(head.distance + 0.05f)} headroom at {ground.point} (under {head.collider?.name})");
                    const float r = 0.3f;
                    Vector3 c0 = ground.point + Vector3.up * (r + 0.12f), c1 = ground.point + Vector3.up * (1.8f - r);
                    var hits = Physics.OverlapCapsule(c0, c1, r * 0.95f).Where(c => c.name != "Roofs and Stairs").ToArray();
                    Assert.AreEqual(0, hits.Length, $"{house}: a person on the stairs at {ground.point} hits {string.Join(", ", hits.Select(h => h.name))}");
                    checkedAt++;
                }
            }
            Assert.Greater(checkedAt, 8, house);
        }

        [Test]
        public void EveryHouse_CanBeWalkedUp_TwoAndThreeStoreys()
        {
            float x = 100f;
            foreach (var (w, dd) in new[] { (6f, 6f), (8f, 7f), (11f, 9f), (14f, 10f) })
                foreach (int storeys in new[] { 2, 3 })
                {
                    string name = $"{w}x{dd}, {storeys} storeys";
                    var d = House(made, x, w, dd, storeys);
                    x += 30f;
                    d.Plan.colliders = PartCollider.Simple;
                    // up from each level: along the front, then back along the middle
                    var ids = new List<PartId> { Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f) };
                    if (storeys == 3) ids.Add(Stairs(d, 1, new Vector2(w - 0.8f, 3.1f), 270f));
                    PlanMeshes.Build(d);
                    Physics.SyncTransforms();
                    for (int level = 1; level < storeys; level++) Assert.AreEqual(1, Wells(d, level), $"{name}: one stairwell on level {level + 1}");
                    Assert.AreEqual(0, Wells(d, 0), name);
                    foreach (var id in ids) Walk(d, id, name);
                }
        }

        [Test]
        public void AStairwell_MovesAndGoesWithItsStairs_HandMadeHolesStay()
        {
            var d = House(made, 400f, 8f, 7f, 2);
            var floor = d.Plan.floors.FindIndex(f => f.level == d.Plan.levels[1].id);
            Assert.IsFalse(DirectEdit.AddHole(d, d.Plan.floors[floor].id, new Vector2(6f, 5.5f)).IsNone, "a hole by hand");
            int own = d.Plan.floors[floor].holes.Count;
            var id = Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f);
            var before = PlanGeometry.Floor(d.Plan, floor).wells[0][0].p;
            Assert.IsTrue(PlanFields.Commit(d, "Position", q => BuildingPlanOps.Stairs(q, id).position = new Vector2(0.8f, 2.4f)));
            var wells = PlanGeometry.Floor(d.Plan, floor).wells;
            Assert.AreEqual(1, wells.Count, "the old one closed, a new one opened");
            Assert.AreEqual(before.y + 1.5f, wells[0][0].p.y, 1e-3f, "where the stairs are now");
            Assert.IsTrue(DirectEdit.RemovePart(d, id));
            Assert.AreEqual(0, PlanGeometry.Floor(d.Plan, floor).wells.Count, "gone with them");
            Assert.AreEqual(own, d.Plan.floors[floor].holes.Count, "the hole made by hand stays");
            // a floor told not to cut them
            Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            var tread = d.transform.TransformPoint(new Vector3(4.3f, 2.2f, 0.9f)); // high on the flight, under the floor above
            Assert.IsFalse(Physics.Raycast(tread, Vector3.up, 2f), "the well is open over it");
            Assert.IsTrue(PlanFields.Commit(d, "Stairwells", q => q.floors[floor].stairwells = false));
            Assert.AreEqual(0, PlanGeometry.Floor(d.Plan, floor).wells.Count);
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.Raycast(tread, Vector3.up, 2f), "no well: the floor above is over the stairs");
        }

        [Test]
        public void AStairwellOverTwoFloors_CutsBoth()
        {
            var d = House(made, 440f, 8f, 7f, 2);
            var up = d.Plan.levels[1].id;
            // the upper level: two floors of its own, side by side at x = 3
            Assert.IsTrue(PlanFields.Commit(d, "Floors", q =>
            {
                q.floors.RemoveAll(f => f.level == up);
                BuildingPlanOps.AddFloor(q, up, new[] { new Vector2(0f, 0f), new Vector2(3f, 0f), new Vector2(3f, 7f), new Vector2(0f, 7f) });
                BuildingPlanOps.AddFloor(q, up, new[] { new Vector2(3f, 0f), new Vector2(8f, 0f), new Vector2(8f, 7f), new Vector2(3f, 7f) });
            }));
            Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            foreach (var i in Enumerable.Range(0, d.Plan.floors.Count).Where(i => d.Plan.floors[i].level == up))
            {
                var s = PlanGeometry.Floor(d.Plan, i);
                Assert.AreEqual(1, s.wells.Count, $"floor {i} is cut");
                var parts = PlanGeometry.FloorParts(s);
                Assert.IsTrue(parts.Count > 1 || parts[0].holes.Count == 0, "over its edge: a notch, not a hole");
            }
            Walk(d, d.Plan.stairs[0].id, "two floors");
        }

        // a railing's path in the building's space (its corners, as made)
        static List<Vector3> Path(BuildingPlan p, PlanRailing rl)
        {
            var spec = PlanGeometry.Railing(p, rl, out var turn, out var at);
            return spec.path.ConvertAll(n => at + turn * n.p);
        }

        [Test]
        public void ARailingDrawn_OnA3Building_IsOneUndoStep()
        {
            var d = House(made, 480f, 6f, 6f, 1);
            var t = On(d);
            var pts = new[] { new Vector3(1f, 0f, 1f), new Vector3(4f, 0f, 1f), new Vector3(4f, 0f, 4f) }.Select(v => d.transform.TransformPoint(v)).ToList();
            var id = PlanDraw.Railing(t, pts, false);
            Assert.IsFalse(id.IsNone, PlanDraw.Refusal);
            var rl = d.Plan.railings.Single();
            Assert.AreEqual(3, rl.points.Count);
            Assert.AreEqual(new Vector2(4f, 1f), rl.points[1]);
            Assert.IsTrue(rl.stairs.IsNone);
            Assert.AreEqual(id, BuilderContext.ActivePlanPart.id);
            Undo.PerformUndo();
            Assert.AreEqual(0, d.Plan.railings.Count);
        }

        [Test]
        public void RailingsOnStairs_FollowThem_AndCanBeTakenOff()
        {
            var d = House(made, 520f, 8f, 7f, 2);
            var id = Stairs(d, 0, new Vector2(0.8f, 2f), 90f, StairPreset.LShape);
            Assert.IsTrue(DirectEdit.StairsRailings(d, id, new[] { RailingSide.Left, RailingSide.Right }));
            Assert.AreEqual(2, d.Plan.railings.Count(r => r.stairs == id), "one each side (the right one was there)");
            var right = d.Plan.railings.First(r => r.stairs == id && r.side == RailingSide.Right).id;
            var left = d.Plan.railings.First(r => r.stairs == id && r.side == RailingSide.Left).id;
            var before = Path(d.Plan, d.Plan.railings.Find(r => r.id == left));
            // the stairs move: the railings with them
            Assert.IsTrue(PlanFields.Commit(d, "Position", q => BuildingPlanOps.Stairs(q, id).position += new Vector2(0.5f, 0f)));
            var moved = Path(d.Plan, d.Plan.railings.Find(r => r.id == left));
            for (int i = 0; i < before.Count; i++) Assert.AreEqual(0.5f, moved[i].x - before[i].x, 1e-4f, "it follows them");
            // taken off: where it was, sloping as it was (within 0.1 mm), no longer following
            Undo.IncrementCurrentGroup();
            Assert.IsNull(DirectEdit.DetachRailing(d, left));
            var rl = d.Plan.railings.Find(r => r.id == left);
            Assert.IsTrue(rl.stairs.IsNone);
            var off = Path(d.Plan, rl);
            Assert.AreEqual(moved.Count, off.Count);
            for (int i = 0; i < off.Count; i++) Assert.LessOrEqual(Vector3.Distance(moved[i], off[i]), 1e-4f, $"corner {i}");
            Assert.IsTrue(PlanFields.Commit(d, "Position", q => BuildingPlanOps.Stairs(q, id).position += new Vector2(1f, 0f)));
            Assert.AreEqual(off[0], Path(d.Plan, d.Plan.railings.Find(r => r.id == left))[0], "it stays where it is");
            Assert.IsTrue(DirectEdit.RemovePart(d, id));
            Assert.IsNotNull(d.Plan.railings.Find(r => r.id == left), "and stays when the stairs go");
            Assert.IsNull(d.Plan.railings.Find(r => r.id == right), "the one on them goes with them");
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void ARailingInPiecesRoundAUTurn_IsDetachedAsARailingAPiece_WhereEachWas_OneUndoStep()
        {
            var d = House(made, 700f, 8f, 7f, 2);
            var id = Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f, StairPreset.UShape);
            DirectEdit.StairsRailings(d, id, new[] { RailingSide.Left, RailingSide.Right });
            var broken = d.Plan.railings.Where(r => r.stairs == id).FirstOrDefault(r => PlanGeometry.Railing(d.Plan, r, out _, out _).path.Exists(n => n.breakAfter));
            Assert.IsNotNull(broken, "the inner side is in pieces");
            var spec = PlanGeometry.Railing(d.Plan, broken, out var turn, out var at);
            var pieces = new List<List<Vector3>> { new List<Vector3>() };
            foreach (var n in spec.path) { pieces[pieces.Count - 1].Add(at + turn * n.p); if (n.breakAfter) pieces.Add(new List<Vector3>()); }
            pieces.RemoveAll(x => x.Count < 2);
            Assert.GreaterOrEqual(pieces.Count, 2);
            int count = d.Plan.railings.Count;
            var settings = (broken.height, broken.infill, broken.postSize);
            Undo.IncrementCurrentGroup();
            Assert.IsNull(DirectEdit.DetachRailing(d, broken.id, out var ids));
            Assert.AreEqual(pieces.Count, ids.Count);
            Assert.AreEqual(broken.id, ids[0], "the first keeps its id");
            Assert.AreEqual(count + pieces.Count - 1, d.Plan.railings.Count);
            for (int k = 0; k < ids.Count; k++)
            {
                var r = d.Plan.railings.Find(x => x.id == ids[k]);
                Assert.IsTrue(r.stairs.IsNone);
                Assert.AreEqual(settings, (r.height, r.infill, r.postSize), "its settings");
                var off = Path(d.Plan, r);
                Assert.AreEqual(pieces[k].Count, off.Count, $"piece {k}");
                for (int i = 0; i < off.Count; i++) Assert.LessOrEqual(Vector3.Distance(pieces[k][i], off[i]), 1e-4f, $"piece {k} corner {i}");
            }
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreEqual(count, d.Plan.railings.Count, "one Undo step");
            Assert.AreEqual(id, d.Plan.railings.Find(x => x.id == broken.id).stairs);
        }

        [Test]
        public void NoColliderWhereNothingIsDrawn()
        {
            var d = House(made, 560f, 11f, 9f, 3);
            Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f);
            Stairs(d, 1, new Vector2(10.2f, 3.1f), 270f, StairPreset.Straight);
            // railings are solid boxes over their gaps on purpose (nobody walks through them): left out here
            Assert.IsTrue(PlanFields.Commit(d, "No railings", q => q.railings.Clear()));
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            // the building's drawn mesh as a collider of its own, apart from everything else
            var probe = new GameObject("Drawn mesh probe");
            made.Add(probe);
            probe.transform.SetPositionAndRotation(d.transform.position, d.transform.rotation);
            var drawn = probe.AddComponent<MeshCollider>();
            drawn.sharedMesh = d.GetComponent<MeshFilter>().sharedMesh;
            Physics.SyncTransforms();
            int boxes = 0;
            foreach (var box in d.GetComponentsInChildren<BoxCollider>(true))
            {
                var t = box.transform;
                Vector3 c = box.center, e = box.size * 0.5f;
                // its top face (inset 3 cm) over the drawn mesh: 5 points, each within its thickness below
                foreach (var (u, v) in new[] { (0f, 0f), (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
                {
                    var top = t.TransformPoint(c + new Vector3(u * Mathf.Max(0f, e.x - 0.03f), e.y, v * Mathf.Max(0f, e.z - 0.03f)));
                    var ray = new Ray(top + Vector3.up * 0.01f, Vector3.down);
                    Assert.IsTrue(drawn.Raycast(ray, out _, e.y * 2f + 0.02f), $"{box.name} at {top}: a collider where nothing is drawn");
                }
                boxes++;
            }
            Assert.Greater(boxes, 6);
        }

        [Test]
        public void StairsDrag_AndLetGo_AreFastEnough()
        {
            var d = House(made, 600f, 14f, 10f, 3);
            var id = Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f, StairPreset.LShape);
            Stairs(d, 1, new Vector2(13.2f, 5f), 270f);
            PlanMeshes.Build(d);
            var target = new PlanTarget { kind = DragKind.Part, part = id, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1 };
            var moves = new List<double>();
            var ups = new List<double>();
            var sw = new System.Diagnostics.Stopwatch();
            for (int drag = 0; drag < 12; drag++)
            {
                var pd = new PlanDrag(d, target);
                for (int k = 1; k <= 30; k++)
                {
                    sw.Restart();
                    pd.Move(new Vector2(0.02f * k, 0.01f * k), false);
                    pd.Show(); // as DirectEdit does each mouse move: the stairs, their railing and the floors they cut made again
                    sw.Stop();
                    if (drag > 0) moves.Add(sw.Elapsed.TotalMilliseconds);
                }
                sw.Restart();
                pd.Commit();
                sw.Stop();
                if (drag > 0) ups.Add(sw.Elapsed.TotalMilliseconds);
            }
            double P95(List<double> l) { l.Sort(); return l[Mathf.Clamp(Mathf.CeilToInt(l.Count * 0.95f) - 1, 0, l.Count - 1)]; }
            double move = P95(moves), up = P95(ups);
            System.IO.File.WriteAllText("Logs/m4_stairs_drag.md", $"# M4 stairs drag (14x10, 3 storeys, batch)\nwarm drag P95 {move:0.000} ms over {moves.Count} moves\nMouseUp P95 {up:0.000} ms over {ups.Count} drags\n");
            Assert.LessOrEqual(move, 5.0, "warm drag P95");
            Assert.LessOrEqual(up, 16.7, "MouseUp P95");
            Assert.Greater(BuildingPlanOps.Stairs(d.Plan, id).position.x, 0.8f, "it moved");
        }

        [Test]
        public void TheInspector_DrawsStairsRailingsAndStairwells()
        {
            var d = House(made, 640f, 8f, 7f, 2);
            var id = Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f, StairPreset.UShape);
            DirectEdit.StairsRailings(d, id, new[] { RailingSide.Left, RailingSide.Right });
            var outer = d.Plan.railings.First(r => r.stairs == id && r.side == RailingSide.Right).id;
            DirectEdit.DetachRailing(d, outer);
            PlanMeshes.Build(d);
            BasicBuilderInspector.Open();
            var window = Resources.FindObjectsOfTypeAll<BasicBuilderInspector>().First();
            var repaint = typeof(EditorWindow).GetMethod("RepaintImmediately", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            Assume.That(repaint, Is.Not.Null);
            var ids = new List<PartId> { id };
            ids.AddRange(d.Plan.railings.Select(r => r.id));
            ids.AddRange(d.Plan.floors.Select(f => f.id));
            foreach (var part in ids) { DirectEdit.SelectId(d, part); repaint.Invoke(window, null); }
            DirectEdit.ClearSelection();
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void DeletingTheLevelStairsGoUpTo_AsksAndNeverRelinksUnasked()
        {
            var d = House(made, 680f, 8f, 7f, 3);
            var l = d.Plan.levels.Select(x => x.id).ToList();
            var up = Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f);
            var on = Stairs(d, 1, new Vector2(7.2f, 3.1f), 270f);
            Assert.AreEqual(1, BuildingPlanOps.StairsUpTo(d.Plan, l[1]).Count);
            // tie them to the next level up
            Undo.IncrementCurrentGroup();
            Assert.IsNull(DirectEdit.DeleteLevel(d, l[1], relink: true));
            Assert.AreEqual(2, d.Plan.levels.Count);
            Assert.AreEqual(l[2], BuildingPlanOps.Stairs(d.Plan, up).toLevel, "tied to the level above, as asked");
            Assert.AreEqual(6f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, up)), 1e-4f);
            Assert.IsNull(BuildingPlanOps.Stairs(d.Plan, on), "the stairs on it go with it");
            Assert.IsFalse(d.Plan.walls.Exists(w => w.level == l[1]) || d.Plan.floors.Exists(f => f.level == l[1]) || d.Plan.railings.Exists(r => r.level == l[1]));
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
            Undo.PerformUndo();
            Assert.AreEqual(3, d.Plan.levels.Count, "one undo brings it all back");
            Assert.AreEqual(l[1], BuildingPlanOps.Stairs(d.Plan, up).toLevel);
            Assert.IsNotNull(BuildingPlanOps.Stairs(d.Plan, on));
            // or delete them with it
            Assert.IsNull(DirectEdit.DeleteLevel(d, l[1], relink: false));
            Assert.IsNull(BuildingPlanOps.Stairs(d.Plan, up));
            Assert.IsFalse(d.Plan.railings.Exists(r => r.stairs == up), "their railing too");
            // the last level stays
            Assert.IsNull(DirectEdit.DeleteLevel(d, l[2], relink: false));
            Assert.IsNotNull(DirectEdit.DeleteLevel(d, l[0], relink: false));
            Assert.AreEqual(1, d.Plan.levels.Count);
        }

        [Test]
        public void DeletingTheMiddleLevel_LeavesTheOnesAboveAndBelowAsTheyWere()
        {
            var d = House(made, 800f, 8f, 7f, 3);
            var l = d.Plan.levels.Select(x => x.id).ToList();
            var topWall = d.Plan.walls.First(w => w.level == l[2]).id;
            Assert.IsTrue(PlanEdits.Edit(d, "Roof", q => !BuildingPlanOps.AddRoofOn(q, topWall).IsNone));
            var topStairs = Stairs(d, 2, new Vector2(0.8f, 0.9f), 90f);
            var groundStairs = Stairs(d, 0, new Vector2(7.2f, 3.1f), 270f);
            string Of(BuildingPlan p, PartId level) => string.Join("|",
                p.walls.Where(w => w.level == level).Select(w => JsonUtility.ToJson(w)).Concat(
                p.floors.Where(f => f.level == level).Select(f => JsonUtility.ToJson(f))).Concat(
                p.roofs.Where(r => r.level == level).Select(r => JsonUtility.ToJson(r))).Concat(
                p.stairs.Where(st => st.level == level && st.id != groundStairs).Select(st => JsonUtility.ToJson(st))).Concat(
                p.railings.Where(r => r.level == level).Select(r => JsonUtility.ToJson(r))).Concat(
                p.levels.Where(x => x.id == level).Select(x => x.elevation.ToString("R") + "/" + x.height.ToString("R"))));
            string below = Of(d.Plan, l[0]), above = Of(d.Plan, l[2]);
            int roofs = d.Plan.roofs.Count;
            Assert.IsNull(DirectEdit.DeleteLevel(d, l[1], relink: true));
            Assert.AreEqual(below, Of(d.Plan, l[0]), "the ground floor as it was");
            Assert.AreEqual(above, Of(d.Plan, l[2]), "the top floor as it was: its walls, floor, roof, stairs and railing");
            Assert.AreEqual(roofs, d.Plan.roofs.Count);
            Assert.IsNotNull(BuildingPlanOps.Stairs(d.Plan, topStairs));
            Assert.AreEqual(l[2], BuildingPlanOps.Stairs(d.Plan, groundStairs).toLevel);
        }

        [Test]
        public void ALevelsHeight_MovesEverythingAbove_InOneUndoStep()
        {
            var d = House(made, 720f, 8f, 7f, 2);
            var upper = d.Plan.levels[1].id;
            var floor = d.Plan.floors.FindIndex(f => f.level == upper);
            var wall = d.Plan.walls.First(w => w.level == upper).id;
            Assert.IsTrue(PlanEdits.Edit(d, "Roof", q => !BuildingPlanOps.AddRoofOn(q, wall).IsNone));
            var id = Stairs(d, 0, new Vector2(0.8f, 0.9f), 90f);
            var lamp = new GameObject("Lamp on the upper floor");
            made.Add(lamp);
            lamp.transform.position = d.transform.TransformPoint(new Vector3(6f, 3f, 5f));
            Assume.That(Anchors.Attach(lamp, d, d.Plan.floors[floor].id, false), Is.Not.Null);
            float floorTop = PlanGeometry.Floor(d.Plan, floor).top, lampY = lamp.transform.position.y;
            float roofBase = PlanGeometry.Roof(d.Plan, 0, out var bottom) != null ? bottom : 0f;
            float upperHeight = d.Plan.levels[1].height;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanEdits.Edit(d, "Height", q => BuildingPlanOps.SetLevelHeight(q, q.levels[0].id, 3.5f)));
            Assert.AreEqual(floorTop + 0.5f, PlanGeometry.Floor(d.Plan, floor).top, 1e-4f, "the floor above");
            PlanGeometry.Roof(d.Plan, 0, out var moved);
            Assert.AreEqual(roofBase + 0.5f, moved, 1e-4f, "the roof");
            Assert.AreEqual(3.5f, PlanGeometry.StairsRise(d.Plan, BuildingPlanOps.Stairs(d.Plan, id)), 1e-4f, "the stairs");
            Assert.AreEqual(lampY + 0.5f, lamp.transform.position.y, 1e-3f, "what is anchored up there");
            Assert.AreEqual(upperHeight, d.Plan.levels[1].height, 1e-5f, "the level above keeps its own height");
            Undo.PerformUndo();
            Assert.AreEqual(3f, d.Plan.levels[1].elevation, 1e-4f, "one undo");
            Assert.AreEqual(3f, d.Plan.levels[0].height, 1e-4f);
            Assert.AreEqual(lampY, lamp.transform.position.y, 1e-3f);
        }

        [Test]
        public void StairsUnderTheBedroomNextDoor_CutItsFloor_8x7()
        {
            // the first stairwell fault reported: in an 8 x 7 house the stairs ran under the next room's floor upstairs
            var d = House(made, 760f, 8f, 7f, 2);
            var up = d.Plan.levels[1].id;
            Assert.IsTrue(PlanEdits.Edit(d, "Bedrooms", q =>
            {
                q.floors.RemoveAll(f => f.level == up);
                var outer = q.walls.First(w => w.level == up);
                var part = BuildingPlanOps.AddWall(q, up, new[] { new Vector2(4f, 0f), new Vector2(4f, 7f) }, false, 0.12f);
                var pe = BuildingPlanOps.Wall(q, part).corners[0].edge;
                RoomSide O(int i) => new RoomSide { wall = outer.id, edge = outer.corners[i].edge, left = true };
                var west = BuildingPlanOps.AddRoom(q, up, new[] { O(0), new RoomSide { wall = part, edge = pe, left = true }, O(2), O(3) }, "Bedroom 1");
                var east = BuildingPlanOps.AddRoom(q, up, new[] { O(0), O(1), O(2), new RoomSide { wall = part, edge = pe, left = false } }, "Bedroom 2");
                return !BuildingPlanOps.AddFloorIn(q, west).IsNone && !BuildingPlanOps.AddFloorIn(q, east).IsNone;
            }));
            // up along the east side, under bedroom 2
            var id = Stairs(d, 0, new Vector2(6f, 0.8f), 0f);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            Physics.SyncTransforms();
            var east2 = d.Plan.floors.FindIndex(f => f.level == up && f.follow == d.Plan.rooms.First(r => r.name == "Bedroom 2").id);
            var west2 = d.Plan.floors.FindIndex(f => f.level == up && f.follow == d.Plan.rooms.First(r => r.name == "Bedroom 1").id);
            Assert.AreEqual(1, PlanGeometry.Floor(d.Plan, east2).wells.Count, "bedroom 2's floor is cut");
            Assert.AreEqual(0, PlanGeometry.Floor(d.Plan, west2).wells.Count, "bedroom 1's is not");
            Walk(d, id, "8x7 bedrooms");
        }

        [Test]
        public void OldFloors_CutStairwells()
        {
            var f = JsonUtility.FromJson<PlanFloor>("{}");
            Assert.IsTrue(f.stairwells, "a floor saved before M4 cuts its stairwells");
            Assert.AreEqual(2.1f, f.headroom, 1e-4f);
        }
    }
}
