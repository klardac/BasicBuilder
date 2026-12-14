using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Right click a wall, a floor or a roof in the Scene view: add a window, door or niche where you clicked, add or delete a
    /// corner, split or open the wall there, add a floor hole, a roof window or a chimney, select the level, bake. (Not while a Basic Builder tool
    /// is active: there a right click leaves the tool.)
    /// </summary>
    [InitializeOnLoad]
    internal static class SceneContextMenu
    {
        static SceneContextMenu()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        static void OnSceneGUI(SceneView view)
        {
            var e = Event.current;
            if (e.type != EventType.ContextClick) return;
            var tool = ToolManager.activeToolType;
            if (tool == typeof(DrawTool) || tool == typeof(PlaceOpeningsTool) || tool == typeof(PlaceColumnsTool) || tool == typeof(MirrorArrayTool) || tool == typeof(PaintTool)) return;
            var go = HandleUtility.PickGameObject(e.mousePosition, false);
            if (go == null) return;
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            lastRay = ray;
            var menu = new GenericMenu();
            var wall = go.GetComponentInParent<BuilderWall>();
            var floor = go.GetComponent<BuilderFloor>();
            var roof = go.GetComponent<BuilderRoof>();
            if (wall != null && PlaceOpeningsTool.PickWall(ray, out var hv) && hv.wall == wall)
            {
                Vector3 l = hv.info.path.Position(hv.s, 0f, hv.info.Bottom);
                var p = new Vector2(l.x, l.z);
                menu.AddItem(new GUIContent("Add Window Here"), false, () => AddOpening(hv, OpeningKind.Window));
                menu.AddItem(new GUIContent("Add Door Here"), false, () => AddOpening(hv, OpeningKind.Door));
                menu.AddItem(new GUIContent("Add Niche Here"), false, () => AddOpening(hv, OpeningKind.Niche));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Add Corner Here"), false, () => WallEdits.InsertCorner(wall, p));
                if (wall.points.Count > (wall.closed ? 3 : 2)) menu.AddItem(new GUIContent("Delete Nearest Corner"), false, () => WallEdits.DeleteNearestCorner(wall, p));
                else menu.AddDisabledItem(new GUIContent("Delete Nearest Corner"));
                menu.AddItem(new GUIContent(wall.closed ? "Open The Loop Here" : "Split The Wall Here"), false, () => Selection.activeGameObject = WallEdits.Split(wall, p).gameObject);
                Common(menu, wall);
            }
            else if (floor != null)
            {
                var plane = new Plane(floor.transform.up, floor.transform.TransformPoint(new Vector3(0f, floor.topOffset, 0f)));
                if (!plane.Raycast(ray, out float d)) return;
                var hit = floor.transform.InverseTransformPoint(ray.GetPoint(d));
                menu.AddItem(new GUIContent("Add Hole Here"), false, () =>
                {
                    var h = PartOps.AddFloorHole(floor);
                    Undo.RecordObject(h.transform, "Add Floor Hole");
                    h.transform.localPosition = new Vector3(hit.x, floor.topOffset, hit.z);
                    Selection.activeGameObject = h.gameObject;
                    BuilderSystem.MarkDirty(h);
                });
                menu.AddItem(new GUIContent("Add Rug Here"), false, () => Selection.activeGameObject = PartOps.AddRug(floor, new Vector2(hit.x, hit.z)).gameObject);
                menu.AddItem(new GUIContent("Add Railing Along The Edge"), false, () => Selection.activeGameObject = RailingOps.AlongFloor(floor).gameObject);
                Common(menu, floor);
            }
            else if (roof != null && MaterialDrop.Raycast(roof.GetComponent<MeshFilter>(), ray, out _, out _, out float far))
            {
                Vector3 l = roof.transform.InverseTransformPoint(ray.GetPoint(far));
                var at = new Vector2(l.x, l.z);
                menu.AddItem(new GUIContent("Add Roof Window Here"), false, () => Selection.activeGameObject = RoofOps.AddWindow(roof, at).gameObject);
                menu.AddItem(new GUIContent("Add Chimney Here"), false, () => Selection.activeGameObject = RoofOps.AddChimney(roof, at).gameObject);
                menu.AddItem(new GUIContent("Add Solar Panels Here"), false, () => Selection.activeGameObject = RoofOps.AddSolar(roof, SolarKind.Panels, at).gameObject);
                menu.AddItem(new GUIContent("Add Water Heater Here"), false, () => Selection.activeGameObject = RoofOps.AddSolar(roof, SolarKind.WaterHeater, at).gameObject);
                Common(menu, roof);
            }
            else if (SelectSimilar.PartOf(go) is Component other) Common(menu, other); // columns, stairs, railings...: Select Similar and the rest
            else return;
            menu.ShowAsContext();
            e.Use();
        }

        static Ray lastRay;

        static void Common(GenericMenu menu, Component part)
        {
            menu.AddSeparator("");
            SelectSimilar.Items(menu, part, SelectSimilar.MaterialAt(part.gameObject, lastRay));
            menu.AddSeparator("");
            var level = part.GetComponentInParent<BuildingLevel>();
            if (level != null) menu.AddItem(new GUIContent($"Select Level ({level.name})"), false, () => Selection.activeGameObject = level.gameObject);
            menu.AddItem(new GUIContent("Bake..."), false, () => BakeOps.BakeWithConfirm(new[] { part.gameObject }));
            // the selection (or this part) across the building's X or Z, through its middle
            menu.AddSeparator("");
            foreach (var (name, along) in new[] { ("X", 0), ("Z", 2) })
                foreach (bool copy in new[] { false, true })
                    menu.AddItem(new GUIContent($"{(copy ? "Mirror Copy" : "Mirror")}/Across {name}"), false, () =>
                    {
                        if (Selection.gameObjects.Length == 0) Selection.activeGameObject = part.gameObject;
                        MirrorArrayTool.Mirror(along, copy, MirrorOps.Centre(Selection.gameObjects));
                    });
        }

        static void AddOpening(PlaceOpeningsTool.Hover hv, OpeningKind kind)
        {
            var wall = hv.wall;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var go = new GameObject(kind.ToString());
            Undo.RegisterCreatedObjectUndo(go, "Add " + kind);
            Undo.SetTransformParent(go.transform, wall.transform, "Add " + kind);
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind;
            if (kind == OpeningKind.Door) { o.width = 0.9f; o.height = 2.1f; }
            if (kind == OpeningKind.Niche) { o.width = 0.6f; o.height = 0.9f; }
            PlaceOpeningsTool.Pose(hv, kind, o.width, o.height, o.placeHeight, 0f, out float s, out float v0);
            o.faceBack = hv.side < 0;
            go.transform.position = wall.transform.TransformPoint(hv.info.path.Position(s, hv.info.spec.offset, v0));
            BuilderSystem.Refresh(wall);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
        }
    }

    /// <summary>Wall edits at a point of the plan (the wall's own space): corners and splits. One undo step each.</summary>
    internal static class WallEdits
    {
        /// <summary>The side (from corner i to i + 1) nearest the point, and the point on it.</summary>
        static int Nearest(BuilderWall w, Vector2 p, out Vector2 on)
        {
            int n = w.points.Count, sides = w.closed && n >= 3 ? n : n - 1, best = 0;
            float d = float.MaxValue;
            on = p;
            for (int i = 0; i < sides; i++)
            {
                Vector2 a = w.points[i].position, b = w.points[(i + 1) % n].position, ab = b - a;
                float t = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                var q = a + ab * t;
                float e = (q - p).sqrMagnitude;
                if (e < d) { d = e; best = i; on = q; }
            }
            return best;
        }

        public static void InsertCorner(BuilderWall w, Vector2 p)
        {
            int i = Nearest(w, p, out var q);
            Undo.RecordObject(w, "Add Corner");
            w.points.Insert(i + 1, new PlanPoint(q));
            BuilderSystem.MarkDirty(w);
        }

        public static void DeleteNearestCorner(BuilderWall w, Vector2 p)
        {
            if (w.points.Count <= (w.closed ? 3 : 2)) return;
            int best = 0;
            for (int i = 1; i < w.points.Count; i++)
                if ((w.points[i].position - p).sqrMagnitude < (w.points[best].position - p).sqrMagnitude) best = i;
            Undo.RecordObject(w, "Delete Corner");
            w.points.RemoveAt(best);
            BuilderSystem.MarkDirty(w);
        }

        /// <summary>
        /// An open wall becomes two at the point (the openings past it move to the new one, the new one is returned);
        /// a closed wall opens there (it is returned itself).
        /// </summary>
        public static BuilderWall Split(BuilderWall w, Vector2 p)
        {
            int i = Nearest(w, p, out var q);
            var pts = w.points;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.RecordObject(w, "Split Wall");
            if (w.closed)
            {
                // the loop, opened at the point: from it round to it again
                var open = new List<PlanPoint> { new PlanPoint(q) };
                for (int k = 1; k <= pts.Count; k++) open.Add(pts[(i + k) % pts.Count]);
                open.Add(new PlanPoint(q));
                w.points = open;
                w.closed = false;
                Undo.CollapseUndoOperations(group);
                BuilderSystem.MarkDirty(w);
                return w;
            }
            var first = pts.Take(i + 1).ToList();
            first.Add(new PlanPoint(q));
            var second = new List<PlanPoint> { new PlanPoint(q) };
            second.AddRange(pts.Skip(i + 1));
            var copy = Object.Instantiate(w.gameObject, w.transform.parent);
            copy.name = w.name;
            Undo.RegisterCreatedObjectUndo(copy, "Split Wall");
            var nw = copy.GetComponent<BuilderWall>();
            // the copy keeps the settings, not the children: the openings are sorted below
            for (int k = copy.transform.childCount - 1; k >= 0; k--) Object.DestroyImmediate(copy.transform.GetChild(k).gameObject);
            nw.points = second;
            nw.signature = "";
            w.points = first;
            float cut = Length(first);
            foreach (var o in w.GetComponentsInChildren<BuilderOpening>().Where(o => o.Wall == w).ToList())
            {
                Vector3 l = w.transform.InverseTransformPoint(o.transform.position);
                if (Along(first, new Vector2(l.x, l.z)) > cut - 1e-3f) Undo.SetTransformParent(o.transform, nw.transform, "Split Wall");
            }
            Undo.CollapseUndoOperations(group);
            BuilderSystem.MarkDirty(w, nw);
            return nw;
        }

        static float Length(List<PlanPoint> pts)
        {
            float l = 0f;
            for (int i = 0; i + 1 < pts.Count; i++) l += (pts[i + 1].position - pts[i].position).magnitude;
            return l;
        }

        /// <summary>How far along the open line the point is, past its end if it lies beyond.</summary>
        static float Along(List<PlanPoint> pts, Vector2 p)
        {
            float best = float.MaxValue, at = 0f, run = 0f;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i].position, b = pts[i + 1].position, ab = b - a;
                float len = ab.magnitude, t = len > 1e-6f ? Vector2.Dot(p - a, ab) / (len * len) : 0f;
                float tc = i + 2 == pts.Count ? Mathf.Max(0f, t) : Mathf.Clamp01(t);
                float d = (a + ab * Mathf.Clamp01(tc) - p).sqrMagnitude;
                if (d < best) { best = d; at = run + tc * len; }
                run += len;
            }
            return at;
        }
    }
}
