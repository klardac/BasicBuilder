using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The operation history: large operations (bake, rebuilding a house, removing a level, applying an array, mirroring many
    /// objects) are listed with the scene, each with a backup of its building saved as a prefab under
    /// <c>Assets/Basic Builder Backups/&lt;scene&gt;/&lt;building&gt;</c> just before it. Undo To Here goes back through the
    /// undo steps (this session); Restore puts a backup in the building's place (backing the building up first).
    /// </summary>
    internal static class HistoryOps
    {
        public const string Root = "Assets/Basic Builder Backups";
        const string Checkpoint = " (checkpoint)";

        static string Session
        {
            get
            {
                string s = SessionState.GetString("BasicBuilder.Session", "");
                if (s == "") SessionState.SetString("BasicBuilder.Session", s = System.Guid.NewGuid().ToString("N"));
                return s;
            }
        }

        /// <summary>The scene's history (made when first needed).</summary>
        public static BuilderHistory Of(UnityEngine.SceneManagement.Scene scene, bool make)
        {
            foreach (var go in scene.GetRootGameObjects())
                if (go.TryGetComponent<BuilderHistory>(out var h)) return h;
            if (!make || !scene.IsValid()) return null;
            var g = new GameObject("Basic Builder History") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, scene);
            return g.AddComponent<BuilderHistory>();
        }

        /// <summary>The building an object is in (else the object itself).</summary>
        static GameObject Whole(GameObject go)
        {
            var d = go.GetComponentInParent<BuildingData>(true); // M8.1
            if (d != null) return d.gameObject;
            var b = go.GetComponentInParent<Building>(true);
            return b != null ? b.gameObject : go;
        }

        /// <summary>M8.1: a test's way to make a backup fail (a full disk, a locked folder): the operation after it must not start.</summary>
        internal static System.Func<GameObject, bool> FailForTests;

        /// <summary>
        /// Lists an operation about to happen on these objects, with a backup of each of their buildings if asked. False: a
        /// backup could not be made (it is not listed); an operation that would lose the building must not go ahead (M8.1).
        /// </summary>
        public static bool Record(string name, IEnumerable<GameObject> objects, bool backup)
        {
            bool all = true;
            var roots = objects.Where(o => o != null).Select(Whole).Distinct().ToList();
            if (backup) OwnKeys(roots);
            // many backups (a bake of a town): written in one go, and the old ones thrown away once per building after
            bool many = backup && roots.Count > 1;
            var used = many ? new HashSet<string>() : null;
            var folders = many ? new HashSet<string>() : null;
            if (many) AssetDatabase.StartAssetEditing();
            // each scene's history found once (looking through every top object for each building was most of a town's bake)
            var histories = new Dictionary<UnityEngine.SceneManagement.Scene, BuilderHistory>();
            try
            {
                foreach (var root in roots)
                {
                    if (!histories.TryGetValue(root.scene, out var h)) histories[root.scene] = h = Of(root.scene, true);
                    if (h == null) continue;
                    string saved = "";
                    if (backup)
                    {
                        try { saved = Backup(root, name, false, used, folders); }
                        catch (System.Exception ex) { Debug.LogError($"Basic Builder: {root.name} could not be backed up ({ex.Message})."); saved = null; }
                        if (string.IsNullOrEmpty(saved)) { all = false; continue; }
                    }
                    using (new BuilderSystem.Timed("backup: history entry"))
                    {
                        h.entries.Add(new BuilderHistory.Entry
                        {
                            name = name,
                            target = root.name,
                            time = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                            backup = saved,
                            undoGroup = Undo.GetCurrentGroup() - 1,
                            session = Session,
                        });
                        EditorUtility.SetDirty(h);
                        EditorSceneManager.MarkSceneDirty(root.scene);
                    }
                }
            }
            finally { if (many) using (new BuilderSystem.Timed("backup: asset editing stopped")) AssetDatabase.StopAssetEditing(); }
            if (many)
            {
                using (new BuilderSystem.Timed("backup: old ones thrown away"))
                {
                    AssetDatabase.StartAssetEditing();
                    try { using (new BuilderSystem.Timed("backup: prune listed")) foreach (var f in folders) Prune(f); }
                    finally { using (new BuilderSystem.Timed("backup: prune editing stopped")) AssetDatabase.StopAssetEditing(); }
                }
            }
            return all;
        }

        /// <summary>Saves a copy of the building as a prefab; keeps the newest backups of it (checkpoints are never thrown away).</summary>
        public static string Backup(GameObject root, string label, bool checkpoint)
        {
            OwnKeys(new List<GameObject> { root });
            return Backup(root, label, checkpoint, null, null);
        }

        /// <summary>
        /// A building copied with its key (Ctrl+D, copy and paste, an array) would share the other's folder, and the
        /// oldest backups thrown away there could be the other's: each of these roots that shares its key with another
        /// building in the open scenes gets a key of its own, unless its folder (name and key) is the one there.
        /// </summary>
        static void OwnKeys(List<GameObject> roots)
        {
            // M8.1: 3.0 buildings by their building id; of two with one, the one whose folder is there keeps it
            foreach (var r in roots)
                if (r.TryGetComponent<BuildingData>(out var d) && d.Plan != null)
                {
                    var same = Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(x => x != d && x.Id == d.Id).ToList();
                    if (same.Count == 0) continue;
                    if (Directory.Exists(FolderOf(r)) && !same.Any(x => Directory.Exists(FolderOf(x.gameObject)))) foreach (var x in same) BuildingIds.Claim(x);
                    else BuildingIds.Claim(d);
                }
            var shared = Object.FindObjectsByType<Building>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(x => !string.IsNullOrEmpty(x.backupKey)).GroupBy(x => x.backupKey).Where(g => g.Count() > 1)
                .ToDictionary(g => g.Key, g => g.ToList());
            if (shared.Count == 0) return;
            foreach (var r in roots)
            {
                if (!r.TryGetComponent<Building>(out var b) || !shared.TryGetValue(b.backupKey, out var same) || same.Count < 2) continue;
                if (same.FirstOrDefault(x => Directory.Exists(FolderOf(x.gameObject))) == b) continue;
                same.Remove(b);
                b.backupKey = "";
                EditorUtility.SetDirty(b);
            }
        }

        /// <summary>
        /// As above; with <paramref name="used"/> (the paths written in this go, not yet known to the asset database) the
        /// oldest backups are left for <see cref="Prune"/> of the <paramref name="folders"/> once all are written.
        /// </summary>
        static string Backup(GameObject root, string label, bool checkpoint, HashSet<string> used, HashSet<string> folders)
        {
            var placing = new BuilderSystem.Timed("backup: folder and name");
            string folder = FolderOf(root);
            Directory.CreateDirectory(folder);
            string stem = $"{folder}/{System.DateTime.Now:yyyy-MM-dd HH-mm-ss} {Safe(label)}{(checkpoint ? Checkpoint : "")}";
            string path;
            if (used == null) path = AssetDatabase.GenerateUniqueAssetPath(stem + ".prefab");
            else
            {
                path = stem + ".prefab";
                for (int k = 1; used.Contains(path) || File.Exists(path); k++) path = $"{stem} {k}.prefab";
                used.Add(path);
            }
            placing.Dispose();
            if (FailForTests != null && FailForTests(root)) throw new IOException("failed for a test");
            if (root.TryGetComponent<BuildingData>(out var data)) { SavePlan(root, data, path); if (folders != null) folders.Add(folder); else Prune(folder); return path; }
            // a plain building is saved as it is (the scene's object is left as it was); a prefab instance, or one holding
            // a history, through a plain copy without it
            if (!PrefabUtility.IsPartOfPrefabInstance(root) && root.GetComponentInChildren<BuilderHistory>(true) == null)
                using (new BuilderSystem.Timed("backup: prefab saved")) PrefabUtility.SaveAsPrefabAsset(root, path);
            else
            {
                GameObject copy;
                using (new BuilderSystem.Timed("backup: copy made")) copy = Object.Instantiate(root);
                copy.name = root.name;
                foreach (var c in copy.GetComponentsInChildren<BuilderHistory>(true)) Object.DestroyImmediate(c);
                using (new BuilderSystem.Timed("backup: prefab saved")) PrefabUtility.SaveAsPrefabAsset(copy, path);
                using (new BuilderSystem.Timed("backup: copy destroyed")) Object.DestroyImmediate(copy);
            }
            if (folders != null) folders.Add(folder);
            else Prune(folder);
            return path;
        }

        /// <summary>The oldest automatic backups in a building's folder go (checkpoints never).</summary>
        static void Prune(string folder)
        {
            var old = Backups(folder).Where(p => !p.EndsWith(Checkpoint + ".prefab")).ToList();
            foreach (var p in old.Take(Mathf.Max(0, old.Count - Mathf.Max(1, BuilderSettings.instance.backupsToKeep)))) AssetDatabase.DeleteAsset(p);
        }

        static string Safe(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || ch == '/' ? '_' : ch));

        /// <summary>A folder's backups, oldest first.</summary>
        public static List<string> Backups(string folder) =>
            // the files themselves (a search of the asset database grew with the project: slow for a town's bake)
            Directory.Exists(folder)
                ? Oldest(Directory.GetFiles(folder, "*.prefab", SearchOption.TopDirectoryOnly).Select(p => p.Replace('\\', '/')))
                : new List<string>();

        /// <summary>The backups of a building, oldest first.</summary>
        public static List<string> BackupsOf(GameObject root)
        {
            if (root.TryGetComponent<BuildingData>(out var d))
            {
                // M8.1: every folder of its id (it may have been renamed since)
                string scene = SceneFolder(root);
                var dirs = Directory.Exists(scene) ? Directory.GetDirectories(scene, "* " + d.Id) : new string[0];
                return Oldest(dirs.SelectMany(x => Backups(x.Replace('\\', '/'))));
            }
            return Oldest(Backups(FolderOf(root)).Concat(Backups(LegacyFolderOf(root))));
        }

        /// <summary>
        /// M8.1: a 3.0 building saved as a prefab: its plan (materials, prefabs and anchored objects with it), not the meshes
        /// made from it. A material that is not an asset is saved, as a copy, beside the backup (the scene's stays as it was).
        /// </summary>
        static void SavePlan(GameObject root, BuildingData d, string path)
        {
            var copies = new Dictionary<Material, Material>();
            string mats = Path.GetDirectoryName(path).Replace('\\', '/') + "/Materials";
            Material Keep(Material m)
            {
                if (m == null || EditorUtility.IsPersistent(m)) return m;
                if (!copies.TryGetValue(m, out var c))
                {
                    Directory.CreateDirectory(mats);
                    c = new Material(m) { name = m.name };
                    AssetDatabase.CreateAsset(c, AssetDatabase.GenerateUniqueAssetPath($"{mats}/{Safe(string.IsNullOrEmpty(m.name) ? "Material" : m.name)}.mat"));
                    copies[m] = c;
                }
                return c;
            }
            // the plan's materials swapped for the saved ones while it is written, then put back (nothing is made again)
            var was = new Dictionary<Material, Material>();
            PlanPresets.Swap(d.Plan, m => { var k = Keep(m); if (k != m && k != null) was[k] = m; return k; });
            try
            {
                if (!PrefabUtility.IsPartOfPrefabInstance(root) && root.GetComponentInChildren<BuilderHistory>(true) == null)
                    using (new BuilderSystem.Timed("backup: prefab saved")) PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
                else
                {
                    var copy = Object.Instantiate(root);
                    copy.name = root.name;
                    foreach (var c in copy.GetComponentsInChildren<BuilderHistory>(true)) Object.DestroyImmediate(c);
                    PrefabUtility.SaveAsPrefabAsset(copy, path);
                    Object.DestroyImmediate(copy);
                }
            }
            finally { if (was.Count > 0) PlanPresets.Swap(d.Plan, m => m != null && was.TryGetValue(m, out var o) ? o : m); }
            if (!File.Exists(path)) throw new IOException("the backup was not written");
        }

        /// <summary>The newest backup of a building (null if none).</summary>
        public static string Latest(GameObject root) => BackupsOf(root).LastOrDefault();

        /// <summary>
        /// Oldest first: by the time in the name (to the second), then by when the file was written. The name alone put
        /// two backups of one second by their labels, and "stem 1" (the later) before "stem".
        /// </summary>
        static List<string> Oldest(IEnumerable<string> paths) =>
            paths.OrderBy(p => { var f = Path.GetFileName(p); return f.Length >= 19 ? f.Substring(0, 19) : f; }, System.StringComparer.Ordinal)
                .ThenBy(File.GetLastWriteTimeUtc).ThenBy(p => p, System.StringComparer.Ordinal).ToList();

        /// <summary>
        /// The building in the scene a backup goes back in place of: the one with the backup's key (several buildings
        /// may have one name), else, for a backup from before 2.43, the first of its name. Null if it is gone.
        /// </summary>
        public static GameObject TargetOf(string backup, string name, UnityEngine.SceneManagement.Scene scene)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(backup);
            if (asset != null && asset.TryGetComponent<BuildingData>(out var plan)) // M8.1: by its building id
            {
                var ids = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BuildingData>(true)).Where(x => x.Id == plan.Id).ToList();
                return (ids.FirstOrDefault(x => x.name == name) ?? ids.FirstOrDefault())?.gameObject;
            }
            string key = asset != null && asset.TryGetComponent<Building>(out var kept) ? kept.backupKey : "";
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Building>(true)).ToList();
            if (string.IsNullOrEmpty(key)) return all.FirstOrDefault(b => b.name == name)?.gameObject;
            var same = all.Where(b => b.backupKey == key).ToList();
            return (same.FirstOrDefault(b => b.name == name) ?? same.FirstOrDefault())?.gameObject;
        }

        static string SceneFolder(GameObject root) => $"{Root}/{Safe(string.IsNullOrEmpty(root.scene.name) ? "Untitled" : root.scene.name)}";

        /// <summary>
        /// A building's own backup folder: its name and a key kept on it (a restored backup brings the key back with it).
        /// Buildings of the same name kept one folder before 2.43, and the oldest backups thrown away there could be
        /// another building's.
        /// </summary>
        static string FolderOf(GameObject root)
        {
            if (root.TryGetComponent<BuildingData>(out var d)) return $"{SceneFolder(root)}/{Safe(root.name)} {d.Id}"; // M8.1: its building id
            if (!root.TryGetComponent<Building>(out var b)) return LegacyFolderOf(root);
            if (string.IsNullOrEmpty(b.backupKey))
            {
                b.backupKey = System.Guid.NewGuid().ToString("N").Substring(0, 8);
                EditorUtility.SetDirty(b);
            }
            return $"{SceneFolder(root)}/{Safe(root.name)} {b.backupKey}";
        }

        /// <summary>The folder by name alone, as before 2.43 (still listed; never thrown away from).</summary>
        static string LegacyFolderOf(GameObject root) => $"{SceneFolder(root)}/{Safe(root.name)}";

        /// <summary>Whether the undo steps before an operation are still there (this editor session).</summary>
        public static bool CanUndoTo(BuilderHistory.Entry e) => e.session == Session && e.undoGroup >= 0 && e.undoGroup < Undo.GetCurrentGroup();

        public static void UndoTo(BuilderHistory.Entry e)
        {
            if (!CanUndoTo(e)) return;
            Undo.RevertAllDownToGroup(e.undoGroup + 1);
            BuilderSystem.MarkDirty();
        }

        /// <summary>Puts a backup in place of the building of the same name in the scene (backed up first), or next to nothing if it is gone. One undo step.</summary>
        public static GameObject Restore(string backup, GameObject current)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(backup);
            if (asset == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Transform parent = current != null ? current.transform.parent : null;
            if (current != null) Record("Restore", new[] { current }, true);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = asset.name.Contains(' ') && current != null ? current.name : asset.name;
            if (current != null)
            {
                go.transform.SetSiblingIndex(current.transform.GetSiblingIndex());
                go.transform.SetPositionAndRotation(current.transform.position, current.transform.rotation);
            }
            Undo.RegisterCreatedObjectUndo(go, "Restore Backup");
            if (current != null) Undo.DestroyObjectImmediate(current);
            Undo.SetCurrentGroupName("Restore Backup");
            Undo.CollapseUndoOperations(group);
            BuilderSystem.RefreshAll(true);
            foreach (var d in go.GetComponentsInChildren<BuildingData>(true)) PlanMeshes.Build(d); // M8.1: a 3.0 building's meshes now
            return go;
        }
    }

    /// <summary>Tools > Basic Builder > History: the scene's large operations, undo to before one, backups to restore, checkpoints.</summary>
    internal sealed class HistoryWindow : EditorWindow
    {
        Vector2 scroll;

        [MenuItem("Tools/Basic Builder/History", priority = 26)]
        public static void Open() => GetWindow<HistoryWindow>("Basic Builder History");

        void OnEnable() => Undo.undoRedoPerformed += Repaint;
        void OnDisable() => Undo.undoRedoPerformed -= Repaint;
        void OnHierarchyChange() => Repaint();

        void OnGUI()
        {
            var selected = Selection.activeGameObject;
            var plan = selected != null ? selected.GetComponentInParent<BuildingData>(true) : null; // M8.1
            Component building = plan != null ? plan : selected != null ? selected.GetComponentInParent<Building>(true) : null;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(building == null))
                    if (GUILayout.Button(new GUIContent("Save Checkpoint", "Saves a backup of the selected building now; checkpoints are never thrown away."), EditorStyles.toolbarButton))
                        HistoryOps.Backup(building.gameObject, "Checkpoint", true);
                GUILayout.FlexibleSpace();
                GUILayout.Label(building != null ? building.name : "Select a building", EditorStyles.miniLabel);
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var h = HistoryOps.Of(scene, false);
            EditorGUILayout.LabelField("Operations", EditorStyles.boldLabel);
            if (h == null || h.entries.Count == 0) EditorGUILayout.LabelField("Nothing yet: bakes, house rebuilds, removed levels and the like are listed here.", EditorStyles.wordWrappedMiniLabel);
            else
                for (int i = h.entries.Count - 1; i >= 0; i--)
                {
                    var e = h.entries[i];
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"{e.time}  {e.name}  —  {e.target}", GUILayout.MinWidth(200f));
                        using (new EditorGUI.DisabledScope(!HistoryOps.CanUndoTo(e)))
                            if (GUILayout.Button(new GUIContent("Undo To Here", "Undoes this and everything after it (Redo goes forward again)."), GUILayout.Width(95f))) HistoryOps.UndoTo(e);
                        bool has = !string.IsNullOrEmpty(e.backup) && AssetDatabase.LoadAssetAtPath<GameObject>(e.backup) != null;
                        using (new EditorGUI.DisabledScope(!has))
                            if (GUILayout.Button(new GUIContent("Restore", "Puts the building as it was before this in its place (the building now is backed up first)."), GUILayout.Width(65f)))
                                Restore(e.backup, e.target, HistoryOps.TargetOf(e.backup, e.target, scene));
                    }
                }
            if (building != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField($"Backups of {building.name}", EditorStyles.boldLabel);
                foreach (var p in HistoryOps.BackupsOf(building.gameObject).AsEnumerable().Reverse())
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(Path.GetFileNameWithoutExtension(p), GUILayout.MinWidth(200f));
                        if (GUILayout.Button("Restore", GUILayout.Width(65f))) Restore(p, building.name, building.gameObject);
                    }
            }
            EditorGUILayout.EndScrollView();
        }

        static void Restore(string backup, string target, GameObject current)
        {
            if (!EditorUtility.DisplayDialog("Restore Backup", $"Put the backup in place of '{target}'? The building as it is now is backed up first, and Ctrl+Z undoes this.", "Restore", "Cancel")) return;
            var go = HistoryOps.Restore(backup, current);
            if (go != null) Selection.activeGameObject = go;
        }
    }
}
