using System;
using System.Linq;
using System.Reflection;
using UnityEditor;

namespace BasicBuilder.EditorTools
{
    /// <summary>What the render pipeline is doing that matters to a scene of many buildings.</summary>
    internal static class RenderingInfo
    {
        // Unity's own answer (internal): the drawer can be asked for in the settings and still be off (a missing shader
        // variant, an unsupported platform)
        static readonly MethodInfo isEnabled = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("UnityEngine.Rendering.GPUResidentDrawer")).FirstOrDefault(t => t != null)
            ?.GetMethod("IsEnabled", BindingFlags.Static | BindingFlags.NonPublic);

        static double checkedAt = double.NegativeInfinity;
        static bool on;

        /// <summary>Whether the GPU Resident Drawer is drawing now (asked at most once a second).</summary>
        internal static bool ResidentDrawerOn
        {
            get
            {
                double t = EditorApplication.timeSinceStartup;
                if (t - checkedAt >= 1.0)
                {
                    checkedAt = t;
                    try { on = isEnabled != null && (bool)isEnabled.Invoke(null, null); }
                    catch (Exception) { on = false; }
                }
                return on;
            }
        }

        /// <summary>Whether Unity's own check of the drawer can be made at all in this version.</summary>
        internal static bool CanTellResidentDrawer => isEnabled != null;

        /// <summary>The drawer as far as it can be told: drawing, asked for in the settings but not drawing, off, or unknown.</summary>
        internal enum Drawer { Active, ConfiguredNotActive, Off, Unknown }

        internal static Drawer ResidentDrawer(bool configured) =>
            !CanTellResidentDrawer ? Drawer.Unknown : ResidentDrawerOn ? Drawer.Active : configured ? Drawer.ConfiguredNotActive : Drawer.Off;
    }
}
