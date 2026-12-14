using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    [CustomEditor(typeof(Building))]
    internal sealed class BuildingEditor : Editor
    {
        static readonly string[] VisibilityLabels = { "All Levels", "Active Only", "Active & Below" };
        static int repeatFrom, repeatTo, repeatTimes = 1;

        public override void OnInspectorGUI()
        {
            var b = (Building)target;
            var lv = b.GetLevels();
            InspectorUI.Header("Building", $"{lv.Count} level(s) · {Units.Length(lv.Sum(x => x.height))} high · active: {(b.ActiveLevel != null ? b.ActiveLevel.name : "none")}", null, "Building");
            if (targets.Length == 1)
                EditorGUILayout.LabelField(new GUIContent(MeshStats.Of(b.gameObject).ToString(), "What the building weighs now: its triangles (and the quads among them), colliders, materials and meshes. Check them before a bake."), EditorStyles.miniLabel);
            serializedObject.Update();
            var theme = serializedObject.FindProperty("theme");
            EditorGUILayout.PropertyField(theme, InspectorUI.Tip(theme, "Theme"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("defaultLevelHeight"), InspectorUI.Tip(serializedObject.FindProperty("defaultLevelHeight"), "New Level (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("defaultSlabThickness"), InspectorUI.Tip(serializedObject.FindProperty("defaultSlabThickness"), "New Slab (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("foundationDepth"), InspectorUI.Tip(serializedObject.FindProperty("foundationDepth"), "Foundation Depth (m)"));
            if (serializedObject.FindProperty("foundationDepth").floatValue > 0f)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("foundationMaterial"), InspectorUI.Tip(serializedObject.FindProperty("foundationMaterial"), "Foundation Material"));
            if (serializedObject.ApplyModifiedProperties()) BuilderSystem.MarkDirty(targets);
            if (targets.Length == 1)
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Add Reflection Probes", "A box-projected reflection probe filling each room (made again on each press).")))
                        Debug.Log($"[Basic Builder] {ProbeOps.AddReflectionProbes(b)} reflection probe(s) in {b.name}.");
                    if (GUILayout.Button(new GUIContent("Add Occlusion Portals", "A portal in every door and window; a door's shuts with its leaves (made again on each press).")))
                        Debug.Log($"[Basic Builder] {ProbeOps.AddOcclusionPortals(b)} occlusion portal(s) in {b.name}.");
                }
            if (b.theme != null && targets.Length == 1 &&
                GUILayout.Button(new GUIContent("Use The Theme Everywhere", "Parts keep the materials you gave them by hand. This takes those off wherever the theme has one, so the whole building follows the theme.")) &&
                EditorUtility.DisplayDialog("Use The Theme Everywhere", $"Take the materials given by hand off every part of {b.name}, wherever the theme has one? Ctrl+Z brings them back.", "Use The Theme", "Cancel"))
                ThemeOps.UseEverywhere(b);

            if (targets.Length > 1) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Levels", EditorStyles.boldLabel);
            var levels = b.GetLevels();
            var active = b.ActiveLevel;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(22);
                GUILayout.Label(new GUIContent("Name", "The level's name."), EditorStyles.miniLabel);
                GUILayout.Label(new GUIContent("Height", "Floor-to-floor height (m): changing it moves every level above."), EditorStyles.miniLabel, GUILayout.Width(56));
                GUILayout.Label(new GUIContent("Slab", "Thickness of the level's floor slab (m)."), EditorStyles.miniLabel, GUILayout.Width(48));
                GUILayout.Label(new GUIContent("Floor at", "Height of the level's floor above the building's base."), EditorStyles.miniLabel, GUILayout.Width(64));
            }
            for (int i = levels.Count - 1; i >= 0; i--)
            {
                var l = levels[i];
                // a table: every other level shaded, the active one marked; its numbers, and its buttons under them
                using (var row = new EditorGUILayout.VerticalScope())
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        if (l == active) EditorGUI.DrawRect(row.rect, new Color(1f, 0.55f, 0.15f, 0.12f));
                        else if (i % 2 == 0) EditorGUI.DrawRect(row.rect, new Color(1f, 1f, 1f, EditorGUIUtility.isProSkin ? 0.03f : 0.25f));
                    }
                    bool isActive = l == active;
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Toggle(isActive, GUIContent.none, EditorStyles.radioButton, GUILayout.Width(18)) && !isActive)
                        LevelOps.SetActive(b, l);
                    GUILayout.Label(l.name, isActive ? EditorStyles.boldLabel : EditorStyles.label);

                    EditorGUI.BeginChangeCheck();
                    float h = EditorGUILayout.DelayedFloatField(l.height, GUILayout.Width(56));
                    float slab = EditorGUILayout.DelayedFloatField(l.slabThickness, GUILayout.Width(48));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(l, "Change Level");
                        l.height = Mathf.Max(0.5f, h);
                        l.slabThickness = Mathf.Max(0f, slab);
                        LevelOps.Restack(b);
                    }
                    if (l.autoElevation) GUILayout.Label($"{l.elevation:+0.00;-0.00;0.00} m", GUILayout.Width(64));
                    else
                    {
                        EditorGUI.BeginChangeCheck();
                        float e = EditorGUILayout.DelayedFloatField(l.elevation, GUILayout.Width(64));
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(l, "Change Level");
                            l.elevation = e;
                            LevelOps.Restack(b);
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(22);
                    bool hidden = LevelOps.IsHidden(l), locked = LevelOps.IsLocked(l), ghost = LevelOps.IsGhost(l);
                    var eye = EditorGUIUtility.IconContent(hidden ? "scenevis_hidden_hover" : "scenevis_visible_hover").image;
                    if (GUILayout.Button(new GUIContent(eye, hidden ? "Hidden in the Scene view: click to show" : "Click to hide in the Scene view"),
                            EditorStyles.miniButtonLeft, GUILayout.Width(26), GUILayout.Height(18))) LevelOps.SetHidden(l, !hidden);
                    if (GUILayout.Toggle(ghost, new GUIContent("G", "Ghost: hidden, its walls and floors drawn as outlines"), EditorStyles.miniButtonMid, GUILayout.Width(22)) != ghost)
                    {
                        if (ghost) LevelOps.SetHidden(l, false);
                        else LevelOps.SetGhost(l, true);
                    }
                    if (GUILayout.Toggle(locked, new GUIContent("L", "Locked: parts cannot be picked in the Scene view"), EditorStyles.miniButtonRight, GUILayout.Width(22)) != locked)
                        LevelOps.SetLocked(l, !locked);
                    if (GUILayout.Button(new GUIContent("▲", "Move this level up one (with everything on it)"), EditorStyles.miniButtonLeft, GUILayout.Width(20))) { LevelOps.MoveLevel(l, 1); GUIUtility.ExitGUI(); }
                    if (GUILayout.Button(new GUIContent("▼", "Move this level down one"), EditorStyles.miniButtonMid, GUILayout.Width(20))) { LevelOps.MoveLevel(l, -1); GUIUtility.ExitGUI(); }
                    if (GUILayout.Button(new GUIContent("+", "Copy this level, with everything on it, right above it"), EditorStyles.miniButtonRight, GUILayout.Width(20)))
                    { Selection.activeGameObject = LevelOps.DuplicateLevel(l).gameObject; GUIUtility.ExitGUI(); }
                    if (GUILayout.Button(new GUIContent("Select", "Select this level's object."), EditorStyles.miniButton, GUILayout.Width(48))) Selection.activeGameObject = l.gameObject;
                    EditorGUILayout.EndHorizontal();
                }
            }

            // repeat a level or a run of levels, many times at once
            if (targets.Length == 1 && levels.Count > 0)
                using (new EditorGUILayout.HorizontalScope())
                {
                    var names = levels.Select(x => x.name).ToArray();
                    repeatFrom = Mathf.Clamp(repeatFrom, 0, levels.Count - 1);
                    repeatTo = Mathf.Clamp(repeatTo, repeatFrom, levels.Count - 1);
                    GUILayout.Label(new GUIContent("Repeat", "Copies these levels, with everything on them, right above them; the levels above move up. One undo step."), GUILayout.Width(44));
                    repeatFrom = EditorGUILayout.Popup(repeatFrom, names);
                    GUILayout.Label("to", GUILayout.Width(16));
                    repeatTo = EditorGUILayout.Popup(repeatTo, names);
                    GUILayout.Label("x", GUILayout.Width(10));
                    repeatTimes = Mathf.Clamp(EditorGUILayout.IntField(repeatTimes, GUILayout.Width(32)), 1, 99);
                    if (GUILayout.Button(new GUIContent("Repeat", "When the run is the top of the building, only the new top keeps the roofs."), EditorStyles.miniButton, GUILayout.Width(52)))
                    {
                        var made = LevelOps.RepeatLevels(levels[repeatFrom], levels[repeatTo], repeatTimes);
                        if (made.Count > 0) Selection.activeGameObject = made[made.Count - 1].gameObject;
                        GUIUtility.ExitGUI();
                    }
                }

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Add Level Above", "Adds a level on top of the building."))) Selection.activeGameObject = LevelOps.AddLevel(b, true).gameObject;
                if (GUILayout.Button(new GUIContent("Add Basement", "Adds a level under the building."))) Selection.activeGameObject = LevelOps.AddLevel(b, false).gameObject;
                using (new EditorGUI.DisabledScope(active == null || levels.Count <= 1))
                    if (GUILayout.Button(new GUIContent("Remove Active Level", "Deletes the active level with everything on it (it can be undone).")) && ConfirmRemove(active))
                    {
                        LevelOps.RemoveLevel(active);
                        GUIUtility.ExitGUI();
                    }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scene View", EditorStyles.boldLabel);
            var vis = LevelOps.GetVisibility(b);
            int nv = GUILayout.Toolbar((int)vis, VisibilityLabels);
            if (nv != (int)vis) LevelOps.ApplyVisibility(b, (LevelVisibility)nv);
            EditorGUILayout.HelpBox("Levels stack automatically: changing a level's height moves every level above it, with everything on it. " +
                "Put parts under a level (or use Tools > Basic Builder > Move Selection To Active Level).", MessageType.None);
        }

        internal static bool ConfirmRemove(BuildingLevel l)
        {
            int parts = l.transform.childCount;
            string msg = parts > 0 ? $"Remove '{l.name}' and the {parts} object(s) on it? (Undo brings them back.)" : $"Remove '{l.name}'?";
            return EditorUtility.DisplayDialog("Remove Level", msg, "Remove", "Cancel");
        }
    }

    [CustomEditor(typeof(BuildingLevel)), CanEditMultipleObjects]
    internal sealed class BuildingLevelEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var l = (BuildingLevel)target;
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("index"));
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("height"), InspectorUI.Tip(serializedObject.FindProperty("height"), "Height (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("slabThickness"), InspectorUI.Tip(serializedObject.FindProperty("slabThickness"), "Slab Thickness (m)"));
            var auto = serializedObject.FindProperty("autoElevation");
            EditorGUILayout.PropertyField(auto);
            using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("elevation"), InspectorUI.Tip(serializedObject.FindProperty("elevation"), "Floor Level (m)"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets)
                {
                    var lv = (BuildingLevel)t;
                    lv.height = Mathf.Max(0.5f, lv.height);
                    lv.slabThickness = Mathf.Max(0f, lv.slabThickness);
                    LevelOps.Restack(lv.Building);
                }
            }
            if (targets.Length > 1) return;

            EditorGUILayout.LabelField("Room Height", $"{LevelOps.ClearHeight(l):0.00} m (up to the next slab)");
            var b = l.Building;
            if (b == null)
            {
                EditorGUILayout.HelpBox("A level must be a direct child of a Building.", MessageType.Warning);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(b.ActiveLevel == l))
                    if (GUILayout.Button(new GUIContent("Set Active", "Make this level the one new parts are drawn on."))) LevelOps.SetActive(b, l);
                if (GUILayout.Button(new GUIContent("Select Building", "Select the building this level belongs to."))) Selection.activeGameObject = b.gameObject;
            }
        }
    }
}
