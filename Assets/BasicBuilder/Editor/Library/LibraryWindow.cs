using System.Collections.Generic;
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
        static readonly string[] Tabs = { "Windows & Doors", "Materials", "My Presets", "Buildings" };
        int tab;
        string category = "All";
        string search = "";
        Vector2 scroll;

        [MenuItem("Tools/Basic Builder/Library/Open Library", false, 45)]
        public static void Open() => GetWindow<LibraryWindow>("Basic Builder Library").minSize = new Vector2(360, 300);

        // its tab says its name however it was opened (not the class's)
        void OnEnable() => titleContent = new GUIContent("Basic Builder Library");

        void OnProjectChange() => Repaint();

        // M10.1: drawn in the Basic Builder window too (one tab there, its tool's)
        EditorWindow host;
        float hostWidth;
        bool Hosted => host != null;
        Rect Area => host != null ? new Rect(0f, 0f, hostWidth, host.position.height) : position;
        void Redraw() { if (host != null) host.Repaint(); else Repaint(); }

        /// <summary>
        /// A tab drawn in the Basic Builder window, <paramref name="width"/> wide, in its furniture catalogue's look (M10.6: All /
        /// Favorites / Recent, a category menu, the same tiles and states). With <paramref name="find"/>: the windows, doors,
        /// materials and presets whose names have its words (the window's search); how many.
        /// </summary>
        internal int DrawIn(EditorWindow w, int t, float width, string find = null)
        {
            host = w;
            hostWidth = width;
            if (find != null) return Found(find);
            tab = t;
            Body();
            return 0;
        }

        int Found(string find)
        {
            string wasSearch = search, wasCategory = category;
            int n = 0;
            try
            {
                search = find;
                category = "All";
                if (Library.Installed)
                {
                    int openings = Library.Openings.Count(d => Matches(d.name, find)), materials = Library.Materials.Count(d => Matches(d.name, find));
                    if (openings > 0) { GUILayout.Label("Windows & Doors", EditorStyles.boldLabel); tab = 0; Openings(); n += openings; }
                    if (materials > 0) { GUILayout.Label("Materials", EditorStyles.boldLabel); tab = 1; Materials(); n += materials; }
                }
                var presets = PlanPresets.All().Where(x => Matches(x.name, find) || Matches(x.kind.ToString(), find)).ToList();
                if (presets.Count > 0) { GUILayout.Label("Presets", EditorStyles.boldLabel); PresetTiles(presets); n += presets.Count; }
            }
            finally { search = wasSearch; category = wasCategory; }
            return n;
        }

        // the catalogue's controls: the shelf (All, Favorites, Recent), the category menu, what a click does
        void Controls()
        {
            var shelves = tab == 0 ? new[] { "All", "Favorites" } : new[] { "All", "Favorites", "Recent" };
            var kinds = tab == 0 ? new[] { "Windows", "Doors", "Niches" } : new[] { "Floor", "Wall", "Roof", "Openings", "Mine" };
            if (!shelves.Contains(category) && !kinds.Contains(category)) category = "All";
            int was = System.Array.IndexOf(shelves, category);
            int s = GUILayout.Toolbar(Mathf.Max(0, was), shelves, EditorStyles.miniButton, GUILayout.Width(Mathf.Min(hostWidth, 260f)));
            if (s != Mathf.Max(0, was)) category = shelves[s];
            var names = new string[kinds.Length + 1];
            names[0] = "Every Category";
            System.Array.Copy(kinds, 0, names, 1, kinds.Length);
            int k = System.Array.IndexOf(kinds, category) + 1;
            int c = EditorGUILayout.Popup(k, names, GUILayout.Width(Mathf.Min(150f, hostWidth * 0.5f - 4f)));
            if (c != k) category = c == 0 ? "All" : kinds[c - 1];
            EditorGUILayout.LabelField(tab == 0 ? "Click: place it on walls. Drag: onto a wall." : "Click: paint with it. Drag: onto a face or into a material field.", EditorStyles.miniLabel);
        }

        void OnGUI()
        {
            tab = GUILayout.Toolbar(tab, Tabs, GUILayout.Height(26));
            Body();
        }

        void Body()
        {
            if (tab == 2) { Presets(); return; }
            if (tab == 3) { BuildingsTab(); return; }
            if (!Library.Installed)
            {
                EditorGUILayout.Space(10);
                EditorGUILayout.HelpBox("The library makes ready-made floor, wall and roof materials (2K textures with normal maps, for this " +
                                        "project's render pipeline) and windows, doors and niches as prefabs, in '" + Library.Folder + "'.", MessageType.Info);
                if (GUILayout.Button(new GUIContent("Install Library", "Makes the library's materials, windows and doors in this project (about half a minute)."), GUILayout.Height(32))) Library.Install();
                return;
            }
            if (Library.OutOfDate())
            {
                EditorGUILayout.HelpBox("This project's library is out of date: a newer Basic Builder makes better textures. Updating replaces the changes " +
                                        "you made to the library's own materials and prefabs.", MessageType.Warning);
                if (GUILayout.Button("Update")) UpdateLibrary();
            }
            if (Hosted)
            {
                search = ""; // the window's search finds them
                Controls();
                if (tab == 0) Openings(); else Materials();
            }
            else
            {
                var cats = tab == 0 ? new[] { "All", "Favorites", "Windows", "Doors", "Niches" } : new[] { "All", "Favorites", "Recent", "Floor", "Wall", "Roof", "Openings", "Mine" };
                if (!cats.Contains(category)) category = "All";
                category = cats[GUILayout.Toolbar(System.Array.IndexOf(cats, category), cats, EditorStyles.miniButton)];
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                EditorGUILayout.LabelField(tab == 0 ? "Drag onto a wall, or click to place with the Place Openings tool." : "Drag onto a part's face in the Scene view or into a material field.",
                    EditorStyles.centeredGreyMiniLabel);
                scroll = EditorGUILayout.BeginScrollView(scroll);
                if (tab == 0) Openings(); else Materials();
                EditorGUILayout.EndScrollView();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Update Library", "Makes the textures, materials, prefabs and icons again (your changes to them are replaced)."), EditorStyles.miniButton))
                    UpdateLibrary();
            }
        }

        static void UpdateLibrary()
        {
            if (EditorUtility.DisplayDialog("Update Library", $"Make every texture, material, window and door in '{Library.Folder}' again?\n\nChanges you made to them are replaced. Copy the ones you changed first.", "Update", "Cancel"))
                Library.Install();
        }

        void OnSelectionChange() => Repaint();

        /// <summary>Your presets of Basic Builder parts: apply one to the selected parts (their shape stays).</summary>
        void Presets()
        {
            var part = PresetOps.PartOf(Selection.activeGameObject);
            using (new EditorGUI.DisabledScope(part == null))
                if (GUILayout.Button(part != null ? $"Save Selected {ObjectNames.NicifyVariableName(part.GetType().Name.Replace("Builder", ""))} As Preset" : "Select a part to save it as a preset"))
                    EditorGUIUtility.PingObject(PresetOps.Save(part, part.name));
            EditorGUILayout.LabelField("Applying a preset copies the settings, not the part's corners.", EditorStyles.centeredGreyMiniLabel);
            if (!Hosted) scroll = EditorGUILayout.BeginScrollView(scroll);
            if (Hosted) presetSearch = ""; // the window's search finds them
            else presetSearch = EditorGUILayout.TextField(presetSearch, EditorStyles.toolbarSearchField);
            var list = PresetOps.All().Where(x => Matches(x.name, presetSearch)).ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Export...", "Your presets and styles, with the materials they use, in a .unitypackage for other projects.")))
                {
                    string f = EditorUtility.SaveFilePanel("Export Presets And Styles", "", "Basic Builder Presets.unitypackage", "unitypackage");
                    if (!string.IsNullOrEmpty(f)) { PresetOps.Export(f); EditorUtility.RevealInFinder(f); }
                }
                if (GUILayout.Button(new GUIContent("Import...", "Presets and styles from a .unitypackage.")))
                {
                    string f = EditorUtility.OpenFilePanel("Import Presets And Styles", "", "unitypackage");
                    if (!string.IsNullOrEmpty(f)) PresetOps.Import(f);
                }
            }
            PlanPartPresets(); // G20
            if (list.Count > 0) EditorGUILayout.LabelField("2.x parts", EditorStyles.miniBoldLabel);
            if (list.Count == 0 && PlanPresets.All().Count == 0) EditorGUILayout.HelpBox("No presets yet. Save one from a selected part, or with the preset button in a part's header.", MessageType.None);
            foreach (var p in list)
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    if (GUILayout.Button(p.name, EditorStyles.label)) EditorGUIUtility.PingObject(p);
                    GUILayout.Label(p.GetTargetTypeName().Replace("Builder", ""), EditorStyles.miniLabel, GUILayout.Width(90));
                    var targets = Selection.gameObjects.Select(PresetOps.PartOf).Where(c => PresetOps.Fits(p, c)).ToArray();
                    using (new EditorGUI.DisabledScope(targets.Length == 0))
                        if (GUILayout.Button(new GUIContent("Apply", "Apply to the selected parts of this kind."), GUILayout.Width(56)))
                            foreach (var t in targets) PresetOps.Apply(p, t);
                }
            if (!Hosted) EditorGUILayout.EndScrollView();
        }

        /// <summary>
        /// G20 (M9.5): the 3.0 part presets (walls, openings, floors, roofs, stairs, railings, columns, mouldings, rugs, cutters,
        /// arrays, rooms): searched with the others; Apply gives one to the selected 3.0 part when it fits; dragged onto a part
        /// in the Scene view, it goes to that part (<see cref="PlanPresetDrop"/>).
        /// </summary>
        void PlanPartPresets()
        {
            var all = PlanPresets.All().Where(x => Matches(x.name, presetSearch) || Matches(x.kind.ToString(), presetSearch)).ToList();
            if (all.Count == 0) return;
            if (Hosted)
            {
                EditorGUILayout.LabelField("3.0 parts: click one to give it to the selected part, or drag it onto a part.", EditorStyles.miniLabel);
                PresetTiles(all);
                EditorGUILayout.Space(4);
                return;
            }
            EditorGUILayout.LabelField("3.0 parts (drag one onto a part in the Scene view)", EditorStyles.miniBoldLabel);
            bool picked = PlanPresets.Selected(out var d, out var kind, out int index);
            foreach (var p in all)
            {
                var row = EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                if (GUILayout.Button(p.name, EditorStyles.label)) EditorGUIUtility.PingObject(p);
                string what = p.kind == PartKind.Opening ? p.opening.kind.ToString() : ObjectNames.NicifyVariableName(p.kind.ToString());
                GUILayout.Label(what, EditorStyles.miniLabel, GUILayout.Width(90));
                bool fits = picked && PlanPresets.Fits(p, d.Plan, kind, index);
                using (new EditorGUI.DisabledScope(!fits))
                    if (GUILayout.Button(new GUIContent("Apply", fits ? $"Apply to the selected {kind} of {d.name} (its place and shape kept)." : "Select a 3.0 part of this kind first."), GUILayout.Width(56)))
                        PlanPresets.Apply(d, p, kind, index);
                EditorGUILayout.EndHorizontal();
                var e = Event.current;
                if (e.type == EventType.MouseDrag && row.Contains(e.mousePosition))
                {
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new Object[] { p };
                    DragAndDrop.StartDrag(p.name);
                    e.Use();
                }
            }
            EditorGUILayout.Space(4);
        }

        // M10.6: the 3.0 presets as the catalogue's tiles: their kind's icon, their name; selected: the one that fits the selection
        void PresetTiles(List<PlanPartPreset> all)
        {
            bool picked = PlanPresets.Selected(out var d, out var kind, out int index);
            Grid(all.Count, 0f, 0f, (i, r) =>
            {
                var p = all[i];
                bool fits = picked && PlanPresets.Fits(p, d.Plan, kind, index);
                var pic = new Rect(r.x, r.y, r.width, r.width);
                string what = p.kind == PartKind.Opening ? p.opening.kind.ToString() : ObjectNames.NicifyVariableName(p.kind.ToString());
                FurnitureCatalog.Card(pic, new Rect(r.x, pic.yMax + 1f, r.width, 16f), ToolIcons.Get(IconOf(p.kind)),
                    new GUIContent(p.name, fits ? $"{what}: click to give it to the selected {kind} of {d.name}." : $"{what}: select a 3.0 part of this kind, or drag it onto one."),
                    r.Contains(Event.current.mousePosition), fits, Mathf.Min(48f, pic.width * 0.4f));
                Interact(pic, p, () =>
                {
                    if (fits) PlanPresets.Apply(d, p, kind, index);
                    else { EditorGUIUtility.PingObject(p); host?.ShowNotification(new GUIContent($"Select a 3.0 {what.ToLowerInvariant()} first, or drag the preset onto one."), 2.5); }
                }, false);
            });
        }

        static string IconOf(PartKind k) => k switch
        {
            PartKind.Wall or PartKind.Edge => "walls",
            PartKind.Opening => "openings",
            PartKind.Floor => "floor",
            PartKind.Roof or PartKind.RoofPart => "roof",
            PartKind.Stairs => "stairs",
            PartKind.Railing => "railing",
            PartKind.Column => "columns",
            PartKind.Array => "array",
            PartKind.Cutter => "cutter",
            PartKind.Moulding => "moulding",
            PartKind.Rug => "rug",
            PartKind.Room => "room",
            PartKind.Furniture => "furniture",
            _ => "styles",
        };

        bool roomsTab;

        /// <summary>Buildings and room templates: save the selected one, click one to place it (on its own, not linked).</summary>
        void BuildingsTab()
        {
            roomsTab = GUILayout.Toolbar(roomsTab ? 1 : 0, new[] { "Buildings", "Room Templates" }, EditorStyles.miniButton) == 1;
            var building = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<Building>() : null;
            var rooms = Selection.gameObjects.Select(g => g.GetComponentInParent<BuilderRoom>()).Where(r => r != null).Distinct().ToList();
            if (!roomsTab)
            {
                var plan = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<BuildingData>() : null; // M7.7
                if (plan != null)
                {
                    if (GUILayout.Button($"Save {plan.name} As A 3.0 Building Preset"))
                        EditorGUIUtility.PingObject(PlanPresets.SaveBuilding(plan, plan.name)); // materials that are not assets are left out (Skip)
                }
                else
                using (new EditorGUI.DisabledScope(building == null))
                    if (GUILayout.Button(building != null ? $"Save {building.name} As A Building Preset" : "Select a building to save it as a preset"))
                        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(BuildingPresets.SaveBuilding(building, building.name)));
                EditorGUILayout.LabelField("Click one to place it at the middle of the Scene view; each copy is edited on its own.", EditorStyles.centeredGreyMiniLabel);
            }
            else if (Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInParent<BuildingData>() is BuildingData pd)
            {
                // M7.9c: a 3.0 building's room (the selected one, else every room of its active level)
                DirectEdit.SelectedPart(out var sd, out var sel);
                var picked = sd == pd && BuildingPlanOps.Room(pd.Plan, sel) != null ? new List<PartId> { sel }
                    : pd.Plan.rooms.Where(r => r.level == BuilderContext.ActiveLevelId).Select(r => r.id).ToList();
                using (new EditorGUI.DisabledScope(picked.Count == 0))
                    if (GUILayout.Button(picked.Count == 1 ? "Save The Selected 3.0 Room As A Template" : picked.Count > 1 ? $"Save The Level's {picked.Count} Rooms As A Template" : "Select a 3.0 room to save it as a template"))
                    {
                        var t = PlanRoomTemplates.Save(pd, picked, picked.Count == 1 ? BuildingPlanOps.Room(pd.Plan, picked[0]).name : pd.name + " Rooms");
                        if (t != null) EditorGUIUtility.PingObject(t);
                    }
                EditorGUILayout.LabelField("Click a 3.0 template, then click in the Scene view: R turns it, X / Z mirror it, Esc stops.", EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                using (new EditorGUI.DisabledScope(rooms.Count == 0))
                    if (GUILayout.Button(rooms.Count > 0 ? $"Save The {rooms.Count} Selected Room(s) As A Template" : "Select rooms to save them as a template"))
                        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(BuildingPresets.SaveRooms(rooms, rooms.Count == 1 ? rooms[0].name : rooms[0].name + " Group")));
                var level = PlaceLevel();
                EditorGUILayout.LabelField(level != null ? $"Click one to place it on {level.name} at the middle of the Scene view." : "Select a building or a level to place a template on it.",
                    EditorStyles.centeredGreyMiniLabel);
            }
            presetSearch = EditorGUILayout.TextField(presetSearch, EditorStyles.toolbarSearchField);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var list = BuildingPresets.All(roomsTab ? BuildingPresets.Rooms : BuildingPresets.Buildings).Where(p => Matches(p.name, presetSearch)).ToList();
            if (list.Count == 0) EditorGUILayout.HelpBox(roomsTab ? "No room templates yet." : "No building presets yet.", MessageType.None);
            Grid(list.Count, 170f, 170f, (i, r) =>
            {
                var p = list[i];
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 44);
                var pic = BuildingPresets.PictureOf(p);
                if (pic != null) GUI.DrawTexture(img, pic, ScaleMode.ScaleToFit);
                else EditorGUI.DrawRect(img, new Color(0.2f, 0.2f, 0.22f));
                GUI.Label(new Rect(r.x, r.yMax - 40, r.width, 18), p.name, EditorStyles.centeredGreyMiniLabel);
                GUI.Label(new Rect(r.x, r.yMax - 24, r.width, 18), BuildingPresets.Info(p), EditorStyles.centeredGreyMiniLabel);
                Interact(r, null, () => Place(p));
            });
            if (roomsTab)
            {
                // M7.9c: 3.0 room templates: placed by a click in the Scene view
                var temps = PlanRoomTemplates.All().Where(p => Matches(p.name, presetSearch)).ToList();
                if (temps.Count > 0) EditorGUILayout.LabelField("3.0 Room Templates", EditorStyles.boldLabel);
                Grid(temps.Count, 170f, 60f, (i, r) =>
                {
                    var p = temps[i];
                    EditorGUI.DrawRect(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), new Color(0.2f, 0.2f, 0.22f));
                    GUI.Label(new Rect(r.x, r.y + 12, r.width, 18), p.name, EditorStyles.centeredGreyMiniLabel);
                    GUI.Label(new Rect(r.x, r.y + 30, r.width, 18), $"3.0 Â· {p.rooms.Count} room(s)", EditorStyles.centeredGreyMiniLabel);
                    Interact(r, p, () => PlanTemplatePlacer.Start(p));
                });
            }
            if (!roomsTab)
            {
                // M7.7: 3.0 building presets (a plan each): placed on their own
                var plans = PlanPresets.Buildings().Where(p => Matches(p.name, presetSearch)).ToList();
                if (plans.Count > 0) EditorGUILayout.LabelField("3.0 Buildings", EditorStyles.boldLabel);
                Grid(plans.Count, 170f, 60f, (i, r) =>
                {
                    var p = plans[i];
                    EditorGUI.DrawRect(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), new Color(0.2f, 0.2f, 0.22f));
                    GUI.Label(new Rect(r.x, r.y + 12, r.width, 18), p.name, EditorStyles.centeredGreyMiniLabel);
                    GUI.Label(new Rect(r.x, r.y + 30, r.width, 18), "3.0", EditorStyles.centeredGreyMiniLabel);
                    Interact(r, null, () =>
                    {
                        var view = SceneView.lastActiveSceneView;
                        var at = view != null ? view.pivot : Vector3.zero;
                        var placed = PlanPresets.Place(p, new Vector3(Mathf.Round(at.x), 0f, Mathf.Round(at.z)));
                        if (placed != null) Selection.activeGameObject = placed.gameObject;
                    });
                });
            }
            EditorGUILayout.EndScrollView();
        }

        /// <summary>The level a room template goes on: the selected level, or the selected building's active level.</summary>
        static BuildingLevel PlaceLevel()
        {
            var go = Selection.activeGameObject;
            if (go == null) return null;
            var level = go.GetComponentInParent<BuildingLevel>();
            if (level != null) return level;
            var b = go.GetComponentInParent<Building>();
            return b != null ? b.ActiveLevel : null;
        }

        void Place(GameObject preset)
        {
            var view = SceneView.lastActiveSceneView;
            var at = view != null ? view.pivot : Vector3.zero;
            at = new Vector3(Mathf.Round(at.x), 0f, Mathf.Round(at.z));
            if (!roomsTab) Selection.activeGameObject = BuildingPresets.PlaceBuilding(preset, at);
            else if (PlaceLevel() is BuildingLevel level)
                Selection.objects = BuildingPresets.PlaceRooms(preset, level, at).Select(r => (Object)r.gameObject).ToArray();
        }

        void Openings()
        {
            const float w = 160f, h = 150f;
            var defs = Library.Openings.Where(d => In(d.category, d.name) && Matches(d.name, search)).ToList();
            Grid(defs.Count, w, h, (i, r) =>
            {
                var d = defs[i];
                var prefab = Library.Prefab(d.name);
                var icon = Library.Icon(d.name);
                if (Hosted)
                {
                    var pic = new Rect(r.x, r.y, r.width, r.width);
                    bool on = prefab != null && UnityEditor.EditorTools.ToolManager.activeToolType == typeof(PlaceOpeningsTool) && PlaceOpeningsTool.Prefab == prefab;
                    FurnitureCatalog.Card(pic, new Rect(r.x, pic.yMax + 1f, r.width, 16f), icon, new GUIContent(d.name, d.category), r.Contains(Event.current.mousePosition), on);
                    Star(pic, d.name);
                    Interact(pic, prefab, () => { if (prefab != null) PlaceOpeningsTool.Use(prefab); }, false);
                    return;
                }
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 26);
                EditorGUI.DrawRect(img, new Color(0.16f, 0.16f, 0.17f));
                if (icon != null) GUI.DrawTexture(img, icon, ScaleMode.ScaleToFit);
                GUI.Label(new Rect(r.x, r.yMax - 22, r.width, 20), d.name, EditorStyles.centeredGreyMiniLabel);
                Star(r, d.name);
                Interact(r, prefab, () => { if (prefab != null) PlaceOpeningsTool.Use(prefab); });
            });
        }

        void Materials()
        {
            const float w = 110f, h = 128f;
            if (category == "Mine") { MyMaterials(w, h); return; }
            if (category == "Recent") { MaterialGrid(Recent().Where(m => Matches(m.name, search)).ToList(), w, h); return; }
            var defs = Library.Materials.Where(d => In(d.category, d.name) && Matches(d.name, search)).ToList();
            Grid(defs.Count, w, h, (i, r) =>
            {
                var d = defs[i];
                var m = Library.Mat(d.name);
                if (Hosted)
                {
                    var pic = new Rect(r.x, r.y, r.width, r.width);
                    var tex = m != null ? AssetPreview.GetAssetPreview(m) : null;
                    if (tex == null && m != null && Ids.PreviewLoading(m)) Redraw();
                    FurnitureCatalog.Card(pic, new Rect(r.x, pic.yMax + 1f, r.width, 16f), tex, new GUIContent(d.name, d.category), r.Contains(Event.current.mousePosition), m != null && Selection.activeObject == m);
                    if (tex == null && Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(pic.x + 1, pic.y + 1, pic.width - 2, pic.height - 2), d.tint);
                    Star(pic, d.name);
                    Interact(pic, m, () => { if (m != null) { Selection.activeObject = m; EditorGUIUtility.PingObject(m); Remember(m); } }, false);
                    return;
                }
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.width - 8);
                var preview = m != null ? AssetPreview.GetAssetPreview(m) : null;
                if (preview != null) GUI.DrawTexture(img, preview, ScaleMode.ScaleToFit);
                else { EditorGUI.DrawRect(img, d.tint); if (m != null && Ids.PreviewLoading(m)) Redraw(); }
                GUI.Label(new Rect(r.x, r.yMax - 22, r.width, 20), d.name, EditorStyles.centeredGreyMiniLabel);
                Star(r, d.name);
                Interact(r, m, () => { if (m != null) { Selection.activeObject = m; EditorGUIUtility.PingObject(m); Remember(m); } });
            });
        }

        /// <summary>Your materials: drop materials or textures here to add them (a texture becomes a material).</summary>
        void MyMaterials(float w, float h)
        {
            rules = EditorGUILayout.Foldout(rules, "What makes a good material", true);
            if (rules)
            {
                var s = BuilderSettings.instance;
                float tile = s.defaultTextureSize / Mathf.Max(1f, s.texelDensity);
                EditorGUILayout.HelpBox(
                    "â€¢ Seamless (tileable): its left edge carries on into its right edge and its top into its bottom. Walls and floors repeat it many times, so any seam shows.\n" +
                    $"â€¢ Real size: one repeat covers its size in pixels Ã· the texel density. At {s.texelDensity:0} px/m a {s.defaultTextureSize} px texture covers {tile:0.##} m, so a {s.defaultTextureSize} px brick texture should show {tile:0.##} m of wall. Another size: add a Material Rule (Project Settings > Basic Builder) with its size in metres.\n" +
                    "â€¢ Square and a power of two: 512, 1024, 2048 px.\n" +
                    "â€¢ Wrap Mode Repeat (the import default), no lighting or shadows painted in: the scene lights it.\n" +
                    "â€¢ A normal map next to it, named like it plus _Normal or _N, is found and set up when you drop the texture.\n" +
                    "â€¢ Drop a texture: a material of this project's render pipeline is made. Drop a material: it is copied here.", MessageType.None);
                if (GUILayout.Button("Open Material Rules", EditorStyles.miniButton)) SettingsService.OpenProjectSettings(BuilderSettingsProvider.Path);
            }
            var drop = GUILayoutUtility.GetRect(0f, 44f, GUILayout.ExpandWidth(true));
            GUI.Box(drop, "Drop materials or textures here to add them", EditorStyles.helpBox);
            var e = Event.current;
            if ((e.type == EventType.DragUpdated || e.type == EventType.DragPerform) && drop.Contains(e.mousePosition))
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (e.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    UvTestScene.EnsureFolder(Library.MyFolder);
                    foreach (var o in DragAndDrop.objectReferences)
                    {
                        if (o is Texture2D tex) Library.MaterialFromTexture(tex);
                        else if (o is Material mat && !AssetDatabase.GetAssetPath(mat).StartsWith(Library.MyFolder))
                            AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(mat), AssetDatabase.GenerateUniqueAssetPath($"{Library.MyFolder}/{mat.name}.mat"));
                    }
                }
                e.Use();
            }
            var mine = Library.MyMaterials().Where(m => Matches(m.name, search)).ToList();
            Grid(mine.Count, w, h, (i, r) =>
            {
                var m = mine[i];
                if (Tile(r, m)) return;
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.width - 8);
                var preview = AssetPreview.GetAssetPreview(m);
                if (preview != null) GUI.DrawTexture(img, preview, ScaleMode.ScaleToFit);
                else if (Ids.PreviewLoading(m)) Redraw();
                GUI.Label(new Rect(r.x, r.yMax - 22, r.width, 20), m.name, EditorStyles.centeredGreyMiniLabel);
                Interact(r, m, () => { Selection.activeObject = m; EditorGUIUtility.PingObject(m); Remember(m); });
            });
        }

        string presetSearch = "";
        bool rules;

        // M10.6: a material's tile in the Basic Builder window (false: not in it, drawn as before)
        bool Tile(Rect r, Material m)
        {
            if (!Hosted) return false;
            var pic = new Rect(r.x, r.y, r.width, r.width);
            var tex = AssetPreview.GetAssetPreview(m);
            if (tex == null && Ids.PreviewLoading(m)) Redraw();
            FurnitureCatalog.Card(pic, new Rect(r.x, pic.yMax + 1f, r.width, 16f), tex, new GUIContent(m.name), r.Contains(Event.current.mousePosition), Selection.activeObject == m);
            Interact(pic, m, () => { Selection.activeObject = m; EditorGUIUtility.PingObject(m); Remember(m); }, false);
            return true;
        }

        /// <summary>Case-blind search in names (all words must appear).</summary>
        internal static bool Matches(string name, string query) =>
            string.IsNullOrWhiteSpace(query) || query.Split(' ').All(q => name.IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0);

        const string RecentPref = "BasicBuilder.Library.Recent";

        /// <summary>The materials last picked or dragged from the Library, newest first.</summary>
        internal static List<Material> Recent() =>
            EditorPrefs.GetString(RecentPref, "").Split('|').Where(g => g.Length > 0)
                .Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).Where(m => m != null).ToList();

        internal static void Remember(Material m)
        {
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(m));
            if (string.IsNullOrEmpty(guid)) return;
            var l = EditorPrefs.GetString(RecentPref, "").Split('|').Where(g => g.Length > 0 && g != guid).ToList();
            l.Insert(0, guid);
            EditorPrefs.SetString(RecentPref, string.Join("|", l.Take(12)));
        }

        void MaterialGrid(List<Material> list, float w, float h)
        {
            if (list.Count == 0) { EditorGUILayout.HelpBox("Materials you pick or drag from the Library show up here.", MessageType.None); return; }
            Grid(list.Count, w, h, (i, r) =>
            {
                var m = list[i];
                if (Tile(r, m)) return;
                var img = new Rect(r.x + 4, r.y + 4, r.width - 8, r.width - 8);
                var preview = AssetPreview.GetAssetPreview(m);
                if (preview != null) GUI.DrawTexture(img, preview, ScaleMode.ScaleToFit);
                else if (Ids.PreviewLoading(m)) Redraw();
                GUI.Label(new Rect(r.x, r.yMax - 22, r.width, 20), m.name, EditorStyles.centeredGreyMiniLabel);
                Interact(r, m, () => { Selection.activeObject = m; EditorGUIUtility.PingObject(m); Remember(m); });
            });
        }

        /// <summary>Lays out cells in rows that fit the window.</summary>
        void Grid(int count, float w, float h, System.Action<int, Rect> cell)
        {
            if (Hosted)
            {
                // M10.6: the furniture catalogue's columns and sizes (the window scrolls; every tile drawn)
                var (columns, size) = FurnitureCatalog.Layout(hostWidth);
                float row = size + 18f + FurnitureCatalog.Gap;
                var at = GUILayoutUtility.GetRect(hostWidth, ((count + columns - 1) / columns) * row);
                for (int i = 0; i < count; i++) cell(i, new Rect(at.x + (i % columns) * (size + FurnitureCatalog.Gap), at.y + (i / columns) * row, size, size + 18f));
                return;
            }
            int cols = Mathf.Max(1, Mathf.FloorToInt((Area.width - 20f) / w));
            int rows = (count + cols - 1) / cols;
            var area = GUILayoutUtility.GetRect(cols * w, rows * h);
            // only the cells in view: the others would load their assets and ask for previews for nothing
            float top = scroll.y, bottom = scroll.y + Area.height;
            for (int i = 0; i < count; i++)
            {
                var r = new Rect(area.x + (i % cols) * w, area.y + (i / cols) * h, w - 4f, h - 4f);
                if (r.yMax >= top && r.y <= bottom) cell(i, r);
            }
        }

        // ------------------------------------------------------------------ favorites (kept on this computer, for every project)

        const string FavoritesKey = "BasicBuilder.Library.Favorites";

        internal static HashSet<string> Favorites =>
            new HashSet<string>(EditorPrefs.GetString(FavoritesKey, "").Split(new[] { '|' }, System.StringSplitOptions.RemoveEmptyEntries));

        internal static void SetFavorite(string name, bool on)
        {
            var f = Favorites;
            if (on) f.Add(name); else f.Remove(name);
            EditorPrefs.SetString(FavoritesKey, string.Join("|", f.OrderBy(x => x)));
        }

        bool In(string itemCategory, string name) => category == "All" || category == "Favorites" ? category == "All" || Favorites.Contains(name) : itemCategory == category;

        /// <summary>A star in a cell's corner: click it to add or remove a favorite (before the cell takes the click).</summary>
        void Star(Rect r, string name)
        {
            bool on = Favorites.Contains(name);
            var s = new Rect(r.xMax - 22f, r.y + 4f, 18f, 18f);
            if (!on && !r.Contains(Event.current.mousePosition)) return;
            var c = GUI.color;
            GUI.color = on ? new Color(1f, 0.75f, 0.2f) : new Color(1f, 1f, 1f, 0.6f);
            if (GUI.Button(s, new GUIContent(on ? "â˜…" : "â˜†", on ? "Remove from favorites" : "Add to favorites"), EditorStyles.boldLabel)) { SetFavorite(name, !on); Redraw(); }
            GUI.color = c;
        }

        /// <summary>Click (the action) or drag (the asset) from a cell.</summary>
        static void Interact(Rect r, Object asset, System.Action click, bool line = true)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive, r);
            if (line && r.Contains(e.mousePosition)) EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2f), new Color(1f, 0.55f, 0.15f));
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
                    if (asset is Material dm) Remember(dm);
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
