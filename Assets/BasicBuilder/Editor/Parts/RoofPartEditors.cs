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
            BuilderSystem.MarkDirty(targets); // the roof's hole changes too
        }

        void OnSceneGUI() => PartHandles.Move(((Component)target).transform, false);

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

        void OnSceneGUI() => PartHandles.Move(((Component)target).transform, false);
    }

    [CustomEditor(typeof(BuilderSolar)), CanEditMultipleObjects]
    internal sealed class BuilderSolarEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var s0 = (BuilderSolar)target;
            InspectorUI.Header(s0.kind == SolarKind.Panels ? "Solar Panels" : "Solar Water Heater", targets.Length > 1 ? $"{targets.Length} selected"
                : $"{s0.columns} × {s0.rows} panels" + (s0.Roof != null ? $" · on {s0.Roof.name}" : ""), targets.Length == 1 ? BuilderSystem.Warnings(s0) : null, "Solar");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Shape", "Move them over the roof: they lie on the slope there. On a flat roof they stand tilted; turn them to face the sun."))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("kind"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("columns"), InspectorUI.Tip(serializedObject.FindProperty("columns"), "Across"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("rows"), InspectorUI.Tip(serializedObject.FindProperty("rows"), "Up"));
                InspectorUI.Length(serializedObject.FindProperty("panelWidth"), "Panel Width", 0.3f, 3f);
                InspectorUI.Length(serializedObject.FindProperty("panelLength"), "Panel Length", 0.3f, 3f);
                InspectorUI.Angle(serializedObject.FindProperty("tilt"), "Tilt (Flat Roof)", 0f, 60f);
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("panelMaterial", "Panels"), ("frameMaterial", "Frames"), ("tankMaterial", "Tank"));
            if (!EditorGUI.EndChangeCheck()) return;
            serializedObject.ApplyModifiedProperties();
            foreach (var t in targets) BuilderSystem.Refresh((BuilderSolar)t);
        }

        void OnSceneGUI() => PartHandles.Move(((Component)target).transform, false);
    }

    [CustomEditor(typeof(BuilderRug)), CanEditMultipleObjects]
    internal sealed class BuilderRugEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var r0 = (BuilderRug)target;
            InspectorUI.Header("Rug", targets.Length > 1 ? $"{targets.Length} rugs selected" : $"{Units.Length(r0.width)} × {Units.Length(r0.depth)}" + (r0.Floor != null ? $" · on {r0.Floor.name}" : ""),
                targets.Length == 1 ? BuilderSystem.Warnings(r0) : null, "Rug");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Shape", "Move and turn it on its floor; drag the cubes to size it (Ctrl: both sides)."))
            {
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width", 0.3f, 8f);
                InspectorUI.Length(serializedObject.FindProperty("depth"), "Depth", 0.3f, 8f);
                InspectorUI.Length(serializedObject.FindProperty("cornerRadius"), "Corner Radius", 0f, 2f);
                InspectorUI.Length(serializedObject.FindProperty("border"), "Border", 0f, 0.5f);
                InspectorUI.Length(serializedObject.FindProperty("thickness"), "Thickness", 0.002f, 0.05f);
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("material", "Rug"), ("borderMaterial", "Border"));
            if (!EditorGUI.EndChangeCheck()) return;
            serializedObject.ApplyModifiedProperties();
            foreach (var t in targets) BuilderSystem.Refresh((BuilderRug)t);
        }

        void OnSceneGUI()
        {
            var r = (BuilderRug)target;
            var t = r.transform;
            PartHandles.Move(t, false);
            using (new Handles.DrawingScope(new Color(0.3f, 0.75f, 1f, 1f), Matrix4x4.TRS(t.position, t.rotation, Vector3.one)))
            {
                foreach (var (axis, isWidth) in new[] { (Vector3.right, true), (Vector3.forward, false) })
                {
                    if (!PartHandles.Size(Vector3.up * r.thickness, axis, isWidth ? r.width : r.depth, 0.3f, out float size, out var shift)) continue;
                    Undo.RecordObjects(new Object[] { r, t }, "Rug Size");
                    if (isWidth) r.width = size; else r.depth = size;
                    t.position += t.rotation * shift;
                    BuilderSystem.Refresh(r);
                }
            }
        }
    }
}
