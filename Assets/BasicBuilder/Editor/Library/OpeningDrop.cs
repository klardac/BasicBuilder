using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Drag a window, door or niche prefab (one with a <see cref="BuilderOpening"/>, such as the library's) onto a
    /// wall in the Scene view: it becomes the wall's opening where it is dropped, on the face under the mouse, a window
    /// at its place height and a door on the floor. One undo step.
    /// </summary>
    [InitializeOnLoad]
    internal static class OpeningDrop
    {
        static PlaceOpeningsTool.Hover hover;
        static bool showing;

        static OpeningDrop()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        /// <summary>The opening prefab being dragged, if any.</summary>
        static GameObject Dragged() =>
            DragAndDrop.objectReferences.OfType<GameObject>().FirstOrDefault(g => EditorUtility.IsPersistent(g) && g.GetComponent<BuilderOpening>() != null);

        static void OnSceneGUI(SceneView view)
        {
            var e = Event.current;
            if (e.type == EventType.DragExited) { showing = false; return; }
            var prefab = Dragged();
            if (prefab == null) { showing = false; return; }
            if (e.type == EventType.Repaint && showing)
            {
                Pose(prefab.GetComponent<BuilderOpening>(), hover, out float s, out float v0);
                Outline(prefab.GetComponent<BuilderOpening>(), hover, s, v0);
                return;
            }
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            showing = PlaceOpeningsTool.PickWall(HandleUtility.GUIPointToWorldRay(e.mousePosition), out hover);
            if (!showing) return; // not over a wall: Unity drops it as usual
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Place(prefab, hover);
                showing = false;
            }
            e.Use();
            view.Repaint();
        }

        static void Pose(BuilderOpening o, PlaceOpeningsTool.Hover hv, out float s, out float v0)
        {
            float w = o.width, h = o.height, L = hv.info.path.Length;
            s = hv.s;
            if (!hv.info.path.closed) s = Mathf.Clamp(s, w * 0.5f + 0.03f, Mathf.Max(w * 0.5f + 0.03f, L - w * 0.5f - 0.03f));
            v0 = o.kind == OpeningKind.Door ? hv.info.Bottom : o.kind == OpeningKind.Window ? hv.info.Bottom + o.placeHeight : hv.y - h * 0.5f;
        }

        static void Outline(BuilderOpening o, PlaceOpeningsTool.Hover hv, float s, float v0)
        {
            var path = hv.info.path;
            float x = hv.side > 0 ? hv.info.XFront : hv.info.XBack, w = o.width, h = o.height;
            var pts = new[]
            {
                path.Position(s - w * 0.5f, x, v0), path.Position(s + w * 0.5f, x, v0),
                path.Position(s + w * 0.5f, x, v0 + h), path.Position(s - w * 0.5f, x, v0 + h), path.Position(s - w * 0.5f, x, v0),
            };
            using (new Handles.DrawingScope(new Color(0.3f, 1f, 0.45f, 1f), hv.wall.transform.localToWorldMatrix))
            {
                Handles.DrawAAPolyLine(3f, pts);
                Handles.Label(pts[3], $" {o.name}  {w:0.00} x {h:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }

        internal static GameObject Place(GameObject prefab, PlaceOpeningsTool.Hover hv)
        {
            var src = prefab.GetComponent<BuilderOpening>();
            Pose(src, hv, out float s, out float v0);
            var wall = hv.wall;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, wall.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(go, "Place Opening");
            Undo.SetTransformParent(go.transform, wall.transform, "Place Opening");
            var o = go.GetComponent<BuilderOpening>();
            Undo.RecordObject(o, "Place Opening");
            o.faceBack = hv.side < 0;
            go.transform.position = wall.transform.TransformPoint(hv.info.path.Position(s, hv.info.spec.offset, v0 - o.holeOffset.y));
            BuilderSystem.Refresh(wall);
            var model = go.GetComponent<BuilderOpeningModel>();
            if (model != null) BuilderSystem.Refresh(model, true);
            Undo.SetCurrentGroupName("Place " + prefab.name);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            return go;
        }
    }
}
