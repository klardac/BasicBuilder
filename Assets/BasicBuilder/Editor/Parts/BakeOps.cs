using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>How baked parts are merged.</summary>
    internal enum BakeCombine
    {
        /// <summary>Every part keeps its own mesh.</summary>
        None = 0,
        /// <summary>One mesh per level (one submesh per material).</summary>
        PerLevel = 1,
        /// <summary>One mesh per building.</summary>
        PerBuilding = 2,
    }

    /// <summary>Options of a bake.</summary>
    internal sealed class BakeOptions
    {
        public BakeCombine combine = BakeCombine.None;
        /// <summary>With combining: every part keeps its collider (stairs keep their ramps). Otherwise one collider per combined mesh.</summary>
        public bool keepPartColliders = true;
        /// <summary>Save the meshes as assets, so prefabs and other scenes can use them.</summary>
        public bool saveAssets;
        public string assetFolder = "Assets/BasicBuilderBaked";
        /// <summary>Mark the baked objects static (batching, lightmaps, occlusion).</summary>
        public bool markStatic;
    }

    /// <summary>What a bake did.</summary>
    internal struct BakeReport
    {
        public int parts, combined, assets;
    }

    /// <summary>
    /// Bake: walls, floors, columns, stairs and railings keep their current mesh (and collider) as plain objects; their
    /// Basic Builder settings and the opening settings are removed, so they never change again. Window and door models
    /// stay. Optionally the parts are merged per level or building (one submesh per material), marked static, and their
    /// meshes saved as assets. A bake is final: it is not recorded for undo, and the baked objects' undo history is
    /// cleared, so Ctrl+Z can neither bring the settings back nor reach edits made before the bake. Everything else
    /// in Basic Builder can be undone.
    /// </summary>
    internal static class BakeOps
    {
        public static void BakeWithConfirm(GameObject[] roots)
        {
            var parts = Collect(roots);
            if (parts.Count == 0)
            {
                EditorUtility.DisplayDialog("Bake", "The selection has no Basic Builder parts (walls, floors, columns, stairs, railings).", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Bake",
                    $"Bake {parts.Count} part(s)? Their meshes stay as they are now and can no longer be edited with Basic Builder.\n\n" +
                    "A bake cannot be undone: Ctrl+Z will not bring the settings back. Use Tools > Basic Builder > Bake... to merge meshes or save them as assets.",
                    "Bake", "Cancel")) return;
            Bake(roots);
        }

        internal static List<Component> Collect(GameObject[] roots)
        {
            var parts = new List<Component>();
            foreach (var r in roots.Where(r => r != null))
            {
                parts.AddRange(r.GetComponentsInChildren<BuilderWall>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderFloor>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderColumn>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderStairs>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderRailing>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderRoof>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderMoulding>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderOpeningModel>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderSpiralStairs>(true));
                parts.AddRange(r.GetComponentsInChildren<BuilderCutTarget>(true));
            }
            return parts.Distinct().ToList();
        }

        /// <summary>Bakes every Basic Builder part under the roots. Returns how many were baked.</summary>
        public static int Bake(GameObject[] roots) => Bake(roots, new BakeOptions()).parts;

        public static BakeReport Bake(GameObject[] roots, BakeOptions opt)
        {
            var report = new BakeReport();
            var parts = Collect(roots);
            if (parts.Count == 0) return report;

            // the up-to-date meshes first (railings read their stairs, so nothing is removed yet)
            foreach (var p in parts) Refresh(p);
            // final: the baked objects forget their undo history (nothing below is recorded either)
            var scenes = new HashSet<UnityEngine.SceneManagement.Scene>();
            foreach (var p in parts)
            {
                ForgetUndo(p.gameObject);
                if (p.gameObject.scene.IsValid()) scenes.Add(p.gameObject.scene);
            }
            var baked = new List<GameObject>();
            // opening models first: they depend on their openings, which go with their walls
            parts.Sort((a, b) => (b is BuilderOpeningModel ? 1 : 0).CompareTo(a is BuilderOpeningModel ? 1 : 0));
            foreach (var p in parts)
            {
                if (p is BuilderWall w)
                    foreach (var o in w.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.Wall == w) Object.DestroyImmediate(o);
                if (p is BuilderCutTarget cutTarget)
                    foreach (var o in cutTarget.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.CutTarget == cutTarget && o.GetComponent<BuilderOpeningModel>() == null) Object.DestroyImmediate(o);
                if (p is BuilderFloor fl)
                    foreach (var fh in fl.GetComponentsInChildren<BuilderFloorHole>(true))
                        if (fh.Floor == fl) Object.DestroyImmediate(fh);
                var mf = p.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    // a new mesh object: the baked mesh is never mistaken for a builder mesh again
                    var source = mf.sharedMesh;
                    var copy = Object.Instantiate(source);
                    copy.name = source.name.Replace("Builder ", "Baked ");
                    mf.sharedMesh = copy;
                    var mc = p.GetComponent<MeshCollider>();
                    if (mc != null)
                    {
                        if (mc.sharedMesh != null && mc.sharedMesh != source)
                        {
                            // a collider of its own (the stairs' ramp)
                            var col = Object.Instantiate(mc.sharedMesh);
                            col.name = mc.sharedMesh.name.Replace("Builder ", "Baked ");
                            mc.sharedMesh = col;
                        }
                        else mc.sharedMesh = copy;
                    }
                }
                baked.Add(p.gameObject);
                Object.DestroyImmediate(p);
            }
            report.parts = parts.Count;

            var results = new List<GameObject>();
            if (opt.combine != BakeCombine.None) report.combined = Combine(baked, opt, results);
            else results.AddRange(baked);

            if (opt.markStatic)
                foreach (var go in results.Where(g => g != null))
                {
                    GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI |
                                                               StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                                                               StaticEditorFlags.ReflectionProbeStatic);
                }
            foreach (var sc in scenes) EditorSceneManager.MarkSceneDirty(sc);

            if (opt.saveAssets) report.assets = SaveAssets(results.Where(g => g != null), opt.assetFolder);
            return report;
        }

        static void Refresh(Component p)
        {
            switch (p)
            {
                case BuilderWall w: BuilderSystem.Refresh(w, true); break;
                case BuilderFloor f: BuilderSystem.Refresh(f, true); break;
                case BuilderColumn c: BuilderSystem.Refresh(c, true); break;
                case BuilderStairs st: BuilderSystem.Refresh(st, true); break;
                case BuilderRailing rl: BuilderSystem.Refresh(rl, true); break;
                case BuilderRoof rf: BuilderSystem.Refresh(rf, true); break;
                case BuilderMoulding md: BuilderSystem.Refresh(md, true); break;
                case BuilderOpeningModel om: BuilderSystem.Refresh(om, true); break;
                case BuilderSpiralStairs sp: BuilderSystem.Refresh(sp, true); break;
                case BuilderCutTarget ct: BuilderSystem.Refresh(ct, true); break;
            }
        }

        /// <summary>Removes every undo and redo step of an object, its components and its children.</summary>
        static void ForgetUndo(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                foreach (var c in t.GetComponents<Component>())
                    if (c != null) Undo.ClearUndo(c);
                Undo.ClearUndo(t.gameObject);
            }
        }

        // ------------------------------------------------------------------ combine

        /// <summary>
        /// Merges the baked parts' meshes per level or building into one object with a submesh per material (parts
        /// outside a building are left alone).
        /// The parts lose their renderers (and colliders unless kept); empty part objects are removed.
        /// </summary>
        static int Combine(List<GameObject> baked, BakeOptions opt, List<GameObject> results)
        {
            var groups = new Dictionary<Transform, List<GameObject>>();
            var order = new List<Transform>();
            foreach (var go in baked)
            {
                Transform root = null;
                var level = go.GetComponentInParent<BuildingLevel>();
                var building = go.GetComponentInParent<Building>();
                if (opt.combine == BakeCombine.PerLevel && level != null) root = level.transform;
                else if (building != null) root = building.transform;
                if (root == null) { results.Add(go); continue; } // parts outside a building keep their own mesh
                if (!groups.TryGetValue(root, out var list)) { groups[root] = list = new List<GameObject>(); order.Add(root); }
                list.Add(go);
            }

            int made = 0;
            foreach (var root in order)
            {
                var list = groups[root];
                var byMaterial = new Dictionary<Material, List<CombineInstance>>();
                var materials = new List<Material>();
                Matrix4x4 toRoot = root.worldToLocalMatrix;
                foreach (var go in list)
                {
                    var mf = go.GetComponent<MeshFilter>();
                    var mr = go.GetComponent<MeshRenderer>();
                    if (mf == null || mr == null || mf.sharedMesh == null) continue;
                    var mats = mr.sharedMaterials;
                    for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                    {
                        var m = s < mats.Length ? mats[s] : null;
                        if (m == null) continue;
                        if (!byMaterial.TryGetValue(m, out var ci)) { byMaterial[m] = ci = new List<CombineInstance>(); materials.Add(m); }
                        ci.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = s, transform = toRoot * go.transform.localToWorldMatrix });
                    }
                }
                if (materials.Count == 0) continue;

                // one submesh per material
                var perMaterial = new List<CombineInstance>();
                var temp = new List<Mesh>();
                foreach (var m in materials)
                {
                    var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                    part.CombineMeshes(byMaterial[m].ToArray(), true, true, false);
                    temp.Add(part);
                    perMaterial.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
                }
                var mesh = new Mesh { name = "Baked Combined " + root.name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(perMaterial.ToArray(), false, false, false);
                foreach (var t in temp) Object.DestroyImmediate(t);
                if (BuilderSettings.instance.lightmapUvs) Unwrapping.GenerateSecondaryUVSet(mesh);
                mesh.RecalculateBounds();

                var combined = new GameObject("Combined Mesh");
                combined.transform.SetParent(root, false);
                combined.AddComponent<MeshFilter>().sharedMesh = mesh;
                combined.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
                if (!opt.keepPartColliders) combined.AddComponent<MeshCollider>().sharedMesh = mesh;
                results.Add(combined);
                made++;

                // the parts keep only what is left (colliders, window models)
                foreach (var go in list)
                {
                    var mr = go.GetComponent<MeshRenderer>();
                    var mf = go.GetComponent<MeshFilter>();
                    var mc = go.GetComponent<MeshCollider>();
                    if (mr != null) Object.DestroyImmediate(mr);
                    if (mf != null) Object.DestroyImmediate(mf);
                    if (mc != null && !opt.keepPartColliders) Object.DestroyImmediate(mc);
                    bool empty = go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1;
                    if (empty) Object.DestroyImmediate(go);
                    else results.Add(go);
                }
            }
            return made;
        }

        // ------------------------------------------------------------------ assets

        /// <summary>Saves every scene-only mesh used by the objects as an asset. Returns how many were saved.</summary>
        static int SaveAssets(IEnumerable<GameObject> objects, string folder)
        {
            folder = string.IsNullOrEmpty(folder) ? "Assets/BasicBuilderBaked" : folder.Replace('\\', '/').TrimEnd('/');
            if (!folder.StartsWith("Assets")) folder = "Assets/BasicBuilderBaked";
            UvTestScene.EnsureFolder(folder);
            var saved = new HashSet<Mesh>();
            void Save(Mesh m)
            {
                if (m == null || saved.Contains(m) || EditorUtility.IsPersistent(m)) return;
                string name = string.Join("_", m.name.Split(Path.GetInvalidFileNameChars()));
                string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{name}.asset");
                AssetDatabase.CreateAsset(m, path);
                saved.Add(m);
            }
            foreach (var go in objects)
            {
                foreach (var mf in go.GetComponents<MeshFilter>()) Save(mf.sharedMesh);
                foreach (var mc in go.GetComponents<MeshCollider>()) Save(mc.sharedMesh);
            }
            AssetDatabase.SaveAssets();
            return saved.Count;
        }
    }

    /// <summary>Tools > Basic Builder > Bake...: bake with merging, static flags and mesh assets.</summary>
    internal sealed class BakeWindow : EditorWindow
    {
        const string P = "BasicBuilder.Bake.";

        public static void Open() => GetWindow<BakeWindow>(true, "Basic Builder Bake").minSize = new Vector2(360, 260);

        static BakeOptions Load() => new BakeOptions
        {
            combine = (BakeCombine)EditorPrefs.GetInt(P + "Combine", 0),
            keepPartColliders = EditorPrefs.GetBool(P + "KeepColliders", true),
            saveAssets = EditorPrefs.GetBool(P + "SaveAssets", false),
            assetFolder = EditorPrefs.GetString(P + "Folder", "Assets/BasicBuilderBaked"),
            markStatic = EditorPrefs.GetBool(P + "Static", true),
        };

        static void Store(BakeOptions o)
        {
            EditorPrefs.SetInt(P + "Combine", (int)o.combine);
            EditorPrefs.SetBool(P + "KeepColliders", o.keepPartColliders);
            EditorPrefs.SetBool(P + "SaveAssets", o.saveAssets);
            EditorPrefs.SetString(P + "Folder", o.assetFolder);
            EditorPrefs.SetBool(P + "Static", o.markStatic);
        }

        void OnSelectionChange() => Repaint();

        void OnGUI()
        {
            var o = Load();
            EditorGUILayout.LabelField("Baked parts keep their mesh and lose their Basic Builder settings. A bake cannot be undone.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space();
            o.combine = (BakeCombine)EditorGUILayout.EnumPopup(new GUIContent("Combine", "Merge the parts' meshes: one per level or one per building, a submesh per material."), o.combine);
            using (new EditorGUI.DisabledScope(o.combine == BakeCombine.None))
                o.keepPartColliders = EditorGUILayout.Toggle(new GUIContent("Keep Part Colliders", "Off: one collider on the combined mesh (stairs lose their ramps)."), o.keepPartColliders);
            o.markStatic = EditorGUILayout.Toggle(new GUIContent("Mark Static", "Batching, lightmaps, occlusion and reflection probes."), o.markStatic);
            o.saveAssets = EditorGUILayout.Toggle(new GUIContent("Save Mesh Assets", "Needed for prefabs and to use the meshes in other scenes."), o.saveAssets);
            using (new EditorGUI.DisabledScope(!o.saveAssets))
                o.assetFolder = EditorGUILayout.TextField("Folder", o.assetFolder);
            Store(o);

            EditorGUILayout.Space();
            int selected = BakeOps.Collect(Selection.gameObjects).Count;
            var b = LevelOps.FindBuilding();
            int inBuilding = b != null ? BakeOps.Collect(new[] { b.gameObject }).Count : 0;
            using (new EditorGUI.DisabledScope(selected == 0))
                if (GUILayout.Button($"Bake Selection ({selected} part(s))")) Run(Selection.gameObjects, o);
            using (new EditorGUI.DisabledScope(inBuilding == 0))
                if (GUILayout.Button(b != null ? $"Bake {b.name} ({inBuilding} part(s))" : "Bake Building")) Run(new[] { b.gameObject }, o);
        }

        static void Run(GameObject[] roots, BakeOptions o)
        {
            if (!EditorUtility.DisplayDialog("Bake", "Bake now? A bake cannot be undone: Ctrl+Z will not bring the settings back.", "Bake", "Cancel")) return;
            var r = BakeOps.Bake(roots, o);
            Debug.Log($"[Basic Builder] Baked {r.parts} part(s)" + (r.combined > 0 ? $" into {r.combined} combined mesh(es)" : "") +
                      (r.assets > 0 ? $", saved {r.assets} mesh asset(s) in {o.assetFolder}." : "."));
        }
    }
}
