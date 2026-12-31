using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.9 (Astra, item 9 option C): a part of a storey that nothing covers (no storey over it, no roof on it), as a ground
    /// floor wall pulled out of a two-storey house leaves. The selected building shows a warning over it in the Scene view with
    /// Add Roof (a flat roof over it) and Keep Open (no warning for it again). Nothing is added by itself; each storey stays
    /// editable on its own. Only storeys with one over them are checked (a one-storey building open at the top is left alone).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanOpenTops
    {
        internal struct OpenTop
        {
            public PartId level;
            public Vector2 min, max; // plan x / z of the part left open
            public string key;       // the same open part, for Keep Open
        }

        const float Step = 0.5f;
        static BuildingData cachedFor;
        static int cachedRevision = -1;
        static readonly List<OpenTop> cached = new List<OpenTop>();
        const string KeptKey = "BasicBuilder.OpenTopsKept";

        static PlanOpenTops() => SceneView.duringSceneGui += OnGUI;

        /// <summary>The parts of the plan's storeys that nothing covers.</summary>
        internal static List<OpenTop> Find(BuildingPlan p)
        {
            var found = new List<OpenTop>();
            var levels = new List<PlanLevel>(p.levels);
            levels.Sort((a, b) => a.elevation.CompareTo(b.elevation));
            for (int i = 0; i + 1 < levels.Count; i++)
            {
                var here = levels[i].id;
                var above = levels[i + 1].id;
                var outlines = new List<List<Vector2>>();
                var covers = new List<List<Vector2>>();
                foreach (var w in p.walls)
                {
                    if (!w.closed || w.corners.Count < 3) continue;
                    var poly = w.corners.ConvertAll(c => c.position);
                    if (w.level == here) outlines.Add(poly);
                    else if (w.level == above) covers.Add(poly);
                }
                foreach (var f in p.floors)
                    if (f.level == above) { var o = PlanGeometry.FloorOutline(p, f); if (o.Count >= 3) covers.Add(o.ConvertAll(c => c.position)); }
                foreach (var r in p.roofs)
                    if (r.level == here) { var o = PlanGeometry.RoofOutline(p, r); if (o.Count >= 3) covers.Add(o.ConvertAll(c => c.position)); }
                foreach (var poly in outlines)
                {
                    Vector2 lo = poly[0], hi = poly[0];
                    foreach (var q in poly) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                    bool any = false; Vector2 min = default, max = default; int count = 0;
                    for (float x = Mathf.Floor(lo.x / Step) * Step + Step * 0.5f; x < hi.x; x += Step)
                        for (float z = Mathf.Floor(lo.y / Step) * Step + Step * 0.5f; z < hi.y; z += Step)
                        {
                            var at = new Vector2(x, z);
                            if (!Shapes.PointInPolygon(at, poly) || covers.Exists(c => Shapes.PointInPolygon(at, c))) continue;
                            count++;
                            if (!any) { min = max = at; any = true; } else { min = Vector2.Min(min, at); max = Vector2.Max(max, at); }
                        }
                    if (count < 2) continue; // a sliver along a wall's line, not a part of a room
                    min -= Vector2.one * Step * 0.5f; max += Vector2.one * Step * 0.5f;
                    found.Add(new OpenTop { level = here, min = min, max = max, key = $"{here}|{min.x:0.0},{min.y:0.0},{max.x:0.0},{max.y:0.0}" });
                }
            }
            return found;
        }

        // shortcut: Keep Open is remembered for the editor session only (SessionState), not saved with the scene; give the
        // plan a field for it if users ask to keep it across restarts
        static HashSet<string> Kept() => new HashSet<string>(SessionState.GetString(KeptKey, "").Split('\n'));

        static void Keep(BuildingData d, OpenTop t)
        {
            var kept = Kept();
            kept.Add(d.GetInstanceID() + "|" + t.key);
            SessionState.SetString(KeptKey, string.Join("\n", kept));
        }

        /// <summary>A flat roof over the open part, on its storey: one Undo step.</summary>
        internal static bool AddRoof(BuildingData d, OpenTop t) =>
            PlanEdits.Edit(d, "Add Roof", q => !BuildingPlanOps.AddRoof(q, t.level, new[] { t.min, new Vector2(t.max.x, t.min.y), t.max, new Vector2(t.min.x, t.max.y) }, RoofType.Flat).IsNone);

        static void OnGUI(SceneView view)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || DirectEdit.Busy) return;
            if (!(BuilderContext.ActiveBuilding is BuildingData d) || d == null || !d.Usable) return;
            if (cachedFor != d || cachedRevision != d.Revision)
            {
                cached.Clear();
                cached.AddRange(Find(d.Plan));
                cachedFor = d; cachedRevision = d.Revision;
            }
            if (cached.Count == 0) return;
            var kept = Kept();
            foreach (var t in cached)
            {
                if (kept.Contains(d.GetInstanceID() + "|" + t.key)) continue;
                int li = d.Plan.levels.FindIndex(l => l.id == t.level);
                if (li < 0) continue;
                var lv = d.Plan.levels[li];
                var mid = (t.min + t.max) * 0.5f;
                var world = d.transform.TransformPoint(new Vector3(mid.x, lv.elevation + lv.height, mid.y));
                if (Vector3.Dot(world - view.camera.transform.position, view.camera.transform.forward) <= 0f) continue;
                if (Event.current.type == EventType.Repaint)
                {
                    Handles.color = new Color(1f, 0.75f, 0.2f, 0.9f);
                    float y = lv.elevation + lv.height;
                    Handles.DrawAAPolyLine(3f, d.transform.TransformPoint(new Vector3(t.min.x, y, t.min.y)), d.transform.TransformPoint(new Vector3(t.max.x, y, t.min.y)),
                        d.transform.TransformPoint(new Vector3(t.max.x, y, t.max.y)), d.transform.TransformPoint(new Vector3(t.min.x, y, t.max.y)), d.transform.TransformPoint(new Vector3(t.min.x, y, t.min.y)));
                }
                Handles.BeginGUI();
                var g = HandleUtility.WorldToGUIPoint(world);
                var r = new Rect(g.x - 110f, g.y - 44f, 220f, 40f);
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0.2f, 0.2f, 0.2f, 0.95f) : new Color(0.8f, 0.8f, 0.8f, 0.95f));
                GUI.Label(new Rect(r.x + 4f, r.y + 2f, r.width - 8f, 16f), "Open top: nothing covers this part.", EditorStyles.miniBoldLabel);
                if (GUI.Button(new Rect(r.x + 4f, r.y + 19f, 104f, 18f), "Add Roof", EditorStyles.miniButton)) { AddRoof(d, t); GUIUtility.ExitGUI(); }
                if (GUI.Button(new Rect(r.x + 112f, r.y + 19f, 104f, 18f), "Keep Open", EditorStyles.miniButton)) { Keep(d, t); view.Repaint(); GUIUtility.ExitGUI(); }
                Handles.EndGUI();
            }
        }
    }
}
