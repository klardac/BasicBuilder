using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Creating roofs. Every change can be undone.</summary>
    internal static class RoofOps
    {
        public static BuilderRoof Create(IList<PlanPoint> points, Transform parent, Vector3 localPosition, string name = "Roof")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Roof");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var r = go.AddComponent<BuilderRoof>();
            var pts = new List<PlanPoint>(points);
            if (PlanOps.Area(pts) < 0) pts.Reverse();
            r.points = pts;
            BuilderSystem.Refresh(r, true);
            return r;
        }

        /// <summary>A roof on top of a closed wall, covering it to its outer face.</summary>
        public static BuilderRoof OnWall(BuilderWall w)
        {
            float t = w.thickness, centre = PlanOps.CenterOffset(w.alignment, t);
            var a = PlanOps.OffsetLoop(w.points, centre + t * 0.5f);
            var b = PlanOps.OffsetLoop(w.points, centre - t * 0.5f);
            var outer = Mathf.Abs(PlanOps.Area(a)) > Mathf.Abs(PlanOps.Area(b)) ? a : b;
            for (int i = 0; i < outer.Count; i++) { var p = outer[i]; p.radius = 0f; outer[i] = p; }
            var info = BuilderSystem.Describe(w);
            var r = Create(outer, w.transform.parent, w.transform.localPosition + Vector3.up * info.Top, "Roof");
            Undo.RecordObject(r.transform, "Create Roof");
            r.transform.localRotation = w.transform.localRotation;
            r.gableThickness = t;
            if (!MeshIsRectangle(outer)) r.type = RoofType.Flat;
            BuilderSystem.Refresh(r, true);
            return r;
        }

        static bool MeshIsRectangle(List<PlanPoint> pts) => RoofMesher.Rectangle(PlanOps.ToNodes(pts, true), out _, out _, out _, out _, out _);
    }
}
