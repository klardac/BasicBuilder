using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Merges baked parts into fewer objects (per material, per level or per room). The merged parts give up their
    /// renderers and mesh colliders; an object left empty is removed, anything else on it (your own children) stays.
    /// </summary>
    internal static class BakeCombine
    {
        public static List<GameObject> Combine(List<GameObject> baked, CombineMode mode,
            Dictionary<BuildingLevel, List<List<Vector2>>> rooms = null, HashSet<GameObject> walls = null)
        {
            var result = new List<GameObject>();
            var groups = new Dictionary<(Transform parent, string name), List<MeshRenderer>>();
            foreach (var go in baked)
            {
                if (!go.TryGetComponent<MeshRenderer>(out var r) || !go.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) { result.Add(go); continue; }
                foreach (var k in Keys(go, r, mode, rooms, walls))
                {
                    // parts without shadows merge apart, so they keep having none
                    var key = r.shadowCastingMode == ShadowCastingMode.Off ? (k.Item1, k.Item2 + NoShadows) : k;
                    if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<MeshRenderer>();
                    if (!l.Contains(r)) l.Add(r);
                }
            }
            foreach (var kv in groups)
            {
                string name = kv.Key.name.EndsWith(NoShadows) ? kv.Key.name.Substring(0, kv.Key.name.Length - NoShadows.Length) : kv.Key.name;
                var made = Merge(kv.Key.parent, kv.Key.name, kv.Value, mode == CombineMode.ByMaterial ? name.Substring(name.IndexOf('-') + 2) : null);
                if (made != null && name != kv.Key.name) made.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                if (made != null) result.Add(made);
            }
            // the merged parts: no renderer, no mesh, no mesh collider; gone if nothing else is on them
            foreach (var r in groups.Values.SelectMany(l => l).Distinct().ToList())
            {
                if (r == null) continue;
                var go = r.gameObject;
                foreach (var c in new Component[] { go.GetComponent<MeshCollider>(), r, go.GetComponent<MeshFilter>() })
                    if (c != null) Object.DestroyImmediate(c);
                if (go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1) Object.DestroyImmediate(go);
                else result.Add(go);
            }
            return result;
        }

        /// <summary>Which merged objects the part goes into (a part with several materials goes into several, per material).</summary>
        static IEnumerable<(Transform, string)> Keys(GameObject go, MeshRenderer r, CombineMode mode,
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
                        yield return (root, $"{rootName} - {(m != null ? m.name : "No Material")}");
                    break;
                case CombineMode.ByLevel:
                    yield return level != null ? (level.transform, level.name + " (Combined)") : (root, rootName + " (Combined)");
                    break;
                default:
                    if (level == null) { yield return (root, rootName + " (Combined)"); break; }
                    // walls belong to two rooms (or a room and outside): they go with the level's shell
                    if (walls != null ? walls.Contains(go) : HasWallMesh(go)) { yield return (level.transform, level.name + " Shell (Combined)"); break; }
                    var rooms = roomsOf != null && roomsOf.TryGetValue(level, out var found) ? found : RoomOps.FindRooms(level);
                    var c = level.transform.InverseTransformPoint(r.bounds.center);
                    int i = rooms.FindIndex(room => Inside(new Vector2(c.x, c.z), room));
                    yield return i >= 0 ? (level.transform, $"{level.name} Room {i + 1} (Combined)") : (level.transform, level.name + " Shell (Combined)");
                    break;
            }
        }

        static bool HasWallMesh(GameObject go) =>
            go.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null && mf.sharedMesh.name.Contains(" Wall ");

        static bool Inside(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        const string NoShadows = " (No Shadows)";

        static IndexFormat Format(List<CombineInstance> parts) =>
            parts.Sum(c => c.mesh.vertexCount) <= 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32;

        /// <summary>One object from the parts' meshes, a submesh per material (only <paramref name="onlyMaterial"/>'s faces, if set).</summary>
        static GameObject Merge(Transform parent, string name, List<MeshRenderer> parts, string onlyMaterial)
        {
            var toParent = parent != null ? parent.worldToLocalMatrix : Matrix4x4.identity;
            var byMat = new Dictionary<Material, List<CombineInstance>>();
            bool collider = false;
            foreach (var r in parts)
            {
                var mf = r.GetComponent<MeshFilter>();
                var mats = r.sharedMaterials;
                collider |= r.GetComponent<MeshCollider>() != null;
                for (int s = 0; s < mf.sharedMesh.subMeshCount && s < mats.Length; s++)
                {
                    var m = mats[s];
                    if (m == null) continue; // shortcut: faces without a material are left out, parts always get one
                    if (mf.sharedMesh.GetIndexCount(s) == 0) continue; // a slot without faces (an openable door's leaf): nothing to merge or unwrap
                    if (onlyMaterial != null && (m != null ? m.name : "No Material") != onlyMaterial) continue;
                    if (!byMat.TryGetValue(m, out var l)) byMat[m] = l = new List<CombineInstance>();
                    l.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = toParent * r.transform.localToWorldMatrix });
                }
            }
            if (byMat.Count == 0) return null;
            var perMaterial = new List<CombineInstance>();
            var materials = new List<Material>();
            foreach (var kv in byMat)
            {
                var part = new Mesh { indexFormat = Format(kv.Value) };
                part.CombineMeshes(kv.Value.ToArray(), true, true);
                perMaterial.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                materials.Add(kv.Key);
            }
            // 16-bit indices when they reach: half the index memory
            var mesh = new Mesh { name = "Baked " + name, indexFormat = perMaterial.Sum(c => c.mesh.vertexCount) <= 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
            mesh.CombineMeshes(perMaterial.ToArray(), false, false);
            foreach (var c in perMaterial) Object.DestroyImmediate(c.mesh);
            mesh.RecalculateBounds();
            if (BuilderSettings.instance.lightmapUvs) Unwrapping.GenerateSecondaryUVSet(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }
    }
}
