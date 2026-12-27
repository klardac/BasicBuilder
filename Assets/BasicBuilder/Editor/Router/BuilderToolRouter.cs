using System;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Every Basic Builder tool starts here: the tool runs on the system the context is in, or stays off and says why. No tool
    /// quietly falls back to the other system (a column tool never puts a 2.x column under a 3.0 building).
    /// </summary>
    internal static class BuilderToolRouter
    {
        public static bool Can(Capability need) => (BuilderContext.Capabilities & need) == need;

        /// <summary>Why a tool is off ("Columns are not available for Plan buildings yet."); null when it is on.</summary>
        public static string WhyNot(Capability need, string what)
        {
            if (Can(need)) return null;
            return BuilderContext.ActiveBackend switch
            {
                BackendKind.Mixed => $"{what} cannot work on 2.x and 3.0 parts selected together. Select one building.",
                BackendKind.None => $"{what} are not available for new Plan 3.0 buildings yet. New buildings: Legacy 2.x (the system menu on the toolbar).",
                _ => $"{what} are not available for {(BuilderContext.ActiveBackend == BackendKind.Plan ? "Plan" : "Legacy")} buildings yet.",
            };
        }

        /// <summary>
        /// Starts a tool: <paramref name="legacy"/> on a 2.x selection (or for a new 2.x building), <paramref name="plan"/> on a 3.0
        /// one. A tool the system cannot do (or that has no way for it) does nothing and tells the user. False when it did not run.
        /// </summary>
        public static bool Run(Capability need, string what, Action legacy, Action plan = null)
        {
            BuilderContext.Refresh();
            var kind = BuilderContext.ActiveBackend == BackendKind.None ? BuilderContext.NewBuildingSystem : BuilderContext.ActiveBackend;
            var go = kind == BackendKind.Plan ? plan : kind == BackendKind.Legacy ? legacy : null;
            string why = WhyNot(need, what) ?? (go == null ? WhyNot((Capability)~0, what) : null);
            if (why != null)
            {
                LastRefusal = why;
                Tell(why);
                return false;
            }
            BuilderContext.ActiveTool = what;
            go();
            return true;
        }

        /// <summary>
        /// For a tool's own way in (its shortcut, the command palette, Unity's tool menu): true when the context's system can
        /// do it on the 2.x side; else it says why and is false. A tool that has a 3.0 way goes through <see cref="Run"/>.
        /// </summary>
        public static bool Allow(Capability need, string what) => Run(need, what, () => { });

        /// <summary>The last message a refused tool gave (for tests).</summary>
        internal static string LastRefusal;

        static void Tell(string message)
        {
            var view = SceneView.lastActiveSceneView;
            if (view != null) { view.ShowNotification(new GUIContent(message), 2.5); view.Repaint(); }
            Debug.Log("Basic Builder: " + message);
        }
    }
}
