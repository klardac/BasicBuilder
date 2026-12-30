using System;
using System.Collections;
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
    /// and saves what is on the screen to BB_SHOTS_OUT (default D:\Unity Projects\BB3-results), then quits.
    /// </summary>
    public static class M10Screens
    {
        static IEnumerator running;

        public static void Run()
        {
            running = All();
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            bool more;
            try { more = running.MoveNext(); }
            catch (Exception e) { Debug.LogError("[Screens] " + e); more = false; }
            if (more) return;
            EditorApplication.update -= Tick;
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

        static IEnumerator All()
        {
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

            var window = ScriptableObject.CreateInstance<BasicBuilderWindow>();
            window.Show();
            window.position = new Rect(40f, 80f, 560f, 700f);
            var view = ScriptableObject.CreateInstance<SceneView>();
            view.Show();
            view.position = new Rect(620f, 80f, 1080f, 700f);
            view.drawGizmos = true;
            foreach (var e in Wait(30, window, view)) yield return e;

            var p = d.Plan;
            var edge = p.walls[0].corners[0].edge;
            // a ground floor window (an upper one is under the roof's overhang)
            int win = p.openings.FindIndex(o => o.kind == OpeningKind.Window && BuildingPlanOps.Wall(p, o.wall)?.level == p.levels[0].id), door = p.openings.FindIndex(o => o.kind == OpeningKind.Door);
            var shots = new (string name, PartId id, BasicBuilderWindow.Tool tool, float size)[]
            {
                ("m10-wall", edge, BasicBuilderWindow.Tool.Build, 9f),
                ("m10-window", win >= 0 ? p.openings[win].id : PartId.None, BasicBuilderWindow.Tool.Openings, 6f),
                ("m10-door", door >= 0 ? p.openings[door].id : PartId.None, BasicBuilderWindow.Tool.Openings, 6f),
                ("m10-furniture", chair, BasicBuilderWindow.Tool.Furniture, 1.6f), // the camera in the room
                ("m10-roof", p.roofs.Count > 0 ? p.roofs[0].id : PartId.None, BasicBuilderWindow.Tool.Materials, 14f),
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
                Shot(name + "-scene", view);
                Debug.Log($"[Screens] {name}: furniture drawn {PlanFurnitureDraw.DrawnItems}, selection {Selection.activeGameObject}, items {PlanFurnitureDraw.Items(d).Count}");
                window.Focus();
                foreach (var e in Wait(5, window, view)) yield return e;
                Shot(name + "-window", window);
            }
            // M10.5: the window's catalogue (the chair selected: a click replaces it), the Build tiles, a search
            DirectEdit.SelectId(d, chair);
            window.tool = BasicBuilderWindow.Tool.Furniture;
            window.Focus();
            foreach (var e in Wait(30, window, view)) yield return e;
            Shot("m10b-catalogue-window", window);
            window.tool = BasicBuilderWindow.Tool.Build;
            foreach (var e in Wait(10, window)) yield return e;
            Shot("m10b-build-window", window);
            window.search = "chair";
            foreach (var e in Wait(20, window)) yield return e;
            Shot("m10b-search-window", window);
            window.search = "";
            // interior editing: the ground level alone, no roof, the chair selected, from above
            ViewCommands.HideRoofs(true);
            PlanMeshes.Isolate(d, p.levels[0].id);
            DirectEdit.SelectId(d, chair);
            var c0 = d.GetComponent<MeshRenderer>().bounds.center;
            view.LookAt(new Vector3(c0.x, 1f, c0.z), Quaternion.Euler(55f, 30f, 0f), 7f, false, true);
            view.Focus();
            foreach (var e in Wait(40, window, view)) yield return e;
            Shot("m10b-interior-scene", view);
            ViewCommands.ShowAll();
            // M10.2a: the furniture in three views at once (two Scene views and the Game view), each by its own rules
            DirectEdit.SelectId(d, chair);
            var chairAt = d.transform.TransformPoint(PlanFurnitureDraw.Pose(d.Plan, BuildingPlanOps.Furniture(d.Plan, chair)).GetColumn(3));
            var mid = d.GetComponent<MeshRenderer>().bounds.center;
            var eye = new Vector3(mid.x, 1.6f, mid.z);
            var toChair = Quaternion.LookRotation(chairAt + Vector3.up * 0.3f - eye);
            view.LookAt(eye + toChair * Vector3.forward * 1.2f, toChair, 1.2f, false, true);
            var second = ScriptableObject.CreateInstance<SceneView>();
            second.Show();
            second.position = new Rect(40f, 760f, 700f, 420f);
            second.LookAt(eye + toChair * Vector3.forward * 1.2f, Quaternion.Euler(18f, toChair.eulerAngles.y + 50f, 0f), 1.0f, false, true); // from inside the room too
            var cam = Camera.main;
            if (cam != null) cam.transform.SetPositionAndRotation(eye, toChair);
            var gameType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            var game = (EditorWindow)ScriptableObject.CreateInstance(gameType);
            game.Show();
            game.position = new Rect(760f, 760f, 700f, 420f);
            foreach (var e in Wait(60, window, view, second, game)) yield return e;
            view.Focus(); foreach (var e in Wait(5, view)) yield return e;
            Shot("m10a-three-main-scene", view);
            second.Focus(); foreach (var e in Wait(5, second)) yield return e;
            Shot("m10a-three-second-scene", second);
            game.Focus(); foreach (var e in Wait(10, game)) yield return e;
            Shot("m10a-three-game", game);
            Debug.Log($"[Screens] three views: furniture drawn {PlanFurnitureDraw.DrawnItems}");
            game.Close();
            second.Close();
            window.Close();
            view.Close();
        }
    }
}
