using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Creating walls and floors, and editing them as a whole. Every change can be undone.</summary>
    internal static class PartOps
    {
        /// <summary>The parent for new parts: the active level of the selected (or only) building, if any.</summary>
        public static Transform DefaultParent(out float floorY)
        {
            var b = LevelOps.FindBuilding();
            var level = b != null ? b.ActiveLevel : null;
            floorY = level != null ? level.transform.position.y : 0f;
            return level != null ? level.transform : null;
        }

        public static BuilderWall CreateWall(IList<PlanPoint> points, bool closed, Transform parent, float thickness, string name = "Wall")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Wall");
            if (parent != null) go.transform.SetParent(parent, false);
            var w = go.AddComponent<BuilderWall>();
            w.points = new List<PlanPoint>(points);
            w.closed = closed;
            w.thickness = Mathf.Max(0.01f, thickness);
            w.height = 2.8f;
            BuilderSystem.Refresh(w, true);
            return w;
        }

        public static BuilderFloor CreateFloor(IList<PlanPoint> points, Transform parent, string name = "Floor")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Floor");
            if (parent != null) go.transform.SetParent(parent, false);
            var f = go.AddComponent<BuilderFloor>();
            var pts = new List<PlanPoint>(points);
            if (PlanOps.Area(pts) < 0) pts.Reverse();
            f.points = pts;
            BuilderSystem.Refresh(f, true);
            return f;
        }

        /// <summary>A floor under a closed wall, reaching the wall's outer face.</summary>
        public static BuilderFloor FloorFromWall(BuilderWall w)
        {
            float t = w.thickness;
            float centre = PlanOps.CenterOffset(w.alignment, t);
            // the outer face is the side with the larger area
            var a = PlanOps.OffsetLoop(w.points, centre + t * 0.5f);
            var b = PlanOps.OffsetLoop(w.points, centre - t * 0.5f);
            var outer = Mathf.Abs(PlanOps.Area(a)) > Mathf.Abs(PlanOps.Area(b)) ? a : b;
            var f = CreateFloor(outer, w.transform.parent, "Floor");
            Undo.RecordObject(f.transform, "Create Floor");
            f.transform.localPosition = w.transform.localPosition + Vector3.up * w.baseOffset;
            f.transform.localRotation = w.transform.localRotation;
            BuilderSystem.Refresh(f, true);
            return f;
        }

        /// <summary>Runs the wall the other way: front and back swap, openings stay where they are.</summary>
        public static void Reverse(BuilderWall w)
        {
            Undo.RecordObject(w, "Reverse Wall");
            w.points.Reverse();
            if (w.alignment != WallAlignment.Center) w.alignment = w.alignment == WallAlignment.Front ? WallAlignment.Back : WallAlignment.Front;
            if (w.wainscotSides != MouldingSides.Both) w.wainscotSides = w.wainscotSides == MouldingSides.Front ? MouldingSides.Back : MouldingSides.Front;
            (w.frontMaterial, w.backMaterial) = (w.backMaterial != null ? w.backMaterial : w.frontMaterial, w.backMaterial != null ? w.frontMaterial : null);
            foreach (var o in w.GetComponentsInChildren<BuilderOpening>())
            {
                if (o.Wall != w) continue;
                Undo.RecordObject(o, "Reverse Wall");
                o.faceBack = !o.faceBack;
            }
            BuilderSystem.Refresh(w, true);
        }

        /// <summary>A 1 x 1 m hole in the middle of the floor's outline.</summary>
        /// <summary>A rug on the floor, at a point of its plan (its middle when there is none). One undo step.</summary>
        public static BuilderRug AddRug(BuilderFloor f, Vector2? at = null)
        {
            var go = new GameObject("Rug");
            Undo.RegisterCreatedObjectUndo(go, "Add Rug");
            go.transform.SetParent(f.transform, false);
            Vector2 p = at ?? f.points.Aggregate(Vector2.zero, (s, q) => s + q.position) / Mathf.Max(1, f.points.Count);
            go.transform.localPosition = new Vector3(p.x, f.topOffset, p.y);
            var r = go.AddComponent<BuilderRug>();
            r.material = Library.Mat("Wool Rug");
            r.borderMaterial = Library.Mat("Red Rug");
            BuilderSystem.Refresh(r, true);
            return r;
        }

        public static BuilderFloorHole AddFloorHole(BuilderFloor f)
        {
            var go = new GameObject("Floor Hole");
            Undo.RegisterCreatedObjectUndo(go, "Add Floor Hole");
            go.transform.SetParent(f.transform, false);
            Vector2 c = Vector2.zero;
            foreach (var p in f.points) c += p.position;
            if (f.points.Count > 0) c /= f.points.Count;
            go.transform.localPosition = new Vector3(c.x, f.topOffset, c.y);
            var h = go.AddComponent<BuilderFloorHole>();
            BuilderSystem.Refresh(f, true);
            return h;
        }
    }
}
