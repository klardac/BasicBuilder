using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M9.4e prototype (off unless <see cref="On"/>): each 3.0 building drawn at three detail levels by a LODGroup, so the
    /// Scene View's cost falls with distance. LOD0 its own mesh (and array cells); LOD1 its outer walls, openings and roofs;
    /// LOD2 its outline as a box to the walls' top, and its roofs. A selected building always shows LOD0. The plan, its
    /// colliders and the building's own renderer are not changed; the LOD objects are hidden and never saved. Unity's LODGroup
    /// picks the level per camera (so cameras never change each other's view) by the building's height on screen; it has no
    /// hysteresis (an object at a threshold may switch back and forth): shortcut: none, a custom selector if switches flicker.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanLod
    {
        internal const string HolderName = "Basic Builder 3 • LOD";
        /// <summary>Screen heights (of the building, relative) where LOD1 and LOD2 start.</summary>
        internal static float Lod1 = 0.15f, Lod2 = 0.04f;
        static bool on;
        static readonly HashSet<BuildingData> dirty = new HashSet<BuildingData>();
        // a shared mesh's detail levels, made once for every building that shares it
        static readonly Dictionary<Mesh, (Mesh one, Material[] oneMats, Mesh two, Material[] twoMats)> made = new Dictionary<Mesh, (Mesh, Material[], Mesh, Material[])>();

        static PlanLod()
        {
            EditorApplication.update += Update;
            Selection.selectionChanged += Selected;
            AssemblyReloadEvents.beforeAssemblyReload += () => On = false;
        }

        /// <summary>The prototype on (every building given its levels) or off (taken away).</summary>
        internal static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                if (on) foreach (var d in PlanMeshes.Buildings) dirty.Add(d);
                else
                {
                    dirty.Clear();
                    foreach (var d in PlanMeshes.Buildings) if (d != null) Remove(d);
                    foreach (var m in made.Values) { Object.DestroyImmediate(m.one); Object.DestroyImmediate(m.two); }
                    made.Clear();
                }
            }
        }

        /// <summary>Levels made again before the next frame (the building was built again).</summary>
        internal static void Dirty(BuildingData d) { if (on && d != null) dirty.Add(d); }

        /// <summary>Every dirty building given its levels now (benches).</summary>
        internal static void Flush() => Update();

        /// <summary>The distinct meshes given levels, the triangles at each level (summed over them) and the LOD meshes' size.</summary>
        internal static (int meshes, long t0, long t1, long t2, long kb) Stats()
        {
            long t0 = 0, t1 = 0, t2 = 0, bytes = 0;
            foreach (var kv in made)
            {
                t0 += Triangles(kv.Key); t1 += Triangles(kv.Value.one); t2 += Triangles(kv.Value.two);
                bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(kv.Value.one) + UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(kv.Value.two);
            }
            return (made.Count, t0, t1, t2, bytes / 1024);
        }

        static long Triangles(Mesh m)
        {
            long n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s) / 3;
            return n;
        }

        static void Update()
        {
            if (!on || dirty.Count == 0) return;
            foreach (var d in dirty) if (d != null) Give(d);
            dirty.Clear();
            Selected();
        }

        static void Remove(BuildingData d)
        {
            var t = d.transform.Find(HolderName);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }

        static void Give(BuildingData d)
        {
            var r = d.GetComponent<MeshRenderer>();
            var mf = d.GetComponent<MeshFilter>();
            var source = mf != null ? mf.sharedMesh : null;
            if (r == null || source == null || PlanMeshes.Dragged(d)) { Remove(d); return; }
            if (!made.TryGetValue(source, out var lv))
            {
                var one = new Mesh { name = source.name + " (LOD1)", hideFlags = HideFlags.HideAndDontSave };
                var two = new Mesh { name = source.name + " (LOD2)", hideFlags = HideFlags.HideAndDontSave };
                var m1 = PlanMeshes.LodMesh(d, 1, one);
                var m2 = PlanMeshes.LodMesh(d, 2, two);
                if (m1 == null || m2 == null) { Object.DestroyImmediate(one); Object.DestroyImmediate(two); Remove(d); return; }
                made[source] = lv = (one, m1, two, m2);
            }
            var holder = d.transform.Find(HolderName);
            if (holder == null)
            {
                var go = new GameObject(HolderName) { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetParent(d.transform, false);
                holder = go.transform;
                Level(holder, "LOD1");
                Level(holder, "LOD2");
                go.AddComponent<LODGroup>().hideFlags = HideFlags.HideAndDontSave;
            }
            holder.gameObject.layer = d.gameObject.layer;
            var r1 = Show(holder.GetChild(0), lv.one, lv.oneMats, r);
            var r2 = Show(holder.GetChild(1), lv.two, lv.twoMats, r);
            var zero = new List<Renderer> { r };
            foreach (var c in PlanMeshes.CellsOf(d)) if (c.renderer != null) zero.Add(c.renderer);
            var g = holder.GetComponent<LODGroup>();
            g.SetLODs(new[] { new LOD(Lod1, zero.ToArray()), new LOD(Lod2, new Renderer[] { r1 }), new LOD(0f, new Renderer[] { r2 }) });
            g.RecalculateBounds();
        }

        static void Level(Transform holder, string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(holder, false);
            go.AddComponent<MeshFilter>().hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<MeshRenderer>().hideFlags = HideFlags.HideAndDontSave;
        }

        static Renderer Show(Transform t, Mesh mesh, Material[] mats, MeshRenderer like)
        {
            t.gameObject.layer = like.gameObject.layer;
            t.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = t.GetComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = like.shadowCastingMode;
            mr.receiveShadows = like.receiveShadows;
            return mr;
        }

        // the selected buildings at LOD0 (in every camera), the others chosen by their size on screen
        static void Selected()
        {
            if (!on) return;
            var picked = new HashSet<BuildingData>();
            foreach (var go in Selection.gameObjects) { var d = go.GetComponentInParent<BuildingData>(); if (d != null) picked.Add(d); }
            foreach (var d in PlanMeshes.Buildings)
            {
                if (d == null) continue;
                var t = d.transform.Find(HolderName);
                if (t != null && t.TryGetComponent(out LODGroup g)) g.ForceLOD(picked.Contains(d) ? 0 : -1);
            }
        }
    }
}
