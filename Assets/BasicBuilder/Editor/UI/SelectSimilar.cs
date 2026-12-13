using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Select Similar (right click a part): every part of its kind, those on its level, those of its kind that use the
    /// material of the face clicked, or those with the same size or the same basic settings (the Quick Actions ones).
    /// </summary>
    internal static class SelectSimilar
    {
        /// <summary>The Basic Builder part an object is (its first part component), or null.</summary>
        public static Component PartOf(GameObject go)
        {
            if (go == null) return null;
            foreach (var c in go.GetComponents<MonoBehaviour>())
                if (c != null && System.Array.IndexOf(BuilderSystem.PartTypes, c.GetType()) >= 0) return c;
            return null;
        }

        static List<Component> Kind(Component part)
        {
            var stage = StageUtility.GetStageHandle(part.gameObject);
            return Object.FindObjectsByType(part.GetType(), FindObjectsSortMode.None).Cast<Component>()
                .Where(c => c != null && c.gameObject.activeInHierarchy && stage.Contains(c.gameObject)).ToList();
        }

        /// <summary>Every part of the same kind.</summary>
        public static List<Component> All(Component part) => Kind(part);

        /// <summary>Those of the same kind on the same level.</summary>
        public static List<Component> OnLevel(Component part)
        {
            var level = part.GetComponentInParent<BuildingLevel>();
            return Kind(part).Where(c => c.GetComponentInParent<BuildingLevel>() == level).ToList();
        }

        /// <summary>Those of the same kind that use a material.</summary>
        public static List<Component> WithMaterial(Component part, Material m) =>
            m == null ? new List<Component>() : Kind(part).Where(c => c.TryGetComponent<Renderer>(out var r) && r.sharedMaterials.Contains(m)).ToList();

        /// <summary>
        /// Those of the same kind whose basic settings (<see cref="QuickActions.Settings"/>) match this part's; with
        /// <paramref name="sizeOnly"/>, only the lengths among them (a window's width and height, a wall's thickness and height).
        /// </summary>
        public static List<Component> Same(Component part, bool sizeOnly)
        {
            var mine = Settings(part.gameObject, sizeOnly);
            return Kind(part).Where(c => Settings(c.gameObject, sizeOnly).SequenceEqual(mine)).ToList();
        }

        /// <summary>An object's basic settings as text, lengths to a tenth of a millimetre; one another switches off reads "auto".</summary>
        static List<string> Settings(GameObject go, bool sizeOnly)
        {
            var list = new List<string>();
            foreach (var (type, when, fields) in QuickActions.Settings)
            {
                var c = go.GetComponent(type);
                if (c == null || (when != null && !when(c))) continue;
                var so = new SerializedObject(c);
                foreach (var (field, _, offWhen) in fields)
                {
                    var p = so.FindProperty(field);
                    if (p == null) continue;
                    if (offWhen != null && so.FindProperty(offWhen) is SerializedProperty off && off.boolValue) list.Add(field + "=auto");
                    else if (p.propertyType == SerializedPropertyType.Float) list.Add(field + "=" + Mathf.RoundToInt(p.floatValue * 10000f));
                    else if (sizeOnly) continue;
                    else if (p.propertyType == SerializedPropertyType.Boolean) list.Add(field + "=" + p.boolValue);
                    else if (p.propertyType == SerializedPropertyType.Enum) list.Add(field + "=" + p.enumValueIndex);
                    else if (p.propertyType == SerializedPropertyType.Integer) list.Add(field + "=" + p.intValue);
                }
            }
            return list;
        }

        public static void Select(List<Component> parts)
        {
            if (parts.Count > 0) Selection.objects = parts.Select(c => (Object)c.gameObject).ToArray();
        }

        /// <summary>The material of the face of an object under the mouse.</summary>
        public static Material MaterialAt(GameObject go, Ray ray)
        {
            var mf = go.GetComponent<MeshFilter>();
            var r = go.GetComponent<Renderer>();
            if (mf == null || r == null || mf.sharedMesh == null || !MaterialDrop.Raycast(mf, ray, out int submesh, out _, out _)) return null;
            var mats = r.sharedMaterials;
            return submesh >= 0 && submesh < mats.Length ? mats[submesh] : null;
        }

        /// <summary>The Select items of the right-click menu, for a part (plural names: Walls, Floors...).</summary>
        public static void Items(GenericMenu menu, Component part, Material material)
        {
            string kind = ObjectNames.NicifyVariableName(part.GetType().Name.Replace("Builder", ""));
            string many = kind.EndsWith("s") ? kind : kind + "s";
            menu.AddItem(new GUIContent($"Select Similar/All {many}"), false, () => Select(All(part)));
            if (part.GetComponentInParent<BuildingLevel>() != null) menu.AddItem(new GUIContent($"Select Similar/{many} on This Level"), false, () => Select(OnLevel(part)));
            else menu.AddDisabledItem(new GUIContent($"Select Similar/{many} on This Level"));
            if (material != null) menu.AddItem(new GUIContent($"Select Similar/{many} With {material.name}"), false, () => Select(WithMaterial(part, material)));
            else menu.AddDisabledItem(new GUIContent($"Select Similar/Same Material"));
            if (Settings(part.gameObject, false).Count == 0) return; // nothing to compare (chimneys, solar panels...)
            menu.AddItem(new GUIContent($"Select Similar/{many} of This Size"), false, () => Select(Same(part, true)));
            menu.AddItem(new GUIContent($"Select Similar/{many} With These Settings"), false, () => Select(Same(part, false)));
        }
    }
}
