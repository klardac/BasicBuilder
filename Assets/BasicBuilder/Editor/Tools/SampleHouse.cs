using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A finished two-storey house with an L plan, made only of Basic Builder parts and the library's materials, windows
    /// and doors: something to walk through, take apart and learn from. The library must be installed.
    /// </summary>
    internal static class SampleHouse
    {
        static string library;

        public static Building Build(string libraryFolder = Library.Folder)
        {
            library = libraryFolder;
            var b = LevelOps.CreateBuilding("Sample House", Vector3.zero);
            var ground = b.ActiveLevel;
            var upper = LevelOps.AddLevel(b, true);
            b.theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{library}/Themes/Brick.asset");
            PlanPoint[] plan = { P(0f, 0f), P(10f, 0f), P(10f, 6f), P(5.5f, 6f), P(5.5f, 10f), P(0f, 10f) };

            // ground floor: brick, a living room, a kitchen and a back room
            var low = Wall(ground, 0.25f, "Red Brick", "Drywall", true, plan);
            low.wainscotMaterial = M("Stone Trim"); // a stone base
            low.wainscotHeight = 0.45f;
            low.wainscotSides = MouldingSides.Front;
            Open(low, "Oak Front Door", 3.2f, 0f);
            Open(low, "Stone Surround Window", 1.6f, 0f);
            Open(low, "Stone Surround Window", 4.8f, 0f);
            Open(low, "Stone Surround Window", 8.1f, 0f);
            Open(low, "French Doors", 10f, 3f);
            Open(low, "Casement Window", 8f, 6f);
            Open(low, "Patio Doors", 5.5f, 8.2f);
            Open(low, "Georgian Window", 2.75f, 10f);
            Open(low, "Arched Window", 0f, 8.2f);
            var back = Wall(ground, 0.12f, "Drywall", "Drywall", false, P(0f, 6.5f), P(5.5f, 6.5f));
            Open(back, "Interior Door", 3.5f, 6.5f);
            var kitchen = Wall(ground, 0.12f, "Drywall", "Painted Sage", false, P(6.2f, 0f), P(6.2f, 6f));
            Open(kitchen, "Arched Passage", 6.2f, 3.5f);

            // upper floor: plastered, the same plan with two bedrooms
            var high = Wall(upper, 0.25f, "Painted Cream", "Drywall", true, plan);
            Open(high, "French Doors", 3.2f, 0f);
            Open(high, "Georgian Window", 1.2f, 0f);
            Open(high, "Georgian Window", 5.1f, 0f);
            Open(high, "Shuttered Window", 8.1f, 0f);
            Open(high, "Shuttered Window", 10f, 3f);
            Open(high, "Casement Window", 8f, 6f);
            Open(high, "Casement Window", 5.5f, 8.2f);
            Open(high, "Georgian Window", 2.75f, 10f);
            Open(high, "Shuttered Window", 0f, 8.2f);
            var bedroom = Wall(upper, 0.12f, "Drywall", "Painted Blue Gray", false, P(0f, 6.5f), P(5.5f, 6.5f));
            Open(bedroom, "Interior Door", 3.5f, 6.5f);
            var master = Wall(upper, 0.12f, "Drywall", "Painted Sage", false, P(6.2f, 0f), P(6.2f, 6f));
            Open(master, "Interior Door", 6.2f, 3.5f);
            MouldingOps.Add(low, MouldingPreset.Skirting, MouldingSides.Back).material = M("Frame White");
            MouldingOps.Add(high, MouldingPreset.StringCourse, MouldingSides.Front).material = M("Stone Trim");
            MouldingOps.Add(high, MouldingPreset.Cornice, MouldingSides.Front).material = M("Stone Trim");
            BuilderSystem.RefreshAll();

            // a floor in every room
            RoomOps.AddFloors(ground);
            RoomOps.AddFloors(upper);
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>())
            {
                bool tiled = f.transform.IsChildOf(ground.transform) && RoomOps.PointIn(f).x > 6.2f; // the kitchen
                f.topMaterial = M(tiled ? "Floor Tiles 60" : "Oak Planks");
                f.edgeMaterial = M("Stone Trim");
                f.bottomMaterial = M("Painted Wall");
            }

            // the roof follows the upper wall: gables on the wings' ends, a valley in the corner
            var roof = RoofOps.OnWall(high);
            roof.pitch = 35f;
            roof.overhang = 0.4f;
            roof.roofMaterial = M("Clay Roof Tiles");
            roof.undersideMaterial = M("Painted Wall");
            roof.edgeMaterial = M("Frame White");
            roof.gableMaterial = M("Painted Cream");
            roof.gutterMaterial = M("Frame Anthracite");
            roof.gutters = roof.ridgeTiles = true;
            foreach (float x in new[] { 1.3f, 4.2f })
            {
                var w = RoofOps.AddWindow(roof, new Vector2(x, 8f));
                w.frameMaterial = M("Frame Anthracite");
                w.glassMaterial = M("Glass");
            }
            foreach (var (kind, x) in new[] { (SolarKind.Panels, 2.6f), (SolarKind.WaterHeater, 7.6f) })
            {
                var solar = RoofOps.AddSolar(roof, kind, new Vector2(x, 1.2f));
                solar.panelMaterial = M("Solar Cells");
                solar.frameMaterial = M("Frame Anthracite");
                solar.tankMaterial = M("Frame White");
            }
            var chimney = RoofOps.AddChimney(roof, new Vector2(8.2f, 3.6f));
            chimney.material = M("Red Brick");
            chimney.capMaterial = M("Stone Trim");

            // a rug in the living room
            var living = b.GetComponentsInChildren<BuilderFloor>().First(f => f.transform.IsChildOf(ground.transform) && RoomOps.PointIn(f).x < 6.2f && RoomOps.PointIn(f).y < 6.5f);
            var rug = PartOps.AddRug(living);
            Undo.RecordObject(rug.transform, "Rug");
            rug.transform.position = ground.transform.TransformPoint(new Vector3(3.7f, 0f, 3.4f));
            rug.width = 2.4f;
            rug.depth = 1.7f;
            rug.material = M("Wool Rug");
            rug.borderMaterial = M("Red Rug");

            // stairs, their railing and one around the stairwell they cut
            var stairs = StairOps.Create(StairPreset.Straight, ground.transform, new Vector3(0.75f, 0f, 1f));
            stairs.style = StairStyle.Slab;
            stairs.stepMaterial = M("Oak Planks");
            stairs.sideMaterial = stairs.undersideMaterial = M("Painted Wall");
            BuilderSystem.Refresh(stairs, true);
            var banister = RailingOps.ForStairs(stairs, RailingSide.Right);
            banister.turnedBalusters = true;
            banister.postCap = PostCap.Ball;
            Paint(banister);
            Paint(RailingOps.Create(new[] { P(0.2f, 1.6f), P(1.4f, 1.6f), P(1.4f, 5.4f) }, false, upper.transform, Vector3.zero, "Stairwell Railing"));

            // a porch on two columns carries the balcony; a terrace with a round corner in the yard
            Slab(ground, "Porch", 0.02f, P(2.2f, -2f), P(4.2f, -2f), P(4.2f, -0.12f), P(2.2f, -0.12f));
            Slab(ground, "Terrace", 0.02f, P(5.65f, 6.15f), P(10f, 6.15f), new PlanPoint(10f, 10f, 3f, 12), P(5.65f, 10f));
            foreach (float x in new[] { 2.45f, 3.95f })
            {
                var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, ground.transform, new Vector3(x, 0f, -1.75f));
                c.material = c.trimMaterial = c.capMaterial = M("Stone Trim");
            }
            Slab(upper, "Balcony", 0f, P(2.1f, -2.1f), P(4.3f, -2.1f), P(4.3f, -0.12f), P(2.1f, -0.12f));
            Paint(RailingOps.Create(new[] { P(2.2f, -0.2f), P(2.2f, -2f), P(4.2f, -2f), P(4.2f, -0.2f) }, false, upper.transform, Vector3.zero, "Balcony Railing"));

            BuilderSystem.RefreshAll();
            return b;
        }

        static Material M(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{library}/Materials/{name}.mat");

        static PlanPoint P(float x, float z) => new PlanPoint(x, z);

        static BuilderWall Wall(BuildingLevel level, float thickness, string front, string back, bool closed, params PlanPoint[] points)
        {
            var w = PartOps.CreateWall(points, closed, level.transform, thickness);
            w.frontMaterial = M(front);
            w.backMaterial = M(back);
            w.edgeMaterial = M("Stone Trim");
            w.jambMaterial = M("Painted Wall");
            return w;
        }

        /// <summary>A library window or door on the wall, at its own height.</summary>
        static void Open(BuilderWall w, string style, float x, float z)
        {
            var s = Library.Style(style, library);
            var go = new GameObject(style);
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(x, s.kind == OpeningKind.Door ? 0f : s.sillHeight, z);
            StyleOps.Apply(s, go.AddComponent<BuilderOpening>());
        }

        static void Slab(BuildingLevel level, string name, float top, params PlanPoint[] points)
        {
            var f = PartOps.CreateFloor(points, level.transform, name);
            f.autoThickness = false;
            f.thickness = 0.15f;
            f.topOffset = top;
            f.topMaterial = M("Floor Tiles 60");
            f.edgeMaterial = f.bottomMaterial = M("Stone Trim");
        }

        static void Paint(BuilderRailing r) => r.railMaterial = r.postMaterial = r.infillMaterial = M("Frame Anthracite");
    }
}
