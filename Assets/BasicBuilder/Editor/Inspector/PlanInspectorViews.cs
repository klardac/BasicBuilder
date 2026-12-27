using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Unity's Inspector on a 3.0 building: the selected part of it, or the building (the shared drawing).</summary>
    [CustomEditor(typeof(BuildingData))]
    internal sealed class BuildingDataEditor : Editor
    {
        void OnEnable() => BuilderContext.Changed += Repaint;
        void OnDisable()
        {
            BuilderContext.Changed -= Repaint;
            if (PlanFields.Drag.data == target) PlanFields.Drag.Cancel(); // the inspector closed under a drag
        }

        public override void OnInspectorGUI()
        {
            if (targets.Length > 1) { EditorGUILayout.HelpBox("Select one building to edit it.", MessageType.None); return; }
            PlanInspector.Draw((BuildingData)target);
            EditorGUILayout.Space(6f);
            if (GUILayout.Button("Open The Basic Builder Inspector")) BasicBuilderInspector.Open();
        }
    }

    /// <summary>
    /// The Basic Builder Inspector: a window to dock beside Unity's Inspector. It follows the Basic Builder selection: a 3.0 part
    /// picked in the Scene view shows here at once (Unity's selection is not changed); a 2.x part shows its own inspector.
    /// </summary>
    internal sealed class BasicBuilderInspector : EditorWindow
    {
        Vector2 scroll;
        Editor legacy;

        [MenuItem("Window/Basic Builder/Inspector", priority = 2000)]
        [MenuItem(DirectEdit.Menu + "Basic Builder Inspector", priority = 0)]
        public static void Open()
        {
            var w = GetWindow<BasicBuilderInspector>(false, "Basic Builder", true);
            w.titleContent = new GUIContent("Basic Builder", EditorGUIUtility.IconContent("d_UnityEditor.InspectorWindow").image);
            w.Show();
        }

        void OnEnable() => BuilderContext.Changed += Repaint;

        void OnDisable()
        {
            BuilderContext.Changed -= Repaint;
            PlanFields.Drag.Cancel();
            if (legacy != null) DestroyImmediate(legacy);
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var sel = BuilderSelection.Current;
            if (sel.Backend == BackendKind.Plan) PlanInspector.Draw(sel.Data);
            else if (sel.Backend == BackendKind.Legacy && BuilderContext.ActivePart != null) Legacy(BuilderContext.ActivePart);
            else if (sel.Backend == BackendKind.Mixed) EditorGUILayout.HelpBox("2.x and 3.0 parts are selected together. Select one to edit it.", MessageType.None);
            else EditorGUILayout.HelpBox("Nothing of Basic Builder's is selected. Click a part in the Scene view.", MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        // a 2.x part: its own inspector (what users know), the first Basic Builder component on it
        void Legacy(GameObject go)
        {
            GUILayout.Label("BASIC BUILDER · LEGACY 2.x", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField(go.name, EditorStyles.boldLabel);
            Component part = null;
            foreach (var c in go.GetComponents<MonoBehaviour>())
                if (c != null && c.GetType().Namespace == "BasicBuilder") { part = c; break; }
            if (part == null) { EditorGUILayout.HelpBox("Its building's settings are on the building object.", MessageType.None); return; }
            Editor.CreateCachedEditor(part, null, ref legacy);
            legacy.OnInspectorGUI();
        }
    }
}
