using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Select Similar (right click a part): every part of its kind, those on its level, or those of its kind that use the
    /// material of the face clicked.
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
        }
    }
}
