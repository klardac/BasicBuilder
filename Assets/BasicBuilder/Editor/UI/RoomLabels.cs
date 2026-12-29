using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Every room's name and floor area in the Scene view, when turned on (toolbar: Rooms). A room is a space closed
    /// by walls on a level; it takes the name of the floor in it, if that floor was renamed. Hidden levels are skipped.
    /// </summary>
    [InitializeOnLoad]
    internal static class RoomLabels
    {
        const string Pref = "BasicBuilder.ShowRooms";
        public static bool Show { get => EditorPrefs.GetBool(Pref, false); set { EditorPrefs.SetBool(Pref, value); cache.Clear(); } }

        // rooms per level, found again when the scene changes
        static readonly Dictionary<BuildingLevel, List<(Vector3 centre, string text)>> cache = new Dictionary<BuildingLevel, List<(Vector3, string)>>();

        static RoomLabels()
        {
            SceneView.duringSceneGui += Draw;
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream _) => cache.Clear();
            Undo.undoRedoPerformed += cache.Clear;
            EditorSceneManager.sceneOpened += (_, __) => cache.Clear();
        }

        static void Draw(SceneView view)
        {
            if (!Show || Event.current.type != EventType.Repaint) return;
            var svm = SceneVisibilityManager.instance;
            var style = new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.MiddleCenter };
            foreach (var level in StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuildingLevel>())
            {
                if (!level.isActiveAndEnabled || svm.IsHidden(level.gameObject, false)) continue;
                if (!cache.TryGetValue(level, out var labels)) cache[level] = labels = Labels(level);
                foreach (var (c, text) in labels) Handles.Label(level.transform.TransformPoint(c), text, style);
            }
            // M7.7: a 3.0 building's rooms
            foreach (var d in StageUtility.GetCurrentStageHandle().FindComponentsOfType<BuildingData>())
            {
                if (!d.isActiveAndEnabled || d.Plan == null || svm.IsHidden(d.gameObject, false)) continue;
                if (!plans.TryGetValue(d, out var c) || c.revision != d.Revision) plans[d] = c = (d.Revision, Labels(d));
                foreach (var (at, text) in c.labels) Handles.Label(d.transform.TransformPoint(at), text, style);
            }
        }

        static readonly Dictionary<BuildingData, (int revision, List<(Vector3 centre, string text)> labels)> plans = new Dictionary<BuildingData, (int, List<(Vector3, string)>)>();

        /// <summary>A 3.0 building's rooms: a point inside each (in the building's space) and "name · area" (inside its walls).</summary>
        internal static List<(Vector3 centre, string text)> Labels(BuildingData d)
        {
            var result = new List<(Vector3, string)>();
            var p = d.Plan;
            foreach (var room in p.rooms)
            {
                var outline = PlanGeometry.RoomOutline(p, room);
                if (outline == null || outline.Count < 3) continue;
                var poly = outline.ConvertAll(x => x.position);
                float area = 0f;
                for (int k = 0; k < poly.Count; k++) { Vector2 a = poly[k], b = poly[(k + 1) % poly.Count]; area += a.x * b.y - b.x * a.y; }
                var c = Inside(poly);
                float y = p.levels.Find(l => l.id == room.level).elevation + 0.3f;
                result.Add((new Vector3(c.x, y, c.y), $"{room.name}\n{Mathf.Abs(area) * 0.5f:0.0} m²"));
            }
            return result;
        }

        /// <summary>The level's rooms: a point inside each (in the level's space) and "name · area".</summary>
        internal static List<(Vector3 centre, string text)> Labels(BuildingLevel level)
        {
            var result = new List<(Vector3, string)>();
            var rooms = RoomOps.FindRooms(level);
            if (rooms.Count == 0) return result;
            // the rooms run along the walls' centre lines: take half the walls' thickness off all round
            float t = 0f;
            int walls = 0;
            foreach (var w in level.GetComponentsInChildren<BuilderWall>()) { t += w.thickness; walls++; }
            t = walls > 0 ? t / walls : 0f;
            var floors = level.GetComponentsInChildren<BuilderFloor>();
            for (int i = 0; i < rooms.Count; i++)
            {
                var room = rooms[i];
                float area = 0f, perimeter = 0f;
                for (int k = 0; k < room.Count; k++)
                {
                    Vector2 a = room[k], b = room[(k + 1) % room.Count];
                    area += a.x * b.y - b.x * a.y;
                    perimeter += (b - a).magnitude;
                }
                area = Mathf.Abs(area) * 0.5f;
                float net = Mathf.Max(0f, area - perimeter * t * 0.5f);
                Vector2 c = Inside(room);
                string name = $"Room {i + 1}";
                foreach (var f in floors)
                {
                    if (f.name == "Floor" || f.name == "Room Floor") continue;
                    Vector3 l = f.transform.InverseTransformPoint(level.transform.TransformPoint(new Vector3(c.x, 0f, c.y)));
                    if (Shapes.PointInPolygon(new Vector2(l.x, l.z), PlanOps.ToNodes(f.points, true))) { name = f.name; break; }
                }
                result.Add((new Vector3(c.x, 0.3f, c.y), $"{name}\n{net:0.0} m²"));
            }
            return result;
        }

        /// <summary>A point well inside the outline: the middle of the widest span across its middle height.</summary>
        static Vector2 Inside(List<Vector2> poly)
        {
            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var p in poly) { minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y); }
            float z = (minZ + maxZ) * 0.5f;
            var xs = new List<float>();
            for (int k = 0; k < poly.Count; k++)
            {
                Vector2 a = poly[k], b = poly[(k + 1) % poly.Count];
                if ((a.y <= z) == (b.y <= z)) continue;
                xs.Add(Mathf.Lerp(a.x, b.x, (z - a.y) / (b.y - a.y)));
            }
            xs.Sort();
            float best = -1f, x = poly[0].x;
            for (int k = 0; k + 1 < xs.Count; k += 2)
                if (xs[k + 1] - xs[k] > best) { best = xs[k + 1] - xs[k]; x = (xs[k] + xs[k + 1]) * 0.5f; }
            return new Vector2(x, z);
        }
    }
}
