using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Search;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Basic Builder's commands in Unity's search (Ctrl+K; "bb:" shows only them, Alt+Shift+Space opens it so): the tools,
    /// the windows, the Quick Actions of what is selected, and the library's windows, doors and materials.
    /// </summary>
    internal static class CommandPalette
    {
        public const string ProviderId = "basicbuilder";

        internal struct Command
        {
            public string name, description;
            public Action run;
        }

        /// <summary>Every command there is now (the selection's actions included).</summary>
        internal static List<Command> All()
        {
            var list = new List<Command>();
            void Add(string name, string description, Action run) => list.Add(new Command { name = name, description = description, run = run });
            Add("Draw House", "A finished house in a rectangle.", () => DrawTool.Activate(DrawTool.Mode.House));
            Add("Draw Room", "A room by two corners.", () => DrawTool.Activate(DrawTool.Mode.Room));
            Add("Draw Walls", "Walls by their corners.", () => DrawTool.Activate(DrawTool.Mode.Walls));
            Add("Draw Floor", "A floor by its corners.", () => DrawTool.Activate(DrawTool.Mode.Floor));
            Add("Draw Railing", "A railing by its corners.", () => DrawTool.Activate(DrawTool.Mode.Railing));
            Add("Place Openings", "Click walls to add windows, doors and niches.", PlaceOpeningsTool.Activate);
            Add("Place Columns", "Click to place columns.", PlaceColumnsTool.Activate);
            Add("Add Roof", "A roof on the selected closed wall, or at the view's centre.", AddRoof.Place);
            if (DrawTarget.Current().IsPlan)
            {
                // M7.6b: a 3.0 building's stairs are drawn (and spiral ones placed) as the toolbar's
                foreach (StairPreset p in Enum.GetValues(typeof(StairPreset)))
                {
                    var preset = p;
                    Add($"Draw Stairs ({ObjectNames.NicifyVariableName(p.ToString())})", "Stairs by their foot and the way up.", () => { EditorPrefs.SetInt("BasicBuilder.Draw.Stairs", (int)preset); DrawTool.Activate(DrawTool.Mode.Stairs); });
                }
                Add("Add Spiral Stairs", "Spiral stairs at the view's centre, on the active level.", AddStairs.Spiral);
            }
            else
                foreach (StairPreset p in Enum.GetValues(typeof(StairPreset)))
                {
                    var preset = p;
                    Add($"Add Stairs ({ObjectNames.NicifyVariableName(p.ToString())})", "Stairs at the view's centre.", () => Selection.activeGameObject = StairOps.Create(preset, AddStairs.Parent(out var c), c).gameObject);
                }
            Add("Mirror / Array", "Mirror the selection, or give it an array.", MirrorArrayTool.Activate);
            Add("Measure", "Click two points for their distance.", MeasureTool.Activate);
            Add("Library", "Materials, windows and doors.", LibraryWindow.Open);
            Add("Styles", "Saved windows, doors and walls.", StylesWindow.Open);
            Add("Bake", "Keep the meshes, remove the settings.", BakeWindow.Open);
            Add("History", "Large operations and backups.", HistoryWindow.Open);
            Add("Problems", "Every warning in the scene.", ProblemsWindow.Open);
            Add("Quick Start", "The steps of building a house.", QuickStartWindow.Open);
            Add("Settings", "Basic Builder's project settings.", () => SettingsService.OpenProjectSettings("Project/Basic Builder"));
            foreach (var a in QuickActions.For(Selection.gameObjects).Where(a => a.enabled))
                Add($"Selection: {a.label}", a.tip, a.run);
            if (Library.Installed)
            {
                foreach (var d in Library.Openings)
                {
                    string n = d.name;
                    Add($"Library: {n}", "Place it with the Place Openings tool.", () => { var p = Library.Prefab(n); if (p != null) PlaceOpeningsTool.Use(p); });
                }
                foreach (var d in Library.Materials)
                {
                    string n = d.name;
                    Add($"Library: {n}", "Select the material (drag it onto a face, or paint with I).", () => { var m = Library.Mat(n); if (m != null) { Selection.activeObject = m; EditorGUIUtility.PingObject(m); PaintTool.Current = m; } });
                }
            }
            return list;
        }

        /// <summary>The commands whose name holds every word typed (in any order), best first.</summary>
        internal static List<Command> Find(string query)
        {
            var words = (query ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return All().Where(c => words.All(w => c.name.ToLowerInvariant().Contains(w)))
                .OrderBy(c => words.Length > 0 && c.name.ToLowerInvariant().StartsWith(words[0]) ? 0 : 1).ToList();
        }

        [SearchItemProvider]
        static SearchProvider Provider() => new SearchProvider(ProviderId, "Basic Builder")
        {
            filterId = "bb:",
            priority = 40,
            showDetails = false,
            fetchItems = (context, items, provider) =>
            {
                int score = 0;
                foreach (var c in Find(context.searchQuery))
                    items.Add(provider.CreateItem(context, c.name, score++, c.name, c.description, ToolIcons.Get("walls"), c));
                return null;
            },
        };

        [SearchActionsProvider]
        static IEnumerable<SearchAction> Actions()
        {
            yield return new SearchAction(ProviderId, "run", new GUIContent("Run"), (SearchItem item) =>
            {
                if (item.data is Command c) EditorApplication.delayCall += () => c.run();
            });
        }

        [Shortcut("Basic Builder/Command Palette", KeyCode.Space, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
        static void Open() => SearchService.ShowContextual(ProviderId);
    }
}
