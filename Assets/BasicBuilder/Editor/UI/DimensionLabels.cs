using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.3: the selected part's sizes as labels in the Scene view that can be typed into: a wall face's length, an opening's
    /// width and height. Click one, type 4.5, 4,5, 450cm, 4500mm, +0.5 or -20cm, Enter applies it (one Undo step), Esc keeps
    /// it as it was. A wall's length moves its end corner along the face, as dragging that corner would (what joins it follows).
    /// </summary>
    [InitializeOnLoad]
    internal static class DimensionLabels
    {
        internal enum Size { WallLength, Width, Height }

        internal struct Label
        {
            public Size size;
            public Vector3 world;
            public float value;
        }

        static readonly Dictionary<SceneView, List<Rect>> shown = new Dictionary<SceneView, List<Rect>>();
        static Size? editing;
        static PartId editingPart;
        static string text = "";

        // M10.7: each label's rect and what a click on it edits (as last drawn); typed, not yet changed since the click; Enter pressed
        static readonly Dictionary<SceneView, List<(Rect r, Size size, string text)>> clickable = new Dictionary<SceneView, List<(Rect, Size, string)>>();
        static bool fresh, commit;

        static DimensionLabels()
        {
            SceneView.duringSceneGui += OnGUI;
            SceneView.beforeSceneGui += Before;
        }

        // M10.7: in a real Scene view the label's mouse-down never reached its button in duringSceneGui, and the Scene view
        // dropped the text field's keyboard focus on every pass: the click and the keys are taken here, before the view's own.
        static void Before(SceneView view)
        {
            var e = Event.current;
            // M10.9: Ctrl+A while typing selects the typed size (the next key replaces it), not every object in the scene
            if (editing != null && (e.type == EventType.ValidateCommand || e.type == EventType.ExecuteCommand) && e.commandName == "SelectAll") { fresh = true; e.Use(); return; }
            if (editing != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.A && (e.control || e.command)) { fresh = true; e.Use(); return; }
            if (e.type == EventType.KeyDown && editing != null) { if (Key(e)) { e.Use(); view.Repaint(); } return; }
            if (e.type != EventType.MouseDown || e.button != 0 || e.alt || !clickable.TryGetValue(view, out var list)) return;
            foreach (var c in list)
            {
                if (!c.r.Contains(e.mousePosition) || !DirectEdit.SelectedPart(out _, out var id)) continue;
                Begin(c.size, id, c.text);
                e.Use();
                view.Repaint();
                return;
            }
            if (editing != null && !Over(view, e.mousePosition)) End(); // a click elsewhere: the size kept
        }

        internal static void Begin(Size size, PartId part, string shown)
        {
            editing = size; editingPart = part; text = shown; fresh = true; commit = false;
            EditorGUIUtility.editingTextField = true; // the Scene view's single-key shortcuts leave the typing alone
        }

        static void End() { editing = null; commit = false; EditorGUIUtility.editingTextField = false; }

        internal static string Typing => editing == null ? null : text;

        static string Editable(string shown) => shown.Replace(" m", "").Replace(" cm", "cm");

        /// <summary>A key while a size is typed: true when it was the field's. The first character replaces the size shown
        /// (as a field whose text is all selected); Backspace takes one off; Enter applies it; Esc keeps the size.</summary>
        internal static bool Key(Event e)
        {
            if (editing == null) return false;
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { commit = true; return true; }
            if (e.keyCode == KeyCode.Escape) { End(); return true; }
            if (e.keyCode == KeyCode.Backspace) { text = fresh ? "" : text.Length > 0 ? text.Substring(0, text.Length - 1) : ""; fresh = false; return true; }
            char c = e.character;
            if (c == '\0' || char.IsControl(c) || e.control || e.command) return false;
            if (!char.IsLetterOrDigit(c) && ".,+- ".IndexOf(c) < 0) return false;
            text = (fresh ? "" : text) + c; fresh = false;
            return true;
        }

        /// <summary>Whether a point of the view is on a label (the building's own picking leaves it alone).</summary>
        internal static bool Over(SceneView view, Vector2 mouse)
        {
            if (!shown.TryGetValue(view, out var list)) return false;
            foreach (var r in list) if (r.Contains(mouse)) return true;
            return false;
        }

        /// <summary>
        /// A typed length in metres: 4.5 or 4,5 (metres, or centimetres when the project shows centimetres), 450cm, 4500mm,
        /// 4.5m; with + or - in front, that much more or less than <paramref name="now"/>.
        /// </summary>
        internal static bool Parse(string typed, float now, out float metres)
        {
            metres = now;
            if (string.IsNullOrWhiteSpace(typed)) return false;
            string s = typed.Trim().ToLowerInvariant().Replace(" ", "").Replace(',', '.');
            int sign = 0;
            if (s.StartsWith("+")) { sign = 1; s = s.Substring(1); }
            else if (s.StartsWith("-")) { sign = -1; s = s.Substring(1); }
            float scale = BuilderSettings.instance.centimetres ? 0.01f : 1f;
            if (s.EndsWith("mm")) { scale = 0.001f; s = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("cm")) { scale = 0.01f; s = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("m")) { scale = 1f; s = s.Substring(0, s.Length - 1); }
            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || float.IsNaN(v) || float.IsInfinity(v) || v < 0f) return false;
            v *= scale;
            metres = sign == 0 ? v : now + sign * v;
            return metres > 0f;
        }

        /// <summary>The selected part's labels (its sizes, where they are drawn).</summary>
        internal static List<Label> Of(BuildingData d, PartId id, PlanPart part)
        {
            var list = new List<Label>();
            var p = d.Plan;
            var t = d.transform;
            switch (part.kind)
            {
                case PartKind.Edge:
                {
                    var w = p.walls[part.wall];
                    int k = part.index;
                    if (k >= w.EdgeCount) break;
                    var a = w.corners[k].position;
                    var b = w.corners[(k + 1) % w.corners.Count].position;
                    float y = Elevation(p, w.level) + w.baseOffset + 0.25f;
                    var mid = (a + b) * 0.5f;
                    list.Add(new Label { size = Size.WallLength, world = t.TransformPoint(new Vector3(mid.x, y, mid.y)), value = Vector2.Distance(a, b) });
                    break;
                }
                case PartKind.Opening:
                {
                    var o = p.openings[part.index];
                    var w = BuildingPlanOps.Wall(p, o.wall);
                    int k = w != null ? BuildingPlanOps.EdgeStart(w, o.edge) : -1;
                    if (k < 0) break;
                    var a = w.corners[k].position;
                    var dir = (w.corners[(k + 1) % w.corners.Count].position - a).normalized;
                    float y0 = Elevation(p, w.level) + o.bottom;
                    var at = a + dir * o.along;
                    var side = a + dir * (o.along + o.width * 0.5f + 0.4f);
                    list.Add(new Label { size = Size.Width, world = t.TransformPoint(new Vector3(at.x, y0 - 0.3f, at.y)), value = o.width });
                    list.Add(new Label { size = Size.Height, world = t.TransformPoint(new Vector3(side.x, y0 + o.height * 0.5f, side.y)), value = o.height });
                    break;
                }
            }
            return list;
        }

        static float Elevation(BuildingPlan p, PartId level)
        {
            int i = p.levels.FindIndex(l => l.id == level);
            return i >= 0 ? p.levels[i].elevation : 0f;
        }

        /// <summary>Why the last <see cref="Apply"/> was refused (shown in the Scene view).</summary>
        internal static string Refused;

        /// <summary>Sets a size of the selected part: one Undo step. False when it cannot be (too small, no such part).</summary>
        internal static bool Apply(BuildingData d, PartId id, Size size, float metres)
        {
            if (d == null || !d.TryFind(id, out var part) || metres <= 0f) return false;
            var p = d.Plan;
            switch (size)
            {
                case Size.WallLength:
                {
                    if (part.kind != PartKind.Edge) return false;
                    var w = p.walls[part.wall];
                    int k = part.index;
                    var a = w.corners[k].position;
                    var b = w.corners[(k + 1) % w.corners.Count].position;
                    float len = Vector2.Distance(a, b);
                    if (len < 1e-4f || metres < 0.05f) return false;
                    // the end corner dragged along the face: what joins it follows, as in the Scene view
                    var drag = new PlanDrag(d, new PlanTarget { kind = DragKind.Corner, wall = part.wall, edge = -1, corner = (k + 1) % w.corners.Count, opening = -1, floor = -1, floorHole = -1, roof = -1, local = Vector3.zero });
                    drag.Move((b - a) / len * (metres - len), false);
                    // only as typed: a drag stops where something no longer fits, a typed size is all or nothing
                    var pw = drag.preview.walls[part.wall];
                    float got = Vector2.Distance(pw.corners[k].position, pw.corners[(k + 1) % pw.corners.Count].position);
                    if (Mathf.Abs(got - metres) > 1e-3f) { drag.Cancel(); Refused = $"The wall can be {Units.Length(got)} at most that way: what joins it would no longer fit."; return false; }
                    return drag.Commit("Wall Length");
                }
                case Size.Width:
                case Size.Height:
                {
                    if (part.kind != PartKind.Opening) return false;
                    int i = part.index;
                    var o = p.openings[i];
                    if (metres < PlanDrag.MinOpening * 0.5f) return false;
                    return PlanFields.Commit(d, size == Size.Width ? "Opening Width" : "Opening Height", q =>
                    {
                        var x = q.openings[i];
                        if (size == Size.Width) x.width = metres; else x.height = metres;
                        q.openings[i] = x;
                    });
                }
            }
            return false;
        }

        static readonly List<Rect> taken = new List<Rect>();

        /// <summary>
        /// M10.6: a label's place off <paramref name="taken"/> (handles, the toolbar, the other labels): where it is, else moved
        /// below, above, right or left, a step further each round; where it is when nothing is free.
        /// </summary>
        internal static Rect Clear(Rect r, List<Rect> taken)
        {
            bool Hit(Rect t) { foreach (var x in taken) if (t.Overlaps(x)) return true; return false; }
            if (!Hit(r)) return r;
            for (int k = 1; k <= 3; k++)
                foreach (var o in new[] { new Vector2(0f, 24f), new Vector2(0f, -24f), new Vector2(r.width + 6f, 0f), new Vector2(-r.width - 6f, 0f) })
                {
                    var t = new Rect(r.position + o * k, r.size);
                    if (!Hit(t)) return t;
                }
            return r;
        }

        static void OnGUI(SceneView view)
        {
            var e = Event.current;
            if (e.type == EventType.Layout) { shown.Remove(view); clickable.Remove(view); }
            if (EditorApplication.isPlayingOrWillChangePlaymode || DirectEdit.Busy || Tools.current == Tool.Custom) { if (editing != null) End(); return; }
            if (!DirectEdit.SelectedPart(out var d, out var id) || d == null || !d.Usable || !d.TryFind(id, out var part)) { if (editing != null) End(); return; }
            if (editing != null && editingPart != id) End();
            var labels = Of(d, id, part);
            if (labels.Count == 0) return;
            Handles.BeginGUI();
            var rects = new List<Rect>();
            var clicks = new List<(Rect, Size, string)>();
            var cam = view.camera.transform;
            // M10.6: what a label keeps off: the part's handles and each other (a small part's labels and handles apart)
            taken.Clear();
            foreach (var h in SmartHandles.Of(d, part))
            {
                var w = d.transform.TransformPoint(h.at);
                if (Vector3.Dot(w - cam.position, cam.forward) <= 0f) continue;
                var hg = HandleUtility.WorldToGUIPoint(w);
                taken.Add(new Rect(hg.x - 10f, hg.y - 10f, 20f, 20f));
            }
            if (ContextToolbar.Shown(view, out var bar)) taken.Add(bar);
            foreach (var l in labels)
            {
                if (Vector3.Dot(l.world - cam.position, cam.forward) <= 0f) continue;
                var g = HandleUtility.WorldToGUIPoint(l.world);
                bool mine = editing == l.size;
                string shownText = Units.Length(l.value);
                var r = Clear(new Rect(g.x - 34f, g.y - 10f, 68f, 20f), taken);
                taken.Add(r);
                rects.Add(r);
                if (!mine) clicks.Add((r, l.size, Editable(shownText)));
                if (mine)
                {
                    if (commit)
                    {
                        if (Parse(text, l.value, out float v)) { Refused = null; if (!Apply(d, id, l.size, v) && Refused != null) view.ShowNotification(new GUIContent(Refused), 3); }
                        else view.ShowNotification(new GUIContent($"\"{text}\" is no length: type 4.5, 450cm, 4500mm or +0.5"), 2.5);
                        End();
                        continue;
                    }
                    if (e.type == EventType.Repaint)
                    {
                        // the shown size selected until the first key, then a caret after the typed text
                        var style = EditorStyles.textField;
                        if (fresh) { var was = GUI.color; GUI.color = new Color(0.55f, 0.75f, 1f); style.Draw(r, new GUIContent(text), false, false, true, true); GUI.color = was; }
                        else style.Draw(r, new GUIContent(text + "|"), false, false, true, true);
                    }
                }
                else if (GUI.Button(r, new GUIContent(shownText, "Click to type a size: 4.5, 450cm, 4500mm, +0.5 or -20cm; Enter applies it, Esc keeps it."), EditorStyles.miniButton))
                {
                    Begin(l.size, id, Editable(shownText));
                }
            }
            shown[view] = rects;
            clickable[view] = clicks;
            Handles.EndGUI();
        }
    }
}
