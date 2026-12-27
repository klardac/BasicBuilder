using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// 3.0 presets (M6.3): a part's settings saved, duplicated, updated and applied to another part of its kind (its place and
    /// shape kept); a whole building saved and placed again (a new building id each time, nothing of the scene it came from);
    /// a 2.43 part preset (Unity Preset of BuilderWall, BuilderFloor...) applied to a 3.0 part by its settings of the same name.
    /// </summary>
    internal static class PlanPresets
    {
        internal static string Folder = "Assets/Basic Builder Presets/3.0"; // tests use a folder of their own

        // what a preset never carries: where the part is and what it hangs on
        static readonly Dictionary<PartKind, string[]> Kept = new Dictionary<PartKind, string[]>
        {
            [PartKind.Wall] = new[] { "id", "level", "corners", "closed", "zones", "faces" },
            [PartKind.Opening] = new[] { "id", "wall", "edge", "along", "kind" },
            [PartKind.Floor] = new[] { "id", "level", "source", "follow", "corners", "holes" },
            [PartKind.Roof] = new[] { "id", "level", "source", "follow", "corners", "parts" },
            [PartKind.Stairs] = new[] { "id", "level", "toLevel", "position", "rotation" },
            [PartKind.Railing] = new[] { "id", "level", "points", "closed", "stairs", "heights", "going", "side" },
        };

        static Type TypeOf(PartKind kind) => kind switch
        {
            PartKind.Wall => typeof(PlanWall), PartKind.Opening => typeof(PlanOpening), PartKind.Floor => typeof(PlanFloor),
            PartKind.Roof => typeof(PlanRoof), PartKind.Stairs => typeof(PlanStairs), PartKind.Railing => typeof(PlanRailing), _ => null,
        };

        public static bool Kinds(PartKind kind) => Kept.ContainsKey(kind);

        static object Part(BuildingPlan p, PartKind kind, int index) => kind switch
        {
            PartKind.Wall => p.walls[index], PartKind.Opening => p.openings[index], PartKind.Floor => p.floors[index],
            PartKind.Roof => p.roofs[index], PartKind.Stairs => p.stairs[index], PartKind.Railing => p.railings[index], _ => null,
        };

        static object Clone(object part) => part == null ? null : JsonUtility.FromJson(JsonUtility.ToJson(part), part.GetType());

        static IEnumerable<FieldInfo> Settings(PartKind kind) =>
            TypeOf(kind).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !Kept[kind].Contains(f.Name));

        // ------------------------------------------------------------------ part presets

        public static List<PlanPartPreset> All(PartKind kind) =>
            AssetDatabase.FindAssets("t:" + nameof(PlanPartPreset)).Select(g => AssetDatabase.LoadAssetAtPath<PlanPartPreset>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(x => x != null && x.kind == kind).OrderBy(x => x.name).ToList();

        /// <summary>Whether the preset is for this part (its kind; an opening's of the same kind: a door's for a door).</summary>
        public static bool Fits(PlanPartPreset preset, BuildingPlan p, PartKind kind, int index) =>
            preset != null && preset.kind == kind && (kind != PartKind.Opening || preset.opening.kind == p.openings[index].kind);

        public static PlanPartPreset Save(BuildingPlan p, PartKind kind, int index, string name)
        {
            if (!Kinds(kind)) return null;
            var preset = ScriptableObject.CreateInstance<PlanPartPreset>();
            Fill(preset, p, kind, index);
            UvTestScene.EnsureFolder(Folder);
            AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{(string.IsNullOrWhiteSpace(name) ? kind.ToString() : name)}.asset"));
            AssetDatabase.SaveAssets();
            return preset;
        }

        /// <summary>The preset made again from this part (its kind stays).</summary>
        public static void Update(PlanPartPreset preset, BuildingPlan p, PartKind kind, int index)
        {
            if (preset == null || preset.kind != kind) return;
            Undo.RecordObject(preset, "Update Preset");
            Fill(preset, p, kind, index);
            EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssets();
        }

        public static PlanPartPreset Duplicate(PlanPartPreset preset)
        {
            string from = AssetDatabase.GetAssetPath(preset);
            if (string.IsNullOrEmpty(from)) return null;
            var copy = Object.Instantiate(preset);
            AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(from));
            AssetDatabase.SaveAssets();
            return copy;
        }

        static void Fill(PlanPartPreset preset, BuildingPlan p, PartKind kind, int index)
        {
            preset.kind = kind;
            var copy = Clone(Part(p, kind, index));
            // nothing of where it was: its id and place cleared
            foreach (var f in TypeOf(kind).GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (Kept[kind].Contains(f.Name) && f.FieldType == typeof(PartId)) f.SetValue(copy, PartId.None);
            switch (kind)
            {
                case PartKind.Wall: preset.wall = (PlanWall)copy; preset.wall.corners.Clear(); preset.wall.zones.Clear(); preset.wall.faces.Clear(); break;
                case PartKind.Opening: preset.opening = (PlanOpening)copy; preset.opening.along = 0f; break;
                case PartKind.Floor: preset.floor = (PlanFloor)copy; preset.floor.corners.Clear(); preset.floor.holes.Clear(); break;
                case PartKind.Roof: preset.roof = (PlanRoof)copy; preset.roof.corners.Clear(); preset.roof.parts.Clear(); break;
                case PartKind.Stairs: preset.stairs = (PlanStairs)copy; preset.stairs.position = Vector2.zero; break;
                case PartKind.Railing: preset.railing = (PlanRailing)copy; preset.railing.points.Clear(); preset.railing.heights.Clear(); break;
            }
        }

        /// <summary>The preset's settings on the part (its place and shape kept), one Undo step; false when it does not fit or would break the plan.</summary>
        public static bool Apply(BuildingData d, PlanPartPreset preset, PartKind kind, int index)
        {
            if (d == null || !Fits(preset, d.Plan, kind, index)) return false;
            var src = Clone(preset.Part);
            bool ok = PlanEdits.Edit(d, "Apply Preset " + preset.name, p => Set(p, kind, index, target => { foreach (var f in Settings(kind)) f.SetValue(target, f.GetValue(src)); }));
            if (ok) PlanMeshes.Build(d);
            return ok;
        }

        // the part changed in place (an opening, a struct, written back)
        static bool Set(BuildingPlan p, PartKind kind, int index, Action<object> change)
        {
            object target = Part(p, kind, index);
            change(target);
            if (kind == PartKind.Opening) p.openings[index] = (PlanOpening)target;
            return true;
        }

        // ------------------------------------------------------------------ 2.43 presets

        /// <summary>The 3.0 kind a 2.43 part preset is for (None: none).</summary>
        public static PartKind KindOf(Preset legacy)
        {
            if (legacy == null) return PartKind.None;
            return legacy.GetTargetTypeName() switch
            {
                nameof(BuilderWall) => PartKind.Wall, nameof(BuilderOpening) => PartKind.Opening, nameof(BuilderFloor) => PartKind.Floor,
                nameof(BuilderRoof) => PartKind.Roof, nameof(BuilderStairs) => PartKind.Stairs, nameof(BuilderRailing) => PartKind.Railing,
                _ => PartKind.None,
            };
        }

        /// <summary>
        /// A 2.43 part preset on a 3.0 part of its kind: each of its settings that the 3.0 part has under the same name and type
        /// (numbers, toggles, choices, materials). The rest of 2.43's settings are left out. One Undo step.
        /// </summary>
        public static bool Apply(BuildingData d, Preset legacy, PartKind kind, int index)
        {
            if (d == null || KindOf(legacy) != kind || !Kinds(kind)) return false;
            var fields = Settings(kind).ToDictionary(f => f.Name);
            var mods = legacy.PropertyModifications.Where(m => !m.propertyPath.Contains('.') && fields.ContainsKey(m.propertyPath)).ToList();
            if (mods.Count == 0) return false;
            bool ok = PlanEdits.Edit(d, "Apply Preset " + legacy.name, p => Set(p, kind, index, target =>
            {
                foreach (var m in mods)
                {
                    var f = fields[m.propertyPath];
                    var t = f.FieldType;
                    var inv = CultureInfo.InvariantCulture;
                    if (t == typeof(float) && float.TryParse(m.value, NumberStyles.Float, inv, out float fv)) f.SetValue(target, fv);
                    else if (t == typeof(int) && int.TryParse(m.value, NumberStyles.Integer, inv, out int iv)) f.SetValue(target, iv);
                    else if (t == typeof(bool)) f.SetValue(target, m.value == "1" || m.value == "true");
                    else if (t.IsEnum && int.TryParse(m.value, NumberStyles.Integer, inv, out int ev)) f.SetValue(target, Enum.ToObject(t, ev));
                    else if (typeof(Object).IsAssignableFrom(t) && (m.objectReference == null || t.IsInstanceOfType(m.objectReference))) f.SetValue(target, m.objectReference);
                }
            }));
            if (ok) PlanMeshes.Build(d);
            return ok;
        }

        // ------------------------------------------------------------------ building presets

        public static List<PlanBuildingPreset> Buildings() =>
            AssetDatabase.FindAssets("t:" + nameof(PlanBuildingPreset)).Select(g => AssetDatabase.LoadAssetAtPath<PlanBuildingPreset>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(x => x != null).OrderBy(x => x.name).ToList();

        public static PlanBuildingPreset SaveBuilding(BuildingData d, string name)
        {
            if (d == null || !d.Usable) return null;
            var preset = ScriptableObject.CreateInstance<PlanBuildingPreset>();
            preset.plan = (BuildingPlan)Clone(d.Plan);
            preset.plan.building = PartId.None; // not the building it came from
            UvTestScene.EnsureFolder(Folder);
            AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{(string.IsNullOrWhiteSpace(name) ? d.name : name)}.asset"));
            AssetDatabase.SaveAssets();
            return preset;
        }

        /// <summary>A new building from the preset at <paramref name="at"/>: a building id of its own, one Undo step, selected.</summary>
        public static BuildingData Place(PlanBuildingPreset preset, Vector3 at)
        {
            if (preset == null || preset.plan == null) return null;
            var go = new GameObject(preset.name);
            go.transform.position = at;
            var d = go.AddComponent<BuildingData>();
            var plan = (BuildingPlan)Clone(preset.plan);
            plan.building = PartId.New();
            d.SetPlan(plan);
            Undo.RegisterCreatedObjectUndo(go, "Place " + preset.name);
            PlanMeshes.Build(d);
            Selection.activeGameObject = go;
            return d;
        }
    }

    [CustomEditor(typeof(PlanBuildingPreset))]
    internal sealed class PlanBuildingPresetEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var preset = (PlanBuildingPreset)target;
            EditorGUILayout.HelpBox($"A 3.0 building: {preset.plan?.levels.Count ?? 0} level(s), {preset.plan?.walls.Count ?? 0} wall(s). Placed, it is a building of its own.", MessageType.None);
            if (GUILayout.Button(new GUIContent("Place in Scene", "A new building from it, where the Scene view looks.")))
            {
                var view = SceneView.lastActiveSceneView;
                PlanPresets.Place(preset, view != null ? view.pivot : Vector3.zero);
            }
        }
    }
}
