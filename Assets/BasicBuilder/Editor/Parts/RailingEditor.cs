using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Railing inspector and Scene view handles: the corners are edited like a wall's (drag, Shift + click an edge
    /// middle to add, Delete to remove, round a corner); the arrow sets the height. A railing that follows stairs
    /// takes its line from them.
    /// </summary>
    [CustomEditor(typeof(BuilderRailing)), CanEditMultipleObjects]
    internal sealed class BuilderRailingEditor : Editor
    {
        static readonly Color HandleColor = new Color(0.85f, 0.55f, 1f, 1f);

        public override void OnInspectorGUI()
        {
            var r0 = (BuilderRailing)target;
            InspectorUI.Header("Railing", targets.Length > 1 ? $"{targets.Length} railings selected"
                : (r0.stairs != null ? $"Follows {r0.stairs.name}" : $"{r0.points.Count} points{(r0.closed ? ", closed" : "")}") + $" · {Units.Length(r0.height)} high · {ObjectNames.NicifyVariableName(r0.infill.ToString()).ToLowerInvariant()}", null, "Railing");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var stairs = serializedObject.FindProperty("stairs");
            EditorGUILayout.PropertyField(stairs, InspectorUI.Tip(stairs, "Follow Stairs"));
            bool follows = stairs.objectReferenceValue != null || stairs.hasMultipleDifferentValues;
            if (follows)
            {
                Prop("side", "Side (walking up)");
                Prop("inset", "Inset From Edge (m)");
            }
            else Prop("closed", "Closed Loop");
            InspectorUI.Length(serializedObject.FindProperty("height"), "Height", 0.3f, 2f);

            var infillTop = serializedObject.FindProperty("infill");
            InspectorUI.IconEnum(infillTop, "Infill", InspectorUI.RailingInfills);
            InspectorUI.Swatches(serializedObject, ("railMaterial", "Rails"), ("postMaterial", "Posts"), ("infillMaterial", "Infill"));
            if (!InspectorUI.Advanced("Railing"))
            {
                if (EditorGUI.EndChangeCheck())
                {
                    serializedObject.ApplyModifiedProperties();
                    foreach (var t in targets) BuilderSystem.Refresh((BuilderRailing)t);
                }
                EditorGUI.BeginChangeCheck();
                goto Done;
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Rails and Posts", EditorStyles.boldLabel);
            var railShape = serializedObject.FindProperty("railShape");
            EditorGUILayout.PropertyField(railShape, InspectorUI.Tip(railShape, "Handrail"));
            Prop("railWidth", railShape.enumValueIndex == (int)RailingShape.Round ? "Diameter (m)" : "Width (m)");
            if (railShape.enumValueIndex == (int)RailingShape.Square || railShape.hasMultipleDifferentValues) Prop("railHeight", "Rail Height (m)");
            var bottom = serializedObject.FindProperty("bottomRail");
            EditorGUILayout.PropertyField(bottom);
            if (bottom.boolValue || bottom.hasMultipleDifferentValues) Prop("bottomRailHeight", "Bottom Rail Top (m)");
            Prop("postSize", "Post Width (m)");
            Prop("postSpacing", "Max Post Spacing (m)");
            Prop("postCap", "Post Caps");

            EditorGUILayout.Space();
            var infill = infillTop;
            var kind = infill.hasMultipleDifferentValues ? (RailingInfill)(-1) : (RailingInfill)infill.enumValueIndex;
            if (kind == RailingInfill.Balusters || kind == RailingInfill.Bars || (int)kind < 0)
            {
                if (kind == RailingInfill.Balusters) Prop("turnedBalusters", "Turned");
                Prop("balusterShape", kind == RailingInfill.Bars ? "Bar Shape" : "Baluster Shape");
                Prop("balusterSize", kind == RailingInfill.Bars ? "Bar Size (m)" : "Baluster Size (m)");
            }
            if (kind == RailingInfill.Balusters || (int)kind < 0) Prop("balusterGap", "Max Gap (m)");
            if (kind == RailingInfill.Panel || (int)kind < 0) Prop("panelThickness", "Panel Thickness (m)");
            if (kind == RailingInfill.Bars || (int)kind < 0) Prop("barCount", "Bars");

            EditorGUILayout.Space();
            Prop("colliderType", "Collider");
            if (!follows)
            {
                EditorGUILayout.Space();
                Prop("points", "Corners");
            }
            Done:
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderRailing)t);
            }

            if (targets.Length == 1)
            {
                var rl = (BuilderRailing)target;
                var spec = BuilderSystem.Describe(rl);
                var mb = new MeshBuilder();
                var res = RailingMesher.Build(mb, spec);
                EditorGUILayout.HelpBox($"Length {res.length:0.00} m, {res.posts} post(s)" + (spec.infill == RailingInfill.Balusters ? $", {res.balusters} baluster(s)." : ".") +
                                        (rl.stairs != null ? "\nThe line follows the stairs: change the stairs and the railing follows."
                                            : "\nDrag corners and edge middles in the Scene view, Shift + click an edge middle to add a corner, Delete removes the selected one."),
                    MessageType.None);
                if (spec.height < 0.9f) EditorGUILayout.HelpBox("Railings guarding a drop are usually at least 0.9–1.1 m high.", MessageType.Info);
            }
            EditorGUILayout.Space();
            if (GUILayout.Button(new GUIContent("Bake (keep the mesh, remove the settings)", "Keeps the mesh as it is now and removes the Basic Builder settings. Ctrl+Z undoes it; a backup of the building is kept (History)."))) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), InspectorUI.Tip(serializedObject.FindProperty(name), label), true);

        void OnSceneGUI()
        {
            var rl = (BuilderRailing)target;
            if (rl.stairs == null && PlanHandles.Draw(rl, rl.transform, rl.points, rl.closed, 0f, HandleColor, 2))
                BuilderSystem.Refresh(rl);
            var spec = BuilderSystem.Describe(rl);
            if (spec.path.Count < 2) return;
            using (new Handles.DrawingScope(new Color(0.3f, 0.9f, 0.4f, 1f), rl.transform.localToWorldMatrix))
            {
                Vector3 p = (spec.path[0].p + spec.path[1].p) * 0.5f + Vector3.up * spec.height;
                EditorGUI.BeginChangeCheck();
                Vector3 np = Handles.Slider(p, Vector3.up, HandleUtility.GetHandleSize(p) * 0.5f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float h = np.y - (spec.path[0].p.y + spec.path[1].p.y) * 0.5f;
                    if (!Event.current.control) h = Mathf.Round(h / 0.05f) * 0.05f;
                    Undo.RecordObject(rl, "Railing Height");
                    rl.height = Mathf.Max(0.3f, h);
                    BuilderSystem.Refresh(rl);
                }
                Handles.Label(p, $"  {spec.height:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }
    }
}
