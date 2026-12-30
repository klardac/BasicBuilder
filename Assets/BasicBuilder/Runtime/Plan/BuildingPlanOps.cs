using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Checks and edits of a <see cref="BuildingPlan"/>, with no GameObject, Undo or mesh: the editor wraps them in one Undo step.
    /// An edit that cannot keep every opening on its wall changes nothing and returns false.
    /// </summary>
    public static class BuildingPlanOps
    {
        /// <summary>A plan with a new building id and a ground floor.</summary>
        public static BuildingPlan New(float levelHeight = 3f, float slab = 0.2f)
        {
            var p = new BuildingPlan { building = PartId.New() };
            AddLevel(p, 0, 0f, levelHeight, slab);
            return p;
        }

        /// <summary>Brings an older plan up to <see cref="BuildingPlan.Current"/>. False (and the plan untouched) for a newer or unknown version.</summary>
        public static bool Upgrade(BuildingPlan p)
        {
            if (p == null || p.schema < 1 || p.schema > BuildingPlan.Current) return false;
            // one step per version, oldest first; each keeps every id
            if (p.schema == 1) { p.floors ??= new List<PlanFloor>(); p.schema = 2; } // 2: floors and rooms (the lists were not there)
            p.floors ??= new List<PlanFloor>();
            p.rooms ??= new List<PlanRoom>();
            p.roofs ??= new List<PlanRoof>();
            foreach (var w in p.walls) if (w != null) w.zones ??= new List<MaterialZone>(); // A3.2: not in older schema 2 plans
            p.stairs ??= new List<PlanStairs>(); // A4.2
            p.railings ??= new List<PlanRailing>();
            p.columns ??= new List<PlanColumn>(); // M7.1
            p.arrays ??= new List<PlanArray>(); // M7.2
            p.cutters ??= new List<PlanCutter>(); // M7.3
            foreach (var w in p.walls) if (w != null) w.faces ??= new List<PlanFace>(); // M6.5a
            foreach (var w in p.walls) if (w != null) w.mouldings ??= new List<PlanMoulding>(); // M7.5
            foreach (var f in p.floors) if (f != null) f.rugs ??= new List<PlanRug>();
            foreach (var r in p.roofs) if (r != null) r.parts ??= new List<PlanRoofPart>();
            p.furniture ??= new List<PlanFurniture>(); // M9.7
            foreach (var f in p.furniture) if (f != null) { f.model ??= new PlanFurnitureModel(); f.materials ??= new List<Material>(); }
            return true;
        }

        /// <summary>True when the plan can be read and edited; else the problems found.</summary>
        public static bool Validate(BuildingPlan p, List<string> problems = null)
        {
            int before = problems?.Count ?? 0;
            bool ok = true;
            void Bad(string why) { ok = false; problems?.Add(why); }
            if (p == null) { Bad("no plan"); return false; }
            if (p.schema < 1 || p.schema > BuildingPlan.Current) { Bad("schema " + p.schema + " is not 1.." + BuildingPlan.Current); return false; }
            if (p.building.IsNone) Bad("the building has no id");
            if (p.levels == null || p.walls == null || p.openings == null) { Bad("a part list is missing"); return false; }
            if (!(p.foundationDepth >= 0f && p.foundationDepth <= 100f)) Bad("the foundation depth " + p.foundationDepth + " is not 0..100 m");
            if (p.walls != null)
                foreach (var w in p.walls)
                    if (w?.mouldings != null)
                        foreach (var m in w.mouldings)
                        {
                            if (m == null || m.profile == null || m.profile.Count < 3 || !Finite(m.heightOffset) || m.edges == null) { Bad("a moulding of wall " + w.id + " is missing its profile or height"); continue; }
                            foreach (var e in m.edges) if (!w.corners.Exists(c => c.edge == e)) Bad("a moulding of wall " + w.id + " runs along an edge it does not have");
                        }
            if (p.floors != null)
                foreach (var f in p.floors)
                    if (f?.rugs != null)
                        foreach (var r in f.rugs)
                            if (r == null || !Finite(r.at.x) || !Finite(r.at.y) || !Finite(r.rotation) || !(r.width > 0f) || !(r.depth > 0f) || !(r.thickness > 0f) || !(r.cornerRadius >= 0f) || !(r.border >= 0f))
                                Bad("a rug on floor " + f.id + " has a bad size");
            bool UvBad(PlanUv u) => u.on && !(u.scale.x > 1e-3f && u.scale.y > 1e-3f && u.scale.x < 1e4f && u.scale.y < 1e4f && Finite(u.rotation) && Finite(u.offset.x) && Finite(u.offset.y));
            if (UvBad(p.uv) || p.walls != null && p.walls.Exists(w => UvBad(w.uv) || w.faces != null && w.faces.Exists(f => UvBad(f.uv))) || p.floors != null && p.floors.Exists(f => UvBad(f.uv)) || p.roofs != null && p.roofs.Exists(r => UvBad(r.uv))
                || p.stairs != null && p.stairs.Exists(s => UvBad(s.uv)) || p.railings != null && p.railings.Exists(r => UvBad(r.uv)) || p.columns != null && p.columns.Exists(c => UvBad(c.uv)))
                Bad("a UV override's scale is not above 0, or it is not a number");
            if (!(p.defaultLevelHeight >= 0.5f && p.defaultLevelHeight <= 100f) || !(p.defaultSlab >= 0f && p.defaultSlab <= 10f)) Bad("the new levels' height or slab is out of range");

            var seen = new HashSet<PartId>();
            void Id(PartId id, string what) { if (id.IsNone) Bad(what + " has no id"); else if (!seen.Add(id)) Bad(what + " " + id + " uses an id already taken"); }
            seen.Add(p.building);
            var levels = new HashSet<PartId>();
            foreach (var l in p.levels) { Id(l.id, "level"); levels.Add(l.id); if (!(l.height > 0f) || !Finite(l.elevation) || !(l.slab >= 0f)) Bad("level " + l.id + " has a bad size"); }
            var edges = new Dictionary<PartId, PartId>(); // edge -> wall
            foreach (var w in p.walls)
            {
                if (w == null || w.corners == null) { Bad("a wall is missing"); continue; }
                Id(w.id, "wall");
                if (!levels.Contains(w.level)) Bad("wall " + w.id + " is on no level");
                if (w.corners.Count < (w.closed ? 3 : 2)) Bad("wall " + w.id + " has too few corners");
                if (!(w.thickness > 0f) || !(w.height > 0f) || !Finite(w.baseOffset)) Bad("wall " + w.id + " has a bad size");
                if (!(w.wainscotHeight > 0f) || w.zones == null) Bad("wall " + w.id + " has a bad lower part or zone list");
                else foreach (var z in w.zones) if (!Finite(z.from) || !Finite(z.to) || !(z.height >= 0f)) Bad("a zone of wall " + w.id + " is not a number");
                for (int i = 0; i < w.corners.Count; i++)
                {
                    var c = w.corners[i];
                    Id(c.id, "corner");
                    if (!Finite(c.position.x) || !Finite(c.position.y) || !(c.radius >= 0f)) Bad("corner " + c.id + " is not a number");
                    if (i < w.EdgeCount) { Id(c.edge, "edge"); edges[c.edge] = w.id; }
                    else if (!c.edge.IsNone) Bad("the open end of wall " + w.id + " has an edge");
                }
            }
            // M7.6a: a moulding's and a rug's ids are parts' ids too (picked, selected, kept over edits)
            foreach (var w in p.walls) if (w?.mouldings != null) foreach (var m in w.mouldings) if (m != null) Id(m.id, "moulding");
            if (p.floors != null) foreach (var f in p.floors) if (f?.rugs != null) foreach (var r in f.rugs) if (r != null) Id(r.id, "rug");
            foreach (var o in p.openings)
            {
                Id(o.id, "opening");
                if (!edges.TryGetValue(o.edge, out var wall) || wall != o.wall) Bad("opening " + o.id + " is on no edge of its wall");
                if (!Finite(o.along) || !(o.width > 0f) || !(o.height > 0f) || !(o.bottom >= 0f)) Bad("opening " + o.id + " has a bad size");
                if (!(o.trimWidth >= 0f) || !(o.trimDepth >= 0f) || !(o.sillDepth >= 0f) || !(o.sillOverhang >= 0f) || !(o.sillThickness >= 0f)) Bad("opening " + o.id + " has a bad trim or sill");
                if (!(o.nicheDepth >= 0f && o.nicheDepth <= 10f) || !Finite(o.holeOffset.x) || !Finite(o.holeOffset.y)) Bad("opening " + o.id + " has a bad niche depth or hole offset");
            }
            if (p.floors == null || p.rooms == null || p.roofs == null) { Bad("the floor, room or roof list is missing"); return false; }
            var rooms = new HashSet<PartId>();
            foreach (var r in p.rooms)
            {
                if (r == null || r.sides == null) { Bad("a room is missing"); continue; }
                Id(r.id, "room");
                rooms.Add(r.id);
                if (!levels.Contains(r.level)) Bad("room " + r.id + " is on no level");
                if (r.sides.Count < 3) Bad("room " + r.id + " has too few sides");
                foreach (var s in r.sides) if (!edges.TryGetValue(s.edge, out var sw) || sw != s.wall) Bad("a side of room " + r.id + " is on no edge of its wall");
            }
            void Loop(List<PlanCorner> cs, string what, PartId owner, bool needed)
            {
                if (cs == null) { Bad(what + " " + owner + " has no corner list"); return; }
                if (cs.Count == 0 && !needed) return;
                if (cs.Count < 3) Bad(what + " " + owner + " has too few corners");
                foreach (var c in cs)
                {
                    Id(c.id, what + " corner"); Id(c.edge, what + " edge");
                    if (!Finite(c.position.x) || !Finite(c.position.y) || !(c.radius >= 0f)) Bad(what + " corner " + c.id + " is not a number");
                }
            }
            foreach (var f in p.floors)
            {
                if (f == null) { Bad("a floor is missing"); continue; }
                Id(f.id, "floor");
                if (!levels.Contains(f.level)) Bad("floor " + f.id + " is on no level");
                if (!(f.thickness > 0f) || !Finite(f.topOffset)) Bad("floor " + f.id + " has a bad size");
                switch (f.source)
                {
                    case OutlineSource.Independent: Loop(f.corners, "floor", f.id, true); break;
                    case OutlineSource.FollowWall:
                        var w = Wall(p, f.follow);
                        if (w == null || !w.closed || w.corners.Count < 3) Bad("floor " + f.id + " follows no closed wall");
                        Loop(f.corners, "floor", f.id, false);
                        break;
                    case OutlineSource.FollowRoom:
                        if (!rooms.Contains(f.follow)) Bad("floor " + f.id + " follows no room");
                        Loop(f.corners, "floor", f.id, false);
                        break;
                    default: Bad("floor " + f.id + " follows a kind of part this version does not have"); break;
                }
                if (f.holes == null) { Bad("floor " + f.id + " has no hole list"); continue; }
                foreach (var h in f.holes) { if (h == null) { Bad("a hole is missing"); continue; } Id(h.id, "hole"); Loop(h.corners, "hole", h.id, true); }
            }
            foreach (var r in p.roofs)
            {
                if (r == null) { Bad("a roof is missing"); continue; }
                Id(r.id, "roof");
                if (!levels.Contains(r.level)) Bad("roof " + r.id + " is on no level");
                if (!(r.thickness > 0f) || !(r.pitch >= 5f && r.pitch <= 70f) || !(r.overhang >= 0f) || !(r.gableThickness > 0f) || !Finite(r.raise) || !(r.parapet >= 0f && r.parapet < 100f)) Bad("roof " + r.id + " has a bad size");
                switch (r.source)
                {
                    case OutlineSource.Independent: Loop(r.corners, "roof", r.id, true); break;
                    case OutlineSource.FollowWall:
                        var w = Wall(p, r.follow);
                        if (w == null || !w.closed || w.corners.Count < 3) Bad("roof " + r.id + " follows no closed wall");
                        Loop(r.corners, "roof", r.id, false);
                        break;
                    case OutlineSource.FollowRoom:
                        if (!rooms.Contains(r.follow)) Bad("roof " + r.id + " follows no room");
                        Loop(r.corners, "roof", r.id, false);
                        break;
                    default: Bad("roof " + r.id + " follows a kind of part this version does not have"); break;
                }
                if (r.parts == null) { Bad("roof " + r.id + " has no part list"); continue; }
                foreach (var rp in r.parts)
                {
                    if (rp == null) { Bad("a roof part is missing"); continue; }
                    Id(rp.id, "roof part");
                    if (!Finite(rp.at.x) || !Finite(rp.at.y) || !Finite(rp.turn) || !(rp.width > 0f) || !(rp.depth > 0f) || !(rp.frameWidth > 0f) || !(rp.overRidge >= 0f) || !(rp.down >= 0f)
                        || rp.columns < 1 || rp.rows < 1 || !(rp.panelWidth > 0f) || !(rp.panelLength > 0f) || !Finite(rp.tilt) || (int)rp.kind < 0 || (int)rp.kind > 2) Bad("roof part " + rp.id + " has a bad size");
                }
            }
            if (p.stairs == null || p.railings == null) { Bad("the stairs or railing list is missing"); return false; }
            var stairs = new HashSet<PartId>();
            foreach (var st in p.stairs)
            {
                if (st == null || st.modules == null) { Bad("stairs are missing"); continue; }
                Id(st.id, "stairs");
                stairs.Add(st.id);
                if (!levels.Contains(st.level)) Bad("stairs " + st.id + " are on no level");
                if (!st.modules.Exists(m => m.kind == StairModuleKind.Flight)) Bad("stairs " + st.id + " have no flight");
                if (!Finite(st.position.x) || !Finite(st.position.y) || !Finite(st.rotation) || !Finite(st.baseOffset) || !(st.width > 0f) || !(st.going > 0f) || !(st.rise > 0f) || !(st.targetRiser > 0f)) Bad("stairs " + st.id + " have a bad size");
                if (st.kind == StairsKind.Spiral && SpiralProblem(st.spiral) is string why) Bad("spiral stairs " + st.id + ": " + why);
            }
            foreach (var rl in p.railings)
            {
                if (rl == null || rl.points == null) { Bad("a railing is missing"); continue; }
                Id(rl.id, "railing");
                if (!levels.Contains(rl.level)) Bad("railing " + rl.id + " is on no level");
                if (!rl.stairs.IsNone ? !stairs.Contains(rl.stairs) : rl.points.Count < 2) Bad("railing " + rl.id + " has no stairs and too few corners");
                foreach (var q in rl.points) if (!Finite(q.x) || !Finite(q.y)) Bad("a corner of railing " + rl.id + " is not a number");
                if (!(rl.height > 0f) || !(rl.postSpacing > 0f) || !(rl.balusterGap > 0f) || rl.barCount < 1 || !Finite(rl.baseOffset)) Bad("railing " + rl.id + " has a bad size");
            }
            if (p.columns != null)
                foreach (var c in p.columns)
                {
                    if (c == null || c.rings == null) { Bad("a column is missing"); continue; }
                    Id(c.id, "column");
                    if (!levels.Contains(c.level)) Bad("column " + c.id + " is on no level");
                    if (!Finite(c.position.x) || !Finite(c.position.y) || !Finite(c.rotation) || !Finite(c.baseOffset) || !(c.width > 0f) || !(c.depth > 0f) || !(c.height > 0f)
                        || !Finite(c.taper) || !Finite(c.entasis) || c.sides < 3 || c.cornerSegments < 1 || c.shaftSegments < 1 || (int)c.section < 0 || (int)c.section > 2) Bad("column " + c.id + " has a bad size");
                }
            if (p.furniture != null)
                foreach (var f in p.furniture)
                {
                    if (f == null || f.model == null) { Bad("a piece of furniture is missing"); continue; }
                    Id(f.id, "furniture");
                    if (!levels.Contains(f.level)) Bad("furniture " + f.id + " is on no level");
                    if ((int)f.anchor < 0 || (int)f.anchor > 3 || (int)f.source < 0 || (int)f.source > 1 || (int)f.collider < 0 || (int)f.collider > 3 || (int)f.model.type < 0 || (int)f.model.type > (int)FurnitureType.ShoeCabinet || (int)f.life < 0 || (int)f.life > 1)
                        Bad("furniture " + f.id + " has an unknown kind");
                    if (!Finite(f.position.x) || !Finite(f.position.y) || !Finite(f.height) || !Finite(f.rotation) || !Finite(f.along) || !Finite(f.offset) || !(f.scale > 0f)
                        || !(f.model.size.x > 0f) || !(f.model.size.y > 0f) || !(f.model.size.z > 0f)) Bad("furniture " + f.id + " has a bad size or place");
                    if (f.anchor == FurnitureAnchor.Wall && (Wall(p, f.wall) is var fw && (fw == null || EdgeStart(fw, f.edge) < 0))) Bad("furniture " + f.id + " is on no wall's edge");
                }
            if (p.cutters != null)
                foreach (var c in p.cutters)
                {
                    if (c == null || c.targets == null) { Bad("a cutter is missing"); continue; }
                    Id(c.id, "cutter");
                    if (!levels.Contains(c.level)) Bad("cutter " + c.id + " is on no level");
                    if (!c.toLevel.IsNone && !levels.Contains(c.toLevel)) Bad("cutter " + c.id + " cuts up to a level that is gone"); // M7.9d
                    if ((int)c.heightMode < 0 || (int)c.heightMode > 1) Bad("cutter " + c.id + " has a bad height mode");
                    if (!(c.size.x > 0f) || !(c.size.y > 0f) || !(c.size.z > 0f) || !Finite(c.size.x) || !Finite(c.size.y) || !Finite(c.size.z)
                        || !Finite(c.position.x) || !Finite(c.position.y) || !Finite(c.position.z) || !Finite(c.rotation) || c.sides < 3 || c.sides > 64
                        || (int)c.shape < 0 || (int)c.shape > 2 || (int)c.targetMode < 0 || (int)c.targetMode > 3) Bad("cutter " + c.id + " has a bad size");
                }
            if (p.arrays != null)
                foreach (var a in p.arrays)
                {
                    if (a == null || a.sources == null || a.excluded == null) { Bad("an array is missing"); continue; }
                    Id(a.id, "array");
                    if (a.type == ArrayType.Path && PathBad(a)) Bad("array " + a.id + " has a bad path");
                    // M7.9b: an opening's array: that opening alone, in a row (Linear) or filling its side; no prefab of the user's
                    bool opening = a.sources.Exists(s => p.openings.Exists(o => o.id == s));
                    if (a.type == ArrayType.FillWall && !opening) Bad("array " + a.id + " fills a wall with no opening");
                    if (opening && (a.sources.Count != 1 || a.type != ArrayType.Linear && a.type != ArrayType.FillWall || p.openings.Find(o => o.id == a.sources[0]).fill == OpeningFill.Prefab
                        || !Finite(a.spacing) || a.spacing < 0.01f && !(a.type == ArrayType.FillWall && a.fitByCount) || !Finite(a.startMargin) || !Finite(a.endMargin) || a.startMargin < 0f || a.endMargin < 0f))
                        Bad("array " + a.id + " of an opening is not one this opening can have");
                    if (a.countX < 1 || a.countY < 1 || a.countX * (long)a.countY > 100000 || (int)a.type < 0 || (int)a.type > 4
                        || !Finite(a.step.x) || !Finite(a.step.y) || !Finite(a.step.z) || !Finite(a.secondStep.x) || !Finite(a.secondStep.y) || !Finite(a.secondStep.z)
                        || !Finite(a.mirrorPoint.x) || !Finite(a.mirrorPoint.z) || !Finite(a.mirrorNormal.x) || !Finite(a.mirrorNormal.z)) Bad("array " + a.id + " has a bad size");
                }
            return ok && (problems == null || problems.Count == before);
        }

        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        // M7.9a: an open path needs two corners apart, a closed one three; a spacing and margins that make sense
        static bool PathBad(PlanArray a)
        {
            if (a.path == null || !Finite(a.spacing) || !Finite(a.startMargin) || !Finite(a.endMargin) || a.startMargin < 0f || a.endMargin < 0f || !a.fitByCount && a.spacing < 0.01f) return true;
            var distinct = new List<Vector2>();
            foreach (var q in a.path)
            {
                if (!Finite(q.x) || !Finite(q.y)) return true;
                if (!distinct.Exists(x => (x - q).sqrMagnitude < 1e-8f)) distinct.Add(q);
            }
            return distinct.Count < (a.closed ? 3 : 2);
        }

        public static PartId AddLevel(BuildingPlan p, int index, float elevation, float height = 3f, float slab = 0.2f)
        {
            var l = new PlanLevel { id = PartId.New(), index = index, elevation = elevation, height = height, slab = slab };
            p.levels.Add(l);
            return l.id;
        }

        /// <summary>
        /// A level's height (floor to floor): the levels above move up or down with it, so what stands on them (and stairs
        /// up to them) follows (M4.1).
        /// </summary>
        public static bool SetLevelHeight(BuildingPlan p, PartId level, float height)
        {
            int i = p.levels.FindIndex(l => l.id == level);
            if (i < 0 || !(height >= 0.5f)) return false;
            var l = p.levels[i];
            l.height = height; p.levels[i] = l;
            Stack(p);
            return true;
        }

        /// <summary>
        /// Auto Elevation (M7.4), as 2.43's: by number, the ground level (the first numbered 0 or up) at 0 and each level above
        /// on the one below it; a basement under the one above it. A level with <see cref="PlanLevel.manualElevation"/> stays
        /// where it is (and those stacked on it follow it).
        /// </summary>
        public static void Stack(BuildingPlan p)
        {
            var order = new List<int>(p.levels.Count);
            for (int i = 0; i < p.levels.Count; i++) order.Add(i);
            order.Sort((a, b) => p.levels[a].index.CompareTo(p.levels[b].index));
            int g = 0;
            while (g < order.Count && p.levels[order[g]].index < 0) g++;
            void At(int k, float e) { var l = p.levels[order[k]]; if (!l.manualElevation) { l.elevation = e; p.levels[order[k]] = l; } }
            for (int k = g; k < order.Count; k++) At(k, k == g ? 0f : p.levels[order[k - 1]].elevation + p.levels[order[k - 1]].height);
            for (int k = g - 1; k >= 0; k--) At(k, (k + 1 < order.Count ? p.levels[order[k + 1]].elevation : 0f) - p.levels[order[k]].height);
        }

        /// <summary>Every level on Auto Elevation and stacked (the user's own: closes the gaps left, undoes elevations set by hand).</summary>
        public static void StackAll(BuildingPlan p)
        {
            for (int i = 0; i < p.levels.Count; i++) { var l = p.levels[i]; l.manualElevation = false; p.levels[i] = l; }
            Stack(p);
        }

        /// <summary>A level on top of the building (<paramref name="above"/>) or under it, with the building's new-level height and slab, stacked.</summary>
        public static PartId AddLevel(BuildingPlan p, bool above)
        {
            int index = 0;
            float elevation = 0f;
            if (p.levels.Count > 0)
            {
                var edge = p.levels[0];
                foreach (var l in p.levels) if (above ? l.index > edge.index : l.index < edge.index) edge = l;
                index = above ? edge.index + 1 : Mathf.Min(-1, edge.index - 1);
                elevation = above ? edge.elevation + edge.height : edge.elevation - p.defaultLevelHeight;
            }
            var id = AddLevel(p, index, elevation, p.defaultLevelHeight, p.defaultSlab);
            Stack(p);
            return id;
        }

        public static PartId AddWall(BuildingPlan p, PartId level, IList<Vector2> points, bool closed, float thickness = 0.2f)
        {
            if (points == null || points.Count < (closed ? 3 : 2) || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            var w = new PlanWall { id = PartId.New(), level = level, closed = closed, thickness = thickness };
            for (int i = 0; i < points.Count; i++)
                w.corners.Add(new PlanCorner { id = PartId.New(), position = points[i], edge = closed || i < points.Count - 1 ? PartId.New() : PartId.None });
            p.walls.Add(w);
            return w.id;
        }

        public static PlanWall Wall(BuildingPlan p, PartId id) => p.walls.Find(w => w.id == id);

        /// <summary>The index of the corner an edge leaves from, or -1.</summary>
        public static int EdgeStart(PlanWall w, PartId edge)
        {
            if (edge.IsNone) return -1;
            for (int i = 0; i < w.EdgeCount; i++) if (w.corners[i].edge == edge) return i;
            return -1;
        }

        static Vector2 Pos(PlanWall w, int i) => w.corners[(i % w.corners.Count + w.corners.Count) % w.corners.Count].position;

        public static float EdgeLength(PlanWall w, int start) => Vector2.Distance(Pos(w, start), Pos(w, start + 1));

        /// <summary>The plan point of an opening's middle.</summary>
        /// <summary>A niche's depth: its own, else 2.43's 0.1 m.</summary>
        public static float NicheDepth(PlanOpening o) => o.nicheDepth > 0f ? o.nicheDepth : 0.1f;

        public static Vector2 OpeningPoint(PlanWall w, PlanOpening o)
        {
            int i = EdgeStart(w, o.edge);
            Vector2 a = Pos(w, i), b = Pos(w, i + 1);
            float len = Vector2.Distance(a, b);
            return len < 1e-6f ? a : a + (b - a) * (o.along / len);
        }

        public static PartId AddOpening(BuildingPlan p, PartId wall, PartId edge, float along, float width, float height, float bottom = 0f, OpeningKind kind = OpeningKind.Window)
        {
            var w = Wall(p, wall);
            if (w == null || EdgeStart(w, edge) < 0) return PartId.None;
            var o = new PlanOpening
            {
                id = PartId.New(), wall = wall, edge = edge, along = along, width = width, height = height, bottom = kind == OpeningKind.Door ? 0f : bottom, kind = kind,
                // 2.43's trim and sill sizes, ready for when they are turned on
                trimWidth = 0.08f, trimDepth = 0.03f, sillDepth = 0.03f, sillOverhang = 0.04f, sillThickness = 0.05f,
            };
            p.openings.Add(o);
            return o.id;
        }

        public static bool RemoveOpening(BuildingPlan p, PartId id) => p.openings.RemoveAll(o => o.id == id) > 0;

        // ------------------------------------------------------------------ floors

        static List<PlanCorner> Corners(IList<Vector2> points)
        {
            var r = new List<PlanCorner>(points.Count);
            foreach (var q in points) r.Add(new PlanCorner { id = PartId.New(), position = q, edge = PartId.New() });
            return r;
        }

        /// <summary>A floor with corners of its own.</summary>
        public static PartId AddFloor(BuildingPlan p, PartId level, IList<Vector2> points)
        {
            if (points == null || points.Count < 3 || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            var f = new PlanFloor { id = PartId.New(), level = level, source = OutlineSource.Independent, corners = Corners(points) };
            p.floors.Add(f);
            return f.id;
        }

        /// <summary>A floor under a closed wall, reaching its outer face and moving with it.</summary>
        public static PartId AddFloorUnder(BuildingPlan p, PartId wall)
        {
            var w = Wall(p, wall);
            if (w == null || !w.closed || w.corners.Count < 3) return PartId.None;
            var f = new PlanFloor { id = PartId.New(), level = w.level, source = OutlineSource.FollowWall, follow = wall };
            p.floors.Add(f);
            return f.id;
        }

        public static PlanFloor Floor(BuildingPlan p, PartId id) => p.floors.Find(f => f.id == id);

        public static PartId AddHole(BuildingPlan p, PartId floor, IList<Vector2> points)
        {
            var f = Floor(p, floor);
            if (f == null || points == null || points.Count < 3) return PartId.None;
            var h = new PlanHole { id = PartId.New(), corners = Corners(points) };
            f.holes.Add(h);
            return h.id;
        }

        public static bool RemoveHole(BuildingPlan p, PartId hole)
        {
            foreach (var f in p.floors) if (f.holes.RemoveAll(h => h.id == hole) > 0) return true;
            return false;
        }

        public static bool RemoveFloor(BuildingPlan p, PartId id) => p.floors.RemoveAll(f => f.id == id) > 0;

        /// <summary>
        /// Gives a floor that follows something the outline it has now (<paramref name="outline"/>, as the editor makes it), as
        /// corners of its own: it looks the same and no longer moves with what it followed.
        /// </summary>
        public static bool Unlink(BuildingPlan p, PartId floor, IList<Vector2> outline)
        {
            var f = Floor(p, floor);
            if (f == null || f.source == OutlineSource.Independent || outline == null || outline.Count < 3) return false;
            f.corners = Corners(outline);
            f.source = OutlineSource.Independent;
            f.follow = PartId.None;
            return true;
        }

        // ------------------------------------------------------------------ rooms

        public static PlanRoom Room(BuildingPlan p, PartId id) => p.rooms.Find(r => r.id == id);

        /// <summary>A room round the given wall faces (in order round it).</summary>
        public static PartId AddRoom(BuildingPlan p, PartId level, IList<RoomSide> sides, string name = "Room")
        {
            if (sides == null || sides.Count < 3 || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            foreach (var s in sides) { var w = Wall(p, s.wall); if (w == null || EdgeStart(w, s.edge) < 0) return PartId.None; }
            var r = new PlanRoom { id = PartId.New(), level = level, name = name, sides = new List<RoomSide>(sides) };
            p.rooms.Add(r);
            return r.id;
        }

        /// <summary>A room inside a closed wall: every edge, on the inside.</summary>
        public static PartId AddRoomIn(BuildingPlan p, PartId wall, string name = "Room")
        {
            var w = Wall(p, wall);
            if (w == null || !w.closed || w.corners.Count < 3) return PartId.None;
            float area = 0f;
            for (int i = 0; i < w.corners.Count; i++) { Vector2 a = w.corners[i].position, b = Pos(w, i + 1); area += a.x * b.y - b.x * a.y; }
            var sides = new List<RoomSide>(w.corners.Count);
            foreach (var c in w.corners) sides.Add(new RoomSide { wall = wall, edge = c.edge, left = area > 0f }); // anticlockwise: inside is on the left
            return AddRoom(p, w.level, sides, name);
        }

        /// <summary>
        /// The room box of 2.43 as a tool: a closed wall whose inner faces are <paramref name="width"/> x <paramref name="depth"/>
        /// round <paramref name="centre"/>, and a room inside it. The wall is an ordinary wall afterwards, edited freely.
        /// </summary>
        public static PartId CreateRoom(BuildingPlan p, PartId level, Vector2 centre, float width, float depth, float thickness = 0.2f, string name = "Room")
        {
            if (!(width > 0f) || !(depth > 0f) || !(thickness > 0f)) return PartId.None;
            float x = width * 0.5f + thickness * 0.5f, z = depth * 0.5f + thickness * 0.5f;
            var wall = AddWall(p, level, new[] { centre + new Vector2(-x, -z), centre + new Vector2(x, -z), centre + new Vector2(x, z), centre + new Vector2(-x, z) }, true, thickness);
            return wall.IsNone ? PartId.None : AddRoomIn(p, wall, name);
        }

        /// <summary>A room taken away; its furniture kept (no longer in a room) or taken away with it (M9.7d).</summary>
        public static bool RemoveRoom(BuildingPlan p, PartId id, bool keepFurniture = true)
        {
            if (p.rooms.RemoveAll(r => r.id == id) == 0) return false;
            if (p.furniture != null)
            {
                if (!keepFurniture) p.furniture.RemoveAll(f => f.room == id);
                else foreach (var f in p.furniture) if (f.room == id) f.room = PartId.None;
            }
            return true;
        }

        /// <summary>The rooms with a side on a wall.</summary>
        public static void RoomsUsing(BuildingPlan p, PartId wall, List<PartId> into)
        {
            foreach (var r in p.rooms) if (r.sides.Exists(s => s.wall == wall)) into.Add(r.id);
        }

        /// <summary>A floor following a room's boundary.</summary>
        public static PartId AddFloorIn(BuildingPlan p, PartId room)
        {
            var r = Room(p, room);
            if (r == null) return PartId.None;
            var f = new PlanFloor { id = PartId.New(), level = r.level, source = OutlineSource.FollowRoom, follow = room };
            p.floors.Add(f);
            return f.id;
        }

        /// <summary>The floors and roofs that follow a part (a wall, a room).</summary>
        public static void Followers(BuildingPlan p, PartId part, List<PartId> into)
        {
            foreach (var f in p.floors) if (f.source != OutlineSource.Independent && f.follow == part) into.Add(f.id);
            foreach (var r in p.roofs) if (r.source != OutlineSource.Independent && r.follow == part) into.Add(r.id);
        }

        // ------------------------------------------------------------------ roofs

        public static PlanRoof Roof(BuildingPlan p, PartId id) => p.roofs.Find(r => r.id == id);

        /// <summary>A roof over corners of its own, at the top of its level.</summary>
        public static PartId AddRoof(BuildingPlan p, PartId level, IList<Vector2> points, RoofType type = RoofType.Gable)
        {
            if (points == null || points.Count < 3 || p.levels.FindIndex(l => l.id == level) < 0) return PartId.None;
            var r = new PlanRoof { id = PartId.New(), level = level, source = OutlineSource.Independent, corners = Corners(points), type = type };
            p.roofs.Add(r);
            return r.id;
        }

        /// <summary>A roof on a closed wall, to its outer face, following it.</summary>
        public static PartId AddRoofOn(BuildingPlan p, PartId wall, RoofType type = RoofType.Gable)
        {
            var w = Wall(p, wall);
            if (w == null || !w.closed || w.corners.Count < 3) return PartId.None;
            var r = new PlanRoof { id = PartId.New(), level = w.level, source = OutlineSource.FollowWall, follow = wall, type = type };
            p.roofs.Add(r);
            return r.id;
        }

        /// <summary>A roof over a room, to its walls' outer faces, following them.</summary>
        public static PartId AddRoofOver(BuildingPlan p, PartId room, RoofType type = RoofType.Gable)
        {
            var rm = Room(p, room);
            if (rm == null) return PartId.None;
            var r = new PlanRoof { id = PartId.New(), level = rm.level, source = OutlineSource.FollowRoom, follow = room, type = type };
            p.roofs.Add(r);
            return r.id;
        }

        public static bool RemoveRoof(BuildingPlan p, PartId id) => p.roofs.RemoveAll(r => r.id == id) > 0;

        // ------------------------------------------------------------------ roof parts, stairs, railings (A4.2)

        /// <summary>A roof window, chimney or solar panels on a roof, its middle at <paramref name="at"/> in plan.</summary>
        public static PartId AddRoofPart(BuildingPlan p, PartId roof, RoofPartKind kind, Vector2 at)
        {
            var r = Roof(p, roof);
            if (r == null) return PartId.None;
            var part = new PlanRoofPart { id = PartId.New(), kind = kind, at = at };
            if (kind == RoofPartKind.Chimney) part.depth = 0.6f;
            r.parts.Add(part);
            return part.id;
        }

        public static PlanRoofPart RoofPart(BuildingPlan p, PartId id, out PlanRoof roof)
        {
            foreach (var r in p.roofs)
                foreach (var part in r.parts)
                    if (part.id == id) { roof = r; return part; }
            roof = null;
            return null;
        }

        public static bool RemoveRoofPart(BuildingPlan p, PartId id)
        {
            foreach (var r in p.roofs) if (r.parts.RemoveAll(x => x.id == id) > 0) return true;
            return false;
        }

        public static PartId AddStairs(BuildingPlan p, PartId level, Vector2 position, float rotation = 0f)
        {
            if (!p.levels.Exists(l => l.id == level)) return PartId.None;
            var st = new PlanStairs { id = PartId.New(), level = level, toLevel = LevelAbove(p, level), position = position, rotation = rotation };
            p.stairs.Add(st);
            return st.id;
        }

        public static PlanStairs Stairs(BuildingPlan p, PartId id) => p.stairs.Find(s => s.id == id);

        /// <summary>Spiral stairs (M7.5): 2.43's 1 m radius, one turn, 19 cm risers; their railing is added apart.</summary>
        public static PartId AddSpiralStairs(BuildingPlan p, PartId level, Vector2 position, float rotation = 0f)
        {
            var id = AddStairs(p, level, position, rotation);
            var st = Stairs(p, id);
            if (st == null) return id;
            st.kind = StairsKind.Spiral;
            st.spiral = PlanSpiralSettings.Default;
            st.targetRiser = 0.19f;
            return id;
        }

        /// <summary>Why a spiral's sizes cannot be made, in words; null when they can.</summary>
        public static string SpiralProblem(PlanSpiralSettings s)
        {
            if (!Finite(s.innerRadius) || !Finite(s.outerRadius) || !Finite(s.totalAngle) || !Finite(s.startAngle) || !Finite(s.postRadius) || !Finite(s.stepThickness)) return "a size is not a number";
            if (s.innerRadius < 0.02f) return "the inner radius is under 2 cm";
            if (s.outerRadius < 0.4f) return "the outer radius is under 40 cm";
            if (s.outerRadius < s.innerRadius + 0.2f) return "the steps are under 20 cm wide (outer radius less than inner + 0.2 m)";
            if (s.totalAngle < 90f - 1e-3f || s.totalAngle > 1080f + 1e-3f) return "the turn is outside 90 to 1080 degrees";
            if (s.centerPost && (s.postRadius < 0.02f || s.postRadius > s.innerRadius + 1e-4f)) return "the post is thinner than 2 cm or wider than the steps' inner radius";
            if (s.stepThickness < 0.01f) return "the steps are thinner than 1 cm";
            return null;
        }

        /// <summary>The lowest level above <paramref name="level"/>; none when it is the top one.</summary>
        public static PartId LevelAbove(BuildingPlan p, PartId level)
        {
            int i = p.levels.FindIndex(l => l.id == level);
            if (i < 0) return PartId.None;
            float e = p.levels[i].elevation;
            var best = PartId.None; float at = float.MaxValue;
            foreach (var l in p.levels) if (l.elevation > e + 1e-4f && l.elevation < at) { at = l.elevation; best = l.id; }
            return best;
        }

        /// <summary>Removes stairs and the railings that follow them (their ids in <paramref name="removed"/>): a railing never stays on stairs that are gone.</summary>
        public static bool RemoveStairs(BuildingPlan p, PartId id, List<PartId> removed = null)
        {
            if (p.stairs.RemoveAll(s => s.id == id) == 0) return false;
            foreach (var rl in p.railings) if (rl.stairs == id) removed?.Add(rl.id);
            p.railings.RemoveAll(rl => rl.stairs == id);
            return true;
        }

        /// <summary>A railing along its own corners, or along stairs when <paramref name="stairs"/> is given.</summary>
        public static PartId AddRailing(BuildingPlan p, PartId level, IList<Vector2> points, bool closed = false, PartId stairs = default, RailingSide side = RailingSide.Right)
        {
            if (!p.levels.Exists(l => l.id == level)) return PartId.None;
            if (stairs.IsNone ? points == null || points.Count < 2 : Stairs(p, stairs) == null) return PartId.None;
            var rl = new PlanRailing { id = PartId.New(), level = level, closed = closed, stairs = stairs, side = side };
            if (points != null) rl.points.AddRange(points);
            p.railings.Add(rl);
            return rl.id;
        }

        public static PlanRailing Railing(BuildingPlan p, PartId id) => p.railings.Find(r => r.id == id);

        /// <summary>A column on a level at a plan point (M7.1); its settings as given, else 2.43's defaults.</summary>
        public static PartId AddColumn(BuildingPlan p, PartId level, Vector2 at, PlanColumn settings = null)
        {
            if (!p.levels.Exists(l => l.id == level)) return PartId.None;
            var c = settings ?? new PlanColumn();
            c.id = PartId.New();
            c.level = level;
            c.position = at;
            c.rings ??= new List<ColumnRing>();
            p.columns ??= new List<PlanColumn>();
            p.columns.Add(c);
            return c.id;
        }

        public static PlanColumn Column(BuildingPlan p, PartId id) => p.columns?.Find(c => c.id == id);

        public static bool RemoveColumn(BuildingPlan p, PartId id) => p.columns != null && p.columns.RemoveAll(c => c.id == id) > 0;

        // ------------------------------------------------------------------ furniture (M9.7a)

        /// <summary>A piece of furniture on a level's floor at a plan point (or Ceiling / Free, as <paramref name="anchor"/>).</summary>
        public static PartId AddFurniture(BuildingPlan p, PartId level, Vector2 at, PlanFurnitureModel model, FurnitureAnchor anchor = FurnitureAnchor.Floor, float height = 0f)
        {
            if (!p.levels.Exists(l => l.id == level) || anchor == FurnitureAnchor.Wall) return PartId.None;
            var f = new PlanFurniture { id = PartId.New(), level = level, anchor = anchor, position = at, height = height, model = model ?? new PlanFurnitureModel() };
            p.furniture ??= new List<PlanFurniture>();
            p.furniture.Add(f);
            return f.id;
        }

        /// <summary>A piece of furniture against a wall's face: <paramref name="along"/> the edge from its start, its back to the wall.</summary>
        public static PartId AddFurnitureOnWall(BuildingPlan p, PartId wall, PartId edge, bool left, float along, PlanFurnitureModel model, float offset = 0f, float height = 0f)
        {
            var w = Wall(p, wall);
            if (w == null || EdgeStart(w, edge) < 0) return PartId.None;
            var f = new PlanFurniture { id = PartId.New(), level = w.level, anchor = FurnitureAnchor.Wall, wall = wall, edge = edge, left = left, along = along, offset = offset, height = height, model = model ?? new PlanFurnitureModel() };
            p.furniture ??= new List<PlanFurniture>();
            p.furniture.Add(f);
            FurniturePlace(p, f, out f.position, out _); // kept up to date, for when the wall goes
            return f.id;
        }

        public static PlanFurniture Furniture(BuildingPlan p, PartId id) => p.furniture?.Find(f => f.id == id);

        public static bool RemoveFurniture(BuildingPlan p, PartId id) => p.furniture != null && p.furniture.RemoveAll(f => f.id == id) > 0;

        /// <summary>
        /// Where a piece of furniture stands on the plan and which way it faces (degrees about up; 0: +z). On a wall: on its face,
        /// its back against it, <see cref="PlanFurniture.offset"/> out, at the depth's half from the face. False when its wall is gone.
        /// </summary>
        public static bool FurniturePlace(BuildingPlan p, PlanFurniture f, out Vector2 at, out float yaw)
        {
            at = f.position; yaw = f.rotation;
            if (f.anchor != FurnitureAnchor.Wall) return true;
            var w = Wall(p, f.wall);
            int e = w == null ? -1 : EdgeStart(w, f.edge);
            if (e < 0) return false;
            Vector2 a = Pos(w, e), b = Pos(w, e + 1);
            float len = Vector2.Distance(a, b);
            if (len < 1e-6f) return false;
            var dir = (b - a) / len;
            var right = new Vector2(dir.y, -dir.x); // the front face's side
            float side = f.left ? -1f : 1f, t = Mathf.Max(0.01f, w.thickness);
            float middle = w.alignment == WallAlignment.Front ? -t * 0.5f : w.alignment == WallAlignment.Back ? t * 0.5f : 0f; // as PlanOps.CenterOffset
            float depth = f.source == FurnitureSource.Generated && f.model != null ? f.model.size.z * 0.5f : 0f;
            at = a + dir * Mathf.Clamp(f.along, 0f, len) + right * (middle + side * (t * 0.5f + Mathf.Max(0f, f.offset) + depth));
            var out3 = right * side;
            yaw = Mathf.Atan2(out3.x, out3.y) * Mathf.Rad2Deg + f.rotation;
            return true;
        }

        /// <summary>A Linear array of <paramref name="sources"/> (M7.2a): <paramref name="count"/> in all, <paramref name="step"/> apart.</summary>
        public static PartId AddArray(BuildingPlan p, IEnumerable<PartId> sources, int count, Vector3 step)
        {
            var a = new PlanArray { id = PartId.New(), sources = new List<PartId>(sources), countX = Mathf.Max(1, count), step = step };
            if (a.sources.Count == 0) return PartId.None;
            p.arrays ??= new List<PlanArray>();
            p.arrays.Add(a);
            return a.id;
        }

        public static PlanArray Array(BuildingPlan p, PartId id) => p.arrays?.Find(a => a.id == id);

        /// <summary>A cutter on a level (M7.3); its settings as given, else a 1 m box.</summary>
        public static PartId AddCutter(BuildingPlan p, PartId level, PlanCutter settings = null)
        {
            if (!p.levels.Exists(l => l.id == level)) return PartId.None;
            var c = settings ?? new PlanCutter();
            c.id = PartId.New();
            c.level = level;
            c.targets ??= new List<PartId>();
            p.cutters ??= new List<PlanCutter>();
            p.cutters.Add(c);
            return c.id;
        }

        public static PlanCutter Cutter(BuildingPlan p, PartId id) => p.cutters?.Find(c => c.id == id);

        /// <summary>
        /// M7.9d: where a cutter on <paramref name="own"/> cutting up (or down) to <paramref name="gone"/> reaches once that level
        /// is deleted: the next level from it towards its own (its own: none).
        /// </summary>
        public static PartId CutterRelink(BuildingPlan p, PartId own, PartId gone)
        {
            int a = p.levels.FindIndex(l => l.id == own), g = p.levels.FindIndex(l => l.id == gone);
            if (a < 0 || g < 0) return PartId.None;
            float from = p.levels[a].elevation, to = p.levels[g].elevation;
            PartId best = PartId.None;
            float near = float.MaxValue;
            foreach (var l in p.levels)
            {
                if (l.id == gone || l.id == own) continue;
                bool between = to > from ? l.elevation > from && l.elevation < to : l.elevation < from && l.elevation > to;
                if (!between) continue;
                float dz = Mathf.Abs(l.elevation - to);
                if (dz < near) { near = dz; best = l.id; }
            }
            return best;
        }

        /// <summary>The cutters that cut up (or down) to a level (M7.9d).</summary>
        public static List<PlanCutter> CuttersUpTo(BuildingPlan p, PartId level) =>
            p.cutters == null ? new List<PlanCutter>() : p.cutters.FindAll(c => c.toLevel == level && c.level != level);

        public static bool RemoveCutter(BuildingPlan p, PartId id) => p.cutters != null && p.cutters.RemoveAll(c => c.id == id) > 0;

        public static bool RemoveArray(BuildingPlan p, PartId id) => p.arrays != null && p.arrays.RemoveAll(a => a.id == id) > 0;

        public static bool RemoveRailing(BuildingPlan p, PartId id) => p.railings.RemoveAll(r => r.id == id) > 0;

        /// <summary>A roof that follows something gets its outline now as corners of its own (and its walls' thickness for its gables).</summary>
        /// <summary>A rug (2.43's 2 x 1.4 m) on a floor, its middle at a plan point; its id.</summary>
        public static PartId AddRug(BuildingPlan p, PartId floor, Vector2 at)
        {
            var f = Floor(p, floor);
            if (f == null) return PartId.None;
            f.rugs ??= new List<PlanRug>();
            var r = new PlanRug { id = PartId.New(), at = at };
            f.rugs.Add(r);
            return r.id;
        }

        public static PlanRug Rug(BuildingPlan p, PartId id, out PlanFloor floor)
        {
            foreach (var f in p.floors)
                if (f.rugs != null)
                    foreach (var r in f.rugs)
                        if (r.id == id) { floor = f; return r; }
            floor = null;
            return null;
        }

        public static bool RemoveRug(BuildingPlan p, PartId id)
        {
            var r = Rug(p, id, out var f);
            return r != null && f.rugs.Remove(r);
        }

        /// <summary>A moulding on a wall (its profile, anchor and height given), on all its edges; its id.</summary>
        public static PartId AddMoulding(BuildingPlan p, PartId wall, MouldingAnchor anchor, float height, IList<MouldingPoint> profile, MouldingSides sides = MouldingSides.Front)
        {
            var w = Wall(p, wall);
            if (w == null || profile == null || profile.Count < 3) return PartId.None;
            w.mouldings ??= new List<PlanMoulding>();
            var m = new PlanMoulding { id = PartId.New(), anchor = anchor, heightOffset = height, profile = new List<MouldingPoint>(profile), sides = sides };
            w.mouldings.Add(m);
            return m.id;
        }

        /// <summary>A moulding by its id, and the wall it is on.</summary>
        public static PlanMoulding Moulding(BuildingPlan p, PartId id, out PlanWall wall)
        {
            foreach (var w in p.walls)
                if (w.mouldings != null)
                    foreach (var m in w.mouldings)
                        if (m.id == id) { wall = w; return m; }
            wall = null;
            return null;
        }

        public static bool RemoveMoulding(BuildingPlan p, PartId id)
        {
            var m = Moulding(p, id, out var w);
            return m != null && w.mouldings.Remove(m);
        }

        /// <summary>An independent roof made to follow a closed wall (2.43's Follow The Wall Under It): its outline, level and top the wall's.</summary>
        public static bool FollowWall(BuildingPlan p, PartId roof, PartId wall)
        {
            var r = Roof(p, roof);
            var w = Wall(p, wall);
            if (r == null || r.source != OutlineSource.Independent || w == null || !w.closed || w.corners.Count < 3) return false;
            r.source = OutlineSource.FollowWall;
            r.follow = wall;
            r.level = w.level;
            r.corners = new List<PlanCorner>();
            r.raise = 0f;
            return true;
        }

        /// <summary>An independent roof's outline made its bounding rectangle, square to its first side (2.43's Make The Outline A Rectangle).</summary>
        public static bool RectangleRoof(BuildingPlan p, PartId roof)
        {
            var r = Roof(p, roof);
            if (r == null || r.source != OutlineSource.Independent || r.corners.Count < 3) return false;
            Vector2 u = (r.corners[1].position - r.corners[0].position).normalized;
            if (u.sqrMagnitude < 1e-8f) u = Vector2.right;
            var v = new Vector2(-u.y, u.x);
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (var c in r.corners)
            {
                float a = Vector2.Dot(c.position, u), b = Vector2.Dot(c.position, v);
                u0 = Mathf.Min(u0, a); u1 = Mathf.Max(u1, a); v0 = Mathf.Min(v0, b); v1 = Mathf.Max(v1, b);
            }
            r.corners = Corners(new[] { u * u0 + v * v0, u * u1 + v * v0, u * u1 + v * v1, u * u0 + v * v1 });
            return true;
        }

        public static bool UnlinkRoof(BuildingPlan p, PartId roof, IList<Vector2> outline, float gableThickness)
        {
            var r = Roof(p, roof);
            if (r == null || r.source == OutlineSource.Independent || outline == null || outline.Count < 3) return false;
            r.corners = Corners(outline);
            r.gableThickness = Mathf.Max(0.02f, gableThickness);
            r.source = OutlineSource.Independent;
            r.follow = PartId.None;
            return true;
        }

        /// <summary>
        /// The stairs from other levels that go up to <paramref name="level"/>: by its id, or (with none set) as the next one
        /// up. Deleting the level asks what becomes of them (M4.4a).
        /// </summary>
        public static List<PlanStairs> StairsUpTo(BuildingPlan p, PartId level)
        {
            var l = new List<PlanStairs>();
            foreach (var st in p.stairs)
                if (st.level != level && (st.toLevel == level || st.toLevel.IsNone && LevelAbove(p, st.level) == level)) l.Add(st);
            return l;
        }

        /// <summary>
        /// Deletes a level and everything on it (walls and their openings, rooms, floors, roofs, stairs, railings). Stairs
        /// from other levels that go up to it are tied to the level next above their own when <paramref name="relink"/>, else
        /// deleted with their railings: never moved to another level unasked. False (nothing changed) for the only level.
        /// </summary>
        public static bool RemoveLevel(BuildingPlan p, PartId level, bool relink)
        {
            if (p.levels.Count < 2 || !p.levels.Exists(l => l.id == level)) return false;
            var arriving = StairsUpTo(p, level);
            foreach (var w in p.walls.FindAll(w => w.level == level)) RemoveWall(p, w.id);
            p.rooms.RemoveAll(r => r.level == level);
            p.floors.RemoveAll(f => f.level == level);
            p.roofs.RemoveAll(r => r.level == level || r.source == OutlineSource.FollowWall && Wall(p, r.follow) == null
                                  || r.source == OutlineSource.FollowRoom && !p.rooms.Exists(x => x.id == r.follow));
            p.floors.RemoveAll(f => f.source == OutlineSource.FollowWall && Wall(p, f.follow) == null || f.source == OutlineSource.FollowRoom && !p.rooms.Exists(x => x.id == f.follow));
            foreach (var st in p.stairs.FindAll(s => s.level == level)) RemoveStairs(p, st.id);
            p.railings.RemoveAll(r => r.level == level);
            p.columns?.RemoveAll(c => c.level == level);
            p.furniture?.RemoveAll(f => f.level == level);
            p.cutters?.RemoveAll(c => c.level == level);
            // M7.9d: a cutter up to it: up to the next level on the way back to its own (its own: none)
            if (p.cutters != null)
                foreach (var c in p.cutters)
                    if (c.toLevel == level) c.toLevel = CutterRelink(p, c.level, level);
            p.levels.RemoveAll(l => l.id == level);
            foreach (var st in arriving)
            {
                if (relink) st.toLevel = LevelAbove(p, st.level);
                else RemoveStairs(p, st.id);
            }
            // their numbers in height order again, basements under 0 still
            var order = new List<PlanLevel>(p.levels);
            order.Sort((a, b) => a.elevation.CompareTo(b.elevation));
            int ground = order.FindIndex(o => o.index >= 0);
            if (ground < 0) ground = order.Count;
            for (int i = 0; i < p.levels.Count; i++) { var l = p.levels[i]; l.index = order.FindIndex(o => o.id == l.id) - ground; p.levels[i] = l; }
            // the levels stay where they are, the gap kept: those the stack would move set by hand (Stack Levels closes it)
            var at = p.levels.ConvertAll(l => l.elevation);
            Stack(p);
            for (int i = 0; i < p.levels.Count; i++)
                if (Mathf.Abs(p.levels[i].elevation - at[i]) > 1e-4f) { var l = p.levels[i]; l.elevation = at[i]; l.manualElevation = true; p.levels[i] = l; }
            return true;
        }

        /// <summary>
        /// The corners at <paramref name="at"/> that now only split a straight edge (a room's corner was there, M2.5b) merged
        /// back, where that is safe: no other wall ends or turns there. Their openings stay where they are.
        /// </summary>
        public static int MergeStraight(BuildingPlan p, Vector2 at)
        {
            int merged = 0;
            foreach (var w in p.walls)
                for (int k = w.corners.Count - 1; k >= 0; k--)
                {
                    if ((w.corners[k].position - at).sqrMagnitude > 1e-6f) continue;
                    if (!w.closed && (k == 0 || k == w.corners.Count - 1) || w.corners.Count <= (w.closed ? 3 : 2)) continue;
                    Vector2 a = Pos(w, k - 1 + w.corners.Count), b = Pos(w, k + 1);
                    Vector2 u = (at - a).normalized, v = (b - at).normalized;
                    if (Vector2.Dot(u, v) < 0.9999f || w.corners[k].radius > 0f) continue; // a real corner
                    bool other = p.walls.Exists(o => o != w && o.corners.Exists(c => (c.position - at).sqrMagnitude < 1e-6f));
                    if (other) continue;
                    if (RemoveCorner(p, w.id, w.corners[k].id)) merged++;
                }
            return merged;
        }

        /// <summary>Deletes a wall and the openings on it (named in <paramref name="removed"/>).</summary>
        public static bool RemoveWall(BuildingPlan p, PartId id, List<PartId> removed = null)
        {
            int i = p.walls.FindIndex(w => w.id == id);
            if (i < 0) return false;
            foreach (var o in p.openings) if (o.wall == id) removed?.Add(o.id);
            p.openings.RemoveAll(o => o.wall == id);
            // M9.7d: furniture against it stays where it is, on the floor
            if (p.furniture != null)
                foreach (var f in p.furniture)
                    if (f.anchor == FurnitureAnchor.Wall && f.wall == id)
                    {
                        FurniturePlace(p, f, out f.position, out f.rotation);
                        f.anchor = FurnitureAnchor.Floor; f.wall = f.edge = PartId.None;
                    }
            p.walls.RemoveAt(i);
            return true;
        }

        /// <summary>Moves a corner. The openings on its two edges stay where they are (at the nearest place on the moved edge).</summary>
        public static bool MoveCorner(BuildingPlan p, PartId wall, PartId corner, Vector2 to)
        {
            int wi = -1, ci = -1;
            for (int k = 0; k < p.walls.Count && wi < 0; k++) if (p.walls[k].id == wall) wi = k;
            if (wi >= 0) for (int k = 0; k < p.walls[wi].corners.Count && ci < 0; k++) if (p.walls[wi].corners[k].id == corner) ci = k;
            return ci >= 0 && MoveCornerAt(p, wi, ci, to);
        }

        /// <summary><see cref="MoveCorner"/> by place in the lists, with nothing allocated (the drag path).</summary>
        public static bool MoveCornerAt(BuildingPlan p, int wallIndex, int cornerIndex, Vector2 to)
        {
            if (float.IsNaN(to.x) || float.IsNaN(to.y) || float.IsInfinity(to.x) || float.IsInfinity(to.y)) return false;
            var w = p.walls[wallIndex];
            int n = w.corners.Count;
            int before = w.closed || cornerIndex > 0 ? (cornerIndex - 1 + n) % n : -1;    // the edge that ends here
            int after = cornerIndex < w.EdgeCount ? cornerIndex : -1;                      // the edge that starts here
            Vector2 from = w.corners[cornerIndex].position;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.wall != w.id) continue;
                int e = before >= 0 && o.edge == w.corners[before].edge ? before : after >= 0 && o.edge == w.corners[after].edge ? after : -1;
                if (e < 0) continue;
                Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % n].position;
                Vector2 a2 = e == cornerIndex ? to : a, b2 = (e + 1) % n == cornerIndex ? to : b;
                float len = Vector2.Distance(a, b), len2 = Vector2.Distance(a2, b2);
                if (len < 1e-6f || len2 < 1e-6f) continue;
                Vector2 at = a + (b - a) * (o.along / len);
                o.along = Vector2.Dot(at - a2, (b2 - a2) / len2);
                p.openings[q] = o;
            }
            var c = w.corners[cornerIndex]; c.position = to; w.corners[cornerIndex] = c;
            return true;
        }

        /// <summary>
        /// Whether every opening on the wall fits on its edge (<paramref name="margin"/> clear of both ends) and under the wall's
        /// top, and no edge is shorter than <paramref name="minEdge"/>. Openings that do not are added to <paramref name="misfits"/> (indices).
        /// </summary>
        public static bool Fits(BuildingPlan p, int wallIndex, float wallHeight, List<int> misfits = null, float margin = 0.05f, float minEdge = 0.1f)
        {
            var w = p.walls[wallIndex];
            bool ok = true;
            for (int e = 0; e < w.EdgeCount; e++) if (EdgeLength(w, e) < minEdge) ok = false;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.wall != w.id) continue;
                int e = EdgeStart(w, o.edge);
                float len = e < 0 ? 0f : EdgeLength(w, e);
                bool fits = e >= 0 && o.along - o.width * 0.5f >= margin - 1e-4f && o.along + o.width * 0.5f <= len - margin + 1e-4f
                    && o.bottom + o.height <= wallHeight - 0.02f + 1e-4f;
                if (fits) continue;
                ok = false;
                misfits?.Add(q);
            }
            return ok;
        }

        /// <summary>
        /// Splits an edge with a new corner <paramref name="at"/> metres from its start. The first part keeps the edge's id, the
        /// second gets a new one; openings whose middle lies past the new corner move onto the second part at the same place.
        /// </summary>
        public static PartId InsertCorner(BuildingPlan p, PartId wall, PartId edge, float at)
        {
            var w = Wall(p, wall);
            int i = w == null ? -1 : EdgeStart(w, edge);
            if (i < 0) return PartId.None;
            Vector2 a = Pos(w, i), b = Pos(w, i + 1);
            float len = Vector2.Distance(a, b);
            if (!(at > 1e-4f && at < len - 1e-4f)) return PartId.None;
            var c = new PlanCorner { id = PartId.New(), position = a + (b - a) * (at / len), edge = PartId.New() };
            w.corners.Insert(i + 1, c);
            // a painted face: both parts keep it (M6.5a)
            if (w.faces != null)
                for (int f = w.faces.Count - 1; f >= 0; f--)
                    if (w.faces[f].edge == edge) { var copy = w.faces[f]; copy.edge = c.edge; w.faces.Add(copy); }
            if (w.mouldings != null) foreach (var m in w.mouldings) if (m.edges.Contains(edge)) m.edges.Add(c.edge);
            for (int k = 0; k < p.openings.Count; k++)
            {
                var o = p.openings[k];
                if (o.edge != edge || o.along <= at) continue;
                o.edge = c.edge; o.along -= at; p.openings[k] = o;
            }
            // a room along the edge goes along both parts (M2.5b): after it walking the edge's way (room on its left), else before
            foreach (var r in p.rooms)
                for (int s = 0; s < r.sides.Count; s++)
                {
                    var side = r.sides[s];
                    if (side.wall != wall || side.edge != edge) continue;
                    r.sides.Insert(side.left ? s + 1 : s, new RoomSide { wall = wall, edge = c.edge, left = side.left });
                    s++;
                }
            return c.id;
        }

        /// <summary>
        /// Removes a corner. In the middle of a wall its two edges become one, which keeps the first edge's id, and their
        /// openings stay at the nearest place on it. An open wall's end corner goes with its edge, only when that edge has no opening.
        /// </summary>
        public static bool RemoveCorner(BuildingPlan p, PartId wall, PartId corner)
        {
            var w = Wall(p, wall);
            int k = w == null ? -1 : w.corners.FindIndex(c => c.id == corner);
            if (k < 0 || w.corners.Count <= (w.closed ? 3 : 2)) return false;
            int n = w.corners.Count;
            if (!w.closed && (k == 0 || k == n - 1))
            {
                var gone = k == 0 ? w.corners[0].edge : w.corners[n - 2].edge;
                if (p.openings.Exists(o => o.edge == gone) || p.rooms.Exists(r => r.sides.Exists(s => s.edge == gone))) return false;
                w.faces?.RemoveAll(f => f.edge == gone);
                // a moulding on that edge alone goes with it (an empty list would mean the whole wall)
                w.mouldings?.RemoveAll(m => m.edges.Count == 1 && m.edges[0] == gone);
                if (w.mouldings != null) foreach (var m in w.mouldings) m.edges.Remove(gone);
                w.corners.RemoveAt(k);
                if (k == n - 1) { var last = w.corners[n - 2]; last.edge = PartId.None; w.corners[n - 2] = last; }
                return true;
            }
            int j = (k - 1 + n) % n;
            PartId keep = w.corners[j].edge, drop = w.corners[k].edge;
            Vector2 a = w.corners[j].position, mid = w.corners[k].position, b = Pos(w, k + 1);
            float len = Vector2.Distance(a, b);
            Vector2 dir = len > 1e-6f ? (b - a) / len : Vector2.zero;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.edge != keep && o.edge != drop) continue;
                Vector2 from = o.edge == keep ? a : mid, to = o.edge == keep ? mid : b;
                float l = Vector2.Distance(from, to);
                Vector2 at = l > 1e-6f ? from + (to - from) * (o.along / l) : from;
                o.edge = keep; o.along = Mathf.Clamp(Vector2.Dot(at - a, dir), 0f, len);
                p.openings[q] = o;
            }
            // a moulding on the dropped edge runs on the merged one
            if (w.mouldings != null)
                foreach (var m in w.mouldings)
                    if (m.edges.Remove(drop) && !m.edges.Contains(keep)) m.edges.Add(keep);
            // a painted face of the dropped edge goes onto the merged one where that side is not painted already
            if (w.faces != null)
                for (int f = w.faces.Count - 1; f >= 0; f--)
                {
                    if (w.faces[f].edge != drop) continue;
                    var face = w.faces[f];
                    if (w.faces.Exists(x => x.edge == keep && x.back == face.back)) { w.faces.RemoveAt(f); continue; }
                    face.edge = keep;
                    w.faces[f] = face;
                }
            foreach (var r in p.rooms)
            {
                // a room on both edges keeps one side on the merged edge; on the dropped one only, it moves to the merged one
                bool onKeep = r.sides.Exists(s => s.edge == keep);
                for (int s = r.sides.Count - 1; s >= 0; s--)
                {
                    if (r.sides[s].edge != drop) continue;
                    if (onKeep) r.sides.RemoveAt(s);
                    else { var side = r.sides[s]; side.edge = keep; r.sides[s] = side; }
                }
            }
            w.corners.RemoveAt(k);
            return true;
        }

        /// <summary>
        /// Turns a wall round: the corners run the other way, every edge keeps its id between the same two corners, and each
        /// opening stays where it is, measured from the edge's new start and facing the same side as before.
        /// </summary>
        public static bool Reverse(BuildingPlan p, PartId wall)
        {
            var w = Wall(p, wall);
            if (w == null) return false;
            int n = w.corners.Count, edgeCount = w.EdgeCount;
            var lengths = new Dictionary<PartId, float>();
            var between = new Dictionary<(PartId, PartId), PartId>();
            for (int i = 0; i < edgeCount; i++)
            {
                var e = w.corners[i].edge;
                lengths[e] = EdgeLength(w, i);
                between[(w.corners[i].id, w.corners[(i + 1) % n].id)] = e;
            }
            var turned = new List<PlanCorner>(n);
            for (int j = 0; j < n; j++) turned.Add(w.corners[w.closed ? (n - j) % n : n - 1 - j]);
            for (int j = 0; j < n; j++)
            {
                var c = turned[j];
                c.edge = j < edgeCount ? between[(turned[(j + 1) % n].id, c.id)] : PartId.None;
                turned[j] = c;
            }
            w.corners = turned;
            for (int q = 0; q < p.openings.Count; q++)
            {
                var o = p.openings[q];
                if (o.wall != wall) continue;
                o.along = lengths[o.edge] - o.along; o.faceBack = !o.faceBack;
                p.openings[q] = o;
            }
            foreach (var r in p.rooms)
                for (int s = 0; s < r.sides.Count; s++)
                    if (r.sides[s].wall == wall) { var side = r.sides[s]; side.left = !side.left; r.sides[s] = side; }
            // a painted face stays on the side it was: the edge's other side now; a moulding too
            if (w.faces != null)
                for (int f = 0; f < w.faces.Count; f++) { var face = w.faces[f]; face.back = !face.back; w.faces[f] = face; }
            if (w.mouldings != null)
                foreach (var m in w.mouldings) if (m.sides != MouldingSides.Both) m.sides = m.sides == MouldingSides.Front ? MouldingSides.Back : MouldingSides.Front;
            return true;
        }
    }
}
