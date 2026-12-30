using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M9.5: each 3.0 building drawn at three detail levels by a LODGroup (off unless <see cref="On"/>; a performance option).
    /// LOD0 its own mesh (and array cells); LOD1 its outer walls with flat panes and its roofs; LOD2 each level's outline and
    /// its roofs (<see cref="PlanMeshes.LodMesh"/>). LOD2 is made for every building first; LOD1 only for the buildings a
    /// camera sees at that size, and till it is made the building goes from LOD0 straight to LOD2. Both are made within
    /// <see cref="BudgetMs"/> a frame, once for every building sharing a mesh; LOD1 meshes are let go when LOD1 and LOD2 together pass <see cref="CapMB"/> (M9.6),
    /// the least recently used first. A selected building always shows LOD0. The plan, its colliders and the building's
    /// renderer are not changed; the LOD objects are hidden and never saved. Unity's LODGroup picks the level per camera (no
    /// camera changes another's view); it has no hysteresis: shortcut: none, a per-camera selector if switching flickers.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanLod
    {
        internal const string HolderName = "Basic Builder 3 • LOD";
        /// <summary>Screen heights (of the building, relative) where LOD1 and LOD2 start.</summary>
        internal static float Lod1 = 0.15f, Lod2 = 0.04f;
        /// <summary>Main-thread time a frame for making levels, and the LOD1 meshes kept at most.</summary>
        internal static float BudgetMs = 2f, CapMB = 384f;
        static bool on;

        sealed class Levels
        {
            public Mesh one, two;
            public Material[] oneMats, twoMats;
            public long oneBytes, twoBytes;
            public double used; // when a building of it last needed LOD1
            public readonly HashSet<BuildingData> users = new HashSet<BuildingData>();
        }

        // by the building's shared mesh: its levels, made once for every building sharing it
        static readonly Dictionary<Mesh, Levels> made = new Dictionary<Mesh, Levels>();
        static readonly Dictionary<BuildingData, Mesh> source = new Dictionary<BuildingData, Mesh>();
        /// <summary>M9.8: whether a LOD mesh of the building is still to be made (its pieces are kept till then).</summary>
        internal static bool Wants(BuildingData d) => On && (!source.ContainsKey(d) || queuedTwo.Contains(d) || queuedOne.Contains(d));
        static readonly List<BuildingData> waitingTwo = new List<BuildingData>();
        static readonly HashSet<BuildingData> queuedTwo = new HashSet<BuildingData>();
        static readonly List<BuildingData> waitingOne = new List<BuildingData>();
        static readonly HashSet<BuildingData> queuedOne = new HashSet<BuildingData>();
        static long oneBytes, twoBytes; // the LOD1 and LOD2 meshes made, in bytes
        static double looked;

        static PlanLod()
        {
            EditorApplication.update += Update;
            Selection.selectionChanged += Selected;
            AssemblyReloadEvents.beforeAssemblyReload += () => On = false;
        }

        /// <summary>The LOD on (every building given its levels over the next frames) or off (taken away).</summary>
        internal static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                if (on) foreach (var d in PlanMeshes.Buildings) Dirty(d);
                else
                {
                    waitingTwo.Clear(); queuedTwo.Clear(); waitingOne.Clear(); queuedOne.Clear();
                    foreach (var d in PlanMeshes.Buildings) if (d != null) Remove(d);
                    foreach (var lv in made.Values) { Object.DestroyImmediate(lv.one); Object.DestroyImmediate(lv.two); }
                    made.Clear(); source.Clear();
                    oneBytes = twoBytes = 0;
                }
            }
        }

        /// <summary>The buildings waiting for a LOD1 or LOD2 (M9.6, benches).</summary>
        internal static int Waiting => waitingOne.Count + waitingTwo.Count;

        /// <summary>Its levels made again (it was built again).</summary>
        internal static void Dirty(BuildingData d)
        {
            if (!on || d == null) return;
            if (queuedTwo.Add(d)) waitingTwo.Add(d);
        }

        /// <summary>Everything waiting made now, with no budget (tests and benches); LOD1 too when <paramref name="one"/>.</summary>
        internal static void Flush(bool one = false)
        {
            float budget = BudgetMs;
            BudgetMs = float.PositiveInfinity;
            try
            {
                Work(Stopwatch.StartNew());
                if (one)
                {
                    foreach (var d in PlanMeshes.Buildings) if (d != null && queuedOne.Add(d)) waitingOne.Add(d);
                    Work(Stopwatch.StartNew());
                }
            }
            finally { BudgetMs = budget; }
            Selected();
        }

        /// <summary>The distinct meshes given levels, the triangles at each level (summed over them) and the LOD meshes' size.</summary>
        internal static (int meshes, long t0, long t1, long t2, long kb, int ones) Stats()
        {
            long t0 = 0, t1 = 0, t2 = 0, bytes = 0;
            int ones = 0;
            foreach (var kv in made)
            {
                t0 += Triangles(kv.Key); t2 += Triangles(kv.Value.two); bytes += kv.Value.twoBytes;
                if (kv.Value.one != null) { t1 += Triangles(kv.Value.one); bytes += kv.Value.oneBytes; ones++; }
            }
            return (made.Count, t0, t1, t2, bytes / 1024, ones);
        }

        static long Triangles(Mesh m)
        {
            long n = 0;
            if (m != null) for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s) / 3;
            return n;
        }

        static void Update()
        {
            if (!on) return;
            var sw = Stopwatch.StartNew();
            if (EditorApplication.timeSinceStartup - looked > 0.1) { looked = EditorApplication.timeSinceStartup; Need(); } // the cameras looked at ten times a second
            Work(sw);
        }

        // the buildings some Scene View sees at LOD1's size: their LOD1 asked for (and kept as used)
        static void Need()
        {
            double now = EditorApplication.timeSinceStartup;
            foreach (SceneView view in SceneView.sceneViews)
            {
                var cam = view != null ? view.camera : null;
                if (cam == null) continue;
                var pos = cam.transform.position;
                float k = 1f / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
                foreach (var kv in source)
                {
                    var d = kv.Key;
                    if (d == null || !made.TryGetValue(kv.Value, out var lv)) continue;
                    var b = d.GetComponent<MeshRenderer>().bounds;
                    float dist = Mathf.Max(0.01f, Vector3.Distance(pos, b.center));
                    float h = (cam.orthographic ? b.size.magnitude / (2f * cam.orthographicSize) : b.size.magnitude * k / dist);
                    if (h >= Lod1 * 1.15f || h < Lod2 * 0.85f) continue; // a little wider than the band: made before it is reached
                    lv.used = now;
                    if (lv.one == null && queuedOne.Add(d)) waitingOne.Add(d);
                }
            }
        }

        static void Work(Stopwatch sw)
        {
            int i = 0;
            for (; i < waitingTwo.Count && sw.Elapsed.TotalMilliseconds < BudgetMs; i++) { queuedTwo.Remove(waitingTwo[i]); Give(waitingTwo[i]); }
            waitingTwo.RemoveRange(0, i);
            i = 0;
            for (; i < waitingOne.Count && sw.Elapsed.TotalMilliseconds < BudgetMs; i++) { queuedOne.Remove(waitingOne[i]); One(waitingOne[i]); }
            waitingOne.RemoveRange(0, i);
            Trim();
        }

        static void Remove(BuildingData d)
        {
            var t = d.transform.Find(HolderName);
            if (t != null) Object.DestroyImmediate(t.gameObject);
            if (source.TryGetValue(d, out var m) && made.TryGetValue(m, out var lv)) lv.users.Remove(d);
            source.Remove(d);
        }

        // LOD2 (and LOD1, if its mesh has one) given to the building
        static void Give(BuildingData d)
        {
            if (d == null) return;
            var mf = d.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null || PlanMeshes.Dragged(d) || PlanMeshes.ShowsProxy(d)) { Remove(d); return; }
            if (source.TryGetValue(d, out var was) && was != mesh) Remove(d);
            if (!made.TryGetValue(mesh, out var lv))
            {
                var two = new Mesh { name = mesh.name + " (LOD2)", hideFlags = HideFlags.HideAndDontSave };
                var mats = PlanMeshes.LodMesh(d, 2, two);
                if (mats == null) { Object.DestroyImmediate(two); Remove(d); return; }
                made[mesh] = lv = new Levels { two = two, twoMats = mats, twoBytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(two) };
                twoBytes += lv.twoBytes;
            }
            lv.users.Add(d);
            source[d] = mesh;
            Group(d, lv);
        }

        static void One(BuildingData d)
        {
            if (d == null || !source.TryGetValue(d, out var mesh) || !made.TryGetValue(mesh, out var lv) || PlanMeshes.Dragged(d)) return;
            if (lv.one == null)
            {
                var one = new Mesh { name = mesh.name + " (LOD1)", hideFlags = HideFlags.HideAndDontSave };
                var mats = PlanMeshes.LodMesh(d, 1, one);
                if (mats == null) { Object.DestroyImmediate(one); return; }
                lv.one = one; lv.oneMats = mats;
                lv.oneBytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(one);
                oneBytes += lv.oneBytes;
                lv.used = EditorApplication.timeSinceStartup;
            }
            foreach (var u in lv.users) if (u != null) Group(u, lv);
        }

        // over the cap: the least recently used LOD1 meshes let go (their buildings go from LOD0 to LOD2 again)
        static void Trim()
        {
            if (oneBytes + twoBytes <= CapMB * 1048576L) return;
            var order = new List<Levels>();
            foreach (var lv in made.Values) if (lv.one != null) order.Add(lv);
            order.Sort((a, b) => a.used.CompareTo(b.used));
            foreach (var lv in order)
            {
                if (oneBytes + twoBytes <= CapMB * 1048576L) break;
                oneBytes -= lv.oneBytes;
                Object.DestroyImmediate(lv.one);
                lv.one = null; lv.oneMats = null; lv.oneBytes = 0;
                foreach (var u in lv.users) if (u != null) Group(u, lv);
            }
        }

        static void Group(BuildingData d, Levels lv)
        {
            var r = d.GetComponent<MeshRenderer>();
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
            var zero = new List<Renderer> { r };
            foreach (var c in PlanMeshes.CellsOf(d)) if (c.renderer != null) zero.Add(c.renderer);
            var r2 = Show(holder.GetChild(1), lv.two, lv.twoMats, r);
            var one = holder.GetChild(0);
            LOD[] lods;
            if (lv.one != null)
            {
                var r1 = Show(one, lv.one, lv.oneMats, r);
                lods = new[] { new LOD(Lod1, zero.ToArray()), new LOD(Lod2, new Renderer[] { r1 }), new LOD(0f, new Renderer[] { r2 }) };
            }
            else
            {
                one.GetComponent<MeshFilter>().sharedMesh = null;
                one.GetComponent<MeshRenderer>().enabled = false;
                lods = new[] { new LOD(Lod2, zero.ToArray()), new LOD(0f, new Renderer[] { r2 }) };
            }
            var g = holder.GetComponent<LODGroup>();
            g.SetLODs(lods);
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
            mr.enabled = true;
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
            foreach (var d in source.Keys)
            {
                if (d == null) continue;
                var t = d.transform.Find(HolderName);
                if (t != null && t.TryGetComponent(out LODGroup g)) g.ForceLOD(picked.Contains(d) ? 0 : -1);
            }
        }
    }
}
