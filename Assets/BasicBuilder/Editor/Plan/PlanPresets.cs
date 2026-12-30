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
    /// <summary>What saving a preset does with materials that are not assets (M6.5c): they would be lost with the scene.</summary>
    internal enum UnsavedMaterials
    {
        /// <summary>Each saved as an asset beside the preset (the scene's parts then use that asset).</summary>
        SaveAsAssets,
        /// <summary>Left out of the preset: its parts take the theme's there.</summary>
        Skip,
        /// <summary>Nothing saved.</summary>
        Cancel,
    }

    internal static class PlanPresets
    {
        internal static string Folder = "Assets/Basic Builder Presets/3.0"; // tests use a folder of their own

        // what a preset never carries: where the part is and what it hangs on
        static readonly Dictionary<PartKind, string[]> Kept = new Dictionary<PartKind, string[]>
        {
            [PartKind.Wall] = new[] { "id", "level", "corners", "closed", "zones", "faces", "mouldings" }, // M7.9c: mouldings and rugs are parts of their own
            [PartKind.Opening] = new[] { "id", "wall", "edge", "along", "kind" },
            [PartKind.Floor] = new[] { "id", "level", "source", "follow", "corners", "holes", "rugs" },
            [PartKind.Roof] = new[] { "id", "level", "source", "follow", "corners", "parts" },
            [PartKind.Stairs] = new[] { "id", "level", "toLevel", "position", "rotation" },
            [PartKind.Railing] = new[] { "id", "level", "points", "closed", "stairs", "heights", "going", "side" },
            [PartKind.Column] = new[] { "id", "level", "position", "rotation" },
            // M7.8: what each hangs on (a moulding's sides, a cutter's parts, an array's sources and copies taken out) stays
            [PartKind.Moulding] = new[] { "id", "edges" },
            [PartKind.Rug] = new[] { "id", "at", "rotation" },
            [PartKind.Cutter] = new[] { "id", "level", "position", "rotation", "targetMode", "targets", "toLevel" }, // M7.9d: its reach is its place's
            [PartKind.Array] = new[] { "id", "sources", "type", "mirrorPoint", "mirrorNormal", "excluded" },
            [PartKind.Room] = new[] { "id", "level", "sides", "name" }, // M7.9c: its name only if asked
        };

        static Type TypeOf(PartKind kind) => kind switch
        {
            PartKind.Wall => typeof(PlanWall), PartKind.Opening => typeof(PlanOpening), PartKind.Floor => typeof(PlanFloor),
            PartKind.Roof => typeof(PlanRoof), PartKind.Stairs => typeof(PlanStairs), PartKind.Railing => typeof(PlanRailing), PartKind.Column => typeof(PlanColumn),
            PartKind.Moulding => typeof(PlanMoulding), PartKind.Rug => typeof(PlanRug), PartKind.Cutter => typeof(PlanCutter), PartKind.Array => typeof(PlanArray), PartKind.Room => typeof(PlanRoom), _ => null,
        };

        public static bool Kinds(PartKind kind) => Kept.ContainsKey(kind);

        static object Part(BuildingPlan p, PartKind kind, int index) => kind switch
        {
            PartKind.Wall => p.walls[index], PartKind.Opening => p.openings[index], PartKind.Floor => p.floors[index],
            PartKind.Roof => p.roofs[index], PartKind.Stairs => p.stairs[index], PartKind.Railing => p.railings[index], PartKind.Column => p.columns[index],
            PartKind.Moulding => Mouldings(p)[index], PartKind.Rug => Rugs(p)[index], PartKind.Cutter => p.cutters[index], PartKind.Array => p.arrays[index], PartKind.Room => p.rooms[index], _ => null,
        };

        // M7.8: a wall's mouldings and a floor's rugs counted through the building, walls (floors) in order: a preset's index
        static List<PlanMoulding> Mouldings(BuildingPlan p) => p.walls.SelectMany(w => w.mouldings ?? new List<PlanMoulding>()).ToList();
        static List<PlanRug> Rugs(BuildingPlan p) => p.floors.SelectMany(f => f.rugs ?? new List<PlanRug>()).ToList();

        /// <summary>A part's index as presets count it: its list's, or a moulding's (rug's) through all the walls (floors); -1: none.</summary>
        public static int IndexOf(BuildingPlan p, PartKind kind, PartId id) => kind switch
        {
            PartKind.Moulding => Mouldings(p).FindIndex(m => m.id == id),
            PartKind.Rug => Rugs(p).FindIndex(r => r.id == id),
            PartKind.Cutter => p.cutters.FindIndex(c => c.id == id),
            PartKind.Array => p.arrays.FindIndex(a => a.id == id),
            _ => -1,
        };

        static object Clone(object part) => part == null ? null : JsonUtility.FromJson(JsonUtility.ToJson(part), part.GetType());

        static IEnumerable<FieldInfo> Settings(PartKind kind) =>
            TypeOf(kind).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !Kept[kind].Contains(f.Name));

        // ------------------------------------------------------------------ part presets

        /// <summary>G20: every 3.0 part preset in the project, by kind, then name.</summary>
        public static List<PlanPartPreset> All() =>
            AssetDatabase.FindAssets("t:" + nameof(PlanPartPreset)).Select(g => AssetDatabase.LoadAssetAtPath<PlanPartPreset>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(x => x != null).OrderBy(x => x.kind).ThenBy(x => x.name).ToList();

        /// <summary>G20: the selected 3.0 part (Basic Builder's own selection) as the presets' kind and index; false when none.</summary>
        public static bool Selected(out BuildingData d, out PartKind kind, out int index)
        {
            kind = default; index = -1;
            if (!DirectEdit.SelectedPart(out d, out var id) || !d.TryFind(id, out var part)) return false;
            kind = part.kind;
            index = IndexOf(d.Plan, kind, id);
            if (index < 0) index = part.index;
            return Kinds(kind);
        }

        public static List<PlanPartPreset> All(PartKind kind) =>
            AssetDatabase.FindAssets("t:" + nameof(PlanPartPreset)).Select(g => AssetDatabase.LoadAssetAtPath<PlanPartPreset>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(x => x != null && x.kind == kind).OrderBy(x => x.name).ToList();

        /// <summary>Whether the preset is for this part (its kind; an opening's of the same kind: a door's for a door).</summary>
        public static bool Fits(PlanPartPreset preset, BuildingPlan p, PartKind kind, int index) =>
            preset != null && preset.kind == kind && (kind != PartKind.Opening || preset.opening.kind == p.openings[index].kind)
            && (kind != PartKind.Stairs || preset.stairs.kind == p.stairs[index].kind) // M7.7: spiral presets on spiral stairs only
            && (kind != PartKind.Array || preset.array.type == p.arrays[index].type); // M7.8: a mirror's on a mirror

        // ------------------------------------------------------------------ materials that are not assets (M6.5c)

        /// <summary>Every material the object holds (fields, lists, nested parts), each changed to what <paramref name="f"/> gives.</summary>
        static object Walk(object o, Func<Material, Material> f)
        {
            if (o == null) return null;
            if (o is Material m) return f(m);
            var t = o.GetType();
            if (o is System.Collections.IList list)
            {
                for (int i = 0; i < list.Count; i++) if (list[i] != null && Deep(list[i].GetType())) list[i] = Walk(list[i], f);
                return o;
            }
            foreach (var field in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!Deep(field.FieldType)) continue;
                field.SetValue(o, Walk(field.GetValue(o), f));
            }
            return o;
        }

        /// <summary>M8.1: every material the plan holds changed to what <paramref name="f"/> gives (in place).</summary>
        internal static void Swap(object p, Func<Material, Material> f) => Walk(p, f);

        /// <summary>M7.9c: a part's settings (not its place, shape or what it hangs on) given to another of its kind.</summary>
        internal static void CopySettings(PartKind kind, object from, object to)
        {
            foreach (var f in Settings(kind)) f.SetValue(to, f.GetValue(Clone(from)));
        }

        // a type that may hold materials: one, a list, or a part of the plan
        static bool Deep(Type t) => t == typeof(Material) || typeof(System.Collections.IList).IsAssignableFrom(t) ||
                                    !t.IsPrimitive && !t.IsEnum && t != typeof(string) && t.Namespace != null && t.Namespace.StartsWith("BasicBuilder") && !typeof(Object).IsAssignableFrom(t);

        /// <summary>The materials of a part (or a whole plan) that are not assets: saved in a preset, they would be lost.</summary>
        public static List<Material> Unsaved(object part)
        {
            var found = new List<Material>();
            Walk(Clone(part), m => { if (m != null && !EditorUtility.IsPersistent(m) && !found.Contains(m)) found.Add(m); return m; });
            return found;
        }

        public static List<Material> Unsaved(BuildingPlan p, PartKind kind, int index) => Kinds(kind) ? Unsaved(Part(p, kind, index)) : new List<Material>();

        // the preset's materials that are not assets: made assets beside it, or left out; false: cancelled
        static bool Settle(object copy, UnsavedMaterials how, List<Material> saved)
        {
            var unsaved = Unsaved(copy);
            if (unsaved.Count == 0) return true;
            if (how == UnsavedMaterials.Cancel) return false;
            if (how == UnsavedMaterials.SaveAsAssets)
            {
                string folder = Folder + "/Materials";
                UvTestScene.EnsureFolder(folder);
                foreach (var m in unsaved)
                {
                    AssetDatabase.CreateAsset(m, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{(string.IsNullOrEmpty(m.name) ? "Material" : m.name)}.mat"));
                    saved?.Add(m);
                }
                return true;
            }
            Walk(copy, m => m != null && unsaved.Contains(m) ? null : m);
            return true;
        }

        /// <summary>The part's settings as a preset; materials that are not assets as <paramref name="how"/> says (null: cancelled).</summary>
        public static PlanPartPreset Save(BuildingPlan p, PartKind kind, int index, string name, UnsavedMaterials how = UnsavedMaterials.Skip, List<Material> saved = null)
        {
            if (!Kinds(kind)) return null;
            var preset = ScriptableObject.CreateInstance<PlanPartPreset>();
            Fill(preset, p, kind, index);
            object part = preset.Part; // an opening, a struct: settled in one box, kept
            if (!Settle(part, how, saved)) { Object.DestroyImmediate(preset); return null; }
            if (kind == PartKind.Room && preset.roomFloor != null) Settle(preset.roomFloor, how, saved); // M7.9c: its floor's materials too
            if (kind == PartKind.Opening) preset.opening = (PlanOpening)part;
            UvTestScene.EnsureFolder(Folder);
            AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{(string.IsNullOrWhiteSpace(name) ? kind.ToString() : name)}.asset"));
            AssetDatabase.SaveAssets();
            return preset;
        }

        /// <summary>The preset made again from this part (its kind stays).</summary>
        public static void Update(PlanPartPreset preset, BuildingPlan p, PartKind kind, int index, UnsavedMaterials how = UnsavedMaterials.Skip)
        {
            if (preset == null || preset.kind != kind || how == UnsavedMaterials.Cancel && Unsaved(p, kind, index).Count > 0) return;
            Undo.RecordObject(preset, "Update Preset");
            Fill(preset, p, kind, index);
            object part = preset.Part;
            Settle(part, how, null);
            if (kind == PartKind.Opening) preset.opening = (PlanOpening)part;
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
                case PartKind.Column: preset.column = (PlanColumn)copy; preset.column.position = Vector2.zero; break;
                case PartKind.Moulding: preset.moulding = (PlanMoulding)copy; preset.moulding.edges.Clear(); break;
                case PartKind.Rug: preset.rug = (PlanRug)copy; preset.rug.at = Vector2.zero; break;
                case PartKind.Cutter: preset.cutter = (PlanCutter)copy; preset.cutter.targets.Clear(); preset.cutter.position = Vector3.zero; break;
                case PartKind.Array: preset.array = (PlanArray)copy; preset.array.sources.Clear(); preset.array.excluded.Clear(); break;
                case PartKind.Room:
                {
                    preset.room = (PlanRoom)copy; preset.room.sides.Clear();
                    // the floor following it: its settings (not its outline, holes or rugs)
                    var room = p.rooms[index].id;
                    var fl = p.floors.Find(x => x.source == OutlineSource.FollowRoom && x.follow == room);
                    preset.roomFloor = fl != null ? (PlanFloor)Clone(fl) : null;
                    if (preset.roomFloor != null) { preset.roomFloor.id = preset.roomFloor.level = preset.roomFloor.follow = PartId.None; preset.roomFloor.corners.Clear(); preset.roomFloor.holes.Clear(); preset.roomFloor.rugs?.Clear(); }
                    break;
                }
            }
        }

        /// <summary>The preset's settings on the part (its place and shape kept), one Undo step; false when it does not fit or would break the plan.</summary>
        public static bool Apply(BuildingData d, PlanPartPreset preset, PartKind kind, int index, bool renameRoom = false)
        {
            if (d == null || !Fits(preset, d.Plan, kind, index)) return false;
            if (kind == PartKind.Room)
            {
                // M7.9c: the floors following the room take its floor's settings; its name only if asked; its walls, openings and parts as they are
                var floor = preset.roomFloor != null ? Clone(preset.roomFloor) : null;
                string name = preset.room?.name;
                bool done = PlanEdits.Edit(d, "Apply Preset " + preset.name, p =>
                {
                    var room = p.rooms[index];
                    if (renameRoom && !string.IsNullOrEmpty(name)) room.name = name;
                    if (floor != null)
                        foreach (var fl in p.floors)
                            if (fl.source == OutlineSource.FollowRoom && fl.follow == room.id)
                                foreach (var f in Settings(PartKind.Floor)) f.SetValue(fl, f.GetValue(Clone(floor)));
                    return true;
                });
                if (done) PlanMeshes.Build(d);
                return done;
            }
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
                nameof(BuilderRoof) => PartKind.Roof, nameof(BuilderStairs) => PartKind.Stairs, nameof(BuilderRailing) => PartKind.Railing, nameof(BuilderColumn) => PartKind.Column,
                _ => PartKind.None,
            };
        }

        /// <summary>
        /// A 2.43 part preset on a 3.0 part of its kind: each of its settings that the 3.0 part has under the same name and type
        /// (numbers, toggles, choices, materials). The rest of 2.43's settings are left out. One Undo step.
        /// </summary>
        public static bool Apply(BuildingData d, Preset legacy, PartKind kind, int index) => Apply(d, legacy, kind, index, out _);

        /// <summary>As above; <paramref name="left"/>: 2.43's settings it has that a 3.0 part has not (their names), for the user.</summary>
        public static bool Apply(BuildingData d, Preset legacy, PartKind kind, int index, out List<string> left)
        {
            left = new List<string>();
            if (d == null || KindOf(legacy) != kind || !Kinds(kind)) return false;
            var fields = Settings(kind).ToDictionary(f => f.Name);
            var shape = new HashSet<string> { "points", "signature", "original", "insideSpans", "m_Script", "m_Enabled", "m_GameObject", "m_EditorHideFlags", "m_Name", "m_EditorClassIdentifier" };
            foreach (var top in legacy.PropertyModifications.Select(m => m.propertyPath.Split('.')[0]).Distinct())
                if (!fields.ContainsKey(top) && !shape.Contains(top) && !Kept[kind].Contains(top)) left.Add(ObjectNames.NicifyVariableName(top));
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

        public static PlanBuildingPreset SaveBuilding(BuildingData d, string name, UnsavedMaterials how = UnsavedMaterials.Skip, List<Material> saved = null)
        {
            if (d == null || !d.Usable) return null;
            var preset = ScriptableObject.CreateInstance<PlanBuildingPreset>();
            preset.plan = (BuildingPlan)Clone(d.Plan);
            preset.plan.building = PartId.None; // not the building it came from
            if (!Settle(preset.plan, how, saved)) { Object.DestroyImmediate(preset); return null; }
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
