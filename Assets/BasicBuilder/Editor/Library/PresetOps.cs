using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Presets of Basic Builder parts (Unity presets: the preset button in a component's header, or Save Preset in the
    /// Library). Applying one copies the settings but never the part's shape or place (its points), so a wall preset
    /// gives another wall its thickness and materials, not its corners.
    /// </summary>
    internal static class PresetOps
    {
        public const string Folder = "Assets/BasicBuilderStyles/Presets";
        static readonly string[] Kept = { "points", "zones", "signature", "original", "stairs", "wall", "m_Script", "m_Enabled", "m_GameObject", "m_EditorHideFlags", "m_Name" };

        static bool Copied(string path) => !Kept.Any(k => path == k || path.StartsWith(k + ".") || path.StartsWith(k + ".Array"));

        /// <summary>The Basic Builder presets in the project.</summary>
        public static List<Preset> All() =>
            StyleOps.All<Preset>().Where(p => p.GetTargetFullTypeName().StartsWith("BasicBuilder.")).OrderBy(p => p.name).ToList();

        public static bool Fits(Preset p, Object target) => target != null && p.CanBeAppliedTo(target);

        public static void Apply(Preset p, Object target)
        {
            if (!Fits(p, target)) return;
            var paths = p.PropertyModifications.Select(m => m.propertyPath).Where(Copied).Distinct().ToArray();
            Undo.RecordObject(target, "Apply Preset " + p.name);
            p.ApplyTo(target, paths);
            EditorUtility.SetDirty(target);
            BuilderSystem.MarkDirty(target);
        }

        /// <summary>The first Basic Builder part on the object.</summary>
        public static Component PartOf(GameObject go) =>
            go == null ? null : go.GetComponents<MonoBehaviour>().FirstOrDefault(c => c != null && !(c is BuildingData) && c.GetType().Namespace == "BasicBuilder"); // M7.6b

        /// <summary>Every Basic Builder preset and style (with the materials they use) in one .unitypackage.</summary>
        public static void Export(string file)
        {
            var paths = All().Select(AssetDatabase.GetAssetPath)
                .Concat(StyleOps.All<OpeningStyle>().Select(AssetDatabase.GetAssetPath))
                .Concat(StyleOps.All<WallStyle>().Select(AssetDatabase.GetAssetPath))
                .Where(p => !string.IsNullOrEmpty(p)).Distinct().ToArray();
            AssetDatabase.ExportPackage(paths, file, ExportPackageOptions.IncludeDependencies);
        }

        public static void Import(string file) => AssetDatabase.ImportPackage(file, true);

        public static Preset Save(Component part, string name)
        {
            UvTestScene.EnsureFolder(Folder);
            var p = new Preset(part);
            AssetDatabase.CreateAsset(p, AssetDatabase.GenerateUniqueAssetPath($"{Folder}/{name}.preset"));
            AssetDatabase.SaveAssets();
            return p;
        }
    }
}
