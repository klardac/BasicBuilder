using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Scene view handles for a list of plan corners (walls and floors): drag a corner, drag an edge's middle to
    /// move the whole edge, Shift + click an edge's middle to add a corner, click a corner and drag its round
    /// handle to bevel it, Delete removes the selected corner. Moves snap to the grid; hold Ctrl to move freely.
    /// </summary>
    internal static class PlanHandles
    {
        static int selectedOwner;
        static int selectedIndex = -1;

        public static int Selected(Object owner) => owner != null && selectedOwner == Ids.Of(owner) ? selectedIndex : -1;

        public static void Select(Object owner, int index)
        {
            selectedOwner = owner != null ? Ids.Of(owner) : 0;
            selectedIndex = index;
        }

        static float Snap(float v, bool snap, float step) => snap ? Mathf.Round(v / step) * step : v;

        static Vector2 Snap(Vector2 p, bool snap, float step) => new Vector2(Snap(p.x, snap, step), Snap(p.y, snap, step));

        /// <summary>Draws and edits the corners. Returns true when they changed (already recorded for undo).</summary>
        public static bool Draw(Object owner, Transform t, List<PlanPoint> points, bool closed, float y, Color color, int minPoints)
        {
            if (points.Count == 0) return false;
            var e = Event.current;
            bool snap = !BasicBuilderWindow.Free(e);
            float grid = BuilderSettings.instance.SafeGrid;
            bool changed = false;
            int sel = Selected(owner);
            if (sel >= points.Count) sel = -1;
            int n = points.Count;
            bool loop = closed && n >= 3;

            using (new Handles.DrawingScope(color, t.localToWorldMatrix))
            {
                // outline: rounded result and the raw corners
                var nodes = PlanOps.ToNodes(points, loop);
                var line = new List<Vector3>();
                foreach (var nd in nodes) line.Add(new Vector3(nd.p.x, y, nd.p.y));
                if (loop && line.Count > 0) line.Add(line[0]);
                Handles.DrawAAPolyLine(3f, line.ToArray());
                var raw = new List<Vector3>();
                for (int i = 0; i < (loop ? n : n - 1); i++)
                {
                    raw.Add(P(points[i].position, y));
                    raw.Add(P(points[(i + 1) % n].position, y));
                }
                Handles.color = new Color(color.r, color.g, color.b, 0.5f);
                Handles.DrawDottedLines(raw.ToArray(), 3f);

                // corners
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = P(points[i].position, y);
                    float size = HandleUtility.GetHandleSize(p) * 0.07f;
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    Handles.color = i == sel ? Color.yellow : color;
                    EditorGUI.BeginChangeCheck();
                    Vector3 np = Handles.Slider2D(id, p, Vector3.up, Vector3.right, Vector3.forward, size, Handles.CubeHandleCap, Vector2.zero);
                    if (GUIUtility.hotControl == id && sel != i) { Select(owner, i); sel = i; }
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(owner, "Move Corner");
                        var pp = points[i];
                        pp.position = Snap(new Vector2(np.x, np.z), snap, grid);
                        points[i] = pp;
                        changed = true;
                    }
                }

                // edge middles: drag the edge, Shift + click adds a corner
                int edges = loop ? n : n - 1;
                for (int i = 0; i < edges; i++)
                {
                    int j = (i + 1) % n;
                    Vector2 a = points[i].position, b = points[j].position;
                    Vector3 mid = P((a + b) * 0.5f, y);
                    float size = HandleUtility.GetHandleSize(mid) * 0.05f;
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    if (e.type == EventType.MouseDown && e.button == 0 && e.shift && HandleUtility.nearestControl == id)
                    {
                        Undo.RecordObject(owner, "Add Corner");
                        points.Insert(i + 1, new PlanPoint(Snap((a + b) * 0.5f, snap, grid), 0f, BuilderSettings.instance.cornerSegments));
                        Select(owner, i + 1);
                        e.Use();
                        return true;
                    }
                    Handles.color = new Color(1f, 0.55f, 0.15f, 1f);
                    if (e.type == EventType.Repaint && HandleUtility.nearestControl == id && GUIUtility.hotControl == 0)
                        Handles.Label(mid, "  drag: move the side   Shift + click: add a corner", EditorStyles.whiteMiniLabel);
                    EditorGUI.BeginChangeCheck();
                    Vector3 nm = Handles.Slider2D(id, mid, Vector3.up, Vector3.right, Vector3.forward, size, Handles.DotHandleCap, Vector2.zero);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(owner, "Move Edge");
                        Vector2 d = Snap(new Vector2(nm.x - mid.x, nm.z - mid.z), snap, grid);
                        var pa = points[i]; pa.position = a + d; points[i] = pa;
                        var pb = points[j]; pb.position = b + d; points[j] = pb;
                        changed = true;
                    }
                }

                // bevel radius of the selected corner
                if (sel >= 0 && (loop || sel > 0 && sel < n - 1))
                    changed |= RadiusHandle(owner, points, sel, y, snap);

                // edge lengths next to the selected corner: click one to type an exact length
                if (sel >= 0)
                {
                    var m = Handles.matrix;
                    foreach (int k in new[] { sel - 1, sel })
                    {
                        if (!loop && (k < 0 || k >= n - 1)) continue;
                        int a = (k + n) % n, b = (a + 1) % n;
                        float len = (points[b].position - points[a].position).magnitude;
                        Vector2 gui = HandleUtility.WorldToGUIPoint(m.MultiplyPoint3x4(P((points[a].position + points[b].position) * 0.5f, y)));
                        Handles.BeginGUI();
                        var content = new GUIContent(Units.Length(len), "Click to type the length (moves the edge's far corner).");
                        var rect = new Rect(gui, EditorStyles.miniButton.CalcSize(content));
                        // the corner that moves: the one away from the selected corner
                        int move = a == sel ? b : a, keep = a == sel ? a : b;
                        if (GUI.Button(rect, content, EditorStyles.miniButton))
                            PopupWindow.Show(rect, new LengthPopup(owner, points, keep, move, len));
                        Handles.EndGUI();
                    }
                }
            }

            if (sel >= 0 && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) && n > minPoints)
            {
                Undo.RecordObject(owner, "Delete Corner");
                points.RemoveAt(sel);
                Select(owner, -1);
                e.Use();
                return true;
            }
            return changed;
        }

        static bool RadiusHandle(Object owner, List<PlanPoint> points, int i, float y, bool snap)
        {
            int n = points.Count;
            Vector2 c = points[i].position, prev = points[(i - 1 + n) % n].position, next = points[(i + 1) % n].position;
            Vector2 dIn = (c - prev).normalized, dOut = (next - c).normalized;
            Vector2 inward = dOut - dIn;
            if (inward.sqrMagnitude < 1e-6f) return false;
            inward.Normalize();
            float cosD = Mathf.Clamp(Vector2.Dot(dIn, dOut), -1f, 1f);
            float halfInterior = (Mathf.PI - Mathf.Acos(cosD)) * 0.5f;
            float k = 1f / Mathf.Max(1e-3f, Mathf.Sin(halfInterior)) - 1f; // corner to arc middle, per unit radius
            if (k < 1e-4f) return false;
            Vector3 corner = P(c, y);
            float minOffset = HandleUtility.GetHandleSize(corner) * 0.35f;
            float r = points[i].radius;
            Vector3 dir = new Vector3(inward.x, 0f, inward.y);
            Vector3 pos = corner + dir * (r * k + minOffset);
            Handles.color = new Color(0.35f, 0.85f, 1f, 1f);
            Handles.DrawDottedLine(corner, pos, 2f);
            EditorGUI.BeginChangeCheck();
            Vector3 np = Handles.Slider(pos, dir, HandleUtility.GetHandleSize(pos) * 0.07f, Handles.SphereHandleCap, 0f);
            Handles.Label(pos, $"  R {r:0.00}", EditorStyles.whiteMiniLabel);
            if (!EditorGUI.EndChangeCheck()) return false;
            float d = Vector3.Dot(np - corner, dir) - minOffset;
            float nr = Mathf.Max(0f, d / k);
            if (snap) nr = Mathf.Round(nr / 0.05f) * 0.05f;
            Undo.RecordObject(owner, "Bevel Corner");
            var pp = points[i];
            pp.radius = nr;
            if (pp.segments < 1) pp.segments = BuilderSettings.instance.cornerSegments;
            points[i] = pp;
            return true;
        }

        static Vector3 P(Vector2 p, float y) => new Vector3(p.x, y, p.y);
    }

    /// <summary>Types an exact edge length: moves one corner along the edge.</summary>
    internal sealed class LengthPopup : PopupWindowContent
    {
        readonly Object owner;
        readonly List<PlanPoint> points;
        readonly int keep, move;
        float value;
        bool focused;

        public LengthPopup(Object owner, List<PlanPoint> points, int keep, int move, float length)
        {
            this.owner = owner; this.points = points; this.keep = keep; this.move = move;
            value = BuilderSettings.instance.centimetres ? length * 100f : length;
        }

        public override Vector2 GetWindowSize() => new Vector2(200, 48);

        public override void OnGUI(Rect rect)
        {
            bool cm = BuilderSettings.instance.centimetres;
            GUI.SetNextControlName("BBLength");
            value = EditorGUILayout.FloatField(cm ? "Length (cm)" : "Length (m)", value);
            if (!focused) { EditorGUI.FocusTextInControl("BBLength"); focused = true; }
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (GUILayout.Button(new GUIContent("Set", "Apply the value on the left to the selected openings.")) || enter)
            {
                float len = Mathf.Max(0.01f, cm ? value / 100f : value);
                Vector2 a = points[keep].position, b = points[move].position;
                Vector2 dir = (b - a).sqrMagnitude > 1e-10f ? (b - a).normalized : Vector2.right;
                Undo.RecordObject(owner, "Edge Length");
                var p = points[move];
                p.position = a + dir * len;
                points[move] = p;
                EditorUtility.SetDirty(owner);
                BuilderSystem.MarkDirty(owner);
                editorWindow.Close();
            }
        }
    }
}
