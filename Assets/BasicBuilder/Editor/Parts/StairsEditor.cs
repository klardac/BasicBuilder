using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Stairs inspector (modules: flights and landings in order) and Scene view handles: the arrow at the top sets
    /// the rise, the side cube the width, the dot at the end of a flight its tread depth, and the dot at the end of
    /// a straight landing its depth.
    /// </summary>
    [CustomEditor(typeof(BuilderStairs)), CanEditMultipleObjects]
    internal sealed class BuilderStairsEditor : Editor
    {
        static readonly Color OutlineColor = new Color(0.3f, 0.75f, 1f, 1f);
        static readonly Color SizeColor = new Color(0.3f, 0.9f, 0.4f, 1f);
        static StairPreset preset = StairPreset.LShape;

        /// <summary>The first flight from the side: its steps (or its slope), straight up to its rise.</summary>
        static Vector2[][] Side(StairMesher.Layout lay, StairSpec spec, StairStyle style)
        {
            int n = Mathf.Max(1, lay.modules.Count > 0 ? lay.modules[0].steps : 1);
            float g = Mathf.Max(0.05f, spec.going), r = lay.riser, L = n * g, top = n * r;
            if (style == StairStyle.Ramp) return InspectorUI.Fit(new[] { new Vector2(0f, 0f), new Vector2(L, top), new Vector2(L, 0f), new Vector2(0f, 0f) });
            var p = new List<Vector2> { new Vector2(0f, 0f) };
            for (int k = 0; k < n; k++) { p.Add(new Vector2(k * g, (k + 1) * r)); p.Add(new Vector2((k + 1) * g, (k + 1) * r)); }
            p.Add(new Vector2(L, style == StairStyle.Slab ? top - spec.slabThickness * 2f : 0f));
            p.Add(style == StairStyle.Slab ? new Vector2(spec.slabThickness, 0f) : new Vector2(0f, 0f));
            if (style != StairStyle.Slab) p.Add(new Vector2(0f, 0f));
            return InspectorUI.Fit(p.ToArray());
        }

        public override void OnInspectorGUI()
        {
            var st0 = (BuilderStairs)target;
            var spec0 = BuilderSystem.Describe(st0);
            var lay0 = StairMesher.Plan(spec0);
            int steps = lay0.modules.Sum(m => m.steps);
            InspectorUI.Header(st0.style == StairStyle.Ramp ? "Ramp" : "Stairs", targets.Length > 1 ? $"{targets.Length} stairs selected"
                : $"{steps} steps · riser {Units.Length(lay0.riser)} · rise {Units.Length(spec0.rise)}" + (StairOps.Comfort(lay0.riser, spec0.going) is string comfort ? " · " + comfort : ""), null, "Stairs");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var style = serializedObject.FindProperty("style");
            using (InspectorUI.Section("Shape", "Flights and landings below: add, remove and reorder them, or start from a layout preset."))
            {
                InspectorUI.IconEnum(style, "Style", InspectorUI.StairStyles);
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width", 0.4f, 4f);
                InspectorUI.Length(serializedObject.FindProperty("going"), style.enumValueIndex == (int)StairStyle.Ramp ? "Length Per Step" : "Tread Depth", 0.15f, 3f);
                var autoRise = serializedObject.FindProperty("autoRise");
                EditorGUILayout.PropertyField(autoRise, InspectorUI.Tip(autoRise, "Rise From Level"));
                using (new EditorGUI.DisabledScope(autoRise.boolValue && !autoRise.hasMultipleDifferentValues))
                    InspectorUI.Length(serializedObject.FindProperty("rise"), "Rise", 0.1f, 8f);
                if (style.enumValueIndex == (int)StairStyle.Ramp && targets.Length == 1)
                {
                    float slope = lay0.riser / Mathf.Max(0.01f, st0.going);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox($"Slope {slope * 100f:0.#}% (1:{1f / Mathf.Max(1e-4f, slope):0.#}).", slope > 1f / 12f + 1e-4f ? MessageType.Warning : MessageType.None);
                        if (GUILayout.Button(new GUIContent("Make It 1:12", "A wheelchair ramp's usual slope: the going becomes 12 risers long."), GUILayout.Width(90), GUILayout.Height(38)))
                        {
                            Undo.RecordObject(st0, "Ramp Slope");
                            st0.going = lay0.riser * 12f;
                            BuilderSystem.MarkDirty();
                        }
                    }
                }
                if (targets.Length == 1) InspectorUI.Preview(90f, Side(lay0, spec0, st0.style), "side");
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("stepMaterial", "Steps"), ("sideMaterial", "Sides"), ("undersideMaterial", "Underside"));
            if (InspectorUI.Advanced("Stairs"))
                using (new EditorGUI.IndentLevelScope())
                {
                    var autoSteps = serializedObject.FindProperty("autoSteps");
                    EditorGUILayout.PropertyField(autoSteps, InspectorUI.Tip(autoSteps, "Auto Steps"));
                    using (new EditorGUI.DisabledScope(!autoSteps.boolValue && !autoSteps.hasMultipleDifferentValues))
                        InspectorUI.Length(serializedObject.FindProperty("targetRiser"), "Preferred Riser", 0.1f, 0.25f);
                    if (style.enumValueIndex == (int)StairStyle.Slab || style.hasMultipleDifferentValues)
                        InspectorUI.Length(serializedObject.FindProperty("slabThickness"), "Slab Thickness", 0.05f, 0.5f);
                    InspectorUI.Length(serializedObject.FindProperty("nosing"), "Nosing", 0f, 0.06f);
                    InspectorUI.Length(serializedObject.FindProperty("nosingThickness"), "Nosing Thickness", 0f, 0.08f);
                    InspectorUI.Length(serializedObject.FindProperty("uTurnGap"), "U-Turn Gap", 0f, 1f);
                    Prop("colliderMode", "Collider");
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderStairs)t);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                preset = (StairPreset)EditorGUILayout.EnumPopup(new GUIContent("Layout Preset", "A ready layout (straight, L, U...): pick one, then Apply. It replaces the flights and landings."), preset);
                if (GUILayout.Button(new GUIContent("Apply", "Apply the chosen preset to the selected parts."), GUILayout.Width(60)))
                    foreach (var t in targets) StairOps.ApplyPreset((BuilderStairs)t, preset);
            }

            if (targets.Length == 1) ModulesGUI((BuilderStairs)target);
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Add Railing", GUILayout.Width(EditorGUIUtility.labelWidth - 4));
                if (GUILayout.Button(new GUIContent("Left", "Add a landing that turns left."))) foreach (var t in targets) RailingOps.ForStairs((BuilderStairs)t, RailingSide.Left);
                if (GUILayout.Button(new GUIContent("Right", "Add a landing that turns right."))) foreach (var t in targets) RailingOps.ForStairs((BuilderStairs)t, RailingSide.Right);
                if (GUILayout.Button(new GUIContent("Both", "Add railings on both sides.")))
                    foreach (var t in targets)
                    {
                        RailingOps.ForStairs((BuilderStairs)t, RailingSide.Left);
                        RailingOps.ForStairs((BuilderStairs)t, RailingSide.Right);
                    }
            }
            EditorGUILayout.Space();
            if (GUILayout.Button(new GUIContent("Bake (keep the mesh, remove the settings)", "Keeps the mesh as it is now and removes the Basic Builder settings. A bake cannot be undone."))) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), InspectorUI.Tip(serializedObject.FindProperty(name), label), true);

        static void ModulesGUI(BuilderStairs st)
        {
            var spec = BuilderSystem.Describe(st);
            var lay = StairMesher.Plan(spec);
            var counts = StairMesher.StepCounts(spec);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Modules (bottom to top)", EditorStyles.boldLabel);
            int flight = 0;
            for (int i = 0; i < st.modules.Count; i++)
            {
                var m = st.modules[i];
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUI.BeginChangeCheck();
                    if (m.kind == StairModuleKind.Flight)
                    {
                        int n = flight < counts.Count ? counts[flight] : m.steps;
                        flight++;
                        GUILayout.Label("Flight", GUILayout.Width(55));
                        m.steps = Mathf.Max(1, EditorGUILayout.IntField(st.autoSteps ? "Share" : "Steps", m.steps, GUILayout.MinWidth(120)));
                        if (st.autoSteps) GUILayout.Label($"= {n} steps", EditorStyles.miniLabel, GUILayout.Width(60));
                    }
                    else
                    {
                        GUILayout.Label("Landing", GUILayout.Width(55));
                        m.turn = (StairTurn)EditorGUILayout.EnumPopup(m.turn, GUILayout.MinWidth(80));
                        if (m.turn == StairTurn.Straight)
                        {
                            EditorGUIUtility.labelWidth = 40;
                            m.depth = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Depth", "Landing depth along the walking line (m). 0 = as wide as the stairs."), m.depth, GUILayout.MinWidth(80)));
                            EditorGUIUtility.labelWidth = 0;
                        }
                    }
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(st, "Edit Stair Module");
                        st.modules[i] = m;
                        BuilderSystem.Refresh(st);
                    }
                    using (new EditorGUI.DisabledScope(i == 0))
                        if (GUILayout.Button(new GUIContent("▲", "Move this module up (later on the way up)."), EditorStyles.miniButtonLeft, GUILayout.Width(22))) { StairOps.Move(st, i, -1); GUIUtility.ExitGUI(); }
                    using (new EditorGUI.DisabledScope(i == st.modules.Count - 1))
                        if (GUILayout.Button(new GUIContent("▼", "Move this module down (earlier on the way up)."), EditorStyles.miniButtonMid, GUILayout.Width(22))) { StairOps.Move(st, i, 1); GUIUtility.ExitGUI(); }
                    if (GUILayout.Button(new GUIContent("✕", "Delete this module."), EditorStyles.miniButtonRight, GUILayout.Width(22))) { StairOps.Remove(st, i); GUIUtility.ExitGUI(); }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("+ Flight", "Adds a flight of steps at the top."))) StairOps.Insert(st, st.modules.Count, StairModule.Flight(8));
                if (GUILayout.Button(new GUIContent("+ Landing", "Adds a landing (a flat rest) at the top.")))
                {
                    var menu = new GenericMenu();
                    foreach (StairTurn turn in System.Enum.GetValues(typeof(StairTurn)))
                    {
                        var t = turn;
                        menu.AddItem(new GUIContent("Landing Only/" + ObjectNames.NicifyVariableName(t.ToString())), false, () => StairOps.Insert(st, st.modules.Count, StairModule.Landing(t)));
                        menu.AddItem(new GUIContent("Landing + Flight/" + ObjectNames.NicifyVariableName(t.ToString())), false, () => StairOps.AddTurn(st, t));
                    }
                    menu.ShowAsContext();
                }
            }

            EditorGUILayout.HelpBox(
                $"Rise {lay.rise:0.00} m in {lay.totalSteps} steps: risers {lay.riser * 100f:0.#} cm, treads {spec.going * 100f:0.#} cm.\n" +
                "Scene view: the green arrow sets the rise, the cube the width, the dot at the end of a flight the tread depth. " +
                "With Auto Steps the number of steps follows the rise and each flight's share.", MessageType.None);
            if (!st.modules.Exists(m => m.kind == StairModuleKind.Flight))
                EditorGUILayout.HelpBox("Stairs need at least one flight.", MessageType.Warning);
            string comfort = StairOps.Comfort(lay.riser, spec.going);
            if (comfort != null) EditorGUILayout.HelpBox(comfort, MessageType.Warning);
        }

        void OnSceneGUI()
        {
            var st = (BuilderStairs)target;
            if (!st.modules.Exists(m => m.kind == StairModuleKind.Flight)) return;
            var spec = BuilderSystem.Describe(st);
            var lay = StairMesher.Plan(spec);
            bool snap = !Event.current.control;

            using (new Handles.DrawingScope(OutlineColor, st.transform.localToWorldMatrix))
            {
                // footprints of the modules at their top
                foreach (var pl in lay.modules)
                {
                    float y = pl.y1 + 0.01f;
                    var pts = new[]
                    {
                        pl.Point(0f, pl.acrossMin, y), pl.Point(0f, pl.acrossMax, y), pl.Point(pl.length, pl.acrossMax, y),
                        pl.Point(pl.length, pl.acrossMin, y), pl.Point(0f, pl.acrossMin, y),
                    };
                    Handles.color = OutlineColor;
                    Handles.DrawAAPolyLine(2f, pts);
                    if (pl.kind == StairModuleKind.Flight)
                        Handles.Label(pl.Point(pl.length * 0.5f, pl.acrossMax, y), $"  {pl.steps} × {lay.riser * 100f:0.#} cm", EditorStyles.whiteMiniLabel);
                }

                Handles.color = SizeColor;
                // rise
                Vector3 top = lay.end;
                EditorGUI.BeginChangeCheck();
                Vector3 nt = Handles.Slider(top, Vector3.up, HandleUtility.GetHandleSize(top) * 0.6f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float g = BuilderSettings.instance.SafeGrid;
                    Undo.RecordObject(st, "Stairs Rise");
                    st.autoRise = false;
                    st.rise = Mathf.Max(0.1f, snap ? Mathf.Round(nt.y / g) * g : nt.y);
                    BuilderSystem.Refresh(st);
                }
                Handles.Label(top, $"  rise {lay.rise:0.00} m", EditorStyles.whiteMiniLabel);

                // width, on the first flight's right side
                var first = lay.modules.First(m => m.kind == StairModuleKind.Flight);
                Vector3 side = first.Point(first.length * 0.5f, first.acrossMax, first.y0 + 0.02f);
                EditorGUI.BeginChangeCheck();
                Vector3 ns = Handles.Slider(side, first.Right, HandleUtility.GetHandleSize(side) * 0.07f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float w = Mathf.Max(0.3f, 2f * Vector3.Dot(ns - first.Point(first.length * 0.5f, 0f, first.y0 + 0.02f), first.Right));
                    Undo.RecordObject(st, "Stairs Width");
                    st.width = snap ? Mathf.Max(0.3f, Mathf.Round(w / 0.05f) * 0.05f) : w;
                    BuilderSystem.Refresh(st);
                }

                // tread depth at the end of each flight, depth of straight landings
                foreach (var pl in lay.modules)
                {
                    bool flight = pl.kind == StairModuleKind.Flight;
                    if (!flight && st.modules[pl.module].turn != StairTurn.Straight) continue;
                    Vector3 end = pl.Point(pl.length, 0f, pl.y1 + 0.01f);
                    EditorGUI.BeginChangeCheck();
                    Vector3 ne = Handles.Slider(end, pl.dir, HandleUtility.GetHandleSize(end) * 0.05f, Handles.DotHandleCap, 0f);
                    if (!EditorGUI.EndChangeCheck()) continue;
                    float len = Mathf.Max(0.05f, Vector3.Dot(ne - pl.origin, pl.dir));
                    if (flight)
                    {
                        float going = len / Mathf.Max(1, pl.steps);
                        Undo.RecordObject(st, "Tread Depth");
                        st.going = Mathf.Max(0.1f, snap ? Mathf.Round(going / 0.01f) * 0.01f : going);
                    }
                    else
                    {
                        var m = st.modules[pl.module];
                        m.depth = Mathf.Max(0.1f, snap ? Mathf.Round(len / 0.05f) * 0.05f : len);
                        Undo.RecordObject(st, "Landing Depth");
                        st.modules[pl.module] = m;
                    }
                    BuilderSystem.Refresh(st);
                }
            }
        }
    }
}
