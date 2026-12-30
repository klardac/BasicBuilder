using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A4.4: 3.0 buildings outside the editor's own meshes.
    /// <list type="bullet">
    /// <item>Player build: each scene's copy gets its buildings' meshes (and collider meshes) in it, one per distinct mesh, with
    /// lightmap UVs where the building takes part in baked lighting. The open scene does not change.</item>
    /// <item>Bake: a building becomes a plain object with its mesh saved as an asset (lightmap UVs in it) and its colliders;
    /// the building is switched off, and its anchored objects go to the baked one. One Undo step brings it all back.</item>
    /// </list>
    /// The editor keeps no mesh anywhere else: with the Library deleted, a scene's buildings are made again from their plans.
    /// </summary>
    /// <summary>M8.2: a bake next to the building (it stays as it is) or in its place (backed up first).</summary>
    internal enum BakeMode { Copy, InPlace }

    internal sealed class PlanBake : IProcessSceneWithReport
    {
        public const string Folder = "Assets/BasicBuilderBaked";

        public int callbackOrder => 10;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return; // play mode: the open scene has its meshes
            Prepare(scene);
        }

        /// <summary>The scene's buildings with meshes it keeps (saved with it); returns how many buildings.</summary>
        internal static int Prepare(Scene scene)
        {
            var copies = new Dictionary<Mesh, Mesh>();
            Mesh Copy(Mesh m)
            {
                if (m == null || EditorUtility.IsPersistent(m)) return m;
                if (!copies.TryGetValue(m, out var c))
                {
                    c = Object.Instantiate(m);
                    c.name = m.name;
                    c.hideFlags = HideFlags.None;
                    copies[m] = c;
                }
                return c;
            }
            int n = 0;
            // M8.3: whole, roofs hidden for editing too (the scene's copy keeps these meshes; the editor's are made again on its next edit)
            bool hid = PlanMeshes.HideRoofs;
            var iso = PlanMeshes.IsolatedBuilding; // M10.5a: every level too
            PlanMeshes.HideRoofs = false;
            PlanMeshes.IsolatedBuilding = null;
            try
            {
            foreach (var root in scene.GetRootGameObjects())
                foreach (var d in root.GetComponentsInChildren<BuildingData>(true))
                {
                    if (!d.Usable) continue;
                    PlanMeshes.Build(d);
                    var mf = d.GetComponent<MeshFilter>();
                    mf.sharedMesh = Copy(mf.sharedMesh);
                    var holder = d.transform.Find(PlanColliders.HolderName);
                    if (holder != null) foreach (var mc in holder.GetComponentsInChildren<MeshCollider>(true)) mc.sharedMesh = Copy(mc.sharedMesh);
                    // the Interactive doors' leaves (M4.5): their shared meshes kept with the scene
                    var doors = d.transform.Find(PlanDoors.Holder);
                    if (doors != null) foreach (var lf in doors.GetComponentsInChildren<MeshFilter>(true)) lf.sharedMesh = Copy(lf.sharedMesh);
                    n++;
                }
            }
            finally { PlanMeshes.HideRoofs = hid; PlanMeshes.IsolatedBuilding = iso; }
            return n;
        }

        /// <summary>
        /// Bakes <paramref name="d"/> (see <see cref="Bake(IList{BuildingData}, BakeMode, string)"/>); the baked object, or null
        /// when the building cannot be read (or, in place, backed up).
        /// </summary>
        internal static GameObject Bake(BuildingData d, string folder = Folder, BakeMode mode = BakeMode.Copy)
        {
            var r = Bake(new[] { d }, mode, folder);
            return r.Count > 0 ? r[0] : null;
        }

        /// <summary>
        /// M8.2: buildings as plain objects, one Undo step: each its mesh saved as an asset (with lightmap UVs), its colliders,
        /// its array cells and its Interactive doors (their leaves turning in a Player with no Basic Builder editor code), the
        /// objects anchored to it; the buildings' meshes they share shared by the baked ones too (one asset). As Copy (the
        /// default): next to the building, which stays as it is, the anchored objects copied. In Place: the buildings backed
        /// up first (none baked when that fails), each then made its baked object, the anchored objects with it.
        /// </summary>
        internal static List<GameObject> Bake(IList<BuildingData> buildings, BakeMode mode, string folder = Folder) => Bake(buildings, mode, Options, folder);

        /// <summary>M9.5: the Bake window's saved choices (or, set by the tests, choices of their own, so a machine's settings change no test).</summary>
        internal static BakeOptions Options => Override ?? BakeWindow.Load();
        internal static BakeOptions Override;

        /// <summary>
        /// As above, with the lightmap UVs made as <paramref name="uv2"/> says (M9.4b) and the colliders as
        /// <paramref name="colliders"/> says (M9.5; the Bake window's choices above). Without <paramref name="undo"/> (a scene
        /// of its own, <see cref="BakeToNewScene"/>): nothing recorded or backed up, and no Undo budget.
        /// </summary>
        internal static List<GameObject> Bake(IList<BuildingData> buildings, BakeMode mode, BakeUv2 uv2, string folder = Folder, BakeColliders colliders = BakeColliders.Preserve, bool undo = true) =>
            Bake(buildings, mode, new BakeOptions { uv2 = uv2, colliders = colliders }, folder, undo);

        /// <summary>
        /// As above, with every 3.0 choice of the Bake window (M9.5): lightmap UVs, colliders, Combine, Exterior Only and Generate
        /// LODs (see <see cref="PlanMeshes.BakeMeshes"/>). Other folder and Mark Static choices are the 2.x bake's.
        /// </summary>
        internal static List<GameObject> Bake(IList<BuildingData> buildings, BakeMode mode, BakeOptions o, string folder = Folder, bool undo = true)
        {
            var list = new List<BuildingData>();
            foreach (var d in buildings) if (d != null && d.Usable && !list.Contains(d)) list.Add(d);
            var made = new List<GameObject>();
            if (list.Count == 0) return made;
            PlanMeshes.Whole(list, () => made = Baked(list, mode, o, folder, undo)); // M8.3: roofs hidden for editing baked too
            return made;
        }

        /// <summary>
        /// M9.5: a copy of <paramref name="source"/> as it is now (saved or not) at <paramref name="path"/>, its 3.0 buildings
        /// baked in place there (the Bake window's lightmap UV and collider choices), saved. The open scene, its file and the
        /// Undo history do not change: the safe way to bake a whole town. How many were baked; -1 when the copy cannot be saved.
        /// </summary>
        internal static int BakeToNewScene(Scene source, string path, string folder = Folder)
        {
            if (!source.IsValid() || string.IsNullOrEmpty(path) || path == source.path || !EditorSceneManager.SaveScene(source, path, true)) return -1;
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var list = new List<BuildingData>();
                foreach (var root in scene.GetRootGameObjects()) list.AddRange(root.GetComponentsInChildren<BuildingData>(true));
                int n = Bake(list, BakeMode.InPlace, Options, folder, undo: false).Count;
                EditorSceneManager.SaveScene(scene);
                return n;
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        /// <summary>
        /// M9.4a: the most a bake may put in Unity's undo history, in components (<see cref="UndoCost"/>). Unity keeps a limited
        /// history and throws its oldest steps away to make room, the user's own first, and then cannot take the bake back
        /// whole either. Measured on generated houses (m94a-undo-*.md): 332k fitted, 399k did not, in one step or in groups.
        /// </summary>
        internal static int UndoBudget = 250000;

        /// <summary>M9.4a: what baking these buildings keeps in the undo history: their components, twice in place (the building
        /// destroyed and its baked object made).</summary>
        internal static int UndoCost(IEnumerable<BuildingData> buildings, BakeMode mode, BakeColliders colliders = BakeColliders.Preserve)
        {
            int n = 0, made = 0;
            foreach (var d in buildings)
            {
                if (d == null) continue;
                int all = d.GetComponentsInChildren<Component>(true).Length;
                // M9.5: the baked object's colliders as the mode makes them (Merge Boxes counted as before: at most as many)
                var holder = d.transform.Find(PlanColliders.HolderName);
                int kept = holder == null || colliders == BakeColliders.Preserve || colliders == BakeColliders.MergeBoxes ? all
                    : all - holder.GetComponentsInChildren<Component>(true).Length + (colliders == BakeColliders.StaticMesh ? 2 : 0);
                n += all; made += kept;
            }
            return mode == BakeMode.InPlace ? n + made : made;
        }

        /// <summary>M9.4b: whether the building's drawn meshes get lightmap UVs made.</summary>
        internal static bool Unwraps(BuildingData d, BakeUv2 uv2) =>
            uv2 == BakeUv2.Always || uv2 == BakeUv2.Auto && BuilderSettings.instance.lightmapUvs && PlanMeshes.Lightmapped(d);

        static List<GameObject> Baked(List<BuildingData> list, BakeMode mode, BakeOptions o, string folder, bool undo)
        {
            var uv2 = o.uv2;
            var colliders = o.colliders;
            var made = new List<GameObject>();
            list.RemoveAll(d => d.GetComponent<MeshFilter>().sharedMesh == null);
            if (list.Count == 0) return made;
            // M9.4a: never more than the undo history keeps (nothing changed, nothing backed up)
            int cost = undo ? UndoCost(list, mode, colliders) : 0;
            if (cost > UndoBudget)
            {
                string what = list.Count == 1 ? list[0].name : $"{list.Count} buildings";
                string instead = (mode == BakeMode.InPlace && UndoCost(list, BakeMode.Copy, colliders) <= UndoBudget ? "Bake them As Copy (the buildings stay as they are), or in smaller selections" : "Bake them in smaller selections") +
                                 ", or bake the whole scene to a new scene (Tools > Basic Builder 3 Alpha > Bake scene to a new scene; the open one and its Undo stay as they are).";
                BuilderToolRouter.Refuse($"Baking {what}{(mode == BakeMode.InPlace ? " in place" : "")} is too big for one Undo ({cost:N0} parts to keep, at most {UndoBudget:N0}): Unity would throw away undo history, yours too, and could not take the bake back whole. Nothing was changed. {instead}");
                return made;
            }
            // M8.1: in place, backed up first (listed in the History); no bake without its backup
            if (undo && mode == BakeMode.InPlace && !HistoryOps.Record("Bake", list.ConvertAll(d => d.gameObject).ToArray(), true))
            {
                BuilderToolRouter.Refuse(list.Count == 1 ? $"{list[0].name} could not be backed up, so it was not baked." : "The buildings could not be backed up, so none was baked.");
                return made;
            }
            if (undo) Undo.IncrementCurrentGroup();
            const string label = "Bake Building";
            Directory.CreateDirectory(folder);
            // the meshes the editor made, saved once each: in the first asset that needs them
            var saved = new Dictionary<(Mesh, bool), Mesh>(); // by mesh and whether it is unwrapped (two buildings may differ)
            // M9.6: what the Bake window's choices make, once for the buildings sharing a mesh and materials (identical
            // buildings share their baked meshes, as a plain bake's do)
            var partsFor = new Dictionary<(Mesh, bool, string), List<(string name, Mesh mesh, Material[] mats)>>();
            var lodsFor = new Dictionary<(Mesh, bool, string, int), (Mesh mesh, Material[] mats)>();
            var colliderFor = new Dictionary<Mesh, Mesh>();
            var furnitureFor = new Dictionary<string, List<(string name, Mesh mesh, Material[] mats)>>(); // M9.7: by what the furniture is
            var created = new HashSet<string>();
            // M9.7: a material the editor made (never saved: the LOD glass, the furniture's defaults) saved once, beside the meshes
            var keptMaterials = new Dictionary<Material, Material>();
            Material[] Kept(Material[] mats)
            {
                var r = new Material[mats.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || EditorUtility.IsPersistent(m) || (m.hideFlags & HideFlags.DontSave) == 0) { r[i] = m; continue; }
                    if (!keptMaterials.TryGetValue(m, out var k))
                    {
                        k = new Material(m) { name = m.name.Replace("Basic Builder 3 • ", ""), hideFlags = HideFlags.None, enableInstancing = true }; // M9.9: shared models drawn instanced
                        AssetDatabase.CreateAsset(k, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Safe(k.name)}.mat"));
                        keptMaterials[m] = k;
                    }
                    r[i] = k;
                }
                return r;
            }
            Mesh Save(Mesh m, string path, bool lightmap)
            {
                if (m == null || EditorUtility.IsPersistent(m)) return m;
                if (saved.TryGetValue((m, lightmap), out var s)) return s;
                s = Object.Instantiate(m);
                s.name = m.name.Replace("Basic Builder 3 • ", "");
                s.hideFlags = HideFlags.None;
                if (lightmap && (s.uv2 == null || s.uv2.Length == 0)) LightmapUvs.UnwrapCached(s); // M9.4b: from the Library's cache when it was unwrapped before
                if (created.Add(path)) AssetDatabase.CreateAsset(s, path);
                else AssetDatabase.AddObjectToAsset(s, path);
                saved[(m, lightmap)] = s;
                return s;
            }
            try
            {
                foreach (var d in list)
                {
                    string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Safe(d.name)}.asset");
                    bool unwrap = Unwraps(d, uv2);
                    var source = d.GetComponent<MeshFilter>().sharedMesh;
                    var go = new GameObject(mode == BakeMode.InPlace ? d.name : d.name + " (baked)") { layer = d.gameObject.layer, tag = d.gameObject.tag };
                    go.transform.SetParent(d.transform.parent, false);
                    go.transform.SetPositionAndRotation(d.transform.position, d.transform.rotation);
                    go.transform.localScale = d.transform.localScale;
                    go.transform.SetSiblingIndex(d.transform.GetSiblingIndex() + 1);
                    GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(d.gameObject));
                    if (d.gameObject.scene != go.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, d.gameObject.scene);
                    var from = d.GetComponent<MeshRenderer>();
                    MeshRenderer Drawn(GameObject on, Mesh mesh, Material[] mats)
                    {
                        on.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var r = on.AddComponent<MeshRenderer>();
                        r.sharedMaterials = Kept(mats);
                        r.shadowCastingMode = from.shadowCastingMode;
                        r.receiveShadows = from.receiveShadows;
                        return r;
                    }
                    GameObject Child(string name)
                    {
                        var c = new GameObject(name) { layer = go.layer, tag = go.tag };
                        c.transform.SetParent(go.transform, false);
                        GameObjectUtility.SetStaticEditorFlags(c, GameObjectUtility.GetStaticEditorFlags(go));
                        return c;
                    }
                    // M9.5: the Bake window's Combine and Exterior Only make the building's meshes again (M9.6: once for identical buildings)
                    MeshRenderer lod0 = null;
                    if (o.combine == CombineMode.None && !o.exteriorOnly) lod0 = Drawn(go, Save(source, path, unwrap), from.sharedMaterials);
                    else
                    {
                        if (!partsFor.TryGetValue((source, unwrap, Key(from)), out var parts))
                        {
                            parts = new List<(string name, Mesh mesh, Material[] mats)>();
                            foreach (var (name, mesh, mats) in PlanMeshes.BakeMeshes(d, o.combine, o.exteriorOnly, false) ?? parts)
                            {
                                parts.Add((name, Save(mesh, path, unwrap), mats));
                                Object.DestroyImmediate(mesh);
                            }
                            partsFor[(source, unwrap, Key(from))] = parts;
                        }
                        foreach (var (name, mesh, mats) in parts)
                            if (o.combine == CombineMode.None) lod0 = Drawn(go, mesh, mats);
                            else Drawn(Child(name), mesh, mats);
                    }
                    // M9.5: Generate LODs (Separate only): the editor's lighter levels (PlanLod), saved with the bake
                    if (o.generateLods && lod0 != null)
                    {
                        var lods = new List<LOD> { new LOD(PlanLod.Lod1, new Renderer[] { lod0 }) };
                        for (int level = 1; level <= 2; level++)
                        {
                            if (!lodsFor.TryGetValue((source, unwrap, Key(from), level), out var lv))
                            {
                                var m = new Mesh { name = source.name + " (LOD" + level + ")" };
                                var mats = PlanMeshes.LodMesh(d, level, m);
                                lv = mats == null ? (null, null) : (Save(m, path, unwrap), mats);
                                Object.DestroyImmediate(m);
                                lodsFor[(source, unwrap, Key(from), level)] = lv;
                            }
                            if (lv.mesh == null) continue;
                            lods.Add(new LOD(level == 1 ? PlanLod.Lod2 : 0f, new Renderer[] { Drawn(Child("LOD" + level), lv.mesh, lv.mats) }));
                        }
                        if (lods.Count > 1)
                        {
                            for (int i = 0; i < lods.Count; i++) lods[i] = new LOD(i == lods.Count - 1 ? 0f : lods[i].screenRelativeTransitionHeight, lods[i].renderers);
                            var g = go.AddComponent<LODGroup>();
                            g.SetLODs(lods.ToArray());
                            g.RecalculateBounds();
                        }
                    }

                    // what the building made under it: colliders, array cells, Interactive doors (their meshes saved)
                    foreach (var name in new[] { PlanColliders.HolderName, PlanMeshes.ArraysHolder, PlanDoors.Holder })
                    {
                        var holder = d.transform.Find(name);
                        if (holder == null || name == PlanColliders.HolderName && colliders == BakeColliders.None) continue;
                        var copy = Object.Instantiate(holder.gameObject, go.transform);
                        copy.name = name;
                        copy.transform.localPosition = holder.localPosition;
                        copy.transform.localRotation = holder.localRotation;
                        copy.transform.localScale = holder.localScale;
                        foreach (var bc in copy.GetComponentsInChildren<BuildingColliders>(true)) Object.DestroyImmediate(bc);
                        foreach (var mc in copy.GetComponentsInChildren<MeshCollider>(true)) mc.sharedMesh = Save(mc.sharedMesh, path, false);
                        foreach (var mf in copy.GetComponentsInChildren<MeshFilter>(true)) mf.sharedMesh = Save(mf.sharedMesh, path, unwrap && name != PlanDoors.Holder);
                        if (name == PlanColliders.HolderName) Colliders(copy, colliders, d, () =>
                        {
                            if (colliderFor.TryGetValue(source, out var cm)) return cm;
                            var built = PlanMeshes.ColliderMesh(d);
                            cm = built != null ? Save(built, path, false) : null;
                            if (built != null) Object.DestroyImmediate(built);
                            return colliderFor[source] = cm;
                        });
                    }

                    // M9.7: its furniture: generated as meshes by material (once for the same furniture), prefabs as instances
                    if (o.includeFurniture && o.furnitureMode != FurnitureBake.ExcludeFurniture && d.Plan.furniture != null && d.Plan.furniture.Count > 0)
                        BakeFurniture(d, o, go, path, Child, Drawn, Save, furnitureFor);

                    // the objects anchored to it: copied (as their prefabs where they are instances) or, in place, moved
                    var anchors = d.transform.Find("Anchors");
                    if (anchors != null && mode == BakeMode.Copy)
                    {
                        var holder = new GameObject(anchors.name) { layer = anchors.gameObject.layer }.transform;
                        holder.SetParent(go.transform, false);
                        holder.localPosition = anchors.localPosition; holder.localRotation = anchors.localRotation; holder.localScale = anchors.localScale;
                        foreach (Transform child in anchors) Duplicate(child, holder);
                    }
                    // nothing of the editor's in it: anchors' links to the building, editor-only objects. All of it is new, so
                    // plain destroys (M9.4a: no undo records of their own; the bake's Undo takes the whole object away)
                    Strip(go, false);
                    if (undo) Undo.RegisterCreatedObjectUndo(go, label); // whole: its children are made with it again on Redo
                    if (anchors != null && mode == BakeMode.InPlace)
                    {
                        if (undo) Undo.SetTransformParent(anchors, go.transform, true, label); else anchors.SetParent(go.transform, true);
                        Strip(anchors.gameObject, undo); // the user's objects: their changes undone with the bake
                    }
                    if (mode == BakeMode.InPlace) { if (undo) Undo.DestroyObjectImmediate(d.gameObject); else Object.DestroyImmediate(d.gameObject); }
                    made.Add(go);
                }
            }
            finally { AssetDatabase.SaveAssets(); }
            if (undo)
            {
                Undo.SetCurrentGroupName(label);
                Undo.IncrementCurrentGroup();
            }
            return made;
        }

        // M9.5: the baked copy of the building's colliders (holder) as the mode says; Preserve leaves them as they are
        // the building's furniture under a Furniture child (By Room: one a room): the generated pieces as one mesh a group (a
        // submesh a material), their colliders, the prefabs as prefab instances; Exterior Only: none in a room
        static void BakeFurniture(BuildingData d, BakeOptions o, GameObject go, string path, System.Func<string, GameObject> child,
            System.Func<GameObject, Mesh, Material[], MeshRenderer> drawn, System.Func<Mesh, string, bool, Mesh> save,
            Dictionary<string, List<(string name, Mesh mesh, Material[] mats)>> made)
        {
            var p = d.Plan;
            var items = PlanFurnitureDraw.Items(d).FindAll(it => !o.exteriorOnly || it.f.room.IsNone && !InAnyRoom(p, it.f));
            if (items.Count == 0) return;
            var root = child("Furniture");
            var shown = new List<Renderer>();
            if (o.furnitureMode == FurnitureBake.SharedModels)
            {
                // M9.9: a renderer a piece, each model's mesh saved once for every building
                foreach (var it in items)
                {
                    if (it.mesh == null) continue;
                    var on = new GameObject(it.f.model.type.ToString()) { layer = go.layer };
                    on.transform.SetParent(root.transform, false);
                    on.transform.localPosition = it.local.GetColumn(3);
                    on.transform.localRotation = it.local.rotation;
                    GameObjectUtility.SetStaticEditorFlags(on, GameObjectUtility.GetStaticEditorFlags(go));
                    shown.Add(drawn(on, save(it.mesh, path, false), it.mats));
                }
            }
            else Combined(d, o, go, path, root, items, drawn, save, made, shown);
            // M9.8: gone at the house's LOD1 size, as in the editor (PlanFurnitureDraw.Shows): its own LOD group, the house's size
            if (shown.Count > 0 && d.GetComponent<MeshRenderer>() is MeshRenderer house)
            {
                var g = root.AddComponent<LODGroup>();
                g.SetLODs(new[] { new LOD(PlanLod.Lod1, shown.ToArray()) });
                var b = house.bounds;
                g.localReferencePoint = root.transform.InverseTransformPoint(b.center);
                g.size = b.size.magnitude;
            }
            // colliders (generated): made near the players from a pool (M9.9), or all kept; prefab instances, each where it stands
            var specs = new List<FurnitureColliderSpec>();
            foreach (var it in items)
            {
                if (it.f.source == FurnitureSource.Prefab)
                {
                    if (it.f.prefab == null) continue;
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(it.f.prefab, root.transform);
                    inst.transform.localPosition = it.local.GetColumn(3);
                    inst.transform.localRotation = it.local.rotation;
                    inst.transform.localScale = Vector3.one * it.f.scale;
                    continue;
                }
                if (it.f.collider == FurnitureCollider.None || it.f.collider == FurnitureCollider.Prefab) continue;
                if (!o.permanentFurnitureColliders)
                {
                    specs.Add(new FurnitureColliderSpec
                    {
                        position = it.local.GetColumn(3), rotation = it.local.rotation, center = it.bounds.center, size = it.bounds.size,
                        mesh = it.f.collider == FurnitureCollider.Mesh ? save(it.mesh, path, false) : null,
                    });
                    continue;
                }
                var c = new GameObject(it.f.model.type + " collider") { layer = go.layer };
                c.transform.SetParent(root.transform, false);
                c.transform.localPosition = it.local.GetColumn(3);
                c.transform.localRotation = it.local.rotation;
                if (it.f.collider == FurnitureCollider.Mesh) { var mc = c.AddComponent<MeshCollider>(); mc.sharedMesh = save(it.mesh, path, false); mc.convex = true; }
                else { var bc = c.AddComponent<BoxCollider>(); bc.center = it.bounds.center; bc.size = it.bounds.size; }
            }
            if (specs.Count > 0)
            {
                var pool = root.AddComponent<BuildingFurnitureColliders>();
                pool.colliders = specs;
                var hb = d.GetComponent<MeshRenderer>() is MeshRenderer hr ? hr.bounds : new Bounds(go.transform.position, Vector3.one);
                pool.area = new Bounds(root.transform.InverseTransformPoint(hb.center), hb.size);
            }
        }

        // the generated pieces as one mesh a group (By Room: a room), a submesh a material, shared by identical buildings
        static void Combined(BuildingData d, BakeOptions o, GameObject go, string path, GameObject root, List<PlanFurnitureDraw.Item> items,
            System.Func<GameObject, Mesh, Material[], MeshRenderer> drawn, System.Func<Mesh, string, bool, Mesh> save,
            Dictionary<string, List<(string name, Mesh mesh, Material[] mats)>> made, List<Renderer> shown)
        {
            var p = d.Plan;
            string Group(PlanFurniture f) => o.combine == CombineMode.ByRoom && p.rooms.Find(r => r.id == f.room) is PlanRoom room ? room.name : "";
            // the generated pieces: what they are (model, place, materials) names the meshes, shared by identical buildings
            var key = new System.Text.StringBuilder();
            foreach (var it in items)
                if (it.mesh != null)
                {
                    key.Append(it.mesh.GetInstanceID()).Append(Group(it.f)).Append(it.local.ToString("F3"));
                    foreach (var m in it.mats) key.Append(m != null ? m.GetInstanceID() : 0).Append(',');
                    key.Append(';');
                }
            if (!made.TryGetValue(key.ToString(), out var meshes))
            {
                meshes = new List<(string, Mesh, Material[])>();
                foreach (var group in items.FindAll(it => it.mesh != null).GroupBy(it => Group(it.f)))
                {
                    var byMaterial = new Dictionary<Material, List<CombineInstance>>();
                    foreach (var it in group)
                        for (int s = 0; s < it.mesh.subMeshCount; s++)
                        {
                            if (it.mesh.GetIndexCount(s) == 0) continue;
                            if (!byMaterial.TryGetValue(it.mats[s], out var list)) byMaterial[it.mats[s]] = list = new List<CombineInstance>();
                            list.Add(new CombineInstance { mesh = it.mesh, subMeshIndex = s, transform = it.local });
                        }
                    var parts = new List<CombineInstance>();
                    var mats = new List<Material>();
                    foreach (var kv in byMaterial)
                    {
                        var one = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                        one.CombineMeshes(kv.Value.ToArray(), true, true);
                        parts.Add(new CombineInstance { mesh = one, transform = Matrix4x4.identity });
                        mats.Add(kv.Key);
                    }
                    var mesh = new Mesh { name = "Basic Builder 3 • " + d.name + " furniture" + (group.Key.Length > 0 ? " " + group.Key : ""), indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    mesh.CombineMeshes(parts.ToArray(), false, false);
                    foreach (var c in parts) Object.DestroyImmediate(c.mesh);
                    meshes.Add((group.Key, save(mesh, path, false), mats.ToArray()));
                    Object.DestroyImmediate(mesh);
                }
                made[key.ToString()] = meshes;
            }
            foreach (var (name, mesh, mats) in meshes)
            {
                GameObject on;
                if (name.Length == 0) { on = new GameObject("Generated") { layer = go.layer }; on.transform.SetParent(root.transform, false); }
                else { on = new GameObject(name) { layer = go.layer }; on.transform.SetParent(root.transform, false); }
                GameObjectUtility.SetStaticEditorFlags(on, GameObjectUtility.GetStaticEditorFlags(go));
                shown.Add(drawn(on, mesh, mats));
            }
        }

        static bool InAnyRoom(BuildingPlan p, PlanFurniture f)
        {
            BuildingPlanOps.FurniturePlace(p, f, out var at, out _);
            foreach (var r in p.rooms)
            {
                if (r.level != f.level) continue;
                var poly = PlanGeometry.RoomOutline(p, r);
                bool inside = false;
                for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                {
                    Vector2 a = poly[i].position, b = poly[j].position;
                    if ((a.y > at.y) != (b.y > at.y) && at.x < (b.x - a.x) * (at.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                }
                if (inside) return true;
            }
            return false;
        }

        static string Key(Renderer r)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var m in r.sharedMaterials) sb.Append(m != null ? m.GetInstanceID() : 0).Append(',');
            return sb.ToString();
        }

        static void Colliders(GameObject holder, BakeColliders mode, BuildingData d, System.Func<Mesh> staticMesh)
        {
            if (mode == BakeColliders.MergeBoxes)
            {
                foreach (Transform group in holder.transform)
                {
                    var boxes = group.GetComponents<BoxCollider>();
                    if (boxes.Length < 2) continue;
                    var bounds = new List<Bounds>(boxes.Length);
                    foreach (var b in boxes) bounds.Add(new Bounds(b.center, b.size));
                    var merged = PlanColliders.Merge(bounds);
                    for (int i = 0; i < boxes.Length; i++)
                        if (i < merged.Count) { boxes[i].center = merged[i].center; boxes[i].size = merged[i].size; }
                        else Object.DestroyImmediate(boxes[i]);
                }
            }
            else if (mode == BakeColliders.StaticMesh)
            {
                // M9.6: only the plain colliders (solid, on the holder's layer, with the material most of them have) become one
                // mesh collider of that material; triggers, colliders on other layers or with other materials stay as they are,
                // and the Static doors' Block Passage boxes are put back (the mesh has no door leaves)
                var plain = new List<Collider>();
                var count = new Dictionary<PhysicsMaterial, int>();
                foreach (var c in holder.GetComponentsInChildren<Collider>(true))
                {
                    if (c.isTrigger || c.gameObject.layer != holder.layer) continue;
                    plain.Add(c);
                    var key = c.sharedMaterial;
                    count[key ?? Placeholder] = count.TryGetValue(key ?? Placeholder, out int n) ? n + 1 : 1;
                }
                if (plain.Count == 0) return; // nothing a mesh can stand for: as they are
                PhysicsMaterial most = null; int best = -1;
                foreach (var kv in count) if (kv.Value > best) { best = kv.Value; most = kv.Key == Placeholder ? null : kv.Key; }
                var built = staticMesh();
                if (built == null) return;
                foreach (var c in plain) if (c.sharedMaterial == most) Object.DestroyImmediate(c);
                for (int i = holder.transform.childCount - 1; i >= 0; i--)
                {
                    var child = holder.transform.GetChild(i).gameObject;
                    if (child.GetComponentsInChildren<Component>(true).Length == child.GetComponentsInChildren<Transform>(true).Length) Object.DestroyImmediate(child); // emptied
                }
                var mc = holder.AddComponent<MeshCollider>();
                mc.sharedMesh = built;
                mc.sharedMaterial = most;
                var blocks = PlanColliders.BlockBoxes(PlanArrays.Resolved(d));
                if (blocks.Count > 0)
                {
                    var bp = new GameObject("Block Passage") { layer = holder.layer };
                    bp.transform.SetParent(holder.transform, false);
                    foreach (var (centre, turn, size) in blocks)
                    {
                        var box = new GameObject("Door") { layer = holder.layer };
                        box.transform.SetParent(bp.transform, false);
                        box.transform.localRotation = turn;
                        var bc = box.AddComponent<BoxCollider>();
                        bc.center = Quaternion.Inverse(turn) * centre;
                        bc.size = size;
                        bc.sharedMaterial = most;
                    }
                }
            }
        }

        static PhysicsMaterial placeholder;
        static PhysicsMaterial Placeholder => placeholder != null ? placeholder : placeholder = new PhysicsMaterial("none") { hideFlags = HideFlags.HideAndDontSave };

        // the anchors' links to the building and the editor-only objects under root taken out; with undo records only for objects that were there before the bake
        static void Strip(GameObject root, bool recorded)
        {
            foreach (var a in root.GetComponentsInChildren<BuildingAnchor>(true))
                if (recorded) Undo.DestroyObjectImmediate(a); else Object.DestroyImmediate(a);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != null && t != root.transform && t.CompareTag("EditorOnly"))
                    if (recorded) Undo.DestroyObjectImmediate(t.gameObject); else Object.DestroyImmediate(t.gameObject);
        }

        // an anchored object copied under the baked one: an instance of its prefab (its changes kept) where it is one, else a copy
        static void Duplicate(Transform t, Transform under)
        {
            GameObject copy = null;
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject))
            {
                var asset = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if (asset != null)
                {
                    copy = (GameObject)PrefabUtility.InstantiatePrefab(asset, under);
                    PrefabUtility.SetPropertyModifications(copy, PrefabUtility.GetPropertyModifications(t.gameObject));
                }
            }
            if (copy == null) copy = Object.Instantiate(t.gameObject, under);
            copy.name = t.name;
            copy.transform.localPosition = t.localPosition;
            copy.transform.localRotation = t.localRotation;
            copy.transform.localScale = t.localScale;
        }

        static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return string.IsNullOrEmpty(name) ? "Building" : name;
        }

        [MenuItem(DirectEdit.Menu + "Bake scene to a new scene...")]
        static void BakeSceneToNewScene()
        {
            var scene = SceneManager.GetActiveScene();
            string dir = string.IsNullOrEmpty(scene.path) ? "Assets" : Path.GetDirectoryName(scene.path);
            string path = EditorUtility.SaveFilePanelInProject("Bake scene to a new scene", (string.IsNullOrEmpty(scene.name) ? "Scene" : scene.name) + " (baked)", "unity",
                "A copy of this scene with its 3.0 buildings baked (the Bake window's lightmap UV and collider choices). This scene and its Undo do not change.", dir);
            if (string.IsNullOrEmpty(path)) return;
            int n = BakeToNewScene(scene, path);
            if (n < 0) Debug.LogWarning($"[Basic Builder] The scene could not be saved to {path}; nothing was baked.");
            else Debug.Log($"[Basic Builder] Baked {n} building(s) into {path}; this scene did not change.");
        }

        [MenuItem(DirectEdit.Menu + "Bake selection")]
        static void BakeSelection() => BakeSelected(BakeMode.Copy);

        [MenuItem(DirectEdit.Menu + "Bake selection in place")]
        static void BakeSelectionInPlace() => BakeSelected(BakeMode.InPlace);

        static void BakeSelected(BakeMode mode)
        {
            var list = new List<BuildingData>();
            foreach (var go in Selection.gameObjects) if (go.TryGetComponent(out BuildingData d)) list.Add(d);
            int n = Bake(list, mode).Count;
            Debug.Log($"Baked {n} building(s) {(mode == BakeMode.InPlace ? "in place" : "as copies")} into {Folder}.");
        }

        [MenuItem(DirectEdit.Menu + "Bake selection in place", true)]
        static bool CanBakeInPlace() => CanBake();

        [MenuItem(DirectEdit.Menu + "Bake selection", true)]
        static bool CanBake()
        {
            foreach (var go in Selection.gameObjects) if (go.GetComponent<BuildingData>() != null) return true;
            return false;
        }
    }
}
