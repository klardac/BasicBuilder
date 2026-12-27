using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M4.5: the objects of a 3.0 building's Interactive doors. One holder under the building, made only while it has such
    /// a door; under it one object per door: the leaf itself (one leaf, no parent of its own) or a parent with its two
    /// leaves (a double door). Each leaf's pivot is on its hinge, and a <see cref="BuilderDoor"/> turns it in Play mode.
    /// They are found again by their opening's id and leaf (<see cref="BuildingDoorPart"/>) and moved when the plan
    /// changes, never made again; frame, trim and threshold stay in the building's mesh. Leaves of the same shape share one
    /// mesh (by signature: not where they are nor how far open); opening one only turns its transform.
    /// </summary>
    internal static class PlanDoors
    {
        public const string Holder = "Interactive Parts";
        const string MeshPrefix = "Basic Builder 3 • Door Leaf";

        static readonly Dictionary<string, (Mesh mesh, Material[] mats)> leaves = new Dictionary<string, (Mesh, Material[])>();
        /// <summary>Leaf meshes made so far (tests: the same leaf is made once).</summary>
        internal static int MeshesMade { get; private set; }

        public static void Sync(BuildingData d)
        {
            if (d == null || !d.Usable) return;
            var p = PlanArrays.Resolved(d); // M7.2: a copied wall's doors open too
            var holder = d.transform.Find(Holder);
            var doors = new List<(PlanOpening o, List<PlanGeometry.Leaf> leaves, Material[] mats, Vector3 at, Quaternion turn)>();
            foreach (var o in p.openings)
            {
                if (!PlanGeometry.Interactive(o)) continue;
                var mats = PlanGeometry.OpeningModelMaterials(p, o);
                var ls = PlanGeometry.Leaves(p, o, mats);
                if (ls.Count == 0 || PlanGeometry.OpeningModel(p, o, out var at, out var turn) == null) continue;
                doors.Add((o, ls, mats, at, turn));
            }
            if (doors.Count == 0)
            {
                if (holder != null) Object.DestroyImmediate(holder.gameObject);
                return;
            }
            if (holder == null)
            {
                holder = new GameObject(Holder) { layer = d.gameObject.layer }.transform;
                holder.SetParent(d.transform, false);
            }
            holder.localPosition = Vector3.zero; holder.localRotation = Quaternion.identity; holder.localScale = Vector3.one;
            // what is there, by opening: the door's object (a leaf, or a double door's parent)
            var there = new Dictionary<PartId, Transform>();
            var stray = new List<GameObject>();
            for (int i = 0; i < holder.childCount; i++)
            {
                var c = holder.GetChild(i);
                if (c.TryGetComponent(out BuildingDoorPart part) && !there.ContainsKey(part.opening)) there[part.opening] = c;
                else stray.Add(c.gameObject);
            }
            var kept = new HashSet<PartId>();
            foreach (var (o, ls, mats, at, turn) in doors)
            {
                kept.Add(o.id);
                there.TryGetValue(o.id, out var root);
                bool single = ls.Count == 1;
                // its kind changed (one leaf, two): made again
                if (root != null && root.GetComponent<BuildingDoorPart>().leaf != (single ? 0 : -1)) { Object.DestroyImmediate(root.gameObject); root = null; }
                string name = Name(p, o, single);
                if (root == null)
                {
                    root = new GameObject(name) { layer = d.gameObject.layer }.transform;
                    root.SetParent(holder, false);
                    var part = root.gameObject.AddComponent<BuildingDoorPart>();
                    part.opening = o.id; part.leaf = single ? 0 : -1;
                }
                if (root.name != name) root.name = name;
                if (!root.TryGetComponent(out BuilderDoor door)) door = root.gameObject.AddComponent<BuilderDoor>();
                var ts = new Transform[ls.Count];
                var dirs = new float[ls.Count];
                var shut = new Quaternion[ls.Count];
                if (single)
                {
                    // the leaf is the door: on its hinge, turned as the opening faces
                    root.localPosition = at + turn * ls[0].pivot;
                    root.localRotation = turn;
                    Dress(root, ls[0], mats);
                    ts[0] = root; dirs[0] = ls[0].direction; shut[0] = turn;
                }
                else
                {
                    root.localPosition = at;
                    root.localRotation = turn;
                    var children = new Dictionary<int, Transform>();
                    for (int i = 0; i < root.childCount; i++)
                    {
                        var c = root.GetChild(i);
                        if (c.TryGetComponent(out BuildingDoorPart lp)) children[lp.leaf] = c;
                    }
                    for (int i = 0; i < ls.Count; i++)
                    {
                        if (!children.TryGetValue(i, out var leaf))
                        {
                            leaf = new GameObject(ls[i].hingeLeft ? "Left Leaf" : "Right Leaf") { layer = d.gameObject.layer }.transform;
                            leaf.SetParent(root, false);
                            var lp = leaf.gameObject.AddComponent<BuildingDoorPart>();
                            lp.opening = o.id; lp.leaf = i;
                        }
                        children.Remove(i);
                        leaf.localPosition = ls[i].pivot;
                        leaf.localRotation = Quaternion.identity;
                        Dress(leaf, ls[i], mats);
                        ts[i] = leaf; dirs[i] = ls[i].direction; shut[i] = Quaternion.identity;
                    }
                    foreach (var c in children.Values) Object.DestroyImmediate(c.gameObject);
                }
                var m = o.model;
                door.leaves = ts; door.directions = dirs; door.shut = shut;
                door.openAngle = PlanGeometry.OpenAngle(m);
                door.speed = Mathf.Max(1f, door.openAngle / PlanGeometry.OpenDuration(m));
                door.startOpen = m.startOpen;
                door.autoClose = m.autoClose;
                door.autoCloseDelay = Mathf.Max(0f, m.autoCloseDelay);
            }
            foreach (var kv in there) if (!kept.Contains(kv.Key) && kv.Value != null) Object.DestroyImmediate(kv.Value.gameObject);
            foreach (var g in stray) Object.DestroyImmediate(g);
            // leaves made again while one is previewed open stay hidden
            foreach (var (pd, id) in previewed) if (pd == d) Hide(d, id, true);
        }

        /// <summary>
        /// Why its Interactive doors would not open right on this building's transform (mirrored or stretched unevenly: the
        /// leaves would turn or collide wrong), else null.
        /// </summary>
        public static string TransformProblem(BuildingData d)
        {
            var s = d.transform.lossyScale;
            if (s.x < 0f || s.y < 0f || s.z < 0f) return "This building is mirrored (a negative scale): its opening doors would turn the wrong way. Mirror its plan instead.";
            if (Mathf.Abs(s.x - s.y) > 1e-3f * Mathf.Abs(s.x) || Mathf.Abs(s.x - s.z) > 1e-3f * Mathf.Abs(s.x)) return "This building is scaled unevenly: its opening doors would turn out of shape. Give it the same scale on every axis.";
            return null;
        }

        // the doors shown open in the Scene view (drawn there, the objects not moved: the scene is not changed)
        static readonly HashSet<(BuildingData, PartId)> previewed = new HashSet<(BuildingData, PartId)>();

        public static bool Previewing(BuildingData d, PartId opening) => previewed.Contains((d, opening));

        public static void Preview(BuildingData d, PartId opening, bool on)
        {
            if (on) previewed.Add((d, opening)); else previewed.Remove((d, opening));
            Hide(d, opening, on);
            SceneView.RepaintAll();
        }

        // M5.7d: the shut leaves are not drawn while it is drawn open: Renderer.forceRenderingOff, which is not saved, not
        // in Undo and leaves the user's own Scene visibility as it is (hiding with SceneVisibilityManager slowed the Scene
        // view with the GPU Resident Drawer on, 60 to 26 FPS for one hidden object). Its limit: while previewed the shut leaf
        // is not drawn by any camera (a Game view or another camera in edit mode too); every preview ends before Play.
        // What it was before is put back as it was (a script of the user's may have set it).
        static readonly Dictionary<MeshRenderer, bool> hiddenWas = new Dictionary<MeshRenderer, bool>();

        static void Hide(BuildingData d, PartId opening, bool on)
        {
            var holder = d != null ? d.transform.Find(Holder) : null;
            if (holder == null) return;
            foreach (var door in holder.GetComponentsInChildren<BuilderDoor>())
                if (door.TryGetComponent(out BuildingDoorPart part) && part.opening == opening)
                    foreach (var l in door.leaves)
                    {
                        if (l == null || !l.TryGetComponent(out MeshRenderer r)) continue;
                        if (on)
                        {
                            if (!hiddenWas.ContainsKey(r)) hiddenWas[r] = r.forceRenderingOff;
                            r.forceRenderingOff = true;
                        }
                        else
                        {
                            r.forceRenderingOff = hiddenWas.TryGetValue(r, out bool was) && was;
                            hiddenWas.Remove(r);
                        }
                    }
        }

        /// <summary>Every door previewed open shown shut again (before Play, a reload, a scene closed).</summary>
        public static void EndPreviews()
        {
            foreach (var (d, id) in previewed) Hide(d, id, false);
            previewed.Clear();
            // a leaf made again while previewed: its old renderer gone, nothing to put back
            foreach (var kv in hiddenWas) if (kv.Key != null) kv.Key.forceRenderingOff = kv.Value;
            hiddenWas.Clear();
        }

        /// <summary>Whether a leaf is not drawn (it is being previewed open).</summary>
        internal static bool Hidden(Transform leaf) => leaf.TryGetComponent(out MeshRenderer r) && r.forceRenderingOff;

        [InitializeOnLoadMethod]
        static void Hook()
        {
            SceneView.duringSceneGui += DrawPreviews;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingEditMode) EndPreviews(); };
            AssemblyReloadEvents.beforeAssemblyReload += EndPreviews;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += (_, _) => EndPreviews();
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaving += (_, _) => EndPreviews();
        }

        static void DrawPreviews(SceneView view)
        {
            if (previewed.Count == 0 || Event.current.type != EventType.Repaint) return;
            previewed.RemoveWhere(x => x.Item1 == null);
            foreach (var (d, id) in previewed)
            {
                var holder = d.transform.Find(Holder);
                if (holder == null) continue;
                foreach (var door in holder.GetComponentsInChildren<BuilderDoor>())
                {
                    if (!door.TryGetComponent(out BuildingDoorPart part) || part.opening != id) continue;
                    foreach (var (matrix, mesh, mats) in OpenPose(door))
                        for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                            Graphics.DrawMesh(mesh, matrix, mats[s], d.gameObject.layer, view.camera, s);
                }
            }
        }

        /// <summary>Where each of the door's leaves is when it is open: its matrix, mesh and materials.</summary>
        internal static List<(Matrix4x4, Mesh, Material[])> OpenPose(BuilderDoor door)
        {
            var list = new List<(Matrix4x4, Mesh, Material[])>();
            for (int i = 0; i < door.leaves.Length; i++)
            {
                var l = door.leaves[i];
                if (l == null || !l.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                var turn = (i < door.shut.Length ? door.shut[i] : Quaternion.identity) * Quaternion.Euler(0f, (i < door.directions.Length ? door.directions[i] : 1f) * door.openAngle, 0f);
                var m = l.parent.localToWorldMatrix * Matrix4x4.TRS(l.localPosition, turn, Vector3.one);
                list.Add((m, mf.sharedMesh, l.GetComponent<MeshRenderer>().sharedMaterials));
            }
            return list;
        }

        static string Name(BuildingPlan p, PlanOpening o, bool single)
        {
            int n = 0;
            foreach (var x in p.openings) { if (PlanGeometry.Interactive(x)) n++; if (x.id == o.id) break; }
            return (single ? "Door " : "Double Door ") + n;
        }

        // the leaf's shared mesh, its materials and its collider (the leaf alone, not its handles); a shut leaf blocks the way
        static void Dress(Transform t, PlanGeometry.Leaf l, Material[] mats)
        {
            var (mesh, used) = MeshOf(l, mats);
            if (!t.TryGetComponent(out MeshFilter mf)) mf = t.gameObject.AddComponent<MeshFilter>();
            if (!t.TryGetComponent(out MeshRenderer mr)) mr = t.gameObject.AddComponent<MeshRenderer>();
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;
            mr.sharedMaterials = used;
            if (!t.TryGetComponent(out BoxCollider box)) box = t.gameObject.AddComponent<BoxCollider>();
            box.center = l.box.center;
            box.size = l.box.size;
        }

        static (Mesh, Material[]) MeshOf(PlanGeometry.Leaf l, Material[] mats)
        {
            if (leaves.TryGetValue(l.signature, out var had) && had.mesh != null) return had;
            var mb = new MeshBuilder();
            PlanGeometry.MeshLeaf(mb, l);
            // a submesh for each material it uses (as 2.43's leaf)
            var used = new List<Material>();
            var map = new int[OpeningModelMesher.SlotCount];
            for (int k = 0; k < map.Length; k++)
            {
                if (mb.TrianglesIn(k) == 0) continue;
                map[k] = used.IndexOf(mats[k]);
                if (map[k] < 0) { map[k] = used.Count; used.Add(mats[k]); }
            }
            mb.RemapSubmeshes(map, used.Count);
            var mesh = mb.ToMesh(MeshPrefix, used.ConvertAll(m => SurfaceUv.For(m)), false);
            mesh.hideFlags = HideFlags.HideAndDontSave;
            MeshesMade++;
            var entry = (mesh, used.ToArray());
            leaves[l.signature] = entry;
            return entry;
        }
    }
}
