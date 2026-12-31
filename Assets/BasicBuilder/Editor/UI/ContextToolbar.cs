using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.2: a small toolbar over the selected part in the Scene view, with what is changed most on that kind of part (a wall's
    /// thickness and height, a window's size, a door's swing, a piece of furniture's turn, a roof's pitch) and "⋯" for the rest
    /// in the Inspector. It stands above the part (a press on the part still drags it), hides while a part is dragged or turned,
    /// stays inside the view and goes when nothing is selected. Each change is one Undo step.
    /// </summary>
    [InitializeOnLoad]
    internal static class ContextToolbar
    {
        const string ShowPref = "BasicBuilder.ContextToolbar";
        internal static bool Show { get => EditorPrefs.GetBool(ShowPref, true); set => EditorPrefs.SetBool(ShowPref, value); }

        static readonly Dictionary<SceneView, Rect> shown = new Dictionary<SceneView, Rect>();
        static readonly int Hint = "BasicBuilderContextToolbar".GetHashCode();

        static ContextToolbar() => SceneView.duringSceneGui += OnGUI;

        /// <summary>Whether a point of the view (GUI coordinates) is on the toolbar: the building's own picking leaves it alone.</summary>
        internal static bool Over(SceneView view, Vector2 mouse) => shown.TryGetValue(view, out var r) && r.Contains(mouse);

        /// <summary>The toolbar's place in the view now (none: not shown).</summary>
        internal static bool Shown(SceneView view, out Rect r) => shown.TryGetValue(view, out r);

        static void OnGUI(SceneView view)
        {
            var e = Event.current;
            if (e.type == EventType.Layout) shown.Remove(view);
            if (!Show || EditorApplication.isPlayingOrWillChangePlaymode || DirectEdit.Busy || Tools.current == Tool.Custom) return;
            if (!DirectEdit.SelectedPart(out var d, out var id) || d == null || !d.Usable || !d.TryFind(id, out var part)) return;
            pointsNow.Clear();
            if (!Points(d, part, pointsNow)) return;
            var items = Items(d, id, part, false);
            if (items == null) return;
            Handles.BeginGUI();
            // M10.6: the view less the overlays at its sides (Unity's Tools column, the toolbars): never under one
            var view0 = Unhidden(view, new Rect(4f, 4f, view.position.width - 8f, view.position.height - 22f - 8f));
            const float height = 26f;
            float width = Width(items);
            if (width > view0.width) { items = Items(d, id, part, true); width = Width(items); } // compact: fields without their names
            // the part's extent on the screen, and the Unity handle's (the toolbar keeps off both)
            var bounds = new Rect();
            bool first = true;
            foreach (var q in pointsNow)
            {
                if (Vector3.Dot(q - view.camera.transform.position, view.camera.transform.forward) <= 0f) continue;
                var g = HandleUtility.WorldToGUIPoint(q);
                if (first) { bounds = new Rect(g, Vector2.zero); first = false; }
                else bounds = Rect.MinMaxRect(Mathf.Min(bounds.xMin, g.x), Mathf.Min(bounds.yMin, g.y), Mathf.Max(bounds.xMax, g.x), Mathf.Max(bounds.yMax, g.y));
            }
            if (first) { Handles.EndGUI(); return; } // behind the camera
            var avoid = Rect.zero;
            if (Selection.activeTransform != null && Tools.current != Tool.View && Tools.current != Tool.None)
            {
                var hp = HandleUtility.WorldToGUIPoint(Tools.handlePosition);
                float size = 80f;
                avoid = new Rect(hp.x - size, hp.y - size, size * 2f, size * 2f);
            }
            var r = Place(bounds, new Vector2(width, height), view0, avoid);
            shown[view] = r;

            int control = GUIUtility.GetControlID(Hint, FocusType.Passive);
            if (e.type == EventType.Layout && r.Contains(e.mousePosition)) HandleUtility.AddDefaultControl(control);
            EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0.16f, 0.16f, 0.16f, 0.96f) : new Color(0.82f, 0.82f, 0.82f, 0.96f)); // readable over a bright sky
            GUI.Box(r, GUIContent.none, EditorStyles.helpBox);
            GUILayout.BeginArea(new Rect(r.x + 4f, r.y + 3f, r.width - 8f, r.height - 6f));
            using (new EditorGUILayout.HorizontalScope())
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) GUILayout.Space(Gap - 2f); // M10.5a: buttons apart
                    items[i].draw(d, id);
                }
            GUILayout.EndArea();
            // a press on the toolbar's back is the toolbar's (not a pick of what is behind it)
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) e.Use();
            Handles.EndGUI();
        }

        static readonly List<Vector3> pointsNow = new List<Vector3>();
        static readonly List<UnityEngine.UIElements.VisualElement> overlays = new List<UnityEngine.UIElements.VisualElement>();

        /// <summary>M10.6: a view's room (in its GUI) less the overlays shown in it (in a Handles GUI block).</summary>
        /// <summary>The overlays the last toolbar kept off (benches and screenshots).</summary>
        internal static string Seen = "";
        static readonly System.Text.StringBuilder seen = new System.Text.StringBuilder();

        /// <summary>
        /// M10.9: a tool's panel at the view's bottom left, above the overlays docked there (it was under the bottom bar), on a
        /// solid background (call inside Handles.BeginGUI, then BeginArea in it).
        /// </summary>
        internal static Rect ToolPanel(SceneView view, float width, float height)
        {
            var room = Unhidden(view, new Rect(4f, 4f, view.position.width - 8f, view.position.height - 22f - 8f));
            var r = new Rect(Mathf.Max(10f, room.xMin + 6f), Mathf.Max(room.yMin, Mathf.Min(view.position.height - 32f, room.yMax - 4f) - height), width, height);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0.2f, 0.2f, 0.2f, 0.97f) : new Color(0.78f, 0.78f, 0.78f, 0.97f));
            return r;
        }

        static Rect Unhidden(SceneView view, Rect r)
        {
            var root = view.rootVisualElement;
            if (root == null) return r;
            var corner = GUIUtility.GUIToScreenPoint(Vector2.zero);
            overlays.Clear();
            var tree = root.panel?.visualTree ?? root; // the overlays are on the window's panel, beside its root
            UnityEngine.UIElements.UQueryExtensions.Query(tree, className: "unity-overlay").ToList(overlays);
            seen.Append($"{overlays.Count} found: ");
            var room = r;
            foreach (var o in overlays)
            {
                if (o.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None || o.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden) continue;
                var b = o.worldBound;
                if (!(b.width > 0f && b.height > 0f)) continue;
                var g = new Rect(view.position.position + (b.position - root.worldBound.position) - corner, b.size);
                if (g.width > r.width * 0.6f && g.height > r.height * 0.6f) continue; // one over the whole view (a container): not a side's
                seen.Append($"{o.name ?? o.GetType().Name} {g}; ");
                room = Around(room, g);
            }
            Seen = seen.ToString();
            seen.Clear();
            return room.width >= 160f && room.height >= 60f ? room : r; // a view too small for that: as before
        }

        /// <summary>
        /// The room left beside an overlay: one taller than wide (a column) moves the view's side it is at in; a bar moves its top
        /// or its bottom.
        /// </summary>
        internal static Rect Around(Rect view, Rect overlay)
        {
            if (!view.Overlaps(overlay)) return view;
            if (overlay.height >= overlay.width)
            {
                if (overlay.center.x < view.center.x) view.xMin = Mathf.Max(view.xMin, overlay.xMax + 4f);
                else view.xMax = Mathf.Min(view.xMax, overlay.xMin - 4f);
            }
            else if (overlay.center.y < view.center.y) view.yMin = Mathf.Max(view.yMin, overlay.yMax + 4f);
            else view.yMax = Mathf.Min(view.yMax, overlay.yMin - 4f);
            return view;
        }
        const float Gap = 6f;

        static float Width(List<Item> items)
        {
            float width = 8f;
            foreach (var it in items) width += it.width + Gap;
            return width;
        }

        /// <summary>
        /// Where the toolbar goes: above the part's screen extent, else below it, else beside it (right, then left), always in
        /// the view and off <paramref name="avoid"/> (the handle in use); when nothing fits, above, kept in the view.
        /// </summary>
        internal static Rect Place(Rect part, Vector2 size, Rect view, Rect avoid)
        {
            const float gap = 8f;
            float cx = Mathf.Clamp(part.center.x - size.x * 0.5f, view.xMin, Mathf.Max(view.xMin, view.xMax - size.x));
            float cy = Mathf.Clamp(part.center.y - size.y * 0.5f, view.yMin, Mathf.Max(view.yMin, view.yMax - size.y));
            var tries = new[]
            {
                new Rect(cx, part.yMin - gap - size.y, size.x, size.y),
                new Rect(cx, part.yMax + gap, size.x, size.y),
                new Rect(part.xMax + gap, cy, size.x, size.y),
                new Rect(part.xMin - gap - size.x, cy, size.x, size.y),
            };
            foreach (var t in tries)
            {
                bool inside = t.xMin >= view.xMin - 0.5f && t.yMin >= view.yMin - 0.5f && t.xMax <= view.xMax + 0.5f && t.yMax <= view.yMax + 0.5f;
                if (inside && !t.Overlaps(part) && (avoid.width <= 0f || !t.Overlaps(avoid))) return t;
            }
            foreach (var t in tries)
            {
                bool inside = t.xMin >= view.xMin - 0.5f && t.yMin >= view.yMin - 0.5f && t.xMax <= view.xMax + 0.5f && t.yMax <= view.yMax + 0.5f;
                if (inside && !t.Overlaps(part)) return t;
            }
            var r = tries[0];
            r.y = Mathf.Clamp(r.y, view.yMin, Mathf.Max(view.yMin, view.yMax - size.y));
            return r;
        }

        // ------------------------------------------------------------------ the items of a kind of part

        // a mini button's width for its text (no GUI styles outside OnGUI)
        static float Wide(string text) => Mathf.Max(26f, text.Length * 7.5f + 16f);

        internal struct Item
        {
            public float width;
            public Action<BuildingData, PartId> draw;
        }

        static bool compact; // set while a toolbar's items are made: fields without their names

        static Item Number(string label, string tip, Func<BuildingPlan, PartId, float> get, Action<BuildingPlan, PartId, float> set, float min = 0.01f)
        {
            bool small = compact;
            float named = Wide(label) - 10f;
            return new Item
            {
                width = (small ? 0f : named + 2f) + 48f,
                draw = (d, id) =>
                {
                    if (!small) GUILayout.Label(new GUIContent(label, tip), EditorStyles.miniLabel, GUILayout.Width(named));
                    float was = get(d.Plan, id);
                    float now = EditorGUILayout.DelayedFloatField(new GUIContent("", label + ": " + tip), was, EditorStyles.miniTextField, GUILayout.Width(46f));
                    if (!Mathf.Approximately(now, was)) PlanFields.Commit(d, label, q => set(q, id, Mathf.Max(min, now)));
                },
            };
        }

        static Item Button(string text, string tip, Action<BuildingData, PartId> run, float width = 0f) => new Item
        {
            width = width > 0f ? width : Wide(text),
            draw = (d, id) => { if (GUILayout.Button(new GUIContent(text, tip), EditorStyles.miniButton)) run(d, id); },
        };

        static Item Toggle(string text, string tip, Func<BuildingData, PartId, bool> get, Action<BuildingData, PartId, bool> set) => new Item
        {
            width = Wide(text + " ✓"),
            draw = (d, id) =>
            {
                bool was = get(d, id);
                var tint = GUI.backgroundColor;
                if (was) GUI.backgroundColor = DirectEdit.Accent; // M10.5a: on is seen at once
                bool now = GUILayout.Toggle(was, new GUIContent(was ? text + " ✓" : text, tip), EditorStyles.miniButton);
                GUI.backgroundColor = tint;
                if (now != was) set(d, id, now);
            },
        };

        // a plan field as a toggle: one Undo step
        static Item Field(string text, string tip, Func<BuildingPlan, PartId, bool> get, Action<BuildingPlan, PartId, bool> set) =>
            Toggle(text, tip, (d, id) => get(d.Plan, id), (d, id, v) => PlanFields.Commit(d, text, q => set(q, id, v)));

        static Item Choice(string label, string tip, string[] names, Func<BuildingPlan, PartId, int> get, Action<BuildingPlan, PartId, int> set)
        {
            float w = 0f;
            foreach (var n in names) w = Mathf.Max(w, Wide(n));
            w += 12f;
            return new Item
            {
                width = w,
                draw = (d, id) =>
                {
                    int was = get(d.Plan, id);
                    var shownNames = Array.ConvertAll(names, n => new GUIContent(n, label + ": " + tip));
                    int now = EditorGUILayout.Popup(GUIContent.none, Mathf.Clamp(was, 0, names.Length - 1), shownNames, EditorStyles.miniPullDown, GUILayout.Width(w - 4f));
                    if (now != was) PlanFields.Commit(d, label, q => set(q, id, now));
                },
            };
        }

        // "⋯": the part's less used actions, the Inspector last
        static Item More(Action<GenericMenu, BuildingData, PartId> fill) => Button("⋯", "More: the part's other actions, and its every setting in the Inspector.", (d, id) =>
        {
            var menu = new GenericMenu();
            fill?.Invoke(menu, d, id);
            ViewCommands.Fill(menu, "View/"); // M10.5a
            menu.AddItem(new GUIContent("Delete"), false, () => { if (DirectEdit.DeleteSelected() is string why) SceneView.lastActiveSceneView?.ShowNotification(new GUIContent(why), 2.5); });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Open Inspector"), false, () => EditorApplication.ExecuteMenuItem("Window/General/Inspector"));
            menu.ShowAsContext();
        }, 26f);

        static void Arrays(GenericMenu menu, BuildingData d, PartId source, params ArrayType[] types)
        {
            foreach (var t in types)
            {
                var type = t;
                menu.AddItem(new GUIContent("Make Array/" + t), false, () => { var a = PlanInspector.MakeArray(d, source, type); if (!a.IsNone) DirectEdit.SelectId(d, a); });
            }
        }

        static void Window(BasicBuilderWindow.Tool tool)
        {
            BasicBuilderWindow.Open();
            var w = EditorWindow.GetWindow<BasicBuilderWindow>();
            w.tool = tool;
            w.Repaint();
        }

        static PlanWall WallOf(BuildingPlan p, PartId id)
        {
            var w = BuildingPlanOps.Wall(p, id);
            if (w != null) return w;
            foreach (var x in p.walls) foreach (var c in x.corners) if (c.edge == id) return x; // a face (edge) of it
            return null;
        }

        static int OpeningAt(BuildingPlan p, PartId id) => p.openings.FindIndex(o => o.id == id);

        static void Opening(BuildingPlan p, PartId id, Func<PlanOpening, PlanOpening> change)
        {
            int i = OpeningAt(p, id);
            if (i >= 0) p.openings[i] = change(p.openings[i]);
        }

        static PlanOpening OpeningOf(BuildingPlan p, PartId id) => p.openings[OpeningAt(p, id)];

        internal static List<Item> Items(BuildingData d, PartId id, PlanPart part, bool small = false)
        {
            compact = small;
            var p = d.Plan;
            switch (part.kind)
            {
                case PartKind.Wall:
                case PartKind.Edge:
                    return new List<Item>
                    {
                        Number("Thickness", "The wall's thickness (metres).", (q, i) => WallOf(q, i)?.thickness ?? 0f, (q, i, v) => { var w = WallOf(q, i); if (w != null) w.thickness = v; }),
                        Number("Height", "The wall's height (metres; Auto Height off).", (q, i) => WallOf(q, i)?.height ?? 0f, (q, i, v) => { var w = WallOf(q, i); if (w != null) { w.height = v; w.autoHeight = false; } }, 0.05f),
                        Button("Material", "Paint it: the library's materials.", (_, __) => Window(BasicBuilderWindow.Tool.Materials)),
                        Button("+Door", "Click the wall to add a door.", (_, __) => PlaceOpeningsTool.Activate(OpeningKind.Door)),
                        Button("+Window", "Click the wall to add a window.", (_, __) => PlaceOpeningsTool.Activate(OpeningKind.Window)),
                        More((m, b, x) => { if (WallOf(b.Plan, x) is PlanWall w) Arrays(m, b, w.id, ArrayType.Linear, ArrayType.Grid, ArrayType.Mirror); }),
                    };
                case PartKind.Opening:
                {
                    int i = OpeningAt(p, id);
                    if (i < 0) return null;
                    var list = new List<Item>
                    {
                        Number("Width", "The opening's width (metres).", (q, x) => OpeningOf(q, x).width, (q, x, v) => Opening(q, x, o => { o.width = v; return o; }), 0.05f),
                        Number("Height", "The opening's height (metres).", (q, x) => OpeningOf(q, x).height, (q, x, v) => Opening(q, x, o => { o.height = v; return o; }), 0.05f),
                    };
                    if (p.openings[i].kind == OpeningKind.Door)
                    {
                        // M10.9: only a door that opens in Play has a leaf to show open (Preview did nothing on a Static one)
                        if (PlanGeometry.CanOpen(p.openings[i].model) && p.openings[i].fill == OpeningFill.Generated)
                            list.Add(Field("Opens", "It opens in Play (E or a click): Interactive. Off: Static, always shut.", (q, x) => OpeningOf(q, x).model.doorMode == DoorMode.Interactive, (q, x, v) => Opening(q, x, o => { o.model.doorMode = v ? DoorMode.Interactive : DoorMode.Static; return o; })));
                        if (PlanGeometry.Interactive(p.openings[i]))
                        {
                            list.Add(Toggle("Preview", "Shows it open in the Scene view now (nothing in the scene changes; it ends before Play).", (b, x) => PlanDoors.Previewing(b, x), (b, x, v) => PlanDoors.Preview(b, x, v)));
                            list.Add(Field("Start Open", "The door is open when the game starts.", (q, x) => OpeningOf(q, x).model.startOpen, (q, x, v) => Opening(q, x, o => { o.model.startOpen = v; return o; })));
                        }
                        list.Add(Choice("Hinge", "Its leaf hinged on the left, on the right, or two leaves.", new[] { "Left", "Right", "Double" }, (q, x) => (int)OpeningOf(q, x).model.leaves, (q, x, v) => Opening(q, x, o => { o.model.leaves = (DoorLeaves)v; return o; })));
                        list.Add(Choice("Direction", "Which way it opens.", new[] { "Inward", "Outward" }, (q, x) => OpeningOf(q, x).model.swingsOut ? 1 : 0, (q, x, v) => Opening(q, x, o => { o.model.swingsOut = v == 1; return o; })));
                    }
                    else
                    {
                        list.Add(Number("Sill", "From the floor to the window's bottom (metres).", (q, x) => OpeningOf(q, x).bottom, (q, x, v) => Opening(q, x, o => { o.bottom = v; return o; }), 0f));
                        list.Add(Field("Arch", "A round top.", (q, x) => OpeningOf(q, x).shape == OpeningShape.Arch, (q, x, v) => Opening(q, x, o => { o.shape = v ? OpeningShape.Arch : OpeningShape.Rectangle; return o; })));
                    }
                    list.Add(Field("Flip", "Faces the wall's other side.", (q, x) => OpeningOf(q, x).faceBack, (q, x, v) => Opening(q, x, o => { o.faceBack = v; return o; })));
                    list.Add(Button("Model", "Another window or door: the library's.", (_, __) => Window(BasicBuilderWindow.Tool.Openings)));
                    list.Add(More((m, b, x) => Arrays(m, b, x, ArrayType.Linear)));
                    return list;
                }
                case PartKind.Furniture:
                    return new List<Item>
                    {
                        Button("Turn", "A quarter turn (or drag its ring; Ctrl: 15° steps).", (b, x) => PlanEdits.Edit(b, "Turn Furniture", q => { var f = BuildingPlanOps.Furniture(q, x); if (f == null) return false; f.rotation = Mathf.Repeat(f.rotation + 90f + 180f, 360f) - 180f; return true; })),
                        Button("Duplicate", "A copy beside it.", (b, x) => PlanFurnitureRules.Duplicate(b, x)),
                        Button("Mirror", "Its left and right swapped.", (b, x) => PlanFurnitureRules.MirrorInPlace(b, x)),
                        Choice("Style", "Modern, Classic or Scandinavian.", new[] { "Modern", "Classic", "Scandinavian" }, (q, x) => BuildingPlanOps.Furniture(q, x)?.model?.style ?? 0, (q, x, v) => { var f = BuildingPlanOps.Furniture(q, x); if (f?.model != null) f.model.style = v; }),
                        More((m, b, x) =>
                        {
                            m.AddItem(new GUIContent("Mirror Copy"), false, () => PlanFurnitureRules.Duplicate(b, x, mirrored: true));
                            Arrays(m, b, x, ArrayType.Linear, ArrayType.Grid, ArrayType.Mirror, ArrayType.Path);
                        }),
                    };
                case PartKind.Roof:
                    return new List<Item>
                    {
                        Choice("Type", "The roof's shape.", Enum.GetNames(typeof(RoofType)), (q, x) => (int)(BuildingPlanOps.Roof(q, x)?.type ?? 0), (q, x, v) => { var o = BuildingPlanOps.Roof(q, x); if (o != null) o.type = (RoofType)Enum.GetValues(typeof(RoofType)).GetValue(v); }),
                        Number("Pitch", "The roof's slope (degrees).", (q, x) => BuildingPlanOps.Roof(q, x)?.pitch ?? 0f, (q, x, v) => { var o = BuildingPlanOps.Roof(q, x); if (o != null) o.pitch = Mathf.Clamp(v, 5f, 70f); }, 5f),
                        Number("Overhang", "How far it reaches past the walls (metres).", (q, x) => BuildingPlanOps.Roof(q, x)?.overhang ?? 0f, (q, x, v) => { var o = BuildingPlanOps.Roof(q, x); if (o != null) o.overhang = v; }, 0f),
                        Button("Material", "Paint it: the library's materials.", (_, __) => Window(BasicBuilderWindow.Tool.Materials)),
                        More(null),
                    };
            }
            return null;
        }


        // ------------------------------------------------------------------ where it stands: over the part

        static float Elevation(BuildingPlan p, PartId level)
        {
            int i = p.levels.FindIndex(l => l.id == level);
            return i >= 0 ? p.levels[i].elevation : 0f;
        }

        /// <summary>The part's corners in the world (its screen extent is what the toolbar keeps off).</summary>
        internal static bool Points(BuildingData d, PlanPart part, List<Vector3> into)
        {
            var p = d.Plan;
            var t = d.transform;
            void Add(Vector2 at, float y) => into.Add(t.TransformPoint(new Vector3(at.x, y, at.y)));
            switch (part.kind)
            {
                case PartKind.Edge:
                case PartKind.Wall:
                {
                    var w = p.walls[part.kind == PartKind.Edge ? part.wall : part.index];
                    if (w.corners.Count < 2) return false;
                    float y0 = Elevation(p, w.level) + w.baseOffset, y1 = y0 + w.height;
                    int from = part.kind == PartKind.Edge ? part.index : 0, to = part.kind == PartKind.Edge ? part.index + 1 : w.EdgeCount;
                    for (int k = from; k <= to; k++)
                    {
                        var c = w.corners[k % w.corners.Count].position;
                        Add(c, y0); Add(c, y1);
                    }
                    return true;
                }
                case PartKind.Opening:
                {
                    var o = p.openings[part.index];
                    var w = BuildingPlanOps.Wall(p, o.wall);
                    int k = w != null ? BuildingPlanOps.EdgeStart(w, o.edge) : -1;
                    if (k < 0) return false;
                    var a = w.corners[k].position;
                    var dir = (w.corners[(k + 1) % w.corners.Count].position - a).normalized;
                    float y0 = Elevation(p, w.level) + o.bottom - 0.3f; // its width's label under it too (M10.3)
                    foreach (float s in new[] { -0.5f, 0.5f })
                    {
                        var at = a + dir * (o.along + s * (o.width + 0.5f));
                        Add(at, y0); Add(at, y0 + o.height + 0.3f);
                    }
                    return true;
                }
                case PartKind.Furniture:
                {
                    var f = p.furniture[part.index];
                    var m = t.localToWorldMatrix * PlanFurnitureDraw.Pose(p, f);
                    var size = f.source == FurnitureSource.Generated && f.model != null ? f.model.size : Vector3.one;
                    float r = Mathf.Max(size.x, size.z) * 0.5f + 0.2f; // its turning ring too
                    foreach (float x in new[] { -r, r }) foreach (float z in new[] { -r, r }) foreach (float y in new[] { 0f, size.y })
                        into.Add(m.MultiplyPoint3x4(new Vector3(x, y, z)));
                    return true;
                }
                case PartKind.Roof:
                {
                    var r = p.roofs[part.index];
                    var corners = r.corners;
                    if (corners.Count == 0 && BuildingPlanOps.Wall(p, r.follow) is PlanWall fw) corners = fw.corners;
                    if (corners.Count == 0) return false;
                    int li = p.levels.FindIndex(l => l.id == r.level);
                    float top = li >= 0 ? p.levels[li].elevation + PlanGeometry.ClearHeight(p, p.levels[li]) : 3f;
                    foreach (var c in corners) { Add(c.position, top); Add(c.position, top + 3f); }
                    return true;
                }
            }
            return false;
        }

        internal static bool Anchor(BuildingData d, PlanPart part, out Vector3 world)
        {
            var p = d.Plan;
            Vector3 local;
            world = default;
            switch (part.kind)
            {
                case PartKind.Edge:
                case PartKind.Wall:
                {
                    var w = p.walls[part.kind == PartKind.Edge ? part.wall : part.index];
                    if (w.corners.Count < 2) return false;
                    int k = part.kind == PartKind.Edge ? part.index : 0;
                    var a = w.corners[k].position;
                    var b = w.corners[(k + 1) % w.corners.Count].position;
                    var m = (a + b) * 0.5f;
                    local = new Vector3(m.x, Elevation(p, w.level) + w.height, m.y);
                    break;
                }
                case PartKind.Opening:
                {
                    var o = p.openings[part.index];
                    var w = BuildingPlanOps.Wall(p, o.wall);
                    int k = w != null ? BuildingPlanOps.EdgeStart(w, o.edge) : -1;
                    if (k < 0) return false;
                    var a = w.corners[k].position;
                    var b = w.corners[(k + 1) % w.corners.Count].position;
                    var at = a + (b - a).normalized * o.along;
                    local = new Vector3(at.x, Elevation(p, w.level) + o.bottom + o.height, at.y);
                    break;
                }
                case PartKind.Furniture:
                {
                    var f = p.furniture[part.index];
                    var pose = PlanFurnitureDraw.Pose(p, f);
                    local = (Vector3)pose.GetColumn(3) + Vector3.up * (f.source == FurnitureSource.Generated && f.model != null ? f.model.size.y : 1f);
                    break;
                }
                case PartKind.Roof:
                {
                    var r = p.roofs[part.index];
                    var corners = r.corners;
                    if (corners.Count == 0 && BuildingPlanOps.Wall(p, r.follow) is PlanWall fw) corners = fw.corners;
                    if (corners.Count == 0) return false;
                    var c = Vector2.zero;
                    foreach (var x in corners) c += x.position;
                    c /= corners.Count;
                    int li = p.levels.FindIndex(l => l.id == r.level);
                    float top = li >= 0 ? p.levels[li].elevation + PlanGeometry.ClearHeight(p, p.levels[li]) : 3f;
                    local = new Vector3(c.x, top + 1.5f, c.y);
                    break;
                }
                default:
                    return false;
            }
            world = d.transform.TransformPoint(local);
            return true;
        }
    }
}
