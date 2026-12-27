using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The House tool's preview on Plan 3.0 (M5.5): once its corners are drawn, the outline, the rooms' walls and the stairs
    /// as lines (worked out once per change, never a mesh), or why it cannot be built; a seed, New Layout, then Create (one
    /// Undo step) or Cancel. Nothing is in the scene until Create.
    /// </summary>
    internal static class PlanHousePreview
    {
        static HouseOptions options;
        static Vector3 centre;
        static HouseLayout layout;
        static string problem;

        public static bool Active => options != null;
        public static HouseLayout Layout => layout;
        public static string Problem => problem;
        public static HouseOptions Options => options;

        public static void Start(Vector3 at, HouseOptions o)
        {
            centre = at;
            options = o;
            Refresh();
        }

        /// <summary>The layout for the options as they are now.</summary>
        public static void Refresh()
        {
            if (options == null) return;
            problem = PlanHouse.Generate(options, out layout) == null ? PlanHouse.LastProblem : null;
            SceneView.RepaintAll();
        }

        /// <summary>Another layout of the same outline (another seed).</summary>
        public static void NewLayout()
        {
            if (options == null) return;
            int seed = options.seed;
            var r = new System.Random(seed * 7919 + 17);
            do options.seed = r.Next(1, 1000000); while (options.seed == seed);
            Refresh();
        }

        public static void Cancel()
        {
            options = null;
            layout = null;
            problem = null;
            SceneView.RepaintAll();
        }

        /// <summary>The house, one Undo step, selected, the preview gone; null (the preview kept, with why) when it cannot be built.</summary>
        public static BuildingData Create()
        {
            if (options == null) return null;
            var d = PlanHouse.Create(centre, options);
            if (d == null) { problem = PlanHouse.LastProblem; return null; }
            Cancel();
            return d;
        }

        public static void Draw()
        {
            if (options == null) return;
            Vector3 W(Vector2 q) => centre + new Vector3(q.x, 0f, q.y);
            var outline = options.outline;
            var line = new Vector3[outline.Count + 1];
            for (int i = 0; i <= outline.Count; i++) line[i] = W(outline[i % outline.Count]);
            Handles.color = problem == null ? new Color(0.3f, 0.75f, 1f, 1f) : new Color(1f, 0.35f, 0.3f, 1f);
            Handles.DrawAAPolyLine(4f, line);
            if (problem != null || layout == null)
            {
                Handles.Label(centre, problem, EditorStyles.whiteBoldLabel);
                return;
            }
            // the rooms (their walls' centre lines) and their names on the ground storey
            Handles.color = new Color(0.75f, 0.9f, 1f, 0.9f);
            for (int k = 0; k < layout.areas.Count; k++)
            {
                var b = layout.Box(layout.areas[k]);
                Handles.DrawAAPolyLine(2f, W(new Vector2(b[0], b[1])), W(new Vector2(b[2], b[1])), W(new Vector2(b[2], b[3])), W(new Vector2(b[0], b[3])), W(new Vector2(b[0], b[1])));
                Handles.Label(W(new Vector2((b[0] + b[2]) * 0.5f, (b[1] + b[3]) * 0.5f)), layout.storeys[0].rooms[k].name, EditorStyles.whiteMiniLabel);
            }
            // the stairs
            Handles.color = new Color(1f, 0.85f, 0.2f, 1f);
            foreach (var fl in layout.flights)
            {
                var r = fl.foot;
                Vector2 P(float u, float v) => layout.Plan(u, v);
                Handles.DrawAAPolyLine(3f, W(P(r.xMin, r.yMin)), W(P(r.xMax, r.yMin)), W(P(r.xMax, r.yMax)), W(P(r.xMin, r.yMax)), W(P(r.xMin, r.yMin)));
            }
        }

        /// <summary>The preview's part of the tool's panel.</summary>
        public static void Panel()
        {
            if (options == null) return;
            EditorGUI.BeginChangeCheck();
            options.seed = EditorGUILayout.IntField(new GUIContent("Seed", "0: the usual layout; any other: the hall and rooms a little elsewhere, the same each time."), options.seed);
            options.doors = (HouseDoors)EditorGUILayout.EnumPopup(new GUIContent("Doors", "Static: in the building's mesh. Interactive: they open in Play mode. Passage: no leaf. Prefab: your model."), options.doors);
            if (options.doors == HouseDoors.Static)
                options.blockPassage = EditorGUILayout.Toggle(new GUIContent("Block Passage", "A collider over each shut door."), options.blockPassage);
            if (options.doors == HouseDoors.Prefab)
                options.doorPrefab = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Door Prefab", "Your own door, put in every door."), options.doorPrefab, typeof(GameObject), false);
            if (EditorGUI.EndChangeCheck()) Refresh();
            if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Warning);
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("New Layout", "Another layout of this outline."))) NewLayout();
                using (new EditorGUI.DisabledScope(problem != null))
                    if (GUILayout.Button(new GUIContent("Create", "Make the house (Enter)."))) Finished(Create());
                if (GUILayout.Button(new GUIContent("Cancel", "Leave it (Esc)."))) Cancel();
            }
        }

        /// <summary>After Create: the house selected and the Move tool on, so any of its walls can be dragged at once.</summary>
        public static void Finished(BuildingData d)
        {
            if (d == null) return;
            Selection.activeGameObject = d.gameObject;
            Tools.current = Tool.Move;
        }
    }
}
