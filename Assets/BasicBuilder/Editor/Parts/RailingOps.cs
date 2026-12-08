using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Creating railings. Every change can be undone.</summary>
    internal static class RailingOps
    {
        public static BuilderRailing Create(IList<PlanPoint> points, bool closed, Transform parent, Vector3 localPosition, string name = "Railing")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Railing");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var rl = go.AddComponent<BuilderRailing>();
            rl.points = new List<PlanPoint>(points);
            rl.closed = closed;
            BuilderSystem.Refresh(rl, true);
            return rl;
        }

        /// <summary>A railing that follows one side of the stairs (a child of the stairs, so it moves with them).</summary>
        public static BuilderRailing ForStairs(BuilderStairs stairs, RailingSide side)
        {
            var go = new GameObject(side == RailingSide.Right ? "Railing (right)" : "Railing (left)");
            Undo.RegisterCreatedObjectUndo(go, "Add Stair Railing");
            go.transform.SetParent(stairs.transform, false);
            var rl = go.AddComponent<BuilderRailing>();
            rl.stairs = stairs;
            rl.side = side;
            rl.railShape = RailingShape.Round;
            BuilderSystem.Refresh(rl, true);
            return rl;
        }

        /// <summary>A railing along the outline of a floor (a balcony or a gallery edge), on its top.</summary>
        public static BuilderRailing AlongFloor(BuilderFloor floor, float inset = 0.05f)
        {
            var outline = PlanOps.OffsetLoop(floor.points, PlanOps.Area(floor.points) >= 0 ? -inset : inset);
            var rl = Create(outline, true, floor.transform.parent, floor.transform.localPosition + Vector3.up * floor.topOffset, "Railing");
            Undo.RecordObject(rl.transform, "Create Railing");
            rl.transform.localRotation = floor.transform.localRotation;
            BuilderSystem.Refresh(rl, true);
            return rl;
        }
    }
}
