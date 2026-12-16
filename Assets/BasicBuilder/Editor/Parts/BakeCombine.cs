using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Merges baked parts into fewer objects (per material, per level or per room). The merged parts give up their
    /// renderers and keep their colliders, each as it was chosen; an object left empty is removed, anything else on it
    /// (your own children) stays.
    /// </summary>
    internal static class BakeCombine
    {
        public static List<GameObject> Combine(List<GameObject> baked, CombineMode mode,
            Dictionary<BuildingLevel, List<List<Vector2>>> rooms, HashSet<GameObject> walls)
        {
            var result = new List<GameObject>();
            var groups = new Dictionary<(Transform parent, string name, Material only, bool shadows), List<MeshRenderer>>();
            foreach (var go in baked)
            {
                if (!go.TryGetComponent<MeshRenderer>(out var r) || !go.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) { result.Add(go); continue; }
                foreach (var k in Keys(go, r, mode, rooms, walls))
                {
                    // parts without shadows merge apart, so they keep having none
                    var key = (k.parent, k.name, k.only, r.shadowCastingMode != ShadowCastingMode.Off);
                    if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<MeshRenderer>();
                    if (!l.Contains(r)) l.Add(r);
                }
            }
            foreach (var kv in groups)
            {
                var (parent, name, only, shadows) = kv.Key;
                var made = Merge(parent, shadows ? name : name + " (No Shadows)", kv.Value, mode == CombineMode.ByMaterial, only);
                if (made == null) continue;
                if (!shadows) made.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                result.Add(made);
            }
            // the merged parts: no renderer, no mesh; gone if nothing else (a collider, a child) is on them. They are under
            // the roots whose whole hierarchy the bake's undo step holds, so no undo record each (a town's combine spent
            // most of its time on them)
            foreach (var r in groups.Values.SelectMany(l => l).Distinct().ToList())
            {
                if (r == null) continue;
                var go = r.gameObject;
                foreach (var c in new Component[] { r, go.GetComponent<MeshFilter>() })
                    if (c != null) Object.DestroyImmediate(c);
                if (go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1) Object.DestroyImmediate(go);
                else result.Add(go);
            }
            return result;
        }

        /// <summary>Which merged objects the part goes into (a part with several materials goes into several, per material).</summary>
        static IEnumerable<(Transform parent, string name, Material only)> Keys(GameObject go, MeshRenderer r, CombineMode mode,
            Dictionary<BuildingLevel, List<List<Vector2>>> roomsOf, HashSet<GameObject> walls)
        {
            var level = go.GetComponentInParent<BuildingLevel>();
            var building = go.GetComponentInParent<Building>();
            Transform root = building != null ? building.transform : go.transform.parent;
            string rootName = building != null ? building.name : "Baked";
            switch (mode)
            {
                case CombineMode.ByMaterial:
                    foreach (var m in r.sharedMaterials.Distinct())
                        yield return (root, $"{rootName} - {(m != null ? m.name : "No Material")}", m);
                    break;
                case CombineMode.ByLevel:
                    yield return level != null ? (level.transform, level.name + " (Combined)", null) : (root, rootName + " (Combined)", null);
                    break;
                default:
                    if (level == null) { yield return (root, rootName + " (Combined)", null); break; }
                    // walls belong to two rooms (or a room and outside): they go with the level's shell
                    if (walls.Contains(go)) { yield return (level.transform, level.name + " Shell (Combined)", null); break; }
                    var rooms = roomsOf[level];
                    var c = level.transform.InverseTransformPoint(r.bounds.center);
                    int i = rooms.FindIndex(room => Shapes.PointInPolygon(new Vector2(c.x, c.z), room));
                    yield return (level.transform, i >= 0 ? $"{level.name} Room {i + 1} (Combined)" : level.name + " Shell (Combined)", null);
                    break;
            }
        }

        static IndexFormat Format(List<CombineInstance> parts) =>
            parts.Sum(c => c.mesh.vertexCount) <= 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32;

        /// <summary>One object from the parts' meshes, a submesh per material (<paramref name="one"/>: only the faces of
        /// <paramref name="only"/>, which may be none). Null when there are no faces.</summary>
        static GameObject Merge(Transform parent, string name, List<MeshRenderer> parts, bool one, Material only)
        {
            var toParent = parent != null ? parent.worldToLocalMatrix : Matrix4x4.identity;
            var byMat = new List<(Material material, List<CombineInstance> faces)>();
            foreach (var r in parts)
            {
                var mf = r.GetComponent<MeshFilter>();
                var mats = r.sharedMaterials;
                for (int s = 0; s < mf.sharedMesh.subMeshCount && s < mats.Length; s++)
                {
                    var m = mats[s];
                    if (mf.sharedMesh.GetIndexCount(s) == 0) continue; // a slot without faces (an openable door's leaf): nothing to merge or unwrap
                    if (one && m != only) continue;
                    int k = byMat.FindIndex(x => x.material == m);
                    if (k < 0) { k = byMat.Count; byMat.Add((m, new List<CombineInstance>())); }
                    byMat[k].faces.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = toParent * r.transform.localToWorldMatrix });
                }
            }
            if (byMat.Count == 0) return null;
            var perMaterial = new List<CombineInstance>();
            var materials = new List<Material>();
            foreach (var (material, faces) in byMat)
            {
                var part = new Mesh { indexFormat = Format(faces) };
                part.CombineMeshes(faces.ToArray(), true, true);
                perMaterial.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                materials.Add(material);
            }
            // 16-bit indices when they reach: half the index memory
            var mesh = new Mesh { name = "Baked " + name, indexFormat = perMaterial.Sum(c => c.mesh.vertexCount) <= 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
            mesh.CombineMeshes(perMaterial.ToArray(), false, false);
            foreach (var c in perMaterial) Object.DestroyImmediate(c.mesh);
            mesh.RecalculateBounds();
            if (BuilderSettings.instance.lightmapUvs) Unwrapping.GenerateSecondaryUVSet(mesh);
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Bake");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
            return go;
        }
    }
}
