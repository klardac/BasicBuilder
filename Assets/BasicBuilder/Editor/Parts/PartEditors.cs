using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    [CustomEditor(typeof(BuilderWall)), CanEditMultipleObjects]
    internal sealed class BuilderWallEditor : Editor
    {
        static readonly Color HandleColor = new Color(1f, 0.6f, 0.15f, 1f);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            Prop("thickness", "Thickness (m)");
            Prop("alignment", "Line Is On");
            var auto = serializedObject.FindProperty("autoHeight");
            EditorGUILayout.PropertyField(auto, new GUIContent("Height From Level"));
            using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                Prop("height", "Height (m)");
            Prop("baseOffset", "Base Offset (m)");
            Prop("closed", "Closed Loop");
            EditorGUILayout.Space();
            Prop("frontMaterial", "Front");
            Prop("backMaterial", "Back");
            Prop("edgeMaterial", "Top / Ends");
            Prop("jambMaterial", "Openings");
            Prop("generateCollider", "Mesh Collider");
            EditorGUILayout.Space();
            Prop("points", "Corners");
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderWall)t);
            }

            if (targets.Length == 1)
            {
                var w = (BuilderWall)target;
                var info = BuilderSystem.Describe(w);
                EditorGUILayout.HelpBox($"Length {info.path.Length:0.00} m, height {info.Top - info.Bottom:0.00} m, {info.openings.Count} opening(s).\n" +
                                        "Drag corners and edge middles in the Scene view. Shift + click an edge middle adds a corner, " +
                                        "click a corner and drag its blue handle to round it, Delete removes the selected corner. Hold Ctrl to move off the grid.",
                    MessageType.None);
                foreach (var msg in BuilderSystem.Warnings(w)) EditorGUILayout.HelpBox(msg, MessageType.Warning);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reverse Direction"))
                    foreach (var t in targets) PartOps.Reverse((BuilderWall)t);
                using (new EditorGUI.DisabledScope(!targets.Any(t => ((BuilderWall)t).closed)))
                    if (GUILayout.Button("Add Floor Under Loop"))
                        foreach (var t in targets) if (((BuilderWall)t).closed) Selection.activeGameObject = PartOps.FloorFromWall((BuilderWall)t).gameObject;
            }
            if (GUILayout.Button("Bake (keep the mesh, remove the settings)")) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), new GUIContent(label), true);

        void OnSceneGUI()
        {
            var w = (BuilderWall)target;
            if (PlanHandles.Draw(w, w.transform, w.points, w.closed, w.baseOffset, HandleColor, w.closed ? 3 : 2))
                BuilderSystem.Refresh(w);
            HeightHandle(w);
        }

        static void HeightHandle(BuilderWall w)
        {
            if (w.points.Count < 2) return;
            var info = BuilderSystem.Describe(w);
            if (info.path.PieceCount == 0) return;
            float s = info.path.stations[1] * 0.5f;
            using (new Handles.DrawingScope(new Color(0.3f, 0.9f, 0.4f, 1f), w.transform.localToWorldMatrix))
            {
                Vector3 p = info.path.Position(s, info.spec.offset, info.Top);
                EditorGUI.BeginChangeCheck();
                Vector3 np = Handles.Slider(p, Vector3.up, HandleUtility.GetHandleSize(p) * 0.6f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float h = np.y - info.Bottom;
                    if (!Event.current.control) h = Mathf.Round(h / BuilderSettings.instance.SafeGrid) * BuilderSettings.instance.SafeGrid;
                    Undo.RecordObject(w, "Wall Height");
                    w.autoHeight = false;
                    w.height = Mathf.Max(0.1f, h);
                    BuilderSystem.Refresh(w);
                }
            }
        }
    }

    [CustomEditor(typeof(BuilderFloor)), CanEditMultipleObjects]
    internal sealed class BuilderFloorEditor : Editor
    {
        static readonly Color HandleColor = new Color(0.3f, 0.75f, 1f, 1f);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var auto = serializedObject.FindProperty("autoThickness");
            EditorGUILayout.PropertyField(auto, new GUIContent("Thickness From Level"));
            using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("thickness"), new GUIContent("Thickness (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("topOffset"), new GUIContent("Top Offset (m)"));
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("topMaterial"), new GUIContent("Top"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("bottomMaterial"), new GUIContent("Underside"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("edgeMaterial"), new GUIContent("Edges"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), new GUIContent("Mesh Collider"));
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("points"), new GUIContent("Corners"), true);
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderFloor)t);
            }
            EditorGUILayout.HelpBox("Drag corners and edge middles in the Scene view. Shift + click an edge middle adds a corner, " +
                                    "click a corner and drag its blue handle to round it (a radius of half the width makes a half circle).", MessageType.None);
            if (GUILayout.Button("Add Railing Along The Edge"))
                foreach (var t in targets) Selection.activeGameObject = RailingOps.AlongFloor((BuilderFloor)t).gameObject;
            if (GUILayout.Button("Bake (keep the mesh, remove the settings)")) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void OnSceneGUI()
        {
            var f = (BuilderFloor)target;
            if (PlanHandles.Draw(f, f.transform, f.points, true, f.topOffset, HandleColor, 3))
                BuilderSystem.Refresh(f);
        }
    }

    [CustomEditor(typeof(BuilderOpening)), CanEditMultipleObjects]
    internal sealed class BuilderOpeningEditor : Editor
    {
        static float sill = 0.9f, spacing = 0.6f;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var kind = serializedObject.FindProperty("kind");
            var shape = serializedObject.FindProperty("shape");
            EditorGUILayout.PropertyField(kind);
            EditorGUILayout.PropertyField(shape);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("width"), new GUIContent("Width (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("height"), new GUIContent("Height (m)"));
            if (shape.enumValueIndex == (int)OpeningShape.Arch || shape.hasMultipleDifferentValues)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("archRise"), new GUIContent("Arch Rise (m)"));
            if (shape.enumValueIndex != (int)OpeningShape.Rectangle || shape.hasMultipleDifferentValues)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("smoothness"));
            if (kind.enumValueIndex == (int)OpeningKind.Niche || kind.hasMultipleDifferentValues)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("nicheDepth"), new GUIContent("Niche Depth (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("faceBack"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("holeOffset"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("snapToWall"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty();
            }

            var list = targets.Cast<BuilderOpening>().ToList();
            if (list.Any(o => o.Wall == null))
                EditorGUILayout.HelpBox("An opening cuts the Basic Builder wall it is placed under (make it a child of the wall).", MessageType.Warning);
            foreach (var w in list.Select(o => o.Wall).Where(w => w != null).Distinct())
                foreach (var msg in BuilderSystem.Warnings(w))
                    if (list.Any(o => msg.StartsWith(o.name + ":"))) EditorGUILayout.HelpBox(msg, MessageType.Warning);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Fit To Model")) foreach (var o in list) OpeningOps.FitToModel(o);
                if (GUILayout.Button("Flip Side")) foreach (var o in list) OpeningOps.Flip(o);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(list.Count > 1 ? "Align (by the hole's edges)" : "Height", EditorStyles.boldLabel);
            if (list.Count > 1)
                using (new EditorGUILayout.HorizontalScope())
                {
                    var reference = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<BuilderOpening>() : null;
                    if (GUILayout.Button("Bottoms")) OpeningOps.AlignHeights(list, reference, 0);
                    if (GUILayout.Button("Middles")) OpeningOps.AlignHeights(list, reference, 1);
                    if (GUILayout.Button("Tops")) OpeningOps.AlignHeights(list, reference, 2);
                }
            using (new EditorGUILayout.HorizontalScope())
            {
                sill = EditorGUILayout.FloatField("Sill Height (m)", sill);
                if (GUILayout.Button("Set", GUILayout.Width(50))) OpeningOps.SetSillHeight(list, sill);
            }
            if (list.Count > 1)
            {
                EditorGUILayout.LabelField("Along the Wall", EditorStyles.boldLabel);
                if (list.Count > 2 && GUILayout.Button("Distribute Evenly")) OpeningOps.DistributeEvenly(list);
                using (new EditorGUILayout.HorizontalScope())
                {
                    spacing = EditorGUILayout.FloatField("Gap (m)", spacing);
                    if (GUILayout.Button("Set", GUILayout.Width(50))) OpeningOps.SetSpacing(list, spacing);
                }
            }
        }

        void OnSceneGUI()
        {
            var o = (BuilderOpening)target;
            var t = o.transform;
            float snap = Event.current.control ? 0f : 0.05f;
            using (new Handles.DrawingScope(new Color(0.3f, 1f, 0.5f, 1f), Matrix4x4.TRS(t.position, t.rotation, Vector3.one)))
            {
                Vector2 off = o.holeOffset;
                var outline = OpeningOps.Outline(o);
                Handles.DrawAAPolyLine(3f, outline.ToArray());

                Vector3 right = new Vector3(off.x + o.width * 0.5f, off.y + o.height * 0.5f, 0f);
                EditorGUI.BeginChangeCheck();
                Vector3 nr = Handles.Slider(right, Vector3.right, HandleUtility.GetHandleSize(right) * 0.06f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(o, "Opening Width");
                    float w = Mathf.Max(0.1f, 2f * (nr.x - off.x));
                    o.width = snap > 0 ? Mathf.Round(w / snap) * snap : w;
                    BuilderSystem.MarkDirty();
                }
                Vector3 top = new Vector3(off.x, off.y + o.height, 0f);
                EditorGUI.BeginChangeCheck();
                Vector3 nt = Handles.Slider(top, Vector3.up, HandleUtility.GetHandleSize(top) * 0.06f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(o, "Opening Height");
                    float h = Mathf.Max(0.1f, nt.y - off.y);
                    o.height = snap > 0 ? Mathf.Round(h / snap) * snap : h;
                    BuilderSystem.MarkDirty();
                }
                Handles.Label(top, $"  {o.width:0.00} x {o.height:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }
    }
}
