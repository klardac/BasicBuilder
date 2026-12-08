using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Adding mouldings to walls. Every change can be undone.</summary>
    internal static class MouldingOps
    {
        public static BuilderMoulding Add(BuilderWall w, MouldingPreset preset, MouldingSides sides = MouldingSides.Front)
        {
            var go = new GameObject(ObjectNames.NicifyVariableName(preset.ToString()));
            Undo.RegisterCreatedObjectUndo(go, "Add Moulding");
            go.transform.SetParent(w.transform, false);
            var md = go.AddComponent<BuilderMoulding>();
            md.profile = MouldingMesher.Profile(preset, out md.anchor, out md.height);
            md.sides = sides;
            BuilderSystem.Refresh(md, true);
            return md;
        }

        public static void ApplyPreset(BuilderMoulding md, MouldingPreset preset)
        {
            Undo.RecordObject(md, "Moulding Preset");
            md.profile = MouldingMesher.Profile(preset, out md.anchor, out md.height);
            BuilderSystem.Refresh(md, true);
        }
    }

    [CustomEditor(typeof(BuilderMoulding)), CanEditMultipleObjects]
    internal sealed class BuilderMouldingEditor : Editor
    {
        static MouldingPreset preset = MouldingPreset.Skirting;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("anchor"), new GUIContent("Measured From"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("height"), new GUIContent("Height (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("sides"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("stopAtOpenings"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("material"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), new GUIContent("Mesh Collider"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("profile"), new GUIContent("Profile (x out, y up)"), true);
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderMoulding)t);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                preset = (MouldingPreset)EditorGUILayout.EnumPopup("Profile Preset", preset);
                if (GUILayout.Button("Apply", GUILayout.Width(60)))
                    foreach (var t in targets) MouldingOps.ApplyPreset((BuilderMoulding)t, preset);
            }
            foreach (var t in targets)
                if (((BuilderMoulding)t).Wall == null)
                {
                    EditorGUILayout.HelpBox("A moulding runs along the Basic Builder wall it is placed under (make it a child of the wall).", MessageType.Warning);
                    break;
                }
        }
    }
}
