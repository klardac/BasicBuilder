using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    [CustomEditor(typeof(BuilderBooleanCutter)), CanEditMultipleObjects]
    internal sealed class BuilderBooleanCutterEditor : Editor
    {
        static readonly GUIContent ModeLabel = new GUIContent("Mode",
            "Auto: woven into the quad grid where the cutter goes square through a wall or floor, a boolean elsewhere.\n" +
            "Woven: always woven (its outline along the face's normal).\nBoolean: always a true boolean of the shape.");

        public override void OnInspectorGUI()
        {
            var c0 = (BuilderBooleanCutter)target;
            int cuts = BuilderSystem.ReportOf(c0).Count();
            InspectorUI.Header("Boolean Cutter", targets.Length > 1 ? $"{targets.Length} cutters selected"
                : $"{c0.Mode} · cuts {cuts} part(s) · move, turn or scale it in the Scene view", null, "Cutter");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("mode"), ModeLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("targets"), InspectorUI.Tip(serializedObject.FindProperty("targets"), "Cuts"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("revealMaterial"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty();
            }
            var c = (BuilderBooleanCutter)target;
            if (!c.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null)
            {
                EditorGUILayout.HelpBox("The cutter cuts the shape of its MeshFilter's mesh: give it one (a closed mesh).", MessageType.Warning);
                return;
            }
            if (!mf.sharedMesh.isReadable)
                EditorGUILayout.HelpBox($"'{mf.sharedMesh.name}' cannot be read: turn on Read/Write in its import settings.", MessageType.Warning);
            if (targets.Length > 1) return;
            var report = BuilderSystem.ReportOf(c).ToList();
            if (report.Count == 0)
            {
                EditorGUILayout.HelpBox("It touches no Basic Builder part or Cut Target. Move it into a wall, floor, roof or mesh.", MessageType.Info);
                return;
            }
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Cuts", EditorStyles.boldLabel);
            foreach (var (part, how) in report)
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(part.name, EditorStyles.linkLabel, GUILayout.MaxWidth(EditorGUIUtility.labelWidth))) EditorGUIUtility.PingObject(part);
                    EditorGUILayout.LabelField(how == "woven" ? "woven into its quads" : how, EditorStyles.miniLabel);
                }
        }

        [DrawGizmo(GizmoType.NonSelected | GizmoType.Selected | GizmoType.Pickable)]
        static void DrawCutter(BuilderBooleanCutter c, GizmoType type)
        {
            if (!c.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) return;
            var t = c.transform;
            bool selected = (type & GizmoType.Selected) != 0;
            Gizmos.matrix = t.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.45f, 0.1f, selected ? 0.18f : 0.06f);
            Gizmos.DrawMesh(mf.sharedMesh); // pickable in the scene view
            Gizmos.color = new Color(1f, 0.5f, 0.15f, selected ? 0.9f : 0.45f);
            Gizmos.DrawWireMesh(mf.sharedMesh);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
