using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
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
            PlanMeshes.HideRoofs = false;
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
            finally { PlanMeshes.HideRoofs = hid; }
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
        internal static List<GameObject> Bake(IList<BuildingData> buildings, BakeMode mode, string folder = Folder) => Bake(buildings, mode, BakeWindow.Load().uv2, folder);

        /// <summary>As above, with the lightmap UVs made as <paramref name="uv2"/> says (M9.4b; the Bake window's choice above).</summary>
        internal static List<GameObject> Bake(IList<BuildingData> buildings, BakeMode mode, BakeUv2 uv2, string folder = Folder)
        {
            var list = new List<BuildingData>();
            foreach (var d in buildings) if (d != null && d.Usable && !list.Contains(d)) list.Add(d);
            var made = new List<GameObject>();
            if (list.Count == 0) return made;
            PlanMeshes.Whole(list, () => made = Baked(list, mode, uv2, folder)); // M8.3: roofs hidden for editing baked too
            return made;
        }

        /// <summary>
        /// M9.4a: the most a bake may put in Unity's undo history, in components (<see cref="UndoCost"/>). Unity keeps a limited
        /// history and throws its oldest steps away to make room, the user's own first, and then cannot take the bake back
        /// whole either. Measured on generated houses (m94a-undo-*.md): 332k fitted, 399k did not, in one step or in groups.
        /// </summary>
        internal static int UndoBudget = 250000;

        /// <summary>M9.4a: what baking these buildings keeps in the undo history: their components, twice in place (the building
        /// destroyed and its baked object made).</summary>
        internal static int UndoCost(IEnumerable<BuildingData> buildings, BakeMode mode)
        {
            int n = 0;
            foreach (var d in buildings) if (d != null) n += d.GetComponentsInChildren<Component>(true).Length;
            return mode == BakeMode.InPlace ? n * 2 : n;
        }

        /// <summary>M9.4b: whether the building's drawn meshes get lightmap UVs made.</summary>
        internal static bool Unwraps(BuildingData d, BakeUv2 uv2) =>
            uv2 == BakeUv2.Always || uv2 == BakeUv2.Auto && BuilderSettings.instance.lightmapUvs && PlanMeshes.Lightmapped(d);

        static List<GameObject> Baked(List<BuildingData> list, BakeMode mode, BakeUv2 uv2, string folder)
        {
            var made = new List<GameObject>();
            list.RemoveAll(d => d.GetComponent<MeshFilter>().sharedMesh == null);
            if (list.Count == 0) return made;
            // M9.4a: never more than the undo history keeps (nothing changed, nothing backed up)
            int cost = UndoCost(list, mode);
            if (cost > UndoBudget)
            {
                string what = list.Count == 1 ? list[0].name : $"{list.Count} buildings";
                string instead = mode == BakeMode.InPlace && UndoCost(list, BakeMode.Copy) <= UndoBudget ? "Bake them As Copy (the buildings stay as they are), or in smaller selections." : "Bake them in smaller selections.";
                BuilderToolRouter.Refuse($"Baking {what}{(mode == BakeMode.InPlace ? " in place" : "")} is too big for one Undo ({cost:N0} parts to keep, at most {UndoBudget:N0}): Unity would throw away undo history, yours too, and could not take the bake back whole. Nothing was changed. {instead}");
                return made;
            }
            // M8.1: in place, backed up first (listed in the History); no bake without its backup
            if (mode == BakeMode.InPlace && !HistoryOps.Record("Bake", list.ConvertAll(d => d.gameObject).ToArray(), true))
            {
                BuilderToolRouter.Refuse(list.Count == 1 ? $"{list[0].name} could not be backed up, so it was not baked." : "The buildings could not be backed up, so none was baked.");
                return made;
            }
            Undo.IncrementCurrentGroup();
            const string label = "Bake Building";
            Directory.CreateDirectory(folder);
            // the meshes the editor made, saved once each: in the first asset that needs them
            var saved = new Dictionary<(Mesh, bool), Mesh>(); // by mesh and whether it is unwrapped (two buildings may differ)
            var created = new HashSet<string>();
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
                    go.AddComponent<MeshFilter>().sharedMesh = Save(source, path, unwrap);
                    var mr = go.AddComponent<MeshRenderer>();
                    var from = d.GetComponent<MeshRenderer>();
                    mr.sharedMaterials = from.sharedMaterials;
                    mr.shadowCastingMode = from.shadowCastingMode;
                    mr.receiveShadows = from.receiveShadows;

                    // what the building made under it: colliders, array cells, Interactive doors (their meshes saved)
                    foreach (var name in new[] { PlanColliders.HolderName, PlanMeshes.ArraysHolder, PlanDoors.Holder })
                    {
                        var holder = d.transform.Find(name);
                        if (holder == null) continue;
                        var copy = Object.Instantiate(holder.gameObject, go.transform);
                        copy.name = name;
                        copy.transform.localPosition = holder.localPosition;
                        copy.transform.localRotation = holder.localRotation;
                        copy.transform.localScale = holder.localScale;
                        foreach (var bc in copy.GetComponentsInChildren<BuildingColliders>(true)) Object.DestroyImmediate(bc);
                        foreach (var mc in copy.GetComponentsInChildren<MeshCollider>(true)) mc.sharedMesh = Save(mc.sharedMesh, path, false);
                        foreach (var mf in copy.GetComponentsInChildren<MeshFilter>(true)) mf.sharedMesh = Save(mf.sharedMesh, path, unwrap && name != PlanDoors.Holder);
                    }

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
                    Undo.RegisterCreatedObjectUndo(go, label); // whole: its children are made with it again on Redo
                    if (anchors != null && mode == BakeMode.InPlace)
                    {
                        Undo.SetTransformParent(anchors, go.transform, true, label);
                        Strip(anchors.gameObject, true); // the user's objects: their changes undone with the bake
                    }
                    if (mode == BakeMode.InPlace) Undo.DestroyObjectImmediate(d.gameObject);
                    made.Add(go);
                }
            }
            finally { AssetDatabase.SaveAssets(); }
            Undo.SetCurrentGroupName(label);
            Undo.IncrementCurrentGroup();
            return made;
        }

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
