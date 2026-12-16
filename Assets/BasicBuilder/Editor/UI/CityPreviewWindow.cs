using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// City Preview (Tools > Basic Builder > City Preview): the open scene's buildings drawn in a window of their own, each
    /// as much as its distance needs: near ones whole, then from outside only, then as a proxy (outer walls, roofs, floors
    /// and columns merged), far ones as a box (one at a time, instanced, or merged by region). Its own camera and preview
    /// scene: the Scene View, the Game view and the scene itself are not touched. A click selects the building in the scene.
    /// <para>Its frame rate is the window's own, not the Scene View's.</para>
    /// </summary>
    internal sealed class CityPreviewWindow : EditorWindow
    {
        internal enum Far { Boxes, Instanced, Regions }

        [MenuItem("Tools/Basic Builder/City Preview")]
        internal static CityPreviewWindow Open() => GetWindow<CityPreviewWindow>("City Preview");

        PreviewRenderUtility preview;
        internal Vector3 pivot;
        internal float yaw = 30f, pitch = 35f, distance = 300f;
        internal Far far = Far.Instanced;
        bool framed;
        readonly DetailView levels = new DetailView(new SimulatedDetail());
        SpatialGrid<GameObject> ownIndex;
        static Mesh cube;
        static readonly Dictionary<Material, Material> instancing = new Dictionary<Material, Material>();

        /// <summary>What the last frame drew.</summary>
        internal struct Frame
        {
            public double ms;
            public int full, exterior, proxy, box, draws, regions, merged;
        }

        internal Frame last;
        /// <summary>Time so far (ms) deciding the levels, listing what to draw, and rendering (for the stress bench).</summary>
        internal Vector3 split;
        /// <summary>What the last frame was drawn into.</summary>
        internal Texture LastTexture;
        double proxyMsThisFrame;
        /// <summary>Time a frame for making proxies (ms); the rest are drawn as boxes until their turn.</summary>
        internal static double ProxyBudgetMs = 8.0;

        void OnEnable()
        {
            preview = new PreviewRenderUtility();
            preview.camera.fieldOfView = 60f;
            preview.camera.nearClipPlane = 0.3f;
            preview.camera.farClipPlane = 6000f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.55f, 0.65f, 0.75f);
            preview.lights[0].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.Euler(50f, 30f, 0f);
            preview.ambientColor = new Color(0.35f, 0.35f, 0.38f);
            Selection.selectionChanged += Repaint;
            EditorSceneManager.sceneOpened += SceneOpened;
        }

        void SceneOpened(UnityEngine.SceneManagement.Scene s, OpenSceneMode m)
        {
            framed = false;
            ownIndex = null;
        }

        void OnDisable()
        {
            Selection.selectionChanged -= Repaint;
            EditorSceneManager.sceneOpened -= SceneOpened;
            preview?.Cleanup();
            preview = null;
            // the last City Preview closed: what it made in memory goes too (the Library keeps the proxies)
            if (Resources.FindObjectsOfTypeAll<CityPreviewWindow>().All(w => w == this))
            {
                ProxyCache.ClearMemory();
                CityRegions.Clear();
                foreach (var m in instancing.Values) if (m != null) DestroyImmediate(m);
                instancing.Clear();
            }
        }

        /// <summary>The buildings filed by place: the editor's own index, or (before any refresh) one made here.</summary>
        SpatialGrid<GameObject> Index()
        {
            if (BuilderSystem.RootIndex.Count > 0) return BuilderSystem.RootIndex;
            if (ownIndex == null)
            {
                ownIndex = new SpatialGrid<GameObject>(50f);
                foreach (var b in StageUtility.GetMainStageHandle().FindComponentsOfType<Building>())
                {
                    var rs = b.GetComponentsInChildren<Renderer>();
                    if (rs.Length == 0) continue;
                    var bounds = rs[0].bounds;
                    foreach (var r in rs) bounds.Encapsulate(r.bounds);
                    ownIndex.Register(b.gameObject, bounds);
                }
            }
            return ownIndex;
        }

        internal void FrameAll()
        {
            var bs = StageUtility.GetMainStageHandle().FindComponentsOfType<Building>();
            if (bs.Length == 0) return;
            var index = Index();
            Bounds all = default;
            bool any = false;
            foreach (var b in bs)
            {
                if (!index.TryGetBounds(b.gameObject, out var bb)) continue;
                if (!any) { all = bb; any = true; } else all.Encapsulate(bb);
            }
            if (!any) return;
            pivot = all.center;
            distance = all.extents.magnitude * 1.6f;
            framed = true;
        }

        /// <summary>The window's camera put where a Scene View's is (for the stress bench).</summary>
        internal void LookLike(SceneView v)
        {
            pivot = v.pivot;
            var e = v.rotation.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
            distance = v.cameraDistance;
            framed = true;
        }

        /// <summary>Proxies or regions were left to be made in the last frame.</summary>
        internal bool StillMaking => proxyMsThisFrame >= ProxyBudgetMs || CityRegions.LeftToMake > 0;

        void PlaceCamera()
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            preview.camera.transform.SetPositionAndRotation(pivot - rot * Vector3.forward * distance, rot);
        }

        void OnGUI()
        {
            if (preview == null) OnEnable();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                far = (Far)EditorGUILayout.EnumPopup(new GUIContent("Far Buildings", "Boxes: one draw each. Instanced: one draw per material for many. Regions: merged per 100 m region and material."), far, EditorStyles.toolbarPopup, GUILayout.Width(220));
                if (far == Far.Regions)
                {
                    int size = EditorGUILayout.IntPopup((int)CityRegions.Size, new[] { "50 m", "100 m", "200 m" }, new[] { 50, 100, 200 }, EditorStyles.toolbarPopup, GUILayout.Width(60));
                    if (size != (int)CityRegions.Size) CityRegions.Size = size;
                }
                if (GUILayout.Button("Frame All", EditorStyles.toolbarButton, GUILayout.Width(70))) FrameAll();
                if (GUILayout.Button("Show In Scene View", EditorStyles.toolbarButton, GUILayout.Width(120))) ShowInSceneView();
                GUILayout.FlexibleSpace();
                if (StillMaking) GUILayout.Label($"making proxies and regions… ({ProxyCache.InMemory} proxies, {CityRegions.Count} regions)", EditorStyles.miniBoldLabel);
                GUILayout.Label($"{last.ms:0.0} ms · full {last.full} · outside {last.exterior} · proxy {last.proxy} · box {last.box} · regions {last.regions} ({last.merged} buildings) · draws {last.draws}", EditorStyles.miniLabel);
            }
            var rect = GUILayoutUtility.GetRect(10f, 10000f, 10f, 10000f);
            if (!framed) FrameAll();
            Input(rect);
            if (Event.current.type == EventType.Repaint) Draw(rect, true);
        }

        void ShowInSceneView()
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) return;
            sv.LookAt(pivot, Quaternion.Euler(pitch, yaw, 0f), distance * Mathf.Tan(30f * Mathf.Deg2Rad));
        }

        Vector2 down;

        void Input(Rect rect)
        {
            var e = Event.current;
            if (!rect.Contains(e.mousePosition) && e.type != EventType.MouseDrag && e.type != EventType.MouseUp) return;
            switch (e.type)
            {
                case EventType.MouseDown:
                    down = e.mousePosition;
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (e.button == 1 || (e.button == 0 && e.alt)) { yaw += e.delta.x * 0.3f; pitch = Mathf.Clamp(pitch + e.delta.y * 0.3f, -10f, 89f); }
                    else if (e.button == 2 || e.button == 0)
                    {
                        var rot = Quaternion.Euler(pitch, yaw, 0f);
                        float k = distance * 0.002f;
                        pivot += rot * Vector3.left * e.delta.x * k + Vector3.ProjectOnPlane(rot * Vector3.up, Vector3.up).normalized * e.delta.y * k * 2f;
                    }
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp:
                    if (e.button == 0 && (e.mousePosition - down).sqrMagnitude < 9f) Pick(rect, e.mousePosition);
                    e.Use();
                    break;
                case EventType.ScrollWheel:
                    distance = Mathf.Clamp(distance * (1f + e.delta.y * 0.05f), 5f, 20000f);
                    e.Use();
                    Repaint();
                    break;
            }
        }

        /// <summary>The building under the mouse (by its bounds, the nearest), selected in the scene.</summary>
        void Pick(Rect rect, Vector2 mouse)
        {
            PlaceCamera();
            var v = new Vector2((mouse.x - rect.x) / rect.width, 1f - (mouse.y - rect.y) / rect.height);
            var ray = preview.camera.ViewportPointToRay(v);
            var index = Index();
            Building best = null;
            float bestD = float.MaxValue;
            foreach (var root in index.QueryFrustum(GeometryUtility.CalculateFrustumPlanes(preview.camera)))
            {
                if (root == null || !index.TryGetBounds(root, out var bb) || !bb.IntersectRay(ray, out float d) || d >= bestD) continue;
                var b = root.GetComponent<Building>();
                if (b == null) continue;
                best = b;
                bestD = d;
            }
            if (best == null) return;
            Selection.activeGameObject = best.gameObject;
            EditorGUIUtility.PingObject(best.gameObject);
        }

        static Mesh Cube
        {
            get
            {
                if (cube != null) return cube;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube = Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
                cube.hideFlags = HideFlags.HideAndDontSave;
                Object.DestroyImmediate(go);
                return cube;
            }
        }

        static Material Instancing(Material m)
        {
            if (m == null || m.enableInstancing) return m;
            if (!instancing.TryGetValue(m, out var copy) || copy == null)
                instancing[m] = copy = new Material(m) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            return copy;
        }

        static readonly Dictionary<Material, List<Matrix4x4>> boxes = new Dictionary<Material, List<Matrix4x4>>();

        /// <summary>One frame of the window into its texture (and onto the window when <paramref name="show"/>); its time in ms.</summary>
        internal double Draw(Rect rect, bool show)
        {
            var sw = Stopwatch.StartNew();
            proxyMsThisFrame = 0;
            var f = new Frame();
            preview.BeginPreview(rect, GUIStyle.none);
            PlaceCamera();
            var cam = preview.camera;
            var index = Index();
            var selected = new HashSet<Building>();
            foreach (var go in Selection.gameObjects) { var b = go != null ? go.GetComponentInParent<Building>() : null; if (b != null) selected.Add(b); }
            levels.Evaluate(cam, index, selected);
            levels.Process(double.MaxValue);
            split.x += (float)sw.Elapsed.TotalMilliseconds;
            double listFrom = sw.Elapsed.TotalMilliseconds;
            foreach (var l in boxes.Values) l.Clear();
            var inView = new List<Building>();
            foreach (var root in index.QueryFrustum(GeometryUtility.CalculateFrustumPlanes(cam)))
            {
                var b = root != null ? root.GetComponent<Building>() : null;
                if (b != null) inView.Add(b);
            }
            var regionBuildings = far == Far.Regions ? CityRegions.Take(inView, levels, selected, index, ProxyReady) : null;
            if (regionBuildings != null) f.merged = inView.Count(regionBuildings.Contains);
            foreach (var b in inView)
            {
                if (regionBuildings != null && regionBuildings.Contains(b)) continue;
                var look = BuildingLook.Of(b);
                switch (levels.LevelOf(b))
                {
                    case Detail.Full: DrawRenderers(look.all, ref f); f.full++; break;
                    case Detail.Exterior: DrawRenderers(look.outside, ref f); f.exterior++; break;
                    case Detail.Proxy:
                        if (DrawProxy(b, look, ref f)) f.proxy++;
                        else { Box(b, look); f.box++; }
                        break;
                    default: Box(b, look); f.box++; break;
                }
            }
            foreach (var kv in boxes)
            {
                if (kv.Value.Count == 0 || kv.Key == null) continue;
                if (far == Far.Boxes)
                    foreach (var m in kv.Value) { preview.DrawMesh(Cube, m, kv.Key, 0); f.draws++; }
                else
                {
                    var mat = Instancing(kv.Key);
                    for (int i = 0; i < kv.Value.Count; i += 1023)
                    {
                        int n = Mathf.Min(1023, kv.Value.Count - i);
                        Graphics.DrawMeshInstanced(Cube, 0, mat, kv.Value.GetRange(i, n), null, ShadowCastingMode.Off, false, 0, cam);
                        f.draws++;
                    }
                }
            }
            if (regionBuildings != null) f.regions = CityRegions.Draw(preview, ref f.draws);
            double renderFrom = sw.Elapsed.TotalMilliseconds;
            split.y += (float)(renderFrom - listFrom);
            preview.Render(true);
            var tex = preview.EndPreview();
            LastTexture = tex;
            split.z += (float)(sw.Elapsed.TotalMilliseconds - renderFrom);
            if (show) GUI.DrawTexture(rect, tex, ScaleMode.StretchToFill, false);
            f.ms = sw.Elapsed.TotalMilliseconds;
            last = f;
            // proxies or regions still to be made: another frame soon
            if (show && StillMaking) Repaint();
            return f.ms;
        }

        void DrawRenderers(Renderer[] rs, ref Frame f)
        {
            foreach (var r in rs)
            {
                if (r == null) continue;
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                var mats = r.sharedMaterials;
                var m = r.localToWorldMatrix;
                for (int i = 0; i < mesh.subMeshCount && i < mats.Length; i++)
                    if (mats[i] != null) { preview.DrawMesh(mesh, m, mats[i], i); f.draws++; }
            }
        }

        /// <summary>The building's proxy is there (made now if the frame has time left for it).</summary>
        bool ProxyReady(Building b)
        {
            var look = BuildingLook.Of(b);
            if (look.proxy != null && look.proxy.mesh != null) return true;
            if (proxyMsThisFrame >= ProxyBudgetMs) return false;
            var sw = Stopwatch.StartNew();
            ProxyCache.Get(b, look);
            proxyMsThisFrame += sw.Elapsed.TotalMilliseconds;
            return look.proxy != null && look.proxy.mesh != null;
        }

        bool DrawProxy(Building b, BuildingLook look, ref Frame f)
        {
            if (!ProxyReady(b)) return false;
            var e = look.proxy;
            var m = b.transform.localToWorldMatrix;
            for (int i = 0; i < e.materials.Length && i < e.mesh.subMeshCount; i++) { preview.DrawMesh(e.mesh, m, e.materials[i], i); f.draws++; }
            return true;
        }

        static void Box(Building b, BuildingLook look)
        {
            if (look.boxMaterial == null) return;
            if (!boxes.TryGetValue(look.boxMaterial, out var list)) boxes[look.boxMaterial] = list = new List<Matrix4x4>();
            list.Add(BoxMatrix(b, look));
        }

        internal static Matrix4x4 BoxMatrix(Building b, BuildingLook look) =>
            b.transform.localToWorldMatrix * Matrix4x4.TRS(look.local.center, Quaternion.identity, look.local.size);

        internal static Mesh BoxMesh => Cube;
    }
}
