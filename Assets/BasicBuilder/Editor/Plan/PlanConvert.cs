using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>What a 2.x building is to the 3.0 converter: what blocks it, what changes, what it has.</summary>
    internal sealed class ConversionReport
    {
        public string building;
        public readonly List<string> blockers = new List<string>();
        public readonly List<string> notes = new List<string>();
        public int levels, walls, openings, floors, holes, roofs, roofParts, stairs, railings, columns, arrays, cutters, anchored, kept;
        public string backup;
        public bool converted;

        public bool Supported => blockers.Count == 0;

        public string ToMarkdown()
        {
            var sb = new StringBuilder();
            sb.Append("## ").Append(building).Append(converted ? ": converted" : Supported ? ": can be converted" : ": not converted").Append('\n');
            sb.Append($"{levels} level(s), {walls} wall(s), {openings} opening(s), {floors} floor(s) with {holes} hole(s), {roofs} roof(s) with {roofParts} part(s), {stairs} stairs, {railings} railing(s), {columns} column(s), {cutters} cutter(s), {arrays} array(s); {anchored} object(s) anchored to their opening, {kept} kept as they are.\n");
            if (backup != null) sb.Append("Backup: ").Append(backup).Append('\n');
            foreach (var b in blockers) sb.Append("- blocks: ").Append(b).Append('\n');
            foreach (var n in notes) sb.Append("- note: ").Append(n).Append('\n');
            return sb.ToString();
        }
    }

    /// <summary>
    /// A5: a 2.43 building to a 3.0 one, never on its own: <see cref="Analyze"/> first (nothing changes), then
    /// <see cref="Convert"/> of a building with nothing blocking it: a backup prefab, checked; the same root GameObject (its
    /// name, place, tag, layer and what refers to it stay) gets the plan; window and door models and the user's objects stay,
    /// those in an opening anchored to it; the 2.x parts go. One Undo step; anything failing puts the scene back as it was.
    /// What 3.0 cannot hold yet blocks (mouldings, cutters, arrays, rugs, spiral stairs, a reference
    /// from outside to a part), so an unsupported building is left as it is.
    /// </summary>
    internal static class PlanConvert
    {
        static readonly HashSet<Type> Parts = new HashSet<Type>
        {
            typeof(Building), typeof(BuildingLevel), typeof(BuilderWall), typeof(BuilderOpening), typeof(BuilderFloor), typeof(BuilderFloorHole),
            typeof(BuilderRoof), typeof(BuilderRoofWindow), typeof(BuilderChimney), typeof(BuilderSolar), typeof(BuilderStairs), typeof(BuilderRailing),
            typeof(BuilderColumn), // M7.1
            typeof(BuilderArray), typeof(BuilderArrayCopy), // M7.2c: Line, Fit and Grid arrays of columns, walls, stairs and railings
            typeof(BuilderUv), // M7.5: on the building, a wall, a floor or a roof (else a blocker)
            typeof(BuilderMoulding), // M7.5: on its wall
            typeof(BuilderSpiralStairs), // M7.5: 3.0 spiral stairs, their railing a plan railing
            typeof(BuilderBooleanCutter), // M7.6c: upright boxes and cylinders on one level (else a blocker)
            typeof(BuilderRug), // M7.5: on its floor
        };
        // generators and bake hints: their parts are converted, their settings go (said in the report)
        static readonly HashSet<Type> Dropped = new HashSet<Type> { typeof(BuilderHouse), typeof(BuilderRoom), typeof(BuilderBakeScope) };
        static readonly HashSet<Type> Blocking = new HashSet<Type>
        {
            typeof(BuilderCutTarget), typeof(BuilderPlanImage),
        };

        // a 2.x part's Texture Tiling (UV) as a 3.0 UV override (off: none, or it is turned off)
        static PlanUv Uv(Component c) =>
            c.TryGetComponent<BuilderUv>(out var u) && u.enabled ? new PlanUv { on = true, scale = u.scale, rotation = u.rotation, offset = u.offset } : default;

        sealed class Found
        {
            public BuildingPlan plan;
            public readonly List<(BuilderOpening opening, PartId part)> anchored = new List<(BuilderOpening, PartId)>();
            public readonly List<GameObject> kept = new List<GameObject>();
            public readonly HashSet<Object> going = new HashSet<Object>(); // what the conversion removes
            public readonly Dictionary<BuildingLevel, PartId> levels = new Dictionary<BuildingLevel, PartId>(); // M7.5: plan images follow them
            public Bounds bounds;
            public bool hasBounds;
        }

        /// <summary>What converting <paramref name="b"/> would do; nothing changes.</summary>
        public static ConversionReport Analyze(Building b)
        {
            var r = new ConversionReport { building = b != null ? b.name : "(none)" };
            if (b != null) Describe(b, r);
            return r;
        }

        static string Name(Component c) => c.name + " (" + c.GetType().Name + ")";

        // M7.2c: why a 2.x array cannot be a 3.0 one (null: it can)
        static string ArrayBlocks(BuilderArray a)
        {
            if (a.GetComponentInParent<BuilderArrayCopy>(true) != null) return null;
            if (a.mode == ArrayMode.FillWall) return "3.0 has no fill-wall arrays yet";
            // M7.9a: a path on the level (no gap spacing, nothing up or down): a 3.0 path array
            if (a.mode == ArrayMode.Path && (a.gap || a.path.Exists(q => Mathf.Abs(q.y) > 1e-4f))) return "its path goes up or down, or is spaced by the gap between copies";
            var go = a.gameObject;
            bool ok = go.GetComponent<BuilderColumn>() != null || go.GetComponent<BuilderWall>() != null || go.GetComponent<BuilderStairs>() != null
                      || go.TryGetComponent(out BuilderRailing rl) && rl.stairs == null;
            return ok ? null : "3.0 arrays copy columns, walls, stairs and railings only";
        }

        static Found Describe(Building b, ConversionReport r)
        {
            var f = new Found();
            var root = b.transform;
            if (b.GetComponent<MeshRenderer>() != null || b.GetComponent<BuildingData>() != null) r.blockers.Add("the building's own object already has a mesh renderer or a 3.0 plan");
            if (PrefabUtility.IsPartOfPrefabInstance(b.gameObject)) r.blockers.Add("the building is in a prefab instance: unpack it, or convert it in its prefab"); // M7.6c
            if (Mathf.Abs(root.lossyScale.x - 1f) > 1e-4f || Mathf.Abs(root.lossyScale.y - 1f) > 1e-4f || Mathf.Abs(root.lossyScale.z - 1f) > 1e-4f) r.notes.Add("the building is scaled: its 3.0 plan is in its own (scaled) space");

            // ------------------------------------------------------------------ what is in it
            // what is in an opening (its model's leaves, the user's objects) goes with its model, kept and anchored
            var dropped = new Dictionary<Type, int>();
            var openingChildren = new HashSet<Transform>();
            foreach (var o in b.GetComponentsInChildren<BuilderOpening>(true))
                for (int i = 0; i < o.transform.childCount; i++)
                {
                    var c = o.transform.GetChild(i);
                    if (c.name != SimpleColliders.Name) openingChildren.Add(c);
                    else if (o.GetComponent<BuilderOpeningModel>() != null) r.notes.Add($"{o.name}: its model's colliders are not kept");
                }
            foreach (var t in b.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) { foreach (var c in t.GetComponents<Component>()) Check(c, true); continue; }
                if (Under(t, openingChildren, root)) continue;
                if (t.name == SimpleColliders.Name) { Going(t); continue; } // 2.x colliders: made again
                if (InColliders(t)) continue; // goes with its holder
                if (!IsPart(t))
                {
                    bool folder = false; // an object that only holds parts goes with them
                    foreach (var below in t.GetComponentsInChildren<Transform>(true)) if (below != t && IsPart(below)) { folder = true; break; }
                    if (folder) { Going(t); continue; }
                    // the user's own object among the parts: kept where it is, under the building
                    if (!Under(t, f.kept, root)) f.kept.Add(t.gameObject);
                    continue;
                }
                if (!t.gameObject.activeSelf) r.blockers.Add($"{t.name} is switched off: a part that is off would be lost");
                foreach (var c in t.GetComponents<Component>()) Check(c, false);
                Going(t);
            }

            bool InColliders(Transform t)
            {
                for (var x = t.parent; x != null && x != root; x = x.parent) if (x.name == SimpleColliders.Name) return true;
                return false;
            }

            bool IsPart(Transform t)
            {
                foreach (var c in t.GetComponents<Component>()) if (c != null && (Parts.Contains(c.GetType()) || Dropped.Contains(c.GetType()) || Blocking.Contains(c.GetType()))) return true;
                return t.name == SimpleColliders.Name;
            }

            void Check(Component c, bool atRoot)
            {
                if (c == null) { r.blockers.Add("a missing script on the building"); return; }
                var type = c.GetType();
                if (c is BuilderArray ba && ArrayBlocks(ba) is string why) { r.notes.Add($"{Name(c)}: {why}, so its copies become parts of their own"); return; }
                if (c is BuilderCutTarget) { r.blockers.Add($"{Name(c)} is an imported mesh cut by cutters: 3.0 cutters cut the building's own parts only"); return; }
                if (c is BuilderPlanImage) { r.blockers.Add($"{Name(c)} is inside the building: move it out (a plan image lies beside it, on its level)"); return; }
                if (c is BuilderRug ru0 && ru0.Floor == null) { r.blockers.Add($"{Name(c)} is on no floor: 3.0 rugs lie on their floors"); return; }
                if (c is BuilderMoulding bm && bm.Wall == null) { r.blockers.Add($"{Name(c)} is on no wall: 3.0 mouldings are on their walls"); return; }
                if (type == typeof(Transform) || Parts.Contains(type)) return;
                if (Blocking.Contains(type)) { r.blockers.Add($"{Name(c)}: 3.0 has no {type.Name.Replace("Builder", "").ToLowerInvariant()} yet"); return; }
                if (Dropped.Contains(type)) { dropped[type] = dropped.TryGetValue(type, out int n) ? n + 1 : 1; f.going.Add(c); return; }
                if (atRoot) return; // the root's own components stay (it stays)
                if (c is MeshFilter || c is MeshRenderer || c is Collider) return; // made again from the plan (an opening's: its model, kept)
                if ((c is BuilderOpeningModel || c is BuilderDoor) && c.GetComponent<BuilderOpening>() != null) return; // the model, kept
                r.blockers.Add($"{Name(c)} is on a part ({c.name}): 3.0 parts are not objects, so it would be lost");
            }

            void Going(Transform t)
            {
                f.going.Add(t.gameObject);
                foreach (var c in t.GetComponents<Component>()) if (c != null) f.going.Add(c);
                if (t.GetComponent<BuilderOpening>() == null) // a model is not part of the building's shape
                    foreach (var rd in t.GetComponents<Renderer>())
                        if (rd.enabled) { if (f.hasBounds) f.bounds.Encapsulate(rd.bounds); else { f.bounds = rd.bounds; f.hasBounds = true; } }
            }

            foreach (var kv in dropped) r.notes.Add($"{kv.Value} {kv.Key.Name}: the settings go (the parts they made are converted)");
            // M7.6c: a cutter outside the building that cuts it: its cut would be lost
            const CutterTargets parts = CutterTargets.Walls | CutterTargets.Floors | CutterTargets.Roofs | CutterTargets.OtherParts;
            if (f.hasBounds)
                foreach (var (c, cb) in BooleanOps.Current())
                    if (!c.transform.IsChildOf(root) && (c.targets & parts) != 0 && cb.Intersects(f.bounds))
                        r.blockers.Add($"{Name(c)} cuts the building from outside it: put it under the level it cuts to convert it");
            if (f.kept.Count > 0) r.notes.Add("kept as they are: " + string.Join(", ", f.kept.ConvertAll(k => k.name).GetRange(0, Math.Min(8, f.kept.Count))) + (f.kept.Count > 8 ? ", ..." : ""));
            f.going.Add(b);
            References(b, f, r);
            if (!r.Supported) return f;

            // ------------------------------------------------------------------ the plan
            var p = BuildingPlanOps.New();
            p.levels.Clear();
            p.theme = b.theme;
            p.uv = Uv(b);
            foreach (var u in b.GetComponentsInChildren<BuilderUv>(true))
                if (!(u.TryGetComponent<Building>(out _) || u.TryGetComponent<BuilderWall>(out _) || u.TryGetComponent<BuilderFloor>(out _) || u.TryGetComponent<BuilderRoof>(out _)
                    || u.TryGetComponent<BuilderStairs>(out _) || u.TryGetComponent<BuilderSpiralStairs>(out _) || u.TryGetComponent<BuilderRailing>(out _) || u.TryGetComponent<BuilderColumn>(out _)))
                    r.blockers.Add($"{Name(u)} has a UV override: 3.0 has them on the building, walls, floors, roofs, stairs, railings and columns");
            p.foundationDepth = b.foundationDepth;
            p.foundationMaterial = b.foundationMaterial;
            p.defaultLevelHeight = b.DefaultLevelHeight;
            p.defaultSlab = b.DefaultSlabThickness;
            var levelOf = new Dictionary<BuildingLevel, PlanLevel>();
            var levels = b.GetLevels();
            foreach (var l in levels)
            {
                float elevation = root.InverseTransformPoint(l.transform.position).y;
                var id = BuildingPlanOps.AddLevel(p, l.index, elevation, l.height, l.slabThickness);
                int at = p.levels.FindIndex(x => x.id == id);
                var pl = p.levels[at]; pl.manualElevation = !l.autoElevation; p.levels[at] = pl;
                levelOf[l] = pl;
                f.levels[l] = pl.id;
            }
            r.levels = levels.Count;
            if (levels.Count == 0) { r.blockers.Add("the building has no level"); return f; }
            PlanLevel LevelOf(Component c, out bool ok)
            {
                var l = c.GetComponentInParent<BuildingLevel>(true);
                ok = l != null && levelOf.ContainsKey(l);
                if (!ok) r.blockers.Add($"{Name(c)} is on no level");
                return ok ? levelOf[l] : default;
            }
            // building space of a part, which must stand upright and unscaled in it
            Matrix4x4 Space(Component c, out bool ok)
            {
                var m = root.worldToLocalMatrix * c.transform.localToWorldMatrix;
                Vector3 up = m.MultiplyVector(Vector3.up), x = m.MultiplyVector(Vector3.right);
                ok = Mathf.Abs(up.y - 1f) < 1e-4f && Mathf.Abs(x.magnitude - 1f) < 1e-4f && Mathf.Abs(up.magnitude - 1f) < 1e-4f;
                if (!ok) r.blockers.Add($"{Name(c)} is tilted or scaled: 3.0 parts stand upright");
                return m;
            }
            static Vector2 Plan(Matrix4x4 m, Vector2 q) { var w = m.MultiplyPoint3x4(new Vector3(q.x, 0f, q.y)); return new Vector2(w.x, w.z); }
            static float Yaw(Matrix4x4 m, Vector3 local) { var d = m.MultiplyVector(local); return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

            var wallIds = new Dictionary<BuilderWall, PartId>();
            var sources = new Dictionary<GameObject, PartId>(); // what a 2.x array may be on
            // a 2.x array's copy, made again by a 3.0 array (one 3.0 cannot make: a part of its own, as one with no array)
            static bool Copied(Component c) { var k = c.GetComponentInParent<BuilderArrayCopy>(true); return k != null && k.Source != null && ArrayBlocks(k.Source) == null; }
            foreach (var w in b.GetComponentsInChildren<BuilderWall>(true))
            {
                if (Copied(w)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(w, out bool lok);
                var m = Space(w, out bool sok);
                if (!lok || !sok) continue;
                var pts = new List<Vector2>();
                foreach (var q in w.points)
                {
                    pts.Add(Plan(m, q.position));
                    if (q.radius > 0f && q.segments != 8) r.blockers.Add($"{Name(w)} has a corner rounded in {q.segments} pieces: 3.0 rounds in 8");
                }
                var id = BuildingPlanOps.AddWall(p, level.id, pts, w.closed, w.thickness);
                if (id.IsNone) { r.blockers.Add($"{Name(w)} has too few corners"); continue; }
                sources[w.gameObject] = id;
                var pw = BuildingPlanOps.Wall(p, id);
                for (int i = 0; i < pw.corners.Count; i++) { var c = pw.corners[i]; c.radius = w.points[i].radius; pw.corners[i] = c; }
                pw.autoHeight = w.autoHeight; pw.height = w.height;
                pw.autoJoin = w.autoJoin;
                pw.uv = Uv(w);
                pw.baseOffset = w.baseOffset + m.MultiplyPoint3x4(Vector3.zero).y - level.elevation;
                pw.alignment = w.alignment;
                pw.frontMaterial = w.frontMaterial; pw.backMaterial = w.backMaterial; pw.edgeMaterial = w.edgeMaterial; pw.jambMaterial = w.jambMaterial;
                pw.wainscotMaterial = w.wainscotMaterial; pw.wainscotHeight = w.wainscotHeight; pw.wainscotSides = w.wainscotSides;
                pw.zones = new List<MaterialZone>(w.zones);
                foreach (var md in w.GetComponentsInChildren<BuilderMoulding>(true))
                {
                    if (md.Wall != w) continue;
                    if (!md.isActiveAndEnabled) { r.notes.Add($"{Name(md)} is turned off: it goes"); continue; }
                    if (md.profile.Count < 3) { r.notes.Add($"{Name(md)} has no profile: it goes"); continue; }
                    pw.mouldings.Add(new PlanMoulding
                    {
                        id = PartId.New(), anchor = md.anchor, heightOffset = md.height, profile = new List<MouldingPoint>(md.profile), sides = md.sides,
                        material = md.material, stopAtOpenings = md.stopAtOpenings, generateCollider = md.generateCollider,
                    });
                }
                wallIds[w] = id;
                r.walls++;

                var info = BuilderSystem.Describe(w);
                foreach (var o in w.GetComponentsInChildren<BuilderOpening>(true))
                {
                    if (o.Wall != w) continue;
                    if (o.shape != OpeningShape.Rectangle && o.smoothness != 4) r.blockers.Add($"{Name(o)} rounds in {o.smoothness} pieces: 3.0 rounds in 4");
                    var ot = o.transform;
                    Vector3 c = w.transform.InverseTransformPoint(ot.TransformPoint(new Vector3(o.holeOffset.x, o.holeOffset.y + o.height * 0.5f, 0f)));
                    Vector3 bot = w.transform.InverseTransformPoint(ot.TransformPoint(new Vector3(o.holeOffset.x, o.holeOffset.y, 0f)));
                    var at = Plan(m, new Vector2(c.x, c.z));
                    // its edge: the nearest one; along it from its start corner
                    int best = -1; float far = float.MaxValue, along = 0f;
                    for (int e = 0; e < pw.EdgeCount; e++)
                    {
                        Vector2 a = pw.corners[e].position, bb = pw.corners[(e + 1) % pw.corners.Count].position, ab = bb - a;
                        float len = ab.magnitude;
                        if (len < 1e-6f) continue;
                        float s = Mathf.Clamp(Vector2.Dot(at - a, ab / len), 0f, len);
                        float dist = Vector2.Distance(a + ab / len * s, at);
                        if (dist < far) { far = dist; best = e; along = s; }
                    }
                    if (best < 0 || far > w.thickness) { r.blockers.Add($"{Name(o)} is not on its wall"); continue; }
                    float bottom = bot.y - info.Bottom;
                    if (o.kind == OpeningKind.Door && Mathf.Abs(bottom) > 0.01f) r.blockers.Add($"{Name(o)} is a door {bottom:0.00} m above the wall's bottom: 3.0 doors stand on it");
                    var oid = BuildingPlanOps.AddOpening(p, id, pw.corners[best].edge, along, o.width, o.height, Mathf.Max(0f, bottom), o.kind);
                    int k = p.openings.FindIndex(x => x.id == oid);
                    var po = p.openings[k];
                    po.shape = o.shape; po.archRise = o.archRise; po.faceBack = o.faceBack; po.jambMaterial = o.jambMaterial;
                    po.trim = o.trim; po.trimSides = o.trimSides; po.trimWidth = o.trimWidth; po.trimDepth = o.trimDepth; po.trimMaterial = o.trimMaterial;
                    po.sill = o.sill; po.sillDepth = o.sillDepth; po.sillOverhang = o.sillOverhang; po.sillThickness = o.sillThickness;
                    po.nicheDepth = o.nicheDepth;
                    // its anchor (the 2.x opening's own place, where its models sit) from the hole, along the edge and up
                    if (o.holeOffset != Vector2.zero)
                    {
                        Vector3 pivot = w.transform.InverseTransformPoint(ot.position);
                        Vector2 a0 = pw.corners[best].position, ab0 = pw.corners[(best + 1) % pw.corners.Count].position - a0;
                        po.holeOffset = new Vector2(along - Vector2.Dot(Plan(m, new Vector2(pivot.x, pivot.z)) - a0, ab0.normalized), bot.y - pivot.y);
                    }
                    p.openings[k] = po;
                    r.openings++;
                    bool model = o.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null;
                    for (int i = 0; i < ot.childCount && !model; i++) model = ot.GetChild(i).name != SimpleColliders.Name;
                    if (model) { f.anchored.Add((o, oid)); r.anchored++; }
                }
            }

            int plainEdges = 0;
            foreach (var fl in b.GetComponentsInChildren<BuilderFloor>(true))
            {
                if (Copied(fl)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(fl, out bool lok);
                var m = Space(fl, out bool sok);
                if (!lok || !sok) continue;
                var pts = new List<Vector2>();
                foreach (var q in fl.points)
                {
                    pts.Add(Plan(m, q.position));
                    if (q.radius > 0f && q.segments != 8) r.blockers.Add($"{Name(fl)} has a corner rounded in {q.segments} pieces: 3.0 rounds in 8");
                }
                var id = BuildingPlanOps.AddFloor(p, level.id, pts);
                if (id.IsNone) { r.blockers.Add($"{Name(fl)} has too few corners"); continue; }
                var pf = BuildingPlanOps.Floor(p, id);
                for (int i = 0; i < pf.corners.Count; i++) { var c = pf.corners[i]; c.radius = fl.points[i].radius; pf.corners[i] = c; }
                pf.autoThickness = fl.autoThickness; pf.thickness = fl.thickness;
                pf.uv = Uv(fl);
                pf.topOffset = m.MultiplyPoint3x4(Vector3.zero).y - level.elevation + fl.topOffset;
                pf.topMaterial = fl.topMaterial; pf.bottomMaterial = fl.bottomMaterial; pf.edgeMaterial = fl.edgeMaterial;
                pf.stairwells = fl.stairwells; pf.headroom = fl.headroom; pf.stairwellMargin = fl.stairwellMargin;
                foreach (var ru in fl.GetComponentsInChildren<BuilderRug>(true))
                {
                    if (ru.Floor != fl) continue;
                    if (!ru.isActiveAndEnabled) { r.notes.Add($"{Name(ru)} is turned off: it goes"); continue; }
                    var rm = Space(ru, out bool rok);
                    if (!rok) continue;
                    var ro = rm.MultiplyPoint3x4(Vector3.zero);
                    pf.rugs.Add(new PlanRug
                    {
                        id = PartId.New(), at = new Vector2(ro.x, ro.z), rotation = Yaw(rm, Vector3.forward),
                        width = ru.width, depth = ru.depth, thickness = ru.thickness, cornerRadius = ru.cornerRadius, border = ru.border,
                        material = ru.material, borderMaterial = ru.borderMaterial,
                    });
                }
                if (fl.edgeMaterial == null) plainEdges++;
                foreach (var h in FloorHoles.Collect(fl, BuilderSystem.FloorThickness(fl), out _, out _))
                {
                    if (h.cutter != null) { r.blockers.Add($"{Name(fl)} is cut by {h.cutter.name}: 3.0 has no cutters yet"); continue; }
                    // a stairwell is made from the stairs in 3.0 (M4.2): it moves and goes with them
                    if (h.name != null && h.name.StartsWith("Stairwell")) { r.notes.Add($"{Name(fl)}: the stairwell {h.name} is made from the stairs"); continue; }
                    var hp = h.outline.ConvertAll(n => Plan(m, n.p));
                    if (!BuildingPlanOps.AddHole(p, id, hp).IsNone) r.holes++;
                }
                r.floors++;
            }

            if (plainEdges > 0) r.notes.Add($"{plainEdges} floor(s) with no edge material: their edges take their top's, not the faces of the walls on them as in 2.43");
            var stairIds = new Dictionary<BuilderStairs, PartId>();
            foreach (var st in b.GetComponentsInChildren<BuilderStairs>(true))
            {
                if (Copied(st)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(st, out bool lok);
                var m = Space(st, out bool sok);
                if (!lok || !sok) continue;
                var o = m.MultiplyPoint3x4(Vector3.zero);
                var id = BuildingPlanOps.AddStairs(p, level.id, new Vector2(o.x, o.z), Yaw(m, Vector3.forward));
                var ps = BuildingPlanOps.Stairs(p, id);
                ps.baseOffset = o.y - level.elevation;
                ps.modules = new List<StairModule>(st.modules);
                ps.width = st.width; ps.going = st.going; ps.autoRise = st.autoRise; ps.rise = st.rise; ps.autoSteps = st.autoSteps; ps.targetRiser = st.targetRiser;
                ps.style = st.style; ps.slabThickness = st.slabThickness; ps.nosing = st.nosing; ps.nosingThickness = st.nosingThickness; ps.uTurnGap = st.uTurnGap;
                ps.stepMaterial = st.stepMaterial; ps.sideMaterial = st.sideMaterial; ps.undersideMaterial = st.undersideMaterial;
                ps.uv = Uv(st);
                if (st.colliderMode != StairCollider.Ramp) r.notes.Add($"{Name(st)}: its collider becomes 3.0's ramp");
                stairIds[st] = id;
                sources[st.gameObject] = id;
                r.stairs++;
            }
            foreach (var sp in b.GetComponentsInChildren<BuilderSpiralStairs>(true))
            {
                if (Copied(sp)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(sp, out bool lok);
                var m = Space(sp, out bool sok);
                if (!lok || !sok) continue;
                var o = m.MultiplyPoint3x4(Vector3.zero);
                var id = BuildingPlanOps.AddSpiralStairs(p, level.id, new Vector2(o.x, o.z), Yaw(m, Vector3.forward));
                var ps = BuildingPlanOps.Stairs(p, id);
                ps.baseOffset = o.y - level.elevation;
                ps.autoRise = sp.autoRise; ps.rise = sp.rise; ps.targetRiser = sp.targetRiser;
                ps.spiral = new PlanSpiralSettings
                {
                    innerRadius = sp.columnRadius, outerRadius = sp.radius, totalAngle = sp.turn, clockwise = sp.clockwise,
                    centerPost = sp.column, postRadius = sp.columnRadius, stepThickness = sp.stepThickness,
                    collider = sp.colliderMode == StairCollider.None || (int)sp.colliderMode < 0 && !sp.generateCollider ? SpiralCollider.None
                        : sp.colliderMode == StairCollider.Ramp ? SpiralCollider.Ramp : SpiralCollider.Mesh,
                };
                ps.stepMaterial = sp.stepMaterial; ps.sideMaterial = sp.columnMaterial;
                ps.uv = Uv(sp);
                if (sp.railing)
                {
                    // 2.43's railing round the outside, as its mesher made it
                    var rl = BuildingPlanOps.Railing(p, BuildingPlanOps.AddRailing(p, level.id, null, false, id));
                    var d0 = new RailingSpec();
                    rl.side = PlanGeometry.SpiralSide(ps, true); rl.inset = 0.04f; rl.height = sp.railingHeight;
                    rl.railShape = RailingShape.Round; rl.bottomRail = false; rl.infill = RailingInfill.Balusters; rl.balusterShape = RailingShape.Round; rl.postSpacing = 100f;
                    rl.railWidth = d0.railWidth; rl.railHeight = d0.railHeight; rl.bottomRailHeight = d0.bottomRailHeight; rl.postSize = d0.postSize;
                    rl.balusterSize = d0.balusterSize; rl.balusterGap = d0.balusterGap; rl.panelThickness = d0.panelThickness; rl.barCount = d0.barCount;
                    rl.postCap = d0.postCap; rl.turnedBalusters = d0.turned;
                    rl.railMaterial = sp.railingMaterial != null ? sp.railingMaterial : sp.columnMaterial != null ? sp.columnMaterial : sp.stepMaterial;
                }
                // stairs a person cannot walk up are kept as they were, and said (M7.6a)
                foreach (var why in PlanGeometry.SpiralWalk(p, ps)) r.notes.Add($"{Name(sp)}: {why} Kept as it was.");
                sources[sp.gameObject] = id;
                r.stairs++;
            }
            foreach (var c in b.GetComponentsInChildren<BuilderColumn>(true))
            {
                if (Copied(c)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(c, out bool lok);
                var m = Space(c, out bool sok);
                if (!lok || !sok) continue;
                var o = m.MultiplyPoint3x4(Vector3.zero);
                var pc = new PlanColumn
                {
                    baseOffset = o.y - level.elevation, rotation = Yaw(m, Vector3.forward),
                    section = c.section, width = c.width, depth = c.depth, cornerRadius = c.cornerRadius, cornerSegments = c.cornerSegments, sides = c.sides,
                    autoHeight = c.autoHeight, height = c.height, taper = c.taper, entasis = c.entasis, shaftSegments = c.shaftSegments,
                    rings = new List<ColumnRing>(c.rings), capBottom = c.capBottom,
                    material = c.material, trimMaterial = c.trimMaterial, capMaterial = c.capMaterial,
                    uv = Uv(c),
                };
                var cid = BuildingPlanOps.AddColumn(p, level.id, new Vector2(o.x, o.z), pc);
                if (!cid.IsNone) { r.columns++; sources[c.gameObject] = cid; }
                if (c.colliderType == PartCollider.Mesh) r.notes.Add($"{Name(c)}: its Mesh collider becomes the building's colliders");
            }
            foreach (var rl in b.GetComponentsInChildren<BuilderRailing>(true))
            {
                if (Copied(rl)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(rl, out bool lok);
                var m = Space(rl, out bool sok);
                if (!lok || !sok) continue;
                PartId id;
                if (rl.stairs != null)
                {
                    if (!stairIds.TryGetValue(rl.stairs, out var sid)) { r.blockers.Add($"{Name(rl)} follows stairs of another building"); continue; }
                    id = BuildingPlanOps.AddRailing(p, level.id, null, false, sid, rl.side);
                }
                else
                {
                    var pts = new List<Vector2>();
                    foreach (var q in rl.points) pts.Add(Plan(m, q.position));
                    id = BuildingPlanOps.AddRailing(p, level.id, pts, rl.closed);
                    if (id.IsNone) { r.blockers.Add($"{Name(rl)} has too few corners"); continue; }
                    BuildingPlanOps.Railing(p, id).baseOffset = m.MultiplyPoint3x4(Vector3.zero).y - level.elevation;
                    r.notes.Add($"{Name(rl)}: its corners are kept in the building's space (its UVs start at the building's origin)");
                }
                var x = BuildingPlanOps.Railing(p, id);
                x.uv = Uv(rl);
                x.inset = rl.inset; x.height = rl.height; x.railShape = rl.railShape; x.railWidth = rl.railWidth; x.railHeight = rl.railHeight;
                x.bottomRail = rl.bottomRail; x.bottomRailHeight = rl.bottomRailHeight; x.postSize = rl.postSize; x.postCap = rl.postCap;
                x.turnedBalusters = rl.turnedBalusters; x.postSpacing = rl.postSpacing; x.infill = rl.infill; x.balusterShape = rl.balusterShape;
                x.balusterSize = rl.balusterSize; x.balusterGap = rl.balusterGap; x.panelThickness = rl.panelThickness; x.barCount = rl.barCount;
                x.railMaterial = rl.railMaterial; x.postMaterial = rl.postMaterial; x.infillMaterial = rl.infillMaterial;
                r.railings++;
                if (rl.stairs == null) sources[rl.gameObject] = id;
            }

            // M7.2c: a 2.x array's copies are made again by a 3.0 array of its part (its offsets in the building's plan)
            foreach (var ba in b.GetComponentsInChildren<BuilderArray>(true))
            {
                if (Copied(ba) || ArrayBlocks(ba) != null || !sources.TryGetValue(ba.gameObject, out var sid)) continue;
                var parent = ba.transform.parent;
                var toPlan = root.worldToLocalMatrix * (parent != null ? parent.localToWorldMatrix : Matrix4x4.identity);
                var offsets = ArrayOps.Offsets(ba, ArrayOps.Axis(ba.axis), ArrayOps.Axis(ba.axisB));
                var pa = new PlanArray { id = PartId.New(), sources = new List<PartId> { sid } };
                if (ba.mode == ArrayMode.Path)
                {
                    // M7.9a: from the original's pivot along its corners, spaced as 2.43 did (a corner reached: on the side ending there)
                    pa.type = ArrayType.Path;
                    var start = ba.transform.localPosition;
                    Vector2 P(Vector3 local) { var w = toPlan.MultiplyPoint3x4(local); return new Vector2(w.x, w.z); }
                    pa.path = new List<Vector2> { P(start) };
                    foreach (var q in ba.path) pa.path.Add(P(start + q));
                    pa.fitByCount = false;
                    pa.spacing = Mathf.Max(0.05f, ba.spacing);
                    pa.alongPath = ba.followPath;
                    pa.countX = offsets.Count + 1;
                    p.arrays.Add(pa);
                    r.arrays++;
                    continue;
                }
                if (ba.mode == ArrayMode.Grid)
                {
                    pa.type = ArrayType.Grid;
                    pa.countX = Mathf.Max(1, ba.count); pa.countY = Mathf.Max(1, ba.countB);
                    pa.step = pa.countX > 1 ? toPlan.MultiplyVector(offsets[0].offset) : Vector3.zero;
                    pa.secondStep = pa.countY > 1 ? toPlan.MultiplyVector(offsets[pa.countX - 1].offset) : Vector3.zero;
                }
                else
                {
                    pa.type = ArrayType.Linear;
                    pa.countX = offsets.Count + 1;
                    pa.step = offsets.Count > 0 ? toPlan.MultiplyVector(offsets[0].offset) : Vector3.zero;
                }
                p.arrays.Add(pa);
                r.arrays++;
            }

            // M7.6c: 2.x boolean cutters, upright boxes and cylinders on one level: 3.0 cutters, matched corner for corner
            var stacked = new List<PlanLevel>(p.levels);
            stacked.Sort((x, y) => x.elevation.CompareTo(y.elevation));
            foreach (var bc in b.GetComponentsInChildren<BuilderBooleanCutter>(true))
            {
                if (Copied(bc)) continue;
                if (!bc.isActiveAndEnabled) { r.notes.Add($"{Name(bc)} is turned off: it goes"); continue; }
                var cm = BooleanOps.Mesh(bc);
                string shape = cm != null && AssetDatabase.GetAssetPath(cm) == "Library/unity default resources" ? cm.name : null;
                if (shape != "Cube" && shape != "Cylinder") { r.blockers.Add($"{Name(bc)} cuts with {(cm == null ? "no mesh" : cm.name)}: 3.0 cutters are boxes, cylinders and prisms"); continue; }
                var level = LevelOf(bc, out bool lok);
                if (!lok) continue;
                var m = root.worldToLocalMatrix * bc.transform.localToWorldMatrix;
                Vector3 ax = m.GetColumn(0), ay = m.GetColumn(1), az = m.GetColumn(2);
                if (ay.normalized.y < 0.9999f || Mathf.Abs(ax.y) > 1e-4f || Mathf.Abs(az.y) > 1e-4f || Mathf.Abs(Vector3.Dot(ax.normalized, az.normalized)) > 1e-4f)
                { r.blockers.Add($"{Name(bc)} is tilted: 3.0 cutters stand upright"); continue; }
                var mb = cm.bounds;
                var centre = m.MultiplyPoint3x4(mb.center);
                float h = ay.magnitude * mb.size.y, y0 = centre.y - h * 0.5f, y1 = centre.y + h * 0.5f;
                // the levels it reaches (each from its floor's slab up to the next one's; the lowest and highest open): 3.0 cuts its own
                int reached = 0, first = -1, last = -1;
                for (int i = 0; i < stacked.Count; i++)
                {
                    float lo = i == 0 ? float.NegativeInfinity : stacked[i].elevation - stacked[i].slab;
                    float hi = i == stacked.Count - 1 ? float.PositiveInfinity : stacked[i + 1].elevation - stacked[i + 1].slab;
                    if (y1 > lo + 1e-3f && y0 < hi - 1e-3f) { reached++; if (first < 0) first = i; last = i; }
                }
                if (reached == 0) { r.blockers.Add($"{Name(bc)} reaches no level of the building"); continue; }
                // M7.9d: on the lowest level it reaches, up to the highest
                level = stacked[first];
                var t = bc.targets;
                CutTargetMode mode;
                if (t == CutterTargets.Walls) mode = CutTargetMode.AllWalls;
                else if (t == CutterTargets.Floors) mode = CutTargetMode.AllFloors;
                else if ((t & parts) == parts) mode = CutTargetMode.EntireLevel;
                else { r.blockers.Add($"{Name(bc)} cuts {t} only: a 3.0 cutter cuts the walls, the floors or every part of its level"); continue; }
                // its outline: the mesh's top corners in the building's plan, about its middle
                var rim = new List<Vector2>();
                foreach (var v in cm.vertices)
                {
                    if (v.y < mb.max.y - 1e-4f || new Vector2(v.x - mb.center.x, v.z - mb.center.z).sqrMagnitude < 1e-6f) continue;
                    var w = m.MultiplyPoint3x4(v) - centre;
                    var q = new Vector2(w.x, w.z);
                    if (!rim.Exists(x => (x - q).sqrMagnitude < 1e-8f)) rim.Add(q);
                }
                var pc = new PlanCutter
                {
                    id = PartId.New(), level = level.id, shape = shape == "Cube" ? PlanCutterShape.Box : PlanCutterShape.Cylinder, sides = shape == "Cube" ? 24 : rim.Count,
                    position = new Vector3(centre.x, centre.y - level.elevation, centre.z), size = new Vector3(ax.magnitude * mb.size.x, h, az.magnitude * mb.size.z),
                    targetMode = mode, material = bc.revealMaterial,
                    toLevel = last != first ? stacked[last].id : PartId.None,
                };
                // Span Levels when that is the volume it cut, else its own height (the volume kept)
                if (last != first)
                {
                    var span = new PlanCutter { level = pc.level, toLevel = pc.toLevel, heightMode = CutterHeight.SpanLevels };
                    PlanCutters.Span(p, span, out float s0, out float s1);
                    if (Mathf.Abs(s0 - y0) < 2e-3f && Mathf.Abs(s1 - y1) < 2e-3f) pc.heightMode = CutterHeight.SpanLevels;
                    r.notes.Add($"{Name(bc)} cuts {reached} levels: a 3.0 cutter up to the highest ({(pc.heightMode == CutterHeight.SpanLevels ? "Span Levels" : "Manual Height")})");
                }
                // turned as the 2.x one, its first corner where the mesh's is (a cylinder's corners may start elsewhere)
                float Fit(float turn)
                {
                    pc.rotation = turn;
                    var o = PlanCutters.Outline(pc);
                    if (o.Count != rim.Count) return float.MaxValue;
                    float worst = 0f;
                    foreach (var q in rim) { float near = float.MaxValue; foreach (var x in o) near = Mathf.Min(near, (x - q).sqrMagnitude); worst = Mathf.Max(worst, near); }
                    return worst;
                }
                float yaw = Yaw(m, Vector3.forward), turned = yaw, best = Fit(yaw);
                if (pc.shape == PlanCutterShape.Cylinder)
                    for (int i = 1; i < 128 && best > 1e-8f; i++) { float at = yaw + 360f / pc.sides * i / 128f, e = Fit(at); if (e < best) { best = e; turned = at; } }
                pc.rotation = turned;
                if (best > 1e-6f) { r.blockers.Add($"{Name(bc)}: its shape could not be matched by a 3.0 cutter"); continue; }
                if (bc.Mode != CutterMode.Boolean) r.notes.Add($"{Name(bc)}: its woven cut becomes a 3.0 cut (the same hole)");
                p.cutters.Add(pc);
                r.cutters++;
            }

            foreach (var rf in b.GetComponentsInChildren<BuilderRoof>(true))
            {
                if (Copied(rf)) continue; // a 2.x array's copy: made again from its array
                var level = LevelOf(rf, out bool lok);
                var m = Space(rf, out bool sok);
                if (!lok || !sok) continue;
                PartId id;
                bool follows = rf.wall != null && wallIds.ContainsKey(rf.wall) && rf.wall.closed;
                if (follows) id = BuildingPlanOps.AddRoofOn(p, wallIds[rf.wall], rf.type);
                else
                {
                    var pts = new List<Vector2>();
                    foreach (var q in rf.points) pts.Add(Plan(m, q.position));
                    id = BuildingPlanOps.AddRoof(p, level.id, pts, rf.type);
                }
                if (id.IsNone) { r.blockers.Add($"{Name(rf)} cannot be made in 3.0"); continue; }
                var pr = BuildingPlanOps.Roof(p, id);
                pr.uv = Uv(rf);
                pr.level = level.id;
                pr.type = rf.type; pr.pitch = rf.pitch; pr.overhang = rf.overhang; pr.thickness = rf.thickness; pr.turn = rf.turn; pr.fillGables = rf.fillGables;
                pr.gableThickness = rf.gableThickness; pr.ceiling = rf.ceiling; pr.gutters = rf.gutters; pr.downpipes = rf.downpipes; pr.ridgeTiles = rf.ridgeTiles; pr.parapet = rf.parapet;
                pr.roofMaterial = rf.roofMaterial; pr.undersideMaterial = rf.undersideMaterial; pr.edgeMaterial = rf.edgeMaterial; pr.gableMaterial = rf.gableMaterial; pr.gutterMaterial = rf.gutterMaterial;
                pr.raise = m.MultiplyPoint3x4(Vector3.zero).y - PlanGeometry.RoofBase(p, pr);
                if (Mathf.Abs(pr.raise) < 1e-4f) pr.raise = 0f;
                if (!rf.generateCollider) r.notes.Add($"{Name(rf)}: it gets a collider in 3.0");
                foreach (var w in rf.GetComponentsInChildren<BuilderRoofWindow>(true)) if (w.Roof == rf) RoofPart(w, RoofPartKind.Window, x => { x.width = w.width; x.depth = w.height; x.frameWidth = w.frameWidth; x.material = w.frameMaterial; x.second = w.glassMaterial; });
                foreach (var c in rf.GetComponentsInChildren<BuilderChimney>(true)) if (c.Roof == rf) RoofPart(c, RoofPartKind.Chimney, x =>
                {
                    x.width = c.width; x.depth = c.depth; x.overRidge = c.overRidge; x.down = c.down; x.pots = c.pots; x.material = c.material; x.second = c.capMaterial;
                    x.turn = Yaw(root.worldToLocalMatrix * c.transform.localToWorldMatrix, Vector3.forward);
                });
                foreach (var so in rf.GetComponentsInChildren<BuilderSolar>(true)) if (so.Roof == rf) RoofPart(so, RoofPartKind.Solar, x =>
                {
                    x.solar = so.kind; x.columns = so.columns; x.rows = so.rows; x.panelWidth = so.panelWidth; x.panelLength = so.panelLength; x.tilt = so.tilt;
                    x.material = so.panelMaterial; x.second = so.frameMaterial; x.third = so.tankMaterial;
                    x.turn = Yaw(root.worldToLocalMatrix * so.transform.localToWorldMatrix, Vector3.up); // on a flat roof: where its panels face
                });
                void RoofPart(Component part, RoofPartKind kind, Action<PlanRoofPart> set)
                {
                    var at = root.InverseTransformPoint(part.transform.position);
                    var rid = BuildingPlanOps.AddRoofPart(p, id, kind, new Vector2(at.x, at.z));
                    set(BuildingPlanOps.RoofPart(p, rid, out _));
                    r.roofParts++;
                }
                r.roofs++;
            }

            // the colliders: what most parts had
            int simple = 0, mesh = 0, none = 0;
            // a copy of each choice: analysing changes nothing
            foreach (var w in b.GetComponentsInChildren<BuilderWall>(true)) { var choice = w.colliderType; var c = SimpleColliders.Resolve(ref choice, w.generateCollider, true); if (c == PartCollider.Simple) simple++; else if (c == PartCollider.Mesh) mesh++; else none++; }
            p.colliders = none > simple && none > mesh ? PartCollider.None : mesh > simple ? PartCollider.Mesh : PartCollider.Simple;
            if (Math.Max(simple, Math.Max(mesh, none)) < simple + mesh + none) r.notes.Add($"the walls had different colliders: the building gets {p.colliders} for all");

            var problems = new List<string>();
            if (!BuildingPlanOps.Validate(p, problems)) foreach (var why in problems) r.blockers.Add("the plan: " + why);
            r.kept = f.kept.Count;
            f.plan = p;
            return f;
        }

        static bool Under(Transform t, IEnumerable<Transform> any, Transform root)
        {
            foreach (var a in any) for (var x = t; x != null && x != root; x = x.parent) if (x == a) return true;
            return false;
        }

        static bool Under(Transform t, List<GameObject> any, Transform root)
        {
            foreach (var a in any) for (var x = t; x != null && x != root; x = x.parent) if (x == a.transform) return true;
            return false;
        }

        // a reference from anything that stays (outside the building, or kept in it) to what goes: it would break.
        // shortcut: reads every component of the scene once per building, fine for a selection, slow for a whole town at once
        static void References(Building b, Found f, ConversionReport r)
        {
            var scene = b.gameObject.scene;
            if (!scene.IsValid()) return;
            foreach (var top in scene.GetRootGameObjects())
                foreach (var c in top.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || f.going.Contains(c) || c is Transform) continue;
                    var so = new SerializedObject(c);
                    var it = so.GetIterator();
                    while (it.NextVisible(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                        var v = it.objectReferenceValue;
                        if (c is BuilderPlanImage && v is BuildingLevel bl && bl.GetComponentInParent<Building>(true) == b) continue; // M7.5: put on its 3.0 level
                        if (v != null && f.going.Contains(v))
                            r.blockers.Add($"{c.name} ({c.GetType().Name}).{it.displayName} refers to {v.name} ({v.GetType().Name}), which the conversion removes");
                    }
                }
        }

        /// <summary>
        /// Converts <paramref name="b"/> when nothing blocks it (the report says what happened); the 3.0 building, or null. A
        /// checked backup comes first; one Undo step; a failure puts everything back.
        /// </summary>
        public static BuildingData Convert(Building b, out ConversionReport r)
        {
            r = new ConversionReport { building = b != null ? b.name : "(none)" };
            if (b == null) { r.blockers.Add("no building"); return null; }
            var f = Describe(b, r);
            if (!r.Supported) return null;
            var root = b.gameObject;

            // the backup, checked: it has every part the building has
            r.backup = HistoryOps.Backup(root, "Before 3.0 conversion", true);
            var saved = r.backup != null ? AssetDatabase.LoadAssetAtPath<GameObject>(r.backup) : null;
            if (saved == null || Count(saved) != Count(root)) { r.blockers.Add("the backup could not be checked: nothing was changed"); return null; }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            const string label = "Convert to 3.0";
            try
            {
                var d = Undo.AddComponent<BuildingData>(root);
                d.SetPlan(f.plan);
                EditorUtility.SetDirty(d);
                PlanMeshes.Build(d);
                var now = d.GetComponent<MeshRenderer>().bounds;
                if (f.hasBounds && (Vector3.Distance(now.min, f.bounds.min) > 0.03f || Vector3.Distance(now.max, f.bounds.max) > 0.03f))
                    throw new Exception($"the 3.0 building is not where the old one was (its bounds {now} against {f.bounds})");

                // M7.5: plan images on its levels lie on the 3.0 levels now
                foreach (var img in Object.FindObjectsByType<BuilderPlanImage>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (img.level == null || !f.levels.TryGetValue(img.level, out var lid)) continue;
                    Undo.RecordObject(img, label);
                    img.level = null; img.building = d; img.planLevel = lid;
                    PlanImageOps.Apply(img);
                }
                foreach (var go in f.kept) Undo.SetTransformParent(go.transform, root.transform, true, label);
                foreach (var (o, part) in f.anchored)
                {
                    // the opening's model (its frame mesh, its door, what is in it) as a plain object of its own on the opening
                    var go = new GameObject(o.name) { layer = o.gameObject.layer, tag = o.gameObject.tag };
                    Undo.RegisterCreatedObjectUndo(go, label);
                    // outside the building, in its scene: anchoring puts it under the building's Anchors
                    if (root.transform.parent != null) go.transform.SetParent(root.transform.parent, false);
                    else UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, root.scene);
                    go.transform.SetPositionAndRotation(o.transform.position, o.transform.rotation);
                    GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(o.gameObject));
                    if (o.TryGetComponent(out MeshFilter of) && of.sharedMesh != null)
                    {
                        go.AddComponent<MeshFilter>().sharedMesh = EditorUtility.IsPersistent(of.sharedMesh) ? of.sharedMesh : Own(of.sharedMesh);
                        if (o.TryGetComponent(out MeshRenderer or)) EditorUtility.CopySerialized(or, go.AddComponent<MeshRenderer>());
                    }
                    if (o.TryGetComponent(out BuilderDoor door)) EditorUtility.CopySerialized(door, go.AddComponent<BuilderDoor>()); // its leaves move with it
                    for (int i = o.transform.childCount - 1; i >= 0; i--)
                    {
                        var child = o.transform.GetChild(i);
                        if (child.name != SimpleColliders.Name) Undo.SetTransformParent(child, go.transform, true, label);
                    }
                    // meshes 2.x made (and would make again) become the scene's own
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null && !EditorUtility.IsPersistent(mf.sharedMesh) && mf.gameObject != go) { Undo.RecordObject(mf, label); mf.sharedMesh = Own(mf.sharedMesh); }
                    foreach (var mc in go.GetComponentsInChildren<MeshCollider>(true)) if (mc.sharedMesh != null && !EditorUtility.IsPersistent(mc.sharedMesh)) { Undo.RecordObject(mc, label); mc.sharedMesh = Own(mc.sharedMesh); }
                    if (Anchors.Attach(go, d, part, false) == null) throw new Exception($"{go.name} could not be anchored to its opening");
                }
                // the 2.x parts: their objects (under the root), then the root's own 2.x components
                var tops = new List<GameObject>();
                foreach (var o in f.going) if (o is GameObject go && go != root && !f.going.Contains(go.transform.parent.gameObject)) tops.Add(go);
                foreach (var go in tops) if (go != null) Undo.DestroyObjectImmediate(go); // what is under each goes with it (the kept are out of it)
                foreach (var c in root.GetComponents<Component>()) if (c != null && !(c is Building) && f.going.Contains(c)) Undo.DestroyObjectImmediate(c); // a house needs its building: it goes first
                Undo.DestroyObjectImmediate(b);
                if (root.GetComponent<Building>() != null) throw new Exception("the 2.x building could not be removed");
                Undo.SetCurrentGroupName(label);
                Undo.IncrementCurrentGroup();
                r.converted = true;
                return d;
            }
            catch (Exception e)
            {
                Undo.RevertAllDownToGroup(group);
                r.blockers.Add("the conversion failed and was undone: " + e.Message);
                return null;
            }
        }

        static Mesh Own(Mesh m)
        {
            var c = Object.Instantiate(m);
            c.name = m.name;
            c.hideFlags = HideFlags.None;
            return c;
        }

        static int Count(GameObject go)
        {
            int n = 0;
            foreach (var c in go.GetComponentsInChildren<Component>(true)) if (c != null && Parts.Contains(c.GetType())) n++;
            return n;
        }

        [MenuItem(DirectEdit.Menu + "Analyze selection for 3.0")]
        static void AnalyzeSelection()
        {
            var sb = new StringBuilder("# 3.0 conversion analysis\n\n");
            foreach (var go in Selection.gameObjects) if (go.TryGetComponent(out Building b)) sb.Append(Analyze(b).ToMarkdown()).Append('\n');
            Debug.Log(sb.ToString());
        }

        [MenuItem(DirectEdit.Menu + "Convert selection to 3.0")]
        static void ConvertSelection()
        {
            var sb = new StringBuilder("# 3.0 conversion\n\n");
            var buildings = new List<Building>();
            foreach (var go in Selection.gameObjects) if (go.TryGetComponent(out Building b)) buildings.Add(b);
            var ready = buildings.FindAll(b => Analyze(b).Supported);
            if (!EditorUtility.DisplayDialog("Convert to 3.0", $"{ready.Count} of {buildings.Count} selected building(s) can be converted (the others are left as they are; see the analysis). Each is backed up first and can be undone.", "Convert", "Cancel")) return;
            foreach (var b in buildings) { Convert(b, out var r); sb.Append(r.ToMarkdown()).Append('\n'); }
            Debug.Log(sb.ToString());
        }

        [MenuItem(DirectEdit.Menu + "Analyze selection for 3.0", true)]
        [MenuItem(DirectEdit.Menu + "Convert selection to 3.0", true)]
        static bool CanConvert()
        {
            foreach (var go in Selection.gameObjects) if (go.GetComponent<Building>() != null) return true;
            return false;
        }
    }
}
