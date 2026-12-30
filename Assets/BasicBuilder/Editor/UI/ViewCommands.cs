using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M10.5a: what the Scene view shows of 3.0 buildings, one click away (the toolbar's View menu, a part's ⋯ menu): roofs
    /// hidden, one level shown alone, the selected part framed, everything shown again. Unity's own gizmo and visibility settings are not touched.
    /// </summary>
    internal static class ViewCommands
    {
        /// <summary>The selected part (else the selected objects) filling the view.</summary>
        internal static void FocusSelection()
        {
            var view = SceneView.lastActiveSceneView;
            if (view == null) return;
            var pts = new List<Vector3>();
            if (DirectEdit.SelectedPart(out var d, out var id) && d != null && d.TryFind(id, out var part) && ContextToolbar.Points(d, part, pts) && pts.Count > 0)
            {
                var b = new Bounds(pts[0], Vector3.zero);
                foreach (var q in pts) b.Encapsulate(q);
                b.Expand(0.5f);
                view.Frame(b, false);
                return;
            }
            view.FrameSelected();
        }

        internal static void HideRoofs(bool on)
        {
            if (PlanMeshes.HideRoofs != on) DirectEdit.ToggleHideRoofs();
        }

        /// <summary>Only the selected building's active level shown and picked (again: every level).</summary>
        internal static void IsolateLevel()
        {
            if (PlanMeshes.IsolatedBuilding != null) { PlanMeshes.Isolate(null, default); return; }
            var d = BuilderContext.ActiveBuilding as BuildingData;
            if (d == null && DirectEdit.SelectedPart(out var sd, out _)) d = sd;
            if (d == null || !d.Usable) { SceneView.lastActiveSceneView?.ShowNotification(new GUIContent("Select a 3.0 building first."), 2f); return; }
            var level = BuilderContext.ActiveLevelId;
            if (!d.Plan.levels.Exists(l => l.id == level)) level = d.Plan.levels[0].id;
            PlanMeshes.Isolate(d, level);
        }

        /// <summary>Roofs and every level shown again.</summary>
        internal static void ShowAll()
        {
            HideRoofs(false);
            if (PlanMeshes.IsolatedBuilding != null) PlanMeshes.Isolate(null, default);
        }

        // a play or a scene change shows everything (an isolated level is for editing)
        [InitializeOnLoadMethod]
        static void Hooks()
        {
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode && PlanMeshes.IsolatedBuilding != null) PlanMeshes.Isolate(null, default); };
        }

        /// <summary>The commands as menu items (under a path, e.g. "View/").</summary>
        internal static void Fill(GenericMenu m, string path = "")
        {
            m.AddItem(new GUIContent(path + "Isolate Level"), PlanMeshes.IsolatedBuilding != null, IsolateLevel);
            m.AddItem(new GUIContent(path + "Focus Selection"), false, FocusSelection);
            m.AddItem(new GUIContent(path + "Hide Roofs"), PlanMeshes.HideRoofs, () => HideRoofs(!PlanMeshes.HideRoofs));
            m.AddItem(new GUIContent(path + "Show All"), false, ShowAll);
            m.AddSeparator(path);
            m.AddItem(new GUIContent(path + "Hide Collider Lines..."), false, ColliderLinesHelp);
        }

        /// <summary>
        /// M10.6 (Astra, B): the green lines over a selected building are Unity's collider gizmos. Basic Builder never changes
        /// Unity's Gizmos settings; this says where they are switched off (and back).
        /// </summary>
        internal const string ColliderLines =
            "The green lines over a selected building are Unity's collider gizmos (its walls' and floors' colliders). Basic Builder leaves Unity's Gizmos settings as they are.\n\n" +
            "To hide them: in the Scene view's top bar, open the Gizmos menu (the sphere's arrow), find Mesh Collider and Box Collider under Built-in Components and untick their boxes. " +
            "Tick them again to see the colliders. Or switch every gizmo off and on with the Gizmos button itself. The colliders themselves are unchanged.";

        static void ColliderLinesHelp() => EditorUtility.DisplayDialog("Hide Collider Lines", ColliderLines, "OK");
    }

    /// <summary>The View menu on the Basic Builder toolbar.</summary>
    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class ViewMenu : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/view";

        public ViewMenu()
        {
            text = ToolbarItems.Text(Id, "View");
            icon = ToolbarItems.Icon(Id);
            tooltip = "Show one level only, hide the roofs, frame the selected part, show everything again.";
            clicked += () => { var m = new GenericMenu(); ViewCommands.Fill(m); m.ShowAsContext(); };
        }
    }

    /// <summary>
    /// M10.5a: the toolbar's last button: when the view is too narrow for every button (the toolbar laid along it), the last
    /// ones are put away and this menu holds them.
    /// </summary>
    [EditorToolbarElement(Id, typeof(SceneView))]
    sealed class OverflowMenu : EditorToolbarDropdown
    {
        public const string Id = BuilderOverlay.Id + "/more";

        readonly List<VisualElement> away = new List<VisualElement>();
        readonly Dictionary<VisualElement, float> widths = new Dictionary<VisualElement, float>();
        IVisualElementScheduledItem every;

        public OverflowMenu()
        {
            text = "⋯";
            tooltip = "The buttons the view has no room for.";
            style.display = DisplayStyle.None;
            clicked += ShowMenu;
            RegisterCallback<AttachToPanelEvent>(_ => every = schedule.Execute(Fit).Every(300));
            RegisterCallback<DetachFromPanelEvent>(_ => every?.Pause());
        }

        void Fit()
        {
            var bar = parent;
            var root = panel?.visualTree;
            if (bar == null || root == null) return;
            var kids = new List<VisualElement>();
            foreach (var c in bar.Children()) if (c != this) kids.Add(c);
            float total = 0f;
            foreach (var c in kids)
            {
                // widths kept from when each was shown (a put away one has none now)
                if (c.resolvedStyle.display != DisplayStyle.None && c.layout.width > 0f) widths[c] = c.layout.width + c.resolvedStyle.marginLeft + c.resolvedStyle.marginRight;
                widths.TryGetValue(c, out float w);
                total += w;
            }
            float room = root.layout.width - 24f;
            const float mine = 30f;
            var hide = new List<VisualElement>();
            // laid along the view (docked at its top or bottom) and too long: the last ones away, the ⋯ button after the rest
            if (bar.resolvedStyle.flexDirection == FlexDirection.Row && total > room)
            {
                float used = 0f;
                foreach (var c in kids)
                {
                    widths.TryGetValue(c, out float w);
                    if (hide.Count == 0 && used + w + mine <= room) used += w;
                    else hide.Add(c);
                }
            }
            foreach (var c in kids)
            {
                var want = hide.Contains(c) ? DisplayStyle.None : DisplayStyle.Flex;
                if (c.style.display.value != want) c.style.display = want;
            }
            away.Clear();
            away.AddRange(hide);
            var me = hide.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (style.display.value != me) style.display = me;
        }

        void ShowMenu()
        {
            var m = new GenericMenu();
            foreach (var c in away)
            {
                var el = c;
                string name = el is TextElement t && !string.IsNullOrEmpty(t.text) ? t.text : NameOf(el);
                if (string.IsNullOrEmpty(name)) continue;
                if (!el.enabledSelf) { m.AddDisabledItem(new GUIContent(name)); continue; }
                m.AddItem(new GUIContent(name), false, () => Press(el));
            }
            m.ShowAsContext();
        }

        // the button's name in the toolbar's settings (its text is empty when the bar shows icons only)
        static string NameOf(VisualElement el)
        {
            var f = el.GetType().GetField("Id");
            string id = f?.GetValue(null) as string;
            foreach (var a in ToolbarItems.All) if (a.id == id) return a.name;
            return el.tooltip;
        }

        // the button pressed (shown a moment for it: the next fit puts it away again)
        static void Press(VisualElement el)
        {
            el.style.display = DisplayStyle.Flex;
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = el;
                el.SendEvent(e);
            }
        }
    }
}
