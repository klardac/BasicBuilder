using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Wall-only Scene view handles on top of <see cref="PlanHandles"/>: a "+" beside the selected corner that drags
    /// out a new side (an end corner: the wall grows; any other corner: a new wall starts there and joins it), and
    /// a corner button in the middle of every side (one click: a corner there, ready for its "+", e.g. for a T).
    /// </summary>
    internal static class WallHandles
    {
        static readonly Color Plus = new Color(0.3f, 0.85f, 0.45f, 1f);
        static readonly int PlusHint = "BasicBuilder.WallPlus".GetHashCode();

        // the side being dragged out: the wall that grows (this one or a new one) and its moving corner
        static BuilderWall dragWall;
        static int dragIndex = -1;
        static int dragControl;

        public static bool Draw(BuilderWall w, Color color)
        {
            var pts = w.points;
            int n = pts.Count;
            if (n < 2) return false;
            bool loop = w.closed && n >= 3;
            float y = w.baseOffset;
            var e = Event.current;
            bool snap = !e.control;
            float grid = BuilderSettings.instance.SafeGrid;
            bool changed = false;

            using (new Handles.DrawingScope(color, w.transform.localToWorldMatrix))
            {
                // a corner button beside the middle of every side
                int edges = loop ? n : n - 1;
                for (int i = 0; i < edges; i++)
                {
                    Vector2 a = pts[i].position, b = pts[(i + 1) % n].position;
                    if ((b - a).sqrMagnitude < 1e-6f) continue;
                    Vector2 mid = (a + b) * 0.5f, side = new Vector2(-(b - a).y, (b - a).x).normalized;
                    Vector3 m = P(mid, y);
                    float size = HandleUtility.GetHandleSize(m);
                    Vector3 pos = m + new Vector3(side.x, 0f, side.y) * size * 0.22f;
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    if (e.type == EventType.Repaint && HandleUtility.nearestControl == id && GUIUtility.hotControl == 0)
                        Handles.Label(pos, "  click: a corner here (then drag its + for a new side)", EditorStyles.whiteMiniLabel);
                    if (Button(id, pos, size * 0.045f, new Color(1f, 0.55f, 0.15f, 1f), false))
                    {
                        Undo.RecordObject(w, "Add Corner");
                        pts.Insert(i + 1, new PlanPoint(mid, 0f, BuilderSettings.instance.cornerSegments));
                        PlanHandles.Select(w, i + 1);
                        return true;
                    }
                }

                // a "+" beside the selected corner: drag it out
                int sel = PlanHandles.Selected(w);
                bool dragging = dragWall != null && GUIUtility.hotControl != 0 && GUIUtility.hotControl == dragControl;
                if (!dragging && (sel < 0 || sel >= n)) return changed;
                Vector2 c = dragging ? Vector2.zero : pts[sel].position;
                bool end = !loop && (sel == 0 || sel == n - 1);
                Vector2 outward = Outward(pts, sel, loop);
                {
                    // its own hint: the id stays the same while corners are added during the drag
                    int id = GUIUtility.GetControlID(PlusHint, FocusType.Passive);
                    Vector3 corner = P(c, y);
                    float size = HandleUtility.GetHandleSize(corner);
                    Vector3 handle = dragging && dragWall == w ? P(pts[dragIndex].position, y)
                        : dragging ? w.transform.InverseTransformPoint(dragWall.transform.TransformPoint(P(dragWall.points[dragIndex].position, dragWall.baseOffset)))
                        : corner + new Vector3(outward.x, 0f, outward.y) * size * 0.3f;
                    if (e.type == EventType.Repaint && HandleUtility.nearestControl == id && GUIUtility.hotControl == 0)
                        Handles.Label(handle, end ? "  drag: a new side" : "  drag: a new wall from this corner", EditorStyles.whiteMiniLabel);
                    EditorGUI.BeginChangeCheck();
                    Vector3 np = Handles.Slider2D(id, handle, Vector3.up, Vector3.right, Vector3.forward, size * 0.06f,
                        (cid, p, r, s, t) => PlusCap(cid, p, s, Plus, t), Vector2.zero);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Vector2 to = Snap(new Vector2(np.x, np.z), snap, grid);
                        if (dragWall == null || dragControl != id)
                        {
                            dragControl = id;
                            if (end)
                            {
                                Undo.RecordObject(w, "Extend Wall");
                                int at = sel == 0 ? 0 : n;
                                pts.Insert(at, new PlanPoint(to, 0f, BuilderSettings.instance.cornerSegments));
                                dragWall = w; dragIndex = at;
                                PlanHandles.Select(w, -1);
                            }
                            else
                            {
                                dragWall = Branch(w, c, to);
                                dragIndex = 1;
                            }
                            changed = dragWall == w;
                        }
                        else if (dragWall == w)
                        {
                            Undo.RecordObject(w, "Extend Wall");
                            var pp = pts[dragIndex]; pp.position = to; pts[dragIndex] = pp;
                            changed = true;
                        }
                        else
                        {
                            Vector3 world = w.transform.TransformPoint(P(to, y));
                            Vector3 local = dragWall.transform.InverseTransformPoint(world);
                            Undo.RecordObject(dragWall, "New Wall");
                            var pp = dragWall.points[1]; pp.position = new Vector2(local.x, local.z); dragWall.points[1] = pp;
                            BuilderSystem.Refresh(dragWall);
                        }
                    }
                }
            }
            // the drag ended: carry on with the new wall, its new corner selected
            if (dragWall != null && GUIUtility.hotControl == 0)
            {
                var grown = dragWall;
                int idx = dragIndex;
                dragWall = null; dragIndex = -1; dragControl = 0;
                if (grown != w) Selection.activeGameObject = grown.gameObject;
                PlanHandles.Select(grown, idx);
            }
            return changed;
        }

        /// <summary>The way a new side leaves corner i: straight on at an end, else away from the inner angle.</summary>
        internal static Vector2 Outward(List<PlanPoint> pts, int i, bool loop)
        {
            int n = pts.Count;
            if (i < 0 || i >= n) return Vector2.right;
            if (!loop && i == 0) return (pts[0].position - pts[1].position).normalized;
            if (!loop && i == n - 1) return (pts[n - 1].position - pts[n - 2].position).normalized;
            Vector2 c = pts[i].position;
            Vector2 dIn = (c - pts[(i - 1 + n) % n].position).normalized, dOut = (pts[(i + 1) % n].position - c).normalized;
            Vector2 o = dIn - dOut;
            // a straight corner (one added in the middle of a side): square to the side
            if (o.sqrMagnitude < 1e-4f) o = new Vector2(dOut.y, -dOut.x);
            return o.normalized;
        }

        /// <summary>A new wall from corner <paramref name="from"/> of <paramref name="w"/> to <paramref name="to"/> (both in
        /// w's plan), on the same level, with w's thickness, height and materials. It joins w on its own.</summary>
        internal static BuilderWall Branch(BuilderWall w, Vector2 from, Vector2 to)
        {
            var nw = PartOps.CreateWall(new[] { new PlanPoint(from), new PlanPoint(to) }, false, w.transform.parent, w.thickness, "Wall");
            Undo.RecordObject(nw, "New Wall");
            nw.transform.localPosition = w.transform.localPosition;
            nw.transform.localRotation = w.transform.localRotation;
            nw.transform.localScale = w.transform.localScale;
            nw.alignment = WallAlignment.Center;
            nw.autoHeight = w.autoHeight; nw.height = w.height; nw.baseOffset = w.baseOffset;
            nw.frontMaterial = w.frontMaterial; nw.backMaterial = w.backMaterial;
            nw.edgeMaterial = w.edgeMaterial; nw.jambMaterial = w.jambMaterial;
            nw.colliderType = w.colliderType;
            BuilderSystem.Refresh(nw, true);
            return nw;
        }

        /// <summary>A round button drawn on top of the scene. Returns true on click.</summary>
        static bool Button(int id, Vector3 pos, float size, Color color, bool plus)
        {
            var e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.Layout:
                    HandleUtility.AddControl(id, HandleUtility.DistanceToCircle(pos, size * 1.4f));
                    break;
                case EventType.MouseDown:
                    if (e.button == 0 && HandleUtility.nearestControl == id && !e.alt) { GUIUtility.hotControl = id; e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id && e.button == 0)
                    {
                        GUIUtility.hotControl = 0; e.Use();
                        return HandleUtility.nearestControl == id;
                    }
                    break;
                case EventType.Repaint:
                    Disc(pos, size, HandleUtility.nearestControl == id ? Color.Lerp(color, Color.white, 0.35f) : color, plus);
                    break;
            }
            return false;
        }

        static void PlusCap(int id, Vector3 pos, float size, Color color, EventType type)
        {
            if (type == EventType.Layout) HandleUtility.AddControl(id, HandleUtility.DistanceToCircle(pos, size * 1.4f));
            else if (type == EventType.Repaint)
                Disc(pos, size, HandleUtility.nearestControl == id || GUIUtility.hotControl == id ? Color.Lerp(color, Color.white, 0.35f) : color, true);
        }

        /// <summary>A disc facing the camera, a white "+" (or a dot) on it.</summary>
        static void Disc(Vector3 pos, float size, Color color, bool plus)
        {
            var cam = Camera.current;
            Vector3 n = cam != null ? Handles.inverseMatrix.MultiplyVector(cam.transform.forward) : Vector3.up;
            Vector3 r = cam != null ? Handles.inverseMatrix.MultiplyVector(cam.transform.right).normalized : Vector3.right;
            Vector3 u = cam != null ? Handles.inverseMatrix.MultiplyVector(cam.transform.up).normalized : Vector3.forward;
            var old = Handles.color;
            Handles.color = color;
            Handles.DrawSolidDisc(pos, n, size);
            Handles.color = Color.white;
            if (plus)
            {
                Handles.DrawAAPolyLine(3f, pos - r * size * 0.6f, pos + r * size * 0.6f);
                Handles.DrawAAPolyLine(3f, pos - u * size * 0.6f, pos + u * size * 0.6f);
            }
            else
            {
                // a corner mark: an L
                Handles.DrawAAPolyLine(3f, pos - r * size * 0.45f + u * size * 0.45f, pos - r * size * 0.45f - u * size * 0.45f, pos + r * size * 0.45f - u * size * 0.45f);
            }
            Handles.color = old;
        }

        static float Snap(float v, bool snap, float step) => snap ? Mathf.Round(v / step) * step : v;
        static Vector2 Snap(Vector2 p, bool snap, float step) => new Vector2(Snap(p.x, snap, step), Snap(p.y, snap, step));
        static Vector3 P(Vector2 p, float y) => new Vector3(p.x, y, p.y);
    }
}
