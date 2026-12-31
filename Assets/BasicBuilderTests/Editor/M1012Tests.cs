using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M10.12: the front wall's piece beside the door pulled out 3.8 m (as in the video session) slants the door's piece. The door
    /// stays on its own piece, clear of the corners' walls (it was left 5 cm from the inner corner, buried in it), a walker gets
    /// in through it, and Undo and Redo put it back and again.
    /// </summary>
    public class M1012Tests
    {
        BuildingData house;
        GameObject walker, ground;

        [TearDown]
        public void TearDown()
        {
            if (walker != null) Object.DestroyImmediate(walker);
            if (ground != null) Object.DestroyImmediate(ground);
            if (house != null) Object.DestroyImmediate(house.gameObject);
        }

        [Test]
        public void TheFrontDoor_StaysClearOfItsCorners_AndCanBeWalkedThrough_AfterTheWallBesideItIsPulledOut()
        {
            house = PlanHouse.Create(new Vector3(484.8f, 0f, 444f), HouseOptions.Box(9.4f, 12.6f, 2, null, HouseSide.MinusZ), "M1012 House");
            PlanMeshes.Build(house);
            var p = house.Plan;
            int wall = p.walls.FindIndex(w => w.closed && w.level == p.levels.OrderBy(l => l.index).First().id);
            var w0 = p.walls[wall];
            int door = p.openings.FindIndex(o => o.kind == OpeningKind.Door && o.wall == w0.id);
            Assert.That(door, Is.GreaterThanOrEqualTo(0), "a front door on the outer wall");
            var doorId = p.openings[door].id;
            var doorEdge = p.openings[door].edge;
            int e = BuildingPlanOps.EdgeStart(w0, doorEdge), n = w0.corners.Count;
            int beside = (e - 1 + n) % n; // the piece before the door's, on the same straight front
            Vector2 a = w0.corners[beside].position, b = w0.corners[e].position, c = w0.corners[(e + 1) % n].position;
            Assert.That(Mathf.Abs((b - a).x * (c - b).y - (b - a).y * (c - b).x), Is.LessThan(1e-3f), "the piece beside the door is in line with it");
            float alongBefore = p.openings[door].along;

            Undo.IncrementCurrentGroup();
            var mid = (a + b) * 0.5f;
            var drag = new PlanDrag(house, new PlanTarget { kind = DragKind.Edge, wall = wall, edge = beside, corner = -1, opening = -1, local = new Vector3(mid.x, 1f, mid.y) });
            float outward = Vector2.Dot(drag.axis, mid - (Vector2)Centre(w0)) >= 0f ? 1f : -1f;
            for (int i = 1; i <= 19; i++) { drag.Move(new Vector2(0.2f * i * outward, 0f), true); drag.Show(); }
            Assert.IsTrue(drag.Commit());
            PlanMeshes.Build(house);
            p = house.Plan;
            int now = p.openings.FindIndex(o => o.id == doorId);
            var moved = p.openings[now];
            Assert.That(moved.edge, Is.EqualTo(doorEdge), "the door stays on its own piece");
            Assert.That(PlanOpeningRules.Clash(p, moved, now), Is.Null, $"the door fits its slanted piece clear of the corners (along {moved.along:0.00})");
            Assert.That(moved.along, Is.Not.EqualTo(alongBefore).Within(1e-3f), "the drag moved the door with its piece");

            // a walker from outside, straight at the door, gets in
            PlanGeometry.OpeningModel(p, moved, out var at, out _);
            var wm = p.walls[wall];
            int em = BuildingPlanOps.EdgeStart(wm, doorEdge);
            Vector2 ea = wm.corners[em].position, eb = wm.corners[(em + 1) % wm.corners.Count].position, u = (eb - ea).normalized;
            var nOut = new Vector2(u.y, -u.x);
            if (Vector2.Dot(nOut, (ea + eb) * 0.5f - Centre(wm)) < 0f) nOut = -nOut;
            var t = house.transform;
            ground = new GameObject("M1012 ground");
            ground.AddComponent<BoxCollider>().size = new Vector3(60f, 0.2f, 60f);
            ground.transform.position = t.position + Vector3.down * 0.1f;
            walker = new GameObject("M1012 walker");
            var cc = walker.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = Vector3.up * 0.92f;
            var n3 = new Vector3(nOut.x, 0f, nOut.y);
            var start = t.TransformPoint(new Vector3(at.x, 0f, at.z) + n3 * 2.5f); start.y = t.position.y + 0.05f;
            walker.transform.position = start;
            Physics.SyncTransforms();
            for (int k = 0; k < 150; k++) cc.Move((t.TransformDirection(-n3) * 1.8f + Vector3.down) / 60f);
            var end = t.InverseTransformPoint(walker.transform.position);
            Assert.That(Vector3.Dot(new Vector3(end.x, 0f, end.z) - new Vector3(at.x, 0f, at.z), n3), Is.LessThan(-0.5f),
                $"the walker got in through the door (stopped at {end.ToString("0.00")}, door at {at.ToString("0.00")})");

            Undo.PerformUndo();
            var back = house.Plan.openings.First(o => o.id == doorId);
            Assert.That(back.along, Is.EqualTo(alongBefore).Within(1e-4f), "Undo put the door back");
            Undo.PerformRedo();
            var again = house.Plan.openings.First(o => o.id == doorId);
            Assert.That(again.along, Is.EqualTo(moved.along).Within(1e-4f), "Redo moved it again");
        }

        [Test]
        public void AColumnClickedBesideTheHouse_WithTheUpperLevelActive_StandsOnTheGround()
        {
            house = PlanHouse.Create(new Vector3(30f, 0f, 20f), HouseOptions.Box(9f, 8f, 2, null, HouseSide.MinusZ), "M1012 House");
            var p = house.Plan;
            var upper = p.levels.OrderBy(l => l.elevation).Last();
            var lowest = p.levels.OrderBy(l => l.elevation).First();
            var t = house.transform;
            // beside the house (the video's columns: 5 m in front of it), looked at from above
            var beside = BasicBuilder.EditorTools.PlaceColumnsTool.StandingLevel(house, upper.id, new Ray(t.TransformPoint(new Vector3(0f, 20f, -10f)), Vector3.down), out var at);
            Assert.That(beside, Is.EqualTo(lowest.id), "beside the house: the ground level");
            Assert.That(at.y, Is.EqualTo(t.position.y + lowest.elevation).Within(1e-3f));
            // over the house: the upper level's floor
            var over = BasicBuilder.EditorTools.PlaceColumnsTool.StandingLevel(house, upper.id, new Ray(t.TransformPoint(new Vector3(0f, 20f, 0f)), Vector3.down), out at);
            Assert.That(over, Is.EqualTo(upper.id), "on the upper floor: that level");
            Assert.That(at.y, Is.EqualTo(t.position.y + upper.elevation).Within(1e-3f));
        }

        [Test]
        public void AColumnClickedBesideAHouseWithABasement_StandsOnTheGroundFloor_NotTheBasement()
        {
            house = PlanHouse.Create(new Vector3(30f, 0f, 20f), HouseOptions.Box(9f, 8f, 2, null, HouseSide.MinusZ), "M1013 House");
            var groundId = house.Plan.levels.First(l => l.index == 0).id;
            PlanEdits.Edit(house, "Add Basement", q => !BuildingPlanOps.AddLevel(q, false).IsNone);
            var p = house.Plan;
            var basement = p.levels.First(l => l.index < 0);
            var ground = p.levels.First(l => l.id == groundId);
            var upper = p.levels.OrderBy(l => l.index).Last();
            Assert.That(basement.elevation, Is.LessThan(ground.elevation - 0.5f), "the basement is under the ground floor");
            var t = house.transform;
            foreach (var active in new[] { upper.id, ground.id, basement.id })
            {
                var lv = BasicBuilder.EditorTools.PlaceColumnsTool.StandingLevel(house, active, new Ray(t.TransformPoint(new Vector3(0f, 20f, -10f)), Vector3.down), out var at);
                Assert.That(lv, Is.EqualTo(ground.id), $"beside the house, {p.levels.First(l => l.id == active).index} active: the ground floor");
                Assert.That(at.y, Is.EqualTo(t.position.y + ground.elevation).Within(1e-3f));
            }
        }

        static Vector2 Centre(PlanWall w)
        {
            var s = Vector2.zero;
            foreach (var c in w.corners) s += c.position;
            return s / w.corners.Count;
        }
    }
}
