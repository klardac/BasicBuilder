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
            return n;
        }

        /// <summary>
        /// Bakes <paramref name="d"/> (see the class) as one Undo step; the baked object, or null when the building cannot be read.
        /// Its mesh asset goes to <paramref name="folder"/>.
        /// </summary>
        internal static GameObject Bake(BuildingData d, string folder = Folder)
        {
            if (d == null || !d.Usable) return null;
            PlanMeshes.Build(d);
            var source = d.GetComponent<MeshFilter>().sharedMesh;
            if (source == null) return null;
            // M8.1: backed up first (listed in the History); no bake without its backup
            if (!HistoryOps.Record("Bake", new[] { d.gameObject }, true)) { BuilderToolRouter.Refuse($"{d.name} could not be backed up, so it was not baked."); return null; }
            Undo.IncrementCurrentGroup();
            const string label = "Bake Building";

            // the mesh, with lightmap UVs, and the collider meshes in the same asset
            Directory.CreateDirectory(folder);
            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{Safe(d.name)}.asset");
            var mesh = Object.Instantiate(source);
            mesh.name = d.name;
            mesh.hideFlags = HideFlags.None;
            if (mesh.uv2 == null || mesh.uv2.Length == 0) Unwrapping.GenerateSecondaryUVSet(mesh);
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject(d.name + " (baked)") { layer = d.gameObject.layer };
            go.transform.SetParent(d.transform.parent, false);
            go.transform.SetPositionAndRotation(d.transform.position, d.transform.rotation);
            go.transform.localScale = d.transform.localScale;
            go.transform.SetSiblingIndex(d.transform.GetSiblingIndex() + 1);
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(d.gameObject));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = d.GetComponent<MeshRenderer>().sharedMaterials;

            var holder = d.transform.Find(PlanColliders.HolderName);
            if (holder != null)
            {
                var colliders = Object.Instantiate(holder.gameObject, go.transform);
                colliders.name = PlanColliders.HolderName;
                colliders.transform.localPosition = holder.localPosition;
                colliders.transform.localRotation = holder.localRotation;
                colliders.transform.localScale = holder.localScale;
                Object.DestroyImmediate(colliders.GetComponent<BuildingColliders>());
                var saved = new Dictionary<Mesh, Mesh> { [source] = mesh };
                foreach (var mc in colliders.GetComponentsInChildren<MeshCollider>(true))
                {
                    var m = mc.sharedMesh;
                    if (m == null) continue;
                    if (!saved.TryGetValue(m, out var s))
                    {
                        s = Object.Instantiate(m);
                        s.name = m.name;
                        s.hideFlags = HideFlags.None;
                        AssetDatabase.AddObjectToAsset(s, path);
                        saved[m] = s;
                    }
                    mc.sharedMesh = s;
                }
            }
            AssetDatabase.SaveAssets();
            Undo.RegisterCreatedObjectUndo(go, label); // whole: its children are made with it again on Redo

            var anchors = d.transform.Find("Anchors");
            if (anchors != null) Undo.SetTransformParent(anchors, go.transform, true, label);
            Undo.RecordObject(d.gameObject, label);
            d.gameObject.SetActive(false);
            Undo.SetCurrentGroupName(label);
            Undo.IncrementCurrentGroup();
            return go;
        }

        static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return string.IsNullOrEmpty(name) ? "Building" : name;
        }

        [MenuItem(DirectEdit.Menu + "Bake selection")]
        static void BakeSelection()
        {
            int n = 0;
            foreach (var go in Selection.gameObjects)
                if (go.TryGetComponent(out BuildingData d) && Bake(d) != null) n++;
            Debug.Log($"Baked {n} building(s) into {Folder}.");
        }

        [MenuItem(DirectEdit.Menu + "Bake selection", true)]
        static bool CanBake()
        {
            foreach (var go in Selection.gameObjects) if (go.GetComponent<BuildingData>() != null) return true;
            return false;
        }
    }
}
