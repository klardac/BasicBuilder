using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>Options of a bake.</summary>
    internal sealed class BakeOptions
    {
        /// <summary>Save the meshes as assets, so prefabs and other scenes can use them.</summary>
        public bool saveAssets;
        public string assetFolder = "Assets/BasicBuilderBaked";
        /// <summary>Mark the baked objects static (batching, lightmaps, occlusion).</summary>
        public bool markStatic;
        /// <summary>Merge the baked parts into fewer objects.</summary>
        public CombineMode combine = CombineMode.None;
        /// <summary>Drop faces pressed against another part (a wall's bottom on a floor, two walls' ends in a joint).</summary>
        public bool removeHiddenFaces = true;
    }

    /// <summary>How a bake merges its parts.</summary>
    internal enum CombineMode
    {
        /// <summary>Every part stays its own object.</summary>
        None,
        /// <summary>One object per material (per building).</summary>
        ByMaterial,
        /// <summary>One object per level, a submesh per material.</summary>
        ByLevel,
        /// <summary>One object per room (the parts whose middle is in it) and one for the rest of the level (its walls).</summary>
        ByRoom,
    }

    /// <summary>What a bake did.</summary>
    internal struct BakeReport
    {
        public int parts, assets, hiddenFaces;
    }

    /// <summary>
    /// Bake: walls, floors, columns, stairs and railings keep their current mesh (and collider) as plain objects; their
    /// Basic Builder settings and the opening settings are removed, so they never change again. Window and door models
    /// stay. Every part stays its own object with its own mesh; optionally they are marked static and their meshes saved as
    /// assets. A bake is final: it is not recorded for undo, and the baked objects' undo history is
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
            if (!PassesChecks(parts)) return;
            if (!EditorUtility.DisplayDialog("Bake",
                    $"Bake {parts.Count} part(s)? Their meshes stay as they are now and can no longer be edited with Basic Builder.\n\n" +
                    "A bake cannot be undone: Ctrl+Z will not bring the settings back. Use Tools > Basic Builder > Bake... to merge meshes or save them as assets.",
                    "Bake", "Cancel")) return;
            Bake(roots);
        }

        /// <summary>The checks before a bake (faces over each other, open edges, degenerate triangles); false: do not bake now.</summary>
        internal static bool PassesChecks(List<Component> parts)
        {
            var issues = BakeChecks.Run(parts);
            if (issues.Count == 0) return true;
            foreach (var i in issues) Debug.LogWarning("[Basic Builder] Bake check: " + i, i.part);
            string list = string.Join("\n", issues.Take(8).Select(i => "• " + i)) + (issues.Count > 8 ? $"\n… and {issues.Count - 8} more (see the Console)" : "");
            int choice = EditorUtility.DisplayDialogComplex("Bake checks", $"{issues.Count} problem(s) found:\n\n{list}", "Bake Anyway", "Cancel", "Show The First");
            if (choice == 2)
            {
                Selection.activeObject = issues[0].part.gameObject;
                SceneView.lastActiveSceneView?.LookAt(issues[0].at, SceneView.lastActiveSceneView.rotation, 2f);
            }
            return choice == 0;
        }

        /// <summary>The cutter touches a Basic Builder part that is still a part (not baked).</summary>
        static bool CutsUnbaked(BuilderBooleanCutter c)
        {
            foreach (var p in Collect(c.gameObject.scene.GetRootGameObjects()))
            {
                var kind = p is BuilderWall ? CutterTargets.Walls : p is BuilderFloor ? CutterTargets.Floors : p is BuilderRoof ? CutterTargets.Roofs
                    : p is BuilderCutTarget ? CutterTargets.ImportedMeshes : CutterTargets.OtherParts;
                if (BooleanOps.Touching(BooleanOps.PartBounds(p), kind).Contains(c)) return true;
            }
            return false;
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
            LightmapUvs.Finish();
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
            // rooms are found from the walls, which the bake removes: find them first
            Dictionary<BuildingLevel, List<List<Vector2>>> rooms = null;
            HashSet<GameObject> walls = null;
            if (opt.combine == CombineMode.ByRoom)
            {
                rooms = parts.Select(p => p.GetComponentInParent<BuildingLevel>()).Where(l => l != null).Distinct().ToDictionary(l => l, RoomOps.FindRooms);
                walls = new HashSet<GameObject>(parts.OfType<BuilderWall>().Select(w => w.gameObject));
            }
            var baked = new List<GameObject>();
            var thin = new HashSet<GameObject>();
            // opening models first: they depend on their openings, which go with their walls
            parts.Sort((a, b) => (b is BuilderOpeningModel ? 1 : 0).CompareTo(a is BuilderOpeningModel ? 1 : 0));
            foreach (var p in parts)
            {
                if (p is BuilderWall w)
                    foreach (var o in w.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.Wall == w) RemoveAndTidy(o);
                if (p is BuilderCutTarget cutTarget)
                    foreach (var o in cutTarget.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.CutTarget == cutTarget && o.GetComponent<BuilderOpeningModel>() == null) RemoveAndTidy(o);
                if (p is BuilderFloor fl)
                    foreach (var fh in fl.GetComponentsInChildren<BuilderFloorHole>(true))
                        if (fh.Floor == fl) RemoveAndTidy(fh);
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
                // a door's leaves keep their meshes, now plain ones too
                if (p is BuilderOpeningModel)
                    foreach (Transform c in p.transform)
                        if (c.name.StartsWith(BuilderSystem.LeafName) && c.TryGetComponent<MeshFilter>(out var lf) && lf.sharedMesh != null)
                            lf.sharedMesh.name = lf.sharedMesh.name.Replace("Builder ", "Baked ");
                // see-through or thin: never an occluder
                if (p is BuilderRailing || p is BuilderOpeningModel) thin.Add(p.gameObject);
                baked.Add(p.gameObject);
                Object.DestroyImmediate(p);
            }
            report.parts = parts.Count;
            // the cutters under the baked roots have done their work (their cuts are in the baked meshes),
            // unless they still cut a part that was not baked
            foreach (var r in roots.Where(r => r != null))
                foreach (var c in r.GetComponentsInChildren<BuilderBooleanCutter>(true))
                    if (c != null && !CutsUnbaked(c)) Object.DestroyImmediate(c.gameObject);

            if (opt.removeHiddenFaces) report.hiddenFaces = HiddenFaces.Remove(baked.Where(g => g != null).ToList());
            var results = new List<GameObject>(baked);
            if (opt.combine != CombineMode.None) results = BakeCombine.Combine(baked.Where(g => g != null).ToList(), opt.combine, rooms, walls);

            if (opt.markStatic)
                foreach (var go in results.Where(g => g != null))
                {
                    // glass, railings and models hide nothing behind them: occlusion culling must not treat them as walls
                    var flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic |
                                StaticEditorFlags.ReflectionProbeStatic;
                    if (!thin.Contains(go) && !SeeThrough(go)) flags |= StaticEditorFlags.OccluderStatic;
                    GameObjectUtility.SetStaticEditorFlags(go, flags);
                }
            foreach (var sc in scenes) EditorSceneManager.MarkSceneDirty(sc);

            if (opt.saveAssets) report.assets = SaveAssets(results.Where(g => g != null), opt.assetFolder);
            return report;
        }

        /// <summary>Removes the component, and its object too if nothing else is left on it (an opening without a model).</summary>
        internal static void RemoveAndTidy(Component c)
        {
            var go = c.gameObject;
            Object.DestroyImmediate(c);
            if (go != null && go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1) Object.DestroyImmediate(go);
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

        // ------------------------------------------------------------------ assets

        /// <summary>Saves every scene-only mesh used by the objects as an asset. Returns how many were saved.</summary>
        /// <summary>Whether the object draws any transparent material (queued after the opaque geometry).</summary>
        internal static bool SeeThrough(GameObject go) =>
            go.TryGetComponent<MeshRenderer>(out var r) && r.sharedMaterials.Any(m => m != null && m.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast);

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
                // our children: a door's leaves, the convex pieces of a floor's collider
                foreach (Transform c in go.transform)
                    if (c.name.StartsWith(BuilderSystem.LeafName) || c.name == SimpleColliders.Name)
                    {
                        foreach (var mf in c.GetComponentsInChildren<MeshFilter>(true)) Save(mf.sharedMesh);
                        foreach (var mc in c.GetComponentsInChildren<MeshCollider>(true)) Save(mc.sharedMesh);
                    }
            }
            AssetDatabase.SaveAssets();
            return saved.Count;
        }
    }

    /// <summary>Tools > Basic Builder > Bake...: bake with static flags and mesh assets.</summary>
    internal sealed class BakeWindow : EditorWindow
    {
        const string P = "BasicBuilder.Bake.";

        public static void Open() => GetWindow<BakeWindow>(true, "Basic Builder Bake").minSize = new Vector2(360, 260);

        static BakeOptions Load() => new BakeOptions
        {
            saveAssets = EditorPrefs.GetBool(P + "SaveAssets", false),
            assetFolder = EditorPrefs.GetString(P + "Folder", "Assets/BasicBuilderBaked"),
            markStatic = EditorPrefs.GetBool(P + "Static", true),
            combine = (CombineMode)EditorPrefs.GetInt(P + "Combine", 0),
            removeHiddenFaces = EditorPrefs.GetBool(P + "Hidden", true),
        };

        static void Store(BakeOptions o)
        {
            EditorPrefs.SetBool(P + "SaveAssets", o.saveAssets);
            EditorPrefs.SetString(P + "Folder", o.assetFolder);
            EditorPrefs.SetBool(P + "Static", o.markStatic);
            EditorPrefs.SetBool(P + "Hidden", o.removeHiddenFaces);
            EditorPrefs.SetInt(P + "Combine", (int)o.combine);
        }

        void OnSelectionChange() => Repaint();

        void OnGUI()
        {
            var o = Load();
            EditorGUILayout.LabelField("Baked parts keep their mesh and lose their Basic Builder settings. A bake cannot be undone.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space();
            o.markStatic = EditorGUILayout.Toggle(new GUIContent("Mark Static", "Batching, lightmaps, occlusion and reflection probes."), o.markStatic);
            o.combine = (CombineMode)EditorGUILayout.EnumPopup(new GUIContent("Combine", "Merge the baked parts: one object per material, per level or per room. None: every part stays its own object."), o.combine);
            o.removeHiddenFaces = EditorGUILayout.Toggle(new GUIContent("Remove Hidden Faces",
                "Drop the faces pressed against another part: a wall's bottom on a floor, the ends of walls in a joint, a slab's underside on a wall's top. Fewer triangles, nothing visible changes."), o.removeHiddenFaces);
            o.saveAssets = EditorGUILayout.Toggle(new GUIContent("Save Mesh Assets", "Needed for prefabs and to use the meshes in other scenes."), o.saveAssets);
            using (new EditorGUI.DisabledScope(!o.saveAssets))
                o.assetFolder = EditorGUILayout.TextField(new GUIContent("Folder", "Project folder the baked meshes are saved to."), o.assetFolder);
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
            if (!BakeOps.PassesChecks(BakeOps.Collect(roots))) return;
            if (!EditorUtility.DisplayDialog("Bake", "Bake now? A bake cannot be undone: Ctrl+Z will not bring the settings back.", "Bake", "Cancel")) return;
            var r = BakeOps.Bake(roots, o);
            Debug.Log($"[Basic Builder] Baked {r.parts} part(s)" +
                      (r.assets > 0 ? $", saved {r.assets} mesh asset(s) in {o.assetFolder}." : "."));
        }
    }
}
