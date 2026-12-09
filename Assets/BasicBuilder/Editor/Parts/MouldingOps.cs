using System.Linq;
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
            var md0 = (BuilderMoulding)target;
            InspectorUI.Header("Moulding", targets.Length > 1 ? $"{targets.Length} mouldings selected"
                : $"{Units.Length(md0.height)} from the {md0.anchor.ToString().ToLowerInvariant()} · {md0.sides.ToString().ToLowerInvariant()} side" + (md0.Wall != null ? $" · on {md0.Wall.name}" : ""),
                targets.Cast<BuilderMoulding>().Any(m => m.Wall == null) ? new[] { "A moulding runs along the Basic Builder wall it is placed under (make it a child of the wall)." } : null, "Moulding");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Placement"))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("anchor"), InspectorUI.Tip(serializedObject.FindProperty("anchor"), "Measured From"));
                InspectorUI.Length(serializedObject.FindProperty("height"), "Height", 0f, 5f);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("sides"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("stopAtOpenings"));
                InspectorUI.Swatches(serializedObject, ("material", "Material"));
            }
            if (InspectorUI.Advanced("Moulding"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), InspectorUI.Tip(serializedObject.FindProperty("generateCollider"), "Collider"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("profile"), InspectorUI.Tip(serializedObject.FindProperty("profile"), "Profile (x out, y up)"), true);
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderMoulding)t);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                preset = (MouldingPreset)EditorGUILayout.EnumPopup(new GUIContent("Profile Preset", "A ready profile: pick one, then Apply. It replaces the profile points."), preset);
                if (GUILayout.Button(new GUIContent("Apply", "Apply the chosen preset to the selected parts."), GUILayout.Width(60)))
                    foreach (var t in targets) MouldingOps.ApplyPreset((BuilderMoulding)t, preset);
            }
        }
    }
}
