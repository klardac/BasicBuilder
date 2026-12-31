using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.5: the furniture catalogue of the Basic Builder window: every generated model as a picture (one camera angle, a
    /// neutral back, soft light), by category and style, with All, Favorites and Recent and the window's search. A click adds
    /// the model to the selected room (or, a piece of furniture selected, makes it that model); a drag puts it on the floor it
    /// is let go over.
    /// </summary>
    internal static class FurnitureCatalog
    {
        internal enum Shelf { All, Favorites, Recent }

        const string FavoritesPref = "BasicBuilder.Furniture.Favorites", RecentPref = "BasicBuilder.Furniture.Recent";
        const string ShelfPref = "BasicBuilder.Furniture.Shelf", CategoryPref = "BasicBuilder.Furniture.Category", StylePref = "BasicBuilder.Furniture.Style";
        internal const string DragKey = "BasicBuilder.Furniture";
        internal const float MinTile = 96f, Tile = 136f, MaxTile = 160f, Gap = 8f;

        static Shelf shelf { get => (Shelf)EditorPrefs.GetInt(ShelfPref, 0); set => EditorPrefs.SetInt(ShelfPref, (int)value); }
        static int category { get => EditorPrefs.GetInt(CategoryPref, -1); set => EditorPrefs.SetInt(CategoryPref, value); } // -1: every category
        internal static int Style { get => Mathf.Clamp(EditorPrefs.GetInt(StylePref, 0), 0, FurnitureMesher.Styles - 1); set => EditorPrefs.SetInt(StylePref, value); }
        static FurnitureType? picked;

        // ------------------------------------------------------------------ favourites and recent

        static List<FurnitureType> Read(string pref)
        {
            var l = new List<FurnitureType>();
            foreach (var s in EditorPrefs.GetString(pref, "").Split(','))
                if (Enum.TryParse(s, out FurnitureType t) && Enum.IsDefined(typeof(FurnitureType), t) && !l.Contains(t)) l.Add(t);
            return l;
        }

        static void Write(string pref, List<FurnitureType> l) => EditorPrefs.SetString(pref, string.Join(",", l));

        internal static bool Favorite(FurnitureType t) => Read(FavoritesPref).Contains(t);

        internal static void SetFavorite(FurnitureType t, bool on)
        {
            var l = Read(FavoritesPref);
            l.Remove(t);
            if (on) l.Add(t);
            Write(FavoritesPref, l);
        }

        /// <summary>The models used last, newest first (twelve).</summary>
        internal static List<FurnitureType> Recent() => Read(RecentPref);

        internal static void Used(FurnitureType t)
        {
            var l = Read(RecentPref);
            l.Remove(t);
            l.Insert(0, t);
            if (l.Count > 12) l.RemoveRange(12, l.Count - 12);
            Write(RecentPref, l);
        }

        internal static string Name(FurnitureType t) => ObjectNames.NicifyVariableName(t.ToString());

        /// <summary>The models shown: the shelf's, of the category, whose name or category has the search's words.</summary>
        internal static List<FurnitureType> Shown(Shelf on, int inCategory, string search)
        {
            IEnumerable<FurnitureType> from = on == Shelf.Favorites ? Read(FavoritesPref) : on == Shelf.Recent ? Recent() : (IEnumerable<FurnitureType>)Enum.GetValues(typeof(FurnitureType));
            var l = new List<FurnitureType>();
            foreach (var t in from)
            {
                if (inCategory >= 0 && FurnitureMesher.Category(t) != inCategory) continue;
                if (!Matches(Name(t) + " " + FurnitureMesher.Categories[FurnitureMesher.Category(t)], search)) continue;
                l.Add(t);
            }
            return l;
        }

        /// <summary>Whether every word of a search is in a text (case ignored; an empty search: yes).</summary>
        internal static bool Matches(string text, string search)
        {
            if (string.IsNullOrWhiteSpace(search)) return true;
            foreach (var w in search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (text.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        /// <summary>Columns and tile size for a width: as many columns of at least <see cref="Tile"/> as fit (never under <see cref="MinTile"/>), the tiles sharing what is left (at most <see cref="MaxTile"/>).</summary>
        internal static (int columns, float size) Layout(float width)
        {
            int cols = Mathf.Max(1, Mathf.FloorToInt((width + Gap) / (Tile + Gap)));
            float size = (width - Gap * (cols - 1)) / cols;
            if (size > MaxTile) { cols = Mathf.Max(1, Mathf.FloorToInt((width + Gap) / (MaxTile + Gap))); size = Mathf.Min(MaxTile, (width - Gap * (cols - 1)) / cols); }
            return (cols, Mathf.Max(MinTile, size));
        }

        // ------------------------------------------------------------------ pictures

        static readonly Dictionary<(FurnitureType, int, bool), Texture2D> pictures = new Dictionary<(FurnitureType, int, bool), Texture2D>();
        static PreviewRenderUtility stage;
        const int PictureSize = 256;

        /// <summary>A model's picture in a style (made once, kept for the session).</summary>
        internal static Texture2D Picture(FurnitureType t, int style)
        {
            bool dark = EditorGUIUtility.isProSkin;
            if (pictures.TryGetValue((t, style, dark), out var tex) && tex != null) return tex;
            tex = Render(t, style, dark);
            if (tex != null) pictures[(t, style, dark)] = tex;
            return tex;
        }

        static void Stage()
        {
            if (stage != null) return;
            stage = new PreviewRenderUtility();
            AssemblyReloadEvents.beforeAssemblyReload += () => { stage?.Cleanup(); stage = null; };
        }

        // the catalogue's light: a key from the front left and a fill from the right, a bright ambient (M10.6: more fill, for
        // the walnut and charcoal pieces)
        static void Light()
        {
            stage.lights[0].intensity = 1.15f;
            stage.lights[0].transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            stage.lights[1].intensity = 0.95f;
            stage.lights[1].transform.rotation = Quaternion.Euler(25f, 150f, 0f);
            stage.ambientColor = new Color(0.58f, 0.58f, 0.6f);
        }

        static Texture2D Render(FurnitureType t, int style, bool dark)
        {
            Stage();
            var model = new PlanFurnitureModel { type = t, size = FurnitureMesher.DefaultSize(t), style = style, seed = 5 };
            var mb = new MeshBuilder { keepPrimitives = false };
            FurnitureMesher.Build(mb, model);
            var mesh = mb.ToMesh(t.ToString(), null, false);
            try
            {
                var s = model.size;
                float r = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                var cam = stage.camera;
                cam.fieldOfView = 30f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 100f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Back(dark); // neutral, a little lighter than the window (M10.6: dark pieces stand out)
                // the catalogue sheets' angle: front right, from above
                cam.transform.position = new Vector3(r * 1.5f, s.y * 0.5f + r * 1.1f, r * 2.6f);
                cam.transform.LookAt(new Vector3(0f, s.y * 0.45f, 0f));
                Light();
                stage.BeginStaticPreview(new Rect(0, 0, PictureSize, PictureSize));
                var mats = PlanFurnitureDraw.DefaultMaterials(style);
                for (int i = 0; i < mesh.subMeshCount; i++) stage.DrawMesh(mesh, Matrix4x4.identity, mats[Mathf.Min(i, mats.Length - 1)], i);
                stage.Render(true);
                return stage.EndStaticPreview();
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        // ------------------------------------------------------------------ what a click does

        /// <summary>
        /// What a click on a model does now: a piece of furniture selected, it becomes the model (its place kept); a room
        /// selected (or a piece in one): the model is added to it. Neither, or no free place in the room: "Placing" (M10.5b:
        /// the model follows the mouse until a click on a floor, with why).
        /// </summary>
        internal static string Click(FurnitureType t, int style, out string why, bool replace = false)
        {
            why = null;
            if (DirectEdit.SelectedPart(out var d, out var id) && d != null && d.TryFind(id, out var part))
            {
                // M10.9: only Shift+click replaces the selected piece (a plain click did, by accident): a plain click adds one to its room
                if (replace && part.kind == PartKind.Furniture && d.Plan.furniture[part.index].source == FurnitureSource.Generated)
                {
                    PlanEdits.Edit(d, "Replace Furniture", p =>
                    {
                        if (!(BuildingPlanOps.Furniture(p, id) is PlanFurniture f)) return false;
                        f.model.type = t;
                        f.model.style = style;
                        f.model.size = FurnitureMesher.DefaultSize(t);
                        if (f.anchor == FurnitureAnchor.Floor) f.height = FurnitureMesher.MountHeight(t);
                        return true;
                    });
                    Used(t);
                    return "Replaced";
                }
                var room = part.kind == PartKind.Room ? id : part.kind == PartKind.Furniture ? d.Plan.furniture[part.index].room : PartId.None;
                if (!room.IsNone)
                {
                    if (!PlanFurnitureRules.AddToRoom(d, room, t, style).IsNone) { Used(t); return "Added"; }
                    if (PlanFurnitureRules.NoPlace != null) { why = PlanFurnitureRules.NoPlace; Place(t, style, why); return "Placing"; }
                }
            }
            why = "Click a floor in the Scene view to place it (Esc: stop). A room selected takes it at once.";
            Place(t, style, why);
            return "Placing";
        }

        /// <summary>M10.5b: the model waiting for a click on a floor, its box shown under the mouse (Esc or a right click: stop).</summary>
        internal static (FurnitureType type, int style)? Placing;

        internal static void Place(FurnitureType t, int style, string why)
        {
            Placing = (t, style);
            var v = SceneView.lastActiveSceneView;
            if (v == null) return;
            v.ShowNotification(new GUIContent(why), 4);
            v.Repaint();
        }

        static void PlaceGui(SceneView view, Event e)
        {
            var (t, style) = Placing.Value;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(control);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape || e.type == EventType.MouseDown && e.button == 1)
            {
                Placing = null;
                e.Use();
                view.Repaint();
                return;
            }
            if (e.type == EventType.MouseMove) view.Repaint();
            if (e.alt || Tools.current == Tool.View) return; // orbiting and panning still the camera's
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            bool floor = PlanPicking.Pick(ray, view.camera, out var d, out var target, out _) && target.IsFloor;
            if (e.type == EventType.Repaint)
            {
                if (floor)
                {
                    var size = FurnitureMesher.DefaultSize(t);
                    using (new Handles.DrawingScope(DirectEdit.Accent, d.transform.localToWorldMatrix * Matrix4x4.Translate(target.local)))
                        Handles.DrawWireCube(Vector3.up * size.y * 0.5f, size);
                }
                Handles.BeginGUI();
                var tip = new GUIContent($"Place {ObjectNames.NicifyVariableName(t.ToString())}: click a floor. Esc: stop");
                var r = new Rect(e.mousePosition + new Vector2(16f, 16f), EditorStyles.helpBox.CalcSize(tip));
                GUI.Label(r, tip, EditorStyles.helpBox);
                Handles.EndGUI();
            }
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (floor && Drop(ray, view.camera, t, style)) Placing = null;
                else view.ShowNotification(new GUIContent("No floor here: click a floor to place it (Esc: stop)."), 2);
                e.Use();
            }
        }

        /// <summary>A drop on the Scene view: the model on the floor under the mouse (one Undo step, selected). False: no floor there.</summary>
        internal static bool Drop(Ray ray, Camera cam, FurnitureType t, int style)
        {
            if (!PlanPicking.Pick(ray, cam, out var d, out var target, out _) || !target.IsFloor || target.floor < 0 || target.floor >= d.Plan.floors.Count) return false;
            var level = d.Plan.floors[target.floor].level;
            bool ok = !PlanFurnitureRules.AddAt(d, level, new Vector2(target.local.x, target.local.z), t, style).IsNone;
            if (ok) Used(t);
            return ok;
        }

        [InitializeOnLoadMethod]
        static void Hooks() => SceneView.duringSceneGui += OnScene;

        static void OnScene(SceneView view)
        {
            var e = Event.current;
            if (Placing.HasValue && e.type != EventType.DragUpdated && e.type != EventType.DragPerform) { PlaceGui(view, e); return; }
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            if (!(DragAndDrop.GetGenericData(DragKey) is ValueTuple<FurnitureType, int> dragged)) return;
            var (t, style) = dragged;
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            bool floor = PlanPicking.Pick(ray, view.camera, out _, out var target, out _) && target.IsFloor;
            DragAndDrop.visualMode = floor ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            if (e.type == EventType.DragPerform && floor)
            {
                DragAndDrop.AcceptDrag();
                Drop(ray, view.camera, t, style);
                DragAndDrop.SetGenericData(DragKey, null);
            }
            e.Use();
        }

        // ------------------------------------------------------------------ the panel

        static readonly string[] ShelfNames = { "All", "Favorites", "Recent" };

        /// <summary>The catalogue in the window's panel, <paramref name="width"/> wide.</summary>
        internal static void Draw(EditorWindow host, float width, string search, bool controls = true)
        {
            if (!controls) { Grid(host, width, Shown(Shelf.All, -1, search)); return; } // the search's results: every model that matches
            int s = GUILayout.Toolbar((int)shelf, ShelfNames, EditorStyles.miniButton, GUILayout.Width(Mathf.Min(width, 260f)));
            if (s != (int)shelf) shelf = (Shelf)s;
            using (new EditorGUILayout.HorizontalScope())
            {
                var cats = new string[FurnitureMesher.Categories.Length + 1];
                cats[0] = "Every Category";
                Array.Copy(FurnitureMesher.Categories, 0, cats, 1, FurnitureMesher.Categories.Length);
                int c = EditorGUILayout.Popup(category + 1, cats, GUILayout.Width(Mathf.Min(150f, width * 0.5f - 4f))) - 1;
                if (c != category) category = c;
                int st = EditorGUILayout.Popup(Style, FurnitureMesher.StyleNames, GUILayout.Width(Mathf.Min(120f, width * 0.5f - 4f)));
                if (st != Style) Style = st;
            }
            bool replacing = DirectEdit.SelectedPart(out var sd, out var sid) && sd != null && sd.TryFind(sid, out var sp) && sp.kind == PartKind.Furniture;
            EditorGUILayout.LabelField(replacing ? "Click: a new one in its room. Shift+click: the selected piece becomes the model. Drag: onto a floor." : "Click: into the selected room. Drag: onto a floor.", EditorStyles.miniLabel);
            var list = Shown(shelf, category, search);
            if (list.Count == 0)
            {
                EditorGUILayout.HelpBox(shelf == Shelf.Favorites ? "No favourites yet: click a model's star." : shelf == Shelf.Recent ? "Nothing used yet." : "No model matches.", MessageType.None);
                return;
            }
            Grid(host, width, list);
        }

        static void Grid(EditorWindow host, float width, List<FurnitureType> list)
        {
            var (cols, size) = Layout(width);
            float label = 18f;
            int rows = (list.Count + cols - 1) / cols;
            var area = GUILayoutUtility.GetRect(width, rows * (size + label + Gap));
            var e = Event.current;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                var r = new Rect(area.x + (i % cols) * (size + Gap), area.y + (i / cols) * (size + label + Gap), size, size + label);
                DrawTile(host, r, size, t, e);
            }
        }

        static void DrawTile(EditorWindow host, Rect r, float size, FurnitureType t, Event e)
        {
            var pic = new Rect(r.x, r.y, size, size);
            var star = new Rect(pic.xMax - 22f, pic.y + 3f, 20f, 18f);
            bool hover = r.Contains(e.mousePosition);
            bool on = picked == t;
            Card(pic, new Rect(r.x, pic.yMax + 1f, r.width, 16f), e.type == EventType.Repaint ? Picture(t, Style) : null, new GUIContent(Name(t), FurnitureMesher.Categories[FurnitureMesher.Category(t)]), hover, on);
            bool fav = Favorite(t);
            if (hover || fav)
            {
                bool now = GUI.Toggle(star, fav, new GUIContent(fav ? "★" : "☆", fav ? "A favourite: click to take it off." : "Make it a favourite."), StarStyle);
                if (now != fav) { SetFavorite(t, now); host.Repaint(); }
            }
            int control = GUIUtility.GetControlID(FocusType.Passive, pic);
            switch (e.GetTypeForControl(control))
            {
                case EventType.MouseDown when e.button == 0 && pic.Contains(e.mousePosition) && !star.Contains(e.mousePosition):
                    GUIUtility.hotControl = control;
                    picked = t;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == control:
                    GUIUtility.hotControl = 0;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new UnityEngine.Object[0];
                    DragAndDrop.SetGenericData(DragKey, (t, Style));
                    DragAndDrop.StartDrag(Name(t));
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == control:
                    GUIUtility.hotControl = 0;
                    if (pic.Contains(e.mousePosition) && Click(t, Style, out var why, e.shift) == "Placing") host.ShowNotification(new GUIContent(why), 2.5);
                    e.Use();
                    break;
                case EventType.MouseMove when r.Contains(e.mousePosition):
                    host.Repaint();
                    break;
            }
        }

        static GUIStyle centered, starStyle;
        static GUIStyle Centered => centered ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
        static GUIStyle StarStyle => starStyle ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = 14, normal = { textColor = new Color(1f, 0.78f, 0.2f) }, onNormal = { textColor = new Color(1f, 0.78f, 0.2f) } };

        /// <summary>The tiles' back: neutral, a little lighter than the window.</summary>
        internal static Color Back(bool dark) => dark ? new Color(0.31f, 0.32f, 0.34f) : new Color(0.87f, 0.88f, 0.89f);

        /// <summary>
        /// M10.6: a tile of every catalogue (furniture, openings, materials, presets): its picture on the neutral back (an icon:
        /// <paramref name="icon"/> pixels, in the middle), its name under it. Three states apart: selected (a thick accent frame,
        /// its name on the accent), hover (a faint accent frame, a lighter back), neither (a quiet frame); a favourite has its gold
        /// star (drawn by its catalogue).
        /// </summary>
        internal static void Card(Rect pic, Rect name, Texture tex, GUIContent label, bool hover, bool selected, float icon = 0f)
        {
            var e = Event.current;
            bool dark = EditorGUIUtility.isProSkin;
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(pic, Back(dark));
                if (tex != null)
                {
                    var at = icon > 0f ? new Rect(pic.center.x - icon * 0.5f, pic.center.y - icon * 0.5f, icon, icon) : pic;
                    GUI.DrawTexture(at, tex, ScaleMode.ScaleToFit);
                }
                var a = DirectEdit.Accent;
                if (hover && !selected) EditorGUI.DrawRect(pic, dark ? new Color(1f, 1f, 1f, 0.06f) : new Color(1f, 1f, 1f, 0.25f));
                if (selected) { Frame(pic, a, 2f); EditorGUI.DrawRect(name, new Color(a.r, a.g, a.b, dark ? 0.3f : 0.4f)); }
                else if (hover) Frame(pic, new Color(a.r, a.g, a.b, 0.55f), 1f);
                else Frame(pic, dark ? new Color(0f, 0f, 0f, 0.35f) : new Color(0f, 0f, 0f, 0.15f), 1f);
            }
            GUI.Label(name, label, Centered);
        }

        static void Frame(Rect r, Color c, float w)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, w), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - w, r.width, w), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, w, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - w, r.y, w, r.height), c);
        }
    }
}
