using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BasicBuilder.EditorTools;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// The render suite (BB_STRESS_RENDER_ONLY=1, with a window): the neighbourhood drawn by the Scene View from fixed cameras,
    /// in render pipeline set-ups A to D and with the insides left out in six ways, nothing edited. Each count settles for
    /// BB_STRESS_WARMUP seconds (5), then is taken BB_STRESS_REPEATS times (3) for BB_STRESS_DURATION seconds (15).
    /// BB_STRESS_REUSE_SCENE=1 keeps the neighbourhood in Assets/__BBStressRef (made once, opened afterwards, never saved
    /// again). BB_STRESS_CAMERAS (overview,district,street,editing), BB_STRESS_CONFIGS (A,B,C,D), BB_STRESS_VIS_CONFIGS (A,C),
    /// BB_STRESS_VIS_CAMERAS (overview,district) and BB_STRESS_VISIBILITY=0 narrow it down.
    /// Set-ups (a copy of the project's pipeline asset and its first renderer, put back at the end):
    /// A Forward; B Forward+; C Forward+ with the GPU Resident Drawer; D C with GPU occlusion culling.
    /// Writes Logs/stress_render_{houses}.md and the Scene View's picture of each count to Logs/stress_render/.
    /// </summary>
    public static partial class StressBench
    {
        const string RefFolder = "Assets/__BBStressRef";
        static readonly bool renderOnly = Environment.GetEnvironmentVariable("BB_STRESS_RENDER_ONLY") == "1";
        static readonly bool reuseScene = Environment.GetEnvironmentVariable("BB_STRESS_REUSE_SCENE") == "1";
        // what the render suite changed in the project, undone before Unity quits (also after a failure)
        static readonly List<Action> putBack = new List<Action>();

        static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is string s && s.Length > 0 ? s : fallback;
        static float EnvNumber(string name, float fallback) =>
            float.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;

        static void PutBack()
        {
            for (int i = putBack.Count - 1; i >= 0; i--)
            {
                try { putBack[i](); }
                catch (Exception e) { Debug.LogError("[Stress] put back: " + e); }
            }
            putBack.Clear();
        }

        // ------------------------------------------------------------------ one count

        /// <summary>What one count saw: every editor frame's length and the counters read each frame.</summary>
        sealed class Count
        {
            public readonly List<double> frames = new List<double>();
            public int repaints;
            public double seconds;
            public readonly Dictionary<string, (double sum, int n)> sums = new Dictionary<string, (double, int)>();

            public void Add(string key, double value)
            {
                sums.TryGetValue(key, out var s);
                sums[key] = (s.sum + value, s.n + 1);
            }

            public string Mean(string key, string format) => sums.TryGetValue(key, out var s) && s.n > 0 ? (s.sum / s.n).ToString(format, CultureInfo.InvariantCulture) : "N/A";
            public double Fps => seconds > 0 ? repaints / seconds : 0;
        }

        /// <summary>Profiler counters read every frame without the Profiler (those Unity does not give are N/A).</summary>
        sealed class Counters : IDisposable
        {
            readonly List<(string key, ProfilerRecorder rec, double scale, bool render)> list = new List<(string, ProfilerRecorder, double, bool)>();
            readonly FrameTiming[] timing = new FrameTiming[1];

            public Counters()
            {
                void Add(string key, ProfilerCategory c, string stat, double scale) => list.Add((key, ProfilerRecorder.StartNew(c, stat), scale, c == ProfilerCategory.Render));
                Add("main thread ms", ProfilerCategory.Internal, "Main Thread", 1e-6);
                Add("render thread ms", ProfilerCategory.Internal, "Render Thread", 1e-6);
                Add("draw calls", ProfilerCategory.Render, "Draw Calls Count", 1);
                Add("batches", ProfilerCategory.Render, "Batches Count", 1);
                Add("set pass calls", ProfilerCategory.Render, "SetPass Calls Count", 1);
                Add("triangles", ProfilerCategory.Render, "Triangles Count", 1);
                Add("GC alloc KB", ProfilerCategory.Memory, "GC Allocated In Frame", 1.0 / 1024);
            }

            public void Read(Count c)
            {
                // the render counters stay 0 in the editor while the profiler is off: then N/A (the editor's own UnityStats stay 0 here too)
                foreach (var (key, rec, scale, render) in list)
                    if (rec.Valid && rec.Count > 0 && !(render && rec.LastValue == 0)) c.Add(key, rec.LastValue * scale);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    if (timing[0].gpuFrameTime > 0) c.Add("GPU ms (frame timing)", timing[0].gpuFrameTime);
                    if (timing[0].cpuRenderThreadFrameTime > 0) c.Add("render thread ms (frame timing)", timing[0].cpuRenderThreadFrameTime);
                }
            }

            public void Dispose()
            {
                foreach (var (_, rec, _, _) in list) rec.Dispose();
            }
        }

        /// <summary>The Scene View asked to draw every frame for this long (the camera moved each frame when given), counted.</summary>
        static IEnumerator CountFor(SceneView view, Action<float> move, float seconds, Count c, Counters counters)
        {
            int repaints = 0;
            void Repainted(SceneView s) { if (s == view && Event.current.type == EventType.Repaint) repaints++; }
            SceneView.duringSceneGui += Repainted;
            var sw = Stopwatch.StartNew();
            double last = 0;
            try
            {
                while (sw.Elapsed.TotalSeconds < seconds)
                {
                    move?.Invoke((float)sw.Elapsed.TotalSeconds);
                    view.Repaint();
                    yield return null;
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (c != null)
                    {
                        c.frames.Add(now - last);
                        counters?.Read(c);
                    }
                    last = now;
                }
            }
            finally { SceneView.duringSceneGui -= Repainted; }
            if (c == null) yield break;
            c.repaints += repaints;
            c.seconds += sw.Elapsed.TotalSeconds;
        }

        // ------------------------------------------------------------------ mesh cache, compact storage, colliders

        static List<MeshFilter> BuilderFilters() => Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
            .Where(f => f.sharedMesh != null && f.sharedMesh.name.StartsWith("Builder ")).ToList();

        static void LeaveOut(List<MeshFilter> filters)
        {
            foreach (var f in filters)
            {
                var mc = f.GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh == f.sharedMesh) mc.sharedMesh = null;
                f.sharedMesh = null;
            }
        }

        static (int boxes, int objects) Colliders()
        {
            var holders = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == SimpleColliders.Name).ToList();
            return (holders.Sum(h => h.GetComponentsInChildren<BoxCollider>(true).Length), holders.Sum(h => h.childCount));
        }

        /// <summary>
        /// The Library mesh cache and Compact Building Storage on the neighbourhood: writing the cache, the scene saved
        /// standard and compact, then each copy opened and its meshes found (standard: in the file; compact: from memory,
        /// from disk, or built again); and what tidying the box colliders saves.
        /// </summary>
        static IEnumerator CacheSuite(string refPath, StringBuilder notes)
        {
            var s = BuilderSettings.instance;
            bool cacheWas = s.meshCache, compactWas = s.compactStorage;
            var mergeWas = s.colliderMerge;
            string std = $"{RefFolder}/cache_standard.unity", compact = $"{RefFolder}/cache_compact.unity";
            var scene = EditorSceneManager.GetActiveScene();
            s.meshCache = true;
            MeshCache.ClearAll();
            var sw = Stopwatch.StartNew();
            BuilderSystem.RefreshAll();
            notes.AppendLine($"- Refresh with nothing changed (Standard): {sw.Elapsed.TotalSeconds:N1} s.");
            yield return null;
            sw.Restart();
            int files = MeshCache.WriteScene(scene);
            var (n, bytes) = MeshCache.Size();
            notes.AppendLine($"- Mesh cache written whole: {sw.Elapsed.TotalSeconds:N1} s, {files:N0} files, {bytes / 1048576.0:N0} MB, {MeshCache.InMemory:N0} different meshes.");
            sw.Restart();
            MeshCache.WriteScene(scene);
            notes.AppendLine($"- Written again with nothing changed: {sw.Elapsed.TotalMilliseconds:N0} ms.");
            yield return null;

            sw.Restart();
            EditorSceneManager.SaveScene(scene, std, true);
            notes.AppendLine($"- Saved standard: {sw.Elapsed.TotalSeconds:N1} s, {new FileInfo(std).Length / 1048576.0:N0} MB.");
            s.compactStorage = true;
            sw.Restart();
            EditorSceneManager.SaveScene(scene, compact, true);
            notes.AppendLine($"- Saved compact: {sw.Elapsed.TotalSeconds:N1} s, {new FileInfo(compact).Length / 1048576.0:N0} MB ({CompactStorage.LeftOut:N0} meshes left out).");
            s.compactStorage = compactWas;
            yield return null;

            var (boxes, objects) = Colliders();
            s.colliderMerge = ColliderMerge.Optimized;
            sw.Restart();
            foreach (var p in BuilderSystem.PartsUnder(scene.GetRootGameObjects())) SimpleColliders.Tidy(p);
            var (boxes2, objects2) = Colliders();
            notes.AppendLine($"- Box colliders: {boxes:N0} on {objects:N0} objects; Optimized: {boxes2:N0} on {objects2:N0} objects (tidied in {sw.Elapsed.TotalSeconds:N1} s).");
            s.colliderMerge = mergeWas;
            yield return null;

            // each copy opened, and its first refresh (which takes the meshes from where they are)
            foreach (var (name, path, prepare) in new (string, string, Action)[]
            {
                ("Standard", std, () => { }),
                ("Compact, warm memory cache", compact, () => { }),
                ("Compact, warm disk cache", compact, MeshCache.ForgetSession),
                ("Compact, cold cache (built again)", compact, MeshCache.ClearAll),
            })
            {
                prepare();
                double read = MeshCache.ReadMs, find = MeshCache.FindMs;
                int restored = MeshCache.Restored;
                sw.Restart();
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                double open = sw.Elapsed.TotalSeconds;
                sw.Restart();
                BuilderSystem.RefreshAll();
                double refresh = sw.Elapsed.TotalSeconds;
                int missing = BuilderSystem.PartsUnder(EditorSceneManager.GetActiveScene().GetRootGameObjects()).Count(p => p != null && p.GetComponent<MeshFilter>() is MeshFilter f && f.sharedMesh == null);
                Debug.Log($"[Stress] {name}: restored {MeshCache.Restored - restored}, find {MeshCache.FindMs - find:N0} ms, read {MeshCache.ReadMs - read:N0} ms");
                notes.AppendLine($"- {name}: opened in {open:N1} s, first refresh {refresh:N1} s ({MeshCache.Restored - restored:N0} meshes from the cache: finding {MeshCache.FindMs - find:N0} ms, of it reading files {MeshCache.ReadMs - read:N0} ms; {missing:N0} parts left without a mesh).");
                Debug.Log("[Stress] " + name + $": open {open:N1} s, refresh {refresh:N1} s");
                yield return null;
            }
            s.meshCache = cacheWas;
            AssetDatabase.DeleteAsset(std);
            AssetDatabase.DeleteAsset(compact);
            EditorSceneManager.OpenScene(refPath, OpenSceneMode.Single);
        }

        // ------------------------------------------------------------------ storage and colliders compared

        static double RamMb()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0;
        }

        /// <summary>
        /// A: Standard storage, Standard box colliders; B: Standard storage, Optimized colliders; C: Compact storage, Optimized
        /// colliders. Each saved, opened, refreshed, edited and undone.
        /// </summary>
        static IEnumerator StorageSuite(string refPath, StringBuilder notes)
        {
            var s = BuilderSettings.instance;
            bool cacheWas = s.meshCache, compactWas = s.compactStorage;
            var mergeWas = s.colliderMerge;
            var sw = Stopwatch.StartNew();
            notes.AppendLine("| Set-up | Scene file | GameObjects | Box colliders | RAM after open | Save | Open | First refresh | Edit | Undo | Redo |");
            notes.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var (name, compact, merge) in new[] { ("A Standard + Standard", false, ColliderMerge.Standard), ("B Standard + Optimized", false, ColliderMerge.Optimized), ("C Compact + Optimized", true, ColliderMerge.Optimized) })
            {
                var scene = EditorSceneManager.GetActiveScene();
                if (s.colliderMerge != merge)
                {
                    // as a user switching the setting: the parts built again where their colliders change
                    s.colliderMerge = merge;
                    sw.Restart();
                    BuilderSystem.RefreshAll();
                    notes.AppendLine($"- {name}: switched to {merge} box colliders, refreshed in {sw.Elapsed.TotalSeconds:N1} s.");
                }
                s.compactStorage = compact;
                if (compact) MeshCache.WriteScene(scene);
                string path = $"{RefFolder}/storage_{name[0]}.unity";
                sw.Restart();
                EditorSceneManager.SaveScene(scene, path, true);
                double save = sw.Elapsed.TotalSeconds;
                double mb = new FileInfo(path).Length / 1048576.0;
                yield return null;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                RamMb();
                yield return null;
                sw.Restart();
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                double open = sw.Elapsed.TotalSeconds;
                sw.Restart();
                BuilderSystem.MarkDirty();
                BuilderSystem.RefreshPending();
                double first = sw.Elapsed.TotalSeconds;
                double ram = RamMb();
                int objects = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                var (boxes, _) = Colliders();
                yield return null;
                var b = Object.FindObjectsByType<Building>(FindObjectsSortMode.InstanceID)[1500];
                var wall = b.GetComponentsInChildren<BuilderWall>().First(w => w.points.Count >= 2);
                Undo.IncrementCurrentGroup();
                Undo.RecordObject(wall, "Move Wall");
                var pt = wall.points[1];
                pt.position += new Vector2(0.2f, 0f);
                wall.points[1] = pt;
                Undo.FlushUndoRecordObjects();
                sw.Restart();
                BuilderSystem.MarkDirty(wall);
                BuilderSystem.RefreshPending();
                double edit = sw.Elapsed.TotalMilliseconds;
                Undo.IncrementCurrentGroup();
                yield return null;
                sw.Restart();
                Undo.PerformUndo();
                BuilderSystem.RefreshPending();
                double undo = sw.Elapsed.TotalMilliseconds;
                string undoPath = BuilderSystem.UndoPath + " / " + BuilderSystem.Why;
                yield return null;
                sw.Restart();
                Undo.PerformRedo();
                BuilderSystem.RefreshPending();
                double redo = sw.Elapsed.TotalMilliseconds;
                yield return null;
                notes.AppendLine($"| {name} | {mb:N0} MB | {objects:N0} | {boxes:N0} | {ram:N0} MB | {save:N1} s | {open:N1} s | {first:N1} s | {edit:N0} ms | {undo:N0} ms | {redo:N0} ms |");
                Debug.Log($"[Stress] {name}: file {mb:N0} MB, objects {objects:N0}, boxes {boxes:N0}, RAM {ram:N0} MB, save {save:N1} s, open {open:N1} s, first refresh {first:N1} s, edit {edit:N0} ms, undo {undo:N0} ms, redo {redo:N0} ms (undo: {undoPath})");
                Undo.ClearAll();
                yield return null;
            }
            notes.AppendLine("- RAM: Unity's allocated memory after a garbage collection, the scene open and refreshed. The set-ups run one after another in one editor: B and C start from the scene A left (its colliders then tidied).");
            s.meshCache = cacheWas;
            s.compactStorage = compactWas;
            s.colliderMerge = mergeWas;
            foreach (var c in "ABC") AssetDatabase.DeleteAsset($"{RefFolder}/storage_{c}.unity");
            EditorSceneManager.OpenScene(refPath, OpenSceneMode.Single);
        }

        // ------------------------------------------------------------------ refresh profile

        static string Breakdown()
        {
            var t = BuilderSystem.Timing;
            return string.Join(", ", t.OrderByDescending(kv => kv.Value).Where(kv => kv.Value >= 1).Select(kv => $"{kv.Key} {kv.Value:N0} ms"));
        }

        /// <summary>Where a refresh's time goes: the first after opening, one with nothing changed, an edit, its undo and redo.</summary>
        static IEnumerator RefreshSuite(StringBuilder notes)
        {
            var sw = Stopwatch.StartNew();
            void Step(string name, Action act)
            {
                BuilderSystem.Timing = new Dictionary<string, double>();
                sw.Restart();
                act();
                double ms = sw.Elapsed.TotalMilliseconds;
                notes.AppendLine($"- {name}: {ms:N0} ms ({Breakdown()}).");
                Debug.Log($"[Stress] {name}: {ms:N0} ms ({Breakdown()})");
                BuilderSystem.Timing = null;
            }
            Step("Refresh after opening, everything looked at", () => BuilderSystem.RefreshAll());
            yield return null;
            Step("Refresh with nothing changed", () => BuilderSystem.RefreshAll());
            yield return null;
            Step("Refresh with nothing changed, again", () => BuilderSystem.RefreshAll());
            yield return null;
            // as the editor does it (after a setting changed, a scene opened...): from its update, with the kept list of parts
            Step("Refresh of everything from the editor's update, nothing changed", () => { BuilderSystem.MarkDirty(); BuilderSystem.RefreshPending(); });
            yield return null;
            Step("Again", () => { BuilderSystem.MarkDirty(); BuilderSystem.RefreshPending(); });
            yield return null;
            BuilderSystem.RefreshPending();
            yield return null;
            var b = Object.FindObjectsByType<Building>(FindObjectsSortMode.InstanceID)[1500];
            var wall = b.GetComponentsInChildren<BuilderWall>().First(w => w.points.Count >= 2);
            Undo.RecordObject(wall, "Move Wall");
            var p = wall.points[1];
            p.position += new Vector2(0.2f, 0f);
            wall.points[1] = p;
            Undo.FlushUndoRecordObjects();
            // as its change event would say (it comes only at the end of the frame)
            Step("A wall moved, refreshed", () => { BuilderSystem.MarkDirty(wall); BuilderSystem.RefreshPending(); });
            yield return null;
            Step("Undo", () => { Undo.PerformUndo(); BuilderSystem.RefreshPending(); });
            notes.AppendLine($"  - the undo found what it changed: {BuilderSystem.UndoPath}.");
            yield return null;
            Step("Redo", () => { Undo.PerformRedo(); BuilderSystem.RefreshPending(); });
            yield return null;
            if (Environment.GetEnvironmentVariable("BB_STRESS_NO_REBUILD") != "1") Step("Rebuild all", () => BuilderSystem.RefreshAll(true));
            yield return null;
        }

        static double Percentile(List<double> sorted, double q) => sorted.Count == 0 ? 0 : sorted[Mathf.Clamp((int)Math.Ceiling(q * sorted.Count) - 1, 0, sorted.Count - 1)];

        // ------------------------------------------------------------------ cameras

        /// <summary>A fixed camera, or one moving along a street (given the seconds since the count began).</summary>
        sealed class Shot
        {
            public string name;
            public Action set;
            public Action<float> move;
        }

        static List<Shot> Shots(SceneView view, List<GameObject> buildings, Bounds all)
        {
            var turn = Quaternion.Euler(35f, 30f, 0f);
            var centre = buildings.OrderBy(b => (b.transform.position - all.center).sqrMagnitude).First();
            var cb = BoundsOf(centre.gameObject);
            // the street between the centre house's row and the next one (rows 16 m apart), at eye height, looking along it
            float streetZ = (cb.max.z + cb.min.z + 16f) * 0.5f;
            if (cb.max.z - cb.min.z >= 16f) streetZ = cb.max.z + 1f;
            var shots = new List<Shot>
            {
                new Shot { name = "overview", set = () => view.LookAt(all.center, turn, all.extents.magnitude, false, true) },
                new Shot { name = "district", set = () => view.LookAt(all.center, turn, 150f, false, true) },
                new Shot
                {
                    name = "street",
                    set = () => view.LookAt(new Vector3(all.min.x, 1.7f, streetZ), Quaternion.LookRotation(Vector3.right), 0.5f, false, true),
                    // 10 m/s along the street, back to its start at its end
                    move = t => view.LookAt(new Vector3(all.min.x + t * 10f % Mathf.Max(1f, all.size.x), 1.7f, streetZ), Quaternion.LookRotation(Vector3.right), 0.5f, false, true),
                },
                // M10.5a: the furniture's cameras (Astra): inside a room of the middle house (it selected), the street with
                // Show Nearby at 40 m and at 80 m (nothing selected), and two Scene views and the Game view at once
                new Shot
                {
                    name = "room",
                    set = () =>
                    {
                        Selection.activeGameObject = centre.gameObject;
                        // at eye height 2.5 m from a piece of the house's furniture, towards the house's middle, looking at it
                        var d = centre.GetComponent<BuildingData>();
                        var f = d != null && d.Plan.furniture.Count > 0 ? d.Plan.furniture[0] : null;
                        if (f == null) { view.LookAt(cb.center, turn, 20f, false, true); return; }
                        BuildingPlanOps.FurniturePlace(d.Plan, f, out var at, out _);
                        float floor = 0f;
                        foreach (var lv in d.Plan.levels) if (lv.id == f.level) floor = lv.elevation;
                        var target = d.transform.TransformPoint(new Vector3(at.x, floor + 0.5f, at.y));
                        var mid = new Vector3(cb.center.x, target.y, cb.center.z) - target;
                        var away = mid.sqrMagnitude > 0.01f ? mid.normalized : Vector3.forward;
                        var eye = target + away * 2.5f + Vector3.up * 1.1f;
                        var look = Quaternion.LookRotation(target - eye);
                        view.LookAt(target, look, (target - eye).magnitude * Mathf.Tan(30f * Mathf.Deg2Rad), false, true);
                    },
                },
                new Shot
                {
                    name = "street40",
                    set = () => { PlanFurnitureDraw.ShowNearby = true; PlanFurnitureDraw.NearbyRadius = 40f; view.LookAt(new Vector3(cb.center.x - 12f, 1.7f, streetZ), Quaternion.LookRotation(Vector3.right), 0.5f, false, true); },
                },
                new Shot
                {
                    name = "street80",
                    set = () => { PlanFurnitureDraw.ShowNearby = true; PlanFurnitureDraw.NearbyRadius = 80f; view.LookAt(new Vector3(cb.center.x - 12f, 1.7f, streetZ), Quaternion.LookRotation(Vector3.right), 0.5f, false, true); },
                },
                new Shot
                {
                    name = "multi",
                    set = () =>
                    {
                        Selection.activeGameObject = centre.gameObject;
                        view.LookAt(cb.center, turn, 20f, false, true);
                        if (extra == null)
                        {
                            var second = ScriptableObject.CreateInstance<SceneView>();
                            second.Show();
                            second.position = new Rect(60f, 520f, 640f, 360f);
                            second.LookAt(cb.center, Quaternion.Euler(30f, 120f, 0f), 30f, false, true);
                            var game = (EditorWindow)ScriptableObject.CreateInstance(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
                            game.Show();
                            game.position = new Rect(720f, 520f, 640f, 360f);
                            var cam = new GameObject("Bench Game Camera").AddComponent<Camera>();
                            cam.tag = "MainCamera";
                            cam.transform.SetPositionAndRotation(new Vector3(cb.center.x, 1.7f, streetZ), Quaternion.LookRotation(Vector3.right));
                            extra = new EditorWindow[] { second, game };
                        }
                    },
                    move = _ => { if (extra != null) foreach (var w in extra) if (w != null) w.Repaint(); },
                },
                new Shot
                {
                    name = "editing",
                    set = () =>
                    {
                        var wall = centre.GetComponentInChildren<BuilderWall>();
                        Selection.activeGameObject = wall != null ? wall.gameObject : centre.gameObject;
                        view.LookAt(cb.center, turn, 20f, false, true);
                    },
                },
            };
            return shots;
        }

        static EditorWindow[] extra; // the multi-camera shot's second Scene view and Game view

        // the share of a picture's pixels that differ from another's (the furniture's, against one without it)
        static string Changed(Color32[] a, Color32[] b)
        {
            if (a == null || b == null || a.Length != b.Length || a.Length == 0) return "N/A";
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 24) n++;
            return (n * 100.0 / a.Length).ToString("0.00", CultureInfo.InvariantCulture);
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>The renderers that would be drawn (on, not switched off) whose bounds the camera sees, and their buildings.</summary>
        static (int renderers, int buildings) InView(SceneView view, Renderer[] renderers, List<GameObject> buildings)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(view.camera);
            int n = 0;
            foreach (var r in renderers)
                if (r != null && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy && GeometryUtility.TestPlanesAABB(planes, r.bounds)) n++;
            int b = buildings.Count(x => x != null && GeometryUtility.TestPlanesAABB(planes, BoundsOf(x.gameObject)));
            return (n, b);
        }

        // ------------------------------------------------------------------ pictures

        /// <summary>The Scene View's last picture, saved as a PNG; its pixels (null when it cannot be read).</summary>
        static Color32[] Picture(SceneView view, string file)
        {
            Paint(view);
            return Picture(view.camera, file);
        }

        /// <summary>M10.5b: a camera drawn into a texture of our own, saved as a PNG; its pixels (null when it cannot be read).</summary>
        static Color32[] Picture(Camera cam, string file)
        {
            // the Scene View camera drawn again into a texture of our own (its own target is not readable as it is)
            var rt = RenderTexture.GetTemporary(Mathf.Max(1, cam.pixelWidth), Mathf.Max(1, cam.pixelHeight), 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (!RenderPipeline.SupportsRenderRequest(cam, request)) { RenderTexture.ReleaseTemporary(rt); return null; }
            RenderPipeline.SubmitRenderRequest(cam, request);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, tex.EncodeToPNG());
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>How different two pictures are: the mean difference of their channels, 0 to 255 (N/A when not comparable).</summary>
        static string Difference(Color32[] a, Color32[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return "N/A";
            double sum = 0;
            for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            return (sum / (a.Length * 3.0)).ToString("0.0", CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ pipeline set-ups

        static SerializedObject pipelineCopy, rendererCopy;

        /// <summary>A copy of the project's pipeline asset and its first renderer, used from now on; the project's own back at the end.</summary>
        static bool UseCopies(StringBuilder notes)
        {
            var original = GraphicsSettings.defaultRenderPipeline;
            if (original == null) { notes.AppendLine("- No render pipeline asset: the set-ups are left out."); return false; }
            var quality = QualitySettings.renderPipeline;
            var pipelinePath = AssetDatabase.GetAssetPath(original);
            var source = new SerializedObject(original).FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue;
            string pipelineTo = $"{Folder}/BBStressPipeline.asset", rendererTo = $"{Folder}/BBStressRenderer.asset";
            if (!AssetDatabase.CopyAsset(pipelinePath, pipelineTo) || !AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), rendererTo))
            {
                notes.AppendLine("- The pipeline asset could not be copied: the set-ups are left out.");
                return false;
            }
            var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(pipelineTo);
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>(rendererTo);
            pipelineCopy = new SerializedObject(pipeline);
            rendererCopy = new SerializedObject(renderer);
            pipelineCopy.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            pipelineCopy.ApplyModifiedPropertiesWithoutUndo();
            // the GPU Resident Drawer stays off unless the BatchRendererGroup shader variants are all kept
            var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var brg = graphics.FindProperty("m_BrgStripping");
            int brgWas = brg.intValue;
            brg.intValue = (int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll;
            graphics.ApplyModifiedPropertiesWithoutUndo();
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = quality != null ? pipeline : null;
            putBack.Add(() =>
            {
                GraphicsSettings.defaultRenderPipeline = original;
                QualitySettings.renderPipeline = quality;
                graphics.Update();
                graphics.FindProperty("m_BrgStripping").intValue = brgWas;
                graphics.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                Debug.Log("[Stress] render pipeline put back: " + (original != null ? original.name : "none"));
            });
            notes.AppendLine($"- Set-ups use copies of {original.name} and {source.name} (Assets/__BBStress, deleted afterwards); the project's own are put back at the end.");
            return true;
        }

        static readonly MethodInfo drawerEnabled = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("UnityEngine.Rendering.GPUResidentDrawer")).FirstOrDefault(t => t != null)
            ?.GetMethod("IsEnabled", BindingFlags.Static | BindingFlags.NonPublic);

        static string DrawerState() => drawerEnabled != null ? ((bool)drawerEnabled.Invoke(null, null) ? "on" : "off") : "N/A";

        /// <summary>A set-up on the copies, and the seconds waited for the shaders it needs to be compiled.</summary>
        static IEnumerator UseSetup(string setup, List<double> waited)
        {
            rendererCopy.Update();
            pipelineCopy.Update();
            rendererCopy.FindProperty("m_RenderingMode").intValue = setup == "A" ? 0 : 2; // Forward, Forward+
            pipelineCopy.FindProperty("m_GPUResidentDrawerMode").intValue = setup == "C" || setup == "D" ? 1 : 0;
            pipelineCopy.FindProperty("m_GPUResidentDrawerEnableOcclusionCullingInCameras").boolValue = setup == "D";
            rendererCopy.ApplyModifiedPropertiesWithoutUndo();
            pipelineCopy.ApplyModifiedPropertiesWithoutUndo();
            for (int i = 0; i < 5; i++) yield return null;
            // nothing is counted while shaders compile: the Scene View draws stand-ins for the variants not ready yet
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalMinutes < 10)
            {
                SceneView.RepaintAll();
                yield return null;
                if (!ShaderUtil.anythingCompiling && sw.Elapsed.TotalSeconds > 1) break;
            }
            waited.Add(sw.Elapsed.TotalSeconds);
        }

        // ------------------------------------------------------------------ the suite

        sealed class Row
        {
            public string setup, camera, variant;
            public readonly Dictionary<string, string> v = new Dictionary<string, string>();
        }

        static readonly string[] Columns =
        {
            "FPS", "FPS spread %", "furniture drawn (pieces)", "furniture pixels %", "furniture draw calls", "instanced vs per piece (mean diff / pixels %)", "furniture pixels % (2nd Scene view / Game view)", "frame median ms", "frame P95 ms", "frame P99 ms", "frame max ms", "Scene View draw (CPU) ms", "main thread ms",
            "render thread ms", "render thread ms (frame timing)", "GPU ms (frame timing)", "draw calls", "batches", "set pass calls",
            "triangles", "GC alloc KB", "renderers in view", "buildings in view", "GPU Resident Drawer", "switch on ms", "switch off ms",
            "picture vs A", "detail looks", "detail look ms (mean / max)", "buildings looked at (mean)", "detail changes",
            "changes queued (max / at end)", "preview CPU ms (mean / P95 / max)", "preview frame with GPU ms (mean / P99 / max)",
            "preview draws", "proxies made / loaded / shared", "regions", "preview memory MB", "from the Library ms",
            "preview split ms (levels / lists / render)", "region made again ms",
        };

        static IEnumerator RenderSuite(StringBuilder notes)
        {
            float warmup = EnvNumber("BB_STRESS_WARMUP", 5f), duration = EnvNumber("BB_STRESS_DURATION", 15f);
            int repeats = Mathf.Max(1, (int)EnvNumber("BB_STRESS_REPEATS", 3f));
            var cameras = Env("BB_STRESS_CAMERAS", "overview,district,street,editing").Split(',');
            var setups = Env("BB_STRESS_CONFIGS", "A,B,C,D").Split(',');
            var visSetups = Env("BB_STRESS_VISIBILITY", "1") == "0" ? new string[0] : Env("BB_STRESS_VIS_CONFIGS", "A,C").Split(',');
            var visCameras = Env("BB_STRESS_VIS_CAMERAS", "overview,district").Split(',');
            bool instanced = Env("BB_STRESS_PER_PIECE", "0") != "1"; // M10.5b: 1 counts with the furniture drawn piece by piece
            PlanFurnitureDraw.Instancing = instanced;

            // the neighbourhood: the kept one, opened (never saved again), or built now (and kept)
            string refPath = $"{RefFolder}/houses_{houses}.unity";
            var sw = Stopwatch.StartNew();
            if (reuseScene && File.Exists(refPath))
            {
                EditorSceneManager.OpenScene(refPath, OpenSceneMode.Single);
                notes.AppendLine($"- The neighbourhood: {refPath}, opened in {sw.Elapsed.TotalSeconds:N0} s (not saved).");
            }
            else
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Neighbourhood(houses, notes);
                BuilderSystem.RefreshAll();
                notes.AppendLine($"- The neighbourhood built in {sw.Elapsed.TotalSeconds:N0} s.");
                if (reuseScene)
                {
                    EditorSceneManager.SaveScene(scene, refPath);
                    notes.AppendLine($"- Kept as {refPath} for the next runs.");
                }
            }
            yield return null;
            sw.Restart();
            BuilderSystem.RefreshPending();
            yield return null;
            notes.AppendLine($"- First refresh after it: {sw.Elapsed.TotalSeconds:N1} s.");

            var buildings = plan3
                ? Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.InstanceID).Select(b => b.gameObject).ToList()
                : Object.FindObjectsByType<Building>(FindObjectsSortMode.InstanceID).Select(b => b.gameObject).ToList();
            // M9.1: BB_STRESS_INSPECTOR=0 closes every Inspector before counting (the editing camera with and without one)
            if (Environment.GetEnvironmentVariable("BB_STRESS_INSPECTOR") == "0")
                foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>().Where(w => w.GetType().Name == "InspectorWindow").ToList()) w.Close();
            // M9.2: BB_STRESS_MANAGER=1 counts with the Building Manager open (docked by the Scene View)
            if (Environment.GetEnvironmentVariable("BB_STRESS_MANAGER") == "1") BuildingManager.Open();
            notes.AppendLine($"- Building Manager {(Environment.GetEnvironmentVariable("BB_STRESS_MANAGER") == "1" ? "open" : "closed")}.");
            notes.AppendLine($"- System {(plan3 ? "3.0 (BuildingData)" : "2.x")}{(Environment.GetEnvironmentVariable("BB_STRESS_VARIED") == "1" ? ", varied houses" : "")}; Inspector {(Environment.GetEnvironmentVariable("BB_STRESS_INSPECTOR") == "0" ? "closed" : "open")}.");
            var renderers = buildings.SelectMany(b => b.GetComponentsInChildren<Renderer>(true)).ToArray();
            var all = BoundsOf(buildings[0].gameObject);
            foreach (var b in buildings) all.Encapsulate(BoundsOf(b.gameObject));
            var parts = BakeOps.Collect(buildings.Select(b => b.gameObject).ToArray());
            sw.Restart();
            var insideParts = InteriorOps.Interior(parts).Where(p => p != null).Select(p => p.gameObject).Distinct().ToArray();
            notes.AppendLine($"- {buildings.Count:N0} buildings, {renderers.Length:N0} renderers, {insideParts.Length:N0} inside parts (found in {sw.Elapsed.TotalMilliseconds:N0} ms).");
            var insideRenderers = insideParts.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).Distinct().ToArray();

            var view = EditorWindow.GetWindow<SceneView>();
            view.Focus();
            var shots = Shots(view, buildings, all);
            var rows = new List<Row>();
            var pictures = new Dictionary<string, Color32[]>();
            var waited = new List<double>();
            bool copies = UseCopies(notes);
            using var counters = new Counters();

            // one count: settle, then the repeats; the picture after settling
            IEnumerator Measure(Row row, Shot shot, string picture)
            {
                Selection.activeObject = null;
                PlanFurnitureDraw.ShowNearby = false; PlanFurnitureDraw.NearbyRadius = 40f; // as a shot does not say otherwise
                if (shot.name != "multi" && extra != null) { foreach (var w in extra) if (w != null) w.Close(); extra = null; }
                shot.set();
                for (int i = 0; i < 3; i++) Paint(view);
                var settle = CountFor(view, shot.move, warmup, null, null);
                while (settle.MoveNext()) yield return null;
                var px = Picture(view, $"Logs/stress_render/{picture}.png");
                // M10.5a: what the furniture adds to the picture (the same view drawn without it): it is seen, not only counted
                int drawn = PlanFurnitureDraw.DrawnItems, calls = PlanFurnitureDraw.DrawCalls;
                PlanFurnitureDraw.Off = true;
                var bare = Picture(view, $"Logs/stress_render/{picture}_no_furniture.png");
                // M10.5b: the other cameras of the multi shot, each against itself without the furniture
                if (shot.name == "multi" && extra != null && extra[0] is SceneView second)
                {
                    var game = GameObject.Find("Bench Game Camera")?.GetComponent<Camera>();
                    var secondBare = Picture(second, $"Logs/stress_render/{picture}_second_no_furniture.png");
                    var gameBare = game != null ? Picture(game, $"Logs/stress_render/{picture}_game_no_furniture.png") : null;
                    PlanFurnitureDraw.Off = false;
                    var secondPx = Picture(second, $"Logs/stress_render/{picture}_second.png");
                    var gamePx = game != null ? Picture(game, $"Logs/stress_render/{picture}_game.png") : null;
                    row.v["furniture pixels % (2nd Scene view / Game view)"] = $"{Changed(secondPx, secondBare)} / {Changed(gamePx, gameBare)}";
                }
                PlanFurnitureDraw.Off = false;
                // M10.5b: the instanced drawing against every piece by itself (the same camera, the same frame)
                PlanFurnitureDraw.Instancing = false;
                var single = Picture(view, $"Logs/stress_render/{picture}_per_piece.png");
                PlanFurnitureDraw.Instancing = instanced;
                row.v["instanced vs per piece (mean diff / pixels %)"] = $"{Difference(px, single)} / {Changed(px, single)}";
                row.v["furniture drawn (pieces)"] = drawn.ToString("N0");
                row.v["furniture draw calls"] = calls.ToString("N0");
                row.v["furniture pixels %"] = Changed(px, bare);
                string key = row.camera + "/" + row.variant;
                if (row.setup == "A") pictures[key] = px;
                row.v["picture vs A"] = pictures.TryGetValue(key, out var a) && row.setup != "A" ? Difference(a, px) : row.setup == "A" ? "0.0" : "N/A";
                var paints = new List<double>();
                for (int i = 0; i < 10; i++) { var p = Stopwatch.StartNew(); Paint(view); paints.Add(p.Elapsed.TotalMilliseconds); }
                paints.Sort();
                row.v["Scene View draw (CPU) ms"] = Percentile(paints, 0.5).ToString("0.0", CultureInfo.InvariantCulture);
                var seen = InView(view, renderers, buildings);
                row.v["renderers in view"] = seen.renderers.ToString("N0");
                row.v["buildings in view"] = seen.buildings.ToString("N0");
                var total = new Count();
                var fps = new List<double>();
                for (int r = 0; r < repeats; r++)
                {
                    var c = new Count();
                    var counting = CountFor(view, shot.move, duration, c, counters);
                    while (counting.MoveNext()) yield return null;
                    fps.Add(c.Fps);
                    total.frames.AddRange(c.frames);
                    total.repaints += c.repaints;
                    total.seconds += c.seconds;
                    foreach (var kv in c.sums)
                    {
                        total.sums.TryGetValue(kv.Key, out var s);
                        total.sums[kv.Key] = (s.sum + kv.Value.sum, s.n + kv.Value.n);
                    }
                }
                var frames = total.frames.OrderBy(x => x).ToList();
                row.v["FPS"] = total.Fps.ToString("0.0", CultureInfo.InvariantCulture);
                double mean = fps.Average();
                row.v["FPS spread %"] = mean > 0 ? ((fps.Max() - fps.Min()) / mean * 100).ToString("0.0", CultureInfo.InvariantCulture) : "N/A";
                row.v["frame median ms"] = Percentile(frames, 0.5).ToString("0.0", CultureInfo.InvariantCulture);
                row.v["frame P95 ms"] = Percentile(frames, 0.95).ToString("0.0", CultureInfo.InvariantCulture);
                row.v["frame P99 ms"] = Percentile(frames, 0.99).ToString("0.0", CultureInfo.InvariantCulture);
                row.v["frame max ms"] = (frames.Count > 0 ? frames[frames.Count - 1] : 0).ToString("0.0", CultureInfo.InvariantCulture);
                foreach (var k in new[] { "main thread ms", "render thread ms", "render thread ms (frame timing)", "GPU ms (frame timing)", "GC alloc KB" })
                    row.v[k] = total.Mean(k, "0.0");
                foreach (var k in new[] { "draw calls", "batches", "set pass calls", "triangles" })
                    row.v[k] = total.Mean(k, "N0");
                row.v["GPU Resident Drawer"] = DrawerState();
                rows.Add(row);
                Debug.Log($"[Stress] {row.setup} {row.camera} {row.variant}: {row.v["FPS"]} FPS, spread {row.v["FPS spread %"]} %; furniture drawn {PlanFurnitureDraw.DrawnItems} pieces, {PlanFurnitureDraw.DrawCalls} draws");
            }

            // Phase 1.3: the set-ups from each camera, everything drawn
            bool thrownAway = false;
            // BB_STRESS_PREVIEW_ONLY=1: the City Preview rows only; BB_STRESS_CACHE_ONLY=1: the mesh cache, compact storage
            // and collider counts only
            bool cacheOnly = Environment.GetEnvironmentVariable("BB_STRESS_CACHE_ONLY") == "1";
            if (Environment.GetEnvironmentVariable("BB_STRESS_REFRESH_ONLY") == "1")
            {
                var it = RefreshSuite(notes);
                while (it.MoveNext()) yield return null;
                File.WriteAllText($"Logs/stress_refresh_{houses}.md", $"# Basic Builder refresh profile, {houses} houses{Environment.NewLine}{Environment.NewLine}" + notes);
                Debug.Log("[Stress] refresh suite written: Logs/stress_refresh_" + houses + ".md");
                PutBack();
                yield break;
            }
            if (Environment.GetEnvironmentVariable("BB_STRESS_STORAGE_ONLY") == "1")
            {
                var it = StorageSuite(refPath, notes);
                while (it.MoveNext()) yield return null;
                File.WriteAllText($"Logs/stress_storage_{houses}.md", $"# Basic Builder storage and colliders compared, {houses} houses{Environment.NewLine}{Environment.NewLine}" + notes);
                Debug.Log("[Stress] storage suite written: Logs/stress_storage_" + houses + ".md");
                PutBack();
                yield break;
            }
            bool previewOnly = cacheOnly || Environment.GetEnvironmentVariable("BB_STRESS_PREVIEW_ONLY") == "1";
            if (cacheOnly)
            {
                var it = CacheSuite(refPath, notes);
                while (it.MoveNext()) yield return null;
                File.WriteAllText($"Logs/stress_cache_{houses}.md", $"# Basic Builder mesh cache and compact storage, {houses} houses{Environment.NewLine}{Environment.NewLine}" + notes);
                Debug.Log("[Stress] cache suite written: Logs/stress_cache_" + houses + ".md");
                PutBack();
                yield break;
            }
            foreach (var setup in previewOnly ? new string[0] : copies ? setups : new[] { "project" })
            {
                if (copies) { var use = UseSetup(setup, waited); while (use.MoveNext()) yield return null; }
                notes.AppendLine($"- Set-up {setup}: waited {(waited.Count > 0 ? waited[waited.Count - 1] : 0):N0} s for shaders; GPU Resident Drawer {DrawerState()}.");
                foreach (var shot in shots.Where(s => cameras.Contains(s.name)))
                {
                    // the run's first count is high or low for reasons of its own (first use of the pipeline, the GPU's clock):
                    // one whole count is made and thrown away before the first one kept
                    if (!thrownAway)
                    {
                        thrownAway = true;
                        shot.set();
                        var spare = CountFor(view, shot.move, duration, new Count(), counters);
                        while (spare.MoveNext()) yield return null;
                        notes.AppendLine($"- The first count of the run ({setup} {shot.name}) was thrown away. Set-up order: {string.Join(", ", setups)} (BB_STRESS_CONFIGS changes it, e.g. D,C,B,A to see whether order matters).");
                    }
                    var m = Measure(new Row { setup = setup, camera = shot.name, variant = "everything drawn" }, shot, $"{setup}_{shot.name}");
                    while (m.MoveNext()) yield return null;
                }
            }

            // Phase 1.4: the insides left out in different ways
            var methods = new (string name, Action on, Action off)[]
            {
                ("one far building hidden (Scene visibility)", null, null),
                ("insides hidden (Scene visibility)", () => SceneVisibilityManager.instance.Hide(insideParts, false), () => SceneVisibilityManager.instance.Show(insideParts, false)),
                ("insides forceRenderingOff", () => { foreach (var r in insideRenderers) r.forceRenderingOff = true; }, () => { foreach (var r in insideRenderers) r.forceRenderingOff = false; }),
                ("insides renderer.enabled = false", null, null),
                ("insides SetActive(false)", null, null),
            };
            // what each one had, so it is put back as it was
            var enabledWas = insideRenderers.Select(r => r.enabled).ToArray();
            var activeWas = insideParts.Select(g => g.activeSelf).ToArray();
            methods[3].on = () => { foreach (var r in insideRenderers) r.enabled = false; };
            methods[3].off = () => { for (int i = 0; i < insideRenderers.Length; i++) insideRenderers[i].enabled = enabledWas[i]; };
            methods[4].on = () => { foreach (var g in insideParts) g.SetActive(false); };
            methods[4].off = () => { for (int i = 0; i < insideParts.Length; i++) insideParts[i].SetActive(activeWas[i]); };
            foreach (var setup in copies ? visSetups : new string[0])
            {
                var use = UseSetup(setup, waited);
                while (use.MoveNext()) yield return null;
                foreach (var shot in shots.Where(s => visCameras.Contains(s.name)))
                    for (int mi = 0; mi < methods.Length; mi++)
                    {
                        var (name, on, off) = methods[mi];
                        Action doOn = on, doOff = off;
                        if (on == null)
                        {
                            // the building farthest from where the camera looks (out of view in every fixed shot but the overview)
                            shot.set();
                            var far = buildings.OrderByDescending(b => (b.transform.position - view.pivot).sqrMagnitude).First().gameObject;
                            doOn = () => SceneVisibilityManager.instance.Hide(far, true);
                            doOff = () => SceneVisibilityManager.instance.Show(far, true);
                        }
                        var row = new Row { setup = setup, camera = shot.name, variant = name };
                        var t = Stopwatch.StartNew();
                        doOn();
                        row.v["switch on ms"] = t.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
                        yield return null;
                        BuilderSystem.RefreshPending();
                        var m = Measure(row, shot, $"{setup}_{shot.name}_method{mi + 2}");
                        while (m.MoveNext()) yield return null;
                        t.Restart();
                        doOff();
                        row.v["switch off ms"] = t.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
                        yield return null;
                        BuilderSystem.RefreshPending();
                        yield return null;
                    }
            }

            // Phase 4, simulated: each camera's detail levels decided as it moves (nothing is drawn differently), in set-up A
            // (it does not run while the GPU Resident Drawer is on); what that costs a frame
            string lastSetup = copies ? "A" : "project";
            if (copies) { var useA = UseSetup("A", waited); while (useA.MoveNext()) yield return null; }
            foreach (var shot in shots.Where(s => !previewOnly && !plan3 && (s.name == "overview" || s.name == "street")).Where(s => cameras.Contains(s.name))) // 2.x only
            {
                var row = new Row { setup = lastSetup, camera = shot.name, variant = "detail levels decided (simulated)" };
                DetailSimulation.On = true;
                foreach (var v in DetailSimulation.Views) v.ResetStats();
                var m = Measure(row, shot, $"{lastSetup}_{shot.name}_detail");
                while (m.MoveNext()) yield return null;
                DetailSimulation.On = false;
                var st = new DetailStats();
                int pending = 0;
                foreach (var v in DetailSimulation.Views)
                {
                    st.evaluations += v.stats.evaluations;
                    st.looked += v.stats.looked;
                    st.transitions += v.stats.transitions;
                    st.evaluateMs += v.stats.evaluateMs;
                    st.maxEvaluateMs = Math.Max(st.maxEvaluateMs, v.stats.maxEvaluateMs);
                    st.maxApplyMs = Math.Max(st.maxApplyMs, v.stats.maxApplyMs);
                    st.maxPending = Math.Max(st.maxPending, v.stats.maxPending);
                    pending += v.Pending;
                }
                string F(double x) => x.ToString("0.00", CultureInfo.InvariantCulture);
                row.v["detail looks"] = st.evaluations.ToString("N0");
                row.v["detail look ms (mean / max)"] = st.evaluations > 0 ? $"{F(st.evaluateMs / st.evaluations)} / {F(st.maxEvaluateMs)}" : "N/A";
                row.v["buildings looked at (mean)"] = st.evaluations > 0 ? F((double)st.looked / st.evaluations) : "N/A";
                row.v["detail changes"] = st.transitions.ToString("N0");
                row.v["changes queued (max / at end)"] = $"{st.maxPending} / {pending}";
            }

            // Performance Mode (set-up A: it waits while the GPU Resident Drawer is on): the insides of the buildings far from
            // the camera not drawn; counted once every change is made (the first switching on reported apart)
            foreach (var shot in shots.Where(s => !previewOnly && !plan3 && s.name != "editing").Where(s => cameras.Contains(s.name))) // 2.x only
            {
                bool was = BuilderSettings.instance.performanceMode;
                BuilderSettings.instance.performanceMode = true;
                shot.set();
                var settle = Stopwatch.StartNew();
                yield return null;
                while (settle.Elapsed.TotalMinutes < 5 && (DetailSimulation.Views.Count() == 0 || DetailSimulation.Views.Any(v => v.Pending > 0)))
                {
                    SceneView.RepaintAll();
                    yield return null;
                }
                var row = new Row { setup = lastSetup, camera = shot.name, variant = "Performance Mode" };
                row.v["switch on ms"] = settle.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
                row.v["detail changes"] = InsideVisibility.HiddenBuildings.ToString("N0") + " hidden";
                foreach (var v in DetailSimulation.Views) v.ResetStats();
                int changesBefore = InsideVisibility.Changes;
                var m = Measure(row, shot, $"{lastSetup}_{shot.name}_performance");
                while (m.MoveNext()) yield return null;
                // what the changes cost while counting (the camera moving): each building's
                var applied = DetailSimulation.Views.SelectMany(v => v.stats.applyTimes ?? new List<float>()).Select(x => (double)x).OrderBy(x => x).ToList();
                row.v["detail look ms (mean / max)"] = $"building changes {applied.Count}, P95 {Percentile(applied, 0.95):0.00} ms, max {(applied.Count > 0 ? applied[applied.Count - 1] : 0):0.00} ms; renderers switched {InsideVisibility.Changes - changesBefore:N0}";
                var off = Stopwatch.StartNew();
                BuilderSettings.instance.performanceMode = was;
                yield return null;
                row.v["switch off ms"] = off.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
            }
            // City Preview (a window of its own, set-up A): the same cameras drawn with detail levels, far buildings as boxes,
            // instanced boxes or merged regions; first with nothing made yet (switch on ms), then each frame, then with the
            // M9.6: the LOD's switches (BB_STRESS_LODSWITCH=1, with LOD on)
            if (plan3 && PlanLod.On && Environment.GetEnvironmentVariable("BB_STRESS_LODSWITCH") == "1")
            {
                var ls = LodSwitch(view, buildings, all, notes);
                while (ls.MoveNext()) yield return null;
            }
            // proxies read back from the Library
            if (!cacheOnly && Environment.GetEnvironmentVariable("BB_STRESS_PREVIEW") != "0")
            {
                if (copies) { var useP = UseSetup("A", waited); while (useP.MoveNext()) yield return null; }
                var open = Stopwatch.StartNew();
                var preview = ScriptableObject.CreateInstance<CityPreviewWindow>();
                var rect = new Rect(0, 0, view.camera.pixelWidth, view.camera.pixelHeight);
                preview.Draw(rect, false);
                notes.AppendLine($"- City Preview: the window's first frame took {open.Elapsed.TotalMilliseconds:N0} ms (its own preview scene and camera).");
                foreach (var shot in shots.Where(s => s.name != "editing").Where(s => cameras.Contains(s.name)))
                {
                    ProxyCache.ClearAll();
                    CityRegions.Clear();
                    foreach (var (far, size) in new[] { (CityPreviewWindow.Far.Instanced, 100f), (CityPreviewWindow.Far.Boxes, 100f), (CityPreviewWindow.Far.Regions, 50f), (CityPreviewWindow.Far.Regions, 100f), (CityPreviewWindow.Far.Regions, 200f) })
                    {
                        CityRegions.Size = size;
                        shot.set();
                        yield return null;
                        preview.far = far;
                        preview.LookLike(view);
                        var row = new Row { setup = "A", camera = shot.name, variant = "City Preview, far as " + far.ToString().ToLowerInvariant() + (far == CityPreviewWindow.Far.Regions ? $" {size:0} m" : "") };
                        var on = Stopwatch.StartNew();
                        int settleFrames = 0;
                        do { preview.Draw(rect, false); settleFrames++; } while (preview.StillMaking && settleFrames < 5000);
                        row.v["switch on ms"] = $"{on.Elapsed.TotalMilliseconds:0} ({settleFrames} frames)";
                        var times = new List<double>();
                        var whole = new List<double>();
                        preview.split = Vector3.zero;
                        var t0 = Stopwatch.StartNew();
                        for (int i = 0; i < 120; i++)
                        {
                            if (shot.move != null) { shot.move((float)t0.Elapsed.TotalSeconds); preview.LookLike(view); }
                            var fw = Stopwatch.StartNew();
                            times.Add(preview.Draw(rect, false));
                            // the frame until the GPU has drawn it
                            if (preview.LastTexture != null) UnityEngine.Rendering.AsyncGPUReadback.Request(preview.LastTexture).WaitForCompletion();
                            whole.Add(fw.Elapsed.TotalMilliseconds);
                            if (i % 10 == 0) yield return null;
                        }
                        times.Sort();
                        whole.Sort();
                        row.v["preview split ms (levels / lists / render)"] = $"{preview.split.x / 120:0.0} / {preview.split.y / 120:0.0} / {preview.split.z / 120:0.0}";
                        row.v["preview CPU ms (mean / P95 / max)"] = $"{times.Average():0.0} / {Percentile(times, 0.95):0.0} / {times[times.Count - 1]:0.0}";
                        row.v["preview frame with GPU ms (mean / P99 / max)"] = $"{whole.Average():0.0} / {Percentile(whole, 0.99):0.0} / {whole[whole.Count - 1]:0.0}";
                        row.v["FPS"] = (1000.0 / whole.Average()).ToString("0.0", CultureInfo.InvariantCulture);
                        row.v["preview memory MB"] = ((ProxyCache.MemoryBytes + CityRegions.MemoryBytes) / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture);
                        var f = preview.last;
                        row.v["preview draws"] = f.draws.ToString("N0");
                        row.v["detail changes"] = $"full {f.full}, outside {f.exterior}, proxy {f.proxy}, box {f.box}";
                        row.v["regions"] = f.regions.ToString("N0");
                        row.v["proxies made / loaded / shared"] = $"{ProxyCache.Made:N0} / {ProxyCache.Loaded:N0} / {ProxyCache.Shared:N0}";
                        if (far == CityPreviewWindow.Far.Regions && f.regions > 0)
                        {
                            // one building in view moved a little: its region is made again
                            var moved = buildings.FirstOrDefault(x => preview.last.regions > 0 && x != null && GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(view.camera), BoundsOf(x.gameObject)));
                            if (moved != null)
                            {
                                double before = CityRegions.MakeMs;
                                moved.transform.position += new Vector3(0.01f, 0f, 0f);
                                CityRegions.MembersChanged();
                                var again = Stopwatch.StartNew();
                                preview.Draw(rect, false);
                                row.v["region made again ms"] = $"{again.Elapsed.TotalMilliseconds:0.0} frame, {CityRegions.MakeMs - before:0.0} making";
                                moved.transform.position -= new Vector3(0.01f, 0f, 0f);
                                CityRegions.MembersChanged();
                            }
                        }
                        if (far == CityPreviewWindow.Far.Regions)
                        {
                            ProxyCache.ClearMemory();
                            CityRegions.Clear();
                            if (shot.move != null) { shot.set(); preview.LookLike(view); }
                            var warm = Stopwatch.StartNew();
                            int warmFrames = 0;
                            do { preview.Draw(rect, false); warmFrames++; } while (preview.StillMaking && warmFrames < 5000);
                            row.v["from the Library ms"] = $"{warm.Elapsed.TotalMilliseconds:0} ({warmFrames} frames, {ProxyCache.Loaded:N0} loaded)";
                        }
                        rows.Add(row);
                        Debug.Log($"[Stress] A {shot.name} {row.variant}: {row.v["preview CPU ms (mean / P95 / max)"]} ms, switch on {row.v["switch on ms"]}");
                        yield return null;
                    }
                }
                Object.DestroyImmediate(preview);
                CityRegions.Size = 200f;
                ProxyCache.ClearMemory();
                CityRegions.Clear();
            }
            Selection.activeObject = null;
            PutBack();

            // the report
            string nl = Environment.NewLine;
            var md = new StringBuilder($"# Basic Builder render suite, {houses} houses{nl}{nl}");
            md.AppendLine($"- Unity {Application.unityVersion}, {SystemInfo.operatingSystem}, {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB, {SystemInfo.graphicsDeviceName}.");
            md.AppendLine($"- Graphics API {SystemInfo.graphicsDeviceType}; Scene View {view.camera.pixelWidth} x {view.camera.pixelHeight} px; quality level {QualitySettings.names[QualitySettings.GetQualityLevel()]}.");
            md.AppendLine($"- Profiler off; asynchronous shader compilation {(EditorSettings.asyncShaderCompilation ? "on" : "off")} (counts start only once nothing compiles).");
            md.AppendLine($"- Each count: {warmup:0} s to settle, then {repeats} x {duration:0} s. FPS: Scene View repaints a second; frame: the gap between two editor frames.");
            md.AppendLine($"- Cameras: overview (everything), district (size 150 m round the middle), street (eye height, 10 m/s along a street), editing (one house, a wall selected).");
            md.AppendLine("- N/A: Unity gives no such value here (in the editor, frame timing and some counters may not be there).");
            md.AppendLine();
            md.AppendLine("| set-up | camera | variant | " + string.Join(" | ", Columns) + " |");
            md.AppendLine("|---|---|---|" + string.Join("|", Columns.Select(_ => "---:")) + "|");
            foreach (var r in rows)
                md.AppendLine($"| {r.setup} | {r.camera} | {r.variant} | " + string.Join(" | ", Columns.Select(c => r.v.TryGetValue(c, out var s) ? s : "")) + " |");
            md.AppendLine().Append(notes);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Environment.GetEnvironmentVariable("BB_STRESS_OUT") ?? $"Logs/stress_render_{houses}.md", md.ToString());
            Debug.Log("[Stress]\n" + md);
        }
    }
}
