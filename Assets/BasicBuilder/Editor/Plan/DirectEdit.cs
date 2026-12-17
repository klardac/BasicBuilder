using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Editing a 3.0 building straight in the Scene view, with no selection first and no edit mode: press on a wall and drag
    /// it (its face moves the edge, near a corner moves the corner), press in an opening to slide it, on its sides, top or
    /// bottom to size it. 10 cm steps; Ctrl / Cmd: free. Esc, or the view losing focus, cancels. Double-click a wall to add a
    /// corner there, a corner to remove it. One Undo step per gesture, none for a click.
    /// </summary>
    [InitializeOnLoad]
    internal static class DirectEdit
    {
        const string Menu = "Tools/Basic Builder 3 Alpha/";
        static readonly int Hint = "BasicBuilder3.DirectEdit".GetHashCode();
        static readonly Color Accent = new Color(0.05f, 0.88f, 0.68f), Wrong = new Color(1f, 0.25f, 0.2f);

        static PlanDrag drag;
        static SceneView owner;
        static int control;
        static Vector2 pressed, lastMouse;
        static bool freeHeld;
        static BuildingData hover;
        static PlanTarget hovered;
        static string message;
        static readonly Vector3[] line = new Vector3[5];

        static DirectEdit()
        {
            SceneView.duringSceneGui += OnGUI;
            Undo.undoRedoPerformed += Cancel;
            AssemblyReloadEvents.beforeAssemblyReload += Cancel;
            EditorApplication.playModeStateChanged += _ => Cancel();
            EditorSceneManager.sceneSaving += (_, __) => Cancel();
            EditorApplication.update += CheckOwner;
        }

        [MenuItem(Menu + "Create sample house")]
        internal static BuildingData CreateSample()
        {
            var go = new GameObject("Basic Builder 3 • House");
            var view = SceneView.lastActiveSceneView;
            if (view != null) go.transform.position = view.pivot;
            StageUtility.PlaceGameObjectInCurrentStage(go);
            var d = go.AddComponent<BuildingData>();
            var p = d.Plan;
            var outer = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(-5, -3), new Vector2(5, -3), new Vector2(5, 3), new Vector2(-5, 3) }, true);
            var w = BuildingPlanOps.Wall(p, outer);
            BuildingPlanOps.AddOpening(p, outer, w.corners[0].edge, 2.5f, 1.2f, 1.4f, 0.9f);
            BuildingPlanOps.AddOpening(p, outer, w.corners[0].edge, 7.5f, 1.2f, 1.4f, 0.9f);
            BuildingPlanOps.AddOpening(p, outer, w.corners[1].edge, 3f, 0.9f, 2.1f, 0f, OpeningKind.Door);
            BuildingPlanOps.AddOpening(p, outer, w.corners[2].edge, 5f, 1.6f, 1.4f, 0.9f);
            var part = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(0.8f, -3), new Vector2(0.8f, 3) }, false, 0.12f);
            BuildingPlanOps.AddOpening(p, part, BuildingPlanOps.Wall(p, part).corners[0].edge, 3f, 0.9f, 2.1f, 0f, OpeningKind.Door);
            d.Changed();
            PlanMeshes.Build(d);
            Undo.RegisterCreatedObjectUndo(go, "Create Basic Builder 3 House");
            if (view != null)
            {
                view.LookAt(go.transform.position + Vector3.up, Quaternion.Euler(42, -28, 0), 9f, false, true);
                view.Repaint();
            }
            return d;
        }

        // ------------------------------------------------------------------ timings (opt-in, CPU only)

        const string TimingMenu = Menu + "Measure edit latency";

        internal static class Timing
        {
            public static bool recording;
            public static long pending;
            public static int dropped, gestures, firstPending;
            public static readonly List<double> pick = new List<double>(512), mesh = new List<double>(512), repaint = new List<double>(512),
                first = new List<double>(64), up = new List<double>(64), heap = new List<double>(512);
            public static double Ms(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
            public static string Report(List<double> v, string unit = "ms")
            {
                if (v.Count == 0) return "no samples";
                var s = new List<double>(v);
                s.Sort();
                return $"n={s.Count} median={s[(s.Count - 1) / 2]:F3} {unit} P95={s[Mathf.Clamp(Mathf.CeilToInt(s.Count * 0.95f) - 1, 0, s.Count - 1)]:F3} {unit} max={s[s.Count - 1]:F3} {unit}";
            }
        }

        [MenuItem(TimingMenu)]
        static void ToggleTiming()
        {
            Timing.recording = !Timing.recording;
            UnityEditor.Menu.SetChecked(TimingMenu, Timing.recording);
            if (Timing.recording)
            {
                foreach (var l in new[] { Timing.pick, Timing.mesh, Timing.repaint, Timing.first, Timing.up, Timing.heap }) l.Clear();
                Timing.pending = 0; Timing.gestures = 0; Timing.dropped = 0;
                Debug.Log("Basic Builder 3 | Edit the walls and openings. Choose Measure edit latency again for the results.");
            }
            else
            {
                if (Timing.pending != 0) { Timing.dropped++; Timing.pending = 0; }
                Debug.Log($"Basic Builder 3 | gestures={Timing.gestures}\n" +
                    $"press to part found (pick): {Timing.Report(Timing.pick)}\n" +
                    $"first move of a gesture to mesh shown: {Timing.Report(Timing.first)}\n" +
                    $"changed MouseDrag to mesh shown: {Timing.Report(Timing.mesh)}\n" +
                    $"oldest pending change to Scene GUI repaint: {Timing.Report(Timing.repaint)}\n" +
                    $"MouseUp (write, one Undo, share again): {Timing.Report(Timing.up)}\n" +
                    $"managed heap growth per changed MouseDrag (Mono used size; moves with a collection left out): {Timing.Report(Timing.heap, "B")}\n" +
                    $"unfinished repaint samples={Timing.dropped}. CPU only; no GPU or presentation time.");
            }
        }

        // ------------------------------------------------------------------ gesture life

        static void CheckOwner()
        {
            if (drag != null && (drag.data == null || !drag.data.isActiveAndEnabled || owner == null || EditorWindow.focusedWindow != owner)) Cancel();
        }

        static void End()
        {
            if (control != 0 && GUIUtility.hotControl == control) GUIUtility.hotControl = 0;
            if (Timing.pending != 0) { Timing.dropped++; Timing.pending = 0; }
            drag = null; owner = null; control = 0; hover = null; message = null;
            SceneView.RepaintAll();
        }

        static void Cancel()
        {
            if (drag == null) return;
            if (drag.data != null) drag.Cancel();
            End();
        }

        // the mouse's move from the press, along the gesture's axis (or in the floor plane for a corner), in the building's plan
        static Vector2 Want(Vector2 mouse)
        {
            var t = drag.data.transform;
            var m = t.worldToLocalMatrix;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            Vector3 o = m.MultiplyPoint3x4(ray.origin), d = m.MultiplyVector(ray.direction);
            Vector3 grab = drag.target.local;
            var k = drag.target.kind;
            bool vertical = k == DragKind.OpeningTop || k == DragKind.OpeningBottom;
            if (!vertical && Mathf.Abs(d.y) > d.magnitude * 0.06f)
            {
                var off = o + d * ((grab.y - o.y) / d.y) - grab; // in the floor plane through the point grabbed
                var flat = new Vector2(off.x, off.z);
                return k == DragKind.Corner ? flat : new Vector2(Vector2.Dot(flat, drag.axis), 0f);
            }
            var axisLocal = vertical ? Vector3.up : new Vector3(drag.axis.x, 0f, drag.axis.y);
            var axisWorld = t.TransformVector(axisLocal);
            float along = HandleUtility.CalcLineTranslation(pressed, mouse, t.TransformPoint(grab), axisWorld.normalized) / Mathf.Max(1e-5f, axisWorld.magnitude);
            return new Vector2(along, 0f);
        }

        static void Move(SceneView view, Vector2 mouse, bool free)
        {
            long stamp = Stopwatch.GetTimestamp();
            long h0 = Timing.recording ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() : 0;
            var want = (mouse - pressed).sqrMagnitude < 1f ? Vector2.zero : Want(mouse);
            if (!drag.Move(want, !free)) return;
            drag.Show();
            message = drag.misfits.Count > 0 ? "An opening does not fit: the wall stops here." : null;
            if (Timing.recording)
            {
                double ms = Timing.Ms(stamp);
                long grew = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - h0;
                if (grew >= 0) Timing.heap.Add(grew);
                if (Timing.firstPending != 0) { Timing.first.Add(ms); Timing.firstPending = 0; }
                else Timing.mesh.Add(ms);
                if (Timing.pending == 0) Timing.pending = stamp;
            }
            view.Repaint();
        }

        static void OnGUI(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || view.camera == null) return;
            var e = Event.current;
            int id = GUIUtility.GetControlID(Hint, FocusType.Passive);

            if (drag != null)
            {
                if (view != owner) return;
                if (drag.data == null || GUIUtility.hotControl != control || e.type == EventType.Ignore) { Cancel(); return; }
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Cancel(); e.Use(); return; }
                bool free = e.control || e.command;
                if ((e.type == EventType.KeyDown || e.type == EventType.KeyUp) && free != freeHeld)
                {
                    freeHeld = free; // snap off while Ctrl / Cmd is held, on again when it is let go
                    Move(view, lastMouse, free);
                }
                if (e.type == EventType.Repaint)
                {
                    if (Timing.pending != 0) { Timing.repaint.Add(Timing.Ms(Timing.pending)); Timing.pending = 0; }
                    Draw(drag.data, drag.preview, drag.target, drag.misfits);
                }
                if (e.type == EventType.MouseDrag && e.button == 0)
                {
                    freeHeld = free;
                    lastMouse = e.mousePosition;
                    Move(view, e.mousePosition, free);
                    e.Use();
                }
                else if (e.type == EventType.MouseUp && e.button == 0)
                {
                    long stamp = Stopwatch.GetTimestamp();
                    try { drag.Commit(); }
                    finally
                    {
                        if (Timing.recording) Timing.up.Add(Timing.Ms(stamp));
                        End();
                    }
                    e.Use();
                }
                return;
            }

            if (GUIUtility.hotControl != 0 || e.alt || Tools.current == Tool.View || Tools.current == Tool.Custom) return;
            if (e.type == EventType.Layout || e.type == EventType.MouseMove || e.type == EventType.MouseDown)
            {
                long stamp = Stopwatch.GetTimestamp();
                if (!PlanPicking.Pick(HandleUtility.GUIPointToWorldRay(e.mousePosition), view.camera, out hover, out hovered, out _)) hover = null;
                if (Timing.recording && e.type == EventType.MouseDown) Timing.pick.Add(Timing.Ms(stamp));
                if (e.type == EventType.Layout && hover != null) HandleUtility.AddDefaultControl(id);
                if (e.type == EventType.MouseMove) view.Repaint();
            }
            if (hover == null) return;
            if (e.type == EventType.Repaint && view == EditorWindow.mouseOverWindow) Draw(hover, hover.Plan, hovered, null);
            if (e.type != EventType.MouseDown || e.button != 0 || HandleUtility.nearestControl != id) return;
            // something else in front of the building gets the click
            var under = HandleUtility.PickGameObject(e.mousePosition, false);
            if (under != null && under != hover.gameObject) return;
            if (e.clickCount == 2)
            {
                if (hovered.kind == DragKind.Corner) RemoveCorner(hover, hovered);
                else if (hovered.kind == DragKind.Edge) InsertCorner(hover, hovered);
                e.Use();
                return;
            }
            if (Timing.recording) { Timing.gestures++; Timing.firstPending = 1; }
            pressed = lastMouse = e.mousePosition;
            freeHeld = e.control || e.command;
            drag = new PlanDrag(hover, hovered);
            owner = view;
            control = GUIUtility.hotControl = id;
            e.Use();
            view.Repaint();
        }

        // ------------------------------------------------------------------ corners

        /// <summary>A corner on the edge where it was hit (10 cm steps along it), as one Undo step.</summary>
        internal static bool InsertCorner(BuildingData d, PlanTarget t)
        {
            var w = d.Plan.walls[t.wall];
            Vector2 a = w.corners[t.edge].position;
            float at = PlanDrag.Snap(Vector2.Dot(new Vector2(t.local.x, t.local.z) - a, (w.corners[(t.edge + 1) % w.corners.Count].position - a).normalized));
            var wallId = w.id;
            var edge = w.corners[t.edge].edge;
            return Corner(d, "Add Corner", p => !BuildingPlanOps.InsertCorner(p, wallId, edge, at).IsNone, t.wall);
        }

        /// <summary>Removes a corner as one Undo step, unless an opening would no longer fit.</summary>
        internal static bool RemoveCorner(BuildingData d, PlanTarget t)
        {
            var w = d.Plan.walls[t.wall];
            var wallId = w.id;
            var corner = w.corners[t.corner].id;
            return Corner(d, "Remove Corner", p => BuildingPlanOps.RemoveCorner(p, wallId, corner), t.wall);
        }

        static bool Corner(BuildingData d, string label, System.Func<BuildingPlan, bool> change, int wall)
        {
            Undo.IncrementCurrentGroup();
            bool ok = PlanEdits.Edit(d, label, p => change(p) && BuildingPlanOps.Fits(p, wall, PlanPicking.WallHeight(p, p.walls[wall])));
            Undo.IncrementCurrentGroup();
            if (!ok) Debug.LogWarning($"{d.name}: {label.ToLowerInvariant()} refused: an opening would no longer fit on its wall.", d);
            PlanMeshes.Build(d);
            return ok;
        }

        // ------------------------------------------------------------------ drawing

        static void Draw(BuildingData d, BuildingPlan p, PlanTarget t, List<int> misfits)
        {
            if (t.wall < 0 || t.wall >= p.walls.Count) return;
            var w = p.walls[t.wall];
            float bottom = PlanPicking.WallBottom(p, w), top = bottom + PlanPicking.WallHeight(p, w) + 0.015f;
            int n = w.corners.Count;
            using (new Handles.DrawingScope(Accent, d.transform.localToWorldMatrix))
            {
                switch (t.kind)
                {
                    case DragKind.Edge:
                        if (t.edge >= 0) Segment(w.corners[t.edge].position, w.corners[(t.edge + 1) % n].position, bottom, top);
                        break;
                    case DragKind.Corner:
                        var c = w.corners[t.corner].position;
                        Handles.DrawWireDisc(new Vector3(c.x, top, c.y), Vector3.up, Mathf.Max(0.15f, w.thickness));
                        Handles.DrawAAPolyLine(4f, new Vector3(c.x, bottom, c.y), new Vector3(c.x, top, c.y));
                        break;
                    default:
                        if (t.opening >= 0 && t.opening < p.openings.Count) Opening(p, w, p.openings[t.opening], bottom);
                        break;
                }
                if (misfits != null && misfits.Count > 0)
                {
                    Handles.color = Wrong;
                    foreach (int q in misfits) if (q < p.openings.Count) Opening(p, w, p.openings[q], bottom);
                }
                if (message != null) Handles.Label(new Vector3(t.local.x, top + 0.3f, t.local.z), message, EditorStyles.whiteBoldLabel);
            }
        }

        static void Segment(Vector2 a, Vector2 b, float bottom, float top)
        {
            line[0] = line[4] = new Vector3(a.x, bottom, a.y);
            line[1] = new Vector3(b.x, bottom, b.y);
            line[2] = new Vector3(b.x, top, b.y);
            line[3] = new Vector3(a.x, top, a.y);
            Handles.DrawAAPolyLine(4f, line);
        }

        static void Opening(BuildingPlan p, PlanWall w, PlanOpening o, float bottom)
        {
            int e = BuildingPlanOps.EdgeStart(w, o.edge);
            if (e < 0) return;
            Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position, u = (b - a).normalized;
            Vector2 s0 = a + u * (o.along - o.width * 0.5f), s1 = a + u * (o.along + o.width * 0.5f);
            float v0 = bottom + (o.kind == OpeningKind.Door ? 0f : o.bottom);
            Segment(s0, s1, v0, v0 + o.height);
        }
    }
}
