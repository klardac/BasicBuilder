using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Lines up the selected objects (columns, stairs, anything) along X or Z by their pivots, or spaces them evenly
    /// between the first and the last. One undo step each. Windows and doors have their own in the opening inspector.
    /// </summary>
    internal static class AlignOps
    {
        const string Menu = "Tools/Basic Builder/Align/";

        /// <summary>Puts every transform's X (axis 0) or Z (axis 2) at the lowest (-1), middle (0) or highest (1) one.</summary>
        public static void Align(Transform[] ts, int axis, int where)
        {
            if (ts.Length < 2) return;
            var v = ts.Select(t => t.position[axis]).ToArray();
            float to = where < 0 ? v.Min() : where > 0 ? v.Max() : (v.Min() + v.Max()) * 0.5f;
            Undo.RecordObjects(ts, "Align");
            foreach (var t in ts) { var p = t.position; p[axis] = to; t.position = p; }
            BuilderSystem.MarkDirty(ts);
        }

        /// <summary>Even gaps along the axis between the first and the last (by their pivots).</summary>
        public static void Distribute(Transform[] ts, int axis)
        {
            if (ts.Length < 3) return;
            var sorted = ts.OrderBy(t => t.position[axis]).ToArray();
            float a = sorted[0].position[axis], b = sorted[sorted.Length - 1].position[axis];
            Undo.RecordObjects(ts, "Distribute");
            for (int i = 1; i < sorted.Length - 1; i++)
            {
                var p = sorted[i].position;
                p[axis] = Mathf.Lerp(a, b, (float)i / (sorted.Length - 1));
                sorted[i].position = p;
            }
            BuilderSystem.MarkDirty(ts);
        }

        static Transform[] Sel => Selection.transforms;

        [MenuItem(Menu + "Left (X min)", false, 1)] static void L() => Align(Sel, 0, -1);
        [MenuItem(Menu + "Centre X", false, 2)] static void CX() => Align(Sel, 0, 0);
        [MenuItem(Menu + "Right (X max)", false, 3)] static void R() => Align(Sel, 0, 1);
        [MenuItem(Menu + "Back (Z min)", false, 20)] static void B() => Align(Sel, 2, -1);
        [MenuItem(Menu + "Centre Z", false, 21)] static void CZ() => Align(Sel, 2, 0);
        [MenuItem(Menu + "Front (Z max)", false, 22)] static void F() => Align(Sel, 2, 1);
        [MenuItem(Menu + "Distribute Along X", false, 40)] static void DX() => Distribute(Sel, 0);
        [MenuItem(Menu + "Distribute Along Z", false, 41)] static void DZ() => Distribute(Sel, 2);

        [MenuItem(Menu + "Left (X min)", true)]
        [MenuItem(Menu + "Centre X", true)]
        [MenuItem(Menu + "Right (X max)", true)]
        [MenuItem(Menu + "Back (Z min)", true)]
        [MenuItem(Menu + "Centre Z", true)]
        [MenuItem(Menu + "Front (Z max)", true)]
        static bool Two() => Selection.transforms.Length >= 2;

        [MenuItem(Menu + "Distribute Along X", true)]
        [MenuItem(Menu + "Distribute Along Z", true)]
        static bool Three() => Selection.transforms.Length >= 3;
    }
}
