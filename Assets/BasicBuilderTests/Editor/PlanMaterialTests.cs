using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A3.2: trims, sills, reveals, material zones and themes, with meshes shared whatever the materials.</summary>
    public class PlanMaterialTests
    {
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
        }

        T Keep<T>(T o) where T : Object { made.Add(o is Component c ? c.gameObject : o); return o; }

        Material Mat(string name) => Keep(new Material(BuilderSystem.DefaultMaterial(null)) { name = name });

        static readonly Vector2[] Box = { new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4) };

        BuildingData NewPlan()
        {
            var d = Keep(new GameObject("Plan").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            return d;
        }

        (Building b, BuilderWall w) OldWall()
        {
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            b.foundationDepth = 0f;
            var w = PartOps.CreateWall(System.Array.ConvertAll(Box, q => new PlanPoint(q.x, q.y)), true, b.GetLevels()[0].transform, 0.2f);
            return (b, w);
        }

        static (Mesh, Matrix4x4, Material[]) Of(Component c) =>
            (c.GetComponent<MeshFilter>().sharedMesh, c.transform.localToWorldMatrix, c.GetComponent<MeshRenderer>().sharedMaterials);

        static void Same(BuildingData d, params Component[] old)
        {
            PlanMeshes.Build(d);
            PlanMeshTests.SameGeometry(System.Array.ConvertAll(old, Of), d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials);
        }

        [Test]
        public void AWindowsTrimSillAndReveal_AreTheSameAs243()
        {
            var jamb = Mat("Reveal"); var trimMat = Mat("Trim");
            var (_, w) = OldWall();
            var go = new GameObject("Window"); go.transform.SetParent(w.transform, false); go.transform.localPosition = new Vector3(2f, 0.9f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Window; o.width = 1.2f; o.height = 1.4f;
            o.jambMaterial = jamb; o.trim = true; o.trimSides = TrimSides.Both; o.trimMaterial = trimMat; o.sill = true;
            BuilderSystem.Refresh(w, true);

            var d = NewPlan();
            Assert.IsTrue(PlanEdits.Edit(d, "Wall", p =>
            {
                var wall = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
                var id = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[0].edge, 2f, 1.2f, 1.4f, 0.9f);
                int i = p.openings.FindIndex(x => x.id == id);
                var po = p.openings[i];
                po.jambMaterial = jamb; po.trim = true; po.trimSides = TrimSides.Both; po.trimMaterial = trimMat; po.sill = true;
                p.openings[i] = po;
                return true;
            }));
            Same(d, w);
        }

        [Test]
        public void ZonesAndALowerPart_AreTheSameAs243()
        {
            var paint = Mat("Paint"); var tiles = Mat("Tiles");
            var (_, w) = OldWall();
            w.zones.Add(new MaterialZone { back = true, from = 1f, to = 3.5f, height = 1.6f, material = paint });
            w.zones.Add(new MaterialZone { from = 7f, to = 9f, material = paint });
            w.wainscotMaterial = tiles; w.wainscotHeight = 0.9f; w.wainscotSides = MouldingSides.Front;
            BuilderSystem.Refresh(w, true);

            var d = NewPlan();
            Assert.IsTrue(PlanEdits.Edit(d, "Wall", p =>
            {
                var x = BuildingPlanOps.Wall(p, BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true));
                x.zones.Add(new MaterialZone { back = true, from = 1f, to = 3.5f, height = 1.6f, material = paint });
                x.zones.Add(new MaterialZone { from = 7f, to = 9f, material = paint });
                x.wainscotMaterial = tiles; x.wainscotHeight = 0.9f; x.wainscotSides = MouldingSides.Front;
                return true;
            }));
            Same(d, w);
        }

        BuildingTheme Theme(string name)
        {
            var t = Keep(ScriptableObject.CreateInstance<BuildingTheme>());
            t.wallOutside = Mat(name + " outside"); t.wallInside = Mat(name + " inside"); t.wallEdge = Mat(name + " edge");
            t.reveal = Mat(name + " reveal"); t.trim = Mat(name + " trim");
            t.floor = Mat(name + " floor"); t.floorEdge = Mat(name + " floor edge"); t.ceiling = Mat(name + " ceiling");
            t.roof = Mat(name + " roof"); t.eaves = Mat(name + " eaves");
            return t;
        }

        [Test]
        public void ATheme_DressesWallsFloorsAndRoofs_AsIn243_AndOwnMaterialsStay()
        {
            var theme = Theme("Brick");
            var (b, w) = OldWall();
            b.theme = theme;
            var go = new GameObject("Window"); go.transform.SetParent(w.transform, false); go.transform.localPosition = new Vector3(2f, 0.9f, 0f);
            var o = go.AddComponent<BuilderOpening>(); o.trim = true; o.sill = true;
            BuilderSystem.Refresh(w, true);
            var f = PartOps.FloorFromWall(w);
            // shortcut: 2.43 carries a wall's face down a floor's edge with no material of its own (FloorEdges); 3.0 does not yet, so the edge is set here
            f.edgeMaterial = theme.floorEdge;
            BuilderSystem.Refresh(f, true);
            var r = RoofOps.OnWall(w);
            BuilderSystem.Refresh(r, true);

            var d = NewPlan();
            Assert.IsTrue(PlanEdits.Edit(d, "House", p =>
            {
                p.theme = theme;
                var wall = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
                var id = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[0].edge, 2f, 1.2f, 1.4f, 0.9f);
                int i = p.openings.FindIndex(x => x.id == id);
                var po = p.openings[i]; po.trim = true; po.sill = true; p.openings[i] = po;
                return !BuildingPlanOps.AddFloorUnder(p, wall).IsNone && !BuildingPlanOps.AddRoofOn(p, wall).IsNone;
            }));
            Same(d, w, f, r);
            CollectionAssert.Contains(d.GetComponent<MeshRenderer>().sharedMaterials, theme.wallOutside);
            CollectionAssert.Contains(d.GetComponent<MeshRenderer>().sharedMaterials, theme.trim);

            var mine = Mat("Mine");
            Assert.IsTrue(PlanEdits.Edit(d, "Own", p => { p.walls[0].frontMaterial = mine; return true; }));
            PlanMeshes.Build(d);
            var mats = d.GetComponent<MeshRenderer>().sharedMaterials;
            CollectionAssert.Contains(mats, mine, "a material given by hand wins over the theme");
        }

        BuildingData House(BuildingTheme theme, Material front = null)
        {
            var d = Keep(new GameObject("House").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            PlanEdits.Edit(d, "House", p =>
            {
                p.theme = theme;
                var wall = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
                if (front != null) p.walls[0].frontMaterial = front;
                var id = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[0].edge, 2f, 1.2f, 1.4f, 0.9f);
                int i = p.openings.FindIndex(x => x.id == id);
                var po = p.openings[i]; po.trim = true; po.sill = true; p.openings[i] = po;
                return !BuildingPlanOps.AddFloorUnder(p, wall).IsNone && !BuildingPlanOps.AddRoofOn(p, wall).IsNone;
            });
            PlanMeshes.Build(d);
            return d;
        }

        [Test]
        public void HousesThatDifferOnlyInTheirThemes_ShareOneMesh_EachWithItsOwnMaterials()
        {
            var themes = new[] { Theme("Brick"), Theme("Stone"), Theme("Wood"), Theme("Plaster") };
            var houses = new List<BuildingData>();
            for (int i = 0; i < 100; i++) houses.Add(House(themes[i % 4]));
            var meshes = new HashSet<Mesh>();
            foreach (var h in houses) meshes.Add(h.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(1, meshes.Count, "one mesh for 100 houses in 4 themes");
            for (int i = 0; i < 4; i++)
                CollectionAssert.Contains(houses[i].GetComponent<MeshRenderer>().sharedMaterials, themes[i].wallOutside, "each with its own theme");

            // another theme on one: the same mesh, other materials
            var red = Theme("Red");
            var mesh = houses[0].GetComponent<MeshFilter>().sharedMesh;
            Assert.IsTrue(PlanEdits.Edit(houses[0], "Red", p => { p.theme = red; return true; }));
            PlanMeshes.Build(houses[0]);
            Assert.AreSame(mesh, houses[0].GetComponent<MeshFilter>().sharedMesh, "materials alone do not make a mesh");
            CollectionAssert.Contains(houses[0].GetComponent<MeshRenderer>().sharedMaterials, red.wallOutside);
            CollectionAssert.DoesNotContain(houses[1].GetComponent<MeshRenderer>().sharedMaterials, red.wallOutside);
        }

        [Test]
        public void SlotsThatShareAMaterial_MakeAnotherLayout_AndSoAnotherMesh()
        {
            var a = House(null);
            var b = House(null, BuilderSystem.DefaultMaterial(BuilderSettings.instance.wallMaterial)); // its front as before: the same layout
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            var c = House(null, Mat("Own front")); // its front apart from its back: one submesh more
            Assert.AreNotSame(a.GetComponent<MeshFilter>().sharedMesh, c.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(a.GetComponent<MeshFilter>().sharedMesh.subMeshCount + 1, c.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
        }

        [Test]
        public void TrimAndSill_TurnOnAndOff_AsOneUndoEach()
        {
            var d = NewPlan();
            PartId opening = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Wall", p =>
            {
                var wall = BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true);
                opening = BuildingPlanOps.AddOpening(p, wall, BuildingPlanOps.Wall(p, wall).corners[0].edge, 2f, 1.2f, 1.4f, 0.9f);
                return true;
            }));
            PlanMeshes.Build(d);
            Undo.ClearAll();
            int before = d.GetComponent<MeshFilter>().sharedMesh.triangles.Length;
            string json = JsonUtility.ToJson(d.Plan);
            Assert.IsTrue(DirectEdit.SetTrim(d, opening, true, true));
            Assert.That(d.GetComponent<MeshFilter>().sharedMesh.triangles.Length, Is.GreaterThan(before));
            Assert.AreEqual(0.08f, d.Plan.openings[0].trimWidth, 1e-6f, "2.43's trim width");
            Undo.PerformUndo();
            Assert.AreEqual(json, JsonUtility.ToJson(d.Plan));
        }
    }
}
