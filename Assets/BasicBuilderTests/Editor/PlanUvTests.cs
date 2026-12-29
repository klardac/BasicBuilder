using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.5: UV overrides (2.43's Texture Tiling): a face's, else its part's, else the building's, on the materials' own tiling.</summary>
    public class PlanUvTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        readonly List<Material> mats = new List<Material>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            foreach (var m in mats) Object.DestroyImmediate(m);
            mats.Clear();
        }

        Material Colour(string name)
        {
            var m = new Material(BuilderSystem.DefaultMaterial(null)) { name = name };
            mats.Add(m);
            return m;
        }

        // the UVs' extent on the triangles of material m in the building's mesh
        static Rect Extent(BuildingData d, Material m)
        {
            var mesh = d.GetComponent<MeshFilter>().sharedMesh;
            var shown = d.GetComponent<MeshRenderer>().sharedMaterials;
            var uv = mesh.uv;
            int k = System.Array.IndexOf(shown, m);
            Assert.GreaterOrEqual(k, 0, m.name + " shown");
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (int v in mesh.GetTriangles(k)) { x0 = Mathf.Min(x0, uv[v].x); y0 = Mathf.Min(y0, uv[v].y); x1 = Mathf.Max(x1, uv[v].x); y1 = Mathf.Max(y1, uv[v].y); }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        static void Near(Rect want, Rect got, string what)
        {
            Assert.AreEqual(want.width, got.width, 1e-3f, what + " width");
            Assert.AreEqual(want.height, got.height, 1e-3f, what + " height");
            Assert.AreEqual(want.xMin, got.xMin, 1e-3f, what + " left");
            Assert.AreEqual(want.yMin, got.yMin, 1e-3f, what + " bottom");
        }

        [Test]
        public void TheFinestOverrideWins_FaceThenPartThenBuilding_OnTheMaterialsTiling_ResetGivesThemBack()
        {
            var d = PlanStairsTests.House(made, 220f, 6f, 4f, 1);
            var front = Colour("Front"); var top = Colour("Floor Top");
            Assert.IsTrue(PlanFields.Commit(d, "Paint", q => { q.walls[0].frontMaterial = front; q.floors[0].topMaterial = top; }));
            Rect wall = Extent(d, front), floor = Extent(d, top);
            int geometry = PlanMeshes.GeometryMade;

            // the building's: twice as big everywhere
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.uv = new PlanUv { on = true, scale = new Vector2(2f, 2f) }));
            Near(new Rect(wall.x / 2f, wall.y / 2f, wall.width / 2f, wall.height / 2f), Extent(d, front), "the wall at the building's");
            Near(new Rect(floor.x / 2f, floor.y / 2f, floor.width / 2f, floor.height / 2f), Extent(d, top), "the floor at the building's");
            Assert.AreEqual(geometry, PlanMeshes.GeometryMade, "no part made again: only the mesh's UVs");

            // the wall's own (moved 1 m, as big as its material says) wins over the building's; the floor keeps the building's
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.walls[0].uv = new PlanUv { on = true, scale = Vector2.one, offset = new Vector2(1f, 0f) }));
            var moved = Extent(d, front);
            Assert.AreEqual(wall.width, moved.width, 1e-3f);
            Assert.Greater(Mathf.Abs(moved.xMin - wall.xMin), 0.1f, "moved");
            Near(new Rect(floor.x / 2f, floor.y / 2f, floor.width / 2f, floor.height / 2f), Extent(d, top), "the floor still at the building's");

            // the first side's front face, four times as big: a slot of its own, in the wall's material
            var w0 = d.Plan.walls[0];
            var edge = w0.corners[0].edge;
            Assert.IsTrue(PlanFields.Commit(d, "Face UV", q => (q.walls[0].faces ??= new List<PlanFace>()).Add(new PlanFace { edge = edge, uv = new PlanUv { on = true, scale = new Vector2(4f, 4f) } })));
            var shown = d.GetComponent<MeshRenderer>().sharedMaterials;
            Assert.AreEqual(1, System.Array.FindAll(shown, m => m == front).Length, "one submesh still for the material");

            // turned 90 degrees: the floor's extent turns
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.floors[0].uv = new PlanUv { on = true, scale = Vector2.one, rotation = 90f }));
            var turned = Extent(d, top);
            Assert.AreEqual(floor.width, turned.height, 1e-3f);
            Assert.AreEqual(floor.height, turned.width, 1e-3f);

            // all off: as before
            Assert.IsTrue(PlanFields.Commit(d, "Reset", q => { q.uv = default; q.walls[0].uv = default; q.walls[0].faces.Clear(); q.floors[0].uv = default; }));
            Near(wall, Extent(d, front), "the wall as it was");
            Near(floor, Extent(d, top), "the floor as it was");
            Assert.IsFalse(PlanFields.Commit(d, "Bad", q => q.uv = new PlanUv { on = true, scale = Vector2.zero }), "a zero scale refused");
        }

        [Test]
        public void BuildingsMappedAlike_ShareAMesh_OthersNot()
        {
            var a = PlanStairsTests.House(made, 240f, 6f, 4f, 1);
            var b = PlanStairsTests.House(made, 260f, 6f, 4f, 1);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsTrue(PlanFields.Commit(a, "UV", q => q.walls[0].uv = new PlanUv { on = true, scale = new Vector2(2f, 1f) }));
            Assert.AreNotSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            Assert.IsTrue(PlanFields.Commit(b, "UV", q => q.walls[0].uv = new PlanUv { on = true, scale = new Vector2(2f, 1f) }));
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
        }

        [Test]
        public void StairsRailingsAndColumns_HaveTheirOwnUvOverride()
        {
            var d = PlanStairsTests.House(made, 280f, 8f, 8f, 2);
            var step = Colour("Step"); var post = Colour("Post");
            DirectEdit.AddStairs(d, d.Plan.levels[0].id, new Vector2(2f, 2f));
            Assert.IsTrue(PlanFields.Commit(d, "Col", q => BuildingPlanOps.AddColumn(q, q.levels[0].id, new Vector2(6f, 6f), new PlanColumn { material = post })));
            Assert.IsTrue(PlanFields.Commit(d, "Paint", q => q.stairs[0].stepMaterial = step));
            Rect s0 = Extent(d, step), c0 = Extent(d, post);
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.stairs[0].uv = new PlanUv { on = true, scale = new Vector2(2f, 2f) }));
            Near(new Rect(s0.x / 2f, s0.y / 2f, s0.width / 2f, s0.height / 2f), Extent(d, step), "the stairs at their own");
            Near(c0, Extent(d, post), "the column as it was");
            Assert.IsTrue(PlanFields.Commit(d, "UV", q => q.columns[0].uv = new PlanUv { on = true, scale = new Vector2(4f, 4f) }));
            Near(new Rect(c0.x / 4f, c0.y / 4f, c0.width / 4f, c0.height / 4f), Extent(d, post), "the column at its own");
            Assert.IsFalse(PlanFields.Commit(d, "Bad", q => q.columns[0].uv = new PlanUv { on = true, scale = Vector2.zero }), "a zero scale refused");
        }
    }
}
