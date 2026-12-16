using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>How much of a building a camera needs, from near to far.</summary>
    internal enum Detail { Full, Exterior, Proxy, Distant }

    /// <summary>What a building's change of detail does. The only one so far changes nothing on screen (see <see cref="SimulatedDetail"/>).</summary>
    internal interface IDetailBackend
    {
        void Apply(Building building, Detail from, Detail to);
    }

    /// <summary>Draws nothing differently: only counts the changes, so the cost of deciding them can be measured on its own.</summary>
    internal sealed class SimulatedDetail : IDetailBackend
    {
        public int applied;
        public void Apply(Building building, Detail from, Detail to) => applied++;
    }

    /// <summary>What deciding and making the changes cost, since the last <see cref="DetailView.ResetStats"/>.</summary>
    internal struct DetailStats
    {
        public int evaluations, looked, transitions, maxPending;
        public double evaluateMs, maxEvaluateMs, applyMs, maxApplyMs;
        /// <summary>Each change's time (ms), for the percentiles.</summary>
        public List<float> applyTimes;
    }

    /// <summary>
    /// One camera's detail for each building it has seen: the level wanted from the distance (with a margin so a building
    /// at a limit does not flicker), the selected buildings always in full, and the changes made a few at a time, the most
    /// needed first, within a time budget a frame.
    /// </summary>
    internal sealed class DetailView
    {
        /// <summary>The distances (m) where Full gives way to Exterior, Exterior to Proxy, Proxy to Distant, for a house.</summary>
        public static readonly float[] Limits = { 40f, 120f, 300f };
        /// <summary>How far past a limit a building must go before it changes (0.15: 15 % further out, 15 % nearer in).</summary>
        public static float Margin = 0.15f;
        /// <summary>The camera moves this far (m) or turns this much (degrees) before the buildings are looked at again...</summary>
        public static float MoveStep = 2f, TurnStep = 3f;
        /// <summary>...and not more often than this (s) while it keeps moving.</summary>
        public static double LookEvery = 0.1;
        /// <summary>The size (bounds radius, m) the limits are for: a bigger building counts as nearer, a smaller one as further.</summary>
        const float HouseRadius = 8f;

        /// <summary>The level wanted at this distance, starting from the level a building has (the margin keeps it there near a limit).</summary>
        public static Detail Next(Detail current, float distance)
        {
            int c = (int)current;
            while (c < Limits.Length && distance > Limits[c] * (1f + Margin)) c++;
            while (c > 0 && distance < Limits[c - 1] * (1f - Margin)) c--;
            return (Detail)c;
        }

        /// <summary>
        /// How far a building is, as it looks: from the camera to the nearest point of its bounds, scaled by its size (a block
        /// twice a house's size counts as half as far). An orthographic camera shows everything at one scale: the distance a
        /// 60° perspective camera would need for that scale.
        /// </summary>
        public static float DistanceOf(Camera cam, Bounds b)
        {
            float d = cam.orthographic ? cam.orthographicSize / Mathf.Tan(30f * Mathf.Deg2Rad) : Mathf.Sqrt(b.SqrDistance(cam.transform.position));
            return d * HouseRadius / Mathf.Max(1f, b.extents.magnitude);
        }

        sealed class State
        {
            public Building building;
            public Detail current, wanted;
            public bool inView;
            public float distance;
            public int looked = -1;   // the last look that weighed it
            public int queuedAt = -1; // its list in the queue, -1 when not queued
        }

        // queued changes, one list a need (selected, coming nearer, coming into view, going further, out of view)
        const int Needs = 5;
        readonly Dictionary<Building, State> states = new Dictionary<Building, State>();
        readonly List<State> inView = new List<State>();
        readonly List<State>[] queue = new List<State>[Needs];
        readonly bool[] sorted = new bool[Needs];
        int pending, look;
        readonly IDetailBackend backend;
        Vector3 lookedFrom;
        Quaternion lookedAlong;
        (float fov, bool ortho, float size, float aspect) lens;
        double lookedAt = double.NegativeInfinity;
        bool dirty = true, owed;
        public DetailStats stats;

        public DetailView(IDetailBackend backend)
        {
            this.backend = backend;
            for (int i = 0; i < Needs; i++) queue[i] = new List<State>();
        }

        public int Pending => pending;

        public Detail LevelOf(Building b) => states.TryGetValue(b, out var s) ? s.current : Detail.Full;
        public Detail WantedOf(Building b) => states.TryGetValue(b, out var s) ? s.wanted : Detail.Full;

        public void ResetStats() => stats = default;

        /// <summary>Something that moves the answer changed (the selection, a building's bounds, the settings): look again.</summary>
        public void MarkDirty() => dirty = true;

        /// <summary>
        /// Whether to look again now (at <paramref name="time"/> seconds): something was marked, or the camera moved or
        /// turned a step since the last look (then at most every <see cref="LookEvery"/> s, and once more when it stops).
        /// </summary>
        public bool NeedsLook(Camera cam, double time)
        {
            var t = cam.transform;
            var nowLens = (cam.fieldOfView, cam.orthographic, cam.orthographicSize, cam.aspect);
            if (nowLens != lens || (t.position - lookedFrom).sqrMagnitude >= MoveStep * MoveStep || Quaternion.Angle(t.rotation, lookedAlong) >= TurnStep)
                owed = true;
            if (dirty) return true;
            return owed && time - lookedAt >= LookEvery;
        }

        /// <summary>
        /// The buildings the camera sees (from the index), those it saw before and the selected ones: each one's wanted level,
        /// and the changes still to make queued by need (selected, coming nearer, coming into view, going further, out of view).
        /// </summary>
        public void Evaluate(Camera cam, SpatialGrid<GameObject> index, ICollection<Building> selected, double time = 0)
        {
            var sw = Stopwatch.StartNew();
            dirty = owed = false;
            lookedAt = time;
            lookedFrom = cam.transform.position;
            lookedAlong = cam.transform.rotation;
            lens = (cam.fieldOfView, cam.orthographic, cam.orthographicSize, cam.aspect);
            look++;
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int looked = 0;

            void See(Building b, bool visible)
            {
                if (b == null) return;
                if (!states.TryGetValue(b, out var s)) states[b] = s = new State { building = b };
                if (s.looked == look) return;
                s.looked = look;
                bool wasInView = s.inView;
                s.inView = visible;
                looked++;
                s.distance = index.TryGetBounds(b.gameObject, out var bounds) ? DistanceOf(cam, bounds) : 0f;
                bool chosen = selected.Contains(b);
                s.wanted = chosen ? Detail.Full : Next(s.wanted, s.distance);
                Queue(s, s.wanted == s.current ? -1
                    : chosen ? 0
                    : !s.inView ? 4
                    : s.wanted < s.current ? 1
                    : !wasInView ? 2
                    : 3);
            }

            var before = inView.ToArray();
            inView.Clear();
            foreach (var root in index.QueryFrustum(planes))
            {
                var b = BuildingOf(root);
                if (b == null) continue;
                See(b, true);
                inView.Add(states[b]);
            }
            // those that went out of view, and the selected ones wherever they are
            foreach (var s in before) See(s.building, false);
            foreach (var b in selected) See(b, false);

            double ms = sw.Elapsed.TotalMilliseconds;
            stats.evaluations++;
            stats.looked += looked;
            stats.evaluateMs += ms;
            stats.maxEvaluateMs = System.Math.Max(stats.maxEvaluateMs, ms);
            stats.maxPending = System.Math.Max(stats.maxPending, pending);
        }

        // each root's building, looked up once (a root that is not a building is remembered as none)
        static readonly Dictionary<GameObject, Building> buildingOf = new Dictionary<GameObject, Building>();

        static Building BuildingOf(GameObject root)
        {
            if (root == null) return null;
            if (!buildingOf.TryGetValue(root, out var b) || (b == null && !ReferenceEquals(b, null)))
                buildingOf[root] = b = root.TryGetComponent(out Building found) ? found : null;
            return b;
        }

        internal static void ForgetBuildings() => buildingOf.Clear();

        void Queue(State s, int need)
        {
            if (s.queuedAt == need) return;
            if (s.queuedAt >= 0) { queue[s.queuedAt].Remove(s); pending--; }
            s.queuedAt = need;
            if (need < 0) return;
            queue[need].Add(s);
            sorted[need] = false;
            pending++;
        }

        static readonly System.Comparison<State> nearestFirst = (a, b) => a.distance.CompareTo(b.distance);

        /// <summary>
        /// Makes the queued changes, the most needed (then the nearest) first, until the budget is spent; at least one, so the
        /// queue always moves. One change that takes longer than the budget is not cut short: its time is in the stats.
        /// </summary>
        public void Process(double budgetMs)
        {
            if (pending == 0) return;
            var sw = Stopwatch.StartNew();
            int done = 0;
            for (int need = 0; need < Needs; need++)
            {
                var list = queue[need];
                if (list.Count == 0) continue;
                if (!sorted[need]) { list.Sort(nearestFirst); sorted[need] = true; }
                int taken = 0;
                while (taken < list.Count)
                {
                    if (done > 0 && sw.Elapsed.TotalMilliseconds >= budgetMs) break;
                    var s = list[taken++];
                    s.queuedAt = -1;
                    pending--;
                    if (s.building == null) { states.Remove(s.building); continue; }
                    var one = Stopwatch.StartNew();
                    backend.Apply(s.building, s.current, s.wanted);
                    s.current = s.wanted;
                    double ms = one.Elapsed.TotalMilliseconds;
                    done++;
                    stats.transitions++;
                    stats.applyMs += ms;
                    stats.maxApplyMs = System.Math.Max(stats.maxApplyMs, ms);
                    (stats.applyTimes ??= new List<float>()).Add((float)ms);
                }
                list.RemoveRange(0, taken);
                if (done > 0 && sw.Elapsed.TotalMilliseconds >= budgetMs) return;
            }
        }
    }

    /// <summary>
    /// Every Scene View's <see cref="DetailView"/>, kept up to date while the stress bench turns <see cref="On"/> (the levels
    /// are only counted: nothing on screen changes) or while Performance Mode is on (the insides of the buildings no view
    /// wants in full are left out of the Scene View, see <see cref="InsideVisibility"/>). Neither runs in play mode or while
    /// the GPU Resident Drawer is on: the Scene View draws everything quickly then, and a hidden object slows the drawer.
    /// </summary>
    [InitializeOnLoad]
    internal static class DetailSimulation
    {
        /// <summary>Not saved; turned on by the stress bench (levels counted only).</summary>
        internal static bool On;
        /// <summary>Time a frame for making changes (ms).</summary>
        internal static double BudgetMs = 2.0;

        enum Mode { Off, Simulated, Insides }

        static readonly Dictionary<SceneView, (DetailView view, int id)> views = new Dictionary<SceneView, (DetailView, int)>();
        static Mode running;
        static int nextId;

        static DetailSimulation()
        {
            EditorApplication.update += Tick;
            Selection.selectionChanged += AllDirty;
            BuilderSettings.Changed += AllDirty;
            EditorApplication.hierarchyChanged += DetailView.ForgetBuildings;
            EditorSceneManager.sceneOpened += (_, __) => Reset();
            EditorSceneManager.sceneClosing += (_, __) => Reset();
            PrefabStage.prefabStageOpened += _ => Reset();
            PrefabStage.prefabStageClosing += _ => Reset();
            // what is switched off here is not known after a domain reload, in play mode or after quitting: drawn again before
            AssemblyReloadEvents.beforeAssemblyReload += Reset;
            EditorApplication.quitting += Reset;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) Reset(); };
        }

        /// <summary>Everything drawn again; the mode starts again (and leaves out again) at the next editor update.</summary>
        internal static void Restart() => Reset();

        static void Reset()
        {
            views.Clear();
            running = Mode.Off;
            DetailView.ForgetBuildings();
            InsideVisibility.ShowAll();
        }

        internal static IEnumerable<DetailView> Views => views.Values.Select(v => v.view);

        /// <summary>Why Performance Mode is not leaving anything out now (null: it is, or it is off).</summary>
        internal static string PausedBecause =>
            !BuilderSettings.instance.performanceMode ? null
            : EditorApplication.isPlayingOrWillChangePlaymode ? "play mode"
            : RenderingInfo.ResidentDrawerOn ? "the GPU Resident Drawer is on"
            : !RenderingInfo.CanTellResidentDrawer ? "whether the GPU Resident Drawer is on cannot be told in this Unity"
            : StageUtility.GetCurrentStage() is PrefabStage ? "a prefab is open"
            : SceneVisibilityManager.instance.IsCurrentStageIsolated() ? "objects are isolated in the Scene View"
            : null;

        /// <summary>A building's bounds changed (it was rebuilt or moved).</summary>
        internal static void BoundsChanged()
        {
            if (running != Mode.Off) AllDirty();
        }

        static void AllDirty()
        {
            foreach (var v in views.Values) v.view.MarkDirty();
        }

        static readonly List<SceneView> gone = new List<SceneView>();
        static readonly HashSet<Building> selected = new HashSet<Building>();

        static Mode Wanted()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || RenderingInfo.ResidentDrawerOn) return Mode.Off;
            // nothing is switched off when the drawer cannot be told apart, in a prefab and while the user isolates
            if (BuilderSettings.instance.performanceMode && PausedBecause != null) return On ? Mode.Simulated : Mode.Off;
            if (BuilderSettings.instance.performanceMode) return Mode.Insides;
            return On ? Mode.Simulated : Mode.Off;
        }

        static void Tick()
        {
            var mode = Wanted();
            if (mode != running)
            {
                Reset();
                running = mode;
                if (running == Mode.Insides) InsideVisibility.Prepare(StageUtility.GetMainStageHandle().FindComponentsOfType<Building>());
            }
            if (running == Mode.Off) return;
            gone.Clear();
            foreach (var v in views.Keys) if (v == null) gone.Add(v);
            foreach (var v in gone)
            {
                InsideVisibility.ForgetView(views[v].id);
                views.Remove(v);
            }
            selected.Clear();
            foreach (var go in Selection.gameObjects)
            {
                var b = go.GetComponentInParent<Building>();
                if (b != null) selected.Add(b);
            }
            double time = EditorApplication.timeSinceStartup;
            foreach (SceneView sv in SceneView.sceneViews)
            {
                if (sv == null || sv.camera == null) continue;
                if (!views.TryGetValue(sv, out var v))
                {
                    int id = nextId++;
                    views[sv] = v = (new DetailView(running == Mode.Insides ? new InsideVisibility(id) : new SimulatedDetail()), id);
                }
                if (v.view.NeedsLook(sv.camera, time)) v.view.Evaluate(sv.camera, BuilderSystem.RootIndex, selected, time);
                v.view.Process(BudgetMs);
            }
        }
    }
}
