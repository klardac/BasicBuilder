using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Ready-made stair layouts.</summary>
    internal enum StairPreset
    {
        Straight,
        /// <summary>Two flights with a landing turning left.</summary>
        LShape,
        /// <summary>Two flights side by side with a landing turning back.</summary>
        UShape,
    }

    /// <summary>Creating stairs and editing their modules. Every change can be undone.</summary>
    internal static class StairOps
    {
        public static List<StairModule> Modules(StairPreset preset)
        {
            switch (preset)
            {
                case StairPreset.LShape: return new List<StairModule> { StairModule.Flight(8), StairModule.Landing(StairTurn.Left), StairModule.Flight(8) };
                case StairPreset.UShape: return new List<StairModule> { StairModule.Flight(8), StairModule.Landing(StairTurn.UTurnLeft), StairModule.Flight(8) };
                default: return new List<StairModule> { StairModule.Flight(16) };
            }
        }

        public static BuilderStairs Create(StairPreset preset, Transform parent, Vector3 localPosition, string name = "Stairs")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Stairs");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var st = go.AddComponent<BuilderStairs>();
            st.modules = Modules(preset);
            BuilderSystem.Refresh(st, true);
            return st;
        }

        public static void ApplyPreset(BuilderStairs st, StairPreset preset)
        {
            Undo.RecordObject(st, "Stairs Preset");
            st.modules = Modules(preset);
            BuilderSystem.Refresh(st, true);
        }

        /// <summary>Adds a landing (with the given turn) and a flight after it, at the top of the stairs.</summary>
        public static void AddTurn(BuilderStairs st, StairTurn turn)
        {
            Undo.RecordObject(st, "Add Flight");
            int last = 8;
            for (int i = st.modules.Count - 1; i >= 0; i--)
                if (st.modules[i].kind == StairModuleKind.Flight) { last = st.modules[i].steps; break; }
            st.modules.Add(StairModule.Landing(turn));
            st.modules.Add(StairModule.Flight(last));
            BuilderSystem.Refresh(st);
        }

        public static void Insert(BuilderStairs st, int index, StairModule module)
        {
            Undo.RecordObject(st, "Add Stair Module");
            st.modules.Insert(Mathf.Clamp(index, 0, st.modules.Count), module);
            BuilderSystem.Refresh(st);
        }

        public static void Remove(BuilderStairs st, int index)
        {
            if (index < 0 || index >= st.modules.Count) return;
            // the stairs keep at least one flight
            if (st.modules[index].kind == StairModuleKind.Flight && st.modules.FindAll(m => m.kind == StairModuleKind.Flight).Count <= 1) return;
            Undo.RecordObject(st, "Delete Stair Module");
            st.modules.RemoveAt(index);
            BuilderSystem.Refresh(st);
        }

        public static void Move(BuilderStairs st, int index, int delta)
        {
            int j = index + delta;
            if (index < 0 || j < 0 || index >= st.modules.Count || j >= st.modules.Count) return;
            Undo.RecordObject(st, "Move Stair Module");
            (st.modules[index], st.modules[j]) = (st.modules[j], st.modules[index]);
            BuilderSystem.Refresh(st);
        }

        /// <summary>Riser and tread comfort (Blondel: 2 risers + 1 going between 0.60 and 0.66 m), or null when fine.</summary>
        public static string Comfort(float riser, float going)
        {
            if (riser > 0.21f) return $"Steep: risers of {riser * 100f:0.#} cm (keep them under 21 cm).";
            if (riser < 0.12f) return $"Shallow: risers of {riser * 100f:0.#} cm.";
            float blondel = 2f * riser + going;
            if (blondel < 0.58f || blondel > 0.68f)
                return $"2 risers + 1 tread = {blondel * 100f:0} cm; comfortable stairs are 60–66 cm.";
            return null;
        }

        public static BuilderSpiralStairs CreateSpiral(Transform parent, Vector3 localPosition, string name = "Spiral Stairs")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Spiral Stairs");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var st = go.AddComponent<BuilderSpiralStairs>();
            BuilderSystem.Refresh(st, true);
            return st;
        }
    }

    [CustomEditor(typeof(BuilderSpiralStairs)), CanEditMultipleObjects]
    internal sealed class BuilderSpiralStairsEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("radius"), new GUIContent("Radius (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("columnRadius"), new GUIContent("Column Radius (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("turn"), new GUIContent("Turn (deg)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("clockwise"));
            var auto = serializedObject.FindProperty("autoRise");
            EditorGUILayout.PropertyField(auto, new GUIContent("Rise From Level"));
            using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("rise"), new GUIContent("Rise (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("targetRiser"), new GUIContent("Preferred Riser (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("stepThickness"), new GUIContent("Step Thickness (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("column"));
            var rail = serializedObject.FindProperty("railing");
            EditorGUILayout.PropertyField(rail);
            if (rail.boolValue || rail.hasMultipleDifferentValues) EditorGUILayout.PropertyField(serializedObject.FindProperty("railingHeight"), new GUIContent("Railing Height (m)"));
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("stepMaterial"), new GUIContent("Steps"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("columnMaterial"), new GUIContent("Column"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("railingMaterial"), new GUIContent("Railing"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), new GUIContent("Mesh Collider"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderSpiralStairs)t);
            }
            if (targets.Length == 1)
            {
                var spec = BuilderSystem.Describe((BuilderSpiralStairs)target);
                int n = SpiralMesher.Steps(spec);
                float going = (spec.radius * 0.65f) * spec.turn * Mathf.Deg2Rad / n;
                EditorGUILayout.HelpBox($"{n} steps of {spec.rise / n * 100f:0.#} cm; {going * 100f:0} cm deep on the walking line (two thirds out).", MessageType.None);
                string comfort = StairOps.Comfort(spec.rise / n, going);
                if (comfort != null) EditorGUILayout.HelpBox(comfort, MessageType.Warning);
            }
        }
    }
}
