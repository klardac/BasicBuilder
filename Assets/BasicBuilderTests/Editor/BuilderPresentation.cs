using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// Builds a showcase of every Basic Builder feature (one stage per feature, 100 m apart) and renders the pictures
    /// for the presentation slides into Logs/pres (run with -executeMethod BasicBuilder.Tests.BuilderPresentation.Render).
    /// </summary>
    public static class BuilderPresentation
    {
        const int W = 2200, H = 1200;
        const float Gap = 100f;
        static readonly List<GameObject> stages = new List<GameObject>();
        static readonly Dictionary<GameObject, List<GameObject>> wires = new Dictionary<GameObject, List<GameObject>>();
        static Material baseMat, lineMat, ghostMat;

        // materials
        static Material brick, plaster, plasterWarm, reveal, wood, tiles, stone, roofTiles, metal, glass, frame, leaf, concrete, ground, slate, terracotta;

        public static void Render()
        {
            Directory.CreateDirectory("Logs/pres");
            Setup();
            var hero = Hero(Stage(0));
            var walls = WallsAndFloors(Stage(1));
            var openings = Openings(Stage(2));
            Details(Stage(3));
            Columns(Stage(4));
            Stairs(Stage(5));
            Spiral(Stage(6));
            Roofs(Stage(7));
            Mouldings(Stage(8));
            Rooms(Stage(9));
            Stairwell(Stage(10));
            Cutters(Stage(11));
            CutTarget(Stage(12));
            Uvs(Stage(13));
            Joints(Stage(14));
            PaintedRooms(Stage(15));
            Ramps(Stage(16));
            Tiling(Stage(17));
            for (int i = 0; i < 3; i++) BuilderSystem.RefreshAll();
            foreach (var s in stages)
            {
                foreach (var c in s.GetComponentsInChildren<Component>())
                {
                    if (!(c is BuilderWall || c is BuilderFloor || c is BuilderCutTarget || c is BuilderRoof)) continue;
                    foreach (var m in BuilderSystem.Warnings(c)) Debug.LogWarning($"[Pres] {s.name}/{c.name}: {m}");
                }
                foreach (var kv in BuilderSystem.OpeningIssues) Debug.LogWarning($"[Pres] issue {EditorUtility.InstanceIDToObject(kv.Key)}: {kv.Value}");
                foreach (var c in s.GetComponentsInChildren<BuilderBooleanCutter>())
                    foreach (var (part, how) in BuilderSystem.ReportOf(c)) Debug.Log($"[Pres] {s.name}/{c.name}: {part.name} {how}");
                foreach (var t in s.GetComponentsInChildren<BuilderCutTarget>())
                    Debug.Log($"[Pres] cut target {t.name}: mesh {t.GetComponent<MeshFilter>().sharedMesh.name} tris {t.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3} openings {t.GetComponentsInChildren<BuilderOpening>().Length}");
            }
            foreach (var s in stages) AddWires(s);
            foreach (var s in stages) AddHandles(s);

            Shot(0, "cover", new Vector3(-8.5f, 5.2f, -11f), new Vector3(4.8f, 2.6f, 3f), 40f);
            Shot(0, "hero_side", new Vector3(16f, 3.5f, -7f), new Vector3(4f, 2.8f, 3f), 40f);
            // levels: the upper level lifted off
            var upper = hero.GetLevels()[1].transform;
            upper.localPosition += Vector3.up * 2.2f;
            Shot(0, "levels", new Vector3(-9f, 6f, -12f), new Vector3(4.5f, 3.6f, 3f), 40f);
            upper.localPosition -= Vector3.up * 2.2f;

            Shot(1, "walls", new Vector3(-2.5f, 7.5f, -5f), new Vector3(3.3f, 0.8f, 2.6f), 42f);
            Shot(1, "walls_wire", new Vector3(-2.5f, 7.5f, -5f), new Vector3(3.3f, 0.8f, 2.6f), 42f, true);
            Shot(1, "edit_walls", new Vector3(-2.5f, 7.5f, -5f), new Vector3(3.3f, 0.8f, 2.6f), 42f, false, false, false, true);
            Shot(7, "edit_roofs", new Vector3(13.2f, 6.2f, -5.5f), new Vector3(13.2f, 2.6f, 1.5f), 45f, false, false, false, true);
            Shot(2, "openings", new Vector3(-2.5f, 2.2f, -8.5f), new Vector3(5.7f, 1.4f, 0f), 42f);
            Shot(2, "openings_wire", new Vector3(-2.5f, 2.2f, -8.5f), new Vector3(5.7f, 1.4f, 0f), 42f, true);
            Shot(2, "quads_closeup", new Vector3(3.1f, 1.9f, -3.2f), new Vector3(4.6f, 1.6f, 0f), 45f, true);
            Shot(3, "details", new Vector3(0.9f, 1.8f, -4.6f), new Vector3(3.1f, 1.4f, 0f), 40f);
            Shot(4, "columns", new Vector3(3.4f, 1.6f, -6.5f), new Vector3(3.4f, 1.5f, 0f), 38f);
            Shot(4, "columns_wire", new Vector3(3.6f, 2.6f, -2.4f), new Vector3(3.2f, 2.5f, 0f), 40f, true);
            Shot(5, "stairs", new Vector3(-3f, 5.5f, -7.5f), new Vector3(5.5f, 1.2f, 2.2f), 42f);
            Shot(5, "railings", new Vector3(0.8f, 2.6f, -1.8f), new Vector3(4.3f, 1.4f, 2.2f), 45f);
            Shot(6, "spiral", new Vector3(-3.6f, 3.4f, -4.6f), new Vector3(0f, 1.6f, 0f), 45f);
            Shot(7, "roofs", new Vector3(10.6f, 8.5f, -15f), new Vector3(10.6f, 2.2f, 1.5f), 44f);
            Shot(7, "roofs_wire", new Vector3(10.6f, 8.5f, -15f), new Vector3(10.6f, 2.2f, 1.5f), 44f, true);
            Shot(8, "mouldings", new Vector3(1.2f, 1.6f, 3.2f), new Vector3(4.2f, 1.4f, 0.3f), 55f);
            Shot(9, "rooms", new Vector3(5f, 14f, -4f), new Vector3(5f, 0f, 3.3f), 42f);
            Shot(9, "joins_wire", new Vector3(6.9f, 8.5f, 0.6f), new Vector3(5.2f, 3f, 3.5f), 32f, true);
            Shot(10, "stairwell", new Vector3(-1.5f, 8f, -2.5f), new Vector3(3.5f, 3f, 3f), 42f);
            Shot(11, "cutter", new Vector3(4f, 2.6f, -9.5f), new Vector3(5f, 1.2f, 1.2f), 40f, false, true);
            Shot(11, "cutter_wire", new Vector3(4f, 2.6f, -9.5f), new Vector3(5f, 1.2f, 1.2f), 40f, true, true);
            Shot(11, "cutter_floor", new Vector3(3.5f, 5.2f, 8.5f), new Vector3(4f, 0f, 3f), 45f, true, true);
            Shot(12, "cut_target", new Vector3(-2f, 2.4f, -6.5f), new Vector3(2.5f, 1.5f, 0f), 42f, false, true);
            Shot(13, "uvs", new Vector3(0.2f, 2.2f, -5.2f), new Vector3(3.6f, 1.4f, 0.8f), 45f);
            Shot(14, "joints_wire", new Vector3(8f, 13f, -6f), new Vector3(8f, 0f, 1.5f), 40f, true);
            Shot(14, "joints", new Vector3(8f, 13f, -6f), new Vector3(8f, 0f, 1.5f), 40f);
            Shot(15, "painted_rooms", new Vector3(5f, 12f, -5f), new Vector3(5f, 0f, 3.5f), 45f);
            Shot(16, "ramps", new Vector3(-3f, 5f, -6f), new Vector3(5f, 0.3f, 3f), 45f);
            Shot(17, "tiling", new Vector3(4.2f, 6.5f, -3.5f), new Vector3(4.2f, 0f, 2f), 48f);
            Shot(11, "cutter_before", new Vector3(4f, 2.6f, -9.5f), new Vector3(5f, 1.2f, 1.2f), 40f, false, true, true);
            EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------------ stages

        static Building Hero(GameObject s)
        {
            var b = Building(s, 2);
            var g = b.GetLevels()[0];
            var u = b.GetLevels()[1];
            var loop = new[] { P(0, 0), P(9, 0), P(9, 6), P(0, 6) };
            var w0 = Wall(loop, true, g, 0.25f, brick, plaster);
            var w1 = Wall(loop, true, u, 0.25f, plasterWarm, plaster);
            Open(w0, new Vector3(4.5f, 0f, 0f), OpeningKind.Door, OpeningShape.Rectangle, 1.1f, 2.2f, true, false, true);
            Open(w0, new Vector3(1.9f, 0.9f, 0f), OpeningKind.Window, OpeningShape.Rectangle, 1.3f, 1.4f, true, true, true);
            Open(w0, new Vector3(7.1f, 0.9f, 0f), OpeningKind.Window, OpeningShape.Rectangle, 1.3f, 1.4f, true, true, true);
            Open(w0, new Vector3(0f, 0.8f, 3f), OpeningKind.Window, OpeningShape.Arch, 1.0f, 1.7f, true, true, true);
            Open(w0, new Vector3(9f, 1.3f, 2f), OpeningKind.Window, OpeningShape.Circle, 0.9f, 0.9f, true, false, true);
            Open(w0, new Vector3(9f, 0.9f, 4.3f), OpeningKind.Window, OpeningShape.Rectangle, 1.0f, 1.4f, true, true, true);
            foreach (float x in new[] { 1.9f, 4.5f, 7.1f }) Open(w1, new Vector3(x, 0.8f, 0f), OpeningKind.Window, OpeningShape.Rectangle, 1.1f, 1.5f, true, true, true);
            Open(w1, new Vector3(0f, 0.8f, 3f), OpeningKind.Window, OpeningShape.Arch, 1.0f, 1.7f, true, true, true);
            Open(w1, new Vector3(9f, 0.8f, 3f), OpeningKind.Window, OpeningShape.Rectangle, 1.1f, 1.5f, true, true, true);
            var cornice = MouldingOps.Add(w1, MouldingPreset.Cornice, MouldingSides.Both);
            cornice.material = frame;
            var course = MouldingOps.Add(w1, MouldingPreset.StringCourse, MouldingSides.Both);
            course.material = frame;
            BuilderSystem.RefreshAll();
            var roof = RoofOps.OnWall(w1);
            roof.type = RoofType.Hip;
            roof.pitch = 28f;
            roof.overhang = 0.45f;
            roof.roofMaterial = roofTiles; roof.edgeMaterial = frame; roof.undersideMaterial = plaster;
            RoomOps.AddFloors(g);
            RoomOps.AddFloors(u);
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>()) { f.topMaterial = wood; f.edgeMaterial = stone; f.bottomMaterial = plaster; }
            // a porch
            var porch = PartOps.CreateFloor(new[] { P(2.6f, -2.2f), P(6.4f, -2.2f), P(6.4f, -0.12f), P(2.6f, -0.12f) }, g.transform, "Porch");
            porch.topMaterial = tiles; porch.edgeMaterial = stone; porch.bottomMaterial = stone;
            porch.autoThickness = false; porch.thickness = 0.15f; porch.topOffset = 0.0f;
            foreach (float x in new[] { 2.9f, 6.1f })
            {
                var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, g.transform, new Vector3(x, 0f, -1.9f));
                c.material = stone; c.trimMaterial = stone; c.capMaterial = stone;
            }
            var canopy = PartOps.CreateFloor(new[] { P(2.5f, -2.3f), P(6.5f, -2.3f), P(6.5f, -0.12f), P(2.5f, -0.12f) }, u.transform, "Canopy");
            canopy.topMaterial = slate; canopy.edgeMaterial = frame; canopy.bottomMaterial = plaster;
            canopy.autoThickness = false; canopy.thickness = 0.2f;
            Ground(s, new Vector3(4.5f, 0f, 3f), 40f);
            return b;
        }

        static BuilderWall WallsAndFloors(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var w = Wall(new[] { P(0, 0), new PlanPoint(new Vector2(6, 0), 2f, 10), new PlanPoint(new Vector2(6, 5), 0.9f, 1), P(1.5f, 5), new PlanPoint(new Vector2(1.5f, 3), 0.6f, 6), P(3.5f, 3) },
                false, g, 0.25f, plaster, plasterWarm);
            var f = PartOps.CreateFloor(new[] { P(-1f, -1f), new PlanPoint(new Vector2(7.5f, -1f), 2.5f, 10), P(7.5f, 6.5f), new PlanPoint(new Vector2(-1f, 6.5f), 1.2f, 6) }, g.transform);
            f.topMaterial = wood; f.edgeMaterial = stone; f.bottomMaterial = stone;
            Ground(s, new Vector3(3f, -0.21f, 3f), 40f);
            return w;
        }

        static BuilderWall Openings(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var w = Wall(new[] { P(0, 0), P(11.4f, 0) }, false, g, 0.3f, plaster, plaster);
            w.jambMaterial = reveal;
            Open(w, new Vector3(1.3f, 0.9f, 0f), OpeningKind.Window, OpeningShape.Rectangle, 1.2f, 1.4f);
            Open(w, new Vector3(3.6f, 0.7f, 0f), OpeningKind.Window, OpeningShape.Arch, 1.1f, 1.8f);
            Open(w, new Vector3(5.8f, 1.1f, 0f), OpeningKind.Window, OpeningShape.Circle, 1.1f, 1.1f);
            Open(w, new Vector3(8.0f, 0f, 0f), OpeningKind.Door, OpeningShape.Rectangle, 1.0f, 2.2f);
            var n = Open(w, new Vector3(10.1f, 0.7f, 0f), OpeningKind.Niche, OpeningShape.Arch, 0.9f, 1.6f);
            n.nicheDepth = 0.15f;
            Ground(s, new Vector3(5.7f, 0f, 2f), 40f);
            return w;
        }

        static void Details(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var w = Wall(new[] { P(0, 0), P(6.5f, 0) }, false, g, 0.3f, brick, plaster);
            w.jambMaterial = plaster;
            var o = Open(w, new Vector3(1.9f, 0.9f, 0f), OpeningKind.Window, OpeningShape.Rectangle, 1.3f, 1.5f, true, true, true);
            o.trimWidth = 0.11f;
            o.GetComponent<BuilderOpeningModel>().rows = 2;
            var d = Open(w, new Vector3(4.5f, 0f, 0f), OpeningKind.Door, OpeningShape.Arch, 1.2f, 2.5f, true, false, true);
            d.trimWidth = 0.12f;
            Ground(s, new Vector3(3f, 0f, 2f), 30f);
        }

        static void Columns(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var c1 = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Pillar, g.transform, new Vector3(0.6f, 0f, 0f));
            var c2 = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, g.transform, new Vector3(2.5f, 0f, 0f));
            c2.entasis = 0.03f;
            var c3 = ColumnOps.Create(ColumnSection.Polygon, ColumnPreset.Classical, g.transform, new Vector3(4.4f, 0f, 0f));
            c3.sides = 8; c3.taper = 0.15f;
            var c4 = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Classical, g.transform, new Vector3(6.3f, 0f, 0f));
            c4.cornerRadius = 0.08f;
            foreach (var c in new[] { c1, c2, c3, c4 }) { c.material = stone; c.trimMaterial = stone; c.capMaterial = stone; }
            var f = PartOps.CreateFloor(new[] { P(-0.6f, -1.2f), P(7.5f, -1.2f), P(7.5f, 1.2f), P(-0.6f, 1.2f) }, g.transform);
            f.topMaterial = tiles; f.edgeMaterial = stone; f.bottomMaterial = stone;
            f.autoThickness = false; f.thickness = 0.15f;
            Ground(s, new Vector3(3.4f, -0.16f, 0f), 30f);
        }

        static void Stairs(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var st1 = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(0f, 0f, 0f));
            var st2 = StairOps.Create(StairPreset.LShape, g.transform, new Vector3(3.2f, 0f, 0f));
            var st3 = StairOps.Create(StairPreset.UShape, g.transform, new Vector3(7.6f, 0f, 0f));
            st3.style = StairStyle.Slab;
            foreach (var st in new[] { st1, st2, st3 })
            {
                st.stepMaterial = wood; st.sideMaterial = plaster; st.undersideMaterial = plaster;
                var r = RailingOps.ForStairs(st, RailingSide.Right);
                r.railMaterial = wood; r.postMaterial = metal; r.infillMaterial = metal;
            }
            var l = RailingOps.ForStairs(st2, RailingSide.Left);
            l.railMaterial = wood; l.postMaterial = metal; l.infillMaterial = metal; l.infill = RailingInfill.Bars;
            var panel = RailingOps.Create(new[] { P(8f, -1.2f), P(11f, -1.2f) }, false, g.transform, Vector3.zero);
            panel.infill = RailingInfill.Panel; panel.railMaterial = metal; panel.postMaterial = metal; panel.infillMaterial = glass;
            Ground(s, new Vector3(5f, 0f, 2f), 40f);
        }

        static void Spiral(GameObject s)
        {
            var b = Building(s, 1);
            var sp = StairOps.CreateSpiral(b.GetLevels()[0].transform, Vector3.zero);
            sp.stepMaterial = wood; sp.columnMaterial = metal; sp.railingMaterial = metal;
            Ground(s, Vector3.zero, 20f);
        }

        static void Roofs(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var types = new[] { RoofType.Flat, RoofType.Shed, RoofType.Gable, RoofType.Hip };
            for (int i = 0; i < 4; i++)
            {
                float x = i * 5.6f;
                var w = Wall(new[] { P(x, 0), P(x + 4f, 0), P(x + 4f, 3f), P(x, 3f) }, true, g, 0.2f, plasterWarm, plaster);
                w.autoHeight = false; w.height = 2.4f;
                BuilderSystem.Refresh(w, true);
                var r = RoofOps.OnWall(w);
                r.type = types[i];
                r.roofMaterial = i == 0 ? concrete : roofTiles; r.edgeMaterial = frame; r.undersideMaterial = plaster; r.gableMaterial = plasterWarm;
            }
            Ground(s, new Vector3(10f, 0f, 1.5f), 50f);
        }

        static void Mouldings(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var w = Wall(new[] { P(0, 0), P(6, 0), P(6, 5) }, false, g, 0.2f, plaster, plaster);
            Open(w, new Vector3(2.6f, 1.0f, 0f), OpeningKind.Window, OpeningShape.Rectangle, 1.1f, 1.4f, true, false, true).trimSides = TrimSides.Both;
            foreach (var p in new[] { MouldingPreset.Skirting, MouldingPreset.ChairRail, MouldingPreset.Cornice })
                MouldingOps.Add(w, p, MouldingSides.Both).material = frame;
            var f = PartOps.CreateFloor(new[] { P(-1, -1), P(7, -1), P(7, 6), P(-1, 6) }, g.transform);
            f.topMaterial = wood; f.edgeMaterial = wood; f.bottomMaterial = wood;
            Ground(s, new Vector3(3f, -0.21f, 3f), 30f);
        }

        static void Rooms(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            Wall(new[] { P(0, 0), P(10, 0), P(10, 7), P(0, 7) }, true, g, 0.25f, plasterWarm, plaster);
            var a = Wall(new[] { P(5, 0), P(5, 7) }, false, g, 0.15f, plaster, plaster);
            Wall(new[] { P(5, 3.5f), P(10, 3.5f) }, false, g, 0.15f, plaster, plaster);
            Open(a, new Vector3(5f, 0f, 1.6f), OpeningKind.Door, OpeningShape.Rectangle, 0.9f, 2.1f);
            RoomOps.AddFloors(g);
            var mats = new[] { wood, tiles, slate };
            int i = 0;
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>()) { f.topMaterial = mats[i++ % mats.Length]; f.edgeMaterial = stone; f.bottomMaterial = stone; }
            Ground(s, new Vector3(5f, -0.21f, 3.5f), 40f);
        }

        static void Stairwell(GameObject s)
        {
            var b = Building(s, 2);
            var g = b.GetLevels()[0];
            var u = b.GetLevels()[1];
            var f0 = PartOps.CreateFloor(new[] { P(-1, -1), P(8, -1), P(8, 7), P(-1, 7) }, g.transform);
            f0.topMaterial = tiles; f0.edgeMaterial = stone; f0.bottomMaterial = stone;
            var f1 = PartOps.CreateFloor(new[] { P(0, 0), P(7, 0), P(7, 6), P(0, 6) }, u.transform);
            f1.topMaterial = wood; f1.edgeMaterial = stone; f1.bottomMaterial = plaster;
            var st = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(1.2f, 0f, 0.6f));
            st.stepMaterial = wood; st.sideMaterial = plaster; st.undersideMaterial = plaster;
            var hole = PartOps.AddFloorHole(f1);
            hole.transform.localPosition = new Vector3(5.2f, 0f, 1.3f);
            hole.width = 1.6f; hole.depth = 0.9f; hole.cornerRadius = 0.3f; hole.cornerSegments = 4;
            var sp = StairOps.CreateSpiral(g.transform, new Vector3(5f, 0f, 4f));
            sp.stepMaterial = wood; sp.columnMaterial = metal; sp.railingMaterial = metal; sp.radius = 0.7f;
            Ground(s, new Vector3(3.5f, -0.21f, 3f), 40f);
        }

        static void Cutters(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var w = Wall(new[] { P(0, 0), P(10, 0) }, false, g, 0.3f, brick, plaster);
            w.jambMaterial = plaster;
            var f = PartOps.CreateFloor(new[] { P(0, 0.15f), P(10, 0.15f), P(10, 5.5f), P(0, 5.5f) }, g.transform);
            f.topMaterial = wood; f.edgeMaterial = stone; f.bottomMaterial = stone;
            Vector3 o = s.transform.position;
            Cutter(s, PrimitiveType.Cube, o + new Vector3(1.2f, 1.5f, 0f), new Vector3(1f, 1.4f, 1f), Vector3.zero);
            Cutter(s, PrimitiveType.Cube, o + new Vector3(3f, 1.6f, 0f), new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 0f, 45f));
            Cutter(s, PrimitiveType.Cylinder, o + new Vector3(4.8f, 1.6f, 0f), new Vector3(1f, 0.5f, 1f), new Vector3(90f, 0f, 0f));
            Cutter(s, PrimitiveType.Cube, o + new Vector3(6.5f, 1.4f, -0.25f), new Vector3(1f, 1.6f, 0.4f), Vector3.zero);
            Cutter(s, PrimitiveType.Sphere, o + new Vector3(8.4f, 1.6f, -0.15f), Vector3.one * 1.15f, Vector3.zero);
            Cutter(s, PrimitiveType.Cylinder, o + new Vector3(3.5f, 0f, 3f), new Vector3(1.4f, 0.6f, 1.4f), Vector3.zero);
            Cutter(s, PrimitiveType.Cube, o + new Vector3(6.5f, 0f, 3.3f), new Vector3(1.2f, 1.2f, 1.2f), new Vector3(0f, 30f, 0f));
            Ground(s, new Vector3(5f, -0.21f, 3f), 40f);
        }

        static void CutTarget(GameObject s)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Imported Wall";
            go.transform.SetParent(s.transform, false);
            go.transform.localPosition = new Vector3(2.5f, 1.5f, 0f);
            go.transform.localScale = new Vector3(5f, 3f, 0.4f);
            go.GetComponent<MeshRenderer>().sharedMaterial = concrete;
            var o = OpeningOps.AddToMesh(go);
            // the opening lives in the scaled mesh's space: sizes in metres divided by the scale
            o.width = 1.1f / 5f; o.height = 1.5f / 3f;
            o.transform.position = s.transform.position + new Vector3(1.3f, 0.8f, 0f);
            Cutter(s, PrimitiveType.Sphere, s.transform.position + new Vector3(3.6f, 1.6f, -0.2f), Vector3.one * 1.1f, Vector3.zero);
            Ground(s, new Vector3(2.5f, 0f, 1f), 30f);
        }

        static void Joints(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            // an L of a thick and a thin wall
            Wall(new[] { P(0, 0), P(4, 0) }, false, g, 0.45f, plaster, plaster);
            Wall(new[] { P(4, 0), P(4, 3.5f) }, false, g, 0.2f, plasterWarm, plasterWarm);
            // a Y
            var y0 = new Vector2(8f, 1.5f);
            foreach (var d in new[] { new Vector2(1, 0), new Vector2(-0.5f, 0.866f), new Vector2(-0.5f, -0.866f) })
                Wall(new[] { new PlanPoint(y0), new PlanPoint(y0 + d * 2f) }, false, g, 0.3f, plaster, plaster);
            // an X of two thicknesses
            var x0 = new Vector2(13.5f, 1.5f);
            int i = 0;
            foreach (var d in new[] { new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, 0), new Vector2(0, -1) })
                Wall(new[] { new PlanPoint(x0), new PlanPoint(x0 + d * 1.8f) }, false, g, i++ % 2 == 0 ? 0.4f : 0.2f, plasterWarm, plasterWarm);
            foreach (var w in s.GetComponentsInChildren<BuilderWall>()) { w.autoHeight = false; w.height = 1.2f; }
            Ground(s, new Vector3(8f, 0f, 1.5f), 40f);
        }

        static void PaintedRooms(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            Wall(new[] { P(0, 0), P(10, 0), P(10, 7), P(0, 7) }, true, g, 0.25f, plaster, plaster);
            Wall(new[] { P(5, 0), P(5, 7) }, false, g, 0.15f, plaster, plaster);
            Wall(new[] { P(5, 3.5f), P(10, 3.5f) }, false, g, 0.15f, plaster, plaster);
            RoomOps.AddFloors(g);
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>()) { f.topMaterial = wood; f.edgeMaterial = stone; f.bottomMaterial = stone; }
            BuilderSystem.RefreshAll();
            RoomOps.PaintRoom(g, new Vector2(2.5f, 3.5f), Mat("Sage", null, new Color(0.62f, 0.72f, 0.6f), 0.1f));
            RoomOps.PaintRoom(g, new Vector2(7.5f, 1.7f), Mat("Terracotta", null, new Color(0.82f, 0.52f, 0.4f), 0.1f));
            RoomOps.PaintRoom(g, new Vector2(7.5f, 5.2f), Mat("Blue Gray", null, new Color(0.55f, 0.63f, 0.74f), 0.1f));
            Ground(s, new Vector3(5f, -0.21f, 3.5f), 40f);
        }

        static void Ramps(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            foreach (var (preset, x) in new[] { (StairPreset.Straight, 0f), (StairPreset.LShape, 4.5f) })
            {
                var st = StairOps.Create(preset, g.transform, new Vector3(x, 0f, 0f));
                st.style = StairStyle.Ramp;
                st.autoRise = false; st.rise = 0.6f; st.width = 1.4f;
                var lay = StairMesher.Plan(BuilderSystem.Describe(st));
                st.going = lay.riser * 12f; // 1:12
                st.stepMaterial = concrete; st.sideMaterial = concrete; st.undersideMaterial = concrete;
                BuilderSystem.Refresh(st, true);
                var r = RailingOps.ForStairs(st, RailingSide.Right);
                r.railMaterial = metal; r.postMaterial = metal; r.infillMaterial = metal; r.infill = RailingInfill.Bars;
            }
            Ground(s, new Vector3(5f, 0f, 3f), 40f);
        }

        static void Tiling(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            for (int i = 0; i < 2; i++)
            {
                float x = i * 4.4f;
                var f = PartOps.CreateFloor(new[] { P(x, 0), P(x + 4f, 0), P(x + 4f, 4f), P(x, 4f) }, g.transform);
                f.topMaterial = wood; f.edgeMaterial = stone; f.bottomMaterial = stone;
                f.autoThickness = false; f.thickness = 0.12f;
                if (i == 1)
                {
                    var uv = f.gameObject.AddComponent<BuilderUv>();
                    uv.rotation = 90f; uv.scale = new Vector2(1.5f, 1.5f);
                }
            }
            Ground(s, new Vector3(4.2f, -0.13f, 2f), 30f);
        }

        static void Uvs(GameObject s)
        {
            var b = Building(s, 1);
            var g = b.GetLevels()[0];
            var w = Wall(new[] { P(0, 0), new PlanPoint(new Vector2(5, 0), 1.2f, 10), P(5, 4) }, false, g, 0.35f, brick, brick);
            w.edgeMaterial = brick; w.jambMaterial = brick;
            Open(w, new Vector3(2.4f, 0.9f, 0f), OpeningKind.Window, OpeningShape.Arch, 1.0f, 1.6f);
            Open(w, new Vector3(5f, 1.2f, 2.6f), OpeningKind.Window, OpeningShape.Circle, 0.9f, 0.9f);
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, g.transform, new Vector3(3.2f, 0f, 1.8f));
            c.material = tiles; c.trimMaterial = tiles; c.capMaterial = tiles;
            Ground(s, new Vector3(3f, 0f, 2f), 30f);
        }

        // ------------------------------------------------------------------ helpers

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        static GameObject Stage(int i)
        {
            var s = new GameObject("Stage " + i);
            s.transform.position = new Vector3(i * Gap, 0f, 0f);
            stages.Add(s);
            return s;
        }

        static Building Building(GameObject stage, int levels)
        {
            var b = LevelOps.CreateBuilding(stage.name + " Building", stage.transform.position, stage.transform);
            var g = b.GetLevels()[0];
            g.height = 3f; g.slabThickness = 0.2f;
            for (int i = 1; i < levels; i++) LevelOps.AddLevel(b, true).height = 3f;
            LevelOps.Restack(b);
            return b;
        }

        static BuilderWall Wall(PlanPoint[] pts, bool closed, BuildingLevel l, float t, Material front, Material back)
        {
            var w = PartOps.CreateWall(pts, closed, l.transform, t);
            w.frontMaterial = front; w.backMaterial = back; w.edgeMaterial = plaster; w.jambMaterial = plaster;
            return w;
        }

        static BuilderOpening Open(BuilderWall w, Vector3 local, OpeningKind kind, OpeningShape shape, float width, float height,
            bool trim = false, bool sill = false, bool model = false)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = local;
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind; o.shape = shape; o.width = width; o.height = height;
            o.trim = trim; o.sill = sill; o.trimMaterial = frame;
            BuilderSystem.Refresh(w, true);
            if (model)
            {
                var m = OpeningOps.AddModel(o);
                m.frameMaterial = frame; m.glassMaterial = glass; m.leafMaterial = leaf;
            }
            return o;
        }

        static void Cutter(GameObject s, PrimitiveType shape, Vector3 p, Vector3 scale, Vector3 euler)
        {
            var go = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Cutter " + shape;
            go.transform.SetParent(s.transform, true);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(euler));
            go.transform.localScale = scale;
            go.AddComponent<BuilderBooleanCutter>();
        }

        static void Ground(GameObject s, Vector3 centre, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = "Ground";
            go.transform.SetParent(s.transform, false);
            go.transform.localPosition = centre + Vector3.down * 0.005f;
            go.transform.localScale = Vector3.one * size / 10f;
            go.GetComponent<MeshRenderer>().sharedMaterial = ground;
        }

        // ------------------------------------------------------------------ look

        static void Setup()
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseMat = probe.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(probe);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.66f, 0.74f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.3f, 0.28f);

            brick = Mat("Brick", Bricks(), Color.white, 0.1f);
            plaster = Mat("Plaster", Noise(new Color(0.9f, 0.89f, 0.86f), 0.035f), Color.white, 0.05f);
            plasterWarm = Mat("Plaster Warm", Noise(new Color(0.93f, 0.85f, 0.72f), 0.04f), Color.white, 0.05f);
            reveal = Mat("Reveal", Noise(new Color(0.78f, 0.77f, 0.75f), 0.03f), Color.white, 0.05f);
            wood = Mat("Wood", Planks(), Color.white, 0.25f);
            tiles = Mat("Tiles", Tiles(new Color(0.78f, 0.76f, 0.72f)), Color.white, 0.3f);
            slate = Mat("Slate", Tiles(new Color(0.38f, 0.4f, 0.44f)), Color.white, 0.3f);
            stone = Mat("Stone", Noise(new Color(0.86f, 0.83f, 0.76f), 0.05f), Color.white, 0.15f);
            roofTiles = Mat("Roof Tiles", RoofTiles(), Color.white, 0.2f);
            concrete = Mat("Concrete", Noise(new Color(0.66f, 0.66f, 0.65f), 0.06f), Color.white, 0.1f);
            metal = Mat("Metal", null, new Color(0.18f, 0.19f, 0.2f), 0.55f);
            glass = Mat("Glass", null, new Color(0.55f, 0.68f, 0.76f), 0.92f);
            frame = Mat("Frame", null, new Color(0.95f, 0.95f, 0.93f), 0.35f);
            leaf = Mat("Leaf", Planks(0.55f), Color.white, 0.3f);
            ground = Mat("Ground", null, new Color(0.47f, 0.5f, 0.45f), 0.0f);
            terracotta = roofTiles;

            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            lineMat = new Material(unlit);
            SetColor(lineMat, new Color(0.08f, 0.09f, 0.1f));
            ghostMat = new Material(unlit);
            SetColor(ghostMat, new Color(1f, 0.5f, 0.1f));
        }

        static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        static Material Mat(string name, Texture2D tex, Color tint, float smooth)
        {
            var m = new Material(baseMat) { name = name };
            m.mainTexture = tex;
            SetColor(m, tint);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            return m;
        }

        // ------------------------------------------------------------------ textures (512 px = 1 m)

        const int T = 512;

        static float Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        static float Fbm(float x, float y) =>
            Mathf.PerlinNoise(x, y) * 0.6f + Mathf.PerlinNoise(x * 2.1f + 5f, y * 2.1f + 3f) * 0.3f + Mathf.PerlinNoise(x * 4.3f + 9f, y * 4.3f + 1f) * 0.1f;

        /// <summary>Tileable noise: the four wrapped copies blended.</summary>
        static float TileNoise(int x, int y, float scale)
        {
            float u = (float)x / T, v = (float)y / T;
            float a = Fbm(u * scale, v * scale), b = Fbm((u - 1f) * scale, v * scale);
            float c = Fbm(u * scale, (v - 1f) * scale), d = Fbm((u - 1f) * scale, (v - 1f) * scale);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        static Texture2D Make(System.Func<int, int, Color> f)
        {
            var t = new Texture2D(T, T, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var px = new Color[T * T];
            for (int y = 0; y < T; y++) for (int x = 0; x < T; x++) px[y * T + x] = f(x, y);
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        static Texture2D Noise(Color c, float amount) => Make((x, y) =>
        {
            float n = TileNoise(x, y, 6f) - 0.5f, fine = Hash(x, y) - 0.5f;
            return c * (1f + n * amount * 2f + fine * amount * 0.5f);
        });

        static Texture2D Bricks() => Make((x, y) =>
        {
            const int courses = 13, perRow = 4;
            float fy = y * courses / (float)T;
            int row = Mathf.FloorToInt(fy);
            float fx = x * perRow / (float)T + (row % 2) * 0.5f;
            int col = Mathf.FloorToInt(fx);
            float bx = fx - col, by = fy - row;
            bool mortar = by < 0.09f || bx < 0.022f;
            float n = TileNoise(x, y, 10f) - 0.5f;
            if (mortar) return new Color(0.66f, 0.64f, 0.6f) * (1f + n * 0.1f);
            float h = Hash(col % perRow, row);
            var c = Color.Lerp(new Color(0.62f, 0.3f, 0.22f), new Color(0.74f, 0.42f, 0.3f), h);
            if (Hash(col % perRow + 7, row + 3) > 0.85f) c = Color.Lerp(c, new Color(0.45f, 0.25f, 0.2f), 0.5f);
            return c * (1f + n * 0.25f + (Hash(x, y) - 0.5f) * 0.06f);
        });

        static Texture2D Planks(float dark = 1f) => Make((x, y) =>
        {
            const int boards = 5;
            float fy = y * boards / (float)T;
            int row = Mathf.FloorToInt(fy);
            float by = fy - row;
            float fx = (float)x / T + Hash(row, 1) ;
            int piece = Mathf.FloorToInt(fx);
            float bx = fx - piece;
            bool seam = by < 0.03f || bx < 0.006f;
            float h = Hash(row, piece % 1 + 11);
            var c = Color.Lerp(new Color(0.55f, 0.37f, 0.22f), new Color(0.72f, 0.52f, 0.32f), h) * dark;
            float grain = Mathf.Sin((by * 18f + Mathf.PerlinNoise(x * 0.01f, row * 3.1f) * 6f) * Mathf.PI) * 0.06f;
            if (seam) c *= 0.55f;
            return c * (1f + grain + (Hash(x, y) - 0.5f) * 0.04f);
        });

        static Texture2D Tiles(Color baseColor) => Make((x, y) =>
        {
            const int n = 2;
            float fx = x * n / (float)T, fy = y * n / (float)T;
            int cx = Mathf.FloorToInt(fx), cy = Mathf.FloorToInt(fy);
            float bx = fx - cx, by = fy - cy;
            bool grout = bx < 0.012f || by < 0.012f || bx > 0.988f || by > 0.988f;
            if (grout) return baseColor * 0.62f;
            float h = Hash(cx, cy) - 0.5f;
            return baseColor * (1f + h * 0.12f + (TileNoise(x, y, 8f) - 0.5f) * 0.12f);
        });

        static Texture2D RoofTiles() => Make((x, y) =>
        {
            const int rows = 4, perRow = 5;
            float fy = y * rows / (float)T;
            int row = Mathf.FloorToInt(fy);
            float by = fy - row;
            float fx = x * perRow / (float)T + (row % 2) * 0.5f;
            int col = Mathf.FloorToInt(fx);
            float bx = fx - col;
            float h = Hash(col % perRow, row);
            var c = Color.Lerp(new Color(0.46f, 0.2f, 0.14f), new Color(0.58f, 0.27f, 0.18f), h);
            float shade = Mathf.Lerp(0.7f, 1.08f, Mathf.SmoothStep(0f, 1f, by));
            float edge = Mathf.Min(bx, 1f - bx) < 0.025f ? 0.6f : 1f;
            return c * shade * edge * (1f + (TileNoise(x, y, 12f) - 0.5f) * 0.15f);
        });

        // ------------------------------------------------------------------ wires and shots

        static void AddWires(GameObject stage)
        {
            var list = new List<GameObject>();
            foreach (var mf in stage.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || mf.name == "Ground") continue;
                bool cutter = mf.GetComponent<BuilderBooleanCutter>() != null;
                var w = Wire(mf, cutter ? ghostMat : lineMat, cutter ? 0f : 0.002f);
                w.SetActive(false);
                if (cutter) w.name = "~ghost";
                list.Add(w);
            }
            wires[stage] = list;
        }

        internal static GameObject Wire(MeshFilter mf, Material mat, float lift)
        {
            var src = mf.sharedMesh;
            var v = src.vertices; var n = src.normals;
            if (n == null || n.Length != v.Length) n = new Vector3[v.Length];
            var lv = new List<Vector3>();
            var li = new List<int>();
            void Line(int a, int b)
            {
                li.Add(lv.Count); lv.Add(v[a] + n[a] * lift);
                li.Add(lv.Count); lv.Add(v[b] + n[b] * lift);
            }
            bool Same(int a, int b) => (v[a] - v[b]).sqrMagnitude < 1e-10f;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var t = src.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    int shared = -1;
                    if (i + 5 < t.Length)
                    {
                        Vector3 na = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                        Vector3 nb = Vector3.Cross(v[t[i + 4]] - v[t[i + 3]], v[t[i + 5]] - v[t[i + 3]]).normalized;
                        if (Vector3.Dot(na, nb) > 0.999f)
                            for (int e = 0; e < 3 && shared < 0; e++)
                            {
                                int a = t[i + e], b = t[i + (e + 1) % 3];
                                for (int f = 0; f < 3; f++)
                                    if (Same(a, t[i + 3 + (f + 1) % 3]) && Same(b, t[i + 3 + f])) { shared = e * 3 + f; break; }
                            }
                    }
                    if (shared >= 0)
                    {
                        int e = shared / 3, f = shared % 3;
                        for (int k = 0; k < 3; k++) if (k != e) Line(t[i + k], t[i + (k + 1) % 3]);
                        for (int k = 0; k < 3; k++) if (k != f) Line(t[i + 3 + k], t[i + 3 + (k + 1) % 3]);
                        i += 3;
                    }
                    else { Line(t[i], t[i + 1]); Line(t[i + 1], t[i + 2]); Line(t[i + 2], t[i]); }
                }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(lv);
            m.SetIndices(li, MeshTopology.Lines, 0);
            var go = new GameObject(mf.name + " Wire");
            go.transform.SetParent(mf.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static readonly Dictionary<GameObject, GameObject> handles = new Dictionary<GameObject, GameObject>();

        /// <summary>The Scene view's editing handles, drawn as markers: corners (orange) and edge middles (white).</summary>
        static void AddHandles(GameObject stage)
        {
            var root = new GameObject("~handles");
            root.transform.SetParent(stage.transform, false);
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var corner = new Material(unlit); SetColor(corner, new Color(1f, 0.5f, 0.12f));
            var middle = new Material(unlit); SetColor(middle, new Color(0.95f, 0.95f, 0.95f));
            void Marker(Vector3 p, bool isCorner)
            {
                var m = GameObject.CreatePrimitive(isCorner ? PrimitiveType.Sphere : PrimitiveType.Cube);
                Object.DestroyImmediate(m.GetComponent<Collider>());
                m.transform.SetParent(root.transform, false);
                m.transform.position = p;
                m.transform.localScale = Vector3.one * (isCorner ? 0.28f : 0.18f);
                m.GetComponent<MeshRenderer>().sharedMaterial = isCorner ? corner : middle;
            }
            void Outline(Transform t, List<PlanPoint> pts, bool closed, float y)
            {
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 a = t.TransformPoint(new Vector3(pts[i].position.x, y, pts[i].position.y));
                    Marker(a, true);
                    if (i + 1 < pts.Count || closed)
                    {
                        var q = pts[(i + 1) % pts.Count].position;
                        Marker((a + t.TransformPoint(new Vector3(q.x, y, q.y))) * 0.5f, false);
                    }
                }
            }
            foreach (var w in stage.GetComponentsInChildren<BuilderWall>()) Outline(w.transform, w.points, w.closed, BuilderSystem.Describe(w).Top + 0.05f);
            foreach (var f in stage.GetComponentsInChildren<BuilderFloor>()) Outline(f.transform, f.points, true, f.topOffset + 0.05f);
            foreach (var r in stage.GetComponentsInChildren<BuilderRoof>()) Outline(r.transform, r.points, true, 0.05f);
            root.SetActive(false);
            handles[stage] = root;
        }

        static void Shot(int stage, string name, Vector3 pos, Vector3 target, float fov, bool wire = false, bool ghosts = false, bool uncut = false, bool showHandles = false)
        {
            for (int i = 0; i < stages.Count; i++) stages[i].SetActive(i == stage);
            var s = stages[stage];
            BuilderSystem.RefreshAll();
            foreach (var w in wires[s]) w.SetActive(w.name == "~ghost" ? ghosts : wire);
            // "before": the cutters' parts as they were (the cutters off for a moment)
            var cutters = s.GetComponentsInChildren<BuilderBooleanCutter>();
            if (uncut)
            {
                foreach (var c in cutters) c.enabled = false;
                BuilderSystem.RefreshAll();
            }
            handles[s].SetActive(showHandles);
            var go = new GameObject("Presentation Camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = s.transform.position + pos;
            cam.transform.LookAt(s.transform.position + target);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.36f, 0.4f, 0.46f);
            cam.allowMSAA = true;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes($"Logs/pres/{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            if (uncut)
            {
                foreach (var c in cutters) c.enabled = true;
                BuilderSystem.RefreshAll();
            }
            foreach (var w in wires[s]) w.SetActive(false);
        }
    }
}
