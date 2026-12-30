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
            var items = Items(d, id, part);
            if (items == null || !Anchor(d, part, out var world)) return;

            float width = 8f;
            foreach (var it in items) width += it.width + 2f;
            const float height = 26f;
            Handles.BeginGUI();
            Vector2 at = HandleUtility.WorldToGUIPoint(world);
            var r = new Rect(at.x - width * 0.5f, at.y - height - 36f, width, height);
            // inside the view (its own toolbar at the top)
            float w = view.position.width, h = view.position.height - 22f;
            r.x = Mathf.Clamp(r.x, 4f, Mathf.Max(4f, w - width - 4f));
            r.y = Mathf.Clamp(r.y, 4f, Mathf.Max(4f, h - height - 4f));
            shown[view] = r;

            int control = GUIUtility.GetControlID(Hint, FocusType.Passive);
            if (e.type == EventType.Layout && r.Contains(e.mousePosition)) HandleUtility.AddDefaultControl(control);
            GUI.Box(r, GUIContent.none, EditorStyles.helpBox);
            GUILayout.BeginArea(new Rect(r.x + 4f, r.y + 3f, r.width - 8f, r.height - 6f));
            using (new EditorGUILayout.HorizontalScope())
                foreach (var it in items) it.draw(d, id);
            GUILayout.EndArea();
            // a press on the toolbar's back is the toolbar's (not a pick of what is behind it)
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) e.Use();
            Handles.EndGUI();
        }

        // ------------------------------------------------------------------ the items of a kind of part

        // a mini button's width for its text (no GUI styles outside OnGUI)
        static float Wide(string text) => Mathf.Max(26f, text.Length * 7.5f + 16f);

        internal struct Item
        {
            public float width;
            public Action<BuildingData, PartId> draw;
        }

        static Item Number(string label, string tip, Func<BuildingPlan, PartId, float> get, Action<BuildingPlan, PartId, float> set, float min = 0.01f) => new Item
        {
            width = 104f,
            draw = (d, id) =>
            {
                GUILayout.Label(new GUIContent(label, tip), EditorStyles.miniLabel, GUILayout.Width(44f));
                float was = get(d.Plan, id);
                float now = EditorGUILayout.DelayedFloatField(was, EditorStyles.miniTextField, GUILayout.Width(46f));
                if (!Mathf.Approximately(now, was)) PlanFields.Commit(d, label, q => set(q, id, Mathf.Max(min, now)));
            },
        };

        static Item Button(string text, string tip, Action<BuildingData, PartId> run, float width = 0f) => new Item
        {
            width = width > 0f ? width : Wide(text),
            draw = (d, id) => { if (GUILayout.Button(new GUIContent(text, tip), EditorStyles.miniButton)) run(d, id); },
        };

        static Item Toggle(string text, string tip, Func<BuildingPlan, PartId, bool> get, Action<BuildingPlan, PartId, bool> set) => new Item
        {
            width = Wide(text),
            draw = (d, id) =>
            {
                bool was = get(d.Plan, id);
                bool now = GUILayout.Toggle(was, new GUIContent(text, tip), EditorStyles.miniButton);
                if (now != was) PlanFields.Commit(d, text, q => set(q, id, now));
            },
        };

        static readonly Item More = Button("⋯", "Every setting of the part, in the Inspector.", (d, id) => EditorApplication.ExecuteMenuItem("Window/General/Inspector"), 26f);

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

        internal static List<Item> Items(BuildingData d, PartId id, PlanPart part)
        {
            var p = d.Plan;
            switch (part.kind)
            {
                case PartKind.Wall:
                case PartKind.Edge:
                    return new List<Item>
                    {
                        Number("Thick", "The wall's thickness (metres).", (q, i) => WallOf(q, i)?.thickness ?? 0f, (q, i, v) => { var w = WallOf(q, i); if (w != null) w.thickness = v; }),
                        Number("Height", "The wall's height (metres; its level's height when Auto Height is on).", (q, i) => WallOf(q, i)?.height ?? 0f, (q, i, v) => { var w = WallOf(q, i); if (w != null) { w.height = v; w.autoHeight = false; } }, 0.05f),
                        Button("Material", "Paint it: the library's materials.", (_, __) => Window(BasicBuilderWindow.Tool.Materials)),
                        Button("+Door", "Click the wall to add a door.", (_, __) => PlaceOpeningsTool.Activate()),
                        Button("+Window", "Click the wall to add a window.", (_, __) => PlaceOpeningsTool.Activate()),
                        More,
                    };
                case PartKind.Opening:
                {
                    int i = OpeningAt(p, id);
                    if (i < 0) return null;
                    var list = new List<Item>
                    {
                        Number("Width", "The opening's width (metres).", (q, x) => q.openings[OpeningAt(q, x)].width, (q, x, v) => Opening(q, x, o => { o.width = v; return o; }), 0.05f),
                        Number("Height", "The opening's height (metres).", (q, x) => q.openings[OpeningAt(q, x)].height, (q, x, v) => Opening(q, x, o => { o.height = v; return o; }), 0.05f),
                    };
                    if (p.openings[i].kind == OpeningKind.Door)
                    {
                        list.Add(Toggle("Swing Out", "The leaf opens outwards.", (q, x) => q.openings[OpeningAt(q, x)].model.swingsOut, (q, x, v) => Opening(q, x, o => { o.model.swingsOut = v; return o; })));
                        list.Add(Toggle("Open", "The door starts open in Play Mode.", (q, x) => q.openings[OpeningAt(q, x)].model.startOpen, (q, x, v) => Opening(q, x, o => { o.model.startOpen = v; return o; })));
                    }
                    else
                    {
                        list.Add(Number("Sill", "From the floor to the window's bottom (metres).", (q, x) => q.openings[OpeningAt(q, x)].bottom, (q, x, v) => Opening(q, x, o => { o.bottom = v; return o; }), 0f));
                        list.Add(Toggle("Arch", "A round top.", (q, x) => q.openings[OpeningAt(q, x)].shape == OpeningShape.Arch, (q, x, v) => Opening(q, x, o => { o.shape = v ? OpeningShape.Arch : OpeningShape.Rectangle; return o; })));
                    }
                    list.Add(Toggle("Flip", "Faces the wall's other side.", (q, x) => q.openings[OpeningAt(q, x)].faceBack, (q, x, v) => Opening(q, x, o => { o.faceBack = v; return o; })));
                    list.Add(Button("Model", "Another window or door: the library's.", (_, __) => Window(BasicBuilderWindow.Tool.Openings)));
                    list.Add(More);
                    return list;
                }
                case PartKind.Furniture:
                    return new List<Item>
                    {
                        Button("Turn", "A quarter turn (or drag its ring; Ctrl: 15° steps).", (b, x) => PlanEdits.Edit(b, "Turn Furniture", q => { var f = BuildingPlanOps.Furniture(q, x); if (f == null) return false; f.rotation = Mathf.Repeat(f.rotation + 90f + 180f, 360f) - 180f; return true; })),
                        Button("Duplicate", "A copy beside it.", (b, x) => PlanFurnitureRules.Duplicate(b, x)),
                        Button("Mirror", "Its left and right swapped.", (b, x) => PlanFurnitureRules.MirrorInPlace(b, x)),
                        Button("Style", "Modern, Classic or Scandinavian.", (b, x) =>
                        {
                            var menu = new GenericMenu();
                            var f = BuildingPlanOps.Furniture(b.Plan, x);
                            string[] styles = { "Modern", "Classic", "Scandinavian" };
                            for (int s = 0; s < styles.Length; s++)
                            {
                                int k = s;
                                menu.AddItem(new GUIContent(styles[s]), f?.model != null && f.model.style == s, () => PlanEdits.Edit(b, "Furniture Style", q => { var g = BuildingPlanOps.Furniture(q, x); if (g?.model == null) return false; g.model.style = k; return true; }));
                            }
                            menu.ShowAsContext();
                        }),
                        More,
                    };
                case PartKind.Roof:
                    return new List<Item>
                    {
                        new Item
                        {
                            width = 84f,
                            draw = (b, x) =>
                            {
                                var roof = BuildingPlanOps.Roof(b.Plan, x);
                                if (roof == null) return;
                                var t = (RoofType)EditorGUILayout.EnumPopup(roof.type, EditorStyles.miniPullDown, GUILayout.Width(80f));
                                if (t != roof.type) PlanFields.Commit(b, "Roof Type", q => { var o = BuildingPlanOps.Roof(q, x); if (o != null) o.type = t; });
                            },
                        },
                        Number("Pitch", "The roof's slope (degrees).", (q, x) => BuildingPlanOps.Roof(q, x)?.pitch ?? 0f, (q, x, v) => { var o = BuildingPlanOps.Roof(q, x); if (o != null) o.pitch = Mathf.Clamp(v, 5f, 70f); }, 5f),
                        Number("Over", "How far it overhangs the walls (metres).", (q, x) => BuildingPlanOps.Roof(q, x)?.overhang ?? 0f, (q, x, v) => { var o = BuildingPlanOps.Roof(q, x); if (o != null) o.overhang = v; }, 0f),
                        Button("Material", "Paint it: the library's materials.", (_, __) => Window(BasicBuilderWindow.Tool.Materials)),
                        More,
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
