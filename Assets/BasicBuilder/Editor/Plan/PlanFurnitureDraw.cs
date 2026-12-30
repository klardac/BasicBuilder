using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M9.7c: furniture shown apart from the building's mesh (moving a chair never makes the house again). Generated furniture
    /// is drawn per camera with no objects (Graphics.RenderMesh, one mesh per model shared by every building); prefab furniture
    /// is placed as hidden, never-saved instances. Which buildings: in the editor the selected ones, and with
    /// <see cref="ShowNearby"/> those within <see cref="NearbyRadius"/> of the camera; in Play Mode every one within
    /// <see cref="PlayRadius"/> of the camera, whatever is selected. Never at LOD1 or LOD2 size (the building's screen height
    /// under <see cref="PlanLod.Lod1"/>), but for a selected building in the editor. In Play Mode prefab instances and the
    /// generated furniture's colliders are made when their building first comes near and kept until Play Mode ends (a
    /// prefab's scripts and physics are never reset by what is shown).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlanFurnitureDraw
    {
        internal const string HolderName = "Basic Builder 3 • furniture";
        internal static float NearbyRadius = 40f, PlayRadius = 60f, ReleaseRadius = 75f;

        internal static bool ShowNearby
        {
            get => EditorPrefs.GetBool("BasicBuilder3.ShowNearbyFurniture", false);
            set { EditorPrefs.SetBool("BasicBuilder3.ShowNearbyFurniture", value); SceneView.RepaintAll(); }
        }

        internal sealed class Item
        {
            public PartId id;
            public PlanFurniture f;
            public Mesh mesh;              // generated
            public Material[] mats;
            public Matrix4x4 local;        // in the building's space
            public Bounds bounds;          // local to the item
            public bool copy;              // M9.8: an array's copy (drawn, baked, played; M9.9: picked, its array selected)
            public int[] subs;             // M10.5b: its submeshes with triangles (asked once, not every frame)
        }

        static string KeyOf(PlanFurnitureModel m) => $"{(int)m.type}|{m.size.x:0.###}|{m.size.y:0.###}|{m.size.z:0.###}|{m.style}|{m.seed}|{(m.mirrored ? 1 : 0)}";

        sealed class Cache { public int revision = int.MinValue; public readonly List<Item> items = new List<Item>(); }

        static readonly Dictionary<BuildingData, Cache> caches = new Dictionary<BuildingData, Cache>();
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly MeshBuilder builder = new MeshBuilder { keepPrimitives = false };
        static readonly Material[][] defaults = new Material[FurnitureMesher.Styles][];
        /// <summary>A piece of furniture being dragged: drawn here (building space) instead of where the plan has it.</summary>
        internal static readonly Dictionary<(BuildingData, PartId), Matrix4x4> Dragging = new Dictionary<(BuildingData, PartId), Matrix4x4>();
        /// <summary>The building's dragged furniture drawn where its plan has it again.</summary>
        internal static void EndDrag(BuildingData d)
        {
            foreach (var k in new List<(BuildingData, PartId)>(Dragging.Keys)) if (k.Item1 == d) Dragging.Remove(k);
        }

        /// <summary>Drawn this frame (benches): items, draw calls.</summary>
        internal static int DrawnItems, DrawCalls;

        static PlanFurnitureDraw()
        {
            RenderPipelineManager.beginCameraRendering += (_, cam) => Draw(cam);
            Camera.onPreCull += cam => { if (GraphicsSettings.currentRenderPipeline == null) Draw(cam); };
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.ExitingPlayMode || s == PlayModeStateChange.EnteredEditMode) { live.Clear(); pools.Clear(); poolRoot = null; nextPlay = 0; } };
        }

        // ------------------------------------------------------------------ models and materials

        /// <summary>
        /// The default materials of a style (M9.8: each its own palette), slot by slot (wood, fabric, metal, accent, detail;
        /// never saved: a bake saves copies).
        /// </summary>
        internal static Material[] DefaultMaterials(int style = 0)
        {
            style = Mathf.Clamp(style, 0, FurnitureMesher.Styles - 1);
            if (defaults[style] != null && System.Array.TrueForAll(defaults[style], m => m != null)) return defaults[style];
            string named = FurnitureMesher.StyleNames[style];
            Material Make(string name, Color c, float metal, float smooth)
            {
                var m = new Material(BuilderSystem.DefaultMaterial(null)) { name = $"Basic Builder 3 • furniture {name} ({named})", hideFlags = HideFlags.HideAndDontSave, enableInstancing = true }; // M10.5b: our copies, drawn instanced
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                return m;
            }
            // M9.8: see-through glass (URP Lit's transparent surface; the built-in Standard shader's Transparent mode)
            Material Glass()
            {
                var m = Make("glass", new Color(0.78f, 0.88f, 0.93f, 0.32f), 0f, 0.92f); // M10.5a: a little more seen
                if (m.HasProperty("_Surface")) { m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); }
                if (m.HasProperty("_Mode")) { m.SetFloat("_Mode", 3f); m.EnableKeyword("_ALPHAPREMULTIPLY_ON"); }
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                return m;
            }
            defaults[style] = style switch
            {
                FurnitureMesher.Classic => new[] // mahogany, deep green velvet, brass, cream, burgundy
                {
                    Make("wood", new Color(0.4f, 0.2f, 0.12f), 0f, 0.5f),
                    Make("fabric", new Color(0.16f, 0.3f, 0.23f), 0f, 0.12f),
                    Make("metal", new Color(0.78f, 0.62f, 0.32f), 0.9f, 0.6f),
                    Make("accent", new Color(0.9f, 0.85f, 0.74f), 0f, 0.1f),
                    Make("detail", new Color(0.5f, 0.13f, 0.16f), 0f, 0.1f),
                    Glass(),
                },
                FurnitureMesher.Scandinavian => new[] // light oak, oatmeal, white, white, sage
                {
                    Make("wood", new Color(0.78f, 0.64f, 0.47f), 0f, 0.3f),
                    Make("fabric", new Color(0.72f, 0.7f, 0.65f), 0f, 0.05f),
                    Make("metal", new Color(0.92f, 0.92f, 0.9f), 0.2f, 0.4f),
                    Make("accent", new Color(0.95f, 0.95f, 0.93f), 0f, 0.05f),
                    Make("detail", new Color(0.55f, 0.62f, 0.52f), 0f, 0.05f),
                    Glass(),
                },
                _ => new[] // walnut, charcoal, black metal, off-white, ochre
                {
                    Make("wood", new Color(0.36f, 0.25f, 0.17f), 0f, 0.4f),
                    Make("fabric", new Color(0.3f, 0.31f, 0.33f), 0f, 0.08f),
                    Make("metal", new Color(0.12f, 0.12f, 0.13f), 0.6f, 0.5f),
                    Make("accent", new Color(0.9f, 0.89f, 0.86f), 0f, 0.1f),
                    Make("detail", new Color(0.72f, 0.55f, 0.25f), 0f, 0.1f),
                    Glass(),
                },
            };
            return defaults[style];
        }

        /// <summary>The model's mesh, made once for every piece of furniture with the same model.</summary>
        internal static Mesh MeshOf(PlanFurnitureModel m)
        {
            string key = KeyOf(m);
            long now = ++useClock; // a count, not a time: a loop making many models is all one moment
            if (meshes.TryGetValue(key, out var mesh) && mesh != null) { meshUsed[key] = now; return mesh; }
            FurnitureMesher.Build(builder, m);
            mesh = builder.ToMesh("Basic Builder 3 • " + m.type, null, false);
            mesh.hideFlags = HideFlags.HideAndDontSave;
            meshes[key] = mesh;
            meshUsed[key] = now;
            if (meshes.Count > MeshCap) LetMeshesGo(mesh);
            return mesh;
        }

        /// <summary>M9.8: how many models' meshes are kept before the least used of those no building shows go.</summary>
        internal static int MeshCap = 512;
        internal static int MeshCount => meshes.Count;
        internal static int MeshesLetGo;
        static readonly Dictionary<string, long> meshUsed = new Dictionary<string, long>();
        static long useClock;

        static void LetCachesGo()
        {
            foreach (var d in new List<BuildingData>(caches.Keys)) if (d == null) caches.Remove(d);
        }

        // the least used quarter of the meshes no building's furniture has (those it has are never let go)
        static void LetMeshesGo(Mesh made)
        {
            LetCachesGo();
            var inUse = new HashSet<Mesh> { made };
            foreach (var c in caches.Values) foreach (var it in c.items) if (it.mesh != null) inUse.Add(it.mesh);
            var old = new List<KeyValuePair<string, Mesh>>();
            foreach (var kv in meshes) if (kv.Value == null || !inUse.Contains(kv.Value)) old.Add(kv);
            old.Sort((a, b) => meshUsed[a.Key].CompareTo(meshUsed[b.Key]));
            int go = Mathf.Min(old.Count, Mathf.Max(1, meshes.Count - MeshCap * 3 / 4));
            for (int i = 0; i < go; i++)
            {
                if (old[i].Value != null) Object.DestroyImmediate(old[i].Value);
                meshes.Remove(old[i].Key);
                meshUsed.Remove(old[i].Key);
                MeshesLetGo++;
            }
        }

        /// <summary>A piece of furniture's materials: its own by slot, else the defaults.</summary>
        internal static Material[] MaterialsOf(PlanFurniture f)
        {
            var d = DefaultMaterials(f.model != null ? f.model.style : 0);
            var m = new Material[FurnitureMesher.Slots];
            for (int i = 0; i < m.Length; i++) m[i] = f.materials != null && i < f.materials.Count && f.materials[i] != null ? f.materials[i] : d[i];
            return m;
        }

        /// <summary>Where a piece of furniture is in its building's space (its floor's middle, turned), its model's size kept.</summary>
        internal static Matrix4x4 Pose(BuildingPlan p, PlanFurniture f)
        {
            BuildingPlanOps.FurniturePlace(p, f, out var at, out float yaw);
            int li = p.levels.FindIndex(l => l.id == f.level);
            float floor = li >= 0 ? p.levels[li].elevation : 0f;
            float y = f.anchor switch
            {
                FurnitureAnchor.Ceiling => floor + (li >= 0 ? PlanGeometry.ClearHeight(p, p.levels[li]) : 3f) - f.height - (f.source == FurnitureSource.Generated ? f.model.size.y : 0f),
                FurnitureAnchor.Free => f.height,
                _ => floor + f.height,
            };
            float scale = f.source == FurnitureSource.Prefab ? f.scale : 1f;
            return Matrix4x4.TRS(new Vector3(at.x, y, at.y), Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);
        }

        /// <summary>The building's furniture as shown (made again when its plan changed).</summary>
        internal static List<Item> Items(BuildingData d)
        {
            if (!caches.TryGetValue(d, out var c))
            {
                if (caches.Count >= 256 && caches.Count % 256 == 0) LetCachesGo(); // M9.8: none kept for a building that went
                caches[d] = c = new Cache();
            }
            if (c.revision == d.Revision) return c.items;
            c.revision = d.Revision;
            c.items.Clear();
            var p = PlanArrays.Resolved(d); // M9.8: with the arrays' copies
            if (p?.furniture == null) return c.items;
            int own = d.Plan.furniture?.Count ?? 0;
            for (int i = 0; i < p.furniture.Count; i++)
            {
                var f = p.furniture[i];
                var it = new Item { id = f.id, f = f, local = Pose(p, f), copy = i >= own };
                if (f.source == FurnitureSource.Generated)
                {
                    it.mesh = MeshOf(f.model);
                    it.mats = MaterialsOf(f);
                    it.bounds = it.mesh.bounds;
                    var subs = new List<int>();
                    for (int s = 0; s < it.mesh.subMeshCount; s++) if (it.mesh.GetIndexCount(s) > 0) subs.Add(s);
                    it.subs = subs.ToArray();
                }
                else it.bounds = PrefabBounds(f.prefab);
                c.items.Add(it);
            }
            return c.items;
        }

        static Bounds PrefabBounds(GameObject prefab)
        {
            if (prefab == null) return new Bounds(Vector3.up * 0.5f, Vector3.one);
            var b = new Bounds(Vector3.zero, Vector3.zero);
            bool any = false;
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var m = prefab.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var q = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(q, Vector3.zero); any = true; } else b.Encapsulate(q);
                }
            }
            return any ? b : new Bounds(Vector3.up * 0.5f, Vector3.one);
        }

        // ------------------------------------------------------------------ which buildings show their furniture

        static readonly HashSet<BuildingData> picked = new HashSet<BuildingData>();
        static (int active, int count) pickedFor = (int.MinValue, -1);

        static HashSet<BuildingData> Selected()
        {
            var now = (Selection.activeInstanceID, Selection.count); // as PlanMeshes tells a selection change
            if (pickedFor == now) return picked;
            pickedFor = now;
            picked.Clear();
            foreach (var go in Selection.gameObjects) { var d = go != null ? go.GetComponentInParent<BuildingData>() : null; if (d != null) picked.Add(d); }
            return picked;
        }

        /// <summary>Whether a camera shows the building's furniture (and with which selection rule).</summary>
        internal static bool Shows(BuildingData d, Camera cam)
        {
            if (d == null || !d.isActiveAndEnabled) return false;
            bool play = EditorApplication.isPlaying;
            bool selected = !play && Selected().Contains(d);
            var b = BoundsOf(d);
            float dist = Mathf.Sqrt(b.SqrDistance(cam.transform.position));
            if (!selected)
            {
                if (play ? dist > PlayRadius : !ShowNearby || dist > NearbyRadius) return false;
            }
            if (selected) return true;
            // never at LOD1 / LOD2 size, as the LODGroup measures it
            float k = cam.orthographic ? 1f / (2f * cam.orthographicSize) : 1f / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
            float h = cam.orthographic ? b.size.magnitude * k : b.size.magnitude * k / Mathf.Max(0.01f, Vector3.Distance(cam.transform.position, b.center));
            return h >= PlanLod.Lod1;
        }

        static readonly Dictionary<BuildingData, MeshRenderer> renderers = new Dictionary<BuildingData, MeshRenderer>();

        // M10.5b: the building's renderer found once (Show Nearby asks every building every frame)
        static Bounds BoundsOf(BuildingData d)
        {
            if (!renderers.TryGetValue(d, out var r) || r == null)
            {
                if (renderers.Count >= 4096) renderers.Clear();
                renderers[d] = r = d.GetComponent<MeshRenderer>();
            }
            return r != null ? r.bounds : new Bounds(d.transform.position, Vector3.one);
        }

        static IEnumerable<BuildingData> Candidates()
        {
            if (!EditorApplication.isPlaying && !ShowNearby)
            {
                foreach (var d in Selected()) yield return d;
                yield break;
            }
            foreach (var d in PlanMeshes.Buildings) if (d != null) yield return d;
        }

        // ------------------------------------------------------------------ drawing

        /// <summary>Benches: nothing drawn (a picture without the furniture, to see what it adds).</summary>
        internal static bool Off;

        /// <summary>
        /// M10.5b: the opaque pieces drawn instanced, one call per mesh, submesh, material and layer (at most 1023 a call);
        /// see-through materials (their order kept) and a material without instancing on (the user's asset never changed)
        /// piece by piece. Off: every piece by itself, as before (benches compare the two pictures).
        /// </summary>
        internal static bool Instancing = true;

        readonly struct Group : System.IEquatable<Group>
        {
            public readonly Mesh mesh; public readonly int sub; public readonly Material mat; public readonly int layer;
            public Group(Mesh mesh, int sub, Material mat, int layer) { this.mesh = mesh; this.sub = sub; this.mat = mat; this.layer = layer; }
            public bool Equals(Group o) => mesh == o.mesh && sub == o.sub && mat == o.mat && layer == o.layer;
            public override bool Equals(object o) => o is Group g && Equals(g);
            public override int GetHashCode() => System.HashCode.Combine(mesh.GetInstanceID(), sub, mat.GetInstanceID(), layer);
        }
        static readonly Dictionary<Group, List<Matrix4x4>> groups = new Dictionary<Group, List<Matrix4x4>>();
        static readonly Stack<List<Matrix4x4>> spare = new Stack<List<Matrix4x4>>();
        const int PerCall = 1023;

        static readonly Dictionary<Material, bool> batched = new Dictionary<Material, bool>();
        static readonly Plane[] planes = new Plane[6];

        // asked once a material (each second again: a material changed by hand); its tag a string, made every time it is asked
        static bool Batched(Material m)
        {
            if (m == null) return false;
            if (batched.TryGetValue(m, out bool on)) return on;
            on = m.enableInstancing && m.renderQueue < (int)RenderQueue.Transparent && m.GetTag("RenderType", false) != "Transparent";
            batched[m] = on;
            return on;
        }

        static void Draw(Camera cam)
        {
            if (Off) return;
            if (cam == null || cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if (cam.cameraType == CameraType.SceneView || cam == Camera.main || cam.cameraType == CameraType.Game) { DrawnItems = 0; DrawCalls = 0; }
            // M10.2a: from the constructor (its defaults: a rendering layer mask; an initializer's is 0, which URP draws for no camera)
            var rp = new RenderParams((Material)null) { camera = cam, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, worldBounds = new Bounds(Vector3.zero, Vector3.one * 1e5f) };
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            foreach (var d in Candidates())
            {
                if (!Shows(d, cam)) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, BoundsOf(d))) continue; // M10.5b: a house out of the view: none of its pieces
                var items = Items(d);
                if (items.Count == 0) continue;
                bool iso = PlanMeshes.Isolating(d, out var only); // M10.5a: an isolated level's furniture only
                var world = d.transform.localToWorldMatrix;
                int layer = d.gameObject.layer;
                foreach (var it in items)
                {
                    if (it.mesh == null || iso && it.f != null && it.f.level != only) continue;
                    var m = world * (Dragging.Count > 0 && Dragging.TryGetValue((d, it.id), out var drag) ? drag : it.local);
                    foreach (int s in it.subs)
                    {
                        var mat = it.mats[s];
                        if (Instancing && Batched(mat))
                        {
                            var g = new Group(it.mesh, s, mat, layer);
                            if (!groups.TryGetValue(g, out var list)) groups[g] = list = spare.Count > 0 ? spare.Pop() : new List<Matrix4x4>();
                            list.Add(m);
                            continue;
                        }
                        rp.material = mat;
                        rp.layer = layer;
                        Graphics.RenderMesh(rp, it.mesh, s, m);
                        DrawCalls++;
                    }
                    DrawnItems++;
                }
            }
            if (groups.Count == 0) return;
            foreach (var kv in groups)
            {
                rp.material = kv.Key.mat;
                rp.layer = kv.Key.layer;
                var list = kv.Value;
                for (int start = 0; start < list.Count; start += PerCall)
                {
                    Graphics.RenderMeshInstanced(rp, kv.Key.mesh, kv.Key.sub, list, Mathf.Min(PerCall, list.Count - start), start);
                    DrawCalls++;
                }
                list.Clear();
                spare.Push(list);
            }
            groups.Clear();
        }

        // ------------------------------------------------------------------ prefab instances (editor) and Play Mode objects

        static readonly HashSet<BuildingData> showing = new HashSet<BuildingData>();
        static readonly Dictionary<BuildingData, int> shownRevision = new Dictionary<BuildingData, int>();

        static double nextNearby, nextForget;

        static void Update()
        {
            var cam = EditorApplication.isPlaying ? Camera.main : SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            double clock = EditorApplication.timeSinceStartup;
            if (clock >= nextForget) { batched.Clear(); nextForget = clock + 1.0; }
            if (EditorApplication.isPlaying) { Play(cam); return; }
            // M10.5b: with Show Nearby every building is looked at: ten times a second is soon enough for prefab pieces
            if (ShowNearby) { if (clock < nextNearby) return; nextNearby = clock + 0.1; }
            // the editor: the prefab furniture of the buildings shown (in the last Scene View), made again when their plan changed
            var now = new HashSet<BuildingData>();
            if (cam != null) foreach (var d in Candidates()) if (Shows(d, cam)) now.Add(d);
            foreach (var d in new List<BuildingData>(showing))
                if (d == null || !now.Contains(d)) { if (d != null) Clear(d); showing.Remove(d); shownRevision.Remove(d); }
            foreach (var d in now)
            {
                if (shownRevision.TryGetValue(d, out int rev) && rev == d.Revision) continue;
                shownRevision[d] = d.Revision;
                showing.Add(d);
                Clear(d);
                Instances(d, HideFlags.HideAndDontSave);
            }
        }

        static void Clear(BuildingData d)
        {
            var t = d.transform.Find(HolderName);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }

        static Transform Holder(BuildingData d, HideFlags flags)
        {
            var go = new GameObject(HolderName) { hideFlags = flags, layer = d.gameObject.layer };
            go.transform.SetParent(d.transform, false);
            return go.transform;
        }

        // the prefab furniture placed as instances under a holder
        static void Instances(BuildingData d, HideFlags flags)
        {
            Transform holder = null;
            foreach (var it in Items(d))
            {
                if (it.f.source != FurnitureSource.Prefab || it.f.prefab == null) continue;
                holder ??= Holder(d, flags);
                var go = Object.Instantiate(it.f.prefab, holder);
                go.transform.localPosition = it.local.GetColumn(3);
                go.transform.localRotation = it.local.rotation;
                go.transform.localScale = Vector3.one * it.f.scale;
                if (flags != HideFlags.None) foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = flags;
            }
        }

        // ------------------------------------------------------------------ M9.8: Play Mode lifecycles

        /// <summary>Players besides the objects tagged Player: near any of them or the main camera, a house's furniture has its physics.</summary>
        internal static readonly List<Transform> Players = new List<Transform>();
        internal static int PoolMade, PoolReused;

        sealed class Live
        {
            public Transform holder;
            public bool awake;
            public readonly List<(GameObject go, object pool)> taken = new List<(GameObject, object)>();
            public readonly HashSet<PartId> kept = new HashSet<PartId>(); // its persistent prefabs, made once
        }
        static readonly Dictionary<BuildingData, Live> live = new Dictionary<BuildingData, Live>();
        static readonly Dictionary<object, Stack<GameObject>> pools = new Dictionary<object, Stack<GameObject>>();
        static readonly object BoxPool = "box", MeshPool = "mesh";
        static readonly List<Vector3> near = new List<Vector3>();
        static Transform poolRoot;
        static double nextPlay;

        // ten times a second: the houses within PlayRadius of the camera or a player get their furniture's physics, the others
        // give theirs back (the camera going never takes it from under a player)
        static void Play(Camera cam)
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < nextPlay) return;
            nextPlay = now + 0.1;
            near.Clear();
            if (cam != null) near.Add(cam.transform.position);
            foreach (var t in Players) if (t != null) near.Add(t.position);
            foreach (var go in GameObject.FindGameObjectsWithTag("Player")) near.Add(go.transform.position);
            foreach (var d in Candidates())
            {
                if (d.Plan?.furniture == null || d.Plan.furniture.Count == 0) continue;
                var r = d.GetComponent<MeshRenderer>();
                var b = r != null ? r.bounds : new Bounds(d.transform.position, Vector3.one);
                float nearest = float.PositiveInfinity;
                foreach (var q in near) nearest = Mathf.Min(nearest, b.SqrDistance(q));
                live.TryGetValue(d, out var l);
                // M9.9: made within PlayRadius (60 m), back to the pool past ReleaseRadius (75 m), as a baked house's in a player
                if (nearest <= PlayRadius * PlayRadius && (l == null || !l.awake)) Wake(d, l ?? (live[d] = new Live()));
                else if (nearest > ReleaseRadius * ReleaseRadius && l != null && l.awake) Sleep(l);
            }
        }

        static GameObject Take(object pool, System.Func<GameObject> make)
        {
            if (pools.TryGetValue(pool, out var s))
                while (s.Count > 0) { var go = s.Pop(); if (go != null) { PoolReused++; return go; } }
            PoolMade++;
            return make();
        }

        static GameObject Put(GameObject go, Item it, Transform holder)
        {
            go.transform.SetParent(holder, false);
            go.transform.localPosition = it.local.GetColumn(3);
            go.transform.localRotation = it.local.rotation;
            go.transform.localScale = Vector3.one * (it.f.source == FurnitureSource.Prefab ? it.f.scale : 1f);
            go.SetActive(true);
            return go;
        }

        static void Wake(BuildingData d, Live l)
        {
            l.awake = true;
            if (l.holder == null) l.holder = d.transform.Find(HolderName) ?? Holder(d, HideFlags.None);
            foreach (var it in Items(d))
            {
                if (it.f.source == FurnitureSource.Prefab)
                {
                    var prefab = it.f.prefab;
                    if (prefab == null) continue;
                    if (it.f.life == FurnitureLife.Persistent) { if (l.kept.Add(it.id)) Put(Object.Instantiate(prefab), it, l.holder); continue; }
                    l.taken.Add((Put(Take(prefab, () => Object.Instantiate(prefab)), it, l.holder), prefab));
                    continue;
                }
                if (it.f.collider == FurnitureCollider.None || it.f.collider == FurnitureCollider.Prefab || it.mesh == null) continue;
                bool mesh = it.f.collider == FurnitureCollider.Mesh;
                var c = Take(mesh ? MeshPool : BoxPool, () =>
                {
                    var g = new GameObject("collider");
                    if (mesh) g.AddComponent<MeshCollider>().convex = true; else g.AddComponent<BoxCollider>();
                    return g;
                });
                c.name = it.f.model.type.ToString();
                c.layer = d.gameObject.layer;
                Put(c, it, l.holder);
                if (mesh) c.GetComponent<MeshCollider>().sharedMesh = it.mesh;
                else { var bc = c.GetComponent<BoxCollider>(); bc.center = it.bounds.center; bc.size = it.bounds.size; }
                l.taken.Add((c, mesh ? MeshPool : BoxPool));
            }
        }

        static void Sleep(Live l)
        {
            l.awake = false;
            if (poolRoot == null) poolRoot = new GameObject("Basic Builder 3 • furniture pool").transform;
            foreach (var (go, pool) in l.taken)
            {
                if (go == null) continue;
                go.SetActive(false);
                go.transform.SetParent(poolRoot, false);
                if (!pools.TryGetValue(pool, out var s)) pools[pool] = s = new Stack<GameObject>();
                s.Push(go);
            }
            l.taken.Clear();
        }
    }
}
