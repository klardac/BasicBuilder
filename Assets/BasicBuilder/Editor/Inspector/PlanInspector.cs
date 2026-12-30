using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The 3.0 inspector's drawing: one code for both ways in (Unity's Inspector on a <see cref="BuildingData"/>, and the Basic
    /// Builder Inspector window). It shows the selected part (picked in the Scene view: Unity's selection is left alone), or the
    /// building when no part is selected; once the selection is gone it shows nothing of the old part. It never makes objects.
    /// </summary>
    internal static partial class PlanInspector
    {
        static readonly Color Teal = new Color(0.15f, 0.7f, 0.7f);
        static GUIStyle title, system;

        /// <summary>Draws the selection if it is a part of <paramref name="d"/> (any 3.0 building when null), else the building.</summary>
        public static void Draw(BuildingData d)
        {
            PlanFields.HandleEscape();
            var sel = BuilderSelection.Current;
            if (sel.Backend == BackendKind.Plan && sel.Data != null && (d == null || sel.Data == d) && !sel.PartId.IsNone) d = sel.Data;
            else sel = default;
            if (d == null) { EditorGUILayout.HelpBox("No Plan 3.0 building or part is selected.", MessageType.None); return; }
            if (!d.Usable)
            {
                Header(d, null);
                EditorGUILayout.HelpBox("This building's plan is of another version or broken, so it is shown and left as it is.", MessageType.Warning);
                return;
            }
            Header(d, sel);
            EditorGUI.indentLevel = 0;
            switch (sel.PartKind)
            {
                case PartKind.Wall: Wall(d, sel); break;
                case PartKind.Opening: Opening(d, sel.PartId); break;
                case PartKind.Room: Room(d, sel.PartId); break;
                case PartKind.Floor: Floor(d, sel); break;
                case PartKind.Roof: Roof(d, sel.PartId); break;
                case PartKind.RoofPart: RoofPart(d, sel.PartId); break;
                case PartKind.Stairs: Stairs(d, sel.PartId); break;
                case PartKind.Railing: Railing(d, sel.PartId); break;
                case PartKind.Column: Column(d, sel.PartId); break;
                case PartKind.Furniture: Furniture(d, sel.PartId); break;
                case PartKind.Moulding: Moulding(d, sel.PartId); break;
                case PartKind.Rug: Rug(d, sel.PartId); break;
                case PartKind.Array: Array(d, sel.PartId); break;
                case PartKind.Cutter: Cutter(d, sel.PartId); break;
                case PartKind.Level: Level(d, sel.PartId); break;
                default: Building(d); break;
            }
            if (PlanFields.Refused != null && !PlanFields.ShownUnder) EditorGUILayout.HelpBox(PlanFields.Refused, MessageType.Warning);
        }

        // ------------------------------------------------------------------ header

        static void Header(BuildingData d, BuilderSelection? sel)
        {
            title ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            system ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight };
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("BASIC BUILDER", EditorStyles.miniBoldLabel);
                var c = GUI.contentColor;
                GUI.contentColor = Teal;
                GUILayout.Label("PLAN 3.0 ALPHA", system);
                GUI.contentColor = c;
            }
            string path = d.name;
            if (sel is BuilderSelection s && !s.IsNone)
            {
                if (!s.LevelId.IsNone) path += " / " + LevelName(d.Plan, s.LevelId);
                if (s.PartKind != PartKind.Level) path += " / " + KindName(s.PartKind);
            }
            EditorGUILayout.LabelField(path, EditorStyles.miniLabel);
            var line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(line, new Color(0.5f, 0.5f, 0.5f, 0.5f));
            EditorGUILayout.Space(2f);
        }

        internal static string LevelName(BuildingPlan p, PartId level)
        {
            int i = p.levels.FindIndex(l => l.id == level);
            return i >= 0 ? "Level " + (i + 1) : "Level";
        }

        static string KindName(PartKind k) => k switch
        {
            PartKind.RoofPart => "Roof Part",
            PartKind.Stairs => "Stairs",
            _ => ObjectNames.NicifyVariableName(k.ToString()),
        };

        static void Title(string kind) => GUILayout.Label(kind.ToUpperInvariant(), title);

        // ------------------------------------------------------------------ sections

        /// <summary>A foldout section, open or shut as it was left (per section, for the session).</summary>
        static bool Fold(string name, bool open = true)
        {
            string key = "BasicBuilder.PlanInspector." + name.Split('(')[0].Trim();
            bool was = SessionState.GetBool(key, open);
            bool now = EditorGUILayout.Foldout(was, name, true, EditorStyles.foldoutHeader);
            if (now != was) SessionState.SetBool(key, now);
            return now;
        }

        static void Buttons(params (string label, bool on, System.Action run)[] buttons)
        {
            EditorGUILayout.Space(4f);
            var line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(line, new Color(0.5f, 0.5f, 0.5f, 0.5f));
            using (new EditorGUILayout.HorizontalScope())
                foreach (var (label, on, run) in buttons)
                    using (new EditorGUI.DisabledScope(!on))
                        if (GUILayout.Button(label)) run();
        }

        /// <summary>Selects a part of the building (Basic Builder's selection: no Undo step, Unity's selection unchanged).</summary>
        internal static void Select(BuildingData d, PartId id) => DirectEdit.SelectId(d, id);

        /// <summary>The building itself: the part selection cleared, Unity's selection on the building's object.</summary>
        internal static void SelectBuilding(BuildingData d)
        {
            DirectEdit.ClearSelection();
            Selection.activeGameObject = d.gameObject;
        }

        // ------------------------------------------------------------------ the building and its levels

        static string presetName = "";
        static int presetPick;
        static string presetNote;

        // M6.5c: materials that are not assets, asked about before saving (they would be lost)
        static UnsavedMaterials Ask(List<Material> unsaved)
        {
            if (unsaved.Count == 0) return UnsavedMaterials.Skip;
            int c = EditorUtility.DisplayDialogComplex("Materials that are not assets",
                $"{unsaved.Count} material(s) of this are not assets ({string.Join(", ", unsaved.Take(4).Select(m => m.name))}). A preset cannot keep them as they are.",
                "Save Materials as Assets", "Cancel", "Skip Unsaved Materials");
            return c == 0 ? UnsavedMaterials.SaveAsAssets : c == 2 ? UnsavedMaterials.Skip : UnsavedMaterials.Cancel;
        }

        /// <summary>M6.3: the part's presets: one applied (its place and shape kept), this part saved as one, one updated or duplicated; 2.43's too.</summary>
        static bool renameRoom; // M7.9c: a room preset gives its name only when asked

        internal static void Presets(BuildingData d, PartKind kind, int index)
        {
            if (!PlanPresets.Kinds(kind)) return;
            if (kind == PartKind.Room) renameRoom = EditorGUILayout.Toggle(new GUIContent("Rename Room", "The preset's room name too (off: only the floor's settings)."), renameRoom);
            var fit = PlanPresets.All(kind).Where(x => PlanPresets.Fits(x, d.Plan, kind, index)).Cast<Object>()
                .Concat(PresetOps.All().Where(x => PlanPresets.KindOf(x) == kind)).ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                presetPick = Mathf.Clamp(presetPick, 0, Mathf.Max(0, fit.Count - 1));
                presetPick = EditorGUILayout.Popup(new GUIContent("Preset", "3.0 presets of this kind, then 2.43 part presets (their settings of the same name)."), presetPick,
                    fit.Select(x => x is UnityEditor.Presets.Preset ? x.name + " (2.43)" : x.name).ToArray());
                using (new EditorGUI.DisabledScope(fit.Count == 0))
                    if (GUILayout.Button("Apply", EditorStyles.miniButton, GUILayout.Width(50)))
                    {
                        var x = fit[presetPick];
                        presetNote = null;
                        if (x is PlanPartPreset pp) PlanPresets.Apply(d, pp, kind, index, renameRoom);
                        else if (PlanPresets.Apply(d, (UnityEditor.Presets.Preset)x, kind, index, out var left) && left.Count > 0)
                            presetNote = $"From {x.name}, left out (no such setting in 3.0): {string.Join(", ", left)}.";
                    }
            }
            if (presetNote != null) EditorGUILayout.HelpBox(presetNote, MessageType.Info);
            presetName = EditorGUILayout.TextField(new GUIContent("Name", "A new preset's name (empty: the part's kind)."), presetName);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Save As New", "This part's settings as a preset (not its place or shape)."), EditorStyles.miniButton))
                {
                    var how = Ask(PlanPresets.Unsaved(d.Plan, kind, index));
                    if (how != UnsavedMaterials.Cancel) EditorGUIUtility.PingObject(PlanPresets.Save(d.Plan, kind, index, presetName, how));
                }
                var chosen = fit.Count > 0 ? fit[presetPick] as PlanPartPreset : null;
                using (new EditorGUI.DisabledScope(chosen == null))
                {
                    if (GUILayout.Button(new GUIContent("Update", "The chosen preset made again from this part."), EditorStyles.miniButton))
                    {
                        var how = Ask(PlanPresets.Unsaved(d.Plan, kind, index));
                        if (how != UnsavedMaterials.Cancel) PlanPresets.Update(chosen, d.Plan, kind, index, how);
                    }
                    if (GUILayout.Button(new GUIContent("Duplicate", "A copy of the chosen preset."), EditorStyles.miniButton)) EditorGUIUtility.PingObject(PlanPresets.Duplicate(chosen));
                }
            }
        }

        static void Building(BuildingData d)
        {
            var p = d.Plan;
            Title("Building");
            PlanFields.Info("Levels", p.levels.Count.ToString());
            PlanFields.Info("Walls", p.walls.Count.ToString());
            PlanFields.Info("Openings", p.openings.Count.ToString());
            PlanFields.Info("Floors · Roofs", $"{p.floors.Count} · {p.roofs.Count}");
            PlanFields.Info("Rooms · Stairs · Railings", $"{p.rooms.Count} · {p.stairs.Count} · {p.railings.Count}");
            var f = new PlanFields(d, PartKind.None, -1, PartId.None);
            if (Fold("Building"))
            {
                f.Enum("Colliders", f.plan.colliders, (q, v) => q.colliders = v, "Simple boxes, the exact meshes, or none.");
                if (f.plan.colliders == PartCollider.Simple)
                    using (new EditorGUI.IndentLevelScope())
                        f.Toggle("Merge Boxes", f.plan.mergeColliders, (q, v) => q.mergeColliders = v,
                            "Boxes that together make exactly one box become that box: the same shape, fewer colliders. Openings stay open.");
                f.Length("Foundation Depth", f.plan.foundationDepth, (q, v) => q.foundationDepth = v, 0f, 100f, "A skirt round the outside of the first level's floors, this far down below its floor, for uneven ground. 0: none.");
                if (f.plan.foundationDepth > 0f)
                    using (new EditorGUI.IndentLevelScope())
                        f.Material("Foundation Material", f.plan.foundationMaterial, (q, v) => q.foundationMaterial = v, "Empty: the theme's outside wall material.");
                f.Length("New Level Height", f.plan.defaultLevelHeight, (q, v) => q.defaultLevelHeight = v, 0.5f, 20f, "Floor-to-floor height of new levels.");
                f.Length("New Level Slab", f.plan.defaultSlab, (q, v) => q.defaultSlab = v, 0f, 2f, "Slab thickness of new levels.");
                UvFields(f, "UV Override", f.plan.uv, q => q.uv, (q, u) => q.uv = u, "the materials' own tiling");
                var theme = (BuildingTheme)EditorGUILayout.ObjectField(new GUIContent("Theme", "The materials the building's parts take where they have none of their own."), f.plan.theme, typeof(BuildingTheme), false);
                if (theme != f.plan.theme) PlanFields.Commit(d, "Theme", q => q.theme = theme);
            }
            if (Fold("Preset", false))
            {
                presetName = EditorGUILayout.TextField(new GUIContent("Name", "The preset's name (empty: the building's)."), presetName);
                if (GUILayout.Button(new GUIContent("Save Building Preset", "The whole building as an asset: placed again, it is a building of its own.")))
                {
                    var how = Ask(PlanPresets.Unsaved(d.Plan));
                    if (how != UnsavedMaterials.Cancel) EditorGUIUtility.PingObject(PlanPresets.SaveBuilding(d, presetName, how));
                }
            }
            if (Fold($"Levels ({p.levels.Count})"))
            {
                foreach (var l in p.levels)
                {
                    var id = l.id;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(LevelName(p, id), $"{Units.Length(l.elevation)} up, {Units.Length(l.height)} high");
                        if (GUILayout.Button("Select", GUILayout.Width(60f))) Select(d, id);
                    }
                }
                Buttons(("Add Level Above", true, () => AddLevel(d, true)), ("Add Basement", true, () => AddLevel(d, false)),
                    ("Stack Levels", p.levels.Exists(l => l.manualElevation), () => PlanFields.Commit(d, "Stack Levels", BuildingPlanOps.StackAll)));
            }
            EditorGUILayout.HelpBox("Click a wall, opening, floor, roof or stairs in the Scene view to edit it here.", MessageType.None);
        }

        static void Level(BuildingData d, PartId id)
        {
            int i = d.Plan.levels.FindIndex(l => l.id == id);
            if (i < 0) return;
            var f = new PlanFields(d, PartKind.Level, i, id);
            var l = f.plan.levels[i];
            Title("Level");
            PlanFields.Info("Walls on it", f.plan.walls.Count(w => w.level == id).ToString());
            if (Fold("Shape"))
            {
                f.Toggle("Auto Elevation", !l.manualElevation, (q, v) => { Set(q, i, (ref PlanLevel x) => x.manualElevation = !v); BuildingPlanOps.Stack(q); },
                    "On: stacked on the levels below (a basement under those above), moving when their heights change. Off: it stays where it is set.");
                using (new EditorGUI.DisabledScope(!l.manualElevation))
                    f.Length("Elevation", l.elevation, (q, v) => { Set(q, i, (ref PlanLevel x) => x.elevation = v); BuildingPlanOps.Stack(q); }, -100f, 300f, "Its floor's height above the building's base (set by Auto Elevation while it is on).");
                f.Length("Height", l.height, (q, v) => BuildingPlanOps.SetLevelHeight(q, id, v), 0.5f, 8f, "Floor to floor: the levels above move with it (and stairs up to them).");
                f.Length("Slab", l.slab, (q, v) => Set(q, i, (ref PlanLevel x) => x.slab = v), 0f, 1f, "The floor's thickness under this level (walls with Height From Level stop under the next one's).");
            }
            Buttons(("Add Plan Image", true, () => PlanImageOps.Create(d, id)), ("Delete Level", f.plan.levels.Count > 1, () => DirectEdit.DeleteLevel(d, id)), ("Select Building", true, () => SelectBuilding(d)));
        }

        /// <summary>A level above the building or under it (its new-level height and slab), stacked, selected. One Undo step.</summary>
        internal static PartId AddLevel(BuildingData d, bool above)
        {
            var made = PartId.None;
            if (!PlanFields.Commit(d, above ? "Add Level Above" : "Add Basement", q => made = BuildingPlanOps.AddLevel(q, above))) return PartId.None;
            Select(d, made);
            return made;
        }

        internal delegate void Mod<T>(ref T x);

        /// <summary>
        /// A UV override's fields (M7.5): on, scale, rotation, offset, Reset Override; <paramref name="get"/> reads it from the
        /// plan being changed, <paramref name="put"/> writes it back.
        /// </summary>
        static void UvFields(PlanFields f, string what, PlanUv uv, System.Func<BuildingPlan, PlanUv> get, System.Action<BuildingPlan, PlanUv> put, string under)
        {
            void Mod(BuildingPlan q, Mod<PlanUv> m) { var u = get(q); m(ref u); put(q, u); }
            f.Toggle(what, uv.on, (q, v) => Mod(q, (ref PlanUv u) => { if (v && u.scale == Vector2.zero) u = PlanUv.Default; u.on = v; }),
                $"Its textures scaled, turned and moved on top of each material's own tiling, instead of {under}.");
            if (!uv.on) return;
            using (new EditorGUI.IndentLevelScope())
            {
                f.Number("Scale X", uv.scale.x, (q, v) => Mod(q, (ref PlanUv u) => u.scale.x = v), 0.05f, 10f, "How many times bigger the texture is drawn across (2: twice as big).");
                f.Number("Scale Y", uv.scale.y, (q, v) => Mod(q, (ref PlanUv u) => u.scale.y = v), 0.05f, 10f, "How many times bigger the texture is drawn up.");
                f.Angle("Rotation", uv.rotation, (q, v) => Mod(q, (ref PlanUv u) => u.rotation = v), -180f, 180f);
                f.Length("Offset X", uv.offset.x, (q, v) => Mod(q, (ref PlanUv u) => u.offset.x = v), -5f, 5f);
                f.Length("Offset Y", uv.offset.y, (q, v) => Mod(q, (ref PlanUv u) => u.offset.y = v), -5f, 5f);
                if (GUILayout.Button(new GUIContent("Reset UV Override", $"Off again: {under} shows."), EditorStyles.miniButton))
                    PlanFields.Commit(f.data, "Reset UV Override", q => Mod(q, (ref PlanUv u) => u = default));
            }
        }

        static void Set(BuildingPlan q, int i, Mod<PlanLevel> m) { var l = q.levels[i]; m(ref l); q.levels[i] = l; }
        // an opening's change keeps it clear of its wall's ends, top, joints and other openings (refused with why under the field)
        internal static void Set(BuildingPlan q, int i, Mod<PlanOpening> m)
        {
            var o = q.openings[i]; m(ref o); q.openings[i] = o;
            if (PlanOpeningRules.Clash(q, o, i) is string why) PlanFields.Reject(why);
        }
    }
}
