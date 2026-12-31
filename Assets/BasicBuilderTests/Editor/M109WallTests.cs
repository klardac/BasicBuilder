using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M10.9 (item 15, a walker seen inside a wall in the video session): a generated house's outer walls stop a
    /// CharacterController like the one in the video, far from the world's origin, and its colliders follow an edit,
    /// its Undo and its Redo. (Checked the same way in Play Mode and in a Windows Player build: no wall let it in.)
    /// </summary>
    public class M109WallTests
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

        static (float x0, float x1, float z0, float z1) Outline(BuildingData d)
        {
            // the outer wall: the closed one round the most ground
            var c = d.Plan.walls.Where(w => w.closed).OrderByDescending(w => (w.corners.Max(k => k.position.x) - w.corners.Min(k => k.position.x)) * (w.corners.Max(k => k.position.y) - w.corners.Min(k => k.position.y))).First().corners;
            return (c.Min(k => k.position.x), c.Max(k => k.position.x), c.Min(k => k.position.y), c.Max(k => k.position.y));
        }

        static string Boxes(BuildingData d)
        {
            var sb = new StringBuilder();
            foreach (var b in d.transform.Find(PlanColliders.HolderName).GetComponentsInChildren<BoxCollider>(true)
                         .Select(b => (at: b.transform.TransformPoint(b.center), b.size)).OrderBy(b => b.at.x).ThenBy(b => b.at.z).ThenBy(b => b.at.y))
                sb.Append(b.at.ToString("0.00")).Append(b.size.ToString("0.00")).Append(';');
            return sb.ToString();
        }

        [Test]
        public void AGeneratedHouse_FarFromTheOrigin_StopsAWalkerAtEveryOuterWall()
        {
            house = PlanHouse.Create(new Vector3(487f, 0f, 439f), HouseOptions.Box(11f, 9f, 2, null, HouseSide.MinusZ), "M109 House");
            PlanMeshes.Build(house);
            Physics.SyncTransforms();
            var (x0, x1, z0, z1) = Outline(house);
            var t = house.transform;
            var holder = t.Find(PlanColliders.HolderName);
            Assert.That(holder, Is.Not.Null, $"no collider holder (colliders: {house.Plan.colliders})");
            int boxes = holder.GetComponentsInChildren<BoxCollider>(true).Length;
            Assert.That(boxes, Is.GreaterThan(20), $"colliders {house.Plan.colliders}: {boxes} boxes");
            // the ground outside (the video scene had one too: without it the walker falls and passes under the walls)
            ground = new GameObject("M109 ground");
            ground.AddComponent<BoxCollider>().size = new Vector3(60f, 0.2f, 60f);
            ground.transform.position = t.position + Vector3.down * 0.1f;
            Physics.SyncTransforms();
            walker = new GameObject("M109 walker");
            var cc = walker.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = Vector3.up * 0.92f;
            int tries = 0; var inside = new StringBuilder();
            // the doorways (building space): the way in a walker is allowed
            var doors = house.Plan.openings.Where(o => o.kind == OpeningKind.Door).Select(o => { PlanGeometry.OpeningModel(house.Plan, o, out var at, out _); return at; }).ToList();
            Assert.That(doors, Is.Not.Empty);
            // each side: its outward normal, where it stands, and the span along it
            foreach (var (n, at, from, to) in new[] { (Vector3.right, x1, z0, z1), (Vector3.left, -x0, z0, z1), (Vector3.forward, z1, x0, x1), (Vector3.back, -z0, x0, x1) })
                foreach (float ang in new[] { 0f, 35f, -35f })
                    for (float s = from + 0.6f; s <= to - 0.6f; s += 0.5f)
                    {
                        var along = new Vector3(Mathf.Abs(n.z), 0f, Mathf.Abs(n.x));
                        var start = t.TransformPoint(n * (at + 1.5f) + along * s); start.y = t.position.y + 0.05f;
                        walker.transform.position = start; Physics.SyncTransforms();
                        var dir = t.TransformDirection(Quaternion.Euler(0f, ang, 0f) * -n);
                        // where it first stepped inside the outline: through a doorway, or through a wall
                        Vector3? came = null;
                        for (int k = 0; k < 180; k++)
                        {
                            cc.Move((dir * 1.8f + Vector3.down) / 60f); // 3 s at 1.8 m/s
                            var l = t.InverseTransformPoint(walker.transform.position);
                            if (came == null && l.x > x0 + 0.1f && l.x < x1 - 0.1f && l.z > z0 + 0.1f && l.z < z1 - 0.1f) came = walker.transform.position;
                        }
                        tries++;
                        if (came == null) continue;
                        var cl = t.InverseTransformPoint(came.Value);
                        bool door = doors.Any(dd => Vector3.Distance(Flat(dd), Flat(cl)) < 1.0f);
                        if (!door) inside.Append($" [{n} {ang} at {s:0.0}: in at {cl.ToString("0.00")}]");
                    }
            Assert.That(tries, Is.GreaterThan(100));
            Assert.That(inside.ToString(), Is.Empty, $"walks that ended inside the house through a wall (outline x {x0:0.0}..{x1:0.0}, z {z0:0.0}..{z1:0.0}; walls: " + string.Join(" | ", house.Plan.walls.Select(w => (w.closed ? "closed " : "") + string.Join(" ", w.corners.Select(k => k.position.ToString("0.0"))))) + ")");
        }

        [Test]
        public void TheColliders_FollowAWallDragged_ItsUndo_AndItsRedo()
        {
            house = PlanHouse.Create(new Vector3(487f, 0f, 439f), HouseOptions.Box(11f, 9f, 2, null, HouseSide.MinusZ), "M109 House");
            PlanMeshes.Build(house);
            string before = Boxes(house);
            var (x0, x1, z0, z1) = Outline(house);
            int wall = house.Plan.walls.FindIndex(w => w.closed);
            var c = house.Plan.walls[wall].corners;
            // the outer wall's edge on the +x side, as the video's drag: grabbed half way up and pulled out 1.5 m
            int edge = Enumerable.Range(0, c.Count).First(i => c[i].position.x > x1 - 0.01f && c[(i + 1) % c.Count].position.x > x1 - 0.01f);
            Undo.IncrementCurrentGroup();
            var drag = new PlanDrag(house, new PlanTarget { kind = DragKind.Edge, wall = wall, edge = edge, corner = -1, opening = -1, local = new Vector3(x1, 1f, (c[edge].position.y + c[(edge + 1) % c.Count].position.y) * 0.5f) });
            float outward = Mathf.Sign(drag.axis.x);
            for (int i = 1; i <= 5; i++) { drag.Move(new Vector2(0.3f * i * outward, 0f), true); drag.Show(); }
            Assert.IsTrue(drag.Commit());
            PlanMeshes.Build(house);
            string moved = Boxes(house);
            Assert.That(moved, Is.Not.EqualTo(before), "the drag moved the wall's boxes");
            Undo.PerformUndo(); PlanMeshes.Build(house);
            Assert.That(Boxes(house), Is.EqualTo(before), "Undo put the boxes back");
            Undo.PerformRedo(); PlanMeshes.Build(house);
            Assert.That(Boxes(house), Is.EqualTo(moved), "Redo moved them again");
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        [Test]
        public void TheColliders_FollowAWallMoved_ItsUndo_AndItsRedo()
        {
            house = PlanHouse.Create(new Vector3(487f, 0f, 439f), HouseOptions.Box(11f, 9f, 2, null, HouseSide.MinusZ), "M109 House");
            PlanMeshes.Build(house);
            string before = Boxes(house);
            float x0 = Outline(house).x0;
            Undo.IncrementCurrentGroup();
            PlanEdits.Edit(house, "Move Wall", p =>
            {
                var w = p.walls.First(q => q.closed && q.corners.Any(k => k.position.x < x0 + 0.01f));
                for (int i = 0; i < w.corners.Count; i++) if (w.corners[i].position.x < x0 + 0.01f) { var c = w.corners[i]; c.position.x -= 1.5f; w.corners[i] = c; }
                return true;
            });
            PlanMeshes.Build(house);
            string moved = Boxes(house);
            Assert.That(moved, Is.Not.EqualTo(before), "the edit moved the wall's boxes");
            Undo.PerformUndo(); PlanMeshes.Build(house);
            Assert.That(Boxes(house), Is.EqualTo(before), "Undo put the boxes back");
            Undo.PerformRedo(); PlanMeshes.Build(house);
            Assert.That(Boxes(house), Is.EqualTo(moved), "Redo moved them again");
        }
    }
}
