using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    [CustomEditor(typeof(BuilderRoofWindow)), CanEditMultipleObjects]
    internal sealed class BuilderRoofWindowEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var w0 = (BuilderRoofWindow)target;
            InspectorUI.Header("Roof Window", targets.Length > 1 ? $"{targets.Length} roof windows selected"
                : $"{Units.Length(w0.width)} × {Units.Length(w0.height)}" + (w0.Roof != null ? $" · in {w0.Roof.name}" : ""), targets.Length == 1 ? Warnings(w0) : null, "Roof Window");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Shape", "Move the window over the roof: it settles on the slope there. It must fit on one slope."))
            {
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width", 0.3f, 3f);
                InspectorUI.Length(serializedObject.FindProperty("height"), "Height", 0.3f, 3f);
                InspectorUI.Length(serializedObject.FindProperty("frameWidth"), "Frame Width", 0.06f, 0.25f);
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("frameMaterial", "Frame"), ("glassMaterial", "Glass"));
            if (!EditorGUI.EndChangeCheck()) return;
            serializedObject.ApplyModifiedProperties();
            BuilderSystem.MarkDirty(); // the roof's hole changes too
        }

        /// <summary>Its own warnings, and what its roof says of it.</summary>
        static IReadOnlyList<string> Warnings(BuilderRoofWindow w) =>
            BuilderSystem.Warnings(w).Concat(BuilderSystem.Warnings(w.Roof).Where(x => x.StartsWith(w.name + ": "))).ToList();
    }

    [CustomEditor(typeof(BuilderChimney)), CanEditMultipleObjects]
    internal sealed class BuilderChimneyEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var c0 = (BuilderChimney)target;
            InspectorUI.Header("Chimney", targets.Length > 1 ? $"{targets.Length} chimneys selected"
                : $"{Units.Length(c0.width)} × {Units.Length(c0.depth)} · {Units.Length(c0.overRidge)} over the ridge", targets.Length == 1 ? BuilderSystem.Warnings(c0) : null, "Chimney");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Shape", "Move the chimney over the roof: it stands on the slope there. Its top follows the ridge."))
            {
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width", 0.3f, 2f);
                InspectorUI.Length(serializedObject.FindProperty("depth"), "Depth", 0.3f, 2f);
                InspectorUI.Length(serializedObject.FindProperty("overRidge"), "Over The Ridge", 0f, 3f);
                InspectorUI.Length(serializedObject.FindProperty("down"), "Down Into The House", 0f, 10f);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("pots"));
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("material", "Stack"), ("capMaterial", "Cap"));
            if (InspectorUI.Advanced("Chimney"))
                using (new EditorGUI.IndentLevelScope())
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), InspectorUI.Tip(serializedObject.FindProperty("generateCollider"), "Collider"));
            if (!EditorGUI.EndChangeCheck()) return;
            serializedObject.ApplyModifiedProperties();
            foreach (var t in targets) BuilderSystem.Refresh((BuilderChimney)t);
        }
    }
}
