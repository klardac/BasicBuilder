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
        /// <summary>Separate objects whose meshes are the same (a row of windows, the doors' leaves) use one mesh.</summary>
        public bool shareMeshes = true;
        /// <summary>Leave out what is never seen from outside: inside walls, their doors, inside stairs (see <see cref="InteriorOps"/>).</summary>
        public bool exteriorOnly;
        /// <summary>With <see cref="exteriorOnly"/>: the inside parts keep their colliders (only their renderers go).</summary>
        public bool keepInteriorColliders;
        /// <summary>A LODGroup on each building baked whole (Separate only): the details go first, then the inside and the railings.</summary>
        public bool generateLods;
        /// <summary>M9.4b: lightmap UVs a 3.0 bake makes for meshes that have none.</summary>
        public BakeUv2 uv2 = BakeUv2.Auto;
        /// <summary>M9.5: the colliders a 3.0 bake gives the baked objects.</summary>
        public BakeColliders colliders = BakeColliders.Preserve;
        /// <summary>M9.7: a 3.0 building's furniture baked with it (generated: meshes; prefabs: instances).</summary>
        public bool includeFurniture = true;
        /// <summary>M9.9: how its generated furniture is baked (Exclude Furniture: as <see cref="includeFurniture"/> off).</summary>
        public FurnitureBake furnitureMode = FurnitureBake.SharedModels;
        /// <summary>M9.9: the generated furniture's colliders all made and kept, rather than made near the players from a pool.</summary>
        public bool permanentFurnitureColliders;
    }

    /// <summary>
    /// M9.9: Shared Models (the default): a renderer a piece, every piece of a model on one mesh asset (3000 varied houses:
    /// 252 models). Combined: a building's pieces one mesh a material (small scenes: fewer renderers, a mesh a building).
    /// Exclude Furniture: none.
    /// </summary>
    internal enum FurnitureBake { SharedModels, Combined, ExcludeFurniture }

    /// <summary>M9.5: the colliders of a baked 3.0 building. Interactive doors keep their own in every mode.</summary>
    internal enum BakeColliders
    {
        /// <summary>The building's colliders as they are (its physics unchanged).</summary>
        Preserve,
        /// <summary>Boxes that together are exactly one box made that box (the shape unchanged, fewer colliders).</summary>
        MergeBoxes,
        /// <summary>
        /// One mesh collider for the plain colliders: the drawn walls, floors, roofs, stairs and railings (no window or door models,
        /// rugs or mouldings). Triggers, colliders on other layers or with other physics materials stay as they are; the Static
        /// doors' Block Passage boxes stay (M9.6).
        /// </summary>
        StaticMesh,
        /// <summary>No colliders (the Interactive doors' own stay).</summary>
        None,
    }

    /// <summary>M9.4b: which baked 3.0 meshes get lightmap UVs (UV2) made; a UV2 a mesh already has is kept in every mode.</summary>
    internal enum BakeUv2
    {
        /// <summary>With Lightmap UVs on (Project Settings), only for buildings that take part in baked lighting (Contribute GI).</summary>
        Auto,
        /// <summary>For every drawn mesh (not colliders or door leaves).</summary>
        Always,
        /// <summary>None made.</summary>
        Disabled,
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
        public int parts, assets, hiddenFaces, sharedMeshes, interiorParts, interiorFaces, lodGroups;
    }

    /// <summary>
    /// Bake: walls, floors, columns, stairs and railings keep their current mesh (and collider) as plain objects; their
    /// Basic Builder settings and the opening settings are removed, so they never change again. Window and door models
    /// stay. Every part stays its own object with its own mesh; optionally they are marked static and their meshes saved as
    /// assets. A bake is one undo step, and a backup of each building it touches is saved first (see <see cref="HistoryOps"/>).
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
            if (!PassesChecks(parts) || !Confirm(roots,
                    $"Bake {parts.Count} part(s)? Their meshes stay as they are now and can no longer be edited with Basic Builder.\n\n" +
                    "Ctrl+Z undoes it, and a backup of the building is kept (Tools > Basic Builder > History). Use Tools > Basic Builder > Bake... to merge meshes or save them as assets.")) return;
            Bake(roots);
        }

        /// <summary>Asks before a bake and, when the scene has unsaved changes, offers to save it first: a saved scene is
        /// the only way back. False: do not bake.</summary>
        /// <summary>A wall whose Bake Scope says it is outside keeps all its faces.</summary>
        static bool Overridden(Component c)
        {
            var o = c.GetComponentInParent<BuilderBakeScope>(true);
            return o != null && o.scope == BakeScope.Exterior;
        }

        internal static bool Confirm(GameObject[] roots, string text)
        {
            var unsaved = roots.Where(r => r != null).Select(r => r.scene).Distinct()
                .Where(s => s.isDirty && !EditorSceneManager.IsPreviewScene(s)).ToList(); // a prefab being edited is not a scene
            if (unsaved.Count == 0) return EditorUtility.DisplayDialog("Bake", text, "Bake", "Cancel");
            int choice = EditorUtility.DisplayDialogComplex("Bake",
                text + "\n\nThe scene has unsaved changes. A saved scene is the only way back from a bake.",
                "Save and Bake", "Cancel", "Bake Without Saving");
            // a save that fails or is cancelled (a new scene asks for a name) stops the bake
            return choice == 2 || choice == 0 && unsaved.All(s => EditorSceneManager.SaveScene(s));
        }

        /// <summary>The mesh checks before a bake (see <see cref="BakeChecks"/>), faces of parts over each other too; false: do not bake now.</summary>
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
                foreach (var t in BuilderSystem.PartTypes) parts.AddRange(r.GetComponentsInChildren(t, true));
            return parts.Distinct().ToList();
        }

        /// <summary>How many objects a bake would leave, merging this way (worked out without merging).</summary>
        internal static int EstimateObjects(List<Component> parts, CombineMode mode, int objects)
        {
            switch (mode)
            {
                case CombineMode.ByMaterial:
                    return parts.Select(p => (p.GetComponentInParent<Building>(), p.GetComponent<MeshRenderer>()))
                        .Where(x => x.Item2 != null).SelectMany(x => x.Item2.sharedMaterials.Where(m => m != null).Select(m => (x.Item1, m))).Distinct().Count();
                case CombineMode.ByLevel:
                    return parts.Where(p => p.GetComponent<MeshRenderer>() != null).Select(p => (Object)p.GetComponentInParent<BuildingLevel>() ?? p).Distinct().Count();
                case CombineMode.ByRoom:
                    return parts.Select(p => p.GetComponentInParent<BuildingLevel>()).Where(l => l != null).Distinct().Sum(l => RoomOps.FindRooms(l).Count + 1)
                           + parts.Count(p => p.GetComponentInParent<BuildingLevel>() == null && p.GetComponent<MeshRenderer>() != null);
                default: return objects;
            }
        }

        public static int Bake(GameObject[] roots) => Bake(roots, new BakeOptions()).parts;

        static readonly Unity.Profiling.ProfilerMarker bakeMarker = new Unity.Profiling.ProfilerMarker("BasicBuilder.Bake");

        public static BakeReport Bake(GameObject[] roots, BakeOptions opt)
        {
            using var _ = bakeMarker.Auto();
            var report = new BakeReport();
            var step = new BuilderSystem.Timed("bake: settle, draw everything, lightmap UVs");
            BuilderSystem.Settle();
            // what Performance Mode or Interior View switched off is baked as it really is (they switch off again after)
            RenderingOff.DrawEverything();
            LightmapUvs.Finish();
            step.Dispose();
            List<Component> parts;
            using (new BuilderSystem.Timed("bake: parts collected")) parts = Collect(roots);
            if (parts.Count == 0) return report;

            // the up-to-date meshes first (railings read their stairs, so nothing is removed yet)
            using (new BuilderSystem.Timed("bake: refresh")) BuilderSystem.Refresh(parts, false);
            // a backup of each building first, then everything below is one undo step
            using (new BuilderSystem.Timed("bake: history backup")) HistoryOps.Record("Bake", roots, true);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var scenes = new HashSet<UnityEngine.SceneManagement.Scene>();
            using (new BuilderSystem.Timed("bake: undo of the whole hierarchy registered"))
                foreach (var r in roots.Where(r => r != null && !roots.Any(o => o != null && o != r && r.transform.IsChildOf(o.transform))))
                    Undo.RegisterFullObjectHierarchyUndo(r, "Bake");
            // from here on everything is under those roots, whose whole state (objects and components too) the undo step
            // above holds: what goes is destroyed without an undo record each (they grew slower with every one: a town's
            // bake spent most of its time on them)
            foreach (var p in parts)
                if (p.gameObject.scene.IsValid()) scenes.Add(p.gameObject.scene);
            // arrays are done: their copies stay as they are, and an opening left with nothing else on it can go
            step = new BuilderSystem.Timed("bake: arrays, inside and outside");
            foreach (var r in roots.Where(r => r != null))
            {
                foreach (var c in r.GetComponentsInChildren<BuilderArrayCopy>(true)) Object.DestroyImmediate(c);
                foreach (var a in r.GetComponentsInChildren<BuilderArray>(true)) Object.DestroyImmediate(a);
            }
            // inside and outside, for an exterior-only bake and the LODs (worked out while the parts are still parts)
            var interior = opt.exteriorOnly || opt.generateLods ? InteriorOps.Interior(parts) : null;
            List<GameObject> stripWalls = null;
            Dictionary<BuildingLevel, InteriorOps.Indoors> indoors = null;
            Dictionary<GameObject, int> dropAt = null; // the LOD a part's renderers leave at: 1 details, 2 inside and railings, 3 never
            if (opt.generateLods && opt.combine == CombineMode.None)
            {
                dropAt = new Dictionary<GameObject, int>();
                foreach (var p in parts)
                {
                    int d = p is BuilderMoulding || p is BuilderRug ? 1 : interior.Contains(p) || p is BuilderRailing ? 2 : 3;
                    dropAt[p.gameObject] = dropAt.TryGetValue(p.gameObject, out int had) ? Mathf.Min(had, d) : d;
                }
            }
            if (opt.exteriorOnly)
            {
                foreach (var p in interior)
                {
                    if (p == null) continue;
                    if (opt.keepInteriorColliders)
                        foreach (var r in p.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(r);
                    else Object.DestroyImmediate(p.gameObject);
                }
                report.interiorParts = interior.Count;
                parts.RemoveAll(p => p == null);
                stripWalls = parts.OfType<BuilderWall>().Where(w => !Overridden(w)).Select(w => w.gameObject).ToList();
                indoors = InteriorOps.Prepare(stripWalls);
                // nothing inside to light or to look through
                foreach (var r in roots.Where(r => r != null))
                    foreach (var c in r.GetComponentsInChildren<ReflectionProbe>(true).Cast<Component>().Concat(r.GetComponentsInChildren<OcclusionPortal>(true)).ToList())
                        if (c != null) Object.DestroyImmediate(c.GetComponents<Component>().Length <= 2 ? (Object)c.gameObject : c);
            }
            // rooms are found from the walls, which the bake removes: find them first
            Dictionary<BuildingLevel, List<List<Vector2>>> rooms = null;
            HashSet<GameObject> walls = null;
            if (opt.combine == CombineMode.ByRoom)
            {
                rooms = parts.Select(p => p.GetComponentInParent<BuildingLevel>()).Where(l => l != null).Distinct().ToDictionary(l => l, RoomOps.FindRooms);
                walls = new HashSet<GameObject>(parts.OfType<BuilderWall>().Select(w => w.gameObject));
            }
            step.Dispose();
            var baked = new List<GameObject>();
            var thin = new HashSet<GameObject>();
            // opening models first: they depend on their openings, which go with their walls
            parts.Sort((a, b) => (b is BuilderOpeningModel ? 1 : 0).CompareTo(a is BuilderOpeningModel ? 1 : 0));
            step = new BuilderSystem.Timed("bake: parts made plain");
            foreach (var p in parts)
            {
                var opening = new BuilderSystem.Timed("bake: parts: openings and holes removed");
                if (p is BuilderWall w)
                    foreach (var o in w.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.Wall == w) RemoveAndTidy(o);
                if (p is BuilderCutTarget cutTarget)
                    foreach (var o in cutTarget.GetComponentsInChildren<BuilderOpening>(true))
                        if (o.CutTarget == cutTarget && o.GetComponent<BuilderOpeningModel>() == null) RemoveAndTidy(o);
                if (p is BuilderFloor fl)
                    foreach (var fh in fl.GetComponentsInChildren<BuilderFloorHole>(true))
                        if (fh.Floor == fl) RemoveAndTidy(fh);
                opening.Dispose();
                var copying = new BuilderSystem.Timed("bake: parts: meshes copied");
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
                if (p is BuilderRailing || p is BuilderOpeningModel || p is BuilderRoofWindow) thin.Add(p.gameObject);
                baked.Add(p.gameObject);
                copying.Dispose();
                using (new BuilderSystem.Timed("bake: parts: component removed")) Object.DestroyImmediate(p);
            }
            step.Dispose();
            report.parts = parts.Count;
            step = new BuilderSystem.Timed("bake: cutters");
            // the cutters under the baked roots have done their work (their cuts are in the baked meshes),
            // unless they still cut a part that was not baked
            foreach (var r in roots.Where(r => r != null))
                foreach (var c in r.GetComponentsInChildren<BuilderBooleanCutter>(true))
                    if (c != null && !CutsUnbaked(c)) Object.DestroyImmediate(c.gameObject);

            step.Dispose();
            step = new BuilderSystem.Timed("bake: interior faces stripped");
            if (stripWalls != null)
            {
                // a mesh collider keeps the faces when asked to: it gets a mesh of its own first
                if (opt.keepInteriorColliders)
                    foreach (var go in stripWalls.Where(g => g != null))
                        if (go.TryGetComponent<MeshCollider>(out var mc) && go.TryGetComponent<MeshFilter>(out var f) && mc.sharedMesh == f.sharedMesh)
                            mc.sharedMesh = Object.Instantiate(f.sharedMesh);
                report.interiorFaces = InteriorOps.StripFaces(stripWalls, indoors);
            }
            step.Dispose();
            using (new BuilderSystem.Timed("bake: hidden faces removed"))
                if (opt.removeHiddenFaces) report.hiddenFaces = HiddenFaces.Remove(baked.Where(g => g != null && g.activeInHierarchy).ToList()); // what is switched off hides nothing
            var results = new List<GameObject>(baked);
            using (new BuilderSystem.Timed("bake: combined or meshes shared"))
            {
                if (opt.combine != CombineMode.None) results = BakeCombine.Combine(baked.Where(g => g != null).ToList(), opt.combine, rooms, walls);
                else if (opt.shareMeshes) report.sharedMeshes = ShareMeshes(baked);
            }
            step = new BuilderSystem.Timed("bake: LODs, static flags, scenes marked");

            if (dropAt != null)
                foreach (var building in roots.Where(r => r != null).Select(r => r.GetComponent<Building>()).Where(x => x != null))
                {
                    var renderers = building.GetComponentsInChildren<MeshRenderer>(true);
                    int DropAt(Renderer r)
                    {
                        for (var t = r.transform; t != null; t = t.parent)
                            if (dropAt.TryGetValue(t.gameObject, out int d)) return d;
                        return 3;
                    }
                    Renderer[] Shown(int lod) => renderers.Where(r => DropAt(r) > lod).ToArray<Renderer>();
                    if (!building.TryGetComponent<LODGroup>(out var lods)) lods = Undo.AddComponent<LODGroup>(building.gameObject);
                    lods.SetLODs(new[] { new LOD(0.35f, Shown(0)), new LOD(0.12f, Shown(1)), new LOD(0.02f, Shown(2)) });
                    lods.RecalculateBounds();
                    report.lodGroups++;
                }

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

            step.Dispose();
            using (new BuilderSystem.Timed("bake: assets saved"))
                if (opt.saveAssets) report.assets = SaveAssets(results.Where(g => g != null), opt.assetFolder);
            using (new BuilderSystem.Timed("bake: undo steps collapsed"))
            {
                Undo.SetCurrentGroupName("Bake");
                Undo.CollapseUndoOperations(group);
            }
            return report;
        }

        /// <summary>
        /// Removes the component, and its object too if nothing else is left on it (an opening without a model). Only within a
        /// hierarchy whose whole state is already on the undo step (see the bake).
        /// </summary>
        internal static void RemoveAndTidy(Component c)
        {
            var go = c.gameObject;
            Object.DestroyImmediate(c);
            if (go != null && go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1) Object.DestroyImmediate(go);
        }


        // ------------------------------------------------------------------ assets

        /// <summary>Saves every scene-only mesh used by the objects as an asset. Returns how many were saved.</summary>
        /// <summary>Whether the object draws any transparent material (queued after the opaque geometry).</summary>
        internal static bool SeeThrough(GameObject go) =>
            go.TryGetComponent<MeshRenderer>(out var r) && r.sharedMaterials.Any(m => m != null && m.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast);

        /// <summary>
        /// Gives baked objects (and their leaves and collider pieces) whose meshes are the same one mesh: a row of windows
        /// keeps one window mesh. Only the bake's own meshes are shared. Returns how many meshes are no longer used.
        /// </summary>
        internal static int ShareMeshes(IEnumerable<GameObject> objects)
        {
            var first = new Dictionary<Hash128, Mesh>();
            var to = new Dictionary<Mesh, Mesh>();
            Mesh Shared(Mesh m)
            {
                if (m == null || !m.isReadable || EditorUtility.IsPersistent(m) || !m.name.StartsWith("Baked ")) return m;
                if (to.TryGetValue(m, out var s)) return s;
                var key = Hash(m);
                if (!first.TryGetValue(key, out s)) first[key] = s = m;
                return to[m] = s;
            }
            foreach (var go in objects.Where(g => g != null))
            {
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) mf.sharedMesh = Shared(mf.sharedMesh);
                foreach (var mc in go.GetComponentsInChildren<MeshCollider>(true)) mc.sharedMesh = Shared(mc.sharedMesh);
            }
            return to.Count(kv => kv.Key != kv.Value);
        }

        /// <summary>Everything a mesh draws with: points, normals, tangents, colours, UVs and triangles.</summary>
        static Hash128 Hash(Mesh m)
        {
            var h = new Hash128();
            h.Append(m.vertices);
            h.Append(m.normals);
            h.Append(m.tangents);
            h.Append(m.colors32);
            var uv = new List<Vector4>();
            for (int c = 0; c < 4; c++)
            {
                m.GetUVs(c, uv);
                h.Append(uv.ToArray());
            }
            h.Append(m.subMeshCount);
            for (int s = 0; s < m.subMeshCount; s++) h.Append(m.GetTriangles(s));
            return h;
        }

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

        public static void Open() => GetWindow<BakeWindow>(true, "Basic Builder Bake").minSize = new Vector2(560, 560);

        internal static BakeOptions Load() => new BakeOptions
        {
            saveAssets = EditorPrefs.GetBool(P + "SaveAssets", false),
            assetFolder = EditorPrefs.GetString(P + "Folder", "Assets/BasicBuilderBaked"),
            markStatic = EditorPrefs.GetBool(P + "Static", true),
            combine = (CombineMode)EditorPrefs.GetInt(P + "Combine", 0),
            removeHiddenFaces = EditorPrefs.GetBool(P + "Hidden", true),
            shareMeshes = EditorPrefs.GetBool(P + "Share", true),
            exteriorOnly = EditorPrefs.GetBool(P + "Exterior", false),
            keepInteriorColliders = EditorPrefs.GetBool(P + "InsideColliders", false),
            generateLods = EditorPrefs.GetBool(P + "Lods", false),
            uv2 = (BakeUv2)EditorPrefs.GetInt(P + "Uv2", (int)BakeUv2.Auto),
            colliders = (BakeColliders)EditorPrefs.GetInt(P + "Colliders", (int)BakeColliders.Preserve),
            includeFurniture = EditorPrefs.GetBool(P + "Furniture", true),
            furnitureMode = (FurnitureBake)EditorPrefs.GetInt(P + "FurnitureMode", (int)FurnitureBake.SharedModels),
            permanentFurnitureColliders = EditorPrefs.GetBool(P + "FurnitureColliders", false),
        };

        static void Store(BakeOptions o)
        {
            EditorPrefs.SetBool(P + "SaveAssets", o.saveAssets);
            EditorPrefs.SetString(P + "Folder", o.assetFolder);
            EditorPrefs.SetBool(P + "Static", o.markStatic);
            EditorPrefs.SetBool(P + "Hidden", o.removeHiddenFaces);
            EditorPrefs.SetBool(P + "Share", o.shareMeshes);
            EditorPrefs.SetBool(P + "Exterior", o.exteriorOnly);
            EditorPrefs.SetBool(P + "InsideColliders", o.keepInteriorColliders);
            EditorPrefs.SetBool(P + "Lods", o.generateLods);
            EditorPrefs.SetInt(P + "Combine", (int)o.combine);
            EditorPrefs.SetInt(P + "Uv2", (int)o.uv2);
            EditorPrefs.SetInt(P + "Colliders", (int)o.colliders);
            EditorPrefs.SetBool(P + "Furniture", o.includeFurniture);
            EditorPrefs.SetInt(P + "FurnitureMode", (int)o.furnitureMode);
            EditorPrefs.SetBool(P + "FurnitureColliders", o.permanentFurnitureColliders);
        }

        void OnSelectionChange() => Repaint();

        bool wholeBuilding;
        Vector2 scroll;
        static GUIStyle card, cardTitle, big;
        // what the summary was worked out for: worked out again when the meshes, the target or the merge change
        (int revision, string target, CombineMode combine) summaryKey;
        string[,] summary;
        string checks;

        static readonly (CombineMode mode, string icon, string label, string tip)[] Modes =
        {
            (CombineMode.None, "combine none", "Separate", "Every part stays its own object: easiest to change by hand later."),
            (CombineMode.ByMaterial, "combine material", "By Material", "One object per material and building: the fewest draw calls."),
            (CombineMode.ByLevel, "combine level", "By Level", "One object per level, a submesh per material: a floor can be hidden or swapped."),
            (CombineMode.ByRoom, "combine room", "By Room", "One object per room and one for the level's walls: good for occlusion culling."),
        };

        void OnGUI()
        {
            var o = Load();
            card ??= new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(10, 10, 8, 8), margin = new RectOffset(8, 8, 4, 4) };
            cardTitle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            big ??= new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold, fixedHeight = 38f };
            var b = LevelOps.FindBuilding();
            var selection = Selection.gameObjects;
            int selected = BakeOps.Collect(selection).Count;
            int inBuilding = b != null ? BakeOps.Collect(new[] { b.gameObject }).Count : 0;
            if (selected == 0) wholeBuilding = true;
            var roots = wholeBuilding && b != null ? new[] { b.gameObject } : selection;
            scroll = EditorGUILayout.BeginScrollView(scroll);

            InspectorUI.Header("Bake", "Parts keep their meshes and lose their Basic Builder settings. Ctrl+Z undoes it; a backup is kept.", null, "Bake");

            // what is baked
            using (new EditorGUILayout.VerticalScope(card))
            {
                GUILayout.Label("What", cardTitle);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(selected == 0))
                        if (GUILayout.Toggle(!wholeBuilding, $"The selection ({selected} parts)", EditorStyles.miniButtonLeft, GUILayout.Height(24f))) wholeBuilding = false;
                    using (new EditorGUI.DisabledScope(inBuilding == 0))
                        if (GUILayout.Toggle(wholeBuilding, b != null ? $"{b.name} ({inBuilding} parts)" : "No building", EditorStyles.miniButtonRight, GUILayout.Height(24f))) wholeBuilding = true;
                }
            }

            // how it is merged: four cards with a picture each
            using (new EditorGUILayout.VerticalScope(card))
            {
                GUILayout.Label("Merge", cardTitle);
                using (new EditorGUILayout.HorizontalScope())
                    foreach (var m in Modes)
                    {
                        bool on = o.combine == m.mode;
                        var r = GUILayoutUtility.GetRect(new GUIContent(m.label), EditorStyles.miniButton, GUILayout.Height(70f), GUILayout.MinWidth(90f));
                        if (GUI.Toggle(r, on, new GUIContent("", m.tip), EditorStyles.miniButton) && !on) o.combine = m.mode;
                        var tex = ToolIcons.Get(m.icon);
                        if (tex != null) GUI.DrawTexture(new Rect(r.center.x - 16f, r.y + 8f, 32f, 32f), tex, ScaleMode.ScaleToFit, true, 0f, on ? InspectorUI.Accent : Color.white, 0f, 0f);
                        GUI.Label(new Rect(r.x, r.yMax - 22f, r.width, 18f), m.label, EditorStyles.centeredGreyMiniLabel);
                    }
                GUILayout.Label(Modes.First(m => m.mode == o.combine).tip, EditorStyles.wordWrappedMiniLabel);
            }

            // the rest
            using (new EditorGUILayout.VerticalScope(card))
            {
                GUILayout.Label("Options", cardTitle);
                o.markStatic = Option("Mark Static", "Batching, lightmaps, occlusion culling and reflection probes.", o.markStatic);
                o.removeHiddenFaces = Option("Remove Hidden Faces", "Drop faces pressed against another part (a wall's bottom on a floor, ends in a joint): fewer triangles, nothing visible changes.", o.removeHiddenFaces);
                o.exteriorOnly = Option("Exterior Only", "Leave out what is never seen from outside: inside walls and their doors, inside stairs, railings and rugs, reflection probes and portals (3.0: inner walls with their openings and mouldings, the stairs, railings, columns and rugs inside the outer walls). Floors stay (seen through windows). A Bake Scope component overrides it per object (2.x).", o.exteriorOnly);
                if (o.exteriorOnly)
                    o.keepInteriorColliders = Option("   Keep Inside Colliders", "The inside parts keep their colliders (for players who still bump into them); only what is drawn goes.", o.keepInteriorColliders);
                using (new EditorGUI.DisabledScope(o.combine != CombineMode.None))
                    o.generateLods = Option("Generate LODs", "Separate only. 2.x, whole building: a LODGroup on the building. LOD1 without mouldings and rugs, LOD2 the outside alone (no inside, no railings); no new meshes, colliders stay. 3.0: a LODGroup on each baked building with the editor's lighter levels (LOD1 its outer walls with flat window panes and its roofs, LOD2 its outline), saved with it.", o.generateLods);
                using (new EditorGUI.DisabledScope(o.combine != CombineMode.None))
                    o.shareMeshes = Option("Share Identical Meshes", "Separate only: parts with the same mesh (a row of windows, the doors' leaves) use one mesh: less memory, fewer files.", o.shareMeshes);
                o.saveAssets = Option("Save Mesh Assets", "Needed for prefabs and to use the meshes in other scenes.", o.saveAssets);
                o.uv2 = (BakeUv2)EditorGUILayout.EnumPopup(new GUIContent("Lightmap UVs (3.0)", "Lightmap UVs made for baked 3.0 buildings. Auto: with Lightmap UVs on in the Project Settings, only for buildings that Contribute GI. Always: every drawn mesh. Disabled: none made. A mesh's own lightmap UVs are always kept."), o.uv2);
                o.colliders = (BakeColliders)EditorGUILayout.EnumPopup(new GUIContent("Colliders (3.0)", "The colliders of baked 3.0 buildings. Preserve: as they are. Merge Boxes: boxes that together are one box made that box (the same shape, fewer colliders). Static Mesh: one mesh collider of the walls, floors, roofs, stairs and railings (not the window and door models or mouldings) for the plain colliders; triggers, other layers and other physics materials stay as they are, and so do the Block Passage boxes. None: no colliders. Interactive doors keep their own in every mode."), o.colliders);
                o.includeFurniture = Option("Include Furniture (3.0)", "A 3.0 building's furniture baked with it: generated furniture as meshes (with its colliders), prefab furniture as prefab instances. Exterior Only leaves out the furniture in rooms.", o.includeFurniture);
                if (o.includeFurniture)
                {
                    o.furnitureMode = (FurnitureBake)EditorGUILayout.EnumPopup(new GUIContent("Furniture (3.0)", "Shared Models: a renderer a piece, every piece of a model on one mesh asset (the default; big towns). Combined: a building's pieces one mesh a material (small scenes). Exclude Furniture: none baked."), o.furnitureMode);
                    o.permanentFurnitureColliders = EditorGUILayout.Toggle(new GUIContent("Permanent Furniture Colliders", "Off: the generated furniture's colliders are made in a player from a pool when a player (tagged Player), the main camera or BuildingFurnitureColliders.Actors comes within 60 m, and put back past 75 m. On: all made and kept. Prefab furniture keeps its own colliders either way."), o.permanentFurnitureColliders);
                }
                if (o.saveAssets) o.assetFolder = EditorGUILayout.TextField(new GUIContent("Folder", "The project folder the meshes are saved to."), o.assetFolder);
            }
            Store(o);

            // now and after
            using (new EditorGUILayout.VerticalScope(card))
            {
                GUILayout.Label("Before and after", cardTitle);
                Summarise(roots, o);
                if (summary != null)
                    for (int row = 0; row < summary.GetLength(0); row++)
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            var style = row == 0 ? EditorStyles.miniBoldLabel : EditorStyles.label;
                            GUILayout.Label(summary[row, 0], style, GUILayout.Width(110f));
                            GUILayout.Label(summary[row, 1], style, GUILayout.Width(90f));
                            GUILayout.Label(summary[row, 2], style, GUILayout.Width(90f));
                        }
                if (checks != null) EditorGUILayout.HelpBox(checks, checks.StartsWith("No") ? MessageType.Info : MessageType.Warning);
            }

            GUILayout.Space(6f);
            using (new EditorGUI.DisabledScope(roots.Length == 0 || BakeOps.Collect(roots).Count == 0))
            {
                var c = GUI.backgroundColor;
                GUI.backgroundColor = new Color(1f, 0.62f, 0.3f);
                if (GUILayout.Button(wholeBuilding && b != null ? $"Bake {b.name}" : "Bake The Selection", big)) Run(roots, o);
                GUI.backgroundColor = c;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Ctrl+Z undoes a bake; a backup of the building is saved first.", EditorStyles.miniLabel);
                if (GUILayout.Button("History", EditorStyles.miniButton, GUILayout.Width(70f))) HistoryWindow.Open();
            }
            EditorGUILayout.EndScrollView();
        }

        static bool Option(string label, string tip, bool value)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                value = EditorGUILayout.ToggleLeft(new GUIContent(label, tip), value, EditorStyles.boldLabel, GUILayout.Width(170f));
                GUILayout.Label(tip, EditorStyles.wordWrappedMiniLabel);
            }
            return value;
        }

        /// <summary>The counts now and (estimated) after the bake, and the mesh checks' verdict.</summary>
        void Summarise(GameObject[] roots, BakeOptions o)
        {
            string target = string.Join(",", roots.Where(r => r != null).Select(r => Ids.Of(r))) + (o.exteriorOnly ? "/exterior" : "");
            var key = (BuilderSystem.Revision, target, o.combine);
            if (summary != null && key == summaryKey) return;
            summaryKey = key;
            var parts = BakeOps.Collect(roots);
            var now = MeshStats.Of(parts, out int objects);
            var kept = o.exteriorOnly ? parts.Except(InteriorOps.Interior(parts)).ToList() : parts;
            int keptObjects = objects;
            var keptStats = o.exteriorOnly ? MeshStats.Of(kept, out keptObjects) : now;
            int after = BakeOps.EstimateObjects(kept, o.combine, keptObjects);
            string tris = o.removeHiddenFaces ? $"~{now.tris:N0}" : $"{now.tris:N0}";
            summary = new[,]
            {
                { "", "Now", "After" },
                { "Objects", $"{objects:N0}", $"{after:N0}" },
                { "Triangles", $"{now.tris:N0}", o.removeHiddenFaces ? $"under {keptStats.tris:N0}" : $"{keptStats.tris:N0}" },
                { "Materials", $"{now.materials}", $"{now.materials}" },
                { "Colliders", $"{now.colliders:N0}", $"{(o.exteriorOnly && !o.keepInteriorColliders ? keptStats.colliders : now.colliders):N0}" },
            };
            var issues = BakeChecks.Run(parts);
            checks = issues.Count == 0 ? "No mesh problems: ready to bake." : $"{issues.Count} mesh problem(s): see Tools > Basic Builder > Problems.";
        }

        void Run(GameObject[] roots, BakeOptions o)
        {
            if (!BakeOps.PassesChecks(BakeOps.Collect(roots)) ||
                !BakeOps.Confirm(roots, "Bake now? Ctrl+Z undoes it, and a backup of the building is kept.")) return;
            if (!wholeBuilding) o.generateLods = false; // 2.x: LODs for a whole building only (the toggle is the 3.0 bakes' too)
            var r = BakeOps.Bake(roots, o);
            string done = $"Baked {r.parts} part(s)" + (r.interiorParts > 0 || r.interiorFaces > 0 ? $", {r.interiorParts} inside part(s) and {r.interiorFaces} inside face(s) left out" : "") +
                          (r.lodGroups > 0 ? $", {r.lodGroups} LOD group(s)" : "") + (r.sharedMeshes > 0 ? $", {r.sharedMeshes} identical mesh(es) shared" : "") +
                          (r.assets > 0 ? $", saved {r.assets} mesh asset(s) in {o.assetFolder}." : ".");
            Debug.Log("[Basic Builder] " + done);
            ShowNotification(new GUIContent(done));
        }
    }
}
