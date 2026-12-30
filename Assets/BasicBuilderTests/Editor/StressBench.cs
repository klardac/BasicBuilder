using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// How Basic Builder copes with size: a house, a ten-storey block and a neighbourhood of houses are built in new scenes and
    /// timed (building, rebuilding, a change, a drag, undo, saving, opening, baking). Not a test: run it with
    /// -executeMethod BasicBuilder.Tests.StressBench.Run (BB_STRESS_HOUSES sets the neighbourhood's size, 100 by default).
    /// In batch mode it ends with the method (use -quit). With a window (no -batchmode, no -quit) it also times the Scene
    /// View and the inspector, records the Profiler (Logs/stress_profile.data) and quits Unity when done.
    /// Writes Logs/stress_{batch|window}_{houses}.md.
    /// </summary>
    public static partial class StressBench
    {
        const string Folder = "Assets/__BBStress";
        // the library in a folder of its own (the project may have none): the houses get their themes' materials
        const string LibraryFolder = "Assets/__BBStressLibrary";
        static readonly MethodInfo repaintNow = typeof(EditorWindow).GetMethod("RepaintImmediately", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static bool windowed;
        static IEnumerator running;
        static int houses;
        // BB_STRESS_DEEP=1 (start Unity with -deepprofiling): the Profiler records only the build and the bake of each scene,
        // each saved to Logs/stress_deep_{houses}_{scene}_{step}.data; Dump() sums those by function
        static readonly bool deep = Environment.GetEnvironmentVariable("BB_STRESS_DEEP") == "1";
        // BB_STRESS_FRAME=1 (with a window, BB_STRESS_PROFILE=0): the Profiler records only the Scene View FPS counts, each
        // saved to Logs/stress_frame_{houses}_{scene}_{step}.data for Dump()
        static readonly bool frameProfile = Environment.GetEnvironmentVariable("BB_STRESS_FRAME") == "1";
        // BB_STRESS_FRAMEONLY=1: each scene stops after its Scene View counts (no inspector, save, open or bake)
        static readonly bool frameOnly = Environment.GetEnvironmentVariable("BB_STRESS_FRAMEONLY") == "1";
        // BB_STRESS_GRD=1: the render pipeline's GPU Resident Drawer on (and its renderer on Forward+) while the bench runs,
        // put back as it was before Unity quits
        static readonly bool residentDrawer = Environment.GetEnvironmentVariable("BB_STRESS_GRD") == "1";
        static readonly List<(SerializedObject so, string field, int was)> pipelineWas = new List<(SerializedObject, string, int)>();
        static string Name => $"Logs/stress_{(windowed ? "window" : "batch")}_{houses}";

        public static void Run()
        {
            windowed = !Application.isBatchMode;
            houses = int.TryParse(Environment.GetEnvironmentVariable("BB_STRESS_HOUSES"), out int n) ? n : 100;
            running = All();
            if (!windowed)
            {
                while (running.MoveNext()) { }
                return;
            }
            // BB_STRESS_PROFILE=0: no Profiler (it keeps every frame in memory, too much for a big run)
            if (deep)
            {
                ProfilerDriver.profileEditor = true;
                Debug.Log("[Stress] deep profiling: " + ProfilerDriver.deepProfiling);
            }
            else if (frameProfile) ProfilerDriver.profileEditor = true;
            if (residentDrawer) ResidentDrawer(true);
            else if (Environment.GetEnvironmentVariable("BB_STRESS_PROFILE") != "0")
            {
                ProfilerDriver.ClearAllFrames();
                ProfilerDriver.profileEditor = true;
                ProfilerDriver.enabled = true;
            }
            EditorApplication.update += Tick;
        }

        /// <summary>One step a frame, so the Profiler and the Scene View see real frames.</summary>
        static void Tick()
        {
            bool more;
            try { more = running.MoveNext(); }
            catch (Exception e) { Debug.LogError("[Stress] " + e); more = false; }
            if (more) return;
            EditorApplication.update -= Tick;
            if (ProfilerDriver.enabled) ProfilerDriver.SaveProfile(Name + "_profile.data");
            ProfilerDriver.enabled = false;
            if (residentDrawer) ResidentDrawer(false);
            PutBack();
            EditorApplication.Exit(0);
        }

        /// <summary>The GPU Resident Drawer (instanced drawing) and Forward+ on in the pipeline asset and its first renderer, or back as they were.</summary>
        internal static void ResidentDrawer(bool on)
        {
            if (!on)
            {
                foreach (var (so, field, was) in pipelineWas) { so.Update(); so.FindProperty(field).intValue = was; so.ApplyModifiedProperties(); }
                AssetDatabase.SaveAssets();
                Debug.Log("[Stress] GPU Resident Drawer put back");
                return;
            }
            var asset = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var pipeline = new SerializedObject(asset);
            var renderer = pipeline.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue;
            void Set(SerializedObject so, string field, int value)
            {
                var p = so.FindProperty(field);
                pipelineWas.Add((so, field, p.intValue));
                p.intValue = value;
                so.ApplyModifiedProperties();
            }
            // the drawer stays off unless the BatchRendererGroup shader variants are all kept
            Set(new SerializedObject(UnityEngine.Rendering.GraphicsSettings.GetGraphicsSettings()), "m_BrgStripping", (int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll);
            Set(new SerializedObject(renderer), "m_RenderingMode", 2); // Forward+
            Set(pipeline, "m_GPUResidentDrawerMode", 1); // instanced drawing
            Debug.Log($"[Stress] GPU Resident Drawer on: {asset.name}, {renderer.name}");
        }

        static IEnumerator All()
        {
            var rows = new List<(string name, List<(string key, string value)> values)>();
            var notes = new StringBuilder();
            string opened = EditorSceneManager.GetActiveScene().path;
            // the bakes leave backups: only those are removed afterwards
            bool hadBackups = AssetDatabase.IsValidFolder(HistoryOps.Root);
            var backups = hadBackups ? new HashSet<string>(AssetDatabase.FindAssets("", new[] { HistoryOps.Root }).Select(AssetDatabase.GUIDToAssetPath)) : new HashSet<string>();
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "__BBStress");
            if (renderOnly)
            {
                // the kept neighbourhood needs its library kept too (its materials)
                string library = reuseScene ? RefFolder + "/Library" : LibraryFolder;
                if (reuseScene && !AssetDatabase.IsValidFolder(RefFolder)) AssetDatabase.CreateFolder("Assets", "__BBStressRef");
                if (!(reuseScene && File.Exists($"{RefFolder}/houses_{houses}.unity"))) Library.Install(library, false);
                HouseOps.LibraryFolder = library;
                bool drewInsides = BuilderSettings.instance.selectedInsidesOnly;
                BuilderSettings.instance.selectedInsidesOnly = false;
                var suite = RenderSuite(notes);
                while (true)
                {
                    bool more;
                    try { more = suite.MoveNext(); }
                    catch (Exception e) { Debug.LogError("[Stress] render suite stopped: " + e); break; }
                    if (!more) break;
                    yield return null;
                }
                PutBack();
                BuilderSettings.instance.selectedInsidesOnly = drewInsides;
                Selection.activeObject = null;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
                HouseOps.LibraryFolder = Library.Folder;
                if (!reuseScene) AssetDatabase.DeleteAsset(LibraryFolder);
                if (!string.IsNullOrEmpty(opened) && File.Exists(opened)) EditorSceneManager.OpenScene(opened, OpenSceneMode.Single);
                yield break;
            }
            Library.Install(LibraryFolder, false);
            HouseOps.LibraryFolder = LibraryFolder;
            // every inside drawn, as before the setting (its gain is counted on its own below); put back at the end
            bool insidesWas = BuilderSettings.instance.selectedInsidesOnly;
            BuilderSettings.instance.selectedInsidesOnly = false;

            // BB_STRESS_BAKE_ONLY=1: a bake of neighbourhoods of BB_STRESS_BAKE_SIZES houses (100,500,1000 by default), each
            // step of it timed, to see how it grows
            if (Environment.GetEnvironmentVariable("BB_STRESS_BAKE_ONLY") == "1")
            {
                // 0: the kept reference neighbourhood of BB_STRESS_HOUSES houses (Assets/__BBStressRef), opened, not built
                var sizes = (Environment.GetEnvironmentVariable("BB_STRESS_BAKE_SIZES") ?? "100,500,1000").Split(',').Select(int.Parse).ToList();
                notes.AppendLine("| Houses | Parts | Bake | Steps (ms) |");
                notes.AppendLine("|---|---|---|---|");
                foreach (int n in sizes)
                {
                    string refScene = $"{RefFolder}/houses_{houses}.unity";
                    if (n == 0 && File.Exists(refScene)) EditorSceneManager.OpenScene(refScene, OpenSceneMode.Single);
                    else
                    {
                        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                        Neighbourhood(n, new StringBuilder());
                    }
                    BuilderSystem.RefreshAll();
                    yield return null;
                    var buildingRoots = Object.FindObjectsByType<Building>(FindObjectsSortMode.None).Select(b => b.gameObject).ToArray();
                    int partCount = BuilderSystem.PartsUnder(buildingRoots).Count;
                    BuilderSystem.Timing = new Dictionary<string, double>();
                    var watch = Stopwatch.StartNew();
                    BakeOps.Bake(buildingRoots, new BakeOptions());
                    double ms = watch.Elapsed.TotalMilliseconds;
                    string steps = string.Join(", ", BuilderSystem.Timing.Where(kv => kv.Key.StartsWith("bake") || kv.Key.StartsWith("backup") || kv.Value > 500).OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:N0}"));
                    BuilderSystem.Timing = null;
                    notes.AppendLine($"| {n:N0} | {partCount:N0} | {ms / 1000.0:N1} s | {steps} |");
                    Debug.Log($"[Stress] bake {n} houses, {partCount} parts: {ms / 1000.0:N1} s ({steps})");
                    File.WriteAllText("Logs/stress_bake.md", "# Basic Builder bake by size" + Environment.NewLine + Environment.NewLine + notes);
                    Undo.ClearAll();
                    yield return null;
                }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
                HouseOps.LibraryFolder = Library.Folder;
                AssetDatabase.DeleteAsset(LibraryFolder);
                if (!hadBackups) AssetDatabase.DeleteAsset(HistoryOps.Root);
                else
                    foreach (var p in AssetDatabase.FindAssets("", new[] { HistoryOps.Root }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !backups.Contains(p)).ToList())
                        AssetDatabase.DeleteAsset(p);
                BuilderSettings.instance.selectedInsidesOnly = insidesWas;
                if (!string.IsNullOrEmpty(opened) && File.Exists(opened)) EditorSceneManager.OpenScene(opened, OpenSceneMode.Single);
                yield break;
            }

            var scenes = new (string title, string name, Func<List<GameObject>> build)[]
            {
                ("House", "house", () => new List<GameObject> { House(Vector3.zero, 0) }),
                ("Block, 10 storeys", "block", () => new List<GameObject> { Block() }),
                ($"{houses} houses", "houses", () => Neighbourhood(houses, notes)),
                ($"{houses} houses, one level", "onelevel", () => new List<GameObject> { OneLevel(houses) }),
            };
            string only = Environment.GetEnvironmentVariable("BB_STRESS_ONLY");
            foreach (var (title, name, build) in scenes)
            {
                if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(name)) continue;
                var values = new List<(string, string)>();
                rows.Add((title, values));
                var steps = Measure(name, build, values, notes);
                while (true)
                {
                    bool more;
                    try { more = steps.MoveNext(); }
                    catch (Exception e) { notes.AppendLine($"- {name} stopped: {e.GetType().Name}: {e.Message}"); Debug.LogException(e); break; }
                    if (!more) break;
                    yield return null;
                }
                GUIUtility.hotControl = 0;
                Selection.activeObject = null;
                Undo.ClearAll();
                yield return null;
            }
            BuilderSettings.instance.selectedInsidesOnly = insidesWas;

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
            HouseOps.LibraryFolder = Library.Folder;
            AssetDatabase.DeleteAsset(LibraryFolder);
            if (!hadBackups) AssetDatabase.DeleteAsset(HistoryOps.Root);
            else
                foreach (var p in AssetDatabase.FindAssets("", new[] { HistoryOps.Root }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !backups.Contains(p)).ToList())
                    AssetDatabase.DeleteAsset(p);
            if (!string.IsNullOrEmpty(opened) && File.Exists(opened)) EditorSceneManager.OpenScene(opened, OpenSceneMode.Single);

            string nl = Environment.NewLine;
            var md = new StringBuilder($"# Basic Builder stress run{nl}{nl}Unity {Application.unityVersion}, {SystemInfo.processorType}, " +
                                       $"{SystemInfo.systemMemorySize} MB, {SystemInfo.graphicsDeviceName}, {(windowed ? "with a window" : "batch mode")}.{nl}{nl}");
            md.AppendLine("| | " + string.Join(" | ", rows.Select(r => r.name)) + " |");
            md.AppendLine("|---|" + string.Join("|", rows.Select(_ => "---:")) + "|");
            foreach (var key in rows.SelectMany(r => r.values.Select(v => v.key)).Distinct())
                md.AppendLine($"| {key} | " + string.Join(" | ", rows.Select(r => r.values.FirstOrDefault(v => v.key == key).value ?? "")) + " |");
            md.AppendLine().Append(notes);
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Name + ".md", md.ToString());
            Debug.Log("[Stress]\n" + md);
        }

        // the Profiler takes its frames in a while after them (a big one longer): wait for a few after the step, ten minutes at most
        static bool DeepPending(Stopwatch wait) => ProfilerDriver.lastFrameIndex - ProfilerDriver.firstFrameIndex < 4 && wait.Elapsed.TotalMinutes < 10;

        static void SaveDeep(string scene, string step)
        {
            ProfilerDriver.enabled = false;
            ProfilerDriver.SaveProfile($"Logs/stress_deep_{houses}_{scene}_{step}.data");
            ProfilerDriver.ClearAllFrames();
        }

        /// <summary>
        /// -executeMethod BasicBuilder.Tests.StressBench.Dump with BB_PROFILE_FILES (paths split by ';'): each profile summed
        /// by function over all its frames, to the same path with .csv (total ms counted once a stack, self ms, calls).
        /// </summary>
        public static void Dump()
        {
            foreach (var path in Environment.GetEnvironmentVariable("BB_PROFILE_FILES").Split(';'))
            {
                if (!ProfilerDriver.LoadProfile(path, false)) { Debug.LogError("[Stress] cannot load " + path); continue; }
                var sums = new Dictionary<string, (double total, double self, double calls)>();
                for (int f = ProfilerDriver.firstFrameIndex; f >= 0 && f <= ProfilerDriver.lastFrameIndex; f++)
                    using (var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                        if (view.valid) Sum(view, view.GetRootItemID(), new HashSet<string>(), sums);
                var csv = new StringBuilder("function;total ms;self ms;calls\n");
                foreach (var kv in sums.OrderByDescending(kv => kv.Value.total))
                    csv.Append($"{kv.Key.Replace(';', ',')};{kv.Value.total:F1};{kv.Value.self:F1};{kv.Value.calls:F0}\n");
                File.WriteAllText(Path.ChangeExtension(path, ".csv"), csv.ToString());
                Debug.Log($"[Stress] {path}: {ProfilerDriver.lastFrameIndex - ProfilerDriver.firstFrameIndex + 1} frames, {sums.Count} functions");
            }
        }

        // a function inside itself (recursion) counts its total once, at the outermost call
        static void Sum(HierarchyFrameDataView view, int id, HashSet<string> open, Dictionary<string, (double total, double self, double calls)> sums)
        {
            var kids = new List<int>();
            view.GetItemChildren(id, kids);
            foreach (int k in kids)
            {
                string n = view.GetItemName(k);
                bool outer = open.Add(n);
                sums.TryGetValue(n, out var s);
                sums[n] = (s.total + (outer ? view.GetItemColumnDataAsDouble(k, HierarchyFrameDataView.columnTotalTime) : 0),
                           s.self + view.GetItemColumnDataAsDouble(k, HierarchyFrameDataView.columnSelfTime),
                           s.calls + view.GetItemColumnDataAsDouble(k, HierarchyFrameDataView.columnCalls));
                Sum(view, k, open, sums);
                if (outer) open.Remove(n);
            }
        }

        static List<GameObject> Neighbourhood(int houses, StringBuilder notes)
        {
            var list = new List<GameObject>();
            var each = new List<double>();
            int side = Mathf.CeilToInt(Mathf.Sqrt(houses));
            for (int i = 0; i < houses; i++)
            {
                var sw = Stopwatch.StartNew();
                list.Add(House(new Vector3(i % side * 18f, 0f, i / side * 16f), i));
                each.Add(sw.Elapsed.TotalMilliseconds);
            }
            int k = Mathf.Min(10, houses);
            notes.AppendLine($"- Adding a house to the neighbourhood: the first {k} took {each.Take(k).Average():N0} ms each, " +
                             $"the last {k} {each.Skip(houses - k).Average():N0} ms each.");
            // M9.4e: BB_STRESS_LOD=1 gives the 3.0 houses the LOD prototype's levels (BB_STRESS_LOD1 / BB_STRESS_LOD2: their screen heights)
            if (plan3 && Environment.GetEnvironmentVariable("BB_STRESS_LOD") == "1")
            {
                if (float.TryParse(Environment.GetEnvironmentVariable("BB_STRESS_LOD1"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float l1)) PlanLod.Lod1 = l1;
                if (float.TryParse(Environment.GetEnvironmentVariable("BB_STRESS_LOD2"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float l2)) PlanLod.Lod2 = l2;
                var sw = Stopwatch.StartNew();
                // M9.5: LOD2 for every house first; then LOD1 for every one too (to measure its size), let go past the cap
                PlanLod.On = true;
                PlanLod.Flush();
                double two = sw.Elapsed.TotalSeconds;
                var (meshes, t0, _, t2, kb2, _) = PlanLod.Stats();
                float cap = PlanLod.CapMB;
                PlanLod.CapMB = float.PositiveInfinity;
                PlanLod.Flush(one: true);
                var (_, _, t1, _, kbAll, ones) = PlanLod.Stats();
                PlanLod.CapMB = cap;
                PlanLod.Flush();
                var (_, _, _, _, kbKept, kept) = PlanLod.Stats();
                notes.AppendLine($"- M9.5 LOD on (LOD1 below {PlanLod.Lod1:0.###}, LOD2 below {PlanLod.Lod2:0.###} of the screen's height): LOD2 made in {two:0.0} s, LOD1 for all in {sw.Elapsed.TotalSeconds - two:0.0} s more; " +
                                 $"{meshes} distinct meshes, triangles LOD0 / LOD1 / LOD2 {t0:N0} / {t1:N0} ({100.0 * t1 / Math.Max(1, t0):0}%) / {t2:N0} ({100.0 * t2 / Math.Max(1, t0):0.0}%); " +
                                 $"LOD2 meshes {kb2 / 1024.0:0.0} MB, with every LOD1 {kbAll / 1024.0:0.0} MB ({ones} LOD1 meshes), kept under the {cap:0} MB cap {kbKept / 1024.0:0.0} MB ({kept} LOD1 meshes; the rest made again when a camera needs them).");
            }
            return list;
        }

        /// <summary>A neighbourhood drawn by hand on one level: three rooms a house (two side by side, one behind), with roofs.</summary>
        static GameObject OneLevel(int houses)
        {
            var b = LevelOps.CreateBuilding("Neighbourhood", new Vector3(0f, 0f, 200f));
            b.GetLevels()[0].height = 3f;
            LevelOps.Restack(b);
            var level = b.GetLevels()[0].transform;
            int side = Mathf.CeilToInt(Mathf.Sqrt(houses));
            for (int i = 0; i < houses; i++)
            {
                var at = new Vector3(i % side * 16f, 0f, i / side * 14f);
                RoomLayout.Create(level, at + new Vector3(2.5f, 0f, 2.5f), Quaternion.identity, 5f, 5f, 0.2f, true);
                RoomLayout.Create(level, at + new Vector3(7.5f, 0f, 2.5f), Quaternion.identity, 5f, 5f, 0.2f, true);
                RoomLayout.Create(level, at + new Vector3(2.5f, 0f, 7f), Quaternion.identity, 5f, 4f, 0.2f, true);
            }
            BuilderSystem.RefreshAll();
            return b.gameObject;
        }

        // M9.1: BB_STRESS_SYSTEM=3 builds the neighbourhood of 3.0 houses (BuildingData); BB_STRESS_VARIED=1 gives each its own size and seed
        internal static readonly bool plan3 = Environment.GetEnvironmentVariable("BB_STRESS_SYSTEM") == "3";
        static readonly bool varied = Environment.GetEnvironmentVariable("BB_STRESS_VARIED") == "1";

        static GameObject House(Vector3 at, int i)
        {
            string[] themes = { "Brick", "Modern", "Rustic" };
            if (plan3)
            {
                var theme = Library.Theme(themes[i % 3], LibraryFolder);
                var o = varied ? HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, theme, HouseSide.MinusZ, i) : HouseOptions.Box(11f, 9f, 2, theme, HouseSide.MinusZ);
                var d = PlanHouse.Create(at, o, "House " + i);
                // M9.7e: BB_STRESS_FURNITURE=n: n pieces of furniture in each house's rooms
                if (int.TryParse(Environment.GetEnvironmentVariable("BB_STRESS_FURNITURE"), out int furniture) && furniture > 0) PlanFurnitureBench.Furnish(d, furniture, i);
                PlanMeshes.Build(d);
                return d.gameObject;
            }
            var outline = i % 2 == 0 ? HouseOps.Rectangle(11f, 9f) : LShape();
            return HouseOps.Create(at, outline, 2, 0.2f, Library.Theme(themes[i % 3], LibraryFolder), HouseSide.MinusZ).gameObject;
        }

        static List<Vector2> LShape() => new List<Vector2>
        {
            new Vector2(-6f, -4.5f), new Vector2(6f, -4.5f), new Vector2(6f, 0f), new Vector2(0f, 0f), new Vector2(0f, 4.5f), new Vector2(-6f, 4.5f),
        };

        /// <summary>Ten storeys of 24 x 12 m: outside walls with rows of windows (arrays), three walls across, a floor.</summary>
        static GameObject Block()
        {
            var b = LevelOps.CreateBuilding("Block", new Vector3(0f, 0f, -60f));
            b.GetLevels()[0].height = 3f;
            for (int i = 1; i < 10; i++) LevelOps.AddLevel(b, true);
            LevelOps.Restack(b);
            PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));
            foreach (var l in b.GetLevels())
            {
                var front = PartOps.CreateWall(new[] { P(0, 0), P(24, 0) }, false, l.transform, 0.25f);
                PartOps.CreateWall(new[] { P(24, 0), P(24, 12) }, false, l.transform, 0.25f);
                var back = PartOps.CreateWall(new[] { P(0, 12), P(24, 12) }, false, l.transform, 0.25f);
                PartOps.CreateWall(new[] { P(0, 0), P(0, 12) }, false, l.transform, 0.25f);
                foreach (float x in new[] { 6f, 12f, 18f }) PartOps.CreateWall(new[] { P(x, 0), P(x, 12) }, false, l.transform, 0.12f);
                PartOps.CreateFloor(new[] { P(0, 0), P(24, 0), P(24, 12), P(0, 12) }, l.transform);
                foreach (var (w, z) in new[] { (front, 0f), (back, 12f) })
                {
                    var go = new GameObject("Window");
                    go.transform.SetParent(w.transform, false);
                    go.transform.localPosition = new Vector3(1.5f, 1f, z);
                    var o = go.AddComponent<BuilderOpening>();
                    o.width = 1.2f;
                    OpeningOps.AddModel(o);
                    var a = ArrayOps.Add(go);
                    a.count = 8;
                    a.spacing = 3f;
                }
            }
            BuilderSystem.RefreshAll();
            return b.gameObject;
        }

        static double Ms(Action a, int times = 1)
        {
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < times; i++) a();
            return sw.Elapsed.TotalMilliseconds / times;
        }

        static string F(double ms) => ms < 10 ? $"{ms:N1} ms" : $"{ms:N0} ms";

        static IEnumerator Measure(string name, Func<List<GameObject>> build, List<(string, string)> v, StringBuilder notes)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Undo.ClearAll();
            GC.Collect();
            long mem0 = Profiler.GetTotalAllocatedMemoryLong();
            List<GameObject> roots = null;
            if (deep) { ProfilerDriver.ClearAllFrames(); ProfilerDriver.enabled = true; yield return null; }
            v.Add(("Build", F(Ms(() => roots = build()))));
            BuilderSystem.RefreshAll();
            yield return null;
            if (deep) { var wait = Stopwatch.StartNew(); while (DeepPending(wait)) yield return null; SaveDeep(name, "build"); }
            var parts = BakeOps.Collect(roots.ToArray());
            var counts = MeshStats.Of(parts, out int objects);
            v.Add(("Parts", $"{parts.Count:N0}"));
            AddMeshes(v, "", roots);
            v.Add((ProfilerDriver.enabled ? "Memory allocated (Profiler on)" : "Memory allocated", $"{(Profiler.GetTotalAllocatedMemoryLong() - mem0) / 1048576.0:N0} MB"));

            v.Add(("Refresh, nothing changed", F(Ms(() => BuilderSystem.RefreshAll(), 5))));
            v.Add(("  of it: rooms", F(Ms(RoomLayout.UpdateAll, 5))));
            v.Add(("  of it: arrays", F(Ms(ArrayOps.UpdateAll, 5))));
            // and each kind of part's checks (nothing to build), the costliest first
            var byKind = new Dictionary<string, double>();
            bool wallPass = WallJoins.BeginPass(), cutterPass = BooleanOps.BeginPass(), edgePass = FloorEdges.BeginPass();
            try
            {
                foreach (var p in parts)
                {
                    var sw = Stopwatch.StartNew();
                    BuilderSystem.Refresh(p, false);
                    string kind = p.GetType().Name.Replace("Builder", "");
                    byKind[kind] = (byKind.TryGetValue(kind, out double t) ? t : 0) + sw.Elapsed.TotalMilliseconds;
                }
            }
            finally
            {
                if (wallPass) WallJoins.EndPass();
                if (cutterPass) BooleanOps.EndPass();
                if (edgePass) FloorEdges.EndPass();
            }
            foreach (var kv in byKind.OrderByDescending(kv => kv.Value).Take(4))
                v.Add(($"  of it: {kv.Key} ({parts.Count(p => p.GetType().Name.Replace("Builder", "") == kv.Key)})", F(kv.Value)));
            // a floor's checks: the walls along its edges, and its holes (cutters, stairwells)
            var floors = parts.OfType<BuilderFloor>().ToList();
            if (floors.Count > 0)
            {
                bool w2 = WallJoins.BeginPass(), c2 = BooleanOps.BeginPass(), e2 = FloorEdges.BeginPass();
                try
                {
                    var mats = new List<Material>();
                    var fields = new List<(Object, string)>();
                    var sw = Stopwatch.StartNew();
                    foreach (var f in floors) FloorEdges.Slots(f, f.topOffset - BuilderSystem.FloorThickness(f), mats, fields);
                    v.Add(("    floors: walls along their edges", F(sw.Elapsed.TotalMilliseconds)));
                    sw.Restart();
                    foreach (var f in floors) FloorHoles.Collect(f, BuilderSystem.FloorThickness(f));
                    v.Add(("    floors: their holes", F(sw.Elapsed.TotalMilliseconds)));
                }
                finally
                {
                    if (w2) WallJoins.EndPass();
                    if (c2) BooleanOps.EndPass();
                    if (e2) FloorEdges.EndPass();
                }
            }
            yield return null;
            v.Add(("Rebuild everything", F(Ms(() => BuilderSystem.RefreshAll(true)))));
            yield return null;

            var walls = parts.OfType<BuilderWall>().ToList();
            var wall = walls[walls.Count / 2];
            void Change() { wall.thickness = wall.thickness > 0.22f ? 0.2f : 0.25f; BuilderSystem.RefreshAll(); }
            v.Add(("One wall changed", F(Ms(Change, 5))));
            // as the editor does it: only the wall's building and the ones near it
            void ChangeHere() { wall.thickness = wall.thickness > 0.22f ? 0.2f : 0.25f; BuilderSystem.RefreshChanged(new Object[] { wall }); }
            v.Add(("One wall changed, near it only", F(Ms(ChangeHere, 5))));
            Selection.activeGameObject = wall.gameObject;
            GUIUtility.hotControl = 12345;
            v.Add(("One wall dragged (a frame)", F(Ms(Change, 5))));
            GUIUtility.hotControl = 0;
            // the same wall and the parts in it built on their own, nothing else looked at
            var own = new List<Component>();
            foreach (var t in BuilderSystem.PartTypes) own.AddRange(wall.GetComponentsInChildren(t, true));
            void Alone() { wall.thickness = wall.thickness > 0.22f ? 0.2f : 0.25f; BuilderSystem.Refresh(own, false); }
            v.Add(($"  of it: the wall alone ({own.Count} parts)", F(Ms(Alone, 5))));
            // the wall's own mesh, then the models in it, each timed on its own
            var models = own.Where(p => p != wall).ToList();
            double wallMs = 0, modelMs = 0;
            for (int i = 0; i < 5; i++)
            {
                wall.thickness = wall.thickness > 0.22f ? 0.2f : 0.25f;
                var sw = Stopwatch.StartNew();
                BuilderSystem.Refresh(new List<Component> { wall }, false);
                wallMs += sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                BuilderSystem.Refresh(models, false);
                modelMs += sw.Elapsed.TotalMilliseconds;
            }
            v.Add(("    the wall's mesh", F(wallMs / 5)));
            v.Add(($"    the {models.Count} parts in it", F(modelMs / 5)));
            // a room's rooms laid out again (what a held room wall waits for)
            if (wall.GetComponentInParent<BuilderRoom>() != null)
            {
                v.Add(("    rooms looked at, none changed", F(Ms(RoomLayout.UpdateAll, 5))));
                v.Add(("    its rooms laid out", F(Ms(() => { wall.thickness = wall.thickness > 0.22f ? 0.2f : 0.25f; EditorUtility.SetDirty(wall); RoomLayout.UpdateAll(); }, 5))));
            }
            // let go: the editor rebuilds what the selection touches
            v.Add(("  then released", F(Ms(() => BuilderSystem.RefreshChanged(new Object[] { wall })))));
            Selection.activeObject = null;
            yield return null;

            Undo.IncrementCurrentGroup();
            Undo.RecordObject(wall, "Stress");
            wall.thickness += 0.05f;
            Undo.IncrementCurrentGroup();
            BuilderSystem.RefreshAll();
            // as the editor does it: what the undo changed is told by the buildings' change counts
            v.Add(("Undo (and rebuild)", F(Ms(() => { Undo.PerformUndo(); BuilderSystem.RefreshPending(); }))));
            v.Add(("Redo (and rebuild)", F(Ms(() => { Undo.PerformRedo(); BuilderSystem.RefreshPending(); }))));
            yield return null;

            if (windowed)
            {
                var view = Look(roots);
                v.Add(("Scene View frame (CPU)", F(Ms(() => Paint(view), 30))));
                var fps = new List<double>();
                var count = Frames(view, fps, name, "all");
                while (count.MoveNext()) yield return null;
                v.Add(("Scene View FPS", $"{fps[0]:N0}"));
                v.Add(("  longest frame", F(fps[1])));
                // the same frame without the insides (hidden in the Scene View, or switched off as a light stand-in for a
                // house would leave them), and with no house at all: what drawing the parts costs and what the editor does
                GameObject[] inside = null;
                v.Add(("  insides found (every building)", F(Ms(() => inside = InteriorOps.Interior(parts).Where(p => p != null).Select(p => p.gameObject).Distinct().ToArray()))));
                notes.AppendLine($"- {name}: {inside.Length:N0} inside parts (as an exterior-only bake leaves out).");
                var insideRenderers = inside.SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
                var without = new (string label, string step, Action on, Action off)[]
                {
                    ("insides hidden", "hidden", () => SceneVisibilityManager.instance.Hide(inside, false), () => SceneVisibilityManager.instance.Show(inside, false)),
                    ("insides not drawn", "notdrawn", () => { foreach (var r in insideRenderers) r.forceRenderingOff = true; }, () => { foreach (var r in insideRenderers) r.forceRenderingOff = false; }),
                    ("insides switched off", "insideoff", () => { foreach (var g in inside) g.SetActive(false); }, () => { foreach (var g in inside) g.SetActive(true); }),
                    ("houses switched off", "housesoff", () => { foreach (var r in roots) if (r != null) r.SetActive(false); }, () => { foreach (var r in roots) if (r != null) r.SetActive(true); }),
                };
                foreach (var (label, step, on, off) in without)
                {
                    v.Add(($"  {label}: switch", F(Ms(on))));
                    yield return null;
                    BuilderSystem.RefreshPending();
                    yield return null;
                    v.Add(($"  {label}: frame (CPU)", F(Ms(() => Paint(view), 10))));
                    fps.Clear();
                    count = Frames(view, fps, name, step);
                    while (count.MoveNext()) yield return null;
                    v.Add(($"  {label}: FPS", $"{fps[0]:N0}"));
                    v.Add(($"  {label}: longest frame", F(fps[1])));
                    off();
                    yield return null;
                    BuilderSystem.RefreshPending();
                    yield return null;
                }
                if (frameOnly) yield break;
                Selection.activeGameObject = wall.gameObject;
                yield return null;
                v.Add(("Scene View frame, wall selected (CPU)", F(Ms(() => Paint(view), 30))));
                GUIUtility.hotControl = 12345;
                v.Add(("Scene View frame, dragging a wall (CPU)", F(Ms(() => { Change(); Paint(view); }, 10))));
                GUIUtility.hotControl = 0;
                BuilderSystem.RefreshAll();
                Selection.activeObject = null;
                yield return null;
                var house = roots.Select(r => r.GetComponent<BuilderHouse>()).FirstOrDefault(h => h != null);
                v.Add(("Inspector, wall", Inspect(wall)));
                v.Add(("Inspector, building", Inspect(roots[0].GetComponent<Building>())));
                if (house != null) v.Add(("Inspector, house", Inspect(house)));
                notes.AppendLine($"- {name}: the Scene View is {view.position.width:N0} x {view.position.height:N0}.");
                yield return null;
            }

            string path = $"{Folder}/{name}.unity";
            v.Add(("Save scene", F(Ms(() => EditorSceneManager.SaveScene(scene, path)))));
            v.Add(("Scene file", $"{new FileInfo(path).Length / 1048576.0:N1} MB"));
            notes.AppendLine($"- {name}: the scene file by what is in it: {FileShare(path)}.");
            yield return null;
            v.Add(("Open scene", F(Ms(() => EditorSceneManager.OpenScene(path, OpenSceneMode.Single)))));
            v.Add(("First refresh after opening", F(Ms(() => BuilderSystem.RefreshAll()))));
            yield return null;

            var buildings = Object.FindObjectsByType<Building>(FindObjectsSortMode.None).Select(b => b.gameObject).ToArray();
            BakeReport report = default;
            if (deep) { ProfilerDriver.ClearAllFrames(); ProfilerDriver.enabled = true; yield return null; }
            // from here on, the baked scene (rows starting "Baked:", the bake's own first)
            v.Add(("Baked: bake time", F(Ms(() => report = BakeOps.Bake(buildings, new BakeOptions())))));
            if (deep) { var wait = Stopwatch.StartNew(); while (DeepPending(wait)) yield return null; SaveDeep(name, "bake"); yield break; }
            v.Add(("Baked: meshes shared by the bake", $"{report.sharedMeshes:N0}"));
            AddMeshes(v, "Baked: ", buildings);
            v.Add(("Baked: refresh, nothing changed", F(Ms(() => BuilderSystem.RefreshAll(), 5))));
            yield return null;
            string bakedPath = $"{Folder}/{name}_baked.unity";
            v.Add(("Baked: save scene", F(Ms(() => EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), bakedPath)))));
            v.Add(("Baked: scene file", $"{new FileInfo(bakedPath).Length / 1048576.0:N1} MB"));
            yield return null;
            v.Add(("Baked: open scene", F(Ms(() => EditorSceneManager.OpenScene(bakedPath, OpenSceneMode.Single)))));
            v.Add(("Baked: first refresh after opening", F(Ms(() => BuilderSystem.RefreshAll()))));
            yield return null;
            if (windowed)
            {
                var view = Look(SceneManager.GetActiveScene().GetRootGameObjects().ToList());
                v.Add(("Baked: Scene View frame (CPU)", F(Ms(() => Paint(view), 30))));
                var fps = new List<double>();
                var count = Fps(view, fps);
                while (count.MoveNext()) yield return null;
                v.Add(("Baked: Scene View FPS", $"{fps[0]:N0}"));
                v.Add(("Baked:   longest frame", F(fps[1])));
            }
            notes.AppendLine($"- {name}: {objects:N0} objects with a mesh, {counts}.");
        }

        /// <summary>Every object with a mesh under the roots: how many, their triangles, the meshes (shared ones once) and their memory.</summary>
        static void AddMeshes(List<(string, string)> v, string prefix, IEnumerable<GameObject> roots)
        {
            int objects = 0;
            long tris = 0;
            var meshes = new HashSet<Mesh>();
            foreach (var r in roots)
            {
                if (r == null) continue;
                foreach (var mf in r.GetComponentsInChildren<MeshFilter>(true))
                {
                    var m = mf.sharedMesh;
                    if (m == null) continue;
                    objects++;
                    for (int s = 0; s < m.subMeshCount; s++)
                        if (m.GetTopology(s) == MeshTopology.Triangles) tris += m.GetIndexCount(s) / 3;
                    meshes.Add(m);
                }
            }
            v.Add((prefix + "Objects with a mesh", $"{objects:N0}"));
            v.Add((prefix + "Triangles", $"{tris:N0}"));
            v.Add((prefix + "Meshes (shared ones once)", $"{meshes.Count:N0}"));
            v.Add((prefix + "Mesh memory", $"{meshes.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)) / 1048576.0:N1} MB"));
        }

        // ------------------------------------------------------------------ with a window

        static void Paint(EditorWindow w)
        {
            if (repaintNow == null) throw new MissingMethodException("EditorWindow.RepaintImmediately");
            repaintNow.Invoke(w, null);
        }

        /// <summary>The Scene View, looking at everything built from above at an angle; drawn a few times first.</summary>
        static SceneView Look(List<GameObject> roots)
        {
            var view = EditorWindow.GetWindow<SceneView>();
            view.Focus();
            var renderers = roots.Where(r => r != null).SelectMany(r => r.GetComponentsInChildren<Renderer>()).ToList();
            var bounds = renderers.Count > 0 ? renderers[0].bounds : new Bounds();
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            view.LookAt(bounds.center, Quaternion.Euler(35f, 30f, 0f), bounds.extents.magnitude, false, true);
            for (int i = 0; i < 3; i++) Paint(view);
            return view;
        }

        /// <summary>The FPS count (see Fps), recorded by the Profiler with BB_STRESS_FRAME=1.</summary>
        static IEnumerator Frames(SceneView view, List<double> result, string scene, string step)
        {
            if (frameProfile) { ProfilerDriver.ClearAllFrames(); ProfilerDriver.enabled = true; }
            var count = Fps(view, result);
            while (count.MoveNext()) yield return null;
            var drawer = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEngine.Rendering.GPUResidentDrawer")).FirstOrDefault(t => t != null)?.GetMethod("IsEnabled", BindingFlags.Static | BindingFlags.NonPublic);
            Debug.Log($"[Stress] {scene} {step}: GPU Resident Drawer {(drawer != null ? drawer.Invoke(null, null) : "?")}");
            if (!frameProfile) yield break;
            ProfilerDriver.enabled = false;
            Debug.Log($"[Stress] {scene} {step}: {ProfilerDriver.lastFrameIndex - ProfilerDriver.firstFrameIndex + 1} frames recorded");
            ProfilerDriver.SaveProfile($"Logs/stress_frame_{houses}_{scene}_{step}.data");
            ProfilerDriver.ClearAllFrames();
        }

        /// <summary>
        /// How many times a second the Scene View is drawn when asked every frame, over three seconds after one second to
        /// settle (imports and deferred work after a bake), and the longest gap between two editor frames meanwhile.
        /// </summary>
        static IEnumerator Fps(SceneView view, List<double> result)
        {
            var settle = Stopwatch.StartNew();
            while (settle.Elapsed.TotalSeconds < 1)
            {
                view.Repaint();
                yield return null;
            }
            int frames = 0;
            void Count(SceneView s) { if (s == view && Event.current.type == EventType.Repaint) frames++; }
            SceneView.duringSceneGui += Count;
            var sw = Stopwatch.StartNew();
            double last = 0, longest = 0;
            try
            {
                while (sw.Elapsed.TotalSeconds < 3)
                {
                    view.Repaint();
                    yield return null;
                    double now = sw.Elapsed.TotalMilliseconds;
                    longest = System.Math.Max(longest, now - last);
                    last = now;
                }
            }
            finally { SceneView.duringSceneGui -= Count; }
            result.Add(frames / sw.Elapsed.TotalSeconds);
            result.Add(longest);
        }

        /// <summary>A saved scene's bytes by kind of object (scripts by name), the largest first.</summary>
        static string FileShare(string path)
        {
            var bytes = new Dictionary<string, long>();
            var count = new Dictionary<string, int>();
            string kind = null;
            long size = 0;
            void Close()
            {
                if (kind == null) return;
                bytes[kind] = (bytes.TryGetValue(kind, out long b) ? b : 0) + size;
                count[kind] = (count.TryGetValue(kind, out int n) ? n : 0) + 1;
            }
            foreach (var line in File.ReadLines(path))
            {
                if (line.StartsWith("--- !u!"))
                {
                    Close();
                    kind = null;
                    size = 0;
                }
                else if (kind == null && line.Length > 0 && !line.StartsWith(" ")) kind = line.TrimEnd(':');
                else if (kind == "MonoBehaviour" && line.StartsWith("  m_Script: ") && line.Contains("guid: "))
                {
                    string guid = line.Substring(line.IndexOf("guid: ") + 6, 32);
                    kind = "MonoBehaviour " + Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid));
                }
                size += line.Length + 1;
            }
            Close();
            return string.Join(", ", bytes.OrderByDescending(kv => kv.Value).Take(8)
                .Select(kv => $"{kv.Key} {kv.Value / 1048576.0:N1} MB ({count[kv.Key]:N0})"));
        }

        /// <summary>How long a part's inspector takes to draw (a layout and a repaint pass), in a window of its own.</summary>
        static string Inspect(Object target)
        {
            if (target == null) return "";
            var w = EditorWindow.GetWindow<InspectorProbe>();
            var editor = Editor.CreateEditor(target);
            try
            {
                w.editor = editor;
                Paint(w);
                w.ms = 0;
                for (int i = 0; i < 20; i++) Paint(w);
                return F(w.ms / 20);
            }
            finally
            {
                w.editor = null;
                Object.DestroyImmediate(editor);
                w.Close();
            }
        }

        sealed class InspectorProbe : EditorWindow
        {
            public Editor editor;
            public double ms;

            void OnGUI()
            {
                if (editor == null) return;
                var sw = Stopwatch.StartNew();
                editor.OnInspectorGUI();
                ms += sw.Elapsed.TotalMilliseconds;
            }
        }
    }
}
