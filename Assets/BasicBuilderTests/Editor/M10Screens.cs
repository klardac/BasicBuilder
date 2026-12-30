using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M10.1 / M10.2 screenshots (for the review): a windowed editor (-executeMethod BasicBuilder.Tests.M10Screens.Run) opens a
    /// house, the Basic Builder window and a Scene view of its own, selects a wall face, a window, a door, a chair and the roof,
    /// and saves what is on the screen to BB_SHOTS_OUT (default D:\Unity Projects\BB3-results), then quits. M10.6: Unity's
    /// collider gizmos off for the shots (Astra: a review picture without the green lines), the light skin for two window
    /// shots; both as they were before it quits.
    /// </summary>
    public static class M10Screens
    {
        static IEnumerator running;
        const string Phase = "BasicBuilder.M10Screens.Phase";
        static bool switching; // the skin changes: Unity loads the scripts again, the next phase goes on after it

        // M10.6: a skin switch reloads the scripts; the shots go on in phases: the dark ones, the light ones, the dark skin and
        // Unity's collider gizmos back (the state this editor was in), then it quits
        public static void Run()
        {
            if (!EditorGUIUtility.isProSkin) { SessionState.SetString(Phase, "dark"); SwitchSkin(); return; }
            Start(All());
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            string phase = SessionState.GetString(Phase, "");
            if (phase.Length == 0) return;
            EditorApplication.delayCall += () =>
            {
                if (phase == "dark") Start(All());
                else if (phase == "light") Start(Light());
                else Finish();
            };
        }

        static void Start(IEnumerator e)
        {
            running = e;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            bool more;
            try { more = running.MoveNext(); }
            catch (Exception e) { Debug.LogError("[Screens] " + e); more = false; switching = false; }
            if (more) return;
            EditorApplication.update -= Tick;
            if (!switching) Finish();
        }

        static void Next(string phase)
        {
            SessionState.SetString(Phase, phase);
            switching = true;
            SwitchSkin();
        }

        // the dark skin and the collider gizmos back, then quit
        static void Finish()
        {
            if (!EditorGUIUtility.isProSkin) { SessionState.SetString(Phase, "end"); SwitchSkin(); return; }
            foreach (var type in Colliders) if (GizmoUtility.TryGetGizmoInfo(type, out _)) GizmoUtility.SetGizmoEnabled(type, true);
            SessionState.EraseString(Phase);
            Debug.Log("[Screens] done: dark skin, collider gizmos on");
            EditorApplication.Exit(0);
        }

        static string Out => Environment.GetEnvironmentVariable("BB_SHOTS_OUT") is string s && s.Length > 0 ? s : @"D:\Unity Projects\BB3-results";

        static IEnumerable Wait(int frames, params EditorWindow[] windows)
        {
            for (int i = 0; i < frames; i++)
            {
                foreach (var w in windows) if (w != null) w.Repaint();
                SceneView.RepaintAll();
                yield return null;
            }
        }

        static void Shot(string name, EditorWindow w)
        {
            float ppp = EditorGUIUtility.pixelsPerPoint;
            var r = w.position;
            // the window's tab is above its position: the bottom as far again
            int width = Mathf.RoundToInt(r.width * ppp), height = Mathf.RoundToInt((r.height + 24f) * ppp);
            var pixels = InternalEditorUtility.ReadScreenPixel(r.position * ppp, width, height);
            var t = new Texture2D(width, height, TextureFormat.RGB24, false);
            t.SetPixels(pixels);
            t.Apply();
            string path = Path.Combine(Out, name + ".png");
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            Debug.Log("[Screens] " + path);
        }

        // the editor's other skin (light / dark): Unity's own switch, not public in Unity 6
        static void SwitchSkin()
        {
            foreach (var type in new[] { typeof(InternalEditorUtility), typeof(EditorGUIUtility), typeof(EditorApplication) })
                foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    if (m.Name.StartsWith("SwitchSkin") && m.GetParameters().Length == 0) { m.Invoke(null, null); Debug.Log("[Screens] skin: " + type.Name + "." + m.Name); return; }
            Debug.LogWarning("[Screens] no skin switch found: the light skin's shots are dark");
        }

        static readonly Type[] Colliders = { typeof(MeshCollider), typeof(BoxCollider), typeof(CapsuleCollider), typeof(SphereCollider) };

        // Unity's collider gizmos off while the shots are taken (on again at the end: as this editor had them)
        static void CollidersOff()
        {
            foreach (var type in Colliders) if (GizmoUtility.TryGetGizmoInfo(type, out _)) GizmoUtility.SetGizmoEnabled(type, false);
            // Unity does not list them for a scene's hidden holders: the shots' own views without gizmos (Unity's global
            // settings untouched), as the Gizmos button does
            foreach (var v in Resources.FindObjectsOfTypeAll<SceneView>()) v.drawGizmos = false;
        }

        static IEnumerator All()
        {
            const string P = "m10c-"; // M10.6's shots
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            // the largest room (the hall is narrow)
            float Area(PlanRoom r)
            {
                var q = PlanGeometry.RoomOutline(d.Plan, r);
                float a = 0f;
                for (int i = 0; i < q.Count; i++) { var u = q[i].position; var v = q[(i + 1) % q.Count].position; a += u.x * v.y - v.x * u.y; }
                return Mathf.Abs(a) * 0.5f;
            }
            var big = d.Plan.rooms.FindAll(r => r.level == d.Plan.levels[0].id);
            big.Sort((x, y) => Area(y).CompareTo(Area(x)));
            var room = big[0].id;
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Sofa);
            var chair = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair);
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Table);
            PlanMeshes.Build(d);
            // M10.5a: the scene's camera and light out of the shots (their icons crowded the view)
            if (Camera.main != null) Camera.main.transform.position = new Vector3(0f, 40f, -90f);
            var sun = UnityEngine.Object.FindFirstObjectByType<Light>();
            if (sun != null) sun.transform.position = new Vector3(20f, 50f, -100f);
            yield return null;

            // every window above the screen's bottom (a taskbar shown there would be in the shots)
            var window = ScriptableObject.CreateInstance<BasicBuilderWindow>();
            window.Show();
            window.position = new Rect(40f, 80f, 560f, 700f);
            var view = ScriptableObject.CreateInstance<SceneView>();
            view.Show();
            view.position = new Rect(620f, 80f, 1080f, 700f);
            foreach (var e in Wait(30, window, view)) yield return e;
            CollidersOff(); // M10.6: once the colliders are in the scene (Unity knows their gizmos only then)
            foreach (var e in Wait(10, window, view)) yield return e;

            var p = d.Plan;
            var edge = p.walls[0].corners[0].edge;
            // a ground floor window (an upper one is under the roof's overhang)
            int win = p.openings.FindIndex(o => o.kind == OpeningKind.Window && BuildingPlanOps.Wall(p, o.wall)?.level == p.levels[0].id), door = p.openings.FindIndex(o => o.kind == OpeningKind.Door);
            var shots = new (string name, PartId id, BasicBuilderWindow.Tool tool, float size)[]
            {
                ("wall", edge, BasicBuilderWindow.Tool.Build, 9f),
                ("window", win >= 0 ? p.openings[win].id : PartId.None, BasicBuilderWindow.Tool.Openings, 6f),
                ("door", door >= 0 ? p.openings[door].id : PartId.None, BasicBuilderWindow.Tool.Openings, 6f),
                ("furniture", chair, BasicBuilderWindow.Tool.Furniture, 1.6f), // the camera in the room
                ("roof", p.roofs.Count > 0 ? p.roofs[0].id : PartId.None, BasicBuilderWindow.Tool.Materials, 14f),
            };
            foreach (var (name, id, tool, size) in shots)
            {
                if (id.IsNone || !d.TryFind(id, out var part)) { Debug.Log("[Screens] none for " + name); continue; }
                DirectEdit.SelectId(d, id);
                window.tool = tool;
                if (ContextToolbar.Anchor(d, part, out var at))
                {
                    var turn = Quaternion.Euler(part.kind == PartKind.Opening ? 10f : 28f, 35f, 0f); // an opening from its height: nothing over it
                    if (part.kind == PartKind.Furniture)
                    {
                        // from the room's middle (the house's), looking at the piece: no wall between
                        var c = d.GetComponent<MeshRenderer>().bounds.center;
                        var look = new Vector3(at.x - c.x, 0f, at.z - c.z);
                        turn = Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look.normalized : Vector3.forward) * Quaternion.Euler(30f, 0f, 0f);
                    }
                    view.LookAt(at - Vector3.up * 0.8f, turn, size, false, true);
                }
                foreach (var e in Wait(40, window, view)) yield return e;
                view.Focus();
                foreach (var e in Wait(5, window, view)) yield return e;
                Shot(P + name + "-scene", view);
                Debug.Log($"[Screens] {name}: furniture drawn {PlanFurnitureDraw.DrawnItems}, selection {Selection.activeGameObject}, items {PlanFurnitureDraw.Items(d).Count}");
                window.Focus();
                foreach (var e in Wait(5, window, view)) yield return e;
                Shot(P + name + "-window", window);
            }
            // M10.5: the window's catalogue (the chair selected: a click replaces it), the Build tiles, a search
            DirectEdit.SelectId(d, chair);
            window.tool = BasicBuilderWindow.Tool.Furniture;
            window.Focus();
            foreach (var e in Wait(30, window, view)) yield return e;
            Shot(P + "catalogue-window", window);
            window.tool = BasicBuilderWindow.Tool.Build;
            DrawTool.Activate(DrawTool.Mode.Walls); // M10.6: the active tool's tile lit
            foreach (var e in Wait(10, window)) yield return e;
            Shot(P + "build-window", window);
            UnityEditor.EditorTools.ToolManager.RestorePreviousPersistentTool();
            window.search = "chair";
            foreach (var e in Wait(20, window)) yield return e;
            Shot(P + "search-window", window);
            window.search = "window";
            foreach (var e in Wait(30, window)) yield return e;
            Shot(P + "search2-window", window);
            window.search = "";
            // M10.6: the library's tabs in the catalogue's tiles
            DirectEdit.SelectId(d, edge);
            foreach (var (tool, name) in new[] { (BasicBuilderWindow.Tool.Openings, "openings"), (BasicBuilderWindow.Tool.Materials, "materials"), (BasicBuilderWindow.Tool.Presets, "presets") })
            {
                window.tool = tool;
                foreach (var e in Wait(40, window)) yield return e;
                Shot(P + name + "-window", window);
            }
            // interior editing: the ground level alone, no roof, the chair selected, from above
            ViewCommands.HideRoofs(true);
            PlanMeshes.Isolate(d, p.levels[0].id);
            DirectEdit.SelectId(d, chair);
            var c0 = d.GetComponent<MeshRenderer>().bounds.center;
            view.LookAt(new Vector3(c0.x, 1f, c0.z), Quaternion.Euler(55f, 30f, 0f), 7f, false, true);
            view.Focus();
            foreach (var e in Wait(40, window, view)) yield return e;
            Shot(P + "interior-scene", view);
            ViewCommands.ShowAll();
            // M10.2a: the furniture in three views at once (two Scene views and the Game view), each by its own rules; M10.6: the
            // second one narrow, its toolbar beside Unity's Tools column, not under it
            DirectEdit.SelectId(d, chair);
            view.position = new Rect(620f, 80f, 1080f, 500f);
            var chairAt = d.transform.TransformPoint(PlanFurnitureDraw.Pose(d.Plan, BuildingPlanOps.Furniture(d.Plan, chair)).GetColumn(3));
            var mid = d.GetComponent<MeshRenderer>().bounds.center;
            var eye = new Vector3(mid.x, 1.6f, mid.z);
            var toChair = Quaternion.LookRotation(chairAt + Vector3.up * 0.3f - eye);
            view.LookAt(eye + toChair * Vector3.forward * 1.2f, toChair, 1.2f, false, true);
            var second = ScriptableObject.CreateInstance<SceneView>();
            second.Show();
            second.position = new Rect(40f, 620f, 560f, 380f);
            second.drawGizmos = false;
            second.LookAt(eye + toChair * Vector3.forward * 1.2f, Quaternion.Euler(18f, toChair.eulerAngles.y + 50f, 0f), 1.0f, false, true); // from inside the room too
            var cam = Camera.main;
            if (cam != null) cam.transform.SetPositionAndRotation(eye, toChair);
            var gameType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var game = (EditorWindow)ScriptableObject.CreateInstance(gameType);
            game.Show();
            game.position = new Rect(620f, 620f, 700f, 380f);
            foreach (var e in Wait(60, window, view, second, game)) yield return e;
            view.Focus(); foreach (var e in Wait(5, view)) yield return e;
            Shot(P + "three-main-scene", view);
            second.Focus(); foreach (var e in Wait(5, second)) yield return e;
            Shot(P + "three-second-scene", second);
            Debug.Log("[Screens] overlays kept off: " + ContextToolbar.Seen);
            game.Focus(); foreach (var e in Wait(10, game)) yield return e;
            Shot(P + "three-game", game);
            Debug.Log($"[Screens] three views: furniture drawn {PlanFurnitureDraw.DrawnItems}");
            game.Close();
            second.Close();
            Next("light"); // the window and the view kept for the light shots
        }

        // M10.6: the window in the light skin (after the scripts were loaded again: the house, the window and the view kept)
        static IEnumerator Light()
        {
            const string P = "m10c-";
            for (int i = 0; i < 30; i++) { SceneView.RepaintAll(); yield return null; }
            CollidersOff();
            var d = UnityEngine.Object.FindFirstObjectByType<BuildingData>();
            var window = Resources.FindObjectsOfTypeAll<BasicBuilderWindow>() is var ws && ws.Length > 0 ? ws[0] : EditorWindow.GetWindow<BasicBuilderWindow>();
            window.position = new Rect(40f, 80f, 560f, 700f);
            int ci = d != null ? d.Plan.furniture.FindIndex(f => f.model != null && f.model.type == FurnitureType.Chair) : -1;
            if (ci >= 0) DirectEdit.SelectId(d, d.Plan.furniture[ci].id);
            window.tool = BasicBuilderWindow.Tool.Furniture;
            window.Focus();
            foreach (var e in Wait(40, window)) yield return e;
            Shot(P + "light-catalogue-window", window);
            window.tool = BasicBuilderWindow.Tool.Build;
            foreach (var e in Wait(10, window)) yield return e;
            Shot(P + "light-build-window", window);
            window.tool = BasicBuilderWindow.Tool.Materials;
            foreach (var e in Wait(30, window)) yield return e;
            Shot(P + "light-materials-window", window);
            window.Close();
            foreach (var v in Resources.FindObjectsOfTypeAll<SceneView>()) v.Close();
        }
    }
}
