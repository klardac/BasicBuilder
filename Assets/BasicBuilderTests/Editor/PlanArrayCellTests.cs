using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.3a: a big array's copies in cells of their own (not the building's mesh, not an object a copy): shared by cells of
    /// the same copies, untouched by an edit elsewhere, made again only where the array changed; picked, collided and cut as
    /// copies; back in the building's mesh when small again (with hysteresis); the resolved plan's copies kept when the array
    /// and its sources are the same.
    /// </summary>
    public class PlanArrayCellTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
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
            BuilderContext.Refresh();
        }

        static int Vertices(BuildingData d) => d.GetComponent<MeshFilter>().sharedMesh.vertexCount;

        static PartId Grid(BuildingData d, PartId col, int x, int y)
        {
            Undo.IncrementCurrentGroup();
            var arr = PlanInspector.MakeArray(d, col, ArrayType.Grid);
            Assert.IsFalse(arr.IsNone);
            Size(d, arr, x, y);
            return arr;
        }

        static void Size(BuildingData d, PartId arr, int x, int y)
        {
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Array", q => { var a = BuildingPlanOps.Array(q, arr); a.countX = x; a.countY = y; a.step = new Vector3(1.2f, 0f, 0f); a.secondStep = new Vector3(0f, 0f, 1.2f); }));
        }

        static Vector3 At(int x, int y) => new Vector3(1f + 1.2f * x, 1.2f, 1f + 1.2f * y);

        static bool Solid(BuildingData d, Vector3 local) { Physics.SyncTransforms(); return Physics.CheckSphere(d.transform.TransformPoint(local), 0.05f); }

        PartId Column(BuildingData d, out int vertices)
        {
            int before = Vertices(d);
            var id = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Column", q => !(id = BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(1f, 1f), ColumnOps.Settings(ColumnSection.Rectangle, ColumnPreset.Plain))).IsNone));
            PlanMeshes.Build(d);
            vertices = Vertices(d) - before;
            return id;
        }

        [Test]
        public void ABigArray_IsCellsOfItsOwn_SharedAndLeftAlone_PickedAndCollidedAsCopies()
        {
            var d = PlanStairsTests.House(made, 0f, 12f, 6f, 1);
            var col = Column(d, out int one);
            int building = Vertices(d);
            var arr = Grid(d, col, 20, 10); // 199 copies: cells of 8 x 8, the 4 x 8 at the end, two rows of 8 x 2 alike
            var cells = PlanMeshes.CellsOf(d);
            Assert.AreEqual(6, cells.Count);
            Assert.AreEqual(building, Vertices(d), "no copy in the building's mesh");
            Assert.AreEqual(199 * one, cells.Sum(u => u.cell.mesh.vertexCount), "every copy in a cell");
            Assert.Less(cells.Select(u => u.cell.mesh).Distinct().Count(), cells.Count, "cells of the same copies share their mesh");
            Assert.IsNotNull(d.transform.Find(PlanMeshes.ArraysHolder));

            // an edit elsewhere: no cell made again
            int madeCells = PlanMeshes.CellsMade;
            var meshes = cells.Select(u => u.cell.mesh).ToList();
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Thickness", q => q.walls[0].thickness = 0.25f));
            Assert.AreEqual(madeCells, PlanMeshes.CellsMade);
            CollectionAssert.AreEqual(meshes, PlanMeshes.CellsOf(d).Select(u => u.cell.mesh).ToList());

            // picked as the copy it is, and there to walk into
            var copy = PartId.Derive(arr, col, 13, 2);
            var p = At(13, 2);
            Assert.IsTrue(PlanPicking.Raycast(d, new Ray(d.transform.TransformPoint(p + Vector3.up * 5f), Vector3.down), out _, out var kind, out int index, out _));
            Assert.AreEqual(PartKind.Column, kind);
            Assert.AreEqual(copy, PlanArrays.Resolved(d).columns[index].id);
            Assert.IsTrue(PlanPicking.Pick(new Ray(d.transform.TransformPoint(p + Vector3.up * 5f), Vector3.down), null, out var hitD, out var target, out _));
            Assert.AreEqual(d, hitD);
            Assert.AreEqual(copy, target.part);
            Assert.IsTrue(Solid(d, p));

            // one row more: only the last row's cells; one copy removed: only its cell
            madeCells = PlanMeshes.CellsMade;
            Size(d, arr, 20, 11);
            Assert.LessOrEqual(PlanMeshes.CellsMade - madeCells, 2);
            madeCells = PlanMeshes.CellsMade;
            Assert.IsTrue(PlanArrays.Remove(d, copy));
            Assert.AreEqual(1, PlanMeshes.CellsMade - madeCells);
            Assert.IsFalse(PlanPicking.Raycast(d, new Ray(d.transform.TransformPoint(p + Vector3.up * 5f), Vector3.down), out float t, out _, out _, out _) && t < 5.5f);
            Assert.IsFalse(Solid(d, p));
        }

        static Rect Uvs(Mesh m)
        {
            var uv = m.uv;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int sub = 0; sub < m.subMeshCount; sub++)
                foreach (int v in m.GetTriangles(sub)) { x0 = Mathf.Min(x0, uv[v].x); y0 = Mathf.Min(y0, uv[v].y); x1 = Mathf.Max(x1, uv[v].x); y1 = Mathf.Max(y1, uv[v].y); }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        [Test]
        public void ACellsCopies_TakeTheirSourcesUvOverride_AsTheBuildingsMeshDoes()
        {
            var d = PlanStairsTests.House(made, 340f, 12f, 6f, 1);
            var col = Column(d, out _);
            Grid(d, col, 20, 10);
            var plain = Uvs(PlanMeshes.CellsOf(d)[0].cell.mesh);
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.uv = new PlanUv { on = true, scale = new Vector2(2f, 2f) }));
            var cell = PlanMeshes.CellsOf(d)[0].cell.mesh;
            var half = Uvs(cell);
            Assert.AreEqual(plain.width / 2f, half.width, 1e-3f, "the building's override in the cell");
            Assert.AreEqual(plain.height / 2f, half.height, 1e-3f);
            Assert.AreEqual(plain.xMin / 2f, half.xMin, 1e-3f);
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.uv = default));
            Assert.AreEqual(plain.width, Uvs(PlanMeshes.CellsOf(d)[0].cell.mesh).width, 1e-3f, "off again: as it was");
        }

        [Test]
        public void ArraysGoBackToTheBuildingsMesh_OnlyWellUnderTheirSize()
        {
            var d = PlanStairsTests.House(made, 40f, 12f, 6f, 1);
            var col = Column(d, out int one);
            int building = Vertices(d);
            var arr = Grid(d, col, 8, 8); // 63 copies: not big yet
            Assert.AreEqual(0, PlanMeshes.CellsOf(d).Count);
            Assert.AreEqual(building + 63 * one, Vertices(d));
            Size(d, arr, 13, 5); // 64
            Assert.Greater(PlanMeshes.CellsOf(d).Count, 0);
            Assert.AreEqual(building, Vertices(d));
            Size(d, arr, 7, 7); // 48: still big
            Assert.Greater(PlanMeshes.CellsOf(d).Count, 0);
            Size(d, arr, 6, 7); // 41: small
            Assert.AreEqual(0, PlanMeshes.CellsOf(d).Count);
            Assert.IsNull(d.transform.Find(PlanMeshes.ArraysHolder));
            Assert.AreEqual(building + 41 * one, Vertices(d));
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreEqual(0, PlanMeshes.CellsOf(d).Count, "undone to 48: small still (it comes in at 64)");
            Assert.AreEqual(building + 48 * one, Vertices(d));
        }

        [Test]
        public void ACutterOnOneCopy_TakesItOutOfItsCell_AndCutsIt()
        {
            var d = PlanStairsTests.House(made, 80f, 12f, 6f, 1);
            var col = Column(d, out int one);
            var arr = Grid(d, col, 10, 10);
            int inCells = PlanMeshes.CellsOf(d).Sum(u => u.cell.mesh.vertexCount);
            var copy = PartId.Derive(arr, col, 4, 4);
            var p = At(4, 4);
            Undo.IncrementCurrentGroup();
            var c = PartId.None;
            Assert.IsTrue(PlanFields.Commit(d, "Cutter", q => c = BuildingPlanOps.AddCutter(q, q.levels[0].id, new PlanCutter
            {
                position = new Vector3(p.x, 1.5f, p.z), size = new Vector3(1f, 0.5f, 1f), targets = new List<PartId> { copy },
            })));
            Assert.AreEqual(inCells - one, PlanMeshes.CellsOf(d).Sum(u => u.cell.mesh.vertexCount), "the copy out of its cell");
            Physics.SyncTransforms();
            Assert.IsFalse(Physics.CheckSphere(d.transform.TransformPoint(new Vector3(p.x, 1.5f, p.z)), 0.05f), "cut");
            Assert.IsTrue(Solid(d, At(5, 4)), "its neighbour whole");
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreEqual(inCells, PlanMeshes.CellsOf(d).Sum(u => u.cell.mesh.vertexCount));
        }

        [Test]
        public void TheResolvedPlansCopies_AreKept_WhileTheArrayAndItsSourcesAreTheSame()
        {
            var d = PlanStairsTests.House(made, 120f, 12f, 6f, 1);
            var col = Column(d, out _);
            var arr = Grid(d, col, 4, 4);
            var copy = PlanArrays.Resolved(d).columns.Last();
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Thickness", q => q.walls[0].thickness = 0.25f));
            Assert.AreSame(copy, PlanArrays.Resolved(d).columns.Last(), "an edit elsewhere copies nothing");
            Assert.AreEqual(PlanArrays.Resolved(d).columns.Count - 1, PlanArrays.Copies(d)[copy.id].index);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Width", q => BuildingPlanOps.Column(q, col).width = 0.5f));
            var again = PlanArrays.Resolved(d).columns.Last();
            Assert.AreNotSame(copy, again);
            Assert.AreEqual(0.5f, again.width, 1e-6f);
        }
    }
}
