using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.9c: 3.0 room templates: saved from rooms (their walls cut to them), placed moved, turned and mirrored, new ids each time, sharing walls or refused.</summary>
    public class PlanRoomTemplateTests
    {
        const string Folder = "Assets/__BBRoomTemplates";
        readonly List<Object> made = new List<Object>();
        string was;

        [SetUp] public void SetUp() { was = PlanRoomTemplates.Folder; PlanRoomTemplates.Folder = Folder; }

        [TearDown]
        public void TearDown()
        {
            PlanTemplatePlacer.Stop();
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            PlanRoomTemplates.Folder = was;
            AssetDatabase.DeleteAsset(Folder);
        }

        BuildingData Building(float x)
        {
            var go = new GameObject("Template Test");
            go.transform.position = new Vector3(x, 0f, 0f);
            var d = go.AddComponent<BuildingData>();
            made.Add(go);
            Selection.activeGameObject = go;
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            return d;
        }

        PartId Room(BuildingData d, float x0, float z0, float x1, float z1)
        {
            var t = d.transform;
            Assert.IsFalse(PlanDraw.Room(DrawTarget.Current(), t.TransformPoint(new Vector3(x0, 0f, z0)), t.TransformPoint(new Vector3(x1, 0f, z1)), 0.2f, null, null, false).IsNone, PlanDraw.Refusal);
            return d.Plan.rooms[d.Plan.rooms.Count - 1].id;
        }

        // two rooms side by side (sharing a wall), a door in the first's far side
        (BuildingData d, PartId a, PartId b) Two(float x)
        {
            var d = Building(x);
            var a = Room(d, 0f, 0f, 4f, 3f);
            var b = Room(d, 4f, 0f, 8f, 3f);
            Assert.IsTrue(PlanFields.Commit(d, "Door", q =>
            {
                var r = BuildingPlanOps.Room(q, a);
                var side = r.sides.First(s => { var w = BuildingPlanOps.Wall(q, s.wall); int e = BuildingPlanOps.EdgeStart(w, s.edge); var p0 = w.corners[e].position; var p1 = w.corners[(e + 1) % w.corners.Count].position; return Mathf.Abs(p0.y - p1.y) < 1e-3f && p0.y < 1f; });
                BuildingPlanOps.AddOpening(q, side.wall, side.edge, 1f, 0.9f, 2.1f, 0f, OpeningKind.Door);
            }));
            PlanMeshes.Build(d);
            return (d, a, b);
        }

        static List<Vector2> Corners(BuildingPlan p) => p.walls.SelectMany(w => w.corners.Select(c => c.position)).ToList();

        [Test]
        public void ARoomsTemplate_HasItsOwnSides_ItsDoorAndFloor_NotTheOtherRoomsWalls()
        {
            var (d, a, b) = Two(5000f);
            var t = PlanRoomTemplates.Make(d.Plan, new[] { a });
            made.Add(t);
            Assert.AreEqual(1, t.rooms.Count);
            Assert.AreEqual(4, t.walls.Sum(w => w.EdgeCount), "its four sides only");
            Assert.AreEqual(1, t.openings.Count, "its door");
            Assert.AreEqual(1, t.floors.Count(f => f.source == OutlineSource.FollowRoom));
            foreach (var s in t.rooms[0].sides) Assert.IsTrue(t.walls.Exists(w => w.id == s.wall && BuildingPlanOps.EdgeStart(w, s.edge) >= 0), "each side on a template wall");
            var lo = Corners(new BuildingPlan { walls = t.walls }).Aggregate(Vector2.Min);
            Assert.Less(lo.x, 0f, "about its middle");
        }

        [Test]
        public void Placed_ItHasIdsOfItsOwn_EachTime_InOneUndoStep()
        {
            var (d, a, b) = Two(5040f);
            var t = PlanRoomTemplates.Save(d, new[] { a }, "Bedroom");
            Assert.IsTrue(AssetDatabase.Contains(t));
            var e = Building(5100f);
            Undo.IncrementCurrentGroup();
            var first = PlanRoomTemplates.Place(e, e.Plan.levels[0].id, t, new Vector2(0f, 0f), 0, false, false, out var why);
            Assert.IsNull(why);
            Assert.AreEqual(1, first.Count);
            var second = PlanRoomTemplates.Place(e, e.Plan.levels[0].id, t, new Vector2(10f, 0f), 0, false, false, out why);
            Assert.IsNull(why);
            Assert.AreNotEqual(first[0], second[0]);
            Assert.AreEqual(2, e.Plan.rooms.Count);
            Assert.AreEqual(2, e.Plan.openings.Count);
            var ids = e.Plan.walls.Select(w => w.id).Concat(e.Plan.openings.Select(o => o.id)).ToList();
            Assert.AreEqual(ids.Count, ids.Distinct().Count(), "no id twice");
            Assert.IsFalse(d.Plan.walls.Exists(w => ids.Contains(w.id)), "none of the building it came from");
            Assert.IsTrue(BuildingPlanOps.Validate(e.Plan));
            Undo.PerformUndo();
            Assert.AreEqual(1, e.Plan.rooms.Count, "one Undo step");
        }

        [Test]
        public void TurnedAndMirrored_ItsOutlineAndItsDoorGoWithIt()
        {
            var (d, a, b) = Two(5140f);
            var t = PlanRoomTemplates.Make(d.Plan, new[] { a });
            made.Add(t);
            var e = Building(5200f);
            var level = e.Plan.levels[0].id;
            Assert.AreEqual(new Vector2(0f, -1f), PlanRoomTemplates.Move(new Vector2(1f, 0f), Vector2.zero, 1, false, false), "a quarter: +x to -z");
            Assert.IsNull(PlanRoomTemplates.Place(e, level, t, new Vector2(0f, 0f), 1, false, false, out var why).Count == 1 ? null : why);
            var lo = Corners(e.Plan).Aggregate(Vector2.Min); var hi = Corners(e.Plan).Aggregate(Vector2.Max);
            Assert.AreEqual(2.8f, hi.x - lo.x, 1e-3f, "3.8 x 2.8 (centre lines) turned: 2.8 across x");
            Assert.AreEqual(3.8f, hi.y - lo.y, 1e-3f);
            var hinge = t.openings[0].model.leaves;
            Assert.AreEqual(0, PlanRoomTemplates.Place(e, level, t, new Vector2(20f, 0f), 0, true, false, out why).Count == 0 ? 1 : 0, why);
            var mirrored = e.Plan.openings.Last();
            if (hinge != DoorLeaves.Double) Assert.AreNotEqual(hinge, mirrored.model.leaves, "hinged the other side");
            Assert.IsTrue(BuildingPlanOps.Validate(e.Plan), "its rooms still on their sides' left");
        }

        [Test]
        public void AlongWallsAlreadyThere_ARectangularRoomSharesThem_ElseRefused()
        {
            var (d, a, b) = Two(5240f);
            var t = PlanRoomTemplates.Make(d.Plan, new[] { a });
            made.Add(t);
            // a house of one room 0..4 x 0..3; the template (4 x 3 about its middle) placed at x 6: its left side on the house's right
            var e = Building(5300f);
            Room(e, 0f, 0f, 4f, 3f);
            int walls = e.Plan.walls.Count;
            var level = e.Plan.levels[0].id;
            Assert.IsNull(PlanRoomTemplates.Check(e, level, t, new Vector2(6f, 1.5f), 0, false, false));
            var got = PlanRoomTemplates.Place(e, level, t, new Vector2(6f, 1.5f), 0, false, false, out var why);
            Assert.AreEqual(1, got.Count, why);
            Assert.AreEqual(2, e.Plan.rooms.Count);
            Assert.IsTrue(BuildingPlanOps.Room(e.Plan, got[0]).sides.Exists(s => e.Plan.walls.Take(walls).Any(w => w.id == s.wall)), "a side on the wall there");
            Assert.AreEqual(1, e.Plan.openings.Count, "its door with it");
            Assert.IsTrue(BuildingPlanOps.Validate(e.Plan));

            // two rooms along walls there: refused, why said, nothing changed
            var two = PlanRoomTemplates.Make(d.Plan, new[] { a, b });
            made.Add(two);
            string before = JsonUtility.ToJson(e.Plan);
            Assert.IsNotNull(PlanRoomTemplates.Check(e, level, two, new Vector2(2f, 1.5f), 0, false, false));
            Assert.AreEqual(0, PlanRoomTemplates.Place(e, level, two, new Vector2(2f, 1.5f), 0, false, false, out why).Count);
            StringAssert.Contains("walls already there", why);
            Assert.AreEqual(before, JsonUtility.ToJson(e.Plan));
        }

        [Test]
        public void WhatReachesOutsideTheRooms_IsSaid()
        {
            var (d, a, b) = Two(5340f);
            Assert.IsTrue(PlanFields.Commit(d, "Roof", q => BuildingPlanOps.AddRoofOver(q, a)));
            var t = PlanRoomTemplates.Make(d.Plan, new[] { a });
            made.Add(t);
            Assert.IsTrue(t.leftOut.Exists(x => x.Contains("roof")));
        }
    }
}
