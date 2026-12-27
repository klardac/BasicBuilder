using System;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Every Basic Builder tool starts here: the tool runs on the system the context is in, or stays off and says why. No tool
    /// quietly falls back to the other system (a column tool never puts a 2.x column under a 3.0 building).
    /// One decision for every way in (<see cref="WhyNotFor"/>): toolbar buttons and menus, a tool's own shortcut, Unity's Tools
    /// overlay, a Library drop, and the tool again when its work is done. A system can do a tool only when the tool has a way
    /// for it: the Plan backend's capabilities are the tools that write a BuildingPlan.
    /// </summary>
    internal static class BuilderToolRouter
    {
        /// <summary>Whether a tool may run in the current context (the toolbar's on or off and the click agree: both ask this).</summary>
        public static bool CanRun(Capability need) => WhyNot(need, "") == null;

        /// <summary>Why a tool is off in the current context ("Columns are not available for Plan buildings yet."); null when on.</summary>
        public static string WhyNot(Capability need, string what) => WhyNotFor(BuilderContext.ActiveBackend, need, what);

        /// <summary>The decision: can a tool that needs <paramref name="need"/> run on a building of <paramref name="kind"/>?</summary>
        public static string WhyNotFor(BackendKind kind, Capability need, string what)
        {
            if (need == Capability.None) return null;
            if (kind == BackendKind.Mixed) return $"{what} cannot work on 2.x and 3.0 parts selected together. Select one building.";
            var system = kind == BackendKind.None ? BuilderContext.NewBuildingSystem : kind;
            if ((BuilderContext.Backend(system).Capabilities & need) == need) return null;
            return kind == BackendKind.None
                ? $"{what} are not available for new Plan 3.0 buildings yet. New buildings: Legacy 2.x (the system menu on the toolbar)."
                : $"{what} are not available for {(system == BackendKind.Plan ? "Plan" : "Legacy")} buildings yet.";
        }

        /// <summary>
        /// Starts a tool: it runs (and writes to the context's system, or makes a new building of the system new buildings are
        /// made with) or does nothing and tells the user why. False when it did not run.
        /// </summary>
        public static bool Run(Capability need, string what, Action run)
        {
            BuilderContext.Refresh();
            string why = WhyNot(need, what);
            if (why != null) { Refuse(why); return false; }
            BuilderContext.ActiveTool = what;
            run();
            return true;
        }

        /// <summary>For a tool's own way in (its shortcut, the command palette): true when it may start, else it says why.</summary>
        public static bool Allow(Capability need, string what) => Run(need, what, () => { });

        /// <summary>
        /// For an EditorTool's OnActivated (Unity's Tools overlay starts tools without Basic Builder's buttons): a tool the
        /// context cannot run goes back to the tool before it. False when refused.
        /// </summary>
        public static bool Guard(Capability need, string what)
        {
            BuilderContext.Refresh();
            string why = WhyNot(need, what);
            if (why == null) return true;
            Refuse(why);
            EditorApplication.delayCall += ToolManager.RestorePreviousPersistentTool;
            return false;
        }

        /// <summary>
        /// Before a tool writes (a drop, a click that places, a drawing it finishes): may it write to <paramref name="target"/>'s
        /// building (null: a new building)? Asked again at the end, since the selection can change while a tool works.
        /// </summary>
        public static bool Confirm(Object target, Capability need, string what)
        {
            string why = WhyNotFor(SystemOf(target), need, what);
            if (why == null) return true;
            Refuse(why);
            return false;
        }

        /// <summary>The system <paramref name="target"/> belongs to (None: not Basic Builder's, or nothing).</summary>
        public static BackendKind SystemOf(Object target)
        {
            var go = target is Component c ? c.gameObject : target as GameObject;
            if (go == null) return BackendKind.None;
            if (BuilderContext.Backend(BackendKind.Plan).Owns(go, out _)) return BackendKind.Plan;
            return BuilderContext.Backend(BackendKind.Legacy).Owns(go, out _) ? BackendKind.Legacy : BackendKind.None;
        }

        /// <summary>The last message a refused tool gave (for tests).</summary>
        internal static string LastRefusal;

        /// <summary>Tells the user why something was not done (the Scene view's notice and the Console).</summary>
        internal static void Refuse(string why)
        {
            LastRefusal = why;
            var view = SceneView.lastActiveSceneView;
            if (view != null) { view.ShowNotification(new GUIContent(why), 2.5); view.Repaint(); }
            Debug.Log("Basic Builder: " + why);
        }
    }
}
