using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The library: ready-made materials (drag onto a part's face or into a material field) and windows, doors and
    /// niches (drag onto a wall, or click to place them with the Place Openings tool).
    /// </summary>
    internal sealed class LibraryWindow : EditorWindow
    {
        static readonly string[] Tabs = { "Windows & Doors", "Materials" };
        int tab;
        string category = "All";
        Vector2 scroll;

        [MenuItem("Tools/Basic Builder/Library/Open Library", false, 45)]
        public static void Open() => GetWindow<LibraryWindow>("Basic Builder Library").minSize = new Vector2(360, 300);

        void OnProjectChange() => Repaint();

        void OnGUI()
        {
            if (!Library.Installed)
            {
                EditorGUILayout.Space(10);
                EditorGUILayout.HelpBox("The library makes ready-made floor, wall and roof materials (2K textures with normal maps, for this " +
                                        "project's render pipeline) and windows, doors and niches as prefabs, in '" + Library.Folder + "'.", MessageType.Info);
                if (GUILayout.Button("Install Library", GUILayout.Height(32))) Library.Install();
                return;
            }
            tab = GUILayout.Toolbar(tab, Tabs, GUILayout.Height(26));
            var cats = tab == 0 ? new[] { "All", "Windows", "Doors", "Niches" } : new[] { "All", "Floor", "Wall", "Roof", "Openings" };
            if (!cats.Contains(category)) category = "All";
            category = cats[GUILayout.Toolbar(System.Array.IndexOf(cats, category), cats, EditorStyles.miniButton)];
            EditorGUILayout.LabelField(tab == 0 ? "Drag onto a wall, or click to place with the Place Openings tool." : "Drag onto a part's face in the Scene view or into a material field.",
                EditorStyles.centeredGreyMiniLabel);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (tab == 0) Openings(); else Materials();
            EditorGUILayout.EndScrollView();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Update Library", "Makes the textures, materials, prefabs and icons again (your changes to them are replaced)."), EditorStyles.miniButton))
                    Library.Install();
            }
        }

        void Openings()
        {
            const float w = 160f, h = 150f;
            var defs = Library.Openings.Where(d => category == "All" || d.category == category).ToList();
            Grid(defs.Count, w, h, (i, r) =>
            {
                var d = defs[i];
                var prefab = Library.Prefab(d.name);
                var icon = Library.Icon(d.name);
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 26);
                EditorGUI.DrawRect(img, new Color(0.16f, 0.16f, 0.17f));
                if (icon != null) GUI.DrawTexture(img, icon, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(r.x, r.yMax - 22, r.width, 20), d.name, EditorStyles.centeredGreyMiniLabel);
                Interact(r, prefab, () => { if (prefab != null) PlaceOpeningsTool.Use(prefab); });
            });
        }

        void Materials()
        {
            const float w = 110f, h = 128f;
            var defs = Library.Materials.Where(d => category == "All" || d.category == category).ToList();
            Grid(defs.Count, w, h, (i, r) =>
            {
                var d = defs[i];
                var m = Library.Mat(d.name);
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.width - 8);
                var preview = m != null ? AssetPreview.GetAssetPreview(m) : null;
                if (preview != null) GUI.DrawTexture(img, preview, ScaleMode.ScaleToFit);
                else { EditorGUI.DrawRect(img, d.tint); if (m != null && AssetPreview.IsLoadingAssetPreview(m.GetInstanceID())) Repaint(); }
                GUI.Label(new Rect(r.x, r.yMax - 22, r.width, 20), d.name, EditorStyles.centeredGreyMiniLabel);
                Interact(r, m, () => { if (m != null) { Selection.activeObject = m; EditorGUIUtility.PingObject(m); } });
            });
        }

        /// <summary>Lays out cells in rows that fit the window.</summary>
        void Grid(int count, float w, float h, System.Action<int, Rect> cell)
        {
            int cols = Mathf.Max(1, Mathf.FloorToInt((position.width - 20f) / w));
            int rows = (count + cols - 1) / cols;
            var area = GUILayoutUtility.GetRect(cols * w, rows * h);
            for (int i = 0; i < count; i++)
                cell(i, new Rect(area.x + (i % cols) * w, area.y + (i / cols) * h, w - 4f, h - 4f));
        }

        /// <summary>Click (the action) or drag (the asset) from a cell.</summary>
        static void Interact(Rect r, Object asset, System.Action click)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive, r);
            if (r.Contains(e.mousePosition)) EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2f), new Color(1f, 0.55f, 0.15f));
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when r.Contains(e.mousePosition) && e.button == 0:
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id && asset != null:
                    GUIUtility.hotControl = 0;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new[] { asset };
                    DragAndDrop.StartDrag(asset.name);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (r.Contains(e.mousePosition)) click();
                    e.Use();
                    break;
            }
        }
    }
}
