using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditorInternal;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The toolbar's buttons: their order, which are shown and whether they show their names (Settings > Basic Builder > Toolbar).
    /// </summary>
    internal static class ToolbarItems
    {
        /// <summary>Every button, in its first order: its id, its name in the settings and its icon.</summary>
        internal static readonly (string id, string name, string icon)[] All =
        {
            (SystemIndicator.Id, "System (Legacy 2.x / Plan 3.0)", null),
            (LevelDropdown.Id, "Level", null),
            (DrawHouse.Id, "House", "house"),
            (DrawRoom.Id, "Room", "room"),
            (DrawWalls.Id, "Walls", "walls"),
            (DrawFloor.Id, "Floor", "floor"),
            (PlaceOpenings.Id, "Openings", "openings"),
            (PartsMenu.Id, "Parts (railing, columns, stairs, roof)", "stairs"),
            (DrawRailing.Id, "Railing", "railing"),
            (PlaceColumns.Id, "Columns", "columns"),
            (AddStairs.Id, "Stairs", "stairs"),
            (AddRoof.Id, "Roof", "roof"),
            (AddCutter.Id, "Cutter", "cutter"),
            (MirrorArray.Id, "Mirror / Array", "mirror"),
            (LibraryButton.Id, "Library", "library"),
            (DetailsMenu.Id, "Details (lengths, rooms, measure)", "lengths"),
            (ViewMenu.Id, "View (isolate level, hide roofs, focus)", "fit"),
            (ShowLengths.Id, "Lengths", "lengths"),
            (ShowRooms.Id, "Rooms", "rooms"),
            (MeasureButton.Id, "Measure", "measure"),
            (Styles.Id, "Styles", "styles"),
            (Bake.Id, "Bake", "bake"),
            (Help.Id, "Help", "help"),
            (OverflowMenu.Id, "More (the buttons with no room)", null),
        };

        /// <summary>Buttons the Parts and Details menus hold: hidden until shown in the settings.</summary>
        static readonly string[] InMenus = { DrawRailing.Id, PlaceColumns.Id, AddStairs.Id, AddRoof.Id, ShowLengths.Id, ShowRooms.Id, MeasureButton.Id };

        /// <summary>Whether a button is hidden: by hand, or because a menu holds it and it was not shown by hand.</summary>
        public static bool Hidden(string id)
        {
            var s = BuilderSettings.instance;
            return s.toolbarHidden.Contains(id) || System.Array.IndexOf(InMenus, id) >= 0 && !s.toolbarShown.Contains(id);
        }

        /// <summary>The buttons in the chosen order, the hidden ones left out (or kept, for the settings' list).</summary>
        public static string[] Ordered(bool withHidden = false)
        {
            var s = BuilderSettings.instance;
            var ids = s.toolbarOrder.Where(id => All.Any(a => a.id == id)).Distinct().ToList();
            ids.AddRange(All.Select(a => a.id).Where(id => !ids.Contains(id)));
            return ids.Where(id => withHidden || !Hidden(id)).ToArray();
        }

        /// <summary>A button's icon (null when Unity has none by that name).</summary>
        public static Texture2D Icon(string id)
        {
            string name = All.FirstOrDefault(a => a.id == id).icon;
            return ToolIcons.Get(name);
        }

        /// <summary>A button's name on the bar: none when the bar shows icons only and it has one.</summary>
        public static string Text(string id, string label) => BuilderSettings.instance.toolbarIconsOnly && Icon(id) != null ? "" : label;

        /// <summary>Lays the toolbar out again after its settings changed.</summary>
        public static void Rebuild(Overlay overlay)
        {
            var f = typeof(ToolbarOverlay).GetField("m_ToolbarElementIds", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) return;
            var ids = Ordered();
            if (f.FieldType == typeof(string[])) f.SetValue(overlay, ids);
            else if (typeof(IList).IsAssignableFrom(f.FieldType)) f.SetValue(overlay, new List<string>(ids));
            else return;
            typeof(Overlay).GetMethod("RebuildContent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, System.Type.EmptyTypes, null)?.Invoke(overlay, null);
        }

        static ReorderableList list;
        static List<string> rows;

        /// <summary>The toolbar's part of the settings: icons only, and a list to show, hide and reorder the buttons.</summary>
        public static void Settings()
        {
            var s = BuilderSettings.instance;
            if (list == null)
            {
                rows = Ordered(true).ToList();
                list = new ReorderableList(rows, typeof(string), true, false, false, false) { elementHeight = 20f };
                list.drawElementCallback = (r, i, _, _) =>
                {
                    string id = rows[i];
                    var item = All.First(a => a.id == id);
                    bool shown = !Hidden(id);
                    var tex = Icon(id);
                    bool now = EditorGUI.ToggleLeft(new Rect(r.x, r.y + 1f, r.width, 18f), new GUIContent(item.name, tex), shown);
                    if (now == shown) return;
                    s.toolbarHidden.Remove(id);
                    s.toolbarShown.Remove(id);
                    if (now) s.toolbarShown.Add(id); else s.toolbarHidden.Add(id);
                    Save();
                };
                list.onReorderCallback = _ => { s.toolbarOrder = new List<string>(rows); Save(); };
            }
            list.DoLayoutList();
            if (GUILayout.Button("Reset The Toolbar", GUILayout.Width(150f)))
            {
                s.toolbarOrder.Clear();
                s.toolbarHidden.Clear();
                s.toolbarShown.Clear();
                s.toolbarIconsOnly = false;
                list = null;
                Save();
            }
        }

        static void Save()
        {
            BuilderSettings.instance.SaveSettings();
            BuilderSettings.RaiseChanged();
        }
    }
}
