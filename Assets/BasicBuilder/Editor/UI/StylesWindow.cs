using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The style library: every opening and wall style in the project. Place / Draw starts the tool with a style,
    /// Apply changes the selected openings or walls, and New From Selection saves the selected part as a style.
    /// </summary>
    internal sealed class StylesWindow : EditorWindow
    {
        const string Folder = "Assets/BasicBuilderStyles";
        Vector2 scroll;

        public static void Open() => GetWindow<StylesWindow>("Basic Builder Styles").minSize = new Vector2(320, 260);

        void OnSelectionChange() => Repaint();
        void OnProjectChange() => Repaint();

        void OnGUI()
        {
            var openings = Selection.gameObjects.Select(g => g.GetComponent<BuilderOpening>()).Where(o => o != null).ToArray();
            var walls = Selection.gameObjects.Select(g => g.GetComponent<BuilderWall>()).Where(w => w != null).ToArray();
            scroll = EditorGUILayout.BeginScrollView(scroll);

            EditorGUILayout.LabelField("Windows, Doors and Niches", EditorStyles.boldLabel);
            foreach (var s in StyleOps.All<OpeningStyle>())
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button(s.name, EditorStyles.label)) EditorGUIUtility.PingObject(s);
                    GUILayout.Label($"{s.kind}, {s.width:0.##} x {s.height:0.##}", EditorStyles.miniLabel, GUILayout.Width(110));
                    if (GUILayout.Button(new GUIContent("Place", "Click on walls to place it."), GUILayout.Width(50))) PlaceOpeningsTool.Use(s);
                    using (new EditorGUI.DisabledScope(openings.Length == 0))
                        if (GUILayout.Button(new GUIContent("Apply", "Change the selected openings."), GUILayout.Width(50)))
                            foreach (var o in openings) StyleOps.Apply(s, o);
                }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("New Opening Style", "Makes a new, empty opening style asset."))) Create<OpeningStyle>("Opening Style");
                using (new EditorGUI.DisabledScope(openings.Length != 1))
                    if (GUILayout.Button(new GUIContent("New From Selected Opening", "Saves the selected opening's size, shape, trim, sill and model as an opening style.")))
                    {
                        UvTestScene.EnsureFolder(Folder);
                        Selection.activeObject = StyleOps.Capture(openings[0], $"{Folder}/{openings[0].name}.asset");
                    }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Walls", EditorStyles.boldLabel);
            foreach (var s in StyleOps.All<WallStyle>())
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button(s.name, EditorStyles.label)) EditorGUIUtility.PingObject(s);
                    GUILayout.Label($"{s.thickness * 100f:0} cm", EditorStyles.miniLabel, GUILayout.Width(110));
                    if (GUILayout.Button(new GUIContent("Draw", "Draw walls with it."), GUILayout.Width(50)))
                    {
                        DrawTool.Style = s;
                        DrawTool.Activate(DrawTool.Mode.Walls);
                    }
                    using (new EditorGUI.DisabledScope(walls.Length == 0))
                        if (GUILayout.Button(new GUIContent("Apply", "Change the selected walls."), GUILayout.Width(50)))
                            foreach (var w in walls) StyleOps.Apply(s, w);
                }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("New Wall Style", "Makes a new, empty wall style asset."))) Create<WallStyle>("Wall Style");
                using (new EditorGUI.DisabledScope(walls.Length != 1))
                    if (GUILayout.Button(new GUIContent("New From Selected Wall", "Saves the selected wall's thickness, materials and mouldings as a wall style.")))
                    {
                        UvTestScene.EnsureFolder(Folder);
                        Selection.activeObject = StyleOps.Capture(walls[0], $"{Folder}/{walls[0].name}.asset");
                    }
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox("Styles are assets (Assets > Create > Basic Builder). Select one in the Project window to edit it.", MessageType.None);
        }

        static void Create<T>(string name) where T : ScriptableObject
        {
            UvTestScene.EnsureFolder(Folder);
            var a = CreateInstance<T>();
            AssetDatabase.CreateAsset(a, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{name}.asset"));
            AssetDatabase.SaveAssets();
            Selection.activeObject = a;
        }
    }
}
