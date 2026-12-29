using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The fields of a 3.0 part's inspector, one drawing pass for one part. Every change goes through <see cref="PlanEdits"/>:
    /// a typed value, a toggle or a material is one Undo step at once; a dragged slider shows a preview while it moves (only the
    /// parts it reaches are made again, the plan unchanged) and becomes one Undo step when let go. Esc during the drag goes back
    /// to where it started; a value that would break the plan stops at the last one that did not.
    /// </summary>
    internal sealed class PlanFields
    {
        public readonly BuildingData data;
        /// <summary>The plan the fields show: the preview while one of them is dragged, else the building's.</summary>
        public readonly BuildingPlan plan;
        readonly PartKind kind;
        readonly int index;
        readonly PartId id;

        /// <summary>Why the last change was refused (shown under its field), null when none was.</summary>
        internal static string Refused;
        // which field of the pass it was (fields are drawn in the same order each pass), and whether it was shown under it
        static int refusedAt = -1, changing = -1;
        int drawn;
        /// <summary>The refusal was shown under its field this pass (else the inspector shows it at the end).</summary>
        internal static bool ShownUnder { get; private set; }
        // why a field's change was refused by the part's own rules (see Reject), null when it was not
        static string rejected;

        /// <summary>A field's change breaks a rule of its part (an opening over another, say): refused, with why.</summary>
        internal static void Reject(string why) => rejected ??= why;

        public PlanFields(BuildingData data, PartKind kind, int index, PartId id)
        {
            this.data = data;
            this.kind = kind;
            this.index = index;
            this.id = id;
            Drag.Poll();
            plan = Drag.data == data && Drag.plan != null ? Drag.plan : data.Plan;
            ShownUnder = false;
        }

        // after each field: its refusal under it
        void Under()
        {
            if (Refused != null && refusedAt == drawn) { EditorGUILayout.HelpBox(Refused, MessageType.Warning); ShownUnder = true; }
            drawn++;
        }

        // ------------------------------------------------------------------ fields

        public void Length(string label, float value, Action<BuildingPlan, float> set, float min, float max, string tip = null)
        {
            bool cm = BuilderSettings.instance.centimetres;
            float k = cm ? 100f : 1f;
            float v = Slider($"{label} ({(cm ? "cm" : "m")})", tip, value * k, min * k, Mathf.Max(max, value) * k, out bool dragged);
            if (!Mathf.Approximately(v, value * k)) Change(label, p => set(p, v / k), dragged);
            Under();
        }

        public void Angle(string label, float value, Action<BuildingPlan, float> set, float min, float max, string tip = null)
        {
            float v = Slider(label + " (°)", tip, value, min, max, out bool dragged);
            if (!Mathf.Approximately(v, value)) Change(label, p => set(p, v), dragged);
            Under();
        }

        public void Number(string label, float value, Action<BuildingPlan, float> set, float min, float max, string tip = null)
        {
            float v = Slider(label, tip, value, min, Mathf.Max(max, value), out bool dragged);
            if (!Mathf.Approximately(v, value)) Change(label, p => set(p, v), dragged);
            Under();
        }

        public void Seconds(string label, float value, Action<BuildingPlan, float> set, float min, float max, string tip = null)
        {
            float v = Slider(label + " (s)", tip, value, min, Mathf.Max(max, value), out bool dragged);
            if (!Mathf.Approximately(v, value)) Change(label, p => set(p, v), dragged);
            Under();
        }

        public void Int(string label, int value, Action<BuildingPlan, int> set, int min, int max, string tip = null)
        {
            float v = Slider(label, tip, value, min, Mathf.Max(max, value), out bool dragged, whole: true);
            int n = Mathf.RoundToInt(v);
            if (n != value) Change(label, p => set(p, n), dragged);
            Under();
        }

        public void Toggle(string label, bool value, Action<BuildingPlan, bool> set, string tip = null)
        {
            bool v = EditorGUILayout.Toggle(new GUIContent(label, tip), value);
            if (v != value) Change(label, p => set(p, v), false);
            Under();
        }

        public void Enum<T>(string label, T value, Action<BuildingPlan, T> set, string tip = null) where T : Enum
        {
            var v = (T)EditorGUILayout.EnumPopup(new GUIContent(label, tip), value);
            if (!v.Equals(value)) Change(label, p => set(p, v), false);
            Under();
        }

        public void Material(string label, Material value, Action<BuildingPlan, Material> set, string tip = null)
        {
            Material v;
            using (new EditorGUILayout.HorizontalScope())
            {
                v = (Material)EditorGUILayout.ObjectField(new GUIContent(label, tip), value, typeof(Material), false);
                // M6.1: an own material cleared, the theme's (or what the slot falls back to) shown again
                using (new EditorGUI.DisabledScope(value == null))
                    if (GUILayout.Button(new GUIContent("Use Theme", "Clears this material: the building's theme fills it (else what it falls back to)."), EditorStyles.miniButton, GUILayout.Width(72))) v = null;
            }
            if (v != value) Change(label, p => set(p, v), false);
            Under();
        }

        /// <summary>M6.1: every material of its own a part has cleared (its theme's again), in one Undo step.</summary>
        public void ResetOverride(bool overridden, Action<BuildingPlan> reset)
        {
            using (new EditorGUI.DisabledScope(!overridden))
                if (GUILayout.Button(new GUIContent("Reset Override", "Clears every material of this part's own (its zones too): its building's theme shows again."), EditorStyles.miniButton))
                    Change("Reset Override", reset, false);
        }

        public void Text(string label, string value, Action<BuildingPlan, string> set, string tip = null)
        {
            string v = EditorGUILayout.DelayedTextField(new GUIContent(label, tip), value ?? "");
            if (v != (value ?? "")) Change(label, p => set(p, v), false);
            Under();
        }

        /// <summary>A value another part keeps: shown greyed out, with why.</summary>
        public static void ReadOnly(string label, string value, string why)
        {
            using (new EditorGUI.DisabledScope(true)) EditorGUILayout.TextField(new GUIContent(label, why), value);
            EditorGUILayout.LabelField(why, EditorStyles.miniLabel);
        }

        /// <summary>A size or count shown, not edited.</summary>
        public static void Info(string label, string value) => EditorGUILayout.LabelField(label, value);

        // a slider with a typed field beside it: dragging the slider previews, typing (Enter or leaving the field) commits once
        static float Slider(string label, string tip, float value, float min, float max, out bool dragged, bool whole = false)
        {
            var r = EditorGUILayout.GetControlRect();
            r = EditorGUI.PrefixLabel(r, new GUIContent(label, tip));
            float fieldWidth = Mathf.Min(64f, r.width * 0.4f);
            var slider = new Rect(r.x, r.y, r.width - fieldWidth - 4f, r.height);
            var field = new Rect(r.xMax - fieldWidth, r.y, fieldWidth, r.height);
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            float s = GUI.HorizontalSlider(slider, Mathf.Clamp(value, min, max), min, max);
            if (whole) s = Mathf.Round(s);
            dragged = !Mathf.Approximately(s, Mathf.Clamp(value, min, max)) && GUIUtility.hotControl != 0;
            float typed = whole ? EditorGUI.DelayedIntField(field, Mathf.RoundToInt(value)) : EditorGUI.DelayedFloatField(field, (float)Math.Round(value, 4));
            EditorGUI.indentLevel = indent;
            if (dragged) return s;
            if (!Mathf.Approximately(typed, (float)Math.Round(value, 4))) return Mathf.Max(min, typed);
            return value;
        }

        // ------------------------------------------------------------------ changes

        void Change(string label, Action<BuildingPlan> set, bool dragged)
        {
            Refused = null;
            changing = drawn;
            if (dragged) { Drag.Move(data, label, set, kind, index, id); return; }
            Drag.Commit();
            Commit(data, label, set);
        }

        /// <summary>One change, one Undo step; the building's geometry made again where it changed. False when refused.</summary>
        internal static bool Commit(BuildingData d, string label, Action<BuildingPlan> set)
        {
            rejected = null;
            bool ok = PlanEdits.Edit(d, label, p => { set(p); return rejected == null; });
            if (!ok) { Refused = $"{label}: {(rejected ?? "that value would break the building").TrimEnd('.')}, so it was not changed."; refusedAt = changing; }
            rejected = null;
            PlanMeshes.Build(d);
            SceneView.RepaintAll();
            return ok;
        }

        /// <summary>
        /// A slider being dragged: the building's plan as it was when the drag began, a copy that follows the slider (shown as a
        /// preview), and the last change that kept the copy valid.
        /// </summary>
        internal static class Drag
        {
            public static BuildingData data;
            public static BuildingPlan plan;
            static string label;
            static Action<BuildingPlan> last;
            // what the preview is of: the building as it was when the drag started, the part and the field. A commit for
            // anything else (the plan changed under it, the part moved in its list or is gone) is dropped, never applied.
            static int revision;
            static PartId part;

            public static bool Active => data != null;

            static Drag()
            {
                // whatever moves the building or the selection under a drag ends it without a change (and without an Undo step)
                Undo.undoRedoPerformed += Cancel;
                AssemblyReloadEvents.beforeAssemblyReload += Cancel;
                UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode += (_, __) => Cancel();
                UnityEditor.SceneManagement.EditorSceneManager.sceneSaving += (_, __) => Cancel();
                EditorApplication.playModeStateChanged += _ => Cancel();
                Selection.selectionChanged += Cancel;
                DirectEdit.SelectionChanged += Cancel;
            }

            public static void Move(BuildingData d, string name, Action<BuildingPlan> set, PartKind kind, int i, PartId id)
            {
                if (data != d || label != name || part != id) Commit();
                if (data == null)
                {
                    data = d;
                    label = name;
                    part = id;
                    revision = d.Revision;
                    plan = Copy(d.Plan);
                    EditorApplication.update -= Poll;
                    EditorApplication.update += Poll;
                }
                rejected = null;
                set(plan);
                if (rejected == null && BuildingPlanOps.Validate(plan)) last = set;
                else
                {
                    // stays at the last value that kept the plan whole
                    plan = Copy(d.Plan);
                    last?.Invoke(plan);
                    Refused = $"{name}: {(rejected ?? "that value would break the building").TrimEnd('.')}; it stays at the last one that does not.";
                    refusedAt = changing;
                }
                rejected = null;
                PlanMeshes.Preview(d, plan, kind, i, id);
                SceneView.RepaintAll();
            }

            /// <summary>The mouse was let go: the last valid value becomes one Undo step.</summary>
            public static void Poll()
            {
                if (data == null) { EditorApplication.update -= Poll; return; }
                if (GUIUtility.hotControl == 0) Commit();
            }

            public static void Commit()
            {
                if (data == null) return;
                var (d, name, set, rev, id) = (data, label, last, revision, part);
                End();
                if (d == null || set == null) return;
                // the building changed under the drag, or the part is not where it was: drop it
                if (d.Revision != rev || !id.IsNone && !d.TryFind(id, out _)) return; // same revision: same lists, so the same index (none: the building's own)
                PlanFields.Commit(d, name, set);
            }

            /// <summary>Esc: the drag is dropped, the building as it was.</summary>
            public static void Cancel() => End();

            static void End()
            {
                var d = data;
                data = null;
                plan = null;
                last = null;
                label = null;
                part = PartId.None;
                EditorApplication.update -= Poll;
                if (d != null) PlanMeshes.EndPreview(d);
            }

            static BuildingPlan Copy(BuildingPlan p)
            {
                var copy = new BuildingPlan();
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(p), copy);
                return copy;
            }
        }

        /// <summary>Esc while a slider is dragged: back to where it started (the inspector calls this first).</summary>
        public static void HandleEscape()
        {
            var e = Event.current;
            if (Drag.Active && e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                Drag.Cancel();
                GUIUtility.hotControl = 0;
                e.Use();
            }
        }
    }
}
