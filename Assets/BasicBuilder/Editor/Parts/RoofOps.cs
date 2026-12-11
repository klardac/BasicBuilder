using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Creating roofs. Every change can be undone.</summary>
    internal static class RoofOps
    {
        public static BuilderRoof Create(IList<PlanPoint> points, Transform parent, Vector3 localPosition, string name = "Roof")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Roof");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var r = go.AddComponent<BuilderRoof>();
            var pts = new List<PlanPoint>(points);
            if (PlanOps.Area(pts) < 0) pts.Reverse();
            r.points = pts;
            BuilderSystem.Refresh(r, true);
            return r;
        }

        /// <summary>A roof on top of a closed wall, covering it to its outer face. It follows the wall. A wall that has a
        /// roof keeps it: that one is returned.</summary>
        public static BuilderRoof OnWall(BuilderWall w)
        {
            foreach (var old in StageUtility.GetStageHandle(w.gameObject).FindComponentsOfType<BuilderRoof>())
                if (old.wall == w || old.wall == null && WallUnder(old) == w) return old;
            var outer = Outline(w);
            var r = Create(outer, w.transform.parent, w.transform.localPosition, "Roof");
            r.wall = w;
            if (!RoofMesher.CanSlope(PlanOps.ToNodes(outer, true), r.type)) r.type = RoofType.Flat;
            BuilderSystem.Refresh(r, true);
            return r;
        }

        /// <summary>The corners of a closed wall's outer face, counter-clockwise.</summary>
        static List<PlanPoint> Outline(BuilderWall w)
        {
            float t = w.thickness, centre = PlanOps.CenterOffset(w.alignment, t);
            var a = PlanOps.OffsetLoop(w.points, centre + t * 0.5f);
            var b = PlanOps.OffsetLoop(w.points, centre - t * 0.5f);
            var outer = Mathf.Abs(PlanOps.Area(a)) > Mathf.Abs(PlanOps.Area(b)) ? a : b;
            for (int i = 0; i < outer.Count; i++) { var p = outer[i]; p.radius = 0f; outer[i] = p; }
            if (PlanOps.Area(outer) < 0f) outer.Reverse();
            return outer;
        }

        static bool CanFollow(BuilderWall w) => w != null && w.closed && w.points.Count >= 3 && w.gameObject.activeInHierarchy;

        /// <summary>Puts a roof that follows a wall on that wall: its outline, its top and its thickness.</summary>
        public static void Follow(BuilderRoof r)
        {
            var w = r.wall;
            if (!CanFollow(w)) return;
            var outer = Outline(w);
            if (!r.points.Select(p => p.position).SequenceEqual(outer.Select(p => p.position)) || r.gableThickness != w.thickness)
            {
                r.points = outer;
                r.gableThickness = w.thickness;
                EditorUtility.SetDirty(r);
            }
            Vector3 on = w.transform.TransformPoint(Vector3.up * BuilderSystem.Describe(w).Top);
            if ((r.transform.position - on).sqrMagnitude > 1e-10f || Quaternion.Angle(r.transform.rotation, w.transform.rotation) > 1e-3f)
                r.transform.SetPositionAndRotation(on, w.transform.rotation);
        }

        /// <summary>The closed wall a roof sits on (its middle within a metre of the roof's, its top within half), or null.</summary>
        public static BuilderWall WallUnder(BuilderRoof r)
        {
            Vector3 Middle(Transform t, List<PlanPoint> pts) =>
                t.TransformPoint(new Vector3(pts.Average(p => p.position.x), 0f, pts.Average(p => p.position.y)));
            Vector3 m = Middle(r.transform, r.points);
            BuilderWall best = null;
            float nearest = 1f;
            foreach (var w in StageUtility.GetStageHandle(r.gameObject).FindComponentsOfType<BuilderWall>())
            {
                if (!CanFollow(w)) continue;
                Vector3 d = Middle(w.transform, Outline(w)) + Vector3.up * BuilderSystem.Describe(w).Top - m;
                float flat = new Vector2(d.x, d.z).magnitude;
                if (Mathf.Abs(d.y) < 0.5f && flat < nearest) { nearest = flat; best = w; }
            }
            return best;
        }

        /// <summary>A window in the roof, over a point of its plan (the middle of its largest slope when there is none).</summary>
        public static BuilderRoofWindow AddWindow(BuilderRoof r, Vector2? at = null)
        {
            var w = On<BuilderRoofWindow>(r, "Roof Window", at);
            w.frameMaterial = Library.Mat("Frame Anthracite");
            w.glassMaterial = Library.Mat("Glass");
            BuilderSystem.Refresh(r);
            BuilderSystem.Refresh(w, true);
            return w;
        }

        /// <summary>A chimney on the roof, over a point of its plan (the middle of its largest slope when there is none).</summary>
        public static BuilderChimney AddChimney(BuilderRoof r, Vector2? at = null)
        {
            var c = On<BuilderChimney>(r, "Chimney", at);
            c.material = Library.Mat("Red Brick");
            c.capMaterial = Library.Mat("Stone Trim");
            BuilderSystem.Refresh(c, true);
            return c;
        }

        /// <summary>Solar panels or a water heater on the roof, over a point of its plan (the middle of its largest slope when there is none).</summary>
        public static BuilderSolar AddSolar(BuilderRoof r, SolarKind kind, Vector2? at = null)
        {
            var s = On<BuilderSolar>(r, kind == SolarKind.Panels ? "Solar Panels" : "Solar Water Heater", at);
            s.kind = kind;
            if (kind == SolarKind.WaterHeater) { s.columns = 2; s.panelWidth = 1f; s.panelLength = 2f; }
            s.panelMaterial = Library.Mat("Solar Cells");
            s.frameMaterial = Library.Mat("Frame Anthracite");
            s.tankMaterial = Library.Mat("Frame White");
            BuilderSystem.Refresh(s, true);
            return s;
        }

        static T On<T>(BuilderRoof r, string name, Vector2? at) where T : Component
        {
            var p = at ?? new RoofMesher.Surface(BuilderSystem.Describe(r)).Middle();
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Add " + name);
            go.transform.SetParent(r.transform, false);
            go.transform.localPosition = new Vector3(p.x, 0f, p.y);
            return go.AddComponent<T>();
        }

        static bool MeshIsRectangle(List<PlanPoint> pts) => RoofMesher.Rectangle(PlanOps.ToNodes(pts, true), out _, out _, out _, out _, out _);

        /// <summary>The outline suits the roof's type.</summary>
        public static bool CanSlope(BuilderRoof r) => RoofMesher.CanSlope(PlanOps.ToNodes(r.points, true), r.type);

        public static bool IsRectangle(BuilderRoof r) => MeshIsRectangle(r.points);

        /// <summary>Replaces the outline with its bounding rectangle, aligned to its first side (no rounded corners).</summary>
        public static void MakeRectangle(BuilderRoof r)
        {
            if (r.points.Count < 2) return;
            Vector2 u = (r.points[1].position - r.points[0].position).normalized;
            if (u.sqrMagnitude < 1e-8f) u = Vector2.right;
            Vector2 v = new Vector2(-u.y, u.x);
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (var p in r.points)
            {
                float a = Vector2.Dot(p.position, u), b = Vector2.Dot(p.position, v);
                u0 = Mathf.Min(u0, a); u1 = Mathf.Max(u1, a); v0 = Mathf.Min(v0, b); v1 = Mathf.Max(v1, b);
            }
            Undo.RecordObject(r, "Roof Rectangle");
            r.points = new List<PlanPoint>
            {
                new PlanPoint(u * u0 + v * v0, 0f), new PlanPoint(u * u1 + v * v0, 0f), new PlanPoint(u * u1 + v * v1, 0f), new PlanPoint(u * u0 + v * v1, 0f),
            };
            BuilderSystem.Refresh(r, true);
        }

        /// <summary>
        /// Handles that keep a rectangle: a corner moves with the opposite corner fixed, a side's middle moves that
        /// side square to itself. Snaps to the grid (Ctrl: free). Returns true when the outline changed.
        /// </summary>
        public static bool RectangleHandles(BuilderRoof r, Color color)
        {
            var pts = r.points;
            Vector2 p0 = pts[0].position, p1 = pts[1].position, p3 = pts[3].position;
            Vector2 u = (p1 - p0).normalized, v = (p3 - p0).normalized;
            float lu = (p1 - p0).magnitude, lv = (p3 - p0).magnitude;
            // the rectangle in its own frame: corner k is origin + u * U[k] + v * V[k]
            float[] U = { 0f, lu, lu, 0f }, V = { 0f, 0f, lv, lv };
            bool both = Event.current.control; // Ctrl: the opposite side (or corner) moves too
            float g = BuilderSettings.instance.SafeGrid;
            bool changed = false;
            Vector3 P(Vector2 q) => new Vector3(q.x, 0f, q.y);
            Vector2 At(float a, float b) => p0 + u * a + v * b;
            using (new Handles.DrawingScope(color, r.transform.localToWorldMatrix))
            {
                var loop = new Vector3[5];
                for (int k = 0; k < 5; k++) loop[k] = P(At(U[k % 4], V[k % 4]));
                Handles.DrawAAPolyLine(3f, loop);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c = P(At(U[k], V[k]));
                    EditorGUI.BeginChangeCheck();
                    Vector3 nc = Handles.Slider2D(c, Vector3.up, Vector3.right, Vector3.forward, HandleUtility.GetHandleSize(c) * 0.08f, Handles.CubeHandleCap, Vector2.zero);
                    if (!EditorGUI.EndChangeCheck()) continue;
                    Vector2 q = new Vector2(nc.x, nc.z) - p0;
                    float a = Vector2.Dot(q, u), b = Vector2.Dot(q, v);
                    a = Mathf.Round(a / g) * g; b = Mathf.Round(b / g) * g;
                    // the opposite corner stays (Ctrl: it moves the other way, the middle stays); this corner's sides follow
                    int o = (k + 2) % 4;
                    float ou = both ? lu - a : U[o], ov = both ? lv - b : V[o];
                    float ua = Mathf.Min(a, ou), ub = Mathf.Max(a, ou), va = Mathf.Min(b, ov), vb = Mathf.Max(b, ov);
                    if (ub - ua < 0.2f || vb - va < 0.2f) continue;
                    SetRect(r, At(ua, va), u, v, ub - ua, vb - va, "Resize Roof");
                    changed = true;
                }
                for (int k = 0; k < 4; k++)
                {
                    int j = (k + 1) % 4;
                    Vector2 m = (At(U[k], V[k]) + At(U[j], V[j])) * 0.5f;
                    Vector2 n2 = k == 0 ? -v : k == 1 ? u : k == 2 ? v : -u; // outward normal of side k
                    Vector3 mid = P(m), dir = new Vector3(n2.x, 0f, n2.y);
                    EditorGUI.BeginChangeCheck();
                    Vector3 nm = Handles.Slider(mid, dir, HandleUtility.GetHandleSize(mid) * 0.06f, Handles.DotHandleCap, 0f);
                    if (!EditorGUI.EndChangeCheck()) continue;
                    float d = Vector3.Dot(nm - mid, dir);
                    d = Mathf.Round(d / g) * g;
                    float u0 = 0f, u1 = lu, v0 = 0f, v1 = lv;
                    if (k == 0 || k == 2 && both) v0 -= d;
                    if (k == 1 || k == 3 && both) u1 += d;
                    if (k == 2 || k == 0 && both) v1 += d;
                    if (k == 3 || k == 1 && both) u0 -= d;
                    if (u1 - u0 < 0.2f || v1 - v0 < 0.2f) continue;
                    SetRect(r, At(u0, v0), u, v, u1 - u0, v1 - v0, "Resize Roof");
                    changed = true;
                }
                Handles.Label(P(At(lu * 0.5f, lv)), $"  {Units.Length(lu)} x {Units.Length(lv)}", EditorStyles.whiteMiniLabel);
            }
            return changed;
        }

        static void SetRect(BuilderRoof r, Vector2 origin, Vector2 u, Vector2 v, float lu, float lv, string undo)
        {
            Undo.RecordObject(r, undo);
            r.points = new List<PlanPoint>
            {
                new PlanPoint(origin, 0f), new PlanPoint(origin + u * lu, 0f), new PlanPoint(origin + u * lu + v * lv, 0f), new PlanPoint(origin + v * lv, 0f),
            };
        }
    }
}
