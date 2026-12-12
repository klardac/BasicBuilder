using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    /// <summary>One component's inspector on its own (its title bar and its settings), for the deck's pictures.</summary>
    internal sealed class DeckInspector : EditorWindow
    {
        public Component component;
        public float contentHeight;
        /// <summary>Drawn this many times bigger (sharp on a slide), from this far down.</summary>
        public const float Zoom = 2f;
        public float wide = 440f;
        public float from;
        Editor editor;
        static GUIStyle body;

        Action custom;

        public void Show(Action gui)
        {
            custom = gui;
            contentHeight = 0f;
            Repaint();
        }

        public void Show(Component c)
        {
            custom = null;
            if (editor != null) DestroyImmediate(editor);
            component = c;
            editor = Editor.CreateEditor(c);
            contentHeight = 0f;
            Repaint();
        }

        void OnDisable() { if (editor != null) DestroyImmediate(editor); }

        void OnGUI()
        {
            EditorGUI.DrawRect(new Rect(0f, 0f, position.width, position.height), new Color32(56, 56, 56, 255));
            if (custom == null && (editor == null || component == null)) return;
            body ??= new GUIStyle { padding = new RectOffset(18, 6, 4, 6) };
            GUI.matrix = Matrix4x4.TRS(new Vector3(0f, -from * Zoom, 0f), Quaternion.identity, new Vector3(Zoom, Zoom, 1f));
            GUILayout.BeginArea(new Rect(0f, 0f, wide, 2000f));
            EditorGUIUtility.wideMode = true;
            EditorGUIUtility.labelWidth = 150f;
            if (custom == null) EditorGUILayout.InspectorTitlebar(true, component);
            GUILayout.BeginVertical(body);
            if (custom != null) custom(); else editor.OnInspectorGUI();
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) contentHeight = GUILayoutUtility.GetLastRect().yMax;
            GUILayout.EndArea();
            GUI.matrix = Matrix4x4.identity;
        }
    }

    /// <summary>
    /// The pictures of the presentation: a stage per feature, rendered or grabbed from the Scene view, and the inspector of
    /// the script behind it. Run the editor (not batch mode) with -executeMethod BasicBuilder.Tests.DeckCapture.Run.
    /// Writes Logs/deck. Windows are read from the editor itself, so nothing else on the screen gets in.
    /// </summary>
    public static partial class DeckCapture
    {
        const string Out = "Logs/deck";
        const int W = 1360, H = 1080, Super = 2;
        static readonly Color Paper = new Color(0.86f, 0.845f, 0.81f);
        static readonly Dictionary<string, GameObject> stages = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Component> shown = new Dictionary<string, Component>();
        static readonly List<(float wait, Action act)> steps = new List<(float, Action)>();
        static int index;
        static double due;
        static Material ground, line, cutLine, metal;
        static DeckInspector inspector;
        static SceneView scene;
        static Editor sceneEditor;

        // ------------------------------------------------------------------ run

        static bool hadLibrary, hadStyles, hadChecker;
        static int savedMode;
        static float savedThickness;

        public static void Run()
        {
            hadLibrary = AssetDatabase.IsValidFolder(Library.Folder);
            hadStyles = AssetDatabase.IsValidFolder("Assets/BasicBuilderStyles");
            hadChecker = TexelChecker.Enabled;
            savedMode = (int)DrawTool.CurrentMode;
            savedThickness = EditorPrefs.GetFloat("BasicBuilder.Draw.Thickness", -1f);
            EditorPrefs.SetFloat("BasicBuilder.Draw.Thickness", 0.25f);
            Directory.CreateDirectory(Out);
            steps.Clear();
            ShaderUtil.allowAsyncCompilation = false;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var k in new[] { "Wall", "Floor", "Column", "Moulding", "Opening", "Railing", "Roof", "Spiral", "Stairs" }) SessionState.SetBool("BasicBuilder.Advanced." + k, true);
            Add(1f, () => Library.Install());
            Add(1f, Build);
            Add(0.5f, Renders);
            Inspectors();
            SceneShots();
            MoreScenes();
            NewShots();
            Windows();
            Last();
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

        static void Add(float wait, Action act) => steps.Add((wait, act));

        static void Tick()
        {
            if (index >= steps.Count) { EditorApplication.update -= Tick; return; }
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            if (inspector != null) inspector.Repaint();
            if (scene != null) scene.Repaint();
            foreach (var w in Resources.FindObjectsOfTypeAll<LibraryWindow>()) w.Repaint();
            if (EditorApplication.timeSinceStartup < due) return;
            try { steps[index].act(); }
            catch (Exception e) { Debug.LogError("[Deck] step " + index + ": " + e); }
            index++;
            if (index < steps.Count) due = EditorApplication.timeSinceStartup + steps[index].wait;
        }

        // ------------------------------------------------------------------ stages

        static Material M(string name) => Library.Mat(name);
        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));
        static PlanPoint R(float x, float z, float radius, int seg = 10) => new PlanPoint(new Vector2(x, z), radius, seg);

        static Building Stage(string name, int levels = 1, float groundY = 0f)
        {
            var s = new GameObject("Stage " + name);
            s.transform.position = new Vector3(stages.Count * 100f, 0f, 0f);
            stages[name] = s;
            var b = LevelOps.CreateBuilding("House", s.transform.position, s.transform);
            var g = b.GetLevels()[0];
            g.height = 3f; g.slabThickness = 0.2f;
            for (int i = 1; i < levels; i++) LevelOps.AddLevel(b, true).height = 3f;
            LevelOps.Restack(b);
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(plane.GetComponent<Collider>());
            plane.name = "Ground";
            plane.transform.SetParent(s.transform, false);
            plane.transform.localPosition = new Vector3(5f, groundY - 0.01f, 5f);
            plane.transform.localScale = Vector3.one * 40f;
            plane.GetComponent<MeshRenderer>().sharedMaterial = ground;
            return b;
        }

        static BuilderWall Wall(BuildingLevel l, float t, string front, string back, bool closed, params PlanPoint[] pts)
        {
            var w = PartOps.CreateWall(pts, closed, l.transform, t);
            w.frontMaterial = M(front); w.backMaterial = M(back); w.edgeMaterial = M("Stone Trim"); w.jambMaterial = M("Painted Wall");
            BuilderSystem.Refresh(w, true);
            return w;
        }

        static BuilderFloor Floor(BuildingLevel l, string top, params PlanPoint[] pts)
        {
            var f = PartOps.CreateFloor(pts, l.transform);
            f.topMaterial = M(top); f.edgeMaterial = M("Stone Trim"); f.bottomMaterial = M("Painted Wall");
            return f;
        }

        /// <summary>A library window, door or niche on the wall, at the style's own height unless y is given.</summary>
        static BuilderOpening Open(BuilderWall w, string style, float x, float z, float? y = null)
        {
            var s = Library.Style(style);
            var go = new GameObject(style);
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(x, y ?? (s.kind == OpeningKind.Door ? 0f : s.sillHeight), z);
            var o = go.AddComponent<BuilderOpening>();
            StyleOps.Apply(s, o);
            BuilderSystem.Refresh(w, true);
            var m = o.GetComponent<BuilderOpeningModel>();
            if (m != null) BuilderSystem.Refresh(m, true);
            return o;
        }

        static BuilderOpening Hole(BuilderWall w, OpeningKind kind, OpeningShape shape, float x, float y, float width, float height)
        {
            var go = new GameObject(ObjectNames.NicifyVariableName(kind.ToString()));
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(x, y, 0f);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind; o.shape = shape; o.width = width; o.height = height;
            BuilderSystem.Refresh(w, true);
            return o;
        }

        static BuilderColumn Column(BuildingLevel l, ColumnSection section, ColumnPreset preset, float x, float z, string mat = "Stone Trim")
        {
            var c = ColumnOps.Create(section, preset, l.transform, new Vector3(x, 0f, z));
            c.material = c.trimMaterial = c.capMaterial = M(mat);
            return c;
        }

        static void Skin(BuilderRailing r, Material rail, Material post, Material infill)
        {
            r.railMaterial = rail; r.postMaterial = post; r.infillMaterial = infill;
        }

        static Building House(string name)
        {
            var b = Stage(name, 2);
            var g = b.GetLevels()[0];
            var u = b.GetLevels()[1];
            var w0 = Wall(g, 0.25f, "Red Brick", "Drywall", true, P(0, 0), P(9, 0), P(9, 6), P(0, 6));
            var w1 = Wall(u, 0.25f, "Drywall", "Drywall", true, P(0, 0), P(9, 0), P(9, 6), P(0, 6));
            Open(w0, "Oak Front Door", 4.5f, 0f);
            Open(w0, "Stone Surround Window", 1.75f, 0f);
            Open(w0, "Stone Surround Window", 7.25f, 0f);
            Open(w0, "Arched Window", 0f, 1.8f);
            Open(w0, "Arched Window", 0f, 4.2f);
            Open(w1, "Georgian Window", 1.75f, 0f);
            Open(w1, "French Doors", 4.5f, 0f);
            Open(w1, "Georgian Window", 7.25f, 0f);
            Open(w1, "Georgian Window", 0f, 1.8f);
            Open(w1, "Georgian Window", 0f, 4.2f);
            Open(w1, "Round Window", 9f, 3f);
            MouldingOps.Add(w1, MouldingPreset.Cornice, MouldingSides.Both).material = M("Stone Trim");
            MouldingOps.Add(w1, MouldingPreset.StringCourse, MouldingSides.Both).material = M("Stone Trim");
            BuilderSystem.RefreshAll();
            var roof = RoofOps.OnWall(w1);
            roof.type = RoofType.Hip; roof.pitch = 28f; roof.overhang = 0.45f;
            roof.roofMaterial = M("Clay Roof Tiles"); roof.edgeMaterial = M("Frame White"); roof.undersideMaterial = M("Painted Wall");
            // the porch and the balcony over it
            var porch = Floor(g, "Floor Tiles 60", P(2.5f, -2.3f), P(6.5f, -2.3f), P(6.5f, -0.12f), P(2.5f, -0.12f));
            porch.autoThickness = false; porch.thickness = 0.15f; porch.topOffset = 0.02f;
            foreach (float x in new[] { 2.8f, 6.2f }) Column(g, ColumnSection.Round, ColumnPreset.Classical, x, -2f);
            var balcony = Floor(u, "Floor Tiles 60", P(2.4f, -2.4f), P(6.6f, -2.4f), P(6.6f, -0.12f), P(2.4f, -0.12f));
            balcony.edgeMaterial = M("Frame White");
            var rail = RailingOps.Create(new[] { P(2.5f, -0.15f), P(2.5f, -2.3f), P(6.5f, -2.3f), P(6.5f, -0.15f) }, false, u.transform, Vector3.zero);
            Skin(rail, metal, metal, metal);
            // a garage
            var w2 = Wall(g, 0.25f, "Drywall", "Painted Wall", true, P(9.125f, 0.8f), P(13.2f, 0.8f), P(13.2f, 5.6f), P(9.125f, 5.6f));
            Open(w2, "Garage Door", 11.2f, 0.8f);
            BuilderSystem.RefreshAll();
            var flat = RoofOps.OnWall(w2);
            flat.type = RoofType.Flat; flat.overhang = 0.2f;
            flat.roofMaterial = M("Concrete Floor"); flat.edgeMaterial = M("Frame White"); flat.undersideMaterial = M("Painted Wall");
            RoomOps.AddFloors(g);
            RoomOps.AddFloors(u);
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>())
                if (f.name == "Room Floor") { f.topMaterial = M("Oak Planks"); f.edgeMaterial = M("Stone Trim"); f.bottomMaterial = M("Painted Wall"); }
            return b;
        }

        static void Build()
        {
            Look();

            var house = House("cover");
            var levels = House("levels");
            shown["levels"] = levels;

            // walls: an open line with a round and a chamfered corner
            {
                var b = Stage("walls");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.25f, "Red Brick", "Drywall", false, P(0, 5), P(0, 0), P(5, 0), R(8, 0, 2f), P(8, 4.5f), P(5, 4.5f));
                Open(w, "Casement Window", 2.6f, 0f);
                shown["walls"] = w;
            }
            // floors: a slab with a hole, over a stair that cuts its own
            {
                var b = Stage("floors", 2);
                var g = b.GetLevels()[0];
                var u = b.GetLevels()[1];
                g.height = 2.8f; LevelOps.Restack(b);
                var f = Floor(u, "Herringbone Parquet", P(0, 0), R(7.5f, 0, 2.6f, 14), P(7.5f, 5.5f), P(0, 5.5f));
                f.edgeMaterial = M("Walnut Planks");
                var st = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(1.4f, 0f, 0.7f));
                st.stepMaterial = M("Oak Planks"); st.sideMaterial = st.undersideMaterial = M("Painted Cream"); st.style = StairStyle.Slab;
                var h = PartOps.AddFloorHole(f);
                h.transform.localPosition = new Vector3(4.6f, 0f, 2.7f);
                h.width = 1.9f; h.depth = 1.9f; h.cornerRadius = 0.95f; h.cornerSegments = 10;
                foreach (var (x, z) in new[] { (0.35f, 0.35f), (0.35f, 5.1f), (7.1f, 5.1f), (5.2f, 0.4f) }) Column(g, ColumnSection.Round, ColumnPreset.Plain, x, z, "Painted Cream").width = 0.25f;
                shown["floors"] = f;
            }
            // openings: every shape in one wall
            {
                var b = Stage("openings");
                var w = Wall(b.GetLevels()[0], 0.35f, "Painted Terracotta", "Painted Cream", false, P(0, 0), P(10.6f, 0));
                w.jambMaterial = M("Painted Cream");
                var o = Hole(w, OpeningKind.Window, OpeningShape.Rectangle, 1.2f, 0.9f, 1.2f, 1.4f);
                Hole(w, OpeningKind.Window, OpeningShape.Arch, 3.3f, 0.7f, 1.1f, 1.8f);
                Hole(w, OpeningKind.Window, OpeningShape.Circle, 5.2f, 1.1f, 1.2f, 1.2f);
                Hole(w, OpeningKind.Door, OpeningShape.Rectangle, 7.3f, 0f, 1f, 2.2f);
                Hole(w, OpeningKind.Niche, OpeningShape.Arch, 9.3f, 0.8f, 0.9f, 1.6f).nicheDepth = 0.18f;
                o.trim = true; o.sill = true; o.trimMaterial = M("Frame White");
                shown["openings"] = o;
            }
            // models: generated windows and doors
            {
                var b = Stage("models");
                var w = Wall(b.GetLevels()[0], 0.3f, "Painted Sage", "Painted Cream", false, P(0, 0), P(9f, 0));
                var o = Open(w, "Georgian Window", 1.2f, 0f);
                Open(w, "Arched Stone Window", 3.2f, 0f);
                Open(w, "Round Window", 5.0f, 0f);
                Open(w, "Arched Front Door", 7.2f, 0f);
                shown["models"] = o.GetComponent<BuilderOpeningModel>();
            }
            // doors that open
            {
                var b = Stage("doors");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.25f, "Painted Blue Gray", "Painted Cream", false, P(0, 0), P(7.6f, 0));
                var a = Open(w, "Interior Door", 1.4f, 0f);
                var c = Open(w, "Oak Front Door", 3.4f, 0f);
                var d = Open(w, "Oak Front Door", 5.9f, 0f);
                d.width = 1.7f; d.height = 2.2f;
                var dm = d.GetComponent<BuilderOpeningModel>();
                dm.leaves = DoorLeaves.Double; dm.swingsToFront = true;
                foreach (var o in new[] { a, c }) o.GetComponent<BuilderOpeningModel>().swingsToFront = true;
                foreach (var o in new[] { a, c, d }) o.trimSides = TrimSides.Both;
                BuilderSystem.RefreshAll();
                Floor(g, "Oak Planks", P(-0.6f, -2.6f), P(8.2f, -2.6f), P(8.2f, 1.2f), P(-0.6f, 1.2f));
                BuilderSystem.RefreshAll();
                // as Play mode turns them: part open, open, and both leaves
                foreach (var (o, k) in new[] { (a, 0.3f), (c, 0.75f), (d, 0.95f) })
                {
                    var door = o.GetComponent<BuilderDoor>();
                    for (int i = 0; i < door.leaves.Length; i++) door.leaves[i].localRotation = Quaternion.Euler(0f, door.directions[i] * door.openAngle * k, 0f);
                }
                var bd = c.GetComponent<BuilderDoor>();
                bd.openWhenNear = true;
                shown["doors"] = bd;
            }
            // columns
            {
                var b = Stage("columns");
                var g = b.GetLevels()[0];
                g.height = 3.2f; LevelOps.Restack(b);
                Column(g, ColumnSection.Rectangle, ColumnPreset.Pillar, 0f, 0f, "Painted Terracotta");
                var c = Column(g, ColumnSection.Round, ColumnPreset.Classical, 1.9f, 0f);
                c.entasis = 0.03f;
                var p = Column(g, ColumnSection.Polygon, ColumnPreset.Classical, 3.8f, 0f, "White Marble");
                p.sides = 8; p.taper = 0.12f;
                var q = Column(g, ColumnSection.Rectangle, ColumnPreset.Classical, 5.7f, 0f, "Oak Planks");
                q.cornerRadius = 0.08f;
                shown["columns"] = c;
            }
            // stairs
            {
                var b = Stage("stairs");
                var g = b.GetLevels()[0];
                var a = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(0f, 0f, 0f));
                var l = StairOps.Create(StairPreset.LShape, g.transform, new Vector3(4.4f, 0f, 0f));
                var u = StairOps.Create(StairPreset.UShape, g.transform, new Vector3(7.2f, 0f, 1.2f));
                u.style = StairStyle.Slab;
                foreach (var st in new[] { a, l, u })
                {
                    st.stepMaterial = M("Oak Planks"); st.sideMaterial = st.undersideMaterial = M("Drywall");
                    Skin(RailingOps.ForStairs(st, RailingSide.Right), M("Walnut Planks"), metal, metal);
                }
                shown["stairs"] = l;
            }
            // railings: balusters, a panel, bars
            {
                var b = Stage("railings");
                var g = b.GetLevels()[0];
                var f = Floor(g, "Walnut Planks", P(0, 0), R(6f, 0, 2f, 12), P(6f, 4f), P(0, 4f));
                f.autoThickness = false; f.thickness = 0.5f; f.topOffset = 0.5f;
                var r1 = RailingOps.Create(new[] { P(0.1f, 3.9f), P(0.1f, 0.1f), P(3.2f, 0.1f) }, false, g.transform, new Vector3(0f, 0.5f, 0f));
                Skin(r1, M("Oak Planks"), metal, metal);
                var r2 = RailingOps.Create(new[] { P(3.4f, 0.1f), R(5.9f, 0.1f, 1.9f, 12), P(5.9f, 3.9f) }, false, g.transform, new Vector3(0f, 0.5f, 0f));
                r2.infill = RailingInfill.Bars; r2.railShape = RailingShape.Round;
                Skin(r2, metal, metal, metal);
                var r3 = RailingOps.Create(new[] { P(0.1f, 3.9f), P(5.9f, 3.9f) }, false, g.transform, new Vector3(0f, 0.5f, 0f));
                r3.infill = RailingInfill.Panel;
                Skin(r3, metal, metal, M("Painted Blue Gray"));
                shown["railings"] = r1;
            }
            // roofs
            {
                var b = Stage("roofs");
                var g = b.GetLevels()[0];
                g.height = 2.5f; LevelOps.Restack(b);
                var types = new[] { RoofType.Hip, RoofType.Flat, RoofType.Gable, RoofType.Shed };
                var skins = new[] { "Slate Roof", "Concrete Floor", "Clay Roof Tiles", "Standing Seam" };
                var walls = new[] { "Buff Brick", "Painted Blue Gray", "Drywall", "Wood Cladding" };
                for (int i = 0; i < 4; i++)
                {
                    float x = (i % 2) * 6.6f, z = i / 2 * 8.4f;
                    var w = Wall(g, 0.2f, walls[i], "Painted Wall", true, P(x, z), P(x + 4.4f, z), P(x + 4.4f, z + 3.4f), P(x, z + 3.4f));
                    Open(w, i == 3 ? "Modern Slim Window" : "Casement Window", x + 1.2f, z, i == 3 ? 0.3f : 0.8f);
                    Open(w, "Oak Front Door", x + 3.2f, z);
                    var r = RoofOps.OnWall(w);
                    r.type = types[i]; r.overhang = 0.35f;
                    if (types[i] == RoofType.Shed) r.pitch = 15f;
                    r.roofMaterial = M(skins[i]); r.edgeMaterial = M("Frame White"); r.undersideMaterial = M("Painted Wall"); r.gableMaterial = M(walls[i]);
                    if (i == 2) shown["roofs"] = r;
                }
            }
            // mouldings: a room's corner
            {
                var b = Stage("mouldings");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.2f, "Painted Sage", "Painted Sage", false, P(0, -4f), P(0, 0), P(6, 0));
                Open(w, "Georgian Window", 2.9f, 0f).trimSides = TrimSides.Both;
                foreach (var p in new[] { MouldingPreset.Skirting, MouldingPreset.ChairRail, MouldingPreset.Cornice })
                {
                    var md = MouldingOps.Add(w, p, MouldingSides.Both);
                    md.material = M("Frame White");
                    shown["mouldings"] = md;
                }
                Floor(g, "Basket Weave Parquet", P(0, -4f), P(6, -4f), P(6, 0), P(0, 0));
            }
            // the cutter
            {
                var b = Stage("cutter");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.35f, "Buff Brick", "Painted Cream", false, P(0, 0), P(9f, 0));
                w.jambMaterial = M("Painted Cream");
                Component Cut(PrimitiveType shape, Vector3 p, Vector3 scale, Vector3 euler)
                {
                    var go = GameObject.CreatePrimitive(shape);
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.name = "Cutter";
                    go.transform.SetParent(stages["cutter"].transform, false);
                    go.transform.localPosition = p;
                    go.transform.localRotation = Quaternion.Euler(euler);
                    go.transform.localScale = scale;
                    return go.AddComponent<BuilderBooleanCutter>();
                }
                shown["cutter"] = Cut(PrimitiveType.Cube, new Vector3(1.2f, 1.5f, 0f), new Vector3(1.1f, 1.5f, 1f), Vector3.zero);
                Cut(PrimitiveType.Cube, new Vector3(3.2f, 1.5f, 0f), new Vector3(0.95f, 0.95f, 1f), new Vector3(0f, 0f, 45f));
                Cut(PrimitiveType.Cylinder, new Vector3(5.2f, 1.5f, 0f), new Vector3(1.2f, 0.5f, 1.2f), new Vector3(90f, 0f, 0f));
                Cut(PrimitiveType.Sphere, new Vector3(7.4f, 1.5f, -0.15f), Vector3.one * 1.4f, Vector3.zero);
            }
            // clean quads
            {
                var b = Stage("quads");
                var w = Wall(b.GetLevels()[0], 0.3f, "Painted Cream", "Painted Cream", false, P(0, 0), R(6.4f, 0, 1.4f, 10), P(6.4f, 3f));
                w.frontMaterial = w.backMaterial = w.edgeMaterial = w.jambMaterial = M("Drywall");
                Hole(w, OpeningKind.Window, OpeningShape.Arch, 1.5f, 0.7f, 1.2f, 1.8f);
                Hole(w, OpeningKind.Window, OpeningShape.Circle, 3.8f, 1.0f, 1.3f, 1.3f);
                shown["quads"] = w;
                shown["tiling"] = w.gameObject.AddComponent<BuilderUv>();
            }
            // colliders
            {
                var b = Stage("colliders");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.3f, "Painted Cream", "Painted Cream", false, P(0, 0), P(6f, 0));
                w.jambMaterial = w.edgeMaterial = M("Painted Cream");
                Hole(w, OpeningKind.Window, OpeningShape.Rectangle, 1.3f, 0.9f, 1.2f, 1.3f);
                Hole(w, OpeningKind.Door, OpeningShape.Rectangle, 3.6f, 0f, 1f, 2.2f);
                w.frontMaterial = w.backMaterial = w.jambMaterial = w.edgeMaterial = M("Drywall");
                Floor(g, "Oak Planks", P(-0.5f, -2.6f), P(7.6f, -2.6f), P(7.6f, 0.4f), P(-0.5f, 0.4f));
                Column(g, ColumnSection.Round, ColumnPreset.Plain, 6.9f, -0.6f, "Drywall");
                Skin(RailingOps.Create(new[] { P(-0.4f, -2.5f), P(3f, -2.5f) }, false, g.transform, Vector3.zero), M("Walnut Planks"), metal, metal);
                w.colliderType = PartCollider.Simple;
                shown["colliders"] = w;
            }
            MoreStages();
            NewStages();
            LaterStages();
            for (int i = 0; i < 3; i++) BuilderSystem.RefreshAll();
            var up = levels.GetLevels()[1].transform;
            up.localPosition += Vector3.up * 1.5f;
            foreach (var kv in BuilderSystem.OpeningIssues) Debug.LogWarning($"[Deck] issue {EditorUtility.InstanceIDToObject(kv.Key)}: {kv.Value}");
            // the previews the swatches show
            AssetPreview.SetPreviewTextureCacheSize(256);
            foreach (var d in Library.Materials) AssetPreview.GetAssetPreview(M(d.name));
        }

        // ------------------------------------------------------------------ look

        static void Look()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) Object.DestroyImmediate(l.gameObject);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.965f, 0.91f);
            sun.intensity = 0.92f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.7f;
            sun.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.6f, 0.61f, 0.64f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.5f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.4f, 0.38f);
            // the same paper behind everything, for the Scene view
            var sky = new Material(Shader.Find("Skybox/Panoramic"));
            var one = new Texture2D(1, 1);
            one.SetPixel(0, 0, Paper);
            one.Apply();
            sky.SetTexture("_MainTex", one);
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Paper;
            RenderSettings.fogStartDistance = 16f;
            RenderSettings.fogEndDistance = 46f;
            // better shadows and edges for the pictures (in memory only: the asset is not saved)
            var pipe = GraphicsSettings.currentRenderPipeline;
            void Set(string name, object v)
            {
                try
                {
                    var p = pipe.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    p?.SetValue(pipe, p.PropertyType.IsEnum ? Enum.ToObject(p.PropertyType, v) : v);
                }
                catch (Exception e) { Debug.LogWarning($"[Deck] {name}: {e.Message}"); }
            }
            if (pipe != null)
            {
                Set("shadowDistance", 45f);
                Set("mainLightShadowmapResolution", 4096);
                Set("shadowCascadeCount", 2);
                Set("supportsSoftShadows", true);
                Set("msaaSampleCount", 8);
            }
            var lit = pipe != null ? pipe.defaultMaterial : new Material(Shader.Find("Standard"));
            ground = Plain(lit, new Color(0.71f, 0.695f, 0.665f), 0f);
            metal = Plain(lit, new Color(0.14f, 0.145f, 0.15f), 0.45f);
            var unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            line = new Material(unlit); Tint(line, new Color(0.12f, 0.13f, 0.15f));
            cutLine = new Material(unlit); Tint(cutLine, new Color(1f, 0.42f, 0f));
        }

        static Material Plain(Material from, Color c, float smooth)
        {
            var m = new Material(from);
            Tint(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            return m;
        }

        static void Tint(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        // ------------------------------------------------------------------ renders

        static void Renders()
        {
            Shot("cover", "cover", new Vector3(-9.5f, 5.2f, -14f), new Vector3(3.9f, 3.1f, 0f), 34f, 1920); // warms up
            Shot("cover", "cover", new Vector3(-7.5f, 3.4f, -14f), new Vector3(0.3f, 4.4f, 0f), 38f, 1920);
            Shot("cover", "bake", new Vector3(16f, 5.0f, -14.5f), new Vector3(7.1f, 4.2f, 0f), 46f);
            Shot("levels", "levels", new Vector3(-10.5f, 7.8f, -16f), new Vector3(5.2f, 5.1f, 2f), 37f);
            Shot("floors", "floors", new Vector3(-4.2f, 7.4f, -7.2f), new Vector3(3.6f, 2.6f, 2.6f), 42f);
            Shot("openings", "openings", new Vector3(2.4f, 2.6f, -11.6f), new Vector3(5.3f, 2.3f, 0f), 46f);
            Shot("models", "models", new Vector3(2.4f, 2.2f, -9.6f), new Vector3(4.5f, 2.1f, 0f), 45f);
            Shot("doors", "doors", new Vector3(1.4f, 2.9f, -8.6f), new Vector3(3.8f, 1.75f, 0f), 46f);
            Shot("stairs", "stairs", new Vector3(-2.2f, 5.6f, -9.8f), new Vector3(4.6f, 2.0f, 2f), 42f);
            Shot("railings", "railings", new Vector3(-2.4f, 4.1f, -5.2f), new Vector3(2.8f, 1.15f, 1.7f), 44f);
            Shot("roofs", "roofs", new Vector3(2.4f, 12.8f, -13.5f), new Vector3(5.3f, 2.6f, 5.2f), 42f);
            Shot("mouldings", "mouldings", new Vector3(5.2f, 1.75f, -5.6f), new Vector3(1.9f, 1.75f, 0f), 46f);
            Shot("own", "own", new Vector3(0.4f, 2.1f, -8.8f), new Vector3(3.3f, 1.75f, 0f), 44f);
            foreach (var k in new[] { "a", "b" }) Shot("presets_" + k, "presets_" + k, new Vector3(4.2f, 3.4f, -10.5f), new Vector3(5.9f, 1.35f, 0.6f), 26f, W, Super, 415);
            foreach (var k in new[] { "None", "ByMaterial", "ByLevel", "ByRoom" }) Shot("bake_" + k, "bake_" + k, new Vector3(1.6f, 9.6f, -8.4f), new Vector3(4.1f, 0.8f, 2.6f), 38f, 664, Super, 400);
            Wires("quads", line, w => w.GetComponent<BuilderWall>() != null);
            Shot("quads", "quads", new Vector3(0.6f, 2.5f, -7.2f), new Vector3(3.3f, 1.95f, 0f), 44f, W, 1);
            Wires("cutter", cutLine, w => w.GetComponent<BuilderBooleanCutter>() != null);
            Shot("cutter", "cutter", new Vector3(2.4f, 2.4f, -9.8f), new Vector3(4.5f, 1.95f, 0f), 45f, W, 1);
        }

        /// <summary>A mesh's edges as lines, a quad's diagonal left out.</summary>
        static GameObject Wire(MeshFilter mf, Material mat, float lift)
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

        static void Wires(string stage, Material mat, Func<MeshFilter, bool> which)
        {
            Only(stage); // its walls with their openings
            foreach (var mf in stages[stage].GetComponentsInChildren<MeshFilter>(true).Where(which).ToList())
                if (mf.sharedMesh != null) Wire(mf, mat, 0.003f);
        }

        static void Only(string stage)
        {
            foreach (var kv in stages) kv.Value.SetActive(kv.Key == stage);
            BuilderSystem.RefreshAll();
        }

        /// <summary>The paper, or a dark ground for pictures with the tools' light lines and labels.</summary>
        static void Backdrop(bool dark)
        {
            var c = dark ? new Color(0.2f, 0.205f, 0.215f) : Paper;
            RenderSettings.fogColor = c;
            var t = (Texture2D)RenderSettings.skybox.GetTexture("_MainTex");
            t.SetPixel(0, 0, c);
            t.Apply();
            Tint(ground, dark ? new Color(0.155f, 0.16f, 0.168f) : new Color(0.71f, 0.695f, 0.665f));
        }

        static void Shot(string stage, string name, Vector3 pos, Vector3 target, float fov, int width = W, int super = Super, int height = H)
        {
            Only(stage);
            var origin = stages[stage].transform.position;
            var go = new GameObject("Deck Camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = origin + pos;
            cam.transform.LookAt(origin + target);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Paper;
            var rt = new RenderTexture(width * super, height * super, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            Save(rt, name, false);
            cam.targetTexture = null;
            Object.DestroyImmediate(go);
        }

        static void Save(RenderTexture rt, string name, bool flip)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            if (flip)
            {
                var px = tex.GetPixels32();
                var up = new Color32[px.Length];
                for (int y = 0; y < tex.height; y++) Array.Copy(px, y * tex.width, up, (tex.height - 1 - y) * tex.width, tex.width);
                tex.SetPixels32(up);
                tex.Apply();
            }
            File.WriteAllBytes($"{Out}/{name}.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
        }

        // ------------------------------------------------------------------ windows

        /// <summary>A window's own pixels, read from the editor (whatever lies over it on the screen).</summary>
        static void Grab(EditorWindow w, string name, float height = 0f)
        {
            var parent = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(w);
            MethodInfo Find(string method, int args)
            {
                for (var t = parent.GetType(); t != null; t = t.BaseType)
                {
                    var m = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args);
                    if (m != null) return m;
                }
                return null;
            }
            var view = (Rect)parent.GetType().GetProperty("position", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy).GetValue(parent);
            float ppp = EditorGUIUtility.pixelsPerPoint;
            int pw = Mathf.RoundToInt(view.width * ppp), ph = Mathf.RoundToInt(view.height * ppp);
            Find("RepaintImmediately", 0)?.Invoke(parent, null);
            var rt = new RenderTexture(pw, ph, 0, RenderTextureFormat.ARGB32);
            Find("GrabPixels", 2).Invoke(parent, new object[] { rt, new Rect(0, 0, pw, ph) });
            Save(rt, name, SystemInfo.graphicsUVStartsAtTop);
            Debug.Log($"[Deck] {name}: {pw}x{ph} content {height}");
        }

        static void Inspectors()
        {
            Add(0.5f, () =>
            {
                inspector = ScriptableObject.CreateInstance<DeckInspector>();
                inspector.ShowPopup();
                inspector.position = new Rect(20, 0, inspector.wide * DeckInspector.Zoom, 1080);
            });
            foreach (var name in new[] { "levels", "walls", "floors", "openings", "models", "doors", "columns", "stairs", "railings", "roofs", "mouldings", "cutter", "colliders", "tiling", "tools", "toolslevel", "frame", "frameopening" })
            {
                string n = name;
                Add(0.6f, () =>
                {
                    Only(n == "tiling" ? "quads" : n == "toolslevel" ? "tools" : n.StartsWith("frame") ? "own" : n);
                    // the building's level rows need more room
                    inspector.wide = n == "levels" || n.StartsWith("tools") ? 540f : 440f;
                    inspector.position = new Rect(20, 0, inspector.wide * DeckInspector.Zoom, 1080);
                    inspector.Show(shown[n]);
                });
                Pages("insp_" + n);
            }
            // the door model's own door settings, over the Door component's
            Add(0.6f, () => { Only("doors"); inspector.Show(shown["doors"].GetComponent<BuilderOpeningModel>()); });
            Pages("insp_doormodel");
        }

        /// <summary>The inspector from the top, then from half a window further down (the slides join the two).</summary>
        static void Pages(string name)
        {
            Add(2f, () => { Grab(inspector, name, inspector.contentHeight); inspector.from = 500f; inspector.Repaint(); });
            Add(0.6f, () => { Grab(inspector, name + "_2"); inspector.from = 0f; });
        }

        static void SceneShots()
        {
            Add(0.5f, () =>
            {
                Selection.activeObject = null;
                scene = EditorWindow.CreateWindow<SceneView>();
                scene.position = new Rect(10, 40, 1236, 980);
                scene.showGrid = false;
                scene.sceneLighting = true;
                scene.sceneViewState.showFog = true;
                scene.sceneViewState.showSkybox = true;
                scene.drawGizmos = false;
                scene.overlayCanvas.overlaysEnabled = false;
                scene.cameraSettings.fieldOfView = 44f;
                SceneView.duringSceneGui += v => { if (v == scene && sceneEditor != null) Handle(sceneEditor); if (v == scene && showColliders) Colliders(); if (v == scene && preview && Event.current.type == EventType.Repaint) Call(Tool(), "DrawPreview"); };
            });
            // a wall with a corner picked: squares, middles, the round handle, the lengths and the +
            Add(0.5f, () => SceneOn("walls", "walls", new Vector3(3.7f, 1.2f, 2.9f), Quaternion.Euler(46f, 28f, 0f), 5.3f, () => PlanHandles.Select(shown["walls"], 2)));
            Add(2.5f, () => Grab(scene, "scene_walls"));
            // a column's rings
            Add(0.5f, () => SceneOn("columns", "columns", new Vector3(2.75f, 1.95f, 0f), Quaternion.Euler(6f, 12f, 0f), 2.7f, null));
            Add(2.5f, () => Grab(scene, "scene_columns"));
            // every collider in the scene, outlined in Unity's collider green
            Add(0.5f, () => { showColliders = true; SceneOn("colliders", null, new Vector3(3.5f, 1.9f, -0.9f), Quaternion.Euler(20f, 22f, 0f), 4.0f, null); });
            Add(2.5f, () => Grab(scene, "scene_colliders"));
            Add(0.2f, () => showColliders = false);
        }

        static bool showColliders;

        static void Colliders()
        {
            if (Event.current.type != EventType.Repaint) return;
            var green = new Color(0.1f, 0.75f, 0.2f);
            foreach (var c in stages["colliders"].GetComponentsInChildren<Collider>())
                using (new Handles.DrawingScope(green, c.transform.localToWorldMatrix))
                {
                    void Line(params Vector3[] p) => Handles.DrawAAPolyLine(4f, p);
                    if (c is BoxCollider b)
                    {
                        Vector3 e = b.size * 0.5f;
                        Vector3 V(float x, float y, float z) => b.center + new Vector3(e.x * x, e.y * y, e.z * z);
                        foreach (float y in new[] { -1f, 1f }) Line(V(-1, y, -1), V(1, y, -1), V(1, y, 1), V(-1, y, 1), V(-1, y, -1));
                        foreach (float x in new[] { -1f, 1f }) foreach (float z in new[] { -1f, 1f }) Line(V(x, -1, z), V(x, 1, z));
                    }
                    else if (c is CapsuleCollider k)
                    {
                        float half = Mathf.Max(0f, k.height * 0.5f - k.radius);
                        Vector3 top = k.center + Vector3.up * half, low = k.center - Vector3.up * half;
                        foreach (var q in new[] { top, low }) Handles.DrawWireDisc(q, Vector3.up, k.radius, 3f);
                        foreach (var d in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }) Line(low + d * k.radius, top + d * k.radius);
                        foreach (var axis in new[] { Vector3.right, Vector3.forward })
                        {
                            Handles.DrawWireArc(top, axis, Vector3.Cross(Vector3.up, axis), axis == Vector3.right ? -180f : 180f, k.radius, 3f);
                            Handles.DrawWireArc(low, axis, Vector3.Cross(Vector3.up, axis), axis == Vector3.right ? 180f : -180f, k.radius, 3f);
                        }
                    }
                }
        }

        static void SceneOn(string stage, string part, Vector3 pivot, Quaternion rot, float size, Action then)
        {
            Only(stage);
            if (sceneEditor != null) Object.DestroyImmediate(sceneEditor);
            sceneEditor = part != null ? Editor.CreateEditor(shown[part]) : null;
            then?.Invoke();
            scene.LookAt(stages[stage].transform.position + pivot, rot, size, false, true);
        }

        /// <summary>The part's own Scene view handles, as its editor draws them when it is selected.</summary>
        static void Handle(Editor e)
        {
            var m = e.GetType().GetMethod("OnSceneGUI", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            m?.Invoke(e, null);
        }

        static void Windows()
        {
            Add(0.5f, () =>
            {
                if (scene != null) scene.Close();
                LibraryWindow.Open();
                EditorWindow.GetWindow<LibraryWindow>().position = new Rect(40, 60, 900, 900);
                Tab(1);
            });
            Add(6f, () => Grab(EditorWindow.GetWindow<LibraryWindow>(), "win_materials"));
            Add(0.3f, () => Tab(0));
            Add(4f, () => Grab(EditorWindow.GetWindow<LibraryWindow>(), "win_openings"));
            Add(0.3f, () =>
            {
                EditorWindow.GetWindow<LibraryWindow>().Close();
                Only("cover");
                Selection.activeGameObject = stages["cover"].GetComponentInChildren<Building>().gameObject;
                BakeWindow.Open();
                EditorWindow.GetWindow<BakeWindow>().position = new Rect(60, 80, 440, 420);
            });
            Add(2f, () => Grab(EditorWindow.GetWindow<BakeWindow>(), "win_bake"));
            Add(0.2f, () => { EditorWindow.GetWindow<BakeWindow>().Close(); Selection.activeObject = null; });
        }

        // ------------------------------------------------------------------ more features

        static Material Tone(Color c) => Plain(GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : new Material(Shader.Find("Standard")), c, 0.05f);

        static void MoreStages()
        {
            Stage("room");
            // drawing on: a wall, and a T
            {
                var b = Stage("draw");
                var w = Wall(b.GetLevels()[0], 0.25f, "Red Brick", "Drywall", false, P(0, 0), P(6, 0));
                Open(w, "Casement Window", 3f, 0f);
                var t = Stage("tee");
                var w2 = Wall(t.GetLevels()[0], 0.25f, "Red Brick", "Drywall", false, P(0, 0), P(3, 0), P(6, 0));
                BuilderSystem.RefreshAll();
                var branch = WallHandles.Branch(w2, new Vector2(3f, 0f), new Vector2(3f, -3.2f));
                branch.edgeMaterial = M("Stone Trim");
                shown["tee"] = branch;
            }
            // a floor, copied upwards twice
            {
                var b = Stage("tools");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.25f, "Buff Brick", "Drywall", true, P(0, 0), P(7, 0), P(7, 5), P(0, 5));
                Wall(g, 0.15f, "Drywall", "Drywall", false, P(3.6f, 0), P(3.6f, 5));
                Open(w, "Casement Window", 1.8f, 0f);
                Open(w, "Casement Window", 5.3f, 0f);
                Open(w, "Georgian Window", 0f, 2.5f);
                BuilderSystem.RefreshAll();
                RoomOps.AddFloors(g);
                foreach (var f in g.GetComponentsInChildren<BuilderFloor>()) { f.topMaterial = M("Oak Planks"); f.edgeMaterial = M("Stone Trim"); f.bottomMaterial = M("Drywall"); }
                BuilderSystem.RefreshAll();
                var l1 = LevelOps.DuplicateLevel(g);
                LevelOps.DuplicateLevel(l1);
                shown["tools"] = b;
                shown["toolslevel"] = l1;
            }
            // an own door: boards, straps, a handle and a little roof, its frame marked
            {
                var b = Stage("own");
                var w = Wall(b.GetLevels()[0], 0.3f, "Painted Cream", "Drywall", false, P(1.6f, 0), P(7.2f, 0));
                foreach (var (x, width, height) in new[] { (3f, 0.95f, 2.0f), (5.4f, 1.7f, 2.4f) })
                {
                    var o = Hole(w, OpeningKind.Door, OpeningShape.Rectangle, x, 0f, width, height);
                    var model = OwnDoor(o.transform);
                    model.scaleToHole = true;
                    BuilderSystem.Refresh(w, true);
                    OpeningOps.FitModelToHole(o);
                    shown["frame"] = model;
                    shown["frameopening"] = o;
                }
                var loose = OwnDoor(stages["own"].transform).transform;
                loose.localPosition = new Vector3(0.3f, 0f, -1.4f);
                loose.localRotation = Quaternion.Euler(0f, 162f, 0f);
            }
            // texels: a bit of everything
            {
                var b = Stage("texel");
                var g = b.GetLevels()[0];
                var w = Wall(g, 0.3f, "Red Brick", "Red Brick", false, P(0, 0), R(6, 0, 1.5f), P(6, -3f));
                w.edgeMaterial = M("Red Brick"); w.jambMaterial = M("Red Brick");
                Hole(w, OpeningKind.Window, OpeningShape.Arch, 2.2f, 0.7f, 1.3f, 1.8f);
                Floor(g, "Floor Tiles 60", P(-0.8f, -4f), P(6.2f, -4f), P(6.2f, 0.2f), P(-0.8f, 0.2f));
                Column(g, ColumnSection.Round, ColumnPreset.Classical, 0.3f, -2.6f);
                var st = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(4.0f, 0f, -3.4f));
                st.autoRise = false; st.rise = 1.2f;
                st.stepMaterial = M("Oak Planks"); st.sideMaterial = st.undersideMaterial = M("Drywall");
                shown["texel"] = w;
            }
            // presets: the same three walls, before and after
            foreach (var k in new[] { "a", "b" })
            {
                var g = Stage("presets_" + k).GetLevels()[0];
                g.height = 2.6f;
                LevelOps.Restack(g.Building);
                var walls = new[]
                {
                    Wall(g, 0.12f, "Painted Blue Gray", "Painted Blue Gray", false, P(0, 0), P(3.4f, 0)),
                    Wall(g, 0.12f, "Painted Blue Gray", "Painted Blue Gray", false, P(4.6f, 0), R(7.4f, 0, 1.2f), P(7.4f, 2.6f)),
                    Wall(g, 0.12f, "Painted Blue Gray", "Painted Blue Gray", false, P(8.8f, 1.6f), P(8.8f, 0), P(11.8f, 0)),
                };
                Hole(walls[0], OpeningKind.Window, OpeningShape.Arch, 1.7f, 0.6f, 1.1f, 1.6f);
                Hole(walls[2], OpeningKind.Door, OpeningShape.Rectangle, 10.4f, 0f, 1f, 2.1f);
                foreach (var w in walls) w.edgeMaterial = w.jambMaterial = M("Painted Blue Gray");
                if (k == "a") continue;
                var from = Wall(g, 0.35f, "Red Brick", "Drywall", false, P(20, 0), P(23, 0));
                var preset = PresetOps.Save(from, "Brick Wall 35 cm");
                Object.DestroyImmediate(from.gameObject);
                foreach (var w in walls) PresetOps.Apply(preset, w);
                shown["presets"] = walls[0];
            }
            var pc = Column(stages["presets_b"].GetComponentInChildren<BuildingLevel>(), ColumnSection.Round, ColumnPreset.Classical, 40f, 0f);
            PresetOps.Save(pc, "Marble Column");
            Object.DestroyImmediate(pc.gameObject);
            var pr = RailingOps.Create(new[] { P(0, 40), P(3, 40) }, false, stages["presets_b"].GetComponentInChildren<BuildingLevel>().transform, Vector3.zero);
            PresetOps.Save(pr, "Balcony Railing");
            Object.DestroyImmediate(pr.gameObject);
            // the bake's ways of merging: the same plan, really baked, a colour per object
            var counts = new List<string>();
            foreach (CombineMode mode in Enum.GetValues(typeof(CombineMode)))
            {
                var b = Stage("bake_" + mode);
                var g = b.GetLevels()[0];
                g.height = 2.4f; LevelOps.Restack(b);
                var w = Wall(g, 0.25f, "Red Brick", "Drywall", true, P(0, 0), P(8.2f, 0), P(8.2f, 5.4f), P(0, 5.4f));
                var w1 = Wall(g, 0.15f, "Drywall", "Drywall", false, P(4.6f, 0), P(4.6f, 5.4f));
                Wall(g, 0.15f, "Drywall", "Drywall", false, P(4.6f, 2.7f), P(8.2f, 2.7f));
                Open(w, "Casement Window", 1.3f, 0f);
                Open(w, "Oak Front Door", 3.2f, 0f);
                Open(w, "Casement Window", 6.4f, 0f);
                Open(w, "Georgian Window", 0f, 2.7f);
                foreach (var (x, z) in new[] { (1.3f, 1.6f), (1.3f, 3.8f), (3.3f, 1.6f), (3.3f, 3.8f) }) Column(g, ColumnSection.Round, ColumnPreset.Classical, x, z);
                var st = StairOps.Create(StairPreset.Straight, g.transform, new Vector3(5.9f, 0f, 0.3f));
                st.autoRise = false; st.rise = 1.2f; st.going = 0.25f; st.stepMaterial = M("Oak Planks"); st.sideMaterial = M("Drywall");
                Skin(RailingOps.Create(new[] { P(5.4f, 4.2f), P(7.4f, 4.2f) }, false, g.transform, Vector3.zero), metal, metal, metal);
                BuilderSystem.RefreshAll();
                RoomOps.AddFloors(g);
                foreach (var f in g.GetComponentsInChildren<BuilderFloor>()) { f.topMaterial = M("Oak Planks"); f.edgeMaterial = f.bottomMaterial = M("Stone Trim"); }
                for (int i = 0; i < 2; i++) BuilderSystem.RefreshAll();
                BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = mode });
                var rs = b.GetComponentsInChildren<MeshRenderer>().Where(r => r.GetComponent<MeshFilter>() != null && r.GetComponent<MeshFilter>().sharedMesh != null).ToList();
                for (int i = 0; i < rs.Count; i++)
                {
                    var c = Tone(Color.HSVToRGB((0.05f + i * 0.381966f) % 1f, 0.55f, 0.86f));
                    rs[i].sharedMaterials = rs[i].sharedMaterials.Select(_ => c).ToArray();
                }
                counts.Add($"{mode} {rs.Count}");
            }
            File.WriteAllLines($"{Out}/bake.txt", counts);
        }

        /// <summary>A door made of plain objects, the way an own model would be, with an Opening Frame on it.</summary>
        static BuilderOpeningFrame OwnDoor(Transform parent)
        {
            var root = new GameObject("My Barn Door");
            root.transform.SetParent(parent, false);
            void Box(Vector3 c, Vector3 size, Material m, float turn = 0f)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = c; g.transform.localScale = size; g.transform.localRotation = Quaternion.Euler(0f, 0f, turn);
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
            }
            var wood = M("Wood Cladding"); var dark = M("Walnut Planks");
            Box(new Vector3(-0.46f, 1f, 0f), new Vector3(0.08f, 2f, 0.34f), dark);
            Box(new Vector3(0.46f, 1f, 0f), new Vector3(0.08f, 2f, 0.34f), dark);
            Box(new Vector3(0f, 1.96f, 0f), new Vector3(1f, 0.08f, 0.34f), dark);
            Box(new Vector3(0f, 0.96f, 0.02f), new Vector3(0.84f, 1.9f, 0.05f), wood);
            foreach (float y in new[] { 0.22f, 0.96f, 1.7f }) Box(new Vector3(0f, y, 0.06f), new Vector3(0.84f, 0.1f, 0.04f), dark);
            Box(new Vector3(0f, 0.59f, 0.06f), new Vector3(0.09f, 0.98f, 0.035f), dark, -48f);
            Box(new Vector3(0f, 1.33f, 0.06f), new Vector3(0.09f, 0.98f, 0.035f), dark, -48f);
            Box(new Vector3(0.36f, 1.0f, 0.11f), new Vector3(0.03f, 0.26f, 0.05f), metal);
            foreach (float y in new[] { 0.22f, 1.7f }) Box(new Vector3(-0.3f, y, 0.085f), new Vector3(0.24f, 0.05f, 0.02f), metal);
            var frame = root.AddComponent<BuilderOpeningFrame>();
            frame.size = new Vector2(1f, 2f);
            return frame;
        }

        static void SetField(object o, string field, object value) =>
            o.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(o, value);

        static void Call(object o, string method, params object[] args) =>
            o.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).First(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(o, args);

        static DrawTool drawTool;
        static bool preview;
        static DrawTool Tool() => drawTool != null ? drawTool : drawTool = ScriptableObject.CreateInstance<DrawTool>();

        /// <summary>The draw tool in the middle of drawing, as its own code shows it.</summary>
        static void Drawing(DrawTool.Mode mode, Vector3 origin, Vector3[] points, Vector3 hover, string typed, params (Vector3, Vector3)[] guides)
        {
            DrawTool.CurrentMode = mode;
            var tool = Tool();
            var list = (List<Vector3>)typeof(DrawTool).GetField("points", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tool);
            list.Clear();
            list.AddRange(points.Select(p => p + origin));
            SetField(tool, "hover", hover + origin);
            SetField(tool, "hoverValid", true);
            SetField(tool, "typed", typed);
            SetField(tool, "snapped", new DrawSnap.Result { p = hover + origin, guides = guides.Select(g => (g.Item1 + origin, g.Item2 + origin)).ToList() });
        }

        /// <summary>The draw tool's panel (it draws itself 200 points above the Scene view's bottom).</summary>
        static void ToolPanel(string name)
        {
            Add(0.3f, () =>
            {
                inspector.wide = 440f;
                inspector.position = new Rect(20, 0, 880, 1080);
                inspector.Show(() => Call(Tool(), "DrawPanel", scene));
                inspector.from = scene.position.height - 204f;
            });
            Add(1f, () => { Grab(inspector, name); inspector.from = 0f; });
        }

        static void MoreScenes()
        {
            // a room: one drawn, the next between its two clicks
            Add(0.5f, () =>
            {
                sceneEditor = null;
                SceneOn("room", null, new Vector3(4.7f, 1.6f, 2.2f), Quaternion.Euler(42f, -20f, 0f), 5.4f, null);
                Backdrop(false);
            });
            Add(0.6f, () =>
            {
                var o = stages["room"].transform.position;
                Drawing(DrawTool.Mode.Room, o, new[] { new Vector3(0f, 0f, 0f), new Vector3(4.5f, 0f, 4f) }, Vector3.zero, "");
                Call(Tool(), "Finish", true);
                var w = stages["room"].GetComponentInChildren<BuilderWall>();
                w.frontMaterial = M("Red Brick"); w.backMaterial = M("Drywall"); w.edgeMaterial = M("Stone Trim"); w.jambMaterial = M("Drywall");
                w.autoHeight = false; w.height = 2.2f;
                var f = stages["room"].GetComponentInChildren<BuilderFloor>();
                f.topMaterial = M("Oak Planks"); f.edgeMaterial = M("Stone Trim");
                BuilderSystem.Refresh(w, true);
                // the room's middle is its origin: its front wall runs along z = -(depth + thickness) / 2
                var room = w.GetComponentInParent<BuilderRoom>();
                float front = -(room.depth + room.thickness) * 0.5f;
                Open(w, "Interior Door", -1.05f, front);
                Open(w, "Casement Window", 0.85f, front, 0.6f);
                BuilderSystem.RefreshAll();
                Selection.activeObject = null;
                shown["room"] = f;
                shown["roomobj"] = room;
                sceneEditor = Editor.CreateEditor(room); // its blue square and size cubes
            });
            Add(0.6f, () =>
            {
                Selection.activeObject = null;
                preview = true;
                Drawing(DrawTool.Mode.Room, stages["room"].transform.position, new[] { new Vector3(5.5f, 0f, 0f) }, new Vector3(9.5f, 0f, 4f), "");
            });
            Add(1.2f, () => Grab(scene, "scene_room"));
            ToolPanel("tool_room");
            // drawing on from a wall: its corner, a guide and a typed length
            Add(0.5f, () =>
            {
                scene.position = new Rect(10, 40, 676, 857);
                SceneOn("draw", null, new Vector3(3f, 1.0f, -1.6f), Quaternion.Euler(50f, 14f, 0f), 3.9f, null);
            });
            Add(0.6f, () => Drawing(DrawTool.Mode.Walls, stages["draw"].transform.position, new[] { new Vector3(6f, 0f, 0f), new Vector3(6f, 0f, -3.5f) }, new Vector3(0f, 0f, -3.5f), "6",
                (new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, -3.5f))));
            Add(1.2f, () => Grab(scene, "scene_draw"));
            ToolPanel("tool_walls");
            Add(0.3f, () => preview = false);
            // a T pulled out of a wall's middle
            Add(0.5f, () => SceneOn("tee", "tee", new Vector3(3.1f, 1.0f, -1.2f), Quaternion.Euler(44f, 20f, 0f), 3.9f, () => PlanHandles.Select(shown["tee"], 1)));
            Add(1.5f, () => Grab(scene, "scene_tee"));
            // levels: the top one a ghost
            Add(0.5f, () =>
            {
                var b = (Building)shown["tools"];
                scene.position = new Rect(10, 40, 1236, 980);
                SceneOn("tools", null, new Vector3(3.6f, 5.9f, 2.2f), Quaternion.Euler(28f, 30f, 0f), 8.2f, null);
                sceneEditor = null;
                LevelOps.SetGhost(b.GetLevels()[2], true);
                LevelOps.SetLocked(b.GetLevels()[0], true);
            });
            Add(1.5f, () => Grab(scene, "scene_tools"));
            PagesOf("insp_tools_ghost", () => inspector.Show(shown["tools"]), 540f);
            Add(0.2f, () => { Backdrop(false); var b = (Building)shown["tools"]; LevelOps.SetHidden(b.GetLevels()[2], false); LevelOps.SetLocked(b.GetLevels()[0], false); });
            // texels: as it is, and as a checker
            Add(0.5f, () => SceneOn("texel", null, new Vector3(2.9f, 1.4f, -1.6f), Quaternion.Euler(27f, -16f, 0f), 4.4f, null));
            Add(1.5f, () => { Grab(scene, "scene_texel"); TexelChecker.Enabled = true; });
            Add(1.5f, () => { Grab(scene, "scene_texel_on"); TexelChecker.Enabled = hadChecker; });
            PagesOf("tool_texel", () =>
            {
                var info = (string)typeof(TexelChecker).GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { shown["texel"].gameObject });
                var page = (SettingsProvider)typeof(BuilderSettings).Assembly.GetType("BasicBuilder.EditorTools.BuilderSettingsProvider")
                    .GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
                inspector.Show(() => { GUILayout.Space(6f); GUILayout.Label(info, EditorStyles.helpBox); GUILayout.Space(10f); page.guiHandler(""); });
            });
            // the toolbar over a house
            Add(0.5f, () =>
            {
                SceneOn("cover", null, new Vector3(5.8f, 4.3f, 1.5f), Quaternion.Euler(12f, 26f, 0f), 8.4f, null);
                scene.overlayCanvas.overlaysEnabled = true;
                var all = (System.Collections.IEnumerable)scene.overlayCanvas.GetType().GetProperty("overlays", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(scene.overlayCanvas);
                foreach (UnityEditor.Overlays.Overlay o in all)
                {
                    bool ours = o.id == BuilderOverlay.Id;
                    o.displayed = ours;
                    if (!ours) continue;
                    o.collapsed = false;
                    o.Undock();
                    o.floatingPosition = new Vector2(20f, 880f);
                }
            });
            Add(2f, () => Grab(scene, "scene_toolbar"));
            Add(0.3f, () => scene.overlayCanvas.overlaysEnabled = false);
            PagesOf("win_quick", () =>
            {
                var w = ScriptableObject.CreateInstance<QuickStartWindow>();
                inspector.Show(() => Call(w, "OnGUI"));
            });
            PagesOf("win_presets", () =>
            {
                Only("presets_b");
                Selection.activeGameObject = shown["presets"].gameObject;
                var w = ScriptableObject.CreateInstance<LibraryWindow>();
                inspector.Show(() => Call(w, "Presets"));
            });
            PagesOf("win_bakebig", () =>
            {
                Only("cover");
                Selection.activeGameObject = stages["cover"].GetComponentInChildren<Building>().gameObject;
                var w = ScriptableObject.CreateInstance<BakeWindow>();
                inspector.Show(() => Call(w, "OnGUI"));
            });
            Add(0.2f, () => Selection.activeObject = null);
        }

        /// <summary>Something else in the inspector's window, in its two pages.</summary>
        static void PagesOf(string name, Action show, float wide = 440f)
        {
            Add(0.5f, () =>
            {
                inspector.wide = wide;
                inspector.position = new Rect(20, 0, wide * DeckInspector.Zoom, 1080);
                show();
            });
            Pages(name);
        }

        /// <summary>The house as an OBJ, and in one plain colour with its quads.</summary>
        static void Last()
        {
            Add(0.5f, () =>
            {
                Only("cover");
                var house = stages["cover"].GetComponentInChildren<Building>().gameObject;
                Directory.CreateDirectory($"{Out}/export");
                int n = ExportOps.WriteObj($"{Out}/export/House.obj", new[] { house });
                Debug.Log($"[Deck] exported {n} meshes");
                var clay = Tone(new Color(0.9f, 0.89f, 0.87f));
                foreach (var r in house.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => clay).ToArray();
                foreach (var mf in house.GetComponentsInChildren<MeshFilter>().ToList())
                    if (mf.sharedMesh != null) Wire(mf, line, 0.004f);
                Shot("cover", "export", new Vector3(16f, 5.0f, -14.5f), new Vector3(7.1f, 4.2f, 0f), 46f, W, 1);
            });
        }

        static void Tab(int i)
        {
            var w = EditorWindow.GetWindow<LibraryWindow>();
            typeof(LibraryWindow).GetField("tab", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(w, i);
            w.Repaint();
        }
    }
}
