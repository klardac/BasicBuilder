using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Buildings and room templates kept to use again: plain prefabs of the parametric parts (no history, no link), with a
    /// picture. Placing one unpacks it, so every copy is edited on its own; its meshes are made again where it is placed.
    /// </summary>
    internal static class BuildingPresets
    {
        internal static string Folder = "Assets/Basic Builder Presets"; // tests use a folder of their own
        public static string Buildings => Folder + "/Buildings";
        public static string Rooms => Folder + "/Rooms";
        const int PictureWidth = 320, PictureHeight = 240;

        /// <summary>Saves a building as a preset. Returns the prefab's path.</summary>
        public static string SaveBuilding(Building b, string name)
        {
            var copy = Object.Instantiate(b.gameObject);
            copy.name = name;
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            // each building placed from it keeps backups of its own
            foreach (var x in copy.GetComponentsInChildren<Building>(true)) x.backupKey = "";
            return Save(copy, Buildings, name);
        }

        /// <summary>Saves rooms (one or several, on one level) as a template, round the middle of their plan. Returns the prefab's path.</summary>
        public static string SaveRooms(IList<BuilderRoom> rooms, string name)
        {
            rooms = rooms.Where(r => r != null).ToList();
            if (rooms.Count == 0) return null;
            var level = rooms[0].transform.parent;
            var bounds = new Bounds(rooms[0].transform.position, Vector3.zero);
            foreach (var r in rooms) bounds.Encapsulate(r.transform.position);
            var root = new GameObject(name);
            root.transform.SetPositionAndRotation(new Vector3(bounds.center.x, level != null ? level.position.y : bounds.min.y, bounds.center.z),
                level != null ? level.rotation : Quaternion.identity);
            foreach (var r in rooms)
            {
                var c = Object.Instantiate(r.gameObject, r.transform.position, r.transform.rotation, root.transform);
                c.name = r.name;
            }
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return Save(root, Rooms, name);
        }

        static string Save(GameObject copy, string folder, string name)
        {
            foreach (var h in copy.GetComponentsInChildren<BuilderHistory>(true)) Object.DestroyImmediate(h);
            Directory.CreateDirectory(folder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Safe(name)}.prefab");
            try
            {
                PrefabUtility.SaveAsPrefabAsset(copy, path);
                Picture(copy, Path.ChangeExtension(path, ".png"));
            }
            finally { Object.DestroyImmediate(copy); }
            info.Remove(path);
            return path;
        }

        static string Safe(string s) => string.Concat((string.IsNullOrWhiteSpace(s) ? "Preset" : s).Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));

        /// <summary>The presets (or templates) in a folder, by name.</summary>
        public static List<GameObject> All(string folder) =>
            AssetDatabase.IsValidFolder(folder)
                ? AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                    .Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(g => g != null).OrderBy(g => g.name).ToList()
                : new List<GameObject>();

        public static Texture2D PictureOf(GameObject preset) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>(Path.ChangeExtension(AssetDatabase.GetAssetPath(preset), ".png"));

        static readonly Dictionary<string, string> info = new Dictionary<string, string>();

        /// <summary>What a preset holds ("3 levels · 12 rooms · 240 parts"), worked out once.</summary>
        public static string Info(GameObject preset)
        {
            string path = AssetDatabase.GetAssetPath(preset);
            if (info.TryGetValue(path, out var s)) return s;
            int levels = preset.GetComponentsInChildren<BuildingLevel>(true).Length;
            int rooms = preset.GetComponentsInChildren<BuilderRoom>(true).Length;
            int parts = BuilderSystem.PartTypes.Sum(t => preset.GetComponentsInChildren(t, true).Length);
            s = (levels > 0 ? $"{levels} level(s) · " : "") + $"{rooms} room(s) · {parts} parts";
            return info[path] = s;
        }

        /// <summary>A building preset placed at a point (on its own: unpacked), built. One undo step.</summary>
        public static GameObject PlaceBuilding(GameObject preset, Vector3 at)
        {
            Undo.IncrementCurrentGroup();
            var go = Instantiate(preset, null, "Place Building");
            go.transform.position = at;
            BuilderSystem.RefreshUnder(go, false);
            return go;
        }

        /// <summary>A room template placed on a level at a point: its rooms become the level's own. One undo step.</summary>
        public static List<BuilderRoom> PlaceRooms(GameObject template, BuildingLevel level, Vector3 at)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var root = Instantiate(template, level.transform, "Place Rooms");
            root.transform.SetPositionAndRotation(new Vector3(at.x, level.transform.position.y, at.z), level.transform.rotation);
            var rooms = root.GetComponentsInChildren<BuilderRoom>(true).Where(r => r.transform.parent == root.transform).ToList();
            foreach (var r in rooms) Undo.SetTransformParent(r.transform, level.transform, "Place Rooms");
            Undo.DestroyObjectImmediate(root);
            Undo.CollapseUndoOperations(group);
            BuilderSystem.RefreshUnder(level.gameObject, false);
            return rooms;
        }

        static GameObject Instantiate(GameObject preset, Transform parent, string undo)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(preset, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Undo.RegisterCreatedObjectUndo(go, undo);
            return go;
        }

        /// <summary>A picture of the copy (its meshes are the scene's, shared), from above at an angle.</summary>
        static void Picture(GameObject copy, string path)
        {
            var renderers = copy.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.GetComponent<MeshFilter>()?.sharedMesh != null).ToList();
            if (renderers.Count == 0) return;
            var pru = new PreviewRenderUtility();
            try
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                pru.AddSingleGO(copy);
                var cam = pru.camera;
                cam.fieldOfView = 30f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.22f, 0.23f, 0.25f);
                float radius = Mathf.Max(1f, bounds.extents.magnitude);
                float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
                cam.nearClipPlane = Mathf.Max(0.05f, dist - radius * 2f);
                cam.farClipPlane = dist + radius * 2f;
                cam.transform.position = bounds.center + Quaternion.Euler(30f, -35f, 0f) * Vector3.back * dist;
                cam.transform.LookAt(bounds.center);
                pru.lights[0].intensity = 0.95f;
                pru.lights[0].transform.rotation = Quaternion.Euler(40f, -30f, 0f);
                pru.lights[1].intensity = 0.35f;
                pru.ambientColor = new Color(0.3f, 0.31f, 0.34f);
                pru.BeginStaticPreview(new Rect(0, 0, PictureWidth, PictureHeight));
                pru.Render(true);
                var tex = pru.EndStaticPreview();
                var png = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false);
                png.SetPixels(tex.GetPixels());
                png.Apply();
                File.WriteAllBytes(path, png.EncodeToPNG());
                Object.DestroyImmediate(png);
                AssetDatabase.ImportAsset(path);
                if (AssetImporter.GetAtPath(path) is TextureImporter ti)
                {
                    ti.textureType = TextureImporterType.GUI;
                    ti.mipmapEnabled = false;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.SaveAndReimport();
                }
            }
            finally { pru.Cleanup(); }
        }
    }
}
