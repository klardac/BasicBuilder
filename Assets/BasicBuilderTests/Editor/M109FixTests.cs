using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.9 (Astra's pre-beta list): the fixes that have no test of their own elsewhere.</summary>
    public class M109FixTests
    {
        BuildingData house;

        [TearDown]
        public void TearDown()
        {
            if (house != null) Object.DestroyImmediate(house.gameObject);
            DirectEdit.ClearSelection();
        }

        BuildingData House(int storeys = 2, HouseDoors doors = HouseDoors.Static)
        {
            var o = HouseOptions.Box(11f, 9f, storeys, null, HouseSide.MinusZ);
            o.doors = doors;
            house = PlanHouse.Create(new Vector3(487f, 0f, 439f), o, "M109 House");
            PlanMeshes.Build(house);
            return house;
        }

        static PlanWall Outer(BuildingPlan p, PartId level) =>
            p.walls.Where(w => w.closed && w.level == level).OrderByDescending(w => w.corners.Max(c => c.position.x) - w.corners.Min(c => c.position.x)).First();

        // item 7: a click on the outer wall where an inside wall joins it selects the wall, not a corner
        [Test]
        public void AClickWhereAnInsideWallJoins_SelectsTheOuterWall_NotACorner()
        {
            var d = House(1);
            var p = d.Plan;
            var w = Outer(p, p.levels[0].id);
            int wi = p.walls.IndexOf(w);
            var straight = Enumerable.Range(0, w.corners.Count).Where(i =>
            {
                int n = w.corners.Count;
                Vector2 a = w.corners[(i + n - 1) % n].position, b = w.corners[i].position, c = w.corners[(i + 1) % n].position;
                return Mathf.Abs((b - a).x * (c - b).y - (b - a).y * (c - b).x) < 1e-4f;
            }).ToList();
            Assert.That(straight, Is.Not.Empty, "the generated house's outer wall has corners where inside walls join");
            var at = w.corners[straight[0]].position;
            var hit = PlanPicking.Classify(p, wi, new Vector3(at.x + 0.05f, 1.2f, at.y + 0.05f));
            Assert.AreEqual(DragKind.Edge, hit.kind, "the wall");
            var real = Enumerable.Range(0, w.corners.Count).First(i => !straight.Contains(i));
            var c0 = w.corners[real].position;
            Assert.AreEqual(DragKind.Corner, PlanPicking.Classify(p, wi, new Vector3(c0.x, 1.2f, c0.y)).kind, "a real corner is still one");
        }

        // item 2: Preview is offered only for a door that opens, and Opens makes a Static one open
        [Test]
        public void ADoorToolbar_OffersPreview_OnlyWhenItOpens()
        {
            var d = House(1, HouseDoors.Static);
            var p = d.Plan;
            int i = p.openings.FindIndex(o => o.kind == OpeningKind.Door && o.fill == OpeningFill.Generated && PlanGeometry.CanOpen(o.model));
            Assert.That(i, Is.GreaterThanOrEqualTo(0));
            var id = p.openings[i].id;
            Assert.IsTrue(d.TryFind(id, out var part));
            int shut = ContextToolbar.Items(d, id, part).Count;
            Assert.IsTrue(PlanEdits.Edit(d, "Opens", q => { var o = q.openings[i]; o.model.doorMode = DoorMode.Interactive; q.openings[i] = o; return true; }));
            PlanMeshes.Build(d);
            Assert.IsTrue(d.TryFind(id, out part));
            Assert.AreEqual(shut + 2, ContextToolbar.Items(d, id, part).Count, "Preview and Start Open now");
        }
    }
}
