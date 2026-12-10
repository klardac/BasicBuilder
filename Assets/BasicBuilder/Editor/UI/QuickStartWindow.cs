using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A short guide with buttons for every step; opens once the first time the package is used.</summary>
    internal sealed class QuickStartWindow : EditorWindow
    {
        const string ShownKey = "BasicBuilder.QuickStartShown";
        Vector2 scroll;

        public static void Open() => GetWindow<QuickStartWindow>(true, "Basic Builder: Quick Start").minSize = new Vector2(420, 460);

        [InitializeOnLoadMethod]
        static void OpenOnce()
        {
            if (Application.isBatchMode || EditorPrefs.GetBool(ShownKey, false)) return;
            EditorPrefs.SetBool(ShownKey, true);
            EditorApplication.delayCall += Open;
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            Step("1. A building", "A building is a stack of levels. New parts go on the active level (the dropdown on the left of the Basic Builder toolbar).",
                ("Create Building", () => Selection.activeGameObject = LevelOps.CreateBuilding("Building", Vector3.zero).gameObject));
            Step("2. Walls and floors", "Click corners; click the first corner or press Enter to finish. Type a length (e.g. 3.5) and press Enter for an exact wall. A closed room gets a floor.",
                ("Draw Walls", () => DrawTool.Activate(DrawTool.Mode.Walls)), ("Draw Floor", () => DrawTool.Activate(DrawTool.Mode.Floor)));
            Step("3. Windows and doors", "Click on a wall. Pick a style for a ready-made window (trim, sill, frame and glass), or tick Model for a generated frame.",
                ("Place Openings", PlaceOpeningsTool.Activate), ("Styles", StylesWindow.Open));
            Step("4. Columns, stairs, railings, roofs", "Stairs come from the toolbar's Stairs menu; select stairs to add railings. Select a closed wall to add a roof or mouldings.",
                ("Place Columns", PlaceColumnsTool.Activate), ("Draw Railing", () => DrawTool.Activate(DrawTool.Mode.Railing)));
            Step("5. Materials", "Drag a material from the Project window onto a face in the Scene view: it goes to that face only (front, back, top, reveal, trim...).");
            Step("6. Bake", "When you are done, bake: the meshes stay and the settings go. A bake cannot be undone; everything else can (Ctrl+Z).",
                ("Bake...", BakeWindow.Open));
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Shortcuts: Alt+Shift+W walls, F floor, R railing, O openings, C columns, S styles (Edit > Shortcuts > Basic Builder).", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button(new GUIContent("Create The Sample Scene (a finished house)", "Builds a scene with a finished house and, beside it, one of every part, to see what Basic Builder makes."))) UvTestScene.Create();
            EditorGUILayout.EndScrollView();
        }

        static void Step(string title, string text, params (string label, System.Action action)[] buttons)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
                EditorGUILayout.LabelField(text, EditorStyles.wordWrappedLabel);
                if (buttons.Length == 0) return;
                using (new EditorGUILayout.HorizontalScope())
                    foreach (var (label, action) in buttons)
                        if (GUILayout.Button(label)) action();
            }
        }
    }
}
