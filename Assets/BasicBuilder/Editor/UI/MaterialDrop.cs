using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Drag a material from the Project window onto a Basic Builder part in the Scene view: it goes to the material
    /// field of the face under the mouse (a wall's front, back, top or reveals, an opening's trim, a stair's sides...),
    /// instead of replacing the renderer's materials (which the part would overwrite). One undo step.
    /// </summary>
    [InitializeOnLoad]
    internal static class MaterialDrop
    {
        static string hoverLabel;
        static Vector2 hoverMouse;

        static MaterialDrop()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        static void OnSceneGUI(SceneView view)
        {
            var e = Event.current;
            if (e.type == EventType.DragExited) { hoverLabel = null; return; }
            if (e.type == EventType.Repaint && hoverLabel != null && DragAndDrop.objectReferences.Any(o => o is Material))
            {
                Handles.BeginGUI();
                var r = new Rect(hoverMouse + new Vector2(16f, 8f), EditorStyles.helpBox.CalcSize(new GUIContent(hoverLabel)) + new Vector2(8f, 4f));
                GUI.Label(r, hoverLabel, EditorStyles.helpBox);
                Handles.EndGUI();
                return;
            }
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            var mat = DragAndDrop.objectReferences.OfType<Material>().FirstOrDefault();
            if (mat == null) { hoverLabel = null; return; }
            // M7.7: a 3.0 building's face, painted as the Paint tool does (one Undo step)
            if (PaintTool.PlanHit(e.mousePosition, out var ph))
            {
                hoverMouse = e.mousePosition;
                hoverLabel = $"{ph.data.name}: {ph.kind}";
                DragAndDrop.visualMode = DragAndDropVisualMode.Link;
                if (e.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); PlanPaint.Paint(ph, mat, PaintScope.Face); hoverLabel = null; }
                e.Use();
                view.Repaint();
                return;
            }
            if (!Pick(e.mousePosition, out var owner, out string field))
            {
                hoverLabel = null;
                return;
            }
            hoverMouse = e.mousePosition;
            hoverLabel = $"{owner.name}: {ObjectNames.NicifyVariableName(field)}";
            DragAndDrop.visualMode = DragAndDropVisualMode.Link;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                var so = new SerializedObject(owner);
                var prop = so.FindProperty(field);
                if (prop != null)
                {
                    prop.objectReferenceValue = mat;
                    so.ApplyModifiedProperties();
                    BuilderSystem.MarkDirty(owner);
                }
                hoverLabel = null;
            }
            e.Use();
            view.Repaint();
        }

        /// <summary>The material field of the Basic Builder face under the mouse.</summary>
        internal static bool Pick(Vector2 mouse, out Object owner, out string field)
        {
            owner = null; field = null;
            var go = HandleUtility.PickGameObject(mouse, false);
            if (go == null) return false;
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.name.StartsWith("Builder ")) return false;
            var map = BuilderSystem.SlotsOf(go);
            if (map == null)
            {
                BuilderSystem.RefreshPart(go);
                map = BuilderSystem.SlotsOf(go);
            }
            if (map == null) return false;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            if (!Raycast(mf, ray, out int submesh, out int triangle, out _)) return false;
            return map.Find(submesh, triangle, out owner, out field);
        }

        /// <summary>The nearest triangle of the mesh hit by the ray (Möller–Trumbore, in the mesh's space).</summary>
        internal static bool Raycast(MeshFilter mf, Ray worldRay, out int submesh, out int triangle, out float best)
        {
            submesh = triangle = -1;
            var mesh = mf.sharedMesh;
            var t = mf.transform;
            Vector3 o = t.InverseTransformPoint(worldRay.origin), d = t.InverseTransformDirection(worldRay.direction);
            var v = mesh.vertices;
            best = float.MaxValue;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = v[tris[i]], b = v[tris[i + 1]], c = v[tris[i + 2]];
                    Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, p);
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    float inv = 1f / det;
                    Vector3 q = o - a;
                    float u = Vector3.Dot(q, p) * inv;
                    if (u < 0f || u > 1f) continue;
                    Vector3 qe = Vector3.Cross(q, e1);
                    float w = Vector3.Dot(d, qe) * inv;
                    if (w < 0f || u + w > 1f) continue;
                    float dist = Vector3.Dot(e2, qe) * inv;
                    if (dist <= 0f || dist >= best) continue;
                    best = dist; submesh = s; triangle = i / 3;
                }
            }
            return submesh >= 0;
        }
    }
}
