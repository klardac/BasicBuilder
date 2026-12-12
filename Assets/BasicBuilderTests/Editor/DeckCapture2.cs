using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    /// <summary>The deck's pictures of what came after 2.11: houses, rooms, themes, roof parts, handles, mesh checks, mirror, arrays, history.</summary>
    public static partial class DeckCapture
    {
        static bool hadBackups;

        /// <summary>A whole building made elsewhere, moved onto a stage (its ground stays).</summary>
        static void Onto(string stage, GameObject building, Vector3 at)
        {
            building.transform.SetParent(stages[stage].transform, false);
            building.transform.localPosition = at;
        }

        static void NewStages()
        {
            hadBackups = AssetDatabase.IsValidFolder(HistoryOps.Root);
            // a house: two storeys, rooms, stairs, one roof
            {
                var s = Stage("house");
                Object.DestroyImmediate(s.gameObject);
                var h = HouseOps.Create(Vector3.zero, 11f, 9f, 2, 0.2f, Library.Theme("Brick"), HouseSide.MinusZ);
                Onto("house", h.gameObject, new Vector3(5.5f, 0f, 4.5f));
                shown["house"] = h;
            }
            // the three themes
            {
                var s = Stage("themes");
                Object.DestroyImmediate(s.gameObject);
                var names = new[] { "Brick", "Modern", "Rustic" };
                for (int i = 0; i < 3; i++)
                {
                    var h = HouseOps.Create(Vector3.zero, 7.5f, 6.5f, 1, 0.2f, Library.Theme(names[i]), HouseSide.MinusZ);
                    h.name = names[i];
                    Onto("themes", h.gameObject, new Vector3(3.75f + i * 9.5f, 0f, 3.25f));
                }
            }
            // rooms that meet: one shares a wall, one overlaps and is cut, one roof over all
            {
                var b = Stage("rooms");
                b.theme = Library.Theme("Brick");
                var g = b.GetLevels()[0];
                g.height = 2.8f; LevelOps.Restack(b);
                var a = RoomLayout.Create(g.transform, new Vector3(2.3f, 0f, 2f), Quaternion.identity, 4f, 3.5f, 0.2f, true, "Living Room");
                var r2 = RoomLayout.Create(g.transform, new Vector3(6.1f, 0f, 1.6f), Quaternion.identity, 3.2f, 2.7f, 0.2f, true, "Kitchen");
                var r3 = RoomLayout.Create(g.transform, new Vector3(1.8f, 0f, 4.9f), Quaternion.identity, 3.4f, 3f, 0.2f, true, "Bedroom");
                Open(a.GetComponentInChildren<BuilderWall>(), "Casement Window", 0f, -1.85f);
                Open(r2.GetComponentInChildren<BuilderWall>(), "Oak Front Door", 0f, -1.45f);
                foreach (var rf in a.GetComponentsInChildren<BuilderRoof>()) { rf.pitch = 32f; rf.overhang = 0.3f; rf.gutters = true; }
                shown["rooms"] = r3;
            }
            // roof parts on a gable, and an L roof with hips
            {
                var b = Stage("roofparts");
                var g = b.GetLevels()[0];
                g.height = 2.6f; LevelOps.Restack(b);
                var w = Wall(g, 0.25f, "Red Brick", "Drywall", true, P(0, 0), P(7, 0), P(7, 5), P(0, 5));
                Open(w, "Oak Front Door", 3.5f, 0f);
                var r = RoofOps.OnWall(w);
                r.pitch = 35f; r.overhang = 0.4f; r.gutters = r.ridgeTiles = true;
                r.roofMaterial = M("Clay Roof Tiles"); r.edgeMaterial = M("Frame White"); r.undersideMaterial = M("Painted Wall"); r.gableMaterial = M("Red Brick"); r.gutterMaterial = M("Frame Anthracite");
                var win = RoofOps.AddWindow(r, new Vector2(1.6f, 3.9f)); win.frameMaterial = M("Frame Anthracite"); win.glassMaterial = M("Glass");
                var ch = RoofOps.AddChimney(r, new Vector2(5.9f, 3.6f)); ch.material = M("Red Brick"); ch.capMaterial = M("Stone Trim");
                foreach (var (kind, x) in new[] { (SolarKind.Panels, 2.2f), (SolarKind.WaterHeater, 5.3f) })
                {
                    var so = RoofOps.AddSolar(r, kind, new Vector2(x, 1.1f));
                    so.panelMaterial = M("Solar Cells"); so.frameMaterial = M("Frame Anthracite"); so.tankMaterial = M("Frame White");
                    if (kind == SolarKind.Panels) shown["solar"] = so;
                }
                var l = Wall(g, 0.25f, "Painted Cream", "Drywall", true, P(9, 0), P(15, 0), P(15, 3.5f), P(12, 3.5f), P(12, 7), P(9, 7));
                Open(l, "Shuttered Window", 10.5f, 0f);
                Open(l, "Shuttered Window", 13.5f, 0f);
                var lr = RoofOps.OnWall(l);
                lr.type = RoofType.Hip; lr.pitch = 30f; lr.overhang = 0.4f; lr.gutters = lr.ridgeTiles = true;
                lr.roofMaterial = M("Slate Roof"); lr.edgeMaterial = M("Frame White"); lr.undersideMaterial = M("Painted Wall"); lr.gutterMaterial = M("Frame White");
            }
            // parts with their move squares and size cubes
            {
                var b = Stage("handles");
                var g = b.GetLevels()[0];
                var f = Floor(g, "Oak Planks", P(0, 0), P(5, 0), P(5, 4), P(0, 4));
                var hole = PartOps.AddFloorHole(f);
                hole.transform.localPosition = new Vector3(3.6f, 0f, 2.6f);
                hole.width = 1.4f; hole.depth = 1.1f;
                var rug = PartOps.AddRug(f, new Vector2(1.6f, 1.7f));
                rug.material = M("Wool Rug"); rug.borderMaterial = M("Red Rug");
                shown["h_hole"] = hole;
                shown["h_column"] = Column(g, ColumnSection.Round, ColumnPreset.Classical, 7f, 1f);
                var st = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(9.5f, 0f, 0f));
                st.style = StairStyle.Slab; st.stepMaterial = M("Oak Planks"); st.sideMaterial = st.undersideMaterial = M("Painted Wall");
                shown["h_stairs"] = st;
                var roof = RoofOps.Create(new[] { P(13, 0), P(17, 0), P(17, 3), P(13, 3) }, g.transform, new Vector3(0f, 3f, 0f), "Canopy");
                roof.pitch = 25f; roof.roofMaterial = M("Standing Seam"); roof.edgeMaterial = M("Frame Anthracite"); roof.undersideMaterial = M("Oak Planks"); roof.fillGables = false;
                foreach (var (x, z) in new[] { (13.2f, 0.2f), (16.8f, 0.2f), (13.2f, 2.8f), (16.8f, 2.8f) }) Column(g, ColumnSection.Rectangle, ColumnPreset.Plain, x, z, "Frame Anthracite").width = 0.15f;
                shown["h_roof"] = roof;
            }
            // a mesh with a hole, faces turned inside out and a badly shared edge
            {
                var s = Stage("checks");
                var mb = new MeshBuilder();
                Shapes.Prism(mb, new List<Node2> { Node2.Hard(0, 0), Node2.Hard(4, 0), Node2.Hard(4, 0.3f), Node2.Hard(0, 0.3f) }, 0f, 2.6f);
                var m = mb.ToMesh("Broken", null, false);
                var t = m.triangles.ToList();
                (t[0], t[1]) = (t[1], t[0]);   // one face inside out
                t.RemoveRange(6, 3);           // a hole
                m.triangles = t.ToArray();
                var go = new GameObject("Imported Wall");
                go.transform.SetParent(s.transform, false);
                go.transform.localPosition = new Vector3(1f, 0f, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterial = M("Painted Cream");
                shown["checks"] = go.transform;
            }
            // a wing and its mirror image
            {
                var b = Stage("mirror");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.25f, "Buff Brick", "Drywall", true, P(0, 0), P(4, 0), P(4, 3.5f), P(0, 3.5f));
                Open(w, "Georgian Window", 1.2f, 0f);
                Open(w, "Oak Front Door", 3f, 0f);
                var c = Column(g, ColumnSection.Round, ColumnPreset.Classical, 3.2f, -1.2f);
                foreach (var go in MirrorOps.Mirror(new[] { w.gameObject, c.gameObject }, b.transform.TransformPoint(new Vector3(5f, 0f, 0f)), b.transform.right, true)) { }
                shown["mirror"] = w;
            }
            // arrays: a facade grid, a row of columns, a wall filled between its margins
            {
                var b = Stage("array");
                var g = b.GetLevels()[0];
                g.height = 6.4f; LevelOps.Restack(b);
                var w = Wall(g, 0.3f, "Buff Brick", "Drywall", false, P(0, 0), P(12, 0));
                var o = Open(w, "Casement Window", 1.4f, 0f);
                var a = o.gameObject.AddComponent<BuilderArray>();
                a.mode = ArrayMode.Grid; a.count = 5; a.countB = 2; a.axisB = ArrayAxis.Y; a.spacing = 2.3f; a.spacingB = 3.1f;
                shown["array"] = a;
                var col = Column(g, ColumnSection.Round, ColumnPreset.Classical, 0.6f, -2.2f);
                var ca = col.gameObject.AddComponent<BuilderArray>();
                ca.count = 6; ca.spacing = 2.15f;
                var f = Wall(g, 0.3f, "Painted Sage", "Drywall", false, P(14, 0), P(22, 0));
                f.autoHeight = false; f.height = 3f;
                var fo = Open(f, "Georgian Window", 15f, 0f);
                var fa = fo.gameObject.AddComponent<BuilderArray>();
                fa.mode = ArrayMode.FillWall; fa.count = 4;
                ArrayOps.UpdateAll();
            }
            // a small building, baked: its backup is in the history
            {
                var b = Stage("history");
                Wall(b.GetLevels()[0], 0.25f, "Red Brick", "Drywall", true, P(0, 0), P(4, 0), P(4, 3), P(0, 3));
                shown["history"] = b;
            }
            // the sample house
            {
                var s = Stage("sample");
                Object.DestroyImmediate(s.gameObject);
                Onto("sample", SampleHouse.Build().gameObject, Vector3.zero);
            }
        }

        static void Mark(BakeChecks.Issue issue) =>
            typeof(SceneWarnings).GetMethod("Mark", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { issue });

        static List<BakeChecks.Issue> marking;

        static void NewShots()
        {
            // renders
            Add(0.5f, () =>
            {
                Backdrop(false);
                Shot("house", "house", new Vector3(-9f, 9.5f, -15.5f), new Vector3(5.5f, 4.2f, 4.5f), 44f);
                Shot("themes", "themes", new Vector3(13.25f, 12.5f, -26f), new Vector3(13.25f, 3.4f, 3.25f), 50f);
                Shot("rooms", "rooms", new Vector3(-3.5f, 6.8f, -8f), new Vector3(3.6f, 1.2f, 3f), 44f);
                Shot("roofparts", "roofparts", new Vector3(5f, 11f, -12.5f), new Vector3(7.5f, 2.5f, 3f), 44f);
                Shot("mirror", "mirror", new Vector3(5f, 6f, -12f), new Vector3(5f, 1.4f, 1.5f), 44f);
                Shot("array", "array", new Vector3(11f, 6f, -23f), new Vector3(11f, 3.6f, 0f), 50f);
                Shot("sample", "sample", new Vector3(-10f, 11f, -15f), new Vector3(5f, 4.2f, 5f), 42f);
            });
            // inspectors
            PagesOf("insp_house", () => { Only("house"); inspector.Show(shown["house"]); });
            PagesOf("insp_room", () => { Only("room"); inspector.Show(shown["roomobj"]); });
            PagesOf("insp_solar", () => { Only("roofparts"); inspector.Show(shown["solar"]); });
            PagesOf("insp_array", () => { Only("array"); inspector.Show(shown["array"]); });
            // rooms without their roof, the newest one with its blue square
            Add(0.5f, () =>
            {
                scene.position = new Rect(10, 40, 1236, 980);
                foreach (var r in stages["rooms"].GetComponentsInChildren<BuilderRoom>()) r.roof = false;
                Backdrop(false);
                SceneOn("rooms", "rooms", new Vector3(3.6f, 1.0f, 3f), Quaternion.Euler(50f, -18f, 0f), 5.6f, null);
            });
            Add(2.5f, () => Grab(scene, "scene_rooms"));
            // the handles, two by two
            foreach (var (part, pivot, rot, size) in new[]
                     {
                         ("h_hole", new Vector3(2.6f, 0.2f, 2.2f), new Vector3(52f, 18f, 0f), 3.2f),
                         ("h_column", new Vector3(7f, 1.6f, 1f), new Vector3(22f, 24f, 0f), 2.9f),
                         ("h_stairs", new Vector3(9.5f, 1.2f, 2.3f), new Vector3(34f, 42f, 0f), 4.2f),
                         ("h_roof", new Vector3(15f, 3.2f, 1.5f), new Vector3(46f, 24f, 0f), 4.2f),
                     })
            {
                string n = part; Vector3 p = pivot; var q = Quaternion.Euler(rot); float sz = size;
                Add(0.5f, () => { scene.position = new Rect(10, 40, 676, 857); SceneOn("handles", n, p, q, sz, null); });
                Add(2.5f, () => Grab(scene, "scene_" + n));
            }
            // the mesh checks' red marks
            Add(0.5f, () =>
            {
                scene.position = new Rect(10, 40, 1236, 980);
                SceneOn("checks", null, new Vector3(3f, 1.3f, 1.2f), Quaternion.Euler(24f, -28f, 0f), 3.4f, null);
                marking = BakeChecks.Part(shown["checks"]);
                foreach (var i in marking) Debug.Log("[Deck] check: " + i);
                SceneView.duringSceneGui += DrawMarks;
            });
            Add(2.5f, () => Grab(scene, "scene_checks"));
            Add(0.2f, () => { SceneView.duringSceneGui -= DrawMarks; marking = null; });
            // the mirror tool on the wing
            Add(0.5f, () =>
            {
                SceneOn("mirror", null, new Vector3(5f, 1.2f, 1.2f), Quaternion.Euler(38f, 0f, 0f), 6.2f, null);
                Selection.activeGameObject = ((Component)shown["mirror"]).gameObject;
                typeof(MirrorArrayTool).GetField("plane", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, (Vector3?)stages["mirror"].transform.TransformPoint(new Vector3(5f, 0f, 1.75f)));
                ToolManager.SetActiveTool<MirrorArrayTool>();
                typeof(MirrorArrayTool).GetField("plane", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, (Vector3?)stages["mirror"].transform.TransformPoint(new Vector3(5f, 0f, 1.75f)));
            });
            Add(2.5f, () => Grab(scene, "scene_mirror"));
            Add(0.3f, () => { ToolManager.RestorePreviousPersistentTool(); Selection.activeObject = null; Backdrop(false); });
            EaseShots();
            MoreShots();
            PaletteShots();
            // a bake, then the history with its backup
            Add(0.5f, () =>
            {
                Only("history");
                var b = (Building)shown["history"];
                BakeOps.Bake(new[] { b.gameObject });
                Selection.activeGameObject = b.gameObject;
                HistoryWindow.Open();
                EditorWindow.GetWindow<HistoryWindow>().position = new Rect(60, 80, 760, 420);
            });
            Add(2f, () => Grab(EditorWindow.GetWindow<HistoryWindow>(), "win_history"));
            Add(0.3f, () =>
            {
                EditorWindow.GetWindow<HistoryWindow>().Close();
                Selection.activeObject = null;
                if (!hadBackups) AssetDatabase.DeleteAsset(HistoryOps.Root);
            });
        }

        /// <summary>Shows only these overlays of the Scene view (by id), floating where given.</summary>
        static void Overlays(params (string id, Vector2 at)[] show)
        {
            scene.overlayCanvas.overlaysEnabled = true;
            var all = (System.Collections.IEnumerable)scene.overlayCanvas.GetType().GetProperty("overlays", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(scene.overlayCanvas);
            foreach (UnityEditor.Overlays.Overlay o in all)
            {
                int k = System.Array.FindIndex(show, s => s.id == o.id);
                o.displayed = k >= 0;
                if (k < 0) continue;
                o.collapsed = false;
                o.Undock();
                o.floatingPosition = show[k].at;
            }
        }

        /// <summary>What makes the tools easier since 2.16: the Quick Actions, the toolbar's settings, painting, repeated openings.</summary>
        static int repeatWas;
        static bool dirtWas;

        /// <summary>The stages of what came after 2.20: ramps, probes and portals, a foundation on a slope, dirt, a traced plan.</summary>
        static void LaterStages()
        {
            dirtWas = BuilderSettings.instance.dirtMasks;
            BuilderSettings.instance.dirtMasks = true;
            BuilderSettings.instance.dirtHeight = 1f;
            // stairs with their ramp colliders shown as green ramps
            {
                var b = Stage("ramps");
                var g = b.GetLevels()[0];
                var st = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(0f, 0f, 0f));
                var sp = StairOps.CreateSpiral(g.transform, new Vector3(4f, 0f, 2f));
                st.stepMaterial = sp.stepMaterial = M("Oak Planks");
                shown["ramps"] = b;
            }
            // a small house on a slope, its foundation reaching down into it
            {
                var s = Stage("foundation");
                Object.DestroyImmediate(s.gameObject);
                var h = HouseOps.Create(Vector3.zero, 8f, 6f, 1, 0.2f, Library.Theme("Brick"), HouseSide.MinusZ);
                Onto("foundation", h.gameObject, new Vector3(4f, 0f, 3f));
                var bd = h.GetComponent<Building>();
                bd.foundationDepth = 1.4f;
                bd.foundationMaterial = M("Stone Trim");
                var slope = GameObject.CreatePrimitive(PrimitiveType.Plane);
                Object.DestroyImmediate(slope.GetComponent<Collider>());
                slope.transform.SetParent(stages["foundation"].transform, false);
                slope.transform.localPosition = new Vector3(4f, -0.9f, 3f);
                var flat = stages["foundation"].transform.Find("Ground");
                if (flat != null) Object.DestroyImmediate(flat.gameObject);
                slope.transform.localRotation = Quaternion.Euler(0f, 0f, 9f);
                slope.transform.localScale = Vector3.one * 3f;
                slope.GetComponent<MeshRenderer>().sharedMaterial = ground;
            }
            // dirt and corner shade through the sample shader
            {
                var s = Stage("dirt");
                Object.DestroyImmediate(s.gameObject);
                var h = HouseOps.Create(Vector3.zero, 9f, 7f, 1, 0.2f, Library.Theme("Brick"), HouseSide.MinusZ);
                Onto("dirt", h.gameObject, new Vector3(4.5f, 0f, 3.5f));
                Material Dirty(Material from)
                {
                    var m = new Material(Shader.Find("Basic Builder/Lit Dirt")) { name = from.name + " Dirt" };
                    m.SetTexture("_BaseMap", from.GetTexture("_BaseMap"));
                    m.SetTextureScale("_BaseMap", from.GetTextureScale("_BaseMap"));
                    m.SetColor("_DirtColor", new Color(0.12f, 0.1f, 0.08f));
                    m.SetFloat("_DirtStrength", 1f);
                    m.SetFloat("_CornerStrength", 1f);
                    return m;
                }
                var brick = Dirty(M("Red Brick"));
                foreach (var w in h.GetComponentsInChildren<BuilderWall>()) { w.frontMaterial = brick; }
                foreach (var rm in h.GetComponentsInChildren<BuilderRoom>()) rm.roof = false;
            }
            // a plan image under a level, half traced
            {
                var b = Stage("plan");
                var g = b.GetLevels()[0];
                var tex = new Texture2D(512, 384) { name = "Plan" };
                var px = Enumerable.Repeat(new Color(0.96f, 0.95f, 0.9f), 512 * 384).ToArray();
                void Line(int x0, int y0, int x1, int y1)
                {
                    for (int x = Mathf.Min(x0, x1) - 3; x <= Mathf.Max(x0, x1) + 3; x++)
                        for (int y = Mathf.Min(y0, y1) - 3; y <= Mathf.Max(y0, y1) + 3; y++)
                            if (x >= 0 && y >= 0 && x < 512 && y < 384) px[y * 512 + x] = new Color(0.15f, 0.17f, 0.25f);
                }
                Line(32, 32, 480, 32); Line(480, 32, 480, 352); Line(480, 352, 32, 352); Line(32, 352, 32, 32); Line(280, 32, 280, 352); Line(32, 200, 280, 200);
                tex.SetPixels(px); tex.Apply();
                var img = PlanImageOps.Create(g, tex);
                img.width = 12f;
                PlanImageOps.Apply(img);
                img.transform.position = g.transform.TransformPoint(new Vector3(0f, 0.01f, 0f)); // its bottom left corner on the level's origin, like the walls' plan
                // the outer walls drawn over it
                Wall(g, 0.25f, "Red Brick", "Drywall", false, P(0.75f, 0.75f), P(11.25f, 0.75f), P(11.25f, 8.25f));
            }
        }

        static void MoreShots()
        {
            Add(0.5f, () =>
            {
                // the ramps as green see-through slopes over the stairs
                var green = Tone(new Color(0.2f, 0.85f, 0.35f));
                foreach (var mc in stages["ramps"].GetComponentsInChildren<MeshCollider>())
                {
                    if (mc.sharedMesh == null || !mc.sharedMesh.name.Contains("Ramp")) continue;
                    var go = new GameObject("Ramp View");
                    go.transform.SetParent(mc.transform, false);
                    go.transform.localPosition = Vector3.up * 0.02f;
                    go.AddComponent<MeshFilter>().sharedMesh = mc.sharedMesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = green;
                }
                Shot("ramps", "ramps", new Vector3(-3.5f, 5.5f, -6.5f), new Vector3(3f, 1.2f, 2f), 42f);
                Shot("foundation", "foundation", new Vector3(-5f, 3.2f, -9.5f), new Vector3(4f, 0.6f, 3f), 44f);
                // the masks written right before the shot, whatever ran since the stage was built
                BuilderSettings.instance.dirtMasks = true;
                BuilderSettings.instance.dirtHeight = 1.2f;
                Only("dirt");
                foreach (var w in stages["dirt"].GetComponentsInChildren<BuilderWall>()) BuilderSystem.Refresh(w, true);
                foreach (var f in stages["dirt"].GetComponentsInChildren<BuilderFloor>()) BuilderSystem.Refresh(f, true);
                var walls = stages["dirt"].GetComponentsInChildren<BuilderWall>();
                Debug.Log($"[Deck] dirt: {walls.Count(w => w.GetComponent<MeshFilter>().sharedMesh.colors32.Length > 0)} of {walls.Length} walls with masks, shader {walls[0].GetComponent<MeshRenderer>().sharedMaterial.shader.name}");
                Shot("dirt", "dirt", new Vector3(-2.5f, 2.4f, -5.5f), new Vector3(4f, 1.1f, 3.5f), 46f);
            });
            // probes and portals of the rooms, drawn as the Scene view shows them
            Add(0.5f, () =>
            {
                Only("rooms");
                var bd = stages["rooms"].GetComponentInChildren<Building>();
                ProbeOps.AddReflectionProbes(bd);
                ProbeOps.AddOcclusionPortals(bd);
                scene.position = new Rect(10, 40, 1236, 980);
                Backdrop(false);
                SceneOn("rooms", null, new Vector3(3.6f, 1.0f, 3f), Quaternion.Euler(50f, -18f, 0f), 6f, null);
                SceneView.duringSceneGui += DrawProbes;
            });
            Add(2.5f, () => Grab(scene, "scene_probes"));
            Add(0.2f, () => SceneView.duringSceneGui -= DrawProbes);
            // Select Similar: the ground floor's walls of the house selected
            Add(0.5f, () =>
            {
                Only("house");
                var w = stages["house"].GetComponentInChildren<BuilderWall>();
                SelectSimilar.Select(SelectSimilar.OnLevel(w));
                SceneOn("house", null, new Vector3(5.5f, 2.5f, 4.5f), Quaternion.Euler(30f, 30f, 0f), 9f, null);
                SceneView.duringSceneGui += DrawSelected;
            });
            Add(2.5f, () => Grab(scene, "scene_select"));
            Add(0.2f, () => SceneView.duringSceneGui -= DrawSelected);
            // the plan image from above, half traced
            Add(0.5f, () =>
            {
                Selection.activeObject = null;
                SceneOn("plan", null, new Vector3(6f, 0f, 4.5f), Quaternion.Euler(70f, 0f, 0f), 7.5f, null);
            });
            Add(2.5f, () => Grab(scene, "scene_plan"));
            Add(0.2f, () => { Backdrop(false); BuilderSettings.instance.dirtMasks = dirtWas; });
        }

        static void DrawSelected(SceneView v)
        {
            if (v != scene || Event.current.type != EventType.Repaint) return;
            using (new Handles.DrawingScope(new Color(1f, 0.55f, 0.15f)))
                foreach (var go in Selection.gameObjects)
                    if (go.TryGetComponent<Renderer>(out var r)) Handles.DrawWireCube(r.bounds.center, r.bounds.size);
        }

        /// <summary>Only the shots of what came after 2.20 (the other pictures stay as they are in Logs/deck).</summary>
        public static void RunNew()
        {
            hadLibrary = AssetDatabase.IsValidFolder(Library.Folder);
            hadStyles = AssetDatabase.IsValidFolder("Assets/BasicBuilderStyles");
            hadChecker = TexelChecker.Enabled;
            savedMode = (int)DrawTool.CurrentMode;
            savedThickness = EditorPrefs.GetFloat("BasicBuilder.Draw.Thickness", -1f);
            System.IO.Directory.CreateDirectory(Out);
            steps.Clear();
            ShaderUtil.allowAsyncCompilation = false;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Add(1f, () => Library.Install());
            Add(1f, Build);
            Add(0.5f, () =>
            {
                inspector = ScriptableObject.CreateInstance<DeckInspector>();
                inspector.ShowPopup();
                inspector.position = new Rect(20, 0, inspector.wide * DeckInspector.Zoom, 1080);
                scene = EditorWindow.CreateWindow<SceneView>();
                scene.position = new Rect(10, 40, 1236, 980);
                scene.showGrid = false;
                scene.sceneLighting = true;
                scene.sceneViewState.showFog = true;
                scene.sceneViewState.showSkybox = true;
                scene.drawGizmos = false;
                scene.overlayCanvas.overlaysEnabled = false;
                scene.cameraSettings.fieldOfView = 44f;
            });
            MoreShots();
            PaletteShots();
            Add(0.5f, () =>
            {
                if (!hadLibrary) AssetDatabase.DeleteAsset(Library.Folder);
                if (!hadStyles) AssetDatabase.DeleteAsset("Assets/BasicBuilderStyles");
                TexelChecker.Enabled = hadChecker;
                DrawTool.CurrentMode = (DrawTool.Mode)savedMode;
                if (savedThickness < 0f) EditorPrefs.DeleteKey("BasicBuilder.Draw.Thickness");
                else EditorPrefs.SetFloat("BasicBuilder.Draw.Thickness", savedThickness);
                if (inspector != null) inspector.Close();
                if (scene != null) scene.Close();
                Debug.Log("[Deck] done");
                EditorApplication.Exit(0);
            });
            index = 0;
            due = EditorApplication.timeSinceStartup + steps[0].wait;
            EditorApplication.update += Tick;
        }

        static string favoritesWas;

        /// <summary>Unity's search with Basic Builder's commands, and the library's favorites.</summary>
        static void PaletteShots()
        {
            Add(0.5f, () =>
            {
                Only("house");
                Selection.activeGameObject = stages["house"].GetComponentInChildren<BuilderWall>().gameObject;
                var view = UnityEditor.Search.SearchService.ShowContextual(CommandPalette.ProviderId);
                view.SetSearchText("bb: wall");
                var w = Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(x => x.GetType().Name.Contains("Search"));
                if (w != null) w.position = new Rect(60, 80, 760, 560);
            });
            Add(3f, () =>
            {
                var w = Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(x => x.GetType().Name.Contains("Search"));
                if (w != null) { Grab(w, "win_palette"); w.Close(); }
                Selection.activeObject = null;
            });
            Add(0.5f, () =>
            {
                favoritesWas = EditorPrefs.GetString("BasicBuilder.Library.Favorites", "");
                EditorPrefs.SetString("BasicBuilder.Library.Favorites", "Red Brick|Oak Planks|Clay Roof Tiles|Painted Sage|Stone Trim|Herringbone Parquet");
                LibraryWindow.Open();
                var lw = EditorWindow.GetWindow<LibraryWindow>();
                lw.position = new Rect(40, 60, 900, 700);
                Tab(1);
                typeof(LibraryWindow).GetField("category", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(lw, "Favorites");
                lw.Repaint();
            });
            Add(5f, () => Grab(EditorWindow.GetWindow<LibraryWindow>(), "win_favorites"));
            Add(0.3f, () =>
            {
                EditorWindow.GetWindow<LibraryWindow>().Close();
                EditorPrefs.SetString("BasicBuilder.Library.Favorites", favoritesWas);
            });
        }

        static void DrawProbes(SceneView v)
        {
            if (v != scene || Event.current.type != EventType.Repaint) return;
            foreach (var p in stages["rooms"].GetComponentsInChildren<ReflectionProbe>())
                using (new Handles.DrawingScope(new Color(0.3f, 0.8f, 1f), p.transform.localToWorldMatrix)) Handles.DrawWireCube(Vector3.zero, p.size);
            foreach (var o in stages["rooms"].GetComponentsInChildren<OcclusionPortal>())
            {
                var so = new SerializedObject(o);
                using (new Handles.DrawingScope(o.open ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.4f, 0.3f), o.transform.localToWorldMatrix))
                    Handles.DrawWireCube(so.FindProperty("m_Center").vector3Value, so.FindProperty("m_Size").vector3Value);
            }
        }

        /// <summary>A tool's panel (drawn at the bottom of the Scene view, this far up) in the inspector's window.</summary>
        static void Panel(string name, EditorTool tool, float up)
        {
            Add(0.3f, () =>
            {
                inspector.wide = 440f;
                inspector.position = new Rect(20, 0, 880, 1080);
                inspector.Show(() => Call(tool, "DrawPanel", scene));
                inspector.from = scene.position.height - up;
            });
            Add(1f, () => { Grab(inspector, name); inspector.from = 0f; });
        }

        static void EaseShots()
        {
            // the Quick Actions of a wall and of a room
            foreach (var (stage, part, pivot, rot, size, name) in new[]
                     {
                         ("walls", "walls", new Vector3(3.7f, 1.2f, 2.9f), new Vector3(46f, 28f, 0f), 6.2f, "scene_quick_wall"),
                         ("rooms", "rooms", new Vector3(3.6f, 1.0f, 3f), new Vector3(50f, -18f, 0f), 6.4f, "scene_quick_room"),
                     })
            {
                var (st, pt, pv, ro, sz, nm) = (stage, part, pivot, Quaternion.Euler(rot), size, name);
                Add(0.5f, () =>
                {
                    scene.position = new Rect(10, 40, 676, 857);
                    Backdrop(false);
                    SceneOn(st, pt, pv, ro, sz, null);
                    Selection.activeGameObject = ((Component)shown[pt]).gameObject;
                    Overlays((QuickActionsOverlay.Id, new Vector2(330f, 520f)));
                });
                Add(2.5f, () => Grab(scene, nm));
            }
            Add(0.3f, () => { scene.overlayCanvas.overlaysEnabled = false; Selection.activeObject = null; });
            // the toolbar with icons only, and its settings
            Add(0.5f, () =>
            {
                scene.position = new Rect(10, 40, 1236, 980);
                Backdrop(false);
                BuilderSettings.instance.toolbarIconsOnly = true;
                BuilderSettings.RaiseChanged();
                SceneOn("cover", null, new Vector3(5.8f, 4.3f, 1.5f), Quaternion.Euler(12f, 26f, 0f), 8.4f, null);
                Overlays((BuilderOverlay.Id, new Vector2(20f, 880f)));
            });
            Add(2f, () => Grab(scene, "scene_toolbar_icons"));
            Add(0.3f, () =>
            {
                scene.overlayCanvas.overlaysEnabled = false;
                BuilderSettings.instance.toolbarIconsOnly = false;
                BuilderSettings.RaiseChanged();
            });
            PagesOf("win_toolbar", () => inspector.Show(() => ToolbarItems.Settings()), 520f);
            // painting the gable house's wall
            Add(0.5f, () =>
            {
                Backdrop(false);
                SceneOn("roofparts", null, new Vector3(3.5f, 1.6f, 0f), Quaternion.Euler(16f, 18f, 0f), 5.2f, null);
                PaintTool.Current = M("Painted Sage");
                ToolManager.SetActiveTool<PaintTool>();
            });
            Add(2.5f, () => Grab(scene, "scene_paint"));
            Add(0.3f, () => ToolManager.RestorePreviousPersistentTool());
            // the Place Openings panel set to fill the wall, over the wall it filled
            Add(0.5f, () =>
            {
                repeatWas = EditorPrefs.GetInt("BasicBuilder.Place.Repeat", 0);
                EditorPrefs.SetInt("BasicBuilder.Place.Repeat", 2);
                SceneOn("array", null, new Vector3(18f, 1.6f, 0f), Quaternion.Euler(10f, 0f, 0f), 5.2f, null);
                ToolManager.SetActiveTool<PlaceOpeningsTool>();
            });
            Add(2.5f, () => Grab(scene, "scene_repeat"));
            // the two tools' panels on their own, for the slides' side
            Panel("tool_repeat", ScriptableObject.CreateInstance<PlaceOpeningsTool>(), 272f);
            Add(0.3f, () => { ToolManager.RestorePreviousPersistentTool(); EditorPrefs.SetInt("BasicBuilder.Place.Repeat", repeatWas); Backdrop(false); });
            Panel("tool_paint", ScriptableObject.CreateInstance<PaintTool>(), 128f);
        }

        static void DrawMarks(SceneView v)
        {
            if (v != scene || marking == null || Event.current.type != EventType.Repaint) return;
            foreach (var i in marking) Mark(i);
        }
    }
}
