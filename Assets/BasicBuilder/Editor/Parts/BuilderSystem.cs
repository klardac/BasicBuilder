using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Keeps the meshes of walls, floors, columns, stairs and railings in step with their settings. Any change in the editor (including
    /// undo / redo and level heights) is noticed; a part is rebuilt only when its signature changed (the signature
    /// each mesh was really built from is tracked, because undo restores settings but not meshes), so
    /// opening a scene never rewrites it. Openings are kept on their walls while they are moved.
    /// </summary>
    [InitializeOnLoad]
    internal static class BuilderSystem
    {
        const string MeshPrefix = "Builder ";
        static bool dirty = true;
        static readonly Dictionary<Mesh, Object> owners = new Dictionary<Mesh, Object>();
        static readonly Dictionary<Mesh, string> built = new Dictionary<Mesh, string>();
        static readonly Dictionary<int, List<string>> warnings = new Dictionary<int, List<string>>();
        static Material pipelineDefault;

        static BuilderSystem()
        {
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream _) => dirty = true;
            Undo.undoRedoPerformed += () => dirty = true;
            EditorApplication.update += Update;
            EditorSceneManager.sceneOpened += (s, m) => dirty = true;
            BuilderSettings.Changed += () => dirty = true;
        }

        public static void MarkDirty() => dirty = true;

        static void Update()
        {
            if (!dirty) return;
            dirty = false;
            RefreshAll();
        }

        public static void RefreshAll()
        {
            var stage = StageUtility.GetCurrentStageHandle();
            bool any = false;
            foreach (var w in stage.FindComponentsOfType<BuilderWall>()) any |= Refresh(w);
            foreach (var f in stage.FindComponentsOfType<BuilderFloor>()) any |= Refresh(f);
            foreach (var c in stage.FindComponentsOfType<BuilderColumn>()) any |= Refresh(c);
            foreach (var st in stage.FindComponentsOfType<BuilderStairs>()) any |= Refresh(st);
            foreach (var rl in stage.FindComponentsOfType<BuilderRailing>()) any |= Refresh(rl);
            if (any) SceneView.RepaintAll();
        }

        public static IReadOnlyList<string> Warnings(Object part) =>
            part != null && warnings.TryGetValue(part.GetInstanceID(), out var l) ? l : (IReadOnlyList<string>)System.Array.Empty<string>();

        // ------------------------------------------------------------------ walls

        /// <summary>A wall's resolved geometry (path, heights, openings), in its local space.</summary>
        internal sealed class WallInfo
        {
            public WallSpec spec;
            public WallPath path;
            public List<BuilderOpening> openings = new List<BuilderOpening>();
            public float Bottom => spec.bottom;
            public float Top => spec.top;
            public float XFront => spec.offset + spec.thickness * 0.5f;
            public float XBack => spec.offset - spec.thickness * 0.5f;
        }

        public static float WallHeight(BuilderWall w)
        {
            var level = w.GetComponentInParent<BuildingLevel>();
            if (!w.autoHeight || level == null) return Mathf.Max(0.05f, w.height);
            float above = level.transform.InverseTransformPoint(w.transform.position).y;
            return Mathf.Max(0.05f, LevelOps.ClearHeight(level) - above - w.baseOffset);
        }

        public static WallInfo Describe(BuilderWall w)
        {
            var spec = new WallSpec
            {
                path = PlanOps.ToNodes(w.points, w.closed),
                closed = w.closed && w.points.Count >= 3,
                thickness = Mathf.Max(0.01f, w.thickness),
                bottom = w.baseOffset,
                offset = PlanOps.CenterOffset(w.alignment, Mathf.Max(0.01f, w.thickness)),
            };
            spec.top = spec.bottom + WallHeight(w);
            var info = new WallInfo { spec = spec, path = new WallPath(spec.path, spec.closed) };
            foreach (var o in w.GetComponentsInChildren<BuilderOpening>())
                if (o.isActiveAndEnabled && o.Wall == w) info.openings.Add(o);
            return info;
        }

        /// <summary>The opening's hole in wall space.</summary>
        public static OpeningSpec OpeningSpecOf(BuilderOpening o, BuilderWall w, WallInfo info)
        {
            var wt = w.transform;
            var ot = o.transform;
            Vector3 c = wt.InverseTransformPoint(ot.TransformPoint(new Vector3(o.holeOffset.x, o.holeOffset.y + o.height * 0.5f, 0f)));
            Vector3 b = wt.InverseTransformPoint(ot.TransformPoint(new Vector3(o.holeOffset.x, o.holeOffset.y, 0f)));
            float s = info.path.Project(c, info.spec.offset, out _);
            return new OpeningSpec
            {
                s0 = s - o.width * 0.5f,
                s1 = s + o.width * 0.5f,
                v0 = b.y,
                v1 = b.y + o.height,
                kind = o.kind,
                shape = o.shape,
                rise = o.archRise,
                quarterSegments = o.smoothness,
                nicheDepth = o.nicheDepth,
                back = o.faceBack,
                source = o,
            };
        }

        /// <summary>
        /// Puts an opening back on its wall: centred in the thickness, facing out, inside the wall's length,
        /// a door standing on the wall's bottom. Returns true when it was moved.
        /// </summary>
        public static bool Snap(BuilderOpening o, BuilderWall w, WallInfo info)
        {
            if (!o.snapToWall || info.path.PieceCount == 0) return false;
            var wt = w.transform;
            Vector3 p = wt.InverseTransformPoint(o.transform.position);
            float s = info.path.Project(p, info.spec.offset, out _);
            float L = info.path.Length;
            if (!info.path.closed)
            {
                float half = o.width * 0.5f + 0.03f;
                s = L > 2f * half ? Mathf.Clamp(s, half - o.holeOffset.x, L - half - o.holeOffset.x) : L * 0.5f;
            }
            float y = o.kind == OpeningKind.Door ? info.Bottom - o.holeOffset.y : p.y;
            Vector3 pos = info.path.Position(s, info.spec.offset, y);
            Vector3 n = info.path.Normal(s, info.path.Piece(s)) * (o.faceBack ? -1f : 1f);
            Quaternion rot = Quaternion.LookRotation(n, Vector3.up);
            Vector3 worldPos = wt.TransformPoint(pos);
            Quaternion worldRot = wt.rotation * rot;
            if ((o.transform.position - worldPos).sqrMagnitude < 1e-10f && Quaternion.Angle(o.transform.rotation, worldRot) < 0.01f) return false;
            Undo.RecordObject(o.transform, "Move Opening");
            o.transform.SetPositionAndRotation(worldPos, worldRot);
            return true;
        }

        public static bool Refresh(BuilderWall w, bool force = false)
        {
            if (w == null || w.points.Count < 2) return false;
            var info = Describe(w);
            foreach (var o in info.openings) Snap(o, w, info);
            foreach (var o in info.openings) info.spec.openings.Add(OpeningSpecOf(o, w, info));

            var mats = WallMaterials(w);
            string sig = WallSignature(w, info.spec, mats);
            var mf = w.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, w, sig, w.signature)) return false;

            var mb = new MeshBuilder();
            var res = WallMesher.Build(mb, info.spec);
            warnings[w.GetInstanceID()] = res.warnings;
            Apply(w, mb, mats, WallMesher.SlotCount, w.generateCollider, "Wall");
            w.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(w);
            return true;
        }

        static Material[] WallMaterials(BuilderWall w)
        {
            var front = w.frontMaterial != null ? w.frontMaterial : DefaultMaterial(BuilderSettings.instance.wallMaterial);
            return new[]
            {
                front,
                w.backMaterial != null ? w.backMaterial : front,
                w.edgeMaterial != null ? w.edgeMaterial : front,
                w.jambMaterial != null ? w.jambMaterial : front,
            };
        }

        static string WallSignature(BuilderWall w, WallSpec spec, Material[] mats)
        {
            var sb = new StringBuilder("W");
            foreach (var p in w.points) Add(sb, p.position.x, p.position.y, p.radius, p.segments);
            Add(sb, spec.closed ? 1 : 0, spec.thickness, spec.bottom, spec.top, spec.offset, w.generateCollider ? 1 : 0);
            foreach (var o in spec.openings)
                Add(sb, o.s0, o.s1, o.v0, o.v1, (int)o.kind, (int)o.shape, o.rise, o.quarterSegments, o.nicheDepth, o.back ? 1 : 0);
            AddCommon(sb, mats);
            return Hash128.Compute(sb.ToString()).ToString();
        }

        // ------------------------------------------------------------------ floors

        public static float FloorThickness(BuilderFloor f)
        {
            var level = f.GetComponentInParent<BuildingLevel>();
            return f.autoThickness && level != null ? Mathf.Max(0.01f, level.SlabThickness) : Mathf.Max(0.01f, f.thickness);
        }

        public static bool Refresh(BuilderFloor f, bool force = false)
        {
            if (f == null || f.points.Count < 3) return false;
            var s = BuilderSettings.instance;
            var top = f.topMaterial != null ? f.topMaterial : DefaultMaterial(s.floorMaterial);
            var mats = new[] { top, f.bottomMaterial != null ? f.bottomMaterial : top, f.edgeMaterial != null ? f.edgeMaterial : top };
            float thick = FloorThickness(f);
            var sb = new StringBuilder("F");
            foreach (var p in f.points) Add(sb, p.position.x, p.position.y, p.radius, p.segments);
            Add(sb, thick, f.topOffset, f.generateCollider ? 1 : 0);
            AddCommon(sb, mats);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = f.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, f, sig, f.signature)) return false;

            var mb = new MeshBuilder();
            mb.EnsureSubmeshes(3);
            Shapes.Prism(mb, PlanOps.ToNodes(f.points, true), f.topOffset - thick, f.topOffset, sideSubmesh: 2, topSubmesh: 0, bottomSubmesh: 1);
            Apply(f, mb, mats, 3, f.generateCollider, "Floor");
            f.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(f);
            return true;
        }

        // ------------------------------------------------------------------ columns

        public static float ColumnHeight(BuilderColumn c)
        {
            var level = c.GetComponentInParent<BuildingLevel>();
            if (!c.autoHeight || level == null) return Mathf.Max(0.05f, c.height);
            float above = level.transform.InverseTransformPoint(c.transform.position).y;
            return Mathf.Max(0.05f, LevelOps.ClearHeight(level) - above);
        }

        public static ColumnSpec Describe(BuilderColumn c) => new ColumnSpec
        {
            section = c.section,
            width = Mathf.Max(0.02f, c.width),
            depth = Mathf.Max(0.02f, c.depth),
            cornerRadius = Mathf.Max(0f, c.cornerRadius),
            cornerSegments = Mathf.Max(1, c.cornerSegments),
            sides = Mathf.Max(3, c.sides),
            height = ColumnHeight(c),
            taper = c.taper,
            entasis = c.entasis,
            shaftSegments = Mathf.Max(1, c.shaftSegments),
            rings = new List<ColumnRing>(c.rings),
            capBottom = c.capBottom,
        };

        public static bool Refresh(BuilderColumn c, bool force = false)
        {
            if (c == null) return false;
            var spec = Describe(c);
            var shaft = c.material != null ? c.material : DefaultMaterial(BuilderSettings.instance.wallMaterial);
            var trim = c.trimMaterial != null ? c.trimMaterial : shaft;
            var mats = new[] { shaft, trim, c.capMaterial != null ? c.capMaterial : trim };
            var sb = new StringBuilder("C");
            Add(sb, (int)spec.section, spec.width, spec.depth, spec.cornerRadius, spec.cornerSegments, spec.sides, spec.height,
                spec.taper, spec.entasis, spec.shaftSegments, spec.capBottom ? 1 : 0, c.generateCollider ? 1 : 0);
            foreach (var r in spec.rings) Add(sb, (int)r.anchor, r.height, r.offset, r.radius, r.segments);
            AddCommon(sb, mats);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = c.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, c, sig, c.signature)) return false;

            var mb = new MeshBuilder();
            ColumnMesher.Build(mb, spec);
            Apply(c, mb, mats, ColumnMesher.SlotCount, c.generateCollider, "Column");
            c.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(c);
            return true;
        }

        // ------------------------------------------------------------------ stairs

        /// <summary>The stairs' rise: from its foot up to the next level's floor (or its own setting).</summary>
        public static float StairRise(BuilderStairs st)
        {
            var level = st.GetComponentInParent<BuildingLevel>();
            if (!st.autoRise || level == null) return Mathf.Max(0.05f, st.rise);
            float above = level.transform.InverseTransformPoint(st.transform.position).y;
            return Mathf.Max(0.05f, level.height - above);
        }

        public static StairSpec Describe(BuilderStairs st) => new StairSpec
        {
            modules = new List<StairModule>(st.modules),
            width = Mathf.Max(0.3f, st.width),
            going = Mathf.Max(0.1f, st.going),
            rise = StairRise(st),
            autoSteps = st.autoSteps,
            targetRiser = Mathf.Max(0.05f, st.targetRiser),
            style = st.style,
            slabThickness = Mathf.Max(0.02f, st.slabThickness),
            nosing = Mathf.Max(0f, st.nosing),
            nosingThickness = Mathf.Max(0.005f, st.nosingThickness),
            uTurnGap = Mathf.Max(0f, st.uTurnGap),
        };

        public static bool Refresh(BuilderStairs st, bool force = false)
        {
            if (st == null) return false;
            if (!st.modules.Exists(m => m.kind == StairModuleKind.Flight)) return false;
            var spec = Describe(st);
            var step = st.stepMaterial != null ? st.stepMaterial : DefaultMaterial(BuilderSettings.instance.floorMaterial);
            var side = st.sideMaterial != null ? st.sideMaterial : step;
            var mats = new[] { step, side, st.undersideMaterial != null ? st.undersideMaterial : side };
            var sb = new StringBuilder("S");
            foreach (var m in spec.modules) Add(sb, (int)m.kind, m.steps, m.depth, (int)m.turn);
            Add(sb, spec.width, spec.going, spec.rise, spec.autoSteps ? 1 : 0, spec.targetRiser, (int)spec.style, spec.slabThickness,
                spec.nosing, spec.nosingThickness, spec.uTurnGap, (int)st.colliderMode);
            AddCommon(sb, mats);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = st.GetComponent<MeshFilter>();
            var mc = st.GetComponent<MeshCollider>();
            bool rampOk = st.colliderMode != StairCollider.Ramp || mc != null && Owns(mc.sharedMesh, st);
            if (!force && UpToDate(mf.sharedMesh, st, sig, st.signature) && rampOk) return false;

            var mb = new MeshBuilder();
            StairMesher.Build(mb, spec);
            Apply(st, mb, mats, StairMesher.SlotCount, st.colliderMode != StairCollider.None, "Stairs");
            if (st.colliderMode == StairCollider.Ramp)
            {
                // a smooth collider over the flights, in its own mesh
                var rb = new MeshBuilder();
                StairMesher.Build(rb, spec, true);
                mc = st.GetComponent<MeshCollider>();
                var reuse = mc.sharedMesh != null && mc.sharedMesh != mf.sharedMesh && Owns(mc.sharedMesh, st) ? mc.sharedMesh : null;
                var ramp = rb.ToMesh(MeshPrefix + "Stairs Ramp " + st.name, null, false, reuse);
                owners[ramp] = st;
                mc.sharedMesh = null;
                mc.sharedMesh = ramp;
            }
            st.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(st);
            return true;
        }

        // ------------------------------------------------------------------ railings

        public static RailingSpec Describe(BuilderRailing rl)
        {
            var spec = new RailingSpec
            {
                closed = rl.stairs == null && rl.closed,
                height = Mathf.Max(0.3f, rl.height),
                railShape = rl.railShape,
                railWidth = Mathf.Max(0.01f, rl.railWidth),
                railHeight = Mathf.Max(0.01f, rl.railHeight),
                bottomRail = rl.bottomRail,
                bottomRailHeight = Mathf.Max(0f, rl.bottomRailHeight),
                postSize = Mathf.Max(0.01f, rl.postSize),
                postSpacing = Mathf.Max(0.3f, rl.postSpacing),
                infill = rl.infill,
                balusterShape = rl.balusterShape,
                balusterSize = Mathf.Max(0.005f, rl.balusterSize),
                balusterGap = Mathf.Max(0.03f, rl.balusterGap),
                panelThickness = Mathf.Max(0.005f, rl.panelThickness),
                barCount = Mathf.Max(1, rl.barCount),
            };
            if (rl.stairs != null)
            {
                var ss = Describe(rl.stairs);
                spec.going = ss.going;
                var st = rl.stairs.transform;
                var rt = rl.transform;
                foreach (var n in RailingMesher.FromStairs(ss, rl.side, rl.inset))
                {
                    var m = n;
                    m.p = rt.InverseTransformPoint(st.TransformPoint(n.p));
                    spec.path.Add(m);
                }
            }
            else spec.path = RailingMesher.FromPlan(rl.points, rl.closed && rl.points.Count >= 3);
            return spec;
        }

        public static bool Refresh(BuilderRailing rl, bool force = false)
        {
            if (rl == null) return false;
            var spec = Describe(rl);
            if (spec.path.Count < 2) return false;
            var rail = rl.railMaterial != null ? rl.railMaterial : DefaultMaterial(BuilderSettings.instance.wallMaterial);
            var post = rl.postMaterial != null ? rl.postMaterial : rail;
            var mats = new[] { rail, post, rl.infillMaterial != null ? rl.infillMaterial : post };
            var sb = new StringBuilder("R");
            foreach (var n in spec.path) Add(sb, n.p.x, n.p.y, n.p.z, n.hard ? 1 : 0, n.tangent.x, n.tangent.z, n.pitch ? 1 : 0);
            Add(sb, spec.closed ? 1 : 0, spec.height, (int)spec.railShape, spec.railWidth, spec.railHeight, spec.bottomRail ? 1 : 0,
                spec.bottomRailHeight, spec.postSize, spec.postSpacing, (int)spec.infill, (int)spec.balusterShape, spec.balusterSize,
                spec.balusterGap, spec.panelThickness, spec.barCount, spec.going, rl.generateCollider ? 1 : 0);
            AddCommon(sb, mats);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = rl.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, rl, sig, rl.signature)) return false;

            var mb = new MeshBuilder();
            RailingMesher.Build(mb, spec);
            Apply(rl, mb, mats, RailingMesher.SlotCount, rl.generateCollider, "Railing");
            rl.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(rl);
            return true;
        }

        // ------------------------------------------------------------------ shared

        static void Add(StringBuilder sb, params float[] values)
        {
            foreach (float v in values) sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(';');
        }

        static void AddCommon(StringBuilder sb, Material[] mats)
        {
            var s = BuilderSettings.instance;
            foreach (var m in mats)
            {
                var map = SurfaceUv.For(m);
                // asset ids, not instance ids: those change between sessions and would rebuild every wall on load
                if (m != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out string guid, out long local)) sb.Append(guid).Append('/').Append(local);
                else sb.Append(m != null ? m.name : "-");
                sb.Append(':');
                Add(sb, map.tileSize.x, map.tileSize.y, map.rotation, map.offset.x, map.offset.y);
            }
            sb.Append(s.lightmapUvs ? "L" : "-");
        }

        /// <summary>
        /// Whether the part's mesh was built from this signature. Undo and redo restore a part's settings and its
        /// saved signature but never its mesh, so the signature a mesh was really built from is kept here; the saved
        /// signature is trusted only for a mesh this session has not built yet (a scene that was just opened).
        /// </summary>
        static bool UpToDate(Mesh mesh, Object part, string sig, string saved)
        {
            if (!Owns(mesh, part)) return false;
            if (built.TryGetValue(mesh, out var b)) return b == sig;
            if (sig != saved) return false;
            built[mesh] = sig;
            return true;
        }

        static bool Owns(Mesh mesh, Object part)
        {
            if (mesh == null || EditorUtility.IsPersistent(mesh) || !mesh.name.StartsWith(MeshPrefix)) return false;
            if (owners.TryGetValue(mesh, out var o) && o != null && o != part) return false; // shared with a duplicate
            owners[mesh] = part;
            return true;
        }

        /// <summary>Writes the built mesh into the part's MeshFilter (reusing its own mesh), materials and collider.</summary>
        static void Apply(Component part, MeshBuilder mb, Material[] slotMaterials, int slots, bool collider, string kind)
        {
            // one submesh per distinct material
            var distinct = new List<Material>();
            var map = new int[slots];
            for (int i = 0; i < slots; i++)
            {
                int k = distinct.IndexOf(slotMaterials[i]);
                if (k < 0) { k = distinct.Count; distinct.Add(slotMaterials[i]); }
                map[i] = k;
            }
            mb.RemapSubmeshes(map, distinct.Count);
            var surfaces = new List<SurfaceUv>();
            foreach (var m in distinct) surfaces.Add(SurfaceUv.For(m));

            var mf = part.GetComponent<MeshFilter>();
            var mesh = Owns(mf.sharedMesh, part) ? mf.sharedMesh : null;
            mesh = mb.ToMesh(MeshPrefix + kind + " " + part.name, surfaces, BuilderSettings.instance.lightmapUvs, mesh);
            owners[mesh] = part;
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;

            var r = part.GetComponent<MeshRenderer>();
            var current = r.sharedMaterials;
            bool same = current.Length == distinct.Count;
            for (int i = 0; same && i < current.Length; i++) same = current[i] == distinct[i];
            if (!same) r.sharedMaterials = distinct.ToArray();

            var mc = part.GetComponent<MeshCollider>();
            if (collider)
            {
                if (mc == null) mc = part.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = null;
                mc.sharedMesh = mesh;
            }
            if (part.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(part.gameObject.scene);
        }

        /// <summary>The material for empty slots: the project's default, else the render pipeline's default.</summary>
        static Material DefaultMaterial(Material preferred)
        {
            if (preferred != null) return preferred;
            if (pipelineDefault == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                probe.hideFlags = HideFlags.HideAndDontSave;
                pipelineDefault = probe.GetComponent<MeshRenderer>().sharedMaterial;
                Object.DestroyImmediate(probe);
            }
            return pipelineDefault;
        }
    }
}
