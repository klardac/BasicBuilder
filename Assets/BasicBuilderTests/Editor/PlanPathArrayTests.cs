using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.9a: Path arrays: copies along a line of corners, turned with it, spaced or fitted, open or closed.</summary>
    public class PlanPathArrayTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            DirectEdit.ClearSelection();
            Selection.objects = new Object[0];
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        (BuildingData d, PartId column, PartId array) Column(float x)
        {
            var d = PlanStairsTests.House(made, x, 20f, 20f, 1);
            Assert.IsTrue(PlanFields.Commit(d, "Col", q => BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(2f, 2f), new PlanColumn())));
            var col = d.Plan.columns[0].id;
            var arr = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Path", q =>
            {
                arr = BuildingPlanOps.AddArray(q, new[] { col }, 1, Vector3.zero);
                var a = BuildingPlanOps.Array(q, arr);
                a.type = ArrayType.Path;
                a.path = new List<Vector2> { new Vector2(2f, 2f), new Vector2(8f, 2f), new Vector2(8f, 8f) };
                a.fitByCount = false; a.spacing = 2f;
            }));
            return (d, col, arr);
        }

        static List<PlanColumn> Copies(BuildingData d) => PlanArrays.Resolved(d).columns.Skip(1).ToList();

        [Test]
        public void SpacedAlongAnOpenPath_TurnedWithIt_ACornerOnTheSideEndingThere()
        {
            var (d, col, arr) = Column(3000f);
            var c = Copies(d);
            Assert.AreEqual(6, c.Count, "12 m at 2 m: 7 with the source");
            Assert.AreEqual(new Vector2(4f, 2f), c[0].position);
            Assert.AreEqual(new Vector2(8f, 2f), c[2].position, "on the corner");
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, c[2].rotation), 1e-3f, "the corner on the side ending there: not turned yet");
            Assert.AreEqual(new Vector2(8f, 4f).x, c[3].position.x, 1e-4f);
            Assert.AreEqual(4f, c[3].position.y, 1e-4f);
            Assert.AreEqual(-90f, Mathf.DeltaAngle(0f, c[3].rotation), 1e-3f, "turned with the path (+x to +z)");
            Assert.AreEqual(7, PlanArrays.PathPlaces(BuildingPlanOps.Array(d.Plan, arr)).Count);

            // not turned
            Assert.IsTrue(PlanFields.Commit(d, "Flat", q => BuildingPlanOps.Array(q, arr).alongPath = false));
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, Copies(d)[3].rotation), 1e-3f);
            // their ids stay when the path moves
            var ids = Copies(d).Select(x => x.id).ToList();
            Assert.IsTrue(PlanFields.Commit(d, "Move", q => BuildingPlanOps.Array(q, arr).path[2] = new Vector2(8f, 9f)));
            CollectionAssert.AreEqual(ids, Copies(d).Select(x => x.id).ToList());
        }

        [Test]
        public void FittedOnAClosedPath_NoneTwiceOnTheStart()
        {
            var (d, col, arr) = Column(3040f);
            Assert.IsTrue(PlanFields.Commit(d, "Closed", q =>
            {
                var a = BuildingPlanOps.Array(q, arr);
                a.path = new List<Vector2> { new Vector2(2f, 2f), new Vector2(6f, 2f), new Vector2(6f, 6f), new Vector2(2f, 6f) };
                a.closed = true; a.fitByCount = true; a.countX = 4; a.alongPath = false;
            }));
            var pos = Copies(d).Select(x => x.position).ToList();
            CollectionAssert.AreEqual(new[] { new Vector2(6f, 2f), new Vector2(6f, 6f), new Vector2(2f, 6f) }, pos);
            Assert.IsFalse(pos.Contains(new Vector2(2f, 2f)), "never on the source's place");
        }

        [Test]
        public void APathNeedsItsCorners_AndSensibleSpacing()
        {
            var (d, col, arr) = Column(3080f);
            Assert.IsFalse(PlanFields.Commit(d, "One", q => BuildingPlanOps.Array(q, arr).path = new List<Vector2> { new Vector2(2f, 2f), new Vector2(2f, 2f) }), "open: two corners apart");
            Assert.IsFalse(PlanFields.Commit(d, "Closed", q => { var a = BuildingPlanOps.Array(q, arr); a.closed = true; a.path.RemoveAt(2); }), "closed: three");
            Assert.IsFalse(PlanFields.Commit(d, "Spacing", q => BuildingPlanOps.Array(q, arr).spacing = 0f));
            Assert.IsTrue(PlanFields.Commit(d, "Reverse", q => BuildingPlanOps.Array(q, arr).path.Reverse()));
        }

        [Test]
        public void AWallAlongAPath_IsTurnedWithIt_ItsOpeningsWithIt()
        {
            var d = PlanStairsTests.House(made, 3120f, 20f, 20f, 1);
            var wall = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Wall", q =>
            {
                wall = BuildingPlanOps.AddWall(q, q.levels[0].id, new List<Vector2> { new Vector2(2f, 2f), new Vector2(4f, 2f) }, false, 0.2f);
                var id = BuildingPlanOps.AddArray(q, new[] { wall }, 1, Vector3.zero);
                var a = BuildingPlanOps.Array(q, id);
                a.type = ArrayType.Path; a.fitByCount = true; a.countX = 2;
                a.path = new List<Vector2> { new Vector2(3f, 2f), new Vector2(10f, 2f), new Vector2(10f, 12f) };
            }));
            var r = PlanArrays.Resolved(d);
            var copy = r.walls.Last();
            Assert.AreNotEqual(wall, copy.id);
            // the second at the end of the path (17 m on), on the side going +z: the wall now runs along z
            var dir = copy.corners[1].position - copy.corners[0].position;
            Assert.AreEqual(0f, dir.x, 1e-3f);
            Assert.AreEqual(2f, Mathf.Abs(dir.y), 1e-3f);
        }

        [Test]
        public void AnOldArray_WithNoPathSettings_ReadsWithTheirDefaults()
        {
            var a = JsonUtility.FromJson<PlanArray>("{\"type\":0,\"countX\":3}");
            Assert.IsNotNull(a.path);
            Assert.IsTrue(a.fitByCount);
            Assert.IsTrue(a.alongPath);
            Assert.AreEqual(2f, a.spacing);
        }
    }
}
