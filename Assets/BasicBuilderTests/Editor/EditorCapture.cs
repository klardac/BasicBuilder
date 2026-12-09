using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// Screenshots of the editor itself (Scene view with its handles, inspectors, the Library) for the presentation:
    /// run the editor (not batch mode) with -executeMethod BasicBuilder.Tests.EditorCapture.Run. Writes Logs/edcap.
    /// </summary>
    public static class EditorCapture
    {
        const string Out = "Logs/edcap";
        static readonly List<(int wait, Action act)> steps = new List<(int, Action)>();
        static int index, waited;
        static Building b;
        static BuilderWall wall, inner, upper;
        static BuilderRoof roof;
        static BuilderColumn column;
        static BuilderFloor floor;
        static BuilderOpening door;

        public static void Run()
        {
            Directory.CreateDirectory(Out);
            steps.Clear();
            Add(10, () => Library.Install());
            Add(30, Setup);
            Add(30, () => Grab(EditorGUIUtility.GetMainWindowPosition(), "ed_main"));
            // the inspectors
            foreach (var (pick, name) in new (Func<UnityEngine.Object>, string)[]
            {
                (() => wall.gameObject, "wall"), (() => door.gameObject, "opening"), (() => roof.gameObject, "roof"),
                (() => column.gameObject, "column"), (() => b.gameObject, "building"), (() => floor.gameObject, "floor"),
            })
            {
                Add(5, () => Selection.activeObject = pick());
                Add(60, () => Grab(EditorGUIUtility.GetMainWindowPosition(), "ed_insp_" + name));
            }
            // editing: handles of a wall, a roof and a column (the upper level hidden for the ground floor's)
            Add(5, () => { LevelOps.SetHidden(b.GetLevels()[1], true); Select(wall); View(new Vector3(4f, 0.5f, 3f), Quaternion.Euler(45f, -30f, 0f), 6.5f); });
            Add(60, () => Grab(Scene(), "ed_wall_handles"));
            // wall and floor editing squares, the Scene view maximized so they read well
            Add(5, () => { Scene().maximized = true; Select(wall); View(new Vector3(4f, 0.5f, 3f), Quaternion.Euler(48f, -28f, 0f), 8.5f); });
            Add(80, () => Grab(Scene(), "ed_wall_edit_big"));
            Add(5, () => { Select(floor); View(new Vector3(4f, 0f, 3f), Quaternion.Euler(48f, -28f, 0f), 8.5f); });
            Add(80, () => Grab(Scene(), "ed_floor_edit_big"));
            Add(5, () => Scene().maximized = false);
            Add(5, () => { LevelOps.SetHidden(b.GetLevels()[1], false); Select(roof); View(new Vector3(4f, 4f, 3f), Quaternion.Euler(40f, -35f, 0f), 7f); });
            Add(60, () => Grab(Scene(), "ed_roof_handles"));
            Add(5, () => { LevelOps.SetHidden(b.GetLevels()[1], true); Select(column); View(column.transform.position + Vector3.up * 1.4f, Quaternion.Euler(10f, -30f, 0f), 2.2f); });
            Add(60, () => Grab(Scene(), "ed_column_handles"));
            // levels: the building's inspector and a ghost level
            Add(5, () =>
            {
                LevelOps.SetHidden(b.GetLevels()[1], false);
                LevelOps.SetGhost(b.GetLevels()[1], true);
                Select(b);
                View(new Vector3(4f, 2f, 3f), Quaternion.Euler(30f, -35f, 0f), 9f);
            });
            Add(60, () => { Grab(Scene(), "ed_ghost"); Grab(EditorGUIUtility.GetMainWindowPosition(), "ed_main_levels"); });
            Add(5, () => LevelOps.SetHidden(b.GetLevels()[1], false));
            // box colliders
            Add(5, () =>
            {
                BuilderSettings.instance.colliders = ColliderMode.Boxes;
                BuilderSystem.RefreshAll();
            });
            Add(20, () =>
            {
                LevelOps.SetHidden(b.GetLevels()[1], true);
                var boxes = wall.GetComponentsInChildren<BoxCollider>().Select(c => (UnityEngine.Object)c.gameObject).ToArray();
                Selection.objects = boxes;
                View(new Vector3(4f, 1.5f, 0f), Quaternion.Euler(20f, -25f, 0f), 6f);
            });
            Add(60, () => Grab(Scene(), "ed_box_colliders"));
            Add(5, () => { BuilderSettings.instance.colliders = ColliderMode.Mesh; BuilderSystem.RefreshAll(); });
            // own model with its frame
            Add(5, () =>
            {
                Selection.activeGameObject = door.GetComponentInChildren<BuilderOpeningFrame>().gameObject;
                View(door.transform.position + Vector3.up * 1.1f, Quaternion.Euler(10f, -25f, 0f), 2.4f);
            });
            Add(60, () => { Grab(Scene(), "ed_frame"); Grab(EditorGUIUtility.GetMainWindowPosition(), "ed_main_frame"); });
            // the library window, put over the main window
            Add(5, () =>
            {
                LibraryWindow.Open();
                var m = EditorGUIUtility.GetMainWindowPosition();
                var lw = EditorWindow.GetWindow<LibraryWindow>();
                lw.position = new Rect(m.x + 120, m.y + 120, 760, 620);
                Tab(0);
                lw.Focus();
            });
            Add(80, () => Grab(EditorWindow.GetWindow<LibraryWindow>(), "ed_library_openings"));
            Add(5, () => Tab(1));
            Add(120, () => Grab(EditorWindow.GetWindow<LibraryWindow>(), "ed_library_materials"));
            Add(5, () =>
            {
                PresetOps.Save(wall, "Brick Wall 25 cm");
                PresetOps.Save(column, "Classical Column");
                PresetOps.Save(roof, "Hip Roof Clay");
                Selection.activeGameObject = inner.gameObject;
                Tab(2);
            });
            Add(60, () => Grab(EditorWindow.GetWindow<LibraryWindow>(), "ed_presets"));
            Add(5, () =>
            {
                AssetDatabase.DeleteAsset(Library.Folder);
                AssetDatabase.DeleteAsset(PresetOps.Folder);
                foreach (var lw in Resources.FindObjectsOfTypeAll<LibraryWindow>()) lw.Close();
                Debug.Log("[Capture] done");
                EditorApplication.Exit(0);
            });
            index = 0; waited = 0;
            EditorApplication.update += Tick;
        }

        static void Add(int wait, Action act) => steps.Add((wait, act));

        static void Tick()
        {
            if (index >= steps.Count) { EditorApplication.update -= Tick; return; }
            SceneView.RepaintAll();
            foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>()) w.Repaint();
            if (waited++ < steps[index].wait) return;
            waited = 0;
            try { steps[index].act(); }
            catch (Exception e) { Debug.LogError("[Capture] step " + index + ": " + e); }
            index++;
        }

        static void Setup()
        {
            foreach (var lw in Resources.FindObjectsOfTypeAll<LibraryWindow>()) lw.Close(); // left open by an earlier run
            var sv = Scene();
            sv.cameraMode = SceneView.GetBuiltinCameraMode(DrawCameraMode.Textured);
            sv.Focus();
            Inspector().Show();
            b = LevelOps.CreateBuilding("Capture Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.AddLevel(b, true);
            LevelOps.Restack(b);
            var g = b.GetLevels()[0];
            var u = b.GetLevels()[1];
            wall = PartOps.CreateWall(new[] { P(0, 0), P(8, 0), new PlanPoint(new Vector2(8, 6), 1.5f, 8), P(0, 6) }, true, g.transform, 0.25f);
            inner = PartOps.CreateWall(new[] { P(4, 0), P(4, 6) }, false, g.transform, 0.15f);
            floor = PartOps.CreateFloor(new[] { P(-0.5f, -0.5f), P(8.5f, -0.5f), new PlanPoint(new Vector2(8.5f, 6.5f), 1.8f, 8), P(-0.5f, 6.5f) }, g.transform);
            upper = PartOps.CreateWall(new[] { P(0, 0), P(8, 0), P(8, 6), P(0, 6) }, true, u.transform, 0.25f);
            roof = RoofOps.OnWall(upper);
            roof.type = RoofType.Hip;
            column = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, g.transform, new Vector3(2f, 0f, -1.5f));
            Opening(wall, new Vector3(2f, 0.9f, 0f), OpeningKind.Window, 1.2f, 1.4f);
            door = Opening(wall, new Vector3(6f, 0f, 0f), OpeningKind.Door, 1.0f, 2.1f);
            // an own door model: a leaf and a handle, with its frame marked
            var model = new GameObject("My Door Model");
            model.transform.SetParent(door.transform, false);
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Leaf";
            leaf.transform.SetParent(model.transform, false);
            leaf.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            leaf.transform.localScale = new Vector3(1f, 2.1f, 0.05f);
            var handle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            handle.name = "Handle";
            handle.transform.SetParent(model.transform, false);
            handle.transform.localPosition = new Vector3(0.38f, 1f, -0.06f);
            handle.transform.localScale = Vector3.one * 0.08f;
            var frame = model.AddComponent<BuilderOpeningFrame>();
            frame.size = new Vector2(1f, 2.1f);
            frame.scaleToHole = true;
            // the library's materials, so the pictures look like a real project
            foreach (var w in new[] { wall, inner, upper }) { w.frontMaterial = Library.Mat("Red Brick"); w.backMaterial = Library.Mat("Painted Cream"); w.edgeMaterial = Library.Mat("Stone Trim"); w.jambMaterial = Library.Mat("Stone Trim"); }
            inner.frontMaterial = inner.backMaterial = Library.Mat("Painted Wall");
            upper.frontMaterial = Library.Mat("Painted Cream");
            foreach (var f in g.GetComponentsInChildren<BuilderFloor>()) { f.topMaterial = Library.Mat("Oak Planks"); f.edgeMaterial = Library.Mat("Concrete Floor"); }
            roof.roofMaterial = Library.Mat("Clay Roof Tiles"); roof.edgeMaterial = Library.Mat("Frame White"); roof.undersideMaterial = Library.Mat("Painted Wall");
            column.material = column.trimMaterial = column.capMaterial = Library.Mat("Stone Trim");
            leaf.GetComponent<MeshRenderer>().sharedMaterial = Library.Mat("Door Walnut");
            handle.GetComponent<MeshRenderer>().sharedMaterial = Library.Mat("Frame Anthracite");
            BuilderSystem.RefreshAll();
            BuilderSystem.RefreshAll();
        }

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        static BuilderOpening Opening(BuilderWall w, Vector3 local, OpeningKind kind, float width, float height)
        {
            var go = new GameObject(kind.ToString());
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = local;
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind; o.width = width; o.height = height;
            return o;
        }

        static void Select(Component c) => Selection.activeGameObject = c.gameObject;

        static SceneView Scene()
        {
            var sv = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            sv.drawGizmos = true;
            return sv;
        }

        static void View(Vector3 pivot, Quaternion rot, float size)
        {
            var sv = Scene();
            sv.LookAt(pivot, rot, size, false, true);
            sv.Repaint();
        }

        static EditorWindow Inspector() =>
            EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.InspectorWindow"));

        static void Tab(int i)
        {
            var w = EditorWindow.GetWindow<LibraryWindow>();
            typeof(LibraryWindow).GetField("tab", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(w, i);
            w.Repaint();
        }

        /// <summary>The window's pixels as they are on the screen.</summary>
        static void Grab(EditorWindow w, string name) => Grab(w.position, name);

        static void Grab(Rect r, string name)
        {
            float ppp = EditorGUIUtility.pixelsPerPoint;
            int pw = Mathf.RoundToInt(r.width * ppp), ph = Mathf.RoundToInt(r.height * ppp);
            var px = InternalEditorUtility.ReadScreenPixel(new Vector2(r.x, r.y) * ppp, pw, ph);
            var tex = new Texture2D(pw, ph, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes($"{Out}/{name}.png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log($"[Capture] {name}: {r} x{ppp}");
        }
    }
}
