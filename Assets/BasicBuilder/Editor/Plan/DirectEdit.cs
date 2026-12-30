using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Editing a 3.0 building straight in the Scene view, with no selection first and no edit mode: press on a wall and drag
    /// it (its face moves the edge, near a corner moves the corner), press in an opening (its hole too) to slide it, on its
    /// sides, top or bottom to size it. 10 cm steps; Ctrl / Cmd: free. Esc, or the view losing focus, cancels. One Undo step
    /// per gesture, none for a click. A click selects the part (Basic Builder's own selection, not Unity's, and not in the Undo
    /// history); a click on nothing or Esc clears it. Double-click a wall to add a corner there; Delete on a selected corner,
    /// or right-click, removes it. Floors: an independent floor's edges and corners drag like a wall's, a hole drags as a
    /// whole; a floor that follows a wall moves with that wall. Right-click: add a floor under a closed wall, add or remove a
    /// hole, unlink a floor, delete a wall (asking first when a floor follows it).
    /// </summary>
    [InitializeOnLoad]
    internal static class DirectEdit
    {
        internal const string Menu = "Tools/Basic Builder 3 Alpha/";
        static readonly int Hint = "BasicBuilder3.DirectEdit".GetHashCode();
        internal static readonly Color Accent = new Color(0.15f, 0.85f, 0.92f), Soft = new Color(0.15f, 0.85f, 0.92f, 0.3f), Wrong = new Color(1f, 0.25f, 0.2f);

        static PlanDrag drag;
        static SceneView owner;
        static int control;
        static Vector2 pressed, lastMouse;
        static bool freeHeld;
        static BuildingData hover;
        static PlanTarget hovered;
        static bool hoverNear; // found by a ray a few points off the mouse
        static BuildingData selected; // Basic Builder's own part selection
        static PartId selectedPart;

        /// <summary>The part selection changed (selected, cleared or another part).</summary>
        internal static event System.Action SelectionChanged;

        /// <summary>The selected part's building and id; false when nothing is selected or the part is gone.</summary>
        internal static bool SelectedPart(out BuildingData d, out PartId id)
        {
            d = selected;
            id = selectedPart;
            return d != null && !id.IsNone && d.TryFind(id, out _);
        }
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
            Selection.selectionChanged += UnitySelectionChanged;
        }

        [MenuItem(Menu + "Create sample house")]
        /// <summary>
        /// The A3.1 check scene: the sample house with its floor split into its two rooms' floors (the hole in the east one) and
        /// a gable roof on its outer wall, all linked; beside it a hip roof of its own, with no walls, to edit directly.
        /// </summary>
        [MenuItem(Menu + "Create roofed sample")]
        internal static BuildingData CreateRoofedSample()
        {
            int group = Undo.GetCurrentGroup();
            var d = CreateSample();
            PlanEdits.Edit(d, "Roofed sample", p =>
            {
                var hole = p.floors[0].holes[0].corners.ConvertAll(c => c.position);
                p.floors.Clear();
                foreach (var r in p.rooms) if (BuildingPlanOps.AddFloorIn(p, r.id).IsNone) return false;
                if (BuildingPlanOps.AddHole(p, p.floors[1].id, hole).IsNone) return false;
                return !BuildingPlanOps.AddRoofOn(p, p.walls[0].id, RoofType.Gable).IsNone;
            });
            PlanMeshes.Build(d);
            var go = new GameObject("Basic Builder 3 • Own roof");
            go.transform.position = d.transform.position + new Vector3(0f, 0f, 10f);
            StageUtility.PlaceGameObjectInCurrentStage(go);
            var own = go.AddComponent<BuildingData>();
            BuildingPlanOps.AddRoof(own.Plan, own.Plan.levels[0].id, new[] { new Vector2(-3, -2), new Vector2(3, -2), new Vector2(3, 2), new Vector2(-3, 2) }, RoofType.Hip);
            own.Changed();
            PlanMeshes.Build(own);
            Undo.RegisterCreatedObjectUndo(go, "Create Basic Builder 3 Own Roof");
            // one undo step removes the whole sample; the user's earlier undo history stays
            Undo.CollapseUndoOperations(group);
            Undo.SetCurrentGroupName("Create Basic Builder 3 Roofed Sample");
            return d;
        }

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
            // two rooms sharing the partition, one on each side of it
            var ow = BuildingPlanOps.Wall(p, outer);
            var pe = BuildingPlanOps.Wall(p, part).corners[0].edge;
            RoomSide O(int e) => new RoomSide { wall = outer, edge = ow.corners[e].edge, left = true };
            BuildingPlanOps.AddRoom(p, p.levels[0].id, new[] { O(0), new RoomSide { wall = part, edge = pe, left = true }, O(2), O(3) }, "West room");
            BuildingPlanOps.AddRoom(p, p.levels[0].id, new[] { O(0), O(1), O(2), new RoomSide { wall = part, edge = pe, left = false } }, "East room");
            var floor = BuildingPlanOps.AddFloorUnder(p, outer);
            BuildingPlanOps.AddHole(p, floor, new[] { new Vector2(2.4f, 0.4f), new Vector2(3.6f, 0.4f), new Vector2(3.6f, 2.4f), new Vector2(2.4f, 2.4f) });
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

        // ------------------------------------------------------------------ press log (opt-in): why each press was taken or not

        const string LogMenu = Menu + "Log presses";
        static bool logging;
        static readonly Dictionary<string, int> outcomes = new Dictionary<string, int>();

        [MenuItem(LogMenu)]
        static void ToggleLog()
        {
            logging = !logging;
            UnityEditor.Menu.SetChecked(LogMenu, logging);
            if (logging) { outcomes.Clear(); return; }
            var sb = new System.Text.StringBuilder("Basic Builder 3 | presses by outcome");
            foreach (var kv in outcomes) sb.Append('\n').Append(kv.Value).Append("  ").Append(kv.Key);
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", sb);
        }

        static void Note(string outcome, Vector2 mouse, string detail = null)
        {
            if (!logging) return;
            outcomes.TryGetValue(outcome, out int n);
            outcomes[outcome] = n + 1;
            string part = hover == null ? "nothing" : $"{hover.name} {hovered.kind} wall={hovered.wall} edge={hovered.edge} corner={hovered.corner} opening={hovered.opening}{(hovered.hole ? " hole" : "")}{(hoverNear ? " near" : "")}";
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "Basic Builder 3 press | {0} | mouse {1} | {2}{3}", outcome, mouse, part, detail == null ? "" : " | " + detail);
        }

        // ------------------------------------------------------------------ part selection (Basic Builder's own, no Undo)

        static GameObject adopted; // the building Unity's selection was moved to when one of its parts was picked

        // A new Unity selection ends the part selection (a Delete meant for Unity's selection never removes a corner), except
        // the one made by picking a part: its building alone.
        static void UnitySelectionChanged()
        {
            if (selected != null && adopted == selected.gameObject && Selection.objects.Length == 1 && Selection.activeGameObject == adopted) return;
            adopted = null;
            ClearSelection();
        }

        // Picking a part while Unity has something else selected (a 2.x wall, another building) moves Unity's selection to the
        // part's building, so Unity's Inspector, the Basic Builder Inspector and the toolbar show the same thing. With nothing
        // selected in Unity, its selection is left alone.
        static void Adopt(BuildingData d)
        {
            var objects = Selection.objects;
            if (objects.Length == 0 || (objects.Length == 1 && Selection.activeGameObject == d.gameObject)) return;
            adopted = d.gameObject;
            Selection.activeGameObject = d.gameObject;
        }

        /// <summary>Selects the part of <paramref name="t"/>: its wall face (edge), corner or opening.</summary>
        internal static void Select(BuildingData d, PlanTarget t)
        {
            var p = d.Plan;
            PartId id;
            if (t.kind == DragKind.Part)
            {
                id = t.part;
                // M7.2: a copy selects its array (the copy shown in its inspector)
                if (PlanArrays.CopyOf(d, id, out var copy)) { PlanArrays.Picked = id; id = copy.array; }
            }
            else if (t.IsRoof)
            {
                if (t.roof < 0 || t.roof >= p.roofs.Count) return;
                var r = p.roofs[t.roof];
                id = t.kind switch
                {
                    DragKind.RoofCorner => r.corners[t.corner].id,
                    DragKind.RoofEdge => r.corners[t.edge].edge,
                    _ => r.id,
                };
            }
            else if (t.IsFloor)
            {
                if (t.floor < 0 || t.floor >= p.floors.Count) return;
                var f = p.floors[t.floor];
                id = t.kind switch
                {
                    DragKind.FloorCorner => f.corners[t.corner].id,
                    DragKind.FloorEdge => f.corners[t.edge].edge,
                    DragKind.Hole or DragKind.HoleEdge => f.holes[t.floorHole].id,
                    _ => f.id,
                };
            }
            else
            {
                if (t.wall < 0 || t.wall >= p.walls.Count) return;
                var w = p.walls[t.wall];
                id = t.kind == DragKind.Corner ? w.corners[t.corner].id : t.kind == DragKind.Edge ? w.corners[t.edge].edge : p.openings[t.opening].id;
            }
            if (selected == d && selectedPart == id) return;
            selected = d;
            selectedPart = id;
            Adopt(d);
            SceneView.RepaintAll();
            SelectionChanged?.Invoke();
        }

        /// <summary>Turns an opening to face the wall's other side (its trim, sill and model go with it). One Undo step.</summary>
        internal static bool FlipOpening(BuildingData d, PartId id)
        {
            bool ok = PlanEdits.Edit(d, "Flip Opening", q =>
            {
                int i = q.openings.FindIndex(o => o.id == id);
                if (i < 0) return false;
                var o = q.openings[i]; o.faceBack = !o.faceBack; q.openings[i] = o;
                return true;
            });
            if (ok) PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>
        /// A copy of an opening beside it on the same side of the wall (after it, else before it), selected. One Undo step.
        /// Null when made, else why not.
        /// </summary>
        internal static string DuplicateOpening(BuildingData d, PartId id)
        {
            var p = d.Plan;
            int i = p.openings.FindIndex(o => o.id == id);
            if (i < 0) return "That opening is gone.";
            var copy = p.openings[i];
            copy.id = PartId.New();
            float step = copy.width + 0.3f, from = copy.along;
            string why = null;
            foreach (float along in new[] { from + step, from - step })
            {
                copy.along = along;
                why = PlanOpeningRules.Clash(p, copy);
                if (why == null) break;
            }
            if (why != null) return "No room for a copy beside it: " + why;
            if (!PlanEdits.Edit(d, "Duplicate Opening", q => { q.openings.Add(copy); return true; })) return "That would break the building's plan.";
            PlanMeshes.Build(d);
            SelectId(d, copy.id);
            return null;
        }

        /// <summary>Selects a part by its id (a wall, room, level... any part of the plan), no Undo step.</summary>
        internal static void SelectId(BuildingData d, PartId id)
        {
            if (d == null || !d.TryFind(id, out _)) { ClearSelection(); return; }
            if (selected == d && selectedPart == id) return;
            selected = d;
            selectedPart = id;
            Adopt(d);
            SceneView.RepaintAll();
            SelectionChanged?.Invoke();
        }

        /// <summary>
        /// Deletes the selected part if it can be: a corner, an opening, a floor hole, a floor, a roof, a roof part, stairs, a
        /// railing, a room, or a wall nothing depends on (a wall with floors, roofs or rooms on it asks in its own menu). One
        /// Undo step. Null when deleted, else why not.
        /// </summary>
        internal static string DeleteSelected()
        {
            if (!SelectedPart(out var d, out var id) || !d.TryFind(id, out var part)) return "Nothing is selected.";
            if (part.kind == PartKind.Corner) return DeleteSelectedCorner() ? null : "This corner cannot be removed (a wall keeps at least two).";
            // M9.7d: a room with furniture: keep the furniture (out of any room) or delete it with the room
            bool keepFurniture = true;
            if (part.kind == PartKind.Room && d.Plan.furniture != null && d.Plan.furniture.Exists(f => f.room == id))
            {
                int choice = EditorUtility.DisplayDialogComplex("Delete Room", "This room has furniture. Keep it (in no room) or delete it with the room?", "Keep Furniture", "Cancel", "Delete Furniture");
                if (choice == 1) return "Cancelled.";
                keepFurniture = choice == 0;
            }
            System.Func<BuildingPlan, bool> remove = part.kind switch
            {
                PartKind.Furniture => p => BuildingPlanOps.RemoveFurniture(p, id),
                PartKind.Opening => p => BuildingPlanOps.RemoveOpening(p, id),
                PartKind.Hole => p => BuildingPlanOps.RemoveHole(p, id),
                PartKind.Floor => p => BuildingPlanOps.RemoveFloor(p, id),
                PartKind.Roof => p => BuildingPlanOps.RemoveRoof(p, id),
                PartKind.RoofPart => p => BuildingPlanOps.RemoveRoofPart(p, id),
                PartKind.Moulding => p => BuildingPlanOps.RemoveMoulding(p, id),
                PartKind.Rug => p => BuildingPlanOps.RemoveRug(p, id),
                PartKind.Stairs => p => BuildingPlanOps.RemoveStairs(p, id),
                PartKind.Railing => p => BuildingPlanOps.RemoveRailing(p, id),
                PartKind.Column => p => BuildingPlanOps.RemoveColumn(p, id),
                PartKind.Array => p => BuildingPlanOps.RemoveArray(p, id),
                PartKind.Cutter => p => BuildingPlanOps.RemoveCutter(p, id),
                PartKind.Room => p =>
                {
                    // its floor and roof go with it, as in 2.x; its walls stay (another room may use them)
                    var followers = new List<PartId>();
                    BuildingPlanOps.Followers(p, id, followers);
                    foreach (var f in followers) { BuildingPlanOps.RemoveFloor(p, f); BuildingPlanOps.RemoveRoof(p, f); }
                    return BuildingPlanOps.RemoveRoom(p, id, keepFurniture);
                },
                _ => null,
            };
            if (part.kind == PartKind.Wall || part.kind == PartKind.Edge)
            {
                var wall = d.Plan.walls[part.kind == PartKind.Wall ? part.index : part.wall].id;
                if (Linked(d.Plan, wall, null, null) > 0) return "Floors, roofs or rooms depend on this wall: delete it from its menu (right-click), which unlinks them.";
                if (!DeleteWall(d, wall, false)) return "This wall cannot be deleted.";
                ClearSelection();
                return null;
            }
            if (remove == null) return "This part cannot be deleted.";
            bool ok = PlanEdits.Edit(d, "Delete " + ObjectNames.NicifyVariableName(part.kind.ToString()), remove);
            PlanMeshes.Build(d);
            if (!ok) return "This part cannot be deleted.";
            ClearSelection();
            return null;
        }

        internal static void ClearSelection()
        {
            if (selected == null && selectedPart.IsNone) return;
            selected = null;
            selectedPart = PartId.None;
            SceneView.RepaintAll();
            SelectionChanged?.Invoke();
        }

        /// <summary>The selected part where it is in its plan now; false when nothing is selected or it is gone.</summary>
        internal static bool Selected(out BuildingData d, out PlanTarget t)
        {
            d = selected;
            t = new PlanTarget { edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1 };
            if (d == null || !d.Usable || !d.TryFind(selectedPart, out var part)) return false;
            t.wall = part.wall;
            switch (part.kind)
            {
                case PartKind.Roof: t.kind = DragKind.Roof; t.wall = -1; t.roof = part.index; return true;
                case PartKind.RoofPart: t.kind = DragKind.Part; t.part = selectedPart; t.wall = -1; t.roof = part.wall; return true;
                case PartKind.Stairs:
                case PartKind.Column:
                case PartKind.Furniture:
                case PartKind.Moulding:
                case PartKind.Rug:
                case PartKind.Railing: t.kind = DragKind.Part; t.part = selectedPart; t.wall = -1; return true;
                case PartKind.RoofCorner: t.kind = DragKind.RoofCorner; t.wall = -1; t.roof = part.wall; t.corner = part.index; return true;
                case PartKind.RoofEdge: t.kind = DragKind.RoofEdge; t.wall = -1; t.roof = part.wall; t.edge = part.index; return true;
                case PartKind.Floor: t.kind = DragKind.Floor; t.wall = -1; t.floor = part.index; return true;
                case PartKind.FloorCorner: t.kind = DragKind.FloorCorner; t.wall = -1; t.floor = part.wall; t.corner = part.index; return true;
                case PartKind.FloorEdge: t.kind = DragKind.FloorEdge; t.wall = -1; t.floor = part.wall; t.edge = part.index; return true;
                case PartKind.Hole: t.kind = DragKind.Hole; t.wall = -1; t.floor = part.wall; t.floorHole = part.index; return true;
                case PartKind.Corner: t.kind = DragKind.Corner; t.corner = part.index; return true;
                case PartKind.Edge: t.kind = DragKind.Edge; t.edge = part.index; return true;
                case PartKind.Opening:
                    var o = d.Plan.openings[part.index];
                    if (!d.TryFind(o.wall, out var wp)) return false;
                    t.kind = DragKind.Opening; t.opening = part.index; t.wall = wp.index;
                    t.edge = BuildingPlanOps.EdgeStart(d.Plan.walls[wp.index], o.edge);
                    return true;
            }
            return false;
        }

        static bool CornerSelected => Selected(out _, out var t) && t.kind == DragKind.Corner;

        /// <summary>Removes the selected corner as one Undo step; false when no corner is selected or an opening would not fit.</summary>
        internal static bool DeleteSelectedCorner()
        {
            if (!Selected(out var d, out var t) || t.kind != DragKind.Corner) return false;
            bool ok = RemoveCorner(d, t);
            if (ok) ClearSelection();
            return ok;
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
                return PlanDrag.Planar(k) ? flat : new Vector2(Vector2.Dot(flat, drag.axis), 0f);
            }
            var axisLocal = vertical ? Vector3.up : new Vector3(drag.axis.x, 0f, drag.axis.y);
            var axisWorld = t.TransformVector(axisLocal);
            float along = HandleUtility.CalcLineTranslation(pressed, mouse, t.TransformPoint(grab), axisWorld.normalized) / Mathf.Max(1e-5f, axisWorld.magnitude);
            return new Vector2(along, 0f);
        }

        // why the drag stopped short of the mouse, for the label beside it; null while it follows the mouse
        static string StopMessage(PlanDrag d)
        {
            if (d.misfits.Count > 0) return "An opening does not fit: the wall stops here.";
            if (!d.Stopped) return null;
            return d.target.kind switch
            {
                DragKind.RoofEdge or DragKind.RoofCorner => "The roof needs square corners for its slopes: it stops here.",
                DragKind.HoleEdge => $"A hole is at least {PlanDrag.MinHole:0.0} m across: it stops here.",
                DragKind.Hole => "The hole stays inside its floor: it stops here.",
                _ => "A floor or roof that follows this wall would no longer fit: it stops here.",
            };
        }

        static void Move(SceneView view, Vector2 mouse, bool free)
        {
            long stamp = Stopwatch.GetTimestamp();
            long h0 = Timing.recording ? UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() : 0;
            var want = (mouse - pressed).sqrMagnitude < 1f ? Vector2.zero : Want(mouse);
            bool moved = drag.Move(want, !free);
            var said = message;
            message = StopMessage(drag);
            if (!moved) { if (said != message) SceneView.RepaintAll(); return; }
            drag.Show();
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

        // M9.9: a selected piece of furniture turns freely with a ring round it (15° steps with Ctrl), drawn turned while the ring
        // is dragged, one Undo step when it is let go
        static bool turning;
        /// <summary>M10.2: a part dragged or a piece of furniture turned now (the context toolbar hides).</summary>
        internal static bool Busy => drag != null || turning;
        static float turnBy;
        static BuildingData turnData;
        static PartId turnPart;

        static bool FurnitureTurn(SceneView view)
        {
            if (turning && GUIUtility.hotControl == 0)
            {
                turning = false;
                PlanFurnitureDraw.Dragging.Remove((turnData, turnPart));
                float by = turnBy;
                var td = turnData;
                var tp = turnPart;
                if (td != null && Mathf.Abs(by) > 1e-3f)
                    PlanEdits.Edit(td, "Turn Furniture", q => { var f = BuildingPlanOps.Furniture(q, tp); if (f == null) return false; f.rotation = Mathf.Repeat(f.rotation + by + 180f, 360f) - 180f; return true; });
            }
            if (!SelectedPart(out var d, out var pid) || d == null || !d.Usable || !(BuildingPlanOps.Furniture(d.Plan, pid) is PlanFurniture fu)) return false;
            var p = d.Plan;
            BuildingPlanOps.FurniturePlace(p, fu, out _, out float yaw);
            var pose = PlanFurnitureDraw.Pose(p, fu);
            Vector3 at = d.transform.TransformPoint(pose.GetColumn(3));
            float size = (fu.source == FurnitureSource.Generated && fu.model != null ? Mathf.Max(fu.model.size.x, fu.model.size.z) * 0.5f : 0.4f) + 0.2f;
            float now = yaw + (turning ? turnBy : 0f);
            var start = d.transform.rotation * Quaternion.Euler(0f, now, 0f);
            using (new Handles.DrawingScope(Accent))
            {
                EditorGUI.BeginChangeCheck();
                var q = Handles.Disc(start, at + d.transform.up * 0.02f, d.transform.up, size, false, 15f);
                if (EditorGUI.EndChangeCheck())
                {
                    if (!turning) { turning = true; turnData = d; turnPart = pid; turnBy = 0f; }
                    turnBy += Mathf.DeltaAngle(now, (Quaternion.Inverse(d.transform.rotation) * q).eulerAngles.y);
                    PlanFurnitureDraw.Dragging[(d, pid)] = pose * Matrix4x4.Rotate(Quaternion.Euler(0f, turnBy, 0f));
                    view.Repaint();
                }
            }
            return turning;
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
                bool free = BasicBuilderWindow.Free(e); // M10.1: Snap off in the window's bottom bar
                if ((e.type == EventType.KeyDown || e.type == EventType.KeyUp) && free != freeHeld)
                {
                    freeHeld = free; // snap off while Ctrl / Cmd is held, on again when it is let go
                    Move(view, lastMouse, free);
                }
                if (e.type == EventType.Repaint)
                {
                    if (Timing.pending != 0) { Timing.repaint.Add(Timing.Ms(Timing.pending)); Timing.pending = 0; }
                    Draw(drag.data, drag.preview, drag.target, drag.misfits, Accent);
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
                    var d = drag.data;
                    var t = drag.target;
                    try { drag.Commit(); }
                    finally
                    {
                        if (Timing.recording) Timing.up.Add(Timing.Ms(stamp));
                        End();
                    }
                    if (d != null && d.Usable) Select(d, t); // a click selects; a drag leaves what it moved selected
                    e.Use();
                }
                return;
            }

            if (FurnitureCatalog.Placing.HasValue) return; // M10.5b: a model waiting for a click on a floor
            if (FurnitureTurn(view)) return; // M9.9
            if ((ContextToolbar.Over(view, e.mousePosition) || DimensionLabels.Over(view, e.mousePosition)) && e.type != EventType.Repaint) return; // M10.2/M10.3: the toolbar's and the size labels', not a pick
            bool down = e.type == EventType.MouseDown && e.button == 0;
            if (GUIUtility.hotControl != 0 || e.alt || Tools.current == Tool.View || Tools.current == Tool.Custom)
            {
                if (down && logging)
                    Note(GUIUtility.hotControl != 0 ? "refused: another control has the mouse" : e.alt ? "refused: Alt (camera)"
                        : Tools.current == Tool.View ? "refused: View tool" : "refused: a custom tool is active", e.mousePosition);
                return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && selected != null) { ClearSelection(); e.Use(); return; }
            // Delete in the Scene view with a part selected deletes the part (not the building's GameObject); text fields and
            // other windows keep their Delete
            if ((e.type == EventType.ValidateCommand || e.type == EventType.ExecuteCommand)
                && (e.commandName == "Delete" || e.commandName == "SoftDelete") && SelectedPart(out _, out _) && EditorWindow.focusedWindow == view)
            {
                if (e.type == EventType.ExecuteCommand && DeleteSelected() is string why) view.ShowNotification(new GUIContent(why), 2.5);
                e.Use();
                return;
            }
            if (e.type == EventType.Layout || e.type == EventType.MouseMove || e.type == EventType.MouseDown || e.type == EventType.ContextClick)
            {
                long stamp = Stopwatch.GetTimestamp();
                if (!PickNear(view, e.mousePosition)) hover = null;
                if (Timing.recording && down) Timing.pick.Add(Timing.Ms(stamp));
                if (e.type == EventType.Layout && hover != null) HandleUtility.AddDefaultControl(id);
                if (e.type == EventType.MouseMove) view.Repaint();
            }
            if (e.type == EventType.Repaint)
            {
                if (Selected(out var sd, out var st)) Draw(sd, sd.Plan, st, null, Accent);
                if (hover != null && view == EditorWindow.mouseOverWindow) Draw(hover, hover.Plan, hovered, null, Soft);
            }
            if (hover == null)
            {
                if (down) { Note("no building under the mouse", e.mousePosition); ClearSelection(); }
                return;
            }
            bool context = e.type == EventType.ContextClick;
            if (!down && !context) return;
            if (down && HandleUtility.nearestControl != id)
            {
                Note("refused: another control is nearest", e.mousePosition, $"nearest={HandleUtility.nearestControl} ours={id}");
                return;
            }
            // something in front of the building, or seen through the opening's hole, or at the pixel of a near miss, gets the click
            var under = HandleUtility.PickGameObject(e.mousePosition, false);
            if (under != null && under != hover.gameObject)
            {
                if (down)
                {
                    Note(hovered.hole ? "passed: an object seen through the opening" : hoverNear ? "passed: near miss, another object at the pixel" : "passed: an object in front",
                        e.mousePosition, under.name);
                    ClearSelection();
                }
                return;
            }
            if (context)
            {
                var d = hover;
                var t = hovered;
                var p = d.Plan;
                var menu = new GenericMenu();
                if (t.kind == DragKind.Part)
                {
                    var pid = t.part;
                    // M7.6b: an array's copy is no part of the plan: it is made unique, removed, or its array deleted
                    bool copy = PlanArrays.CopyOf(d, pid, out var copyOf);
                    if (copy)
                    {
                        menu.AddItem(new GUIContent("Select Source"), false, () => SelectId(d, copyOf.source)); // M9.9
                        menu.AddItem(new GUIContent("Make Unique"), false, () => { if (PlanArrays.MakeUnique(d, pid)) ClearSelection(); });
                        menu.AddItem(new GUIContent("Remove Copy"), false, () => { if (PlanArrays.Remove(d, pid)) ClearSelection(); });
                        menu.AddItem(new GUIContent("Delete Array"), false, () => { if (RemovePart(d, copyOf.array)) ClearSelection(); });
                    }
                    if (BuildingPlanOps.Furniture(p, pid) != null) // M9.7
                    {
                        foreach (var (name, by) in new[] { ("Turn Left", -90f), ("Turn Right", 90f) })
                            menu.AddItem(new GUIContent(name), false, () => PlanEdits.Edit(d, name, q => { var f = BuildingPlanOps.Furniture(q, pid); if (f == null) return false; f.rotation = Mathf.Repeat(f.rotation + by + 180f, 360f) - 180f; return true; }));
                        // M9.8
                        menu.AddItem(new GUIContent("Duplicate"), false, () => PlanFurnitureRules.Duplicate(d, pid));
                        menu.AddItem(new GUIContent("Mirror/Mirror Copy"), false, () => PlanFurnitureRules.Duplicate(d, pid, mirrored: true));
                        menu.AddItem(new GUIContent("Mirror/Mirror In Place"), false, () => PlanFurnitureRules.MirrorInPlace(d, pid));
                        foreach (var (name, type) in new[] { ("Linear", ArrayType.Linear), ("Grid", ArrayType.Grid), ("Mirror", ArrayType.Mirror), ("Path", ArrayType.Path) })
                            menu.AddItem(new GUIContent("Make Array/" + name), false, () => { var a = PlanInspector.MakeArray(d, pid, type); if (!a.IsNone) SelectId(d, a); });
                    }
                    if (BuildingPlanOps.Stairs(p, pid) != null)
                    {
                        foreach (var (name, by) in new[] { ("Turn Left", -90f), ("Turn Right", 90f) })
                            menu.AddItem(new GUIContent(name), false, () => { PlanEdits.Edit(d, name, q => { var st = BuildingPlanOps.Stairs(q, pid); if (st == null) return false; st.rotation = Mathf.Repeat(st.rotation + by + 180f, 360f) - 180f; return true; }); PlanMeshes.Build(d); });
                    }
                    if (BuildingPlanOps.Stairs(p, pid) != null)
                        foreach (var (name, sides) in new[] { ("Railing Left", new[] { RailingSide.Left }), ("Railing Right", new[] { RailingSide.Right }), ("Railing Both", new[] { RailingSide.Left, RailingSide.Right }) })
                            menu.AddItem(new GUIContent(name), false, () => StairsRailings(d, pid, sides));
                    if (p.railings.Find(r => r.id == pid) is PlanRailing rl && !rl.stairs.IsNone) menu.AddItem(new GUIContent("Detach from Stairs"), false, () => { if (DetachRailing(d, pid) is string why) BuilderToolRouter.Refuse(why); });
                    if (!copy && (BuildingPlanOps.Stairs(p, pid) != null || p.columns.Exists(x => x.id == pid) || p.railings.Exists(x => x.id == pid)))
                        Extras(menu, d, pid); // M7.7
                    if (!copy) menu.AddItem(new GUIContent("Delete"), false, () => { if (RemovePart(d, pid)) ClearSelection(); });
                }
                else if (t.IsRoof)
                {
                    var r = p.roofs[t.roof];
                    var rid = r.id;
                    var on = new Vector2(t.local.x, t.local.z);
                    menu.AddItem(new GUIContent("Add/Roof Window"), false, () => AddRoofPart(d, rid, RoofPartKind.Window, on));
                    menu.AddItem(new GUIContent("Add/Chimney"), false, () => AddRoofPart(d, rid, RoofPartKind.Chimney, on));
                    menu.AddItem(new GUIContent("Add/Solar Panels"), false, () => AddRoofPart(d, rid, RoofPartKind.Solar, on));
                    foreach (RoofType type in System.Enum.GetValues(typeof(RoofType)))
                    {
                        var to = type;
                        menu.AddItem(new GUIContent("Type/" + type), r.type == type, () => SetRoofType(d, rid, to));
                    }
                    void Detail(string name, bool on, System.Action<PlanRoof> set) =>
                        menu.AddItem(new GUIContent("Details/" + name), on, () => { PlanEdits.Edit(d, name, q => { var x = BuildingPlanOps.Roof(q, rid); if (x == null) return false; set(x); return true; }); PlanMeshes.Build(d); });
                    Detail("Gutters", r.gutters, x => x.gutters = !x.gutters);
                    Detail("Downpipes", r.downpipes, x => x.downpipes = !x.downpipes);
                    Detail("Ridge Tiles", r.ridgeTiles, x => x.ridgeTiles = !x.ridgeTiles);
                    Detail("Ceiling", r.ceiling, x => x.ceiling = !x.ceiling);
                    Detail("Parapet", r.parapet > 0f, x => x.parapet = x.parapet > 0f ? 0f : 0.6f);
                    if (r.source != OutlineSource.Independent) menu.AddItem(new GUIContent("Unlink Roof"), false, () => UnlinkRoof(d, rid));
                    menu.AddItem(new GUIContent("Delete Roof"), false, () => { if (PlanEdits.Edit(d, "Delete Roof", q => BuildingPlanOps.RemoveRoof(q, rid))) ClearSelection(); PlanMeshes.Build(d); });
                }
                else if (t.IsFloor)
                {
                    var f = p.floors[t.floor];
                    var fid = f.id;
                    var at = new Vector2(t.local.x, t.local.z);
                    var level = f.level;
                    menu.AddItem(new GUIContent("Add Stairs Here"), false, () => AddStairs(d, level, at));
                    menu.AddItem(new GUIContent("Add Spiral Stairs Here"), false, () => AddSpiralStairs(d, level, at));
                    menu.AddItem(new GUIContent("Add Rug Here"), false, () => PlanInspector.AddRug(d, fid, at));
                    PlanFurnitureRules.Menu(menu, "Add Furniture Here/", type => PlanFurnitureRules.AddAt(d, level, at, type)); // M9.8
                    if (t.kind == DragKind.Hole) { var hid = f.holes[t.floorHole].id; menu.AddItem(new GUIContent("Remove Hole"), false, () => RemoveHole(d, hid)); }
                    else menu.AddItem(new GUIContent("Add Hole Here"), false, () => AddHole(d, fid, at));
                    if (f.source != OutlineSource.Independent) menu.AddItem(new GUIContent("Unlink Floor"), false, () => UnlinkFloor(d, fid));
                    menu.AddItem(new GUIContent("Delete Floor"), false, () => { if (PlanEdits.Edit(d, "Delete Floor", q => BuildingPlanOps.RemoveFloor(q, fid))) ClearSelection(); PlanMeshes.Build(d); });
                }
                else
                {
                    if (t.opening >= 0 && t.opening < p.openings.Count)
                    {
                        var o = p.openings[t.opening];
                        var oid = o.id;
                        menu.AddItem(new GUIContent("Trim"), o.trim, () => SetTrim(d, oid, !o.trim, o.sill));
                        if (o.kind == OpeningKind.Window) menu.AddItem(new GUIContent("Sill"), o.sill, () => SetTrim(d, oid, o.trim, !o.sill));
                        menu.AddItem(new GUIContent("Flip"), false, () => FlipOpening(d, oid));
                        menu.AddItem(new GUIContent("Duplicate"), false, () => { if (DuplicateOpening(d, oid) is string why) BuilderToolRouter.Refuse(why); });
                        menu.AddItem(new GUIContent("Delete Opening"), false, () => { if (PlanEdits.Edit(d, "Delete Opening", q => BuildingPlanOps.RemoveOpening(q, oid))) { ClearSelection(); PlanMeshes.Build(d); } });
                        menu.AddSeparator("");
                    }
                    if (t.kind == DragKind.Edge) menu.AddItem(new GUIContent("Add Corner"), false, () => InsertCorner(d, t));
                    else if (t.kind == DragKind.Corner) menu.AddItem(new GUIContent("Remove Corner"), false, () => { if (RemoveCorner(d, t)) ClearSelection(); });
                    var w = p.walls[t.wall];
                    var wid = w.id;
                    if (t.edge >= 0 && t.edge < w.EdgeCount && t.opening < 0)
                    {
                        // M7.7: a window or a door where the wall was right-clicked
                        Vector2 a = w.corners[t.edge].position, b = w.corners[(t.edge + 1) % w.corners.Count].position;
                        float along = Mathf.Clamp(Vector2.Dot(new Vector2(t.local.x, t.local.z) - a, (b - a).normalized), 0f, (b - a).magnitude);
                        var h = new PlanHover { valid = true, data = d, wall = t.wall, edge = t.edge, along = along, up = 0f };
                        menu.AddItem(new GUIContent("Add Window Here"), false, () => { if (PlanOpeningPlace.Place(h, OpeningKind.Window, along, 1.2f, 1.4f, 0.9f).IsNone) BuilderToolRouter.Refuse("No room for a window there."); });
                        menu.AddItem(new GUIContent("Add Door Here"), false, () => { if (PlanOpeningPlace.Place(h, OpeningKind.Door, along, 0.9f, 2.1f, 0f).IsNone) BuilderToolRouter.Refuse("No room for a door there."); });
                        menu.AddItem(new GUIContent("Add Niche Here"), false, () => { if (PlanOpeningPlace.Place(h, OpeningKind.Niche, along, 0.8f, 1.2f, 0.9f).IsNone) BuilderToolRouter.Refuse("No room for a niche there."); });
                    }
                    menu.AddItem(new GUIContent("Add Moulding"), false, () => { var m = PlanInspector.AddMoulding(d, wid, MouldingPreset.Skirting); if (!m.IsNone) SelectId(d, m); });
                    Extras(menu, d, wid);
                    var followers = new List<PartId>();
                    BuildingPlanOps.Followers(p, wid, followers);
                    if (w.closed && followers.Count == 0) menu.AddItem(new GUIContent("Add Floor"), false, () => AddFloorUnder(d, wid));
                    if (w.closed) menu.AddItem(new GUIContent("Add Room Inside"), false, () => AddRoomIn(d, wid));
                    if (w.closed && !p.roofs.Exists(r => r.source == OutlineSource.FollowWall && r.follow == wid)) menu.AddItem(new GUIContent("Add Roof"), false, () => AddRoofOn(d, wid));
                    menu.AddItem(new GUIContent("Delete Wall"), false, () =>
                    {
                        int linked = Linked(d.Plan, wid, null, null);
                        bool unlink = linked > 0 && EditorUtility.DisplayDialog("Delete wall",
                            $"{linked} floor(s), roof(s) or room(s) depend on this wall. Unlink the floors and roofs (they keep their shape), drop the rooms on it, and delete the wall?",
                            "Unlink and delete", "Cancel");
                        if (linked == 0 || unlink) { if (DeleteWall(d, wid, unlink)) ClearSelection(); }
                    });
                }
                menu.ShowAsContext();
                e.Use();
                return;
            }
            if (e.clickCount == 2 && hovered.kind == DragKind.Edge)
            {
                Note("taken: double-click, add corner", e.mousePosition);
                InsertCorner(hover, hovered);
                e.Use();
                return;
            }
            Note("taken: " + hovered.kind, e.mousePosition);
            if (Timing.recording) { Timing.gestures++; Timing.firstPending = 1; }
            pressed = lastMouse = e.mousePosition;
            freeHeld = e.control || e.command;
            drag = new PlanDrag(hover, hovered);
            owner = view;
            control = GUIUtility.hotControl = id;
            e.Use();
            view.Repaint();
        }

        // a few points off the mouse too, so a press on a wall's outline is not lost between pixels
        static readonly Vector2[] around = { new Vector2(4, 0), new Vector2(-4, 0), new Vector2(0, 4), new Vector2(0, -4), new Vector2(3, 3), new Vector2(-3, 3), new Vector2(3, -3), new Vector2(-3, -3) };

        static bool PickNear(SceneView view, Vector2 mouse)
        {
            hoverNear = false;
            if (PlanPicking.Pick(HandleUtility.GUIPointToWorldRay(mouse), view.camera, out hover, out hovered, out _)) return true;
            hoverNear = true;
            foreach (var o in around)
                if (PlanPicking.Pick(HandleUtility.GUIPointToWorldRay(mouse + o), view.camera, out hover, out hovered, out _)) return true;
            hoverNear = false;
            return false;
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

        // ------------------------------------------------------------------ floors and walls (each one Undo step)

        /// <summary>A floor under a closed wall, following it.</summary>
        internal static PartId AddFloorUnder(BuildingData d, PartId wall)
        {
            PartId id = default;
            PlanEdits.Edit(d, "Add Floor", p => !(id = BuildingPlanOps.AddFloorUnder(p, wall)).IsNone);
            PlanMeshes.Build(d);
            return id;
        }

        /// <summary>A 1 x 1 m hole centred on a point of a floor (10 cm steps), unless it does not fit.</summary>
        internal static PartId AddHole(BuildingData d, PartId floor, Vector2 at)
        {
            PartId id = default;
            at = new Vector2(PlanDrag.Snap(at.x), PlanDrag.Snap(at.y));
            bool ok = PlanEdits.Edit(d, "Add Hole", p =>
            {
                id = BuildingPlanOps.AddHole(p, floor, new[] { at + new Vector2(-0.5f, -0.5f), at + new Vector2(0.5f, -0.5f), at + new Vector2(0.5f, 0.5f), at + new Vector2(-0.5f, 0.5f) });
                return !id.IsNone && PlanGeometry.FloorFits(p, p.floors.FindIndex(f => f.id == floor));
            });
            if (!ok) { Debug.LogWarning($"{d.name}: the hole does not fit inside the floor there.", d); id = PartId.None; }
            PlanMeshes.Build(d);
            return id;
        }

        internal static bool RemoveHole(BuildingData d, PartId hole)
        {
            bool ok = PlanEdits.Edit(d, "Remove Hole", p => BuildingPlanOps.RemoveHole(p, hole));
            if (ok) ClearSelection();
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>A floor that follows a wall gets the outline it has now as its own: it looks the same and stays when the wall moves.</summary>
        internal static bool UnlinkFloor(BuildingData d, PartId floor)
        {
            bool ok = PlanEdits.Edit(d, "Unlink Floor", p => Unlink(p, floor));
            PlanMeshes.Build(d);
            return ok;
        }

        static bool Unlink(BuildingPlan p, PartId floor)
        {
            var f = BuildingPlanOps.Floor(p, floor);
            if (f == null) return false;
            var outline = PlanGeometry.FloorOutline(p, f);
            var pts = new List<Vector2>(outline.Count);
            foreach (var q in outline) pts.Add(q.position);
            return BuildingPlanOps.Unlink(p, floor, pts);
        }

        /// <summary>
        /// Deletes a wall and its openings, one Undo step. A floor that follows it is unlinked first (keeping its shape) when
        /// <paramref name="unlinkFollowers"/>; else a followed wall is not deleted.
        /// </summary>
        internal static bool DeleteWall(BuildingData d, PartId wall, bool unlinkFollowers)
        {
            var floors = new List<PartId>();
            var rooms = new List<PartId>();
            if (Linked(d.Plan, wall, floors, rooms) > 0 && !unlinkFollowers) return false;
            bool ok = PlanEdits.Edit(d, "Delete Wall", p =>
            {
                // roofs first: one that follows a room needs the room's walls to keep its shape
                foreach (var f in floors) if (BuildingPlanOps.Roof(p, f) != null ? !UnlinkRoof(p, f) : !Unlink(p, f)) return false;
                foreach (var r in rooms) BuildingPlanOps.RemoveRoom(p, r);
                var ends = BuildingPlanOps.Wall(p, wall)?.corners.ConvertAll(c => c.position);
                if (!BuildingPlanOps.RemoveWall(p, wall)) return false;
                // where it met another wall in the middle of an edge (a room drawn partly along it), the edge is one again
                if (ends != null) foreach (var at in ends) BuildingPlanOps.MergeStraight(p, at);
                return true;
            });
            PlanMeshes.Build(d);
            return ok;
        }

        // the floors whose outline comes from a wall (following it, or a room on it) and the rooms on it; their count
        static int Linked(BuildingPlan p, PartId wall, List<PartId> floors, List<PartId> rooms)
        {
            floors ??= new List<PartId>();
            rooms ??= new List<PartId>();
            BuildingPlanOps.RoomsUsing(p, wall, rooms);
            foreach (var r in p.roofs) if (PlanGeometry.Follows(p, r, wall)) floors.Add(r.id);
            foreach (var f in p.floors) if (PlanGeometry.Follows(p, f, wall)) floors.Add(f.id);
            return floors.Count + rooms.Count;
        }

        /// <summary>A roof window, chimney or solar panels on a roof at a plan point, one Undo step.</summary>
        internal static PartId AddRoofPart(BuildingData d, PartId roof, RoofPartKind kind, Vector2 at)
        {
            var id = PartId.None;
            PlanEdits.Edit(d, "Add " + kind, p => !(id = BuildingPlanOps.AddRoofPart(p, roof, kind, at)).IsNone);
            PlanMeshes.Build(d);
            return id;
        }

        /// <summary>
        /// A roof window, chimney, solar panels or water heater in the middle of the roof's largest slope (2.43's Add buttons),
        /// one Undo step, selected; move it where you want it.
        /// </summary>
        internal static PartId AddRoofPartOnSlope(BuildingData d, PartId roof, RoofPartKind kind, SolarKind solar = SolarKind.Panels)
        {
            var p = d.Plan;
            int i = p.roofs.FindIndex(r => r.id == roof);
            if (i < 0) return PartId.None;
            var at = new RoofMesher.Surface(PlanGeometry.Roof(p, i, out _)).Middle();
            var id = PartId.None;
            PlanEdits.Edit(d, "Add " + (kind == RoofPartKind.Solar && solar == SolarKind.WaterHeater ? "Water Heater" : kind.ToString()), q =>
            {
                id = BuildingPlanOps.AddRoofPart(q, roof, kind, at);
                if (id.IsNone) return false;
                var rp = q.roofs[i].parts.Find(x => x.id == id);
                if (kind == RoofPartKind.Solar) rp.solar = solar;
                return true;
            });
            PlanMeshes.Build(d);
            if (!id.IsNone) SelectId(d, id);
            return id;
        }

        /// <summary>An independent roof made to follow the closed wall it sits on (its outline's middle within 1 m), one Undo step. Null when done, else why not.</summary>
        internal static string FollowWallUnder(BuildingData d, PartId roof)
        {
            var p = d.Plan;
            var r = BuildingPlanOps.Roof(p, roof);
            if (r == null || r.source != OutlineSource.Independent) return "That roof already follows a wall or room.";
            Vector2 Middle(IEnumerable<Vector2> pts) { Vector2 s = Vector2.zero; int n = 0; foreach (var q in pts) { s += q; n++; } return n > 0 ? s / n : s; }
            var m = Middle(r.corners.ConvertAll(c => c.position));
            PlanWall best = null;
            float nearest = 1f;
            foreach (var w in p.walls)
            {
                if (!w.closed || w.corners.Count < 3 || w.level != r.level) continue;
                float far = Vector2.Distance(Middle(w.corners.ConvertAll(c => c.position)), m);
                if (far < nearest) { nearest = far; best = w; }
            }
            if (best == null) return "There is no closed wall under this roof on its level.";
            var wall = best.id;
            bool ok = PlanEdits.Edit(d, "Follow Wall", q => BuildingPlanOps.FollowWall(q, roof, wall));
            PlanMeshes.Build(d);
            return ok ? null : "That would break the building's plan.";
        }

        /// <summary>An independent roof's outline made a rectangle (sloped roofs need square corners), one Undo step.</summary>
        internal static bool RectangleRoof(BuildingData d, PartId roof)
        {
            bool ok = PlanEdits.Edit(d, "Roof Rectangle", q => BuildingPlanOps.RectangleRoof(q, roof));
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>Stairs at a plan point of a level, with a railing on their right, one Undo step.</summary>
        internal static PartId AddStairs(BuildingData d, PartId level, Vector2 at)
        {
            var id = PartId.None;
            PlanEdits.Edit(d, "Add Stairs", p =>
            {
                id = BuildingPlanOps.AddStairs(p, level, at);
                return !id.IsNone && !BuildingPlanOps.AddRailing(p, level, null, false, id).IsNone;
            });
            PlanMeshes.Build(d);
            return id;
        }

        /// <summary>Spiral stairs (M7.5) at a plan point of a level, with their outer railing, one Undo step; selected.</summary>
        internal static PartId AddSpiralStairs(BuildingData d, PartId level, Vector2 at, PlanSpiralSettings? settings = null)
        {
            var id = PartId.None;
            string why = null;
            PlanEdits.Edit(d, "Add Spiral Stairs", p =>
            {
                id = BuildingPlanOps.AddSpiralStairs(p, level, at);
                var st = BuildingPlanOps.Stairs(p, id);
                if (st == null) return false;
                if (settings.HasValue) st.spiral = settings.Value;
                // new stairs a person cannot walk up are not made (M7.6a); stairs made so later only show why
                var walk = PlanGeometry.SpiralWalk(p, st);
                if (walk.Count > 0) { why = walk[0]; id = PartId.None; return false; }
                var rl = BuildingPlanOps.Railing(p, BuildingPlanOps.AddRailing(p, level, null, false, id));
                if (rl == null) return false;
                rl.side = PlanGeometry.SpiralSide(st, true);
                rl.inset = 0.04f; // 2.43's
                return true;
            });
            if (why != null) { BuilderToolRouter.Refuse(why); return PartId.None; }
            PlanMeshes.Build(d);
            if (!id.IsNone) SelectId(d, id);
            return id;
        }

        /// <summary>
        /// Deletes a level and everything on it, one Undo step (M4.4a). Stairs from other levels that go up to it are not tied
        /// to another level unasked: <paramref name="relink"/> null asks (tie them to the next level up, delete them, or
        /// cancel). Null when deleted, else why not.
        /// </summary>
        internal static string DeleteLevel(BuildingData d, PartId level, bool? relink = null, bool? freezeCutters = null)
        {
            var p = d.Plan;
            if (p.levels.Count < 2) return "A building keeps at least one level.";
            int n = p.levels.FindIndex(l => l.id == level);
            if (n < 0) return "That level is gone.";
            var arriving = BuildingPlanOps.StairsUpTo(p, level);
            if (arriving.Count > 0 && relink == null)
            {
                int c = EditorUtility.DisplayDialogComplex("Delete Level",
                    $"{arriving.Count} stairs go up to Level {n + 1}. Tie them to the next level up from their own, or delete them with the level?",
                    "Tie to Next Level", "Cancel", "Delete Them");
                if (c == 1) return "Cancelled: nothing was deleted.";
                relink = c == 0;
            }
            // M7.9d: cutters up to it: up to the next level on the way back to theirs, or Manual Height as tall as they cut
            var cutters = BuildingPlanOps.CuttersUpTo(p, level);
            if (cutters.Count > 0 && freezeCutters == null)
            {
                int c = EditorUtility.DisplayDialogComplex("Delete Level",
                    $"{cutters.Count} cutter(s) cut up to Level {n + 1}. Tie them to the next level towards their own, or keep the volume they cut now as Manual Height?",
                    "Tie to Next Level", "Cancel", "Manual Height");
                if (c == 1) return "Cancelled: nothing was deleted.";
                freezeCutters = c == 2;
            }
            if (!PlanEdits.Edit(d, "Delete Level", q =>
                {
                    if (freezeCutters == true) foreach (var c in BuildingPlanOps.CuttersUpTo(q, level)) PlanCutters.Freeze(q, c);
                    return BuildingPlanOps.RemoveLevel(q, level, relink ?? true);
                })) return "That would break the building's plan, so nothing was deleted.";
            ClearSelection();
            PlanMeshes.Build(d);
            return null;
        }

        /// <summary>Railings on the given sides of stairs, that follow them (a side that has one keeps it), one Undo step.</summary>
        internal static bool StairsRailings(BuildingData d, PartId stairs, RailingSide[] sides)
        {
            bool ok = PlanEdits.Edit(d, "Stairs Railing", p =>
            {
                var st = BuildingPlanOps.Stairs(p, stairs);
                if (st == null) return false;
                foreach (var side in sides)
                    if (!p.railings.Exists(r => r.stairs == stairs && r.side == side) && BuildingPlanOps.AddRailing(p, st.level, null, false, stairs, side).IsNone) return false;
                return true;
            });
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>
        /// A railing on stairs made a railing of its own where it is now (its corners and heights as they were on them): it
        /// no longer follows them. One in pieces (round a U turn's inner side, M7.5) becomes a railing a piece, the first
        /// keeping its id, each with its settings. One Undo step. Null when done, else why not.
        /// </summary>
        internal static string DetachRailing(BuildingData d, PartId railing) => DetachRailing(d, railing, out _);

        internal static string DetachRailing(BuildingData d, PartId railing, out List<PartId> made)
        {
            made = new List<PartId>();
            var p = d.Plan;
            var rl = p.railings.Find(r => r.id == railing);
            if (rl == null || rl.stairs.IsNone) return "That railing does not follow stairs.";
            var spec = PlanGeometry.Railing(p, rl, out var turn, out var at);
            var st = BuildingPlanOps.Stairs(p, rl.stairs);
            float foot = PlanGeometry.StairsOrigin(p, st).y;
            // its pieces: broken after a corner marked so
            var pieces = new List<(List<Vector2> points, List<float> heights)>();
            var points = new List<Vector2>();
            var heights = new List<float>();
            foreach (var n in spec.path)
            {
                var w = at + turn * n.p; points.Add(new Vector2(w.x, w.z)); heights.Add(w.y - foot);
                if (!n.breakAfter) continue;
                pieces.Add((points, heights));
                points = new List<Vector2>(); heights = new List<float>();
            }
            pieces.Add((points, heights));
            pieces.RemoveAll(x => x.points.Count < 2);
            if (pieces.Count == 0) return "That railing has nothing to keep.";
            float going = spec.going, baseOffset = st.baseOffset;
            bool smooth = st.kind == StairsKind.Spiral;
            var ids = made;
            bool ok = PlanEdits.Edit(d, "Detach Railing", q =>
            {
                var r = q.railings.Find(x => x.id == railing);
                if (r == null) return false;
                int at0 = q.railings.IndexOf(r);
                for (int k = 0; k < pieces.Count; k++)
                {
                    var c = k == 0 ? r : JsonUtility.FromJson<PlanRailing>(JsonUtility.ToJson(r));
                    if (k > 0) { c.id = PartId.New(); q.railings.Insert(at0 + k, c); }
                    c.stairs = PartId.None; c.closed = false; c.baseOffset = baseOffset;
                    c.points = pieces[k].points; c.heights = pieces[k].heights; c.going = going; c.smooth = smooth;
                    ids.Add(c.id);
                }
                return true;
            });
            PlanMeshes.Build(d);
            return ok ? null : "That would break the building's plan.";
        }

        // M7.7: a cutter through a part, and its arrays (each selected when made)
        static void Extras(GenericMenu menu, BuildingData d, PartId part)
        {
            menu.AddItem(new GUIContent("Add Cutter"), false, () => { var c = PlanInspector.AddCutter(d, part); if (!c.IsNone) SelectId(d, c); });
            foreach (var (name, type) in new[] { ("Mirror", ArrayType.Mirror), ("Linear", ArrayType.Linear), ("Grid", ArrayType.Grid), ("Path", ArrayType.Path) })
                menu.AddItem(new GUIContent("Make Array/" + name), false, () => { var a = PlanInspector.MakeArray(d, part, type); if (!a.IsNone) SelectId(d, a); });
            PlanMirror.Items(menu, "Mirror/", d, part); // M7.8
        }

        /// <summary>Deletes a roof part, stairs (and the railings on them) or a railing, one Undo step.</summary>
        internal static bool RemovePart(BuildingData d, PartId id)
        {
            bool ok = PlanEdits.Edit(d, "Delete", p => BuildingPlanOps.RemoveFurniture(p, id) || BuildingPlanOps.RemoveRoofPart(p, id) || BuildingPlanOps.RemoveStairs(p, id) || BuildingPlanOps.RemoveRailing(p, id) || BuildingPlanOps.RemoveColumn(p, id) || BuildingPlanOps.RemoveMoulding(p, id) || BuildingPlanOps.RemoveRug(p, id) || BuildingPlanOps.RemoveCutter(p, id) || BuildingPlanOps.RemoveArray(p, id));
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>Turns an opening's trim and sill on or off (2.43's sizes), one Undo step.</summary>
        internal static bool SetTrim(BuildingData d, PartId opening, bool trim, bool sill)
        {
            bool ok = PlanEdits.Edit(d, "Opening Trim", p =>
            {
                int i = p.openings.FindIndex(o => o.id == opening);
                if (i < 0) return false;
                var o = p.openings[i];
                if (o.trim == trim && o.sill == sill) return false;
                o.trim = trim; o.sill = sill && o.kind == OpeningKind.Window;
                p.openings[i] = o;
                return true;
            });
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>A roof on a closed wall, following it (gable where its corners are square, else flat).</summary>
        internal static PartId AddRoofOn(BuildingData d, PartId wall)
        {
            PartId id = default;
            PlanEdits.Edit(d, "Add Roof", p =>
            {
                id = BuildingPlanOps.AddRoofOn(p, wall);
                if (id.IsNone) return false;
                int i = p.roofs.Count - 1;
                if (!PlanGeometry.RoofFits(p, i)) p.roofs[i].type = RoofType.Flat;
                return true;
            });
            PlanMeshes.Build(d);
            return id;
        }

        /// <summary>Changes a roof's type; refused when its outline cannot carry it.</summary>
        internal static bool SetRoofType(BuildingData d, PartId roof, RoofType type)
        {
            bool ok = PlanEdits.Edit(d, "Roof Type", p =>
            {
                var r = BuildingPlanOps.Roof(p, roof);
                if (r == null || r.type == type) return false;
                r.type = type;
                return PlanGeometry.RoofFits(p, p.roofs.IndexOf(r));
            });
            if (!ok) message = $"This roof's outline cannot carry a {type} roof.";
            PlanMeshes.Build(d);
            return ok;
        }

        /// <summary>A roof that follows a wall or room gets the outline it has now as its own: it looks the same and stays when they move.</summary>
        internal static bool UnlinkRoof(BuildingData d, PartId roof)
        {
            bool ok = PlanEdits.Edit(d, "Unlink Roof", p => UnlinkRoof(p, roof));
            PlanMeshes.Build(d);
            return ok;
        }

        static bool UnlinkRoof(BuildingPlan p, PartId roof)
        {
            var r = BuildingPlanOps.Roof(p, roof);
            if (r == null) return false;
            float bottom = PlanGeometry.RoofBase(p, r), level = bottom - r.raise;
            foreach (var l in p.levels) if (l.id == r.level) level = l.elevation + PlanGeometry.ClearHeight(p, l);
            float gables = PlanGeometry.RoofGableThickness(p, r);
            var pts = PlanGeometry.RoofOutline(p, r).ConvertAll(q => q.position);
            if (!BuildingPlanOps.UnlinkRoof(p, roof, pts, gables)) return false;
            r.raise = bottom - level; // it stays where it was: on its own it sits on its level's top
            return true;
        }

        /// <summary>A room on the inside of a closed wall, with a floor following it.</summary>
        internal static PartId AddRoomIn(BuildingData d, PartId wall)
        {
            PartId id = default;
            PlanEdits.Edit(d, "Add Room", p => !(id = BuildingPlanOps.AddRoomIn(p, wall)).IsNone && !BuildingPlanOps.AddFloorIn(p, id).IsNone);
            PlanMeshes.Build(d);
            return id;
        }

        const string HideRoofsMenu = Menu + "Hide roofs";

        /// <summary>Roofs out of the meshes and of picking, to edit what is under them; Undo, the plans and the scene are not touched.</summary>
        [MenuItem(HideRoofsMenu)]
        internal static void ToggleHideRoofs()
        {
            PlanMeshes.HideRoofs = !PlanMeshes.HideRoofs;
            ClearSelection();
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None)) if (d.Usable) PlanMeshes.Build(d);
            SceneView.RepaintAll();
        }

        [MenuItem(HideRoofsMenu, true)]
        static bool HideRoofsChecked()
        {
            UnityEditor.Menu.SetChecked(HideRoofsMenu, PlanMeshes.HideRoofs);
            return true;
        }

        [MenuItem(Menu + "Create room")]
        internal static BuildingData CreateRoomBox()
        {
            var go = new GameObject("Basic Builder 3 • Room");
            var view = SceneView.lastActiveSceneView;
            if (view != null) go.transform.position = view.pivot;
            StageUtility.PlaceGameObjectInCurrentStage(go);
            var d = go.AddComponent<BuildingData>();
            var p = d.Plan;
            var room = BuildingPlanOps.CreateRoom(p, p.levels[0].id, Vector2.zero, 4f, 3f);
            BuildingPlanOps.AddFloorIn(p, room);
            d.Changed();
            PlanMeshes.Build(d);
            Undo.RegisterCreatedObjectUndo(go, "Create Basic Builder 3 Room");
            return d;
        }

        // ------------------------------------------------------------------ drawing

        static void Draw(BuildingData d, BuildingPlan p, PlanTarget t, List<int> misfits, Color color)
        {
            if (t.kind == DragKind.Part)
            {
                if (!PlanGeometry.PartPoint(p, t.part, out var at)) return;
                using (new Handles.DrawingScope(color, d.transform.localToWorldMatrix))
                {
                    Handles.DrawWireDisc(at + Vector3.up * 0.02f, Vector3.up, 0.6f, 4f);
                    Handles.DrawAAPolyLine(4f, at, at + Vector3.up * 0.8f);
                }
                return;
            }
            if (t.IsFloor) { DrawFloor(d, p, t, color); return; }
            if (t.IsRoof)
            {
                if (t.roof < 0 || t.roof >= p.roofs.Count) return;
                var r = p.roofs[t.roof];
                float y = PlanGeometry.RoofBase(p, r) + 0.015f;
                using (new Handles.DrawingScope(color, d.transform.localToWorldMatrix))
                {
                    if (t.kind == DragKind.RoofEdge)
                    {
                        Vector2 a = r.corners[t.edge].position, b = r.corners[(t.edge + 1) % r.corners.Count].position;
                        Handles.DrawAAPolyLine(6f, new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y));
                    }
                    else if (t.kind == DragKind.RoofCorner)
                    {
                        var c = r.corners[t.corner].position;
                        Handles.DrawWireDisc(new Vector3(c.x, y, c.y), Vector3.up, 0.3f);
                    }
                    else
                    {
                        loop.Clear();
                        foreach (var q in PlanGeometry.RoofOutline(p, r)) loop.Add(new Vector3(q.position.x, y, q.position.y));
                        if (loop.Count > 0) loop.Add(loop[0]);
                        Handles.DrawAAPolyLine(4f, loop.ToArray());
                    }
                    if (message != null) Handles.Label(new Vector3(t.local.x, y + 0.3f, t.local.z), message, EditorStyles.whiteBoldLabel);
                }
                return;
            }
            if (t.wall < 0 || t.wall >= p.walls.Count) return;
            var w = p.walls[t.wall];
            float bottom = PlanPicking.WallBottom(p, w), top = bottom + PlanPicking.WallHeight(p, w) + 0.015f;
            int n = w.corners.Count;
            using (new Handles.DrawingScope(color, d.transform.localToWorldMatrix))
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

        static readonly List<Vector3> loop = new List<Vector3>(32);

        static void DrawFloor(BuildingData d, BuildingPlan p, PlanTarget t, Color color)
        {
            if (t.floor < 0 || t.floor >= p.floors.Count) return;
            var f = p.floors[t.floor];
            var shape = PlanGeometry.Floor(p, t.floor);
            float y = shape.top + 0.015f;
            using (new Handles.DrawingScope(color, d.transform.localToWorldMatrix))
            {
                switch (t.kind)
                {
                    case DragKind.FloorEdge:
                        Vector2 a = f.corners[t.edge].position, b = f.corners[(t.edge + 1) % f.corners.Count].position;
                        Handles.DrawAAPolyLine(5f, new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y));
                        break;
                    case DragKind.FloorCorner:
                        var c = f.corners[t.corner].position;
                        Handles.DrawWireDisc(new Vector3(c.x, y, c.y), Vector3.up, 0.25f);
                        break;
                    case DragKind.Hole:
                        if (t.floorHole < f.holes.Count) Loop(f.holes[t.floorHole].corners, y);
                        break;
                    case DragKind.HoleEdge:
                        if (t.floorHole < f.holes.Count)
                        {
                            var hc = f.holes[t.floorHole].corners;
                            Vector2 ha = hc[t.edge].position, hb = hc[(t.edge + 1) % hc.Count].position;
                            Handles.DrawAAPolyLine(6f, new Vector3(ha.x, y, ha.y), new Vector3(hb.x, y, hb.y));
                        }
                        break;
                    default:
                        loop.Clear();
                        foreach (var n in shape.outline) loop.Add(new Vector3(n.p.x, y, n.p.y));
                        if (loop.Count > 0) loop.Add(loop[0]);
                        Handles.DrawAAPolyLine(3f, loop.ToArray());
                        break;
                }
                if (message != null) Handles.Label(new Vector3(t.local.x, y + 0.3f, t.local.z), message, EditorStyles.whiteBoldLabel);
            }
        }

        static void Loop(List<PlanCorner> cs, float y)
        {
            loop.Clear();
            foreach (var c in cs) loop.Add(new Vector3(c.position.x, y, c.position.y));
            if (loop.Count > 0) loop.Add(loop[0]);
            Handles.DrawAAPolyLine(4f, loop.ToArray());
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
