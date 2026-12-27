using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
        /// <summary>Openings their wall left out (or built without their trim), by opening: why.</summary>
        static readonly Dictionary<Object, string> issues = new Dictionary<Object, string>();

        internal static IReadOnlyDictionary<Object, string> OpeningIssues => issues;
        static readonly Dictionary<int, List<string>> warnings = new Dictionary<int, List<string>>();
        static Material pipelineDefault;

        static BuilderSystem()
        {
            ObjectChangeEvents.changesPublished += Changed;
            Undo.undoRedoPerformed += () => { dirty = true; undone = true; };
            Undo.undoRedoEvent += (in UndoRedoInfo info) => undoneGroup = info.undoGroup;
            // a property recorded for undo is counted in its step as it happens (the change events may come a step later)
            Undo.postprocessModifications += mods =>
            {
                int g = Undo.GetCurrentGroup();
                foreach (var m in mods)
                {
                    var target = m.currentValue?.target;
                    if (target != null) IdsOf(g).Add(target.GetInstanceID());
                }
                return mods;
            };
            EditorApplication.update += Update;
            EditorSceneManager.sceneOpened += (s, m) => { PartsMayHaveChanged(); MarkDirty(); };
            EditorSceneManager.sceneSaving += (s, p) => Settle();
            EditorSceneManager.sceneClosed += _ => PartsMayHaveChanged();
            EditorSceneManager.newSceneCreated += (s, a, b) => PartsMayHaveChanged();
            UnityEditor.SceneManagement.PrefabStage.prefabStageOpened += _ => PartsMayHaveChanged();
            UnityEditor.SceneManagement.PrefabStage.prefabStageClosing += _ => PartsMayHaveChanged();
            Undo.undoRedoPerformed += PartsMayHaveChanged;
            BuilderSettings.Changed += () => { OutsideRevision++; MarkDirty(); };
        }

        /// <summary>
        /// Everything is looked at again at the next refresh; or, given the objects that changed, those (their parts and
        /// what is near them) as if edited.
        /// </summary>
        public static void MarkDirty(params Object[] changed)
        {
            dirty = true;
            if (changed == null || changed.Length == 0)
            {
                everything = true;
                Why = "marked";
                return;
            }
            foreach (var o in changed)
                if (o != null) changedIds.Add((o is Component c ? c.gameObject : o as GameObject ?? (Object)o).GetInstanceID());
        }

        /// <summary>Why the last refresh looked at everything (for the tests).</summary>
        internal static string Why { get; private set; } = "start";

        // what changed in the scene since the last refresh: these objects (their buildings are looked at again), or
        // something no object stands for (an asset, an undo, a scene): then everything is
        static readonly HashSet<int> changedIds = new HashSet<int>();
        static readonly HashSet<int> goneIds = new HashSet<int>();
        static bool everything = true;
        // an undo or redo says nothing of what it changed: the buildings whose change counts moved since their last refresh
        static bool undone;
        // a scene change no event describes (an undo sends one too): told the same way, but nothing moved means nothing to do
        static bool sceneChanged;

        // the objects each undo step changed, as they were seen changing (the last steps only): an undo looks at their roots
        // first, not at every root
        static readonly Dictionary<int, HashSet<int>> groupIds = new Dictionary<int, HashSet<int>>();
        static int undoneGroup = -1;
        /// <summary>How the last undo found what it changed (for the stress bench).</summary>
        internal static string UndoPath = "";
        const int GroupsKept = 100;

        static HashSet<int> IdsOf(int group)
        {
            if (!groupIds.TryGetValue(group, out var ids))
            {
                groupIds[group] = ids = new HashSet<int>();
                if (groupIds.Count > GroupsKept) groupIds.Remove(groupIds.Keys.Min());
            }
            return ids;
        }

        static void Changed(ref ObjectChangeEventStream stream)
        {
            dirty = true;
            var seenBefore = changedIds.Count > 0 ? new HashSet<int>(changedIds) : null;
            try { Collect(ref stream); }
            finally
            {
                var ids = IdsOf(Undo.GetCurrentGroup());
                foreach (int id in changedIds) if (seenBefore == null || !seenBefore.Contains(id)) ids.Add(id);
                foreach (int id in goneIds) ids.Add(id);
            }
        }

        // after an undo answered from the roots its step was seen changing: every other root, looked at a few a frame, so
        // one the step changed unseen is refreshed too (soon after, not never)
        static readonly Queue<GameObject> toVerify = new Queue<GameObject>();
        internal static double VerifyBudgetMs = 4.0;
        internal static int VerifyLeft => toVerify.Count;

        /// <summary>
        /// Everything waiting done now: the roots an undo left to look at later, and the refresh not yet run. Before a save, a
        /// bake, an export or a build, so they never take a building as it was before an undo.
        /// </summary>
        public static void Settle()
        {
            Verify(double.MaxValue);
            if (dirty && GUIUtility.hotControl == 0) Update();
        }

        /// <summary>For the tests: an object's changes as if never seen in any undo step.</summary>
        internal static void Unsee(Object o)
        {
            foreach (var ids in groupIds.Values) ids.Remove(o.GetInstanceID());
        }

        static void Verify() => Verify(VerifyBudgetMs);

        static void Verify(double budgetMs)
        {
            if (toVerify.Count == 0) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (toVerify.Count > 0 && sw.Elapsed.TotalMilliseconds < budgetMs)
            {
                var root = toVerify.Dequeue();
                if (root == null || !stamps.TryGetValue(root, out long was) || Stamp(root) == was) continue;
                changedIds.Add(root.GetInstanceID());
                dirty = true;
            }
        }

        /// <summary>
        /// The roots an undo step changed, as seen (with the steps beside it: a change may be counted in the next step);
        /// null when that step was not seen (then every root is looked at).
        /// </summary>
        static HashSet<GameObject> RootsOfGroup(int group)
        {
            if (group < 0 || !groupIds.ContainsKey(group)) { UndoPath = "step not seen"; return null; }
            var roots = new HashSet<GameObject>();
            for (int g = group - 1; g <= group + 1; g++)
                if (groupIds.TryGetValue(g, out var ids))
                    foreach (int id in ids)
                    {
                        var o = EditorUtility.InstanceIDToObject(id);
                        if (o == null) { UndoPath = "an object the step changed is gone"; return null; } // its root unknown: every root
                        var go = o is Component c ? c.gameObject : o as GameObject;
                        if (go == null || EditorUtility.IsPersistent(go)) continue; // an asset, a mesh: in no root
                        roots.Add(RootOf(go));
                    }
            return roots;
        }

        static void Collect(ref ObjectChangeEventStream stream)
        {
            for (int i = 0; i < stream.length; i++)
                switch (stream.GetEventType(i))
                {
                    case ObjectChangeKind.ChangeGameObjectOrComponentProperties:
                        stream.GetChangeGameObjectOrComponentPropertiesEvent(i, out var props);
                        changedIds.Add(props.instanceId);
                        break;
                    case ObjectChangeKind.ChangeGameObjectStructure:
                        topMaybeChanged = true;
                        partsStale = true;
                        stream.GetChangeGameObjectStructureEvent(i, out var structure);
                        changedIds.Add(structure.instanceId);
                        break;
                    case ObjectChangeKind.ChangeGameObjectStructureHierarchy:
                        topMaybeChanged = true;
                        partsStale = true;
                        stream.GetChangeGameObjectStructureHierarchyEvent(i, out var hierarchy);
                        changedIds.Add(hierarchy.instanceId);
                        break;
                    case ObjectChangeKind.ChangeGameObjectParent:
                        topMaybeChanged = true;
                        partsStale = true;
                        stream.GetChangeGameObjectParentEvent(i, out var parent);
                        changedIds.Add(parent.instanceId);
                        changedIds.Add(parent.previousParentInstanceId);
                        changedIds.Add(parent.newParentInstanceId);
                        break;
                    case ObjectChangeKind.ChangeChildrenOrder:
                        stream.GetChangeChildrenOrderEvent(i, out var order);
                        changedIds.Add(order.instanceId);
                        break;
                    case ObjectChangeKind.CreateGameObjectHierarchy:
                        topMaybeChanged = true;
                        partsStale = true;
                        stream.GetCreateGameObjectHierarchyEvent(i, out var created);
                        changedIds.Add(created.instanceId);
                        break;
                    case ObjectChangeKind.DestroyGameObjectHierarchy:
                        topMaybeChanged = true;
                        partsStale = true;
                        // gone: its parent stands for it (where it was is still known from the parent's last bounds)
                        stream.GetDestroyGameObjectHierarchyEvent(i, out var destroyed);
                        // a part: the gap it leaves is known from its last bounds; anything else: its parent stands for it
                        if (destroyed.parentInstanceId == 0) { everything = true; Why = "top object deleted"; }
                        else if (partBounds.ContainsKey(destroyed.instanceId)) goneIds.Add(destroyed.instanceId);
                        else changedIds.Add(destroyed.parentInstanceId);
                        break;
                    case ObjectChangeKind.ChangeScene:
                        topMaybeChanged = true;
                        partsStale = true;
                        sceneChanged = true;
                        break;
                    case ObjectChangeKind.ChangeAssetObjectProperties:
                        // the Scene View's visibility (the eye in the Hierarchy) is kept in an asset of its own: hiding
                        // something changes no mesh (it used to rebuild everything: 9 s with 3000 houses)
                        stream.GetChangeAssetObjectPropertiesEvent(i, out var asset);
                        if (IsVisibilityState(asset.instanceId)) break;
                        topMaybeChanged = true;
                        everything = true;
                        // a material, mesh, model or Basic Builder asset: any building may follow it
                        if (ShapesBuildings(asset.instanceId)) OutsideRevision++;
                        Why = "event " + stream.GetEventType(i);
                        break;
                    default:
                        OutsideRevision++;
                        topMaybeChanged = true;
                        everything = true;
                        Why = "event " + stream.GetEventType(i);
                        break;
                }
        }

        static int visibilityStateId;

        static bool IsVisibilityState(int id)
        {
            if (id == 0) return false;
            if (id == visibilityStateId) return true;
            var o = EditorUtility.InstanceIDToObject(id);
            if (o == null || o.GetType().Name != "SceneVisibilityState") return false;
            visibilityStateId = id;
            return true;
        }

        /// <summary>Counts the meshes written: anything gathered from the parts' meshes for an older count is stale.</summary>
        internal static int Revision { get; private set; }

        /// <summary>Parts were left out while something was held (see <see cref="RefreshAll"/>): they are rebuilt on release.</summary>
        static bool deferred;

        /// <summary>Does now what the next editor update would (for the stress run).</summary>
        internal static void RefreshPending() => Update();

        static void Update()
        {
            Verify();
            // let go: what was left out while held is what the selection touches
            if (deferred && GUIUtility.hotControl == 0)
            {
                deferred = false;
                dirty = true;
                foreach (var t in Selection.transforms) if (t != null) changedIds.Add(t.gameObject.GetInstanceID());
            }
            if (!dirty) return;
            dirty = false;
            // while held the selection follows on its own; what changed is kept for when it is let go
            if (GUIUtility.hotControl != 0)
            {
                RefreshAll();
                return;
            }
            if (undone || sceneChanged)
            {
                bool unknown = false;
                var moved = everything ? null : Undone(out unknown);
                if (moved != null) foreach (var r in moved) changedIds.Add(r.GetInstanceID());
                else if (undone || unknown) everything = true;
                undone = sceneChanged = false;
            }
            if (everything)
            {
                everything = false;
                changedIds.Clear();
                goneIds.Clear();
                // the change events are in by now: the kept list of parts is up to date
                fromUpdate = true;
                try { RefreshAll(); }
                finally { fromUpdate = false; }
                return;
            }
            var changed = new List<Object>();
            foreach (int id in changedIds) changed.Add(EditorUtility.InstanceIDToObject(id));
            var gone = new List<int>(goneIds);
            changedIds.Clear();
            goneIds.Clear();
            RefreshChanged(changed, gone);
        }

        // each building's (or other top object's) bounds at its last refresh: where its parts were, for its neighbours
        static readonly Dictionary<GameObject, Bounds> rootBounds = new Dictionary<GameObject, Bounds>();
        // the same, filed by place (50 m cells): the roots near a place without looking at all of them
        static readonly SpatialGrid<GameObject> rootIndex = new SpatialGrid<GameObject>(50f);
        internal static SpatialGrid<GameObject> RootIndex => rootIndex;
        const float NeighbourGap = 0.5f; // a wall joins a wall this near (and more), a cutter cuts what it touches

        /// <summary>The object a part belongs to as a whole: its building, or its top object outside of one.</summary>
        internal static GameObject RootOf(GameObject go)
        {
            var b = go.GetComponentInParent<Building>(true);
            return b != null ? b.gameObject : go.transform.root.gameObject;
        }

        /// <summary>The world bounds of an object's meshes; false when it has none.</summary>
        static bool BoundsOf(GameObject root, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        static void Remember(GameObject root) => Remember(root, true);

        /// <summary>A root's bounds and change counts (and, with <paramref name="parts"/>, each of its parts' bounds).</summary>
        // where each root stood when remembered, and the roots with a part rebuilt since the last full refresh
        static readonly Dictionary<GameObject, Matrix4x4> rootMatrix = new Dictionary<GameObject, Matrix4x4>();
        static readonly HashSet<GameObject> rebuiltRoots = new HashSet<GameObject>();

        static void ForgetRoot(GameObject r)
        {
            rootBounds.Remove(r);
            rootIndex.Unregister(r);
            stamps.Remove(r);
            objectStamps.Remove(r);
            rootMatrix.Remove(r);
        }

        static void Remember(GameObject root, bool parts)
        {
            rootMatrix[root] = root.transform.localToWorldMatrix;
            if (BoundsOf(root, out var b)) { rootBounds[root] = b; rootIndex.Register(root, b); }
            else { rootBounds.Remove(root); rootIndex.Unregister(root); }
            DetailSimulation.BoundsChanged();
            CityRegions.MembersChanged();
            stamps[root] = Stamp(root, out var each);
            objectStamps[root] = each;
            if (parts) foreach (var p in PartsUnder(new[] { root })) RememberPart(p, root);
        }

        // each building's (or top object's) change count at its last refresh, and which ones there were
        static readonly Dictionary<GameObject, long> stamps = new Dictionary<GameObject, long>();
        // and each object's in it (its own components): what in a changed root an undo changed
        static readonly Dictionary<GameObject, Dictionary<GameObject, long>> objectStamps = new Dictionary<GameObject, Dictionary<GameObject, long>>();
        static long topKey;
        // a top object or a building may have come or gone (an object made, deleted, moved to another parent, or given
        // or stripped of components) since topKey was counted: the local refreshes count it again only then
        static bool topMaybeChanged = true;

        /// <summary>topKey counted again if a top object or a building may have come or gone since.</summary>
        static void RememberTop()
        {
            if (!topMaybeChanged) return;
            topMaybeChanged = false;
            topKey = TopKey();
        }

        /// <summary>Its components' change counts added up, and how many there are: an edit, an undo or a redo moves it.</summary>
        static long Stamp(GameObject root) => Stamp(root, out _);

        /// <summary>The root's stamp, and each object's in it (<paramref name="each"/>).</summary>
        static long Stamp(GameObject root, out Dictionary<GameObject, long> each)
        {
            unchecked
            {
                each = new Dictionary<GameObject, long>();
                long sum = 0;
                int n = 0;
                foreach (var c in root.GetComponentsInChildren<Component>(true))
                {
                    if (c == null) continue;
                    n++;
                    long d = EditorUtility.GetDirtyCount(c);
                    sum += d;
                    var go = c.gameObject;
                    each[go] = (each.TryGetValue(go, out long s) ? s * 31 : 17) + d * 1000003L + 1;
                }
                return sum * 1000003L + n;
            }
        }

        /// <summary>The scenes' top objects and the buildings: one added or taken away (by an undo) changes it.</summary>
        static long TopKey()
        {
            unchecked
            {
                long h = 17;
                for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (var go in scene.GetRootGameObjects()) h = h * 31 + go.GetInstanceID();
                }
                foreach (var b in StageUtility.GetCurrentStageHandle().FindComponentsOfType<Building>()) h = h * 31 + b.GetInstanceID();
                return h;
            }
        }

        /// <summary>
        /// The buildings an undo or redo changed: those whose change counts moved. Null when that cannot be told (in a prefab,
        /// nothing remembered yet, a building or top object come or gone, or nothing moved: an asset then): everything is.
        /// </summary>
        static List<Object> Undone(out bool unknown)
        {
            unknown = true;
            if (stamps.Count == 0) { Why = "undo, nothing remembered"; return null; }
            if (StageUtility.GetCurrentStage() != StageUtility.GetMainStage()) { Why = "undo in a prefab"; return null; }
            if (TopKey() != topKey) { Why = "undo, top objects changed"; return null; }
            unknown = false;
            // one deleted since its refresh: an undo bringing a building back changes the key above, so it is only forgotten
            var moved = new List<Object>();
            var gone = new List<GameObject>();
            // the roots the undone step was seen changing first; every root when it was not seen, or nothing moved there
            var first = RootsOfGroup(undoneGroup);
            undoneGroup = -1;
            if (first != null)
            {
                Scan(stamps.Where(kv => first.Contains(kv.Key)).ToList(), moved, gone);
                UndoPath = "roots of the step";
                if (moved.Count > 0 || gone.Count > 0)
                {
                    Forget(gone);
                    toVerify.Clear();
                    foreach (var r in stamps.Keys) if (!first.Contains(r)) toVerify.Enqueue(r);
                    return moved.Count > 0 ? moved : null;
                }
            }
            if (first != null) UndoPath = "nothing moved in the step's roots: every root";
            Scan(stamps.ToList(), moved, gone);
            Forget(gone);
            if (moved.Count == 0) Why = "undo, nothing moved";
            return moved.Count > 0 ? moved : null;
        }

        static void Forget(List<GameObject> gone)
        {
            foreach (var g in gone) { stamps.Remove(g); objectStamps.Remove(g); }
        }

        /// <summary>The roots whose change counts moved since their last refresh: the objects in them that changed.</summary>
        static void Scan(List<KeyValuePair<GameObject, long>> roots, List<Object> moved, List<GameObject> gone)
        {
            foreach (var kv in roots)
            {
                if (kv.Key == null) { gone.Add(kv.Key); continue; }
                if (Stamp(kv.Key, out var now) == kv.Value) continue;
                // the objects in it that changed; an object come or gone: the root as a whole
                if (!objectStamps.TryGetValue(kv.Key, out var was) || was.Count != now.Count) { moved.Add(kv.Key); continue; }
                int before = moved.Count;
                bool whole = false;
                foreach (var o in now)
                {
                    if (!was.TryGetValue(o.Key, out long s)) { whole = true; break; }
                    if (s != o.Value) moved.Add(o.Key);
                }
                if (whole || moved.Count == before) { moved.RemoveRange(before, moved.Count - before); moved.Add(kv.Key); }
            }
        }

        /// <summary>Parts checked by the refreshes so far (for the tests: how much a change looked at).</summary>
        internal static int Checked { get; private set; }

        /// <summary>
        /// Rebuilds what these objects' changes touch: the buildings (or top objects) they are in, then the ones whose bounds
        /// (before or after) come near them. Anything that cannot be placed (a deleted object, an asset, a boolean cutter,
        /// nothing remembered yet) looks at everything instead.
        /// </summary>
        internal static void RefreshChanged(IEnumerable<Object> changed) => RefreshChanged(changed, null);

        /// <summary>
        /// Rebuilds what these objects' changes touch (<paramref name="goneIds"/>: objects deleted since, by instance id). In
        /// the building (or top object) a change is in: the parts it is, holds or sits in, then, wave by wave, the parts whose
        /// bounds come near a part that was rebuilt (where it was and where it is now), until a wave rebuilds nothing. Loose
        /// walls join across top objects: those near a changed one's loose walls are rebuilt whole. A boolean cutter that
        /// changed, moved, came or went rebuilds the parts where it was and where it is. Anything that cannot be placed (a
        /// deleted top object, an asset, nothing remembered yet) looks at everything instead.
        /// </summary>
        internal static void RefreshChanged(IEnumerable<Object> changed, IEnumerable<int> goneIds)
        {
            var stage = StageUtility.GetCurrentStageHandle();
            var seeds = new Dictionary<GameObject, HashSet<Component>>();
            var regions = new Dictionary<GameObject, List<Bounds>>();
            HashSet<Component> SeedsOf(GameObject root)
            {
                if (!seeds.TryGetValue(root, out var s)) { seeds[root] = s = new HashSet<Component>(); regions[root] = new List<Bounds>(); }
                return s;
            }
            var changedCutters = new HashSet<BuilderBooleanCutter>();
            foreach (var o in changed)
            {
                var go = o as GameObject ?? (o as Component)?.gameObject;
                if (go == null) { Why = "changed object gone"; RefreshAll(); return; }
                if (!stage.Contains(go)) continue;
                var root = RootOf(go);
                changedCutters.UnionWith(go.GetComponentsInChildren<BuilderBooleanCutter>(true));
                var cutterUp = go.GetComponentInParent<BuilderBooleanCutter>(true);
                if (cutterUp != null) changedCutters.Add(cutterUp);
                var s = SeedsOf(root);
                // the parts it is or holds, and those it sits in (a wall's opening changes the wall)
                foreach (var t in PartTypes)
                {
                    foreach (var p in go.GetComponentsInChildren(t, true)) s.Add(p);
                    foreach (var p in go.GetComponentsInParent(t, true)) s.Add(p);
                }
            }
            // a deleted part leaves a gap where it was: its neighbours are looked at
            if (goneIds != null)
                foreach (int id in goneIds)
                    if (partBounds.TryGetValue(id, out var was) && was.root != null && stage.Contains(was.root))
                    {
                        SeedsOf(was.root);
                        regions[was.root].Add(was.bounds);
                    }
            if (rootBounds.Count == 0) { Why = "nothing remembered"; RefreshAll(); return; }
            // where a cutter was and is: the parts there (in any building) are rebuilt, and the waves spread from them
            foreach (var area in CutterAreas(changedCutters))
            {
                var grown = area;
                grown.Expand(NeighbourGap * 2f);
                foreach (var root in rootIndex.QueryBounds(grown))
                {
                    if (root == null || !stage.Contains(root)) continue;
                    var s = SeedsOf(root);
                    regions[root].Add(area);
                    foreach (var p in PartsUnder(new[] { root }))
                        if (!partBounds.TryGetValue(p.gameObject.GetInstanceID(), out var pb) || pb.bounds.Intersects(grown)) s.Add(p);
                }
            }
            using var _ = refreshMarker.Auto();
            RoomLayout.UpdateIn(seeds.Keys);
            ArrayOps.UpdateIn(seeds.Keys);
            if (seeds.Count == 0) return;
            bool any = false;
            bool walls = WallJoins.BeginPass(), cutters = BooleanOps.BeginPass(), edges = FloorEdges.BeginPass(), stairs = FloorHoles.BeginPass();
            bool colliders = SimpleColliders.BeginPass();
            try
            {
                var around = new List<Bounds>();
                foreach (var kv in seeds)
                {
                    var root = kv.Key;
                    if (rootBounds.TryGetValue(root, out var rootWas)) around.Add(rootWas);
                    any |= Spread(root, kv.Value, regions[root]);
                    Remember(root, false);
                    if (rootBounds.TryGetValue(root, out var rootNow)) around.Add(rootNow);
                }
                // loose walls join across top objects: those near a changed one's loose walls follow
                var near = new HashSet<GameObject>();
                var gone = new List<GameObject>();
                bool loose = false;
                foreach (var r in seeds.Keys) loose |= HasLooseWalls(r);
                // the roots filed near where the changed ones were and are, not every root
                if (loose)
                    foreach (var a in around)
                    {
                        var grown = a;
                        grown.Expand(NeighbourGap * 2f);
                        foreach (var r in rootIndex.QueryBounds(grown))
                        {
                            if (r == null) { gone.Add(r); continue; }
                            if (seeds.ContainsKey(r) || near.Contains(r) || !stage.Contains(r)) continue;
                            if (HasLooseWalls(r)) near.Add(r);
                        }
                    }
                foreach (var g in gone) { rootBounds.Remove(g); rootIndex.Unregister(g); }
                if (near.Count > 0)
                {
                    any |= Refresh(PartsUnder(near), false);
                    foreach (var r in near) Remember(r);
                }
            }
            finally
            {
                wallMeshed.Clear();
                if (colliders) SimpleColliders.EndPass();
                if (walls) WallJoins.EndPass();
                if (cutters) BooleanOps.EndPass();
                if (edges) FloorEdges.EndPass();
                if (stairs) FloorHoles.EndPass();
            }
            RememberTop();
            RememberCutters();
            if (any) SceneView.RepaintAll();
        }

        // each cutter's world bounds at the last refresh: one that changed, moved, came or went since touches the parts where
        // it was and where it is
        static readonly Dictionary<BuilderBooleanCutter, Bounds> cutterWas = new Dictionary<BuilderBooleanCutter, Bounds>();

        static void RememberCutters()
        {
            cutterWas.Clear();
            foreach (var (c, b) in BooleanOps.Current()) cutterWas[c] = b;
        }

        /// <summary>Where the cutters that changed (these, or any whose bounds moved, that came or that went) were and are.</summary>
        static List<Bounds> CutterAreas(HashSet<BuilderBooleanCutter> changed)
        {
            var areas = new List<Bounds>();
            var seen = new HashSet<BuilderBooleanCutter>();
            foreach (var (c, b) in BooleanOps.Current())
            {
                seen.Add(c);
                if (!cutterWas.TryGetValue(c, out var was)) areas.Add(b);
                else if (was != b || changed.Contains(c)) { areas.Add(was); areas.Add(b); }
            }
            foreach (var kv in cutterWas) if (!seen.Contains(kv.Key)) areas.Add(kv.Value);
            return areas;
        }

        /// <summary>
        /// Rebuilds the seeds, then wave by wave the root's parts whose bounds come near (where they were, or are now) a part
        /// that was rebuilt, until a wave rebuilds nothing. True when any was rebuilt.
        /// </summary>
        static bool Spread(GameObject root, HashSet<Component> seeds, List<Bounds> region)
        {
            var all = PartsUnder(new[] { root });
            var looked = new HashSet<Component>();
            var wave = all.FindAll(seeds.Contains);
            bool any = false;
            while (wave.Count > 0)
            {
                var fresh = new List<Bounds>();
                foreach (var p in wave)
                {
                    looked.Add(p);
                    Checked++;
                    bool built = Refresh(p, false);
                    any |= built;
                    if (!built && !seeds.Contains(p)) continue;
                    // where it was and where it is now
                    if (p != null && partBounds.TryGetValue(p.gameObject.GetInstanceID(), out var was)) fresh.Add(was.bounds);
                    RememberPart(p, root);
                    if (p != null && partBounds.TryGetValue(p.gameObject.GetInstanceID(), out var now)) fresh.Add(now.bounds);
                }
                fresh.AddRange(region);
                region.Clear();
                wave = new List<Component>();
                if (fresh.Count == 0) break;
                foreach (var p in all)
                {
                    if (p == null || looked.Contains(p)) continue;
                    // a part with no bounds (nothing built yet) is always looked at
                    if (!partBounds.TryGetValue(p.gameObject.GetInstanceID(), out var b)) { wave.Add(p); continue; }
                    var grown = b.bounds;
                    grown.Expand(NeighbourGap * 2f);
                    foreach (var f in fresh) if (f.Intersects(grown)) { wave.Add(p); break; }
                }
            }
            return any;
        }

        // each part's bounds at its last refresh (by its object's instance id, so a deleted one is still found) and its root
        static readonly Dictionary<int, (Bounds bounds, GameObject root)> partBounds = new Dictionary<int, (Bounds, GameObject)>();

        static void RememberPart(Component p, GameObject root)
        {
            if (p == null) return;
            int id = p.gameObject.GetInstanceID();
            if (p.TryGetComponent<Renderer>(out var r) && r.enabled && p.gameObject.activeInHierarchy) partBounds[id] = (r.bounds, root);
            else partBounds.Remove(id);
        }

        /// <summary>Whether a root has walls outside any level (those join walls under other roots).</summary>
        static bool HasLooseWalls(GameObject root)
        {
            foreach (var w in root.GetComponentsInChildren<BuilderWall>()) if (w.GetComponentInParent<BuildingLevel>() == null) return true;
            return false;
        }

        internal static List<Component> PartsUnder(IEnumerable<GameObject> roots)
        {
            var parts = new List<Component>();
            foreach (var t in PartTypes)
                foreach (var r in roots)
                    if (r != null) parts.AddRange(r.GetComponentsInChildren(t, true));
            return parts;
        }

        /// <summary>Every kind of part, in the order they are built. A new kind goes here and in Refresh below.</summary>
        internal static readonly System.Type[] PartTypes =
        {
            typeof(BuilderWall), typeof(BuilderFloor), typeof(BuilderColumn), typeof(BuilderStairs), typeof(BuilderRailing), typeof(BuilderRoof),
            typeof(BuilderRoofWindow), typeof(BuilderChimney), typeof(BuilderSolar), typeof(BuilderRug),
            typeof(BuilderMoulding), typeof(BuilderOpeningModel), typeof(BuilderSpiralStairs), typeof(BuilderCutTarget),
        };

        // what the Profiler shows: the whole refresh and each kind of part
        static readonly Unity.Profiling.ProfilerMarker refreshMarker = new Unity.Profiling.ProfilerMarker("BasicBuilder.RefreshAll");
        static readonly Dictionary<System.Type, Unity.Profiling.ProfilerMarker> partMarkers = new Dictionary<System.Type, Unity.Profiling.ProfilerMarker>();

        /// <summary>When set (the stress bench): the time (ms) each step of the refreshes took, added up.</summary>
        internal static Dictionary<string, double> Timing;

        /// <summary>For the stress bench: how many times something happened (kept with the timings, as "count ...").</summary>
        internal static void Count(string name)
        {
            if (Timing == null) return;
            Timing.TryGetValue("count " + name, out double was);
            Timing["count " + name] = was + 1;
        }

        internal readonly struct Timed : System.IDisposable
        {
            readonly string name;
            readonly long start;
            public Timed(string name) { this.name = name; start = Timing != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0; }
            public void Dispose()
            {
                if (Timing == null || name == null) return;
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Timing.TryGetValue(name, out double was);
                Timing[name] = was + ms;
            }
        }

        public static bool Refresh(Component part, bool force)
        {
            if (part == null) return false;
            var t = part.GetType();
            if (!partMarkers.TryGetValue(t, out var marker)) partMarkers[t] = marker = new Unity.Profiling.ProfilerMarker("BasicBuilder.Refresh " + t.Name);
            using var _ = marker.Auto();
            using var __ = new Timed(Timing != null ? t.Name : null);
            bool built = RefreshPart(part, force);
            SimpleColliders.FollowLayer(part);
            // a rebuilt part may now be inside or outside, or have new renderers
            if (built)
            {
                InteriorView.Touched(part); InsideVisibility.Touched(part); BuildingLook.Touched(part);
                var root = RootOf(part.gameObject);
                rebuiltRoots.Add(root);
                rebuiltSince.Add(root);
            }
            return built;
        }

        static bool RefreshPart(Component part, bool force) => part switch
        {
            BuilderWall w => Refresh(w, force),
            BuilderFloor f => Refresh(f, force),
            BuilderColumn c => Refresh(c, force),
            BuilderStairs st => Refresh(st, force),
            BuilderRailing rl => Refresh(rl, force),
            BuilderRoof rf => Refresh(rf, force),
            BuilderRoofWindow rw => Refresh(rw, force),
            BuilderChimney ch => Refresh(ch, force),
            BuilderSolar so => Refresh(so, force),
            BuilderRug ru => Refresh(ru, force),
            BuilderMoulding md => Refresh(md, force),
            BuilderOpeningModel om => Refresh(om, force),
            BuilderSpiralStairs sp => Refresh(sp, force),
            BuilderCutTarget ct => Refresh(ct, force),
            _ => false,
        };

        /// <summary>Rebuilds the parts in the open scenes (or prefab) that changed, or every one (<paramref name="force"/>).</summary>
        public static void RefreshAll(bool force = false)
        {
            using var _ = refreshMarker.Auto();
            var stage = StageUtility.GetCurrentStageHandle();
            // while a handle, a slider or the move tool is held, only the selection and the parts it sits in or holds follow
            // the mouse, found from the selection without going through the scene; the rest (the walls joined to it, the
            // floors, the railings) is rebuilt once it is let go
            var held = !force && GUIUtility.hotControl != 0 ? Selection.transforms : null;
            // only from the editor's update: a script setting a field (without marking it changed) and refreshing itself is
            // looked at in full
            bool quickly = !force && held == null && fromUpdate;
            if (!quickly)
            {
                // rooms set their walls', floors' and roofs' shapes first (while held, only when a room is part of it)
                using (new Timed("rooms"))
                {
                    if (held == null) RoomLayout.UpdateAll();
                    else RoomLayout.UpdateIn(System.Array.ConvertAll(held, s => s != null ? s.gameObject : null));
                }
                // and arrays lay out their copies (while held, only when an array is part of it)
                if (held == null || System.Array.Exists(held, s => s.GetComponentInChildren<BuilderArray>(true) != null || s.GetComponentInParent<BuilderArray>(true) != null))
                    using (new Timed("arrays")) ArrayOps.UpdateAll();
            }
            var finding = new Timed("finding parts");
            var parts = new List<Component>();
            if (held != null)
            {
                deferred = true;
                var seen = new HashSet<Component>();
                foreach (var t in PartTypes)
                    foreach (var s in held)
                        if (s != null && stage.Contains(s.gameObject))
                        {
                            foreach (var p in s.GetComponentsInChildren(t, true)) if (seen.Add(p)) parts.Add(p);
                            foreach (var p in s.GetComponentsInParent(t, true)) if (seen.Add(p)) parts.Add(p);
                        }
            }
            else parts.AddRange(PartsInStage(stage));
            finding.Dispose();
            // the buildings nothing that shapes them changed in since they were last found up to date are passed over
            // the buildings nothing that shapes them changed in: their rooms and arrays are not laid out again either (those
            // looked at are, and the parts found again if that made or took away objects)
            Quick quick = null;
            if (quickly)
            {
                bool rescanned = partsRescanned;
                quick = QuickCheck(parts);
                long shape = HierarchyKey(stage);
                using (new Timed("rooms"))
                    RoomLayout.UpdateThese(stageRooms.Where(r => r != null && (r.GetComponentInParent<Building>(true) is var b && (b == null || quick.looked.Contains(b)))));
                using (new Timed("arrays"))
                {
                    if (rescanned) ArrayOps.UpdateAll();
                    else ArrayOps.UpdateIn(quick.looked.Where(b => b != null).Select(b => b.gameObject).Concat(quick.loose.Where(p => p != null).Select(p => RootOf(p.gameObject))));
                }
                if (HierarchyKey(stage) != shape)
                {
                    parts.Clear();
                    parts.AddRange(PartsInStage(stage));
                    quick = QuickCheck(parts);
                }
            }
            bool any = Refresh(quick != null ? quick.toLook : parts, force);
            if (held == null)
            {
                using var remembering = new Timed("remembering places");
                var roots = new HashSet<GameObject>();
                foreach (var p in parts) if (p != null) roots.Add(RootOf(p.gameObject));
                // those gone forgotten; then remembered again only the roots never remembered, moved, or with a part rebuilt
                // (one changed otherwise keeps its old change count: an undo then looks at it once more, nothing worse)
                foreach (var r in rootBounds.Keys.Where(r => r == null || !roots.Contains(r)).ToList()) ForgetRoot(r);
                foreach (var r in stamps.Keys.Where(r => r == null || !roots.Contains(r)).ToList()) ForgetRoot(r);
                foreach (var kv in partBounds.Where(kv => kv.Value.root == null || !roots.Contains(kv.Value.root)).ToList()) partBounds.Remove(kv.Key);
                foreach (var r in roots)
                    if (force || rebuiltRoots.Contains(r) || !stamps.ContainsKey(r) || !rootMatrix.TryGetValue(r, out var m) || m != r.transform.localToWorldMatrix)
                        Remember(r);
                rebuiltRoots.Clear();
                topMaybeChanged = false;
                topKey = TopKey();
                RememberCutters();
            }
            // once the places are remembered: the keys for the next quick check
            if (quick != null) using (new Timed("quick check")) QuickRemember(quick);
            if (any) SceneView.RepaintAll();
        }

        // the parts in the open scenes (or prefab), found once and again only when objects or components came or went, a
        // scene opened or closed, the stage changed or an undo ran
        static List<Component> stageParts;
        static StageHandle partsStage;
        static bool partsStale = true;
        // a refresh the editor's update started (the change events of the frame are in): only it uses the kept list; one
        // called straight after making a part (in the same frame) looks again
        static bool fromUpdate;

        /// <summary>The parts in the stage now (kept between refreshes; see above).</summary>
        internal static List<Component> PartsInStage(StageHandle stage)
        {
            long shape = HierarchyKey(stage);
            if (!fromUpdate || partsStale || stageParts == null || stage != partsStage || shape != partsShape)
            {
                partsShape = shape;
                stageParts = new List<Component>();
                foreach (var t in PartTypes)
                    foreach (Component p in Resources.FindObjectsOfTypeAll(t))
                        if (p != null && !EditorUtility.IsPersistent(p) && stage.Contains(p.gameObject)) stageParts.Add(p);
                stageRooms = new List<BuilderRoom>();
                foreach (BuilderRoom r in Resources.FindObjectsOfTypeAll(typeof(BuilderRoom)))
                    if (r != null && !EditorUtility.IsPersistent(r) && stage.Contains(r.gameObject)) stageRooms.Add(r);
                partsStage = stage;
                partsStale = false;
                partsRescanned = true;
            }
            else { stageParts.RemoveAll(p => p == null); partsRescanned = false; }
            return stageParts;
        }

        static void PartsMayHaveChanged() => partsStale = true;

        static long partsShape;
        // the rooms in the stage, found with the parts; and whether the parts were found again at the last look
        static List<BuilderRoom> stageRooms = new List<BuilderRoom>();
        static bool partsRescanned;

        /// <summary>
        /// The open scenes' (or prefab's) top objects and how many objects each holds: an object made or deleted moves it at
        /// once, before its change event comes (a part added to an object that was there already waits for the event).
        /// </summary>
        static long HierarchyKey(StageHandle stage)
        {
            unchecked
            {
                long k = 17;
                void Add(UnityEngine.SceneManagement.Scene s)
                {
                    if (!s.isLoaded) return;
                    k = k * 31 + s.GetHashCode();
                    foreach (var r in s.GetRootGameObjects()) k = k * 31 + r.GetInstanceID() * 7L + r.transform.hierarchyCount;
                }
                var prefab = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
                if (prefab != null && stage == prefab.stageHandle) Add(prefab.scene);
                else for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) Add(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i));
                return k;
            }
        }

        // ------------------------------------------------------------------ quick check

        /// <summary>
        /// Counts what may shape any building from outside it: the settings and the assets (materials, surfaces, models), and
        /// unknown changes. Moving the camera, selecting, hiding or Performance Mode never count.
        /// </summary>
        internal static int OutsideRevision;
        // each building's quick key when all its parts were last found up to date
        static readonly Dictionary<Building, long> verified = new Dictionary<Building, long>();
        internal static int QuickSkipped;

        sealed class Quick
        {
            public List<Component> toLook;
            public HashSet<Building> looked = new HashSet<Building>();
            public Dictionary<Building, long> keys;
            public List<Component> loose;
        }

        // what reached in from outside when the buildings were last found up to date (see OutsideNow)
        static long verifiedOutside;

        /// <summary>What may reach into any building from outside: the settings and assets, the cutters, the parts outside buildings.</summary>
        static long OutsideNow(List<Component> loose)
        {
            unchecked
            {
                long outside = OutsideRevision;
                foreach (var c in BuilderBooleanCutter.Enabled)
                    if (c != null) outside = outside * 31 + c.GetInstanceID() * 7 + EditorUtility.GetDirtyCount(c) * 131 + c.transform.localToWorldMatrix.GetHashCode();
                foreach (var p in loose)
                    if (p != null) outside = outside * 31 + p.GetInstanceID() * 7 + EditorUtility.GetDirtyCount(p) * 131 + p.transform.localToWorldMatrix.GetHashCode();
                return outside;
            }
        }

        /// <summary>The parts of the buildings whose quick key moved (and every part outside a building); null to look at all.</summary>
        static Quick QuickCheck(List<Component> parts)
        {
            using var _ = new Timed("quick check");
            var keyOf = new Dictionary<Building, long>();
            Building Of(Component p) => p.GetComponentInParent<Building>(true);
            var byBuilding = new Dictionary<Building, List<Component>>();
            var loose = new List<Component>();
            foreach (var p in parts)
            {
                if (p == null) continue;
                var b = Of(p);
                if (b == null) { loose.Add(p); continue; }
                if (!byBuilding.TryGetValue(b, out var l)) byBuilding[b] = l = new List<Component>();
                l.Add(p);
            }
            bool outsideSame = OutsideNow(loose) == verifiedOutside;
            long Own(Building b)
            {
                if (!keyOf.TryGetValue(b, out long k)) keyOf[b] = k = FloorEdges.KeyOf(b);
                return k;
            }
            var keys = new Dictionary<Building, long>();
            var looked = new HashSet<Building>();
            var toLook = new List<Component>(loose);
            foreach (var kv in byBuilding)
            {
                long k = QuickKey(kv.Key, Own);
                keys[kv.Key] = k;
                bool same = outsideSame && verified.TryGetValue(kv.Key, out long was) && was == k;
                // a part that lost its mesh (a compact scene) is always looked at
                if (same) foreach (var p in kv.Value) if (p.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh == null) { same = false; break; }
                if (same) { QuickSkipped += kv.Value.Count; continue; }
                toLook.AddRange(kv.Value);
                looked.Add(kv.Key);
            }
            return new Quick { toLook = toLook, keys = keys, looked = looked, loose = loose };
        }

        /// <summary>A building's own key with its neighbours' (those touching it).</summary>
        static long QuickKey(Building b, System.Func<Building, long> own)
        {
            unchecked
            {
                long k = own(b);
                if (rootBounds.TryGetValue(b.gameObject, out var bounds))
                {
                    bounds.Expand(NeighbourGap * 2f);
                    long n = 0;
                    foreach (var r in rootIndex.QueryBounds(bounds))
                    {
                        if (r == null || r == b.gameObject) continue;
                        var nb = r.GetComponent<Building>();
                        n += nb != null ? own(nb) * 31 + r.GetInstanceID() : r.GetInstanceID() * 17L + EditorUtility.GetDirtyCount(r.transform);
                    }
                    k = k * 31 + n;
                }
                else k = k * 31 + 7; // never placed: looked at until it is
                return k;
            }
        }

        /// <summary>After the refresh: each building's key as it is now (those looked at, and beside them, counted again), for the next quick check.</summary>
        static void QuickRemember(Quick quick)
        {
            var before = quick.keys;
            // as things are after the refresh: a part outside buildings that changed itself in it is not a change next time
            verifiedOutside = OutsideNow(quick.loose);
            var keyOf = new Dictionary<Building, long>();
            long Own(Building b)
            {
                if (!keyOf.TryGetValue(b, out long k)) keyOf[b] = k = FloorEdges.KeyOf(b);
                return k;
            }
            // those looked at may have had a change count moved without a rebuild: counted again, as those rebuilt
            var redo = new HashSet<Building>(quick.looked);
            foreach (var r in rebuiltSince)
                if (r != null && r.TryGetComponent<Building>(out var rb)) redo.Add(rb);
            rebuiltSince.Clear();
            verified.Clear();
            foreach (var kv in before)
            {
                if (kv.Key == null) continue;
                // one rebuilt, or touching one rebuilt, has a new key; the others keep theirs
                bool near = redo.Contains(kv.Key);
                if (!near && rootBounds.TryGetValue(kv.Key.gameObject, out var bounds))
                {
                    bounds.Expand(NeighbourGap * 2f);
                    foreach (var r in rootIndex.QueryBounds(bounds))
                        if (r != null && r.TryGetComponent<Building>(out var nb) && redo.Contains(nb)) { near = true; break; }
                }
                verified[kv.Key] = near ? QuickKey(kv.Key, Own) : kv.Value;
            }
        }

        // the roots with a part rebuilt since the quick check (see QuickRemember)
        static readonly HashSet<GameObject> rebuiltSince = new HashSet<GameObject>();

        /// <summary>Whether an asset may be used by buildings (unknown ones: yes); lighting, audio, scripts and the like are not.</summary>
        static bool ShapesBuildings(int instanceId)
        {
            var o = EditorUtility.InstanceIDToObject(instanceId);
            if (o == null) return true;
            if (o is Material || o is Mesh || o is GameObject || o is Texture || o is Shader) return true;
            var ns = o.GetType().Namespace;
            if (ns != null && ns.StartsWith("BasicBuilder")) return true;
            return !(o is ScriptableObject || o is MonoScript || o is AnimationClip || o is AudioClip || o is LightingSettings
                     || o is TerrainData || o is UnityEditor.Animations.AnimatorController);
        }

        /// <summary>For the tests: whether the kept list (when it is not to be found again anyway) holds what a search finds.</summary>
        internal static bool KeptPartsMatch(out int kept, out int found)
        {
            var stage = StageUtility.GetCurrentStageHandle();
            var scan = new HashSet<Component>();
            foreach (var t in PartTypes)
                foreach (Component p in Resources.FindObjectsOfTypeAll(t))
                    if (p != null && !EditorUtility.IsPersistent(p) && stage.Contains(p.gameObject)) scan.Add(p);
            found = scan.Count;
            if (partsStale || stageParts == null || stage != partsStage) { kept = found; return true; }
            var k = new HashSet<Component>(stageParts.Where(p => p != null));
            kept = k.Count;
            return k.SetEquals(scan);
        }

        /// <summary>Rebuilds the parts under an object (a building) that changed, or all of them, once its rooms and arrays are laid out.</summary>
        public static void RefreshUnder(GameObject root, bool force)
        {
            using var _ = refreshMarker.Auto();
            RoomLayout.UpdateIn(new[] { root });
            ArrayOps.UpdateIn(new[] { root });
            var parts = new List<Component>();
            foreach (var t in PartTypes) parts.AddRange(root.GetComponentsInChildren(t, true));
            if (Refresh(parts, force)) SceneView.RepaintAll();
            Remember(RootOf(root));
            RememberTop();
            // the cutters are not remembered here: one moved meanwhile is still to be followed by the next local refresh
        }

        /// <summary>Rebuilds these parts (those that changed, or all), finding the walls by place and the cutters once for all of them.</summary>
        public static bool Refresh(List<Component> parts, bool force)
        {
            Checked += parts.Count;
            bool walls, cutters, edges, stairs;
            using (new Timed("passes begun"))
            {
                walls = WallJoins.BeginPass(); cutters = BooleanOps.BeginPass(); edges = FloorEdges.BeginPass(); stairs = FloorHoles.BeginPass();
            }
            // everything built again: each mesh made once afresh in this pass (not taken from one built before it), then
            // shared by the parts built the same way
            if (force) sameAs.Clear();
            bool colliders = SimpleColliders.BeginPass();
            try
            {
                bool any = false;
                foreach (var p in parts) any |= Refresh(p, force);
                return any;
            }
            finally
            {
                wallMeshed.Clear();
                if (colliders) SimpleColliders.EndPass();
                if (walls) WallJoins.EndPass();
                if (cutters) BooleanOps.EndPass();
                if (edges) FloorEdges.EndPass();
                if (stairs) FloorHoles.EndPass();
            }
        }

        /// <summary>
        /// A part that is switched off (or on something that is) keeps the mesh it has: its openings, level and holes
        /// cannot be found while it is off, so a rebuild would lose them. It is rebuilt once it is on again.
        /// </summary>
        static bool Off(Component part) => part != null && !part.gameObject.activeInHierarchy;

        public static IReadOnlyList<string> Warnings(Object part)
        {
            if (part == null) return System.Array.Empty<string>();
            warnings.TryGetValue(Ids.Of(part), out var own);
            if (!geometry.TryGetValue(Ids.Of(part), out var mesh) || mesh.Count == 0) return own ?? (IReadOnlyList<string>)System.Array.Empty<string>();
            var all = new List<string>(own ?? new List<string>());
            foreach (var issue in mesh) all.Add("Mesh: " + issue.Message);
            return all;
        }

        /// <summary>What the mesh checks found in a part's mesh when it was last built (Settings > Check Meshes).</summary>
        internal static IReadOnlyList<BakeChecks.Issue> MeshIssues(Object part) =>
            part != null && geometry.TryGetValue(Ids.Of(part), out var l) ? l : (IReadOnlyList<BakeChecks.Issue>)System.Array.Empty<BakeChecks.Issue>();

        static readonly Dictionary<int, List<BakeChecks.Issue>> geometry = new Dictionary<int, List<BakeChecks.Issue>>();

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
            WallJoins.Apply(w, spec);
            var info = new WallInfo { spec = spec, path = new WallPath(spec.path, spec.closed, spec.startCap, spec.endCap) };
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
                trim = o.trim,
                trimSides = o.trimSides,
                trimWidth = o.trimWidth,
                trimDepth = o.trimDepth,
                sill = o.sill,
                sillDepth = o.sillDepth,
                sillOverhang = o.sillOverhang,
                sillThickness = o.sillThickness,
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
            if (Off(w)) return false;
            var fit = new Timed("wall: fit models");
            if (w != null)
                foreach (var o in w.GetComponentsInChildren<BuilderOpening>())
                    if (o.Wall == w) OpeningOps.FitModelToHole(o);
            fit.Dispose();
            if (w == null || w.points.Count < 2) return false;
            var describing = new Timed("wall: describe");
            var collider = SimpleColliders.Resolve(ref w.colliderType, w.generateCollider, true);
            var info = Describe(w);
            foreach (var o in info.openings) Snap(o, w, info);
            describing.Dispose();
            var specTime = new Timed("wall: openings, materials, cutters");
            var (mats, wallFields, cutters, booleans) = WallSpecOf(w, info, true);
            specTime.Dispose();
            var signing = new Timed("wall: signature");
            string sig = WallSignature(w, info.spec, mats.ToArray(), cutters);
            signing.Dispose();
            var mf = w.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, w, sig, w.signature)) return false;

            // a wall built the same way as one already built in this pass (its mesh shared): what the mesher worked out
            // for that one holds for this one too, unless something was refused or warned of (those name its own openings)
            string shareKey = booleans.Count == 0 ? "Wall|" + w.gameObject.scene.handle + "|" + sig : null;
            MeshBuilder mb = null;
            WallMesher.Result res;
            int[] counts = null;
            if (shareKey != null && wallMeshed.TryGetValue(shareKey, out var done) && TwinOf(shareKey, sig) != null)
            {
                res = done.res;
                counts = done.counts;
                Count("wall meshers skipped (twin in this pass)");
            }
            else
            {
                mb = new MeshBuilder();
                using (new Timed("wall: mesher")) res = WallMesher.Build(mb, info.spec);
                if (shareKey != null && res.refused.Count == 0 && res.warnings.Count == 0)
                {
                    var c = new int[mats.Count];
                    for (int i = 0; i < c.Length; i++) c[i] = mb.TrianglesIn(i);
                    wallMeshed[shareKey] = (res, c);
                }
            }
            foreach (var o in info.openings) issues.Remove(o);
            foreach (var (source, reason) in res.refused)
            {
                if (source is BuilderBooleanCutter rc)
                {
                    // a cutter the grid could not take (a corner, an overlap...) is cut with a boolean instead
                    if (!booleans.Contains(rc)) booleans.Add(rc);
                    Report(rc, w, "boolean (" + reason.TrimEnd('.') + ")");
                    continue;
                }
                if (source != null) issues[source] = reason;
            }
            warnings[Ids.Of(w)] = res.warnings.FindAll(m => !cutters.Exists(c => m.StartsWith(c.name + ":")));
            collider = WithCuts(collider, booleans);
            using (new Timed("wall: apply"))
                Apply(w, mb, mats.ToArray(), mats.Count, collider == PartCollider.Mesh, "Wall", wallFields.ToArray(), booleans, WallMesher.SlotJamb, sig, counts);
            using (new Timed("wall: boxes"))
                WallBoxes(w, info, res.built, collider == PartCollider.Simple);
            using (new Timed("tidy colliders"))
                SimpleColliders.Tidy(w);
            w.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(w);
            return true;
        }

        /// <summary>
        /// A wall's spec past its description: its materials' slots, zones, openings and cutters. Live (a refresh) reports
        /// on its cutters; not live (a check of the mesh it would get) changes nothing.
        /// </summary>
        static (List<Material> mats, List<(Object, string)> wallFields, List<BuilderBooleanCutter> cutters, List<BuilderBooleanCutter> booleans) WallSpecOf(BuilderWall w, WallInfo info, bool live)
        {
            // the wall's four slots, then one per extra material of the openings (reveals, trims)
            var mats = new List<Material>(WallMaterials(w));
            var wallFields = new List<(Object, string)>(Fields(w, "frontMaterial", "backMaterial", "edgeMaterial", "jambMaterial"));
            int? SlotOf(Material m, Object owner, string field)
            {
                if (m == null) return null;
                int i = mats.IndexOf(m);
                if (i < 0) { mats.Add(m); wallFields.Add((owner, field)); i = mats.Count - 1; }
                return i;
            }
            // where its room's wall faces into another room, the front takes the back's material
            foreach (var sp in w.insideSpans) if (sp.y > sp.x) info.spec.zones.Add((1, sp.x, sp.y, float.MaxValue, 1));
            for (int zi = 0; zi < w.zones.Count; zi++)
            {
                var z = w.zones[zi];
                int? zs = SlotOf(z.material, w, $"zones.Array.data[{zi}].material");
                if (zs.HasValue && z.to > z.from) info.spec.zones.Add((z.back ? -1 : 1, z.from, z.to, z.height > 0f ? info.Bottom + z.height : float.MaxValue, zs.Value));
            }
            if (SlotOf(w.wainscotMaterial, w, "wainscotMaterial") is int low)
                foreach (int side in new[] { 1, -1 })
                    if (w.wainscotSides == MouldingSides.Both || w.wainscotSides == MouldingSides.Front == side > 0)
                        info.spec.zones.Add((side, 0f, float.MaxValue, info.Bottom + w.wainscotHeight, low));
            foreach (var o in info.openings)
            {
                var os = OpeningSpecOf(o, w, info);
                os.jambSlot = SlotOf(o.jambMaterial, o, "jambMaterial");
                if (o.trim || o.sill)
                {
                    // a trim always has a slot of its own, so a material dropped on it lands on the trim
                    mats.Add(ThemeOps.Pick(o, "trimMaterial", o.trimMaterial, mats[os.jambSlot ?? WallMesher.SlotJamb]));
                    wallFields.Add((o, "trimMaterial"));
                    os.trimSlot = mats.Count - 1;
                }
                info.spec.openings.Add(os);
            }
            // boolean cutters: woven into the grid where they can be, a boolean afterwards where not
            var cutters = BooleanOps.Touching(BooleanOps.PartBounds(w), CutterTargets.Walls);
            var booleans = new List<BuilderBooleanCutter>();
            foreach (var c in cutters)
            {
                OpeningSpec cs = default;
                var outcome = c.mode == CutterMode.Boolean ? CutterWeave.Outcome.Boolean : CutterWeave.ForWall(c, w, info, out cs);
                if (outcome == CutterWeave.Outcome.Woven)
                {
                    cs.jambSlot = SlotOf(c.revealMaterial, c, "revealMaterial");
                    info.spec.openings.Add(cs);
                }
                else if (outcome == CutterWeave.Outcome.Boolean) booleans.Add(c);
                if (live) Report(c, w, outcome == CutterWeave.Outcome.Nothing ? "does not reach a face" : outcome.ToString().ToLowerInvariant());
            }

            return (mats, wallFields, cutters, booleans);
        }

        /// <summary>The wall's mesher run again on its present settings (nothing in the scene changes): what it would build, and what it refused.</summary>
        internal static (MeshBuilder mb, WallMesher.Result res) BuildAgain(BuilderWall w)
        {
            var info = Describe(w);
            WallSpecOf(w, info, false);
            var mb = new MeshBuilder();
            return (mb, WallMesher.Build(mb, info.spec));
        }

        internal static Material[] WallMaterials(BuilderWall w)
        {
            var front = ThemeOps.Pick(w, "frontMaterial", w.frontMaterial, DefaultMaterial(BuilderSettings.instance.wallMaterial));
            return new[]
            {
                front,
                ThemeOps.Pick(w, "backMaterial", w.backMaterial, front),
                ThemeOps.Pick(w, "edgeMaterial", w.edgeMaterial, front),
                ThemeOps.Pick(w, "jambMaterial", w.jambMaterial, front),
            };
        }

        public const string CollidersName = SimpleColliders.Name;

        /// <summary>Bumped when the meshes change for the same settings (a UV fix): parts made before rebuild once.</summary>
        const string GeometryVersion = "g7";
        internal static string GeometryVersionId => GeometryVersion;

        /// <summary>The signature a builder mesh was built from this session (null for one not known).</summary>
        internal static string SignatureOf(Mesh mesh) => mesh != null && built.TryGetValue(mesh, out var s) ? s : null;

        /// <summary>Boxes know nothing of a free-form cut: a part with one gets its mesh as the collider instead.</summary>
        static PartCollider WithCuts(PartCollider collider, List<BuilderBooleanCutter> booleans) =>
            collider == PartCollider.Simple && booleans.Count > 0 ? PartCollider.Mesh : collider;

        /// <summary>
        /// Box colliders for a wall: the fewest boxes that fill each straight piece around its openings (rows merged
        /// along the wall or columns merged up, whichever is fewer), lengthened at the corners so they close.
        /// shortcut: round and arched openings are blocked by their bounding box; use a mesh collider where that matters.
        /// </summary>
        static void WallBoxes(BuilderWall w, WallInfo info, List<OpeningSpec> openings, bool on)
        {
            var holder = SimpleColliders.Holder(w, on);
            if (holder == null) return;
            var path = info.path;
            float bottom = info.Bottom, top = info.Top, t = Mathf.Max(0.01f, info.spec.thickness), x = info.spec.offset;
            var through = openings.FindAll(o => o.kind != OpeningKind.Niche); // those the wall really has
            var st = path.stations;
            for (int p = 0; p + 1 < st.Length; p++)
            {
                float s0 = st[p], s1 = st[p + 1];
                if (s1 - s0 < 1e-3f) continue;
                var xs = new List<float> { s0, s1 };
                var ys = new List<float> { bottom, top };
                var here = through.FindAll(o => o.s1 > s0 + 1e-4f && o.s0 < s1 - 1e-4f);
                foreach (var o in here)
                {
                    xs.Add(Mathf.Clamp(o.s0, s0, s1)); xs.Add(Mathf.Clamp(o.s1, s0, s1));
                    ys.Add(Mathf.Clamp(o.v0, bottom, top)); ys.Add(Mathf.Clamp(o.v1, bottom, top));
                }
                xs = Distinct(xs); ys = Distinct(ys);
                var solid = new bool[xs.Count - 1, ys.Count - 1];
                for (int i = 0; i + 1 < xs.Count; i++)
                    for (int j = 0; j + 1 < ys.Count; j++)
                    {
                        float cx = (xs[i] + xs[i + 1]) * 0.5f, cy = (ys[j] + ys[j + 1]) * 0.5f;
                        solid[i, j] = !here.Exists(o => cx > o.s0 && cx < o.s1 && cy > o.v0 && cy < o.v1);
                    }
                // a corner inside the path: lengthen by half the thickness so the boxes meet outside the corner too
                bool cornerA = path.closed || p > 0, cornerB = path.closed || p + 2 < st.Length;
                foreach (var (a, b, lo, hi) in SimpleColliders.Cover(xs, ys, solid))
                {
                    Vector3 p0 = path.Position(a, x, (lo + hi) * 0.5f), p1 = path.Position(b, x, (lo + hi) * 0.5f);
                    var d = p1 - p0;
                    var dir = new Vector3(d.x, 0f, d.z).normalized;
                    float ea = cornerA && a <= s0 + 1e-4f ? t * 0.5f : 0f, eb = cornerB && b >= s1 - 1e-4f ? t * 0.5f : 0f;
                    SimpleColliders.Box(holder, (p0 + p1) * 0.5f + dir * ((eb - ea) * 0.5f), Quaternion.FromToRotation(Vector3.right, dir),
                        new Vector3(d.magnitude + ea + eb, hi - lo, t));
                }
            }
        }

        static List<float> Distinct(List<float> l)
        {
            l.Sort();
            var r = new List<float>();
            foreach (float v in l) if (r.Count == 0 || v - r[r.Count - 1] > 1e-4f) r.Add(v);
            return r;
        }

        /// <summary>
        /// A floor's simple colliders (in its plan, between bottom and top): boxes for a floor whose sides all meet
        /// square, else few convex pieces: a box for each rectangular one, a thin convex
        /// mesh for the others, so sloped and round sides are followed exactly.
        /// </summary>
        static void FloorBoxes(BuilderFloor f, List<(List<Vector2> outline, List<List<Vector2>> holes)> parts, float bottom, float top, bool on)
        {
            var holder = SimpleColliders.Holder(f, on);
            if (holder == null) return;
            void Box(Vector2 c, Vector2 size, Vector2 axis) => SimpleColliders.Box(holder, new Vector3(c.x, (bottom + top) * 0.5f, c.y),
                Quaternion.FromToRotation(Vector3.right, new Vector3(axis.x, 0f, axis.y)), new Vector3(size.x, top - bottom, size.y));
            foreach (var (outline, holes) in parts)
            {
                var pieces = SimpleColliders.Rectilinear(outline, holes) ? null : SimpleColliders.ConvexPieces(outline, holes);
                if (pieces == null || pieces.Count == 0)
                {
                    foreach (var (c, size, axis) in SimpleColliders.FloorRects(outline, holes)) Box(c, size, axis);
                    continue;
                }
                foreach (var piece in pieces)
                {
                    if (SimpleColliders.Rectangle(piece, out var c, out var size, out var axis)) Box(c, size, axis);
                    else SimpleColliders.Prism(holder, piece, bottom, top);
                }
            }
        }

        /// <summary>A capsule round a round or polygon column's shaft, a box round a square one.</summary>
        static void ColumnCollider(BuilderColumn c, ColumnSpec spec, bool on)
        {
            var holder = SimpleColliders.Holder(c, on);
            if (holder == null) return;
            float h = Mathf.Max(0.05f, spec.height);
            if (spec.section == ColumnSection.Rectangle)
            {
                SimpleColliders.Box(holder, new Vector3(0f, h * 0.5f, 0f), Quaternion.identity, new Vector3(spec.width, h, spec.depth));
                return;
            }
            var go = new GameObject("Capsule");
            go.transform.SetParent(holder, false);
            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.radius = spec.width * 0.5f;
            cap.height = Mathf.Max(h, spec.width);
            cap.center = new Vector3(0f, h * 0.5f, 0f);
        }

        /// <summary>A box along every straight piece of the railing's line, as high as its rail (tilted with a flight).</summary>
        static void RailingBoxes(BuilderRailing rl, RailingSpec spec, bool on)
        {
            var holder = SimpleColliders.Holder(rl, on);
            if (holder == null) return;
            var path = spec.path;
            int n = path.Count, segments = spec.closed && n >= 3 ? n : n - 1;
            float width = Mathf.Max(spec.postSize, spec.railWidth, spec.panelThickness);
            float h = Mathf.Max(0.3f, spec.height);
            for (int i = 0; i < segments; i++)
            {
                if (path[i].breakAfter) continue;
                Vector3 a = path[i].p, b = path[(i + 1) % n].p, d = b - a;
                float len = d.magnitude;
                if (len < 0.01f) continue;
                Vector3 dir = d / len;
                Vector3 right = Vector3.Cross(Vector3.up, dir);
                if (right.sqrMagnitude < 1e-8f) continue;
                right.Normalize();
                Vector3 up = Vector3.Cross(dir, right);
                float cos = Mathf.Max(0.2f, Vector3.Dot(up, Vector3.up));
                // z along the piece, y up square to it, x across; as high as the rail straight above the line, the
                // posts at both ends inside
                SimpleColliders.Box(holder, (a + b) * 0.5f + Vector3.up * (h * 0.5f), Quaternion.LookRotation(dir, up),
                    new Vector3(width, h * cos, len + spec.postSize));
            }
        }

        static string WallSignature(BuilderWall w, WallSpec spec, Material[] mats, List<BuilderBooleanCutter> cutters)
        {
            var sb = new StringBuilder("W");
            BooleanOps.Sign(sb, w.transform, cutters);
            foreach (var p in w.points) Add(sb, p.position.x, p.position.y, p.radius, p.segments);
            Add(sb, spec.closed ? 1 : 0, spec.thickness, spec.bottom, spec.top, spec.offset, (int)w.colliderType);
            if (spec.path.Count > 0)
            {
                Vector2 a = spec.path[0].p, b = spec.path[spec.path.Count - 1].p;
                Vector2 sc = spec.startCap ?? Vector2.zero, ec = spec.endCap ?? Vector2.zero;
                Add(sb, a.x, a.y, b.x, b.y, sc.x, sc.y, ec.x, ec.y);
            }
            foreach (var hub in spec.hubs) { sb.Append('U'); foreach (var q in hub) Add(sb, q.x, q.y); }
            foreach (var z in spec.zones) Add(sb, z.side, z.s0, z.s1, z.top, z.slot);
            foreach (var o in spec.openings)
                Add(sb, o.s0, o.s1, o.v0, o.v1, (int)o.kind, (int)o.shape, o.rise, o.quarterSegments, o.nicheDepth, o.back ? 1 : 0,
                    o.jambSlot ?? -1, o.trim ? 1 : 0, (int)o.trimSides, o.trimWidth, o.trimDepth, o.trimSlot ?? -1,
                    o.sill ? 1 : 0, o.sillDepth, o.sillOverhang, o.sillThickness);
            AddCommon(sb, mats, w);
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
            if (Off(f)) return false;
            if (f == null || f.points.Count < 3) return false;
            var collider = SimpleColliders.Resolve(ref f.colliderType, f.generateCollider, false);
            var s = BuilderSettings.instance;
            var top = ThemeOps.Pick(f, "topMaterial", f.topMaterial, DefaultMaterial(s.floorMaterial));
            var mats = new List<Material> { top, ThemeOps.Pick(f, "bottomMaterial", f.bottomMaterial, top), ThemeOps.Pick(f, "edgeMaterial", f.edgeMaterial, top) };
            var fields = new List<(Object, string)>(Fields(f, "topMaterial", "bottomMaterial", "edgeMaterial"));
            float thick = FloorThickness(f);
            // an edge without a material of its own, on a wall's face: it goes on with the walls under it and over it
            var edges = f.edgeMaterial == null ? FloorEdges.Slots(f, f.topOffset - thick, mats, fields) : null;
            var holes = FloorHoles.Collect(f, thick, out var cutters, out var booleans);
            var sb = new StringBuilder("F");
            BooleanOps.Sign(sb, f.transform, cutters);
            foreach (var p in f.points) Add(sb, p.position.x, p.position.y, p.radius, p.segments);
            Add(sb, thick, f.topOffset, (int)collider);
            foreach (var h in holes) { sb.Append('H'); foreach (var n in h.outline) Add(sb, n.p.x, n.p.y, n.hard ? 1 : 0); }
            if (edges != null) foreach (var e in edges.Values) sb.Append(e.low).Append(',').Append(e.high).Append(e.outer ? 'o' : '-').Append(';');
            // a foundation skirt under the ground floor's outer sides
            var lvl = f.GetComponentInParent<BuildingLevel>();
            var bld = lvl != null ? lvl.Building : null;
            float skirt = bld != null && lvl.index == 0 ? bld.foundationDepth : 0f;
            // the outer sides, also when the edge has a material of its own
            var outer = skirt > 0f ? edges ?? FloorEdges.Slots(f, f.topOffset - thick, mats, fields) : null;
            if (outer != null && edges == null) foreach (var e in outer.Values) sb.Append(e.outer ? 'o' : '-');
            int skirtSlot = -1;
            if (skirt > 0f && bld.foundationMaterial != null)
            {
                skirtSlot = mats.IndexOf(bld.foundationMaterial);
                if (skirtSlot < 0) { mats.Add(bld.foundationMaterial); fields.Add((bld, "foundationMaterial")); skirtSlot = mats.Count - 1; }
            }
            Add(sb, skirt);
            AddCommon(sb, mats.ToArray(), f);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = f.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, f, sig, f.signature)) return false;

            var mb = new MeshBuilder();
            mb.EnsureSubmeshes(mats.Count);
            var refused = new List<int>();
            var outline = PlanOps.ToNodes(f.points, true);
            var holeLoops = holes.ConvertAll(h => h.outline);
            System.Func<Vector2, Vector2, (int, int)> edgeSlots = edges == null ? null : (a, b) => FloorEdges.At(edges, a, b);
            // stairwells and floor holes over the floor's edge (or over each other) are cut as notches; cutters are not
            var pieces = Shapes.Notch(outline, holeLoops, i => holes[i].cutter == null);
            var parts = new List<(List<Vector2> outline, List<List<Vector2>> holes)>();
            if (pieces == null)
            {
                Shapes.Slab(mb, outline, holeLoops, f.topOffset - thick, f.topOffset, 2, 0, 1, refused, edgeSlots);
                var cut = new List<List<Vector2>>();
                for (int i = 0; i < holes.Count; i++) if (!refused.Contains(i)) cut.Add(holes[i].outline.ConvertAll(n => n.p));
                parts.Add((outline.ConvertAll(n => n.p), cut));
            }
            else
            {
                foreach (var piece in pieces)
                {
                    var ph = piece.holes.ConvertAll(i => holeLoops[i]);
                    ph.AddRange(piece.extra);
                    var r = new List<int>();
                    Shapes.Slab(mb, piece.outline, ph, f.topOffset - thick, f.topOffset, 2, 0, 1, r, edgeSlots);
                    foreach (int k in r) if (k < piece.holes.Count) refused.Add(piece.holes[k]);
                    var cut = new List<List<Vector2>>();
                    for (int k = 0; k < ph.Count; k++) if (!r.Contains(k)) cut.Add(ph[k].ConvertAll(n => n.p));
                    parts.Add((piece.outline.ConvertAll(n => n.p), cut));
                }
                // a cutter on no piece (the notches took the whole floor) is cut with a boolean
                for (int i = 0; i < holes.Count; i++) if (holes[i].cutter != null && !pieces.Exists(p => p.holes.Contains(i))) refused.Add(i);
            }
            if (outer != null)
                foreach (var e in outer.Values)
                {
                    if (!e.outer) continue;
                    // from the slab's bottom down to the foundation's depth, facing out like the edge
                    Vector2 d = e.b - e.a;
                    var n = new Vector3(d.y, 0f, -d.x).normalized;
                    float top0 = f.topOffset - thick, bottom0 = Mathf.Min(top0 - 0.01f, -skirt);
                    PlanarFill.Add(mb, new List<Vector3> { new Vector3(e.a.x, bottom0, e.a.y), new Vector3(e.b.x, bottom0, e.b.y), new Vector3(e.b.x, top0, e.b.y), new Vector3(e.a.x, top0, e.a.y) },
                        n, UvFrame.Planar(n, new Vector3(0f, top0, 0f)), skirtSlot >= 0 ? skirtSlot : e.high);
                }
            var msgs = new List<string>();
            foreach (int i in refused)
            {
                if (holes[i].cutter != null) { if (!booleans.Contains(holes[i].cutter)) booleans.Add(holes[i].cutter); Report(holes[i].cutter, f, "boolean"); continue; }
                msgs.Add($"{holes[i].name}: does not fit inside the floor, or overlaps another hole.");
            }
            warnings[Ids.Of(f)] = msgs;
            collider = WithCuts(collider, booleans);
            Apply(f, mb, mats.ToArray(), mats.Count, collider == PartCollider.Mesh, "Floor", fields.ToArray(), booleans, 2, sig);
            FloorBoxes(f, parts, f.topOffset - thick, f.topOffset, collider == PartCollider.Simple);
            SimpleColliders.Tidy(f);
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
            if (Off(c)) return false;
            if (c == null) return false;
            var collider = SimpleColliders.Resolve(ref c.colliderType, c.generateCollider, false);
            var spec = Describe(c);
            var shaft = ThemeOps.Pick(c, "material", c.material, DefaultMaterial(BuilderSettings.instance.wallMaterial));
            var trim = c.trimMaterial != null ? c.trimMaterial : shaft;
            var mats = new[] { shaft, trim, c.capMaterial != null ? c.capMaterial : trim };
            var sb = new StringBuilder("C");
            Add(sb, (int)spec.section, spec.width, spec.depth, spec.cornerRadius, spec.cornerSegments, spec.sides, spec.height,
                spec.taper, spec.entasis, spec.shaftSegments, spec.capBottom ? 1 : 0, (int)collider);
            foreach (var r in spec.rings) Add(sb, (int)r.anchor, r.height, r.offset, r.radius, r.segments);
            AddCommon(sb, mats, c);
            var booleans = Booleans(c, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = c.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, c, sig, c.signature)) return false;

            var mb = new MeshBuilder();
            ColumnMesher.Build(mb, spec);
            collider = WithCuts(collider, booleans);
            ColumnCollider(c, spec, collider == PartCollider.Simple);
            SimpleColliders.Done(c);
            Apply(c, mb, mats, ColumnMesher.SlotCount, collider == PartCollider.Mesh, "Column", Fields(c, "material", "trimMaterial", "capMaterial"), booleans, 1, sig);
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
            if (Off(st)) return false;
            if (st == null) return false;
            if (!st.modules.Exists(m => m.kind == StairModuleKind.Flight)) return false;
            var spec = Describe(st);
            var step = ThemeOps.Pick(st, "stepMaterial", st.stepMaterial, DefaultMaterial(BuilderSettings.instance.floorMaterial));
            var side = st.sideMaterial != null ? st.sideMaterial : step;
            var mats = new[] { step, side, st.undersideMaterial != null ? st.undersideMaterial : side };
            var sb = new StringBuilder("S");
            foreach (var m in spec.modules) Add(sb, (int)m.kind, m.steps, m.depth, (int)m.turn);
            Add(sb, spec.width, spec.going, spec.rise, spec.autoSteps ? 1 : 0, spec.targetRiser, (int)spec.style, spec.slabThickness,
                spec.nosing, spec.nosingThickness, spec.uTurnGap, (int)st.colliderMode);
            AddCommon(sb, mats, st);
            var booleans = Booleans(st, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = st.GetComponent<MeshFilter>();
            var mc = st.GetComponent<MeshCollider>();
            bool rampOk = st.colliderMode != StairCollider.Ramp || mc != null && Owns(mc.sharedMesh, st);
            if (!force && UpToDate(mf.sharedMesh, st, sig, st.signature) && rampOk) return false;

            var mb = new MeshBuilder();
            StairMesher.Build(mb, spec, spec.style == StairStyle.Ramp);
            Apply(st, mb, mats, StairMesher.SlotCount, st.colliderMode != StairCollider.None, "Stairs", Fields(st, "stepMaterial", "sideMaterial", "undersideMaterial"), booleans, 2, sig);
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

        /// <summary>A spiral's collider: an older one takes Give Collider's choice.</summary>
        static StairCollider SpiralCollider(BuilderSpiralStairs st)
        {
            if ((int)st.colliderMode < 0) st.colliderMode = st.generateCollider ? StairCollider.Mesh : StairCollider.None;
            return st.colliderMode;
        }

        /// <summary>A helical slope from the column to the stairs' edge, from the floor to the top, its underside too.</summary>
        static MeshBuilder SpiralRamp(SpiralSpec s)
        {
            var mb = new MeshBuilder();
            int n = Mathf.Max(8, Mathf.CeilToInt(Mathf.Abs(s.turn) / 10f));
            float sign = s.clockwise ? -1f : 1f;
            Vector3 P(float r, int i, float lift)
            {
                float k = i / (float)n, a = sign * s.turn * k * Mathf.Deg2Rad;
                return new Vector3(Mathf.Cos(a) * r, s.rise * k + lift, Mathf.Sin(a) * r);
            }
            for (int i = 0; i < n; i++)
                foreach (float lift in new[] { 0f, -0.05f })
                {
                    var q = new List<Vector3> { P(s.columnRadius, i, lift), P(s.radius, i, lift), P(s.radius, i + 1, lift), P(s.columnRadius, i + 1, lift) };
                    var nrm = Vector3.Cross(q[1] - q[0], q[2] - q[0]).normalized;
                    if (nrm.y > 0f == lift < 0f) { q.Reverse(); nrm = -nrm; } // the top faces up, the underside down
                    PlanarFill.Add(mb, q, nrm, UvFrame.Planar(nrm, Vector3.zero), 0);
                }
            return mb;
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
                postCap = rl.postCap,
                turned = rl.turnedBalusters,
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
            if (Off(rl)) return false;
            if (rl == null) return false;
            var collider = SimpleColliders.Resolve(ref rl.colliderType, rl.generateCollider, false);
            var spec = Describe(rl);
            if (spec.path.Count < 2) return false;
            var rail = ThemeOps.Pick(rl, "railMaterial", rl.railMaterial, DefaultMaterial(BuilderSettings.instance.wallMaterial));
            var post = rl.postMaterial != null ? rl.postMaterial : rail;
            var mats = new[] { rail, post, rl.infillMaterial != null ? rl.infillMaterial : post };
            var sb = new StringBuilder("R");
            foreach (var n in spec.path) Add(sb, n.p.x, n.p.y, n.p.z, n.hard ? 1 : 0, n.tangent.x, n.tangent.z, n.pitch ? 1 : 0, n.breakAfter ? 1 : 0);
            Add(sb, spec.closed ? 1 : 0, spec.height, (int)spec.railShape, spec.railWidth, spec.railHeight, spec.bottomRail ? 1 : 0,
                spec.bottomRailHeight, spec.postSize, spec.postSpacing, (int)spec.infill, (int)spec.balusterShape, spec.balusterSize,
                spec.balusterGap, spec.panelThickness, spec.barCount, spec.going, (int)collider, (int)spec.postCap, spec.turned ? 1 : 0);
            AddCommon(sb, mats, rl);
            var booleans = Booleans(rl, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = rl.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, rl, sig, rl.signature)) return false;

            var mb = new MeshBuilder();
            RailingMesher.Build(mb, spec);
            collider = WithCuts(collider, booleans);
            RailingBoxes(rl, spec, collider == PartCollider.Simple);
            SimpleColliders.Tidy(rl);
            Apply(rl, mb, mats, RailingMesher.SlotCount, collider == PartCollider.Mesh, "Railing", Fields(rl, "railMaterial", "postMaterial", "infillMaterial"), booleans, 0, sig);
            rl.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(rl);
            return true;
        }

        // ------------------------------------------------------------------ roofs

        public static RoofSpec Describe(BuilderRoof r)
        {
            var spec = new RoofSpec
            {
                outline = PlanOps.ToNodes(r.points, true),
                type = r.type,
                pitch = r.pitch,
                overhang = Mathf.Max(0f, r.overhang),
                thickness = Mathf.Max(0.02f, r.thickness),
                gableThickness = Mathf.Max(0.02f, r.gableThickness),
                turn = r.turn,
                fillGables = r.fillGables,
                ceiling = r.ceiling,
                gutters = r.gutters,
                downpipes = r.downpipes,
                ridgeTiles = r.ridgeTiles,
                parapet = r.parapet,
            };
            var building = r.GetComponentInParent<Building>();
            spec.ground = building != null ? r.transform.InverseTransformPoint(building.transform.position).y : -3f;
            foreach (var w in r.GetComponentsInChildren<BuilderRoofWindow>())
            {
                if (!w.isActiveAndEnabled || w.Roof != r) continue;
                Vector3 l = r.transform.InverseTransformPoint(w.transform.position);
                spec.windows.Add(new RoofSpec.Window { name = w.name, middle = new Vector2(l.x, l.z), width = w.width, height = w.height });
            }
            return spec;
        }

        public static bool Refresh(BuilderRoof r, bool force = false)
        {
            if (Off(r)) return false;
            if (r == null || r.points.Count < 3) return false;
            RoofOps.Follow(r);
            var spec = Describe(r);
            var roof = ThemeOps.Pick(r, "roofMaterial", r.roofMaterial, DefaultMaterial(null));
            var eaves = ThemeOps.Pick(r, "edgeMaterial", r.edgeMaterial, roof);
            var mats = new[]
            {
                roof, ThemeOps.Pick(r, "undersideMaterial", r.undersideMaterial, roof), eaves,
                ThemeOps.Pick(r, "gableMaterial", r.gableMaterial, DefaultMaterial(BuilderSettings.instance.wallMaterial)),
                ThemeOps.Pick(r, "gutterMaterial", r.gutterMaterial, eaves),
            };
            var sb = new StringBuilder("O");
            foreach (var p in r.points) Add(sb, p.position.x, p.position.y, p.radius, p.segments);
            Add(sb, (int)spec.type, spec.pitch, spec.overhang, spec.thickness, spec.gableThickness, spec.turn ? 1 : 0, spec.fillGables ? 1 : 0, spec.ceiling ? 1 : 0, r.generateCollider ? 1 : 0);
            Add(sb, spec.gutters ? 1 : 0, spec.downpipes ? 1 : 0, spec.ridgeTiles ? 1 : 0, spec.parapet, spec.gutters && spec.downpipes ? spec.ground : 0f);
            foreach (var w in spec.windows) { sb.Append(w.name); Add(sb, w.middle.x, w.middle.y, w.width, w.height); }
            AddCommon(sb, mats, r);
            var booleans = Booleans(r, CutterTargets.Roofs, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = r.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, r, sig, r.signature)) return false;

            var mb = new MeshBuilder();
            var res = RoofMesher.Build(mb, spec);
            warnings[Ids.Of(r)] = res.warnings;
            Apply(r, mb, mats, RoofMesher.SlotCount, r.generateCollider, "Roof", Fields(r, "roofMaterial", "undersideMaterial", "edgeMaterial", "gableMaterial", "gutterMaterial"), booleans, 2, sig);
            r.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(r);
            return true;
        }

        /// <summary>Puts a part on its roof (settled, its transform does not change the part's signature again) and signs what it is built from.</summary>
        static string OnRoof(Component part, BuilderRoof roof, Material[] mats, List<BuilderBooleanCutter> booleans, params float[] values)
        {
            var sb = new StringBuilder("H");
            sb.Append(roof.signature);
            Vector3 l = roof.transform.InverseTransformPoint(part.transform.position);
            var q = Quaternion.Inverse(roof.transform.rotation) * part.transform.rotation;
            Add(sb, Mathf.Round(l.x * 1e4f), Mathf.Round(l.y * 1e4f), Mathf.Round(l.z * 1e4f), Mathf.Round(q.x * 1e3f), Mathf.Round(q.y * 1e3f), Mathf.Round(q.z * 1e3f), Mathf.Round(q.w * 1e3f));
            Add(sb, values);
            AddCommon(sb, mats, part);
            booleans.Clear();
            booleans.AddRange(Booleans(part, CutterTargets.OtherParts, sb));
            return Hash128.Compute(sb.ToString()).ToString();
        }

        public static bool Refresh(BuilderRoofWindow w, bool force = false)
        {
            if (Off(w)) return false;
            if (w == null) return false;
            var roof = w.Roof;
            if (roof == null) { warnings[Ids.Of(w)] = new List<string> { "A roof window belongs under a Basic Builder roof (make it a child of one)." }; return false; }
            warnings.Remove(Ids.Of(w));
            var frame = ThemeOps.Pick(w, "frameMaterial", w.frameMaterial, DefaultMaterial(null));
            var mats = new[] { frame, ThemeOps.Pick(w, "glassMaterial", w.glassMaterial, frame) };
            var booleans = new List<BuilderBooleanCutter>();
            string Sign() => OnRoof(w, roof, mats, booleans, w.width, w.height, w.frameWidth);
            var mf = w.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, w, Sign(), w.signature)) return false;

            // on the slope: y up it, z out of it
            var rt = roof.transform;
            Vector3 l = rt.InverseTransformPoint(w.transform.position);
            if (new RoofMesher.Surface(Describe(roof)).At(new Vector2(l.x, l.z), out float y, out var normal, out var up))
                w.transform.SetPositionAndRotation(rt.TransformPoint(new Vector3(l.x, y, l.z)), rt.rotation * Quaternion.LookRotation(normal, up));
            string sig = Sign();
            var mb = new MeshBuilder();
            RoofPartMesher.Window(mb, w.width, w.height, w.frameWidth);
            Apply(w, mb, mats, RoofPartMesher.SlotCount, true, "Roof Window", Fields(w, "frameMaterial", "glassMaterial"), booleans, 0, sig);
            w.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(w);
            return true;
        }

        public static bool Refresh(BuilderChimney c, bool force = false)
        {
            if (Off(c)) return false;
            if (c == null) return false;
            var roof = c.Roof;
            if (roof == null) { warnings[Ids.Of(c)] = new List<string> { "A chimney belongs under a Basic Builder roof (make it a child of one)." }; return false; }
            var stack = ThemeOps.Pick(c, "material", c.material, DefaultMaterial(BuilderSettings.instance.wallMaterial));
            var mats = new[] { stack, ThemeOps.Pick(c, "capMaterial", c.capMaterial, stack) };
            var booleans = new List<BuilderBooleanCutter>();
            string Sign() => OnRoof(c, roof, mats, booleans, c.width, c.depth, c.overRidge, c.down, c.pots, c.generateCollider ? 1 : 0);
            var mf = c.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, c, Sign(), c.signature)) return false;

            // upright on the slope, turned as it was
            var rt = roof.transform;
            Vector3 l = rt.InverseTransformPoint(c.transform.position);
            Vector3 ahead = rt.InverseTransformDirection(c.transform.forward);
            ahead.y = 0f;
            var turn = Quaternion.LookRotation(ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector3.forward, Vector3.up);
            var surface = new RoofMesher.Surface(Describe(roof));
            bool on = surface.At(new Vector2(l.x, l.z), out float y, out _, out _);
            warnings[Ids.Of(c)] = on ? new List<string>() : new List<string> { "It is not over its roof." };
            if (!on) y = l.y;
            c.transform.SetPositionAndRotation(rt.TransformPoint(new Vector3(l.x, y, l.z)), rt.rotation * turn);
            string sig = Sign();
            // its feet are in the roof's thickness
            var feet = new float[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = new Vector3(l.x, 0f, l.z) + turn * new Vector3(i == 1 || i == 2 ? c.width * 0.5f : -c.width * 0.5f, 0f, i >= 2 ? c.depth * 0.5f : -c.depth * 0.5f);
                feet[i] = (surface.At(new Vector2(p.x, p.z), out float at, out _, out _) ? at - y : 0f) - surface.Thickness * 0.5f - c.down;
            }
            var mb = new MeshBuilder();
            RoofPartMesher.Chimney(mb, c.width, c.depth, feet, Mathf.Max(0.3f, surface.Ridge + c.overRidge - y), c.pots);
            Apply(c, mb, mats, RoofPartMesher.SlotCount, c.generateCollider, "Chimney", Fields(c, "material", "capMaterial"), booleans, 0, sig);
            c.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(c);
            return true;
        }

        public static bool Refresh(BuilderSolar so, bool force = false)
        {
            if (Off(so)) return false;
            if (so == null) return false;
            var roof = so.Roof;
            if (roof == null) { warnings[Ids.Of(so)] = new List<string> { "Solar panels belong under a Basic Builder roof (make them a child of one)." }; return false; }
            var panel = so.panelMaterial != null ? so.panelMaterial : DefaultMaterial(null);
            var mount = so.frameMaterial != null ? so.frameMaterial : panel;
            var mats = new[] { panel, mount, so.tankMaterial != null ? so.tankMaterial : mount };
            var booleans = new List<BuilderBooleanCutter>();
            string Sign() => OnRoof(so, roof, mats, booleans, (int)so.kind, so.columns, so.rows, so.panelWidth, so.panelLength, so.tilt);
            var mf = so.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, so, Sign(), so.signature)) return false;

            // on the slope: y up it, z out of it; on a flat roof turned the way it was
            var rt = roof.transform;
            Vector3 l = rt.InverseTransformPoint(so.transform.position);
            bool flat = false;
            if (new RoofMesher.Surface(Describe(roof)).At(new Vector2(l.x, l.z), out float y, out var normal, out var up))
            {
                flat = normal.y > 0.999f;
                if (flat)
                {
                    Vector3 was = rt.InverseTransformDirection(so.transform.up);
                    was.y = 0f;
                    if (was.sqrMagnitude > 1e-6f) up = was.normalized;
                }
                so.transform.SetPositionAndRotation(rt.TransformPoint(new Vector3(l.x, y, l.z)), rt.rotation * Quaternion.LookRotation(normal, up));
            }
            warnings[Ids.Of(so)] = new List<string>();
            string sig = Sign();
            var mb = new MeshBuilder();
            RoofPartMesher.Solar(mb, so.kind, so.columns, so.rows, so.panelWidth, so.panelLength, flat ? so.tilt : 0f);
            Apply(so, mb, mats, RoofPartMesher.SolarSlots, true, "Solar", Fields(so, "panelMaterial", "frameMaterial", "tankMaterial"), booleans, 0, sig);
            so.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(so);
            return true;
        }

        public static bool Refresh(BuilderRug ru, bool force = false)
        {
            if (Off(ru)) return false;
            if (ru == null) return false;
            var floor = ru.Floor;
            if (floor == null) { warnings[Ids.Of(ru)] = new List<string> { "A rug lies on the Basic Builder floor it is placed under (make it a child of one)." }; return false; }
            warnings.Remove(Ids.Of(ru));
            // on the floor's top, upright, turned as it was
            var ft = floor.transform;
            Vector3 l = ft.InverseTransformPoint(ru.transform.position);
            Vector3 ahead = ft.InverseTransformDirection(ru.transform.forward);
            ahead.y = 0f;
            ru.transform.SetPositionAndRotation(ft.TransformPoint(new Vector3(l.x, floor.topOffset, l.z)),
                ft.rotation * Quaternion.LookRotation(ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector3.forward, Vector3.up));
            var rug = ru.material != null ? ru.material : DefaultMaterial(null);
            var mats = new[] { rug, ru.borderMaterial != null ? ru.borderMaterial : rug };
            float w = ru.width * 0.5f, d = ru.depth * 0.5f, radius = Mathf.Min(ru.cornerRadius, Mathf.Min(w, d));
            var sb = new StringBuilder("C");
            Add(sb, ru.width, ru.depth, ru.thickness, radius, ru.border);
            AddCommon(sb, mats, ru);
            var booleans = Booleans(ru, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = ru.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, ru, sig, ru.signature)) return false;
            var mb = new MeshBuilder();
            RoofPartMesher.Rug(mb, new List<PlanPoint>
            {
                new PlanPoint(-w, -d, radius, 8), new PlanPoint(w, -d, radius, 8), new PlanPoint(w, d, radius, 8), new PlanPoint(-w, d, radius, 8),
            }, ru.thickness, Mathf.Min(ru.border, Mathf.Min(w, d) - 0.05f));
            Apply(ru, mb, mats, RoofPartMesher.SlotCount, false, "Rug", Fields(ru, "material", "borderMaterial"), booleans, 0, sig);
            ru.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(ru);
            return true;
        }

        // ------------------------------------------------------------------ mouldings

        public static bool Refresh(BuilderMoulding md, bool force = false)
        {
            if (Off(md)) return false;
            if (md == null) return false;
            var w = md.Wall;
            if (w == null || w.points.Count < 2) return false;
            // the moulding stays on the wall's origin
            var t = md.transform;
            if (t.localPosition != Vector3.zero || t.localRotation != Quaternion.identity || t.localScale != Vector3.one)
            {
                t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
            }
            var info = Describe(w);
            var section = MouldingMesher.Section(md.profile);
            float y0 = md.anchor == MouldingAnchor.Bottom ? info.Bottom + md.height : info.Top - md.height;
            float yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var n in section) { yMin = Mathf.Min(yMin, y0 + n.p.y); yMax = Mathf.Max(yMax, y0 + n.p.y); }
            var cuts = new List<(float, float)>();
            if (md.stopAtOpenings)
                foreach (var o in info.openings)
                {
                    var os = OpeningSpecOf(o, w, info);
                    float tw = o.trim ? o.trimWidth : 0f;
                    float v0 = o.kind == OpeningKind.Door ? info.Bottom : os.v0 - tw - (o.sill ? o.sillThickness : 0f);
                    float beside = tw + (o.sill ? o.sillOverhang : 0f);
                    // what a window's model hangs on the wall: shutters beside it, a flower box under it
                    var model = o.GetComponent<BuilderOpeningModel>();
                    if (model != null && model.style == OpeningModelStyle.Window && model.isActiveAndEnabled)
                    {
                        if (model.shutters && o.shape != OpeningShape.Circle) beside = Mathf.Max(beside, tw + 0.02f + o.width * 0.5f);
                        if (model.flowerBox) v0 = Mathf.Min(v0, os.v0 - (o.sill ? o.sillThickness : tw) - 0.2f);
                    }
                    if (v0 < yMax && os.v1 + tw > yMin) cuts.Add((os.s0 - beside, os.s1 + beside));
                }
            var mat = ThemeOps.Pick(md, "material", md.material, DefaultMaterial(BuilderSettings.instance.wallMaterial));
            var mats = new[] { mat };
            var sb = new StringBuilder("M");
            foreach (var n in info.spec.path) Add(sb, n.p.x, n.p.y, n.hard ? 1 : 0);
            Add(sb, info.spec.closed ? 1 : 0, info.XFront, info.XBack, y0, (int)md.sides, md.generateCollider ? 1 : 0);
            var sc = info.spec.startCap ?? Vector2.zero; var ec = info.spec.endCap ?? Vector2.zero;
            Add(sb, sc.x, sc.y, ec.x, ec.y);
            foreach (var n in section) Add(sb, n.p.x, n.p.y, n.hard ? 1 : 0);
            foreach (var c in cuts) Add(sb, c.Item1, c.Item2);
            AddCommon(sb, mats, md);
            var booleans = Booleans(md, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = md.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, md, sig, md.signature)) return false;

            var mb = new MeshBuilder();
            MouldingMesher.Build(mb, info.path, info.XFront, info.XBack, md.sides, section, y0, cuts, 0, info.spec.startCap, info.spec.endCap);
            Apply(md, mb, mats, 1, md.generateCollider, "Moulding", Fields(md, "material"), booleans, 0, sig);
            md.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(md);
            return true;
        }

        // ------------------------------------------------------------------ opening models

        public static OpeningModelSpec Describe(BuilderOpeningModel m)
        {
            var o = m.GetComponent<BuilderOpening>();
            var w = o != null ? o.Wall : null;
            // the frame's depth sits in the wall's thickness: the opening's origin is on the wall's middle plane
            float z = m.depthOffset;
            return new OpeningModelSpec
            {
                shape = o.shape,
                door = o.kind == OpeningKind.Door,
                x0 = o.holeOffset.x - o.width * 0.5f,
                x1 = o.holeOffset.x + o.width * 0.5f,
                y0 = o.holeOffset.y,
                y1 = o.holeOffset.y + o.height,
                rise = o.archRise,
                quarterSegments = o.smoothness,
                style = m.style,
                frameWidth = m.frameWidth,
                frameDepth = w != null ? Mathf.Min(m.frameDepth, w.thickness) : m.frameDepth,
                z = z,
                barWidth = m.barWidth,
                glass = m.glassThickness,
                leaf = m.leafThickness,
                threshold = o.kind == OpeningKind.Door ? Mathf.Clamp(m.threshold, 0f, o.height * 0.25f) : 0f,
                columns = Mathf.Max(1, m.columns),
                rows = Mathf.Max(1, m.rows),
                separateLeaves = m.openable && m.style == OpeningModelStyle.Door,
                leaves = m.leaves,
                design = m.leafDesign,
                panels = m.leafPanels,
                handle = m.handle,
                sash = m.style == OpeningModelStyle.Window ? m.sashAngle : 0f,
                sashOut = m.swingsToFront,
                shutters = m.shutters,
                flowerBox = m.flowerBox,
                face = w != null ? w.thickness * 0.5f : 0.1f,
                beside = o.trim && o.trimSides != TrimSides.Inside ? o.trimWidth : 0f,
                below = o.sill ? o.sillThickness : o.trim && o.trimSides != TrimSides.Inside ? o.trimWidth : 0f,
            };
        }

        public static bool Refresh(BuilderOpeningModel m, bool force = false)
        {
            if (Off(m)) return false;
            if (m == null || m.GetComponent<BuilderOpening>() == null) return false;
            var spec = Describe(m);
            var frame = ThemeOps.Pick(m, "frameMaterial", m.frameMaterial, DefaultMaterial(null));
            var leaf = ThemeOps.Pick(m, "leafMaterial", m.leafMaterial, frame);
            var mats = new[]
            {
                frame, ThemeOps.Pick(m, "glassMaterial", m.glassMaterial, frame), leaf, m.handleMaterial != null ? m.handleMaterial : frame,
                ThemeOps.Pick(m, "shutterMaterial", m.shutterMaterial, leaf),
            };
            var sb = new StringBuilder("D");
            Add(sb, (int)spec.shape, spec.door ? 1 : 0, spec.x0, spec.x1, spec.y0, spec.y1, spec.rise, spec.quarterSegments, (int)spec.style, spec.frameWidth,
                spec.frameDepth, spec.z, spec.barWidth, spec.glass, spec.leaf, spec.columns, spec.rows,
                spec.separateLeaves ? 1 : 0, (int)m.leaves, m.swingsToFront ? 1 : 0, m.openAngle, spec.threshold);
            Add(sb, (int)spec.design, spec.panels, spec.handle ? 1 : 0, spec.sash, spec.shutters ? 1 : 0, spec.flowerBox ? 1 : 0, spec.face, spec.beside, spec.below);
            AddCommon(sb, mats, m);
            var booleans = Booleans(m, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = m.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, m, sig, m.signature)) return false;
            var mb = new MeshBuilder();
            OpeningModelMesher.Build(mb, spec);
            Apply(m, mb, mats, OpeningModelMesher.SlotCount, false, "Opening Model", Fields(m, "frameMaterial", "glassMaterial", "leafMaterial", "handleMaterial", "shutterMaterial"), booleans, 0, sig);
            DoorLeaves(m, spec, mats, sig);
            m.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(m);
            return true;
        }

        public const string LeafName = "Door Leaf (Basic Builder)";

        /// <summary>Small parts: their shadows can be turned off (Settings > Small Parts Cast Shadows).</summary>
        static bool Detail(Component part) => part is BuilderRailing || part is BuilderMoulding || part is BuilderOpeningModel;
        static UnityEngine.Rendering.ShadowCastingMode DetailShadows =>
            BuilderSettings.instance.detailShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;

        /// <summary>
        /// An openable door's leaves: children pivoting on their hinges (at the face they swing towards), each with its
        /// own mesh and a box collider, and the Door component that turns them in Play mode. Removed when the model
        /// is not an openable door.
        /// </summary>
        static void DoorLeaves(BuilderOpeningModel m, OpeningModelSpec spec, Material[] mats, string sig = null)
        {
            var old = new List<Transform>();
            foreach (Transform c in m.transform) if (c.name.StartsWith(LeafName)) old.Add(c);
            var door = m.GetComponent<BuilderDoor>();
            if (!spec.separateLeaves)
            {
                foreach (var c in old) Object.DestroyImmediate(c.gameObject);
                if (door != null) Object.DestroyImmediate(door);
                return;
            }
            var leaves = OpeningModelMesher.Leaves(spec, m.leaves);
            float side = m.swingsToFront ? 1f : -1f;
            float zHinge = spec.z + side * spec.leaf * 0.5f;
            var transforms = new Transform[leaves.Count];
            var directions = new float[leaves.Count];
            for (int i = 0; i < leaves.Count; i++)
            {
                var (outline, hinge, hingeLeft) = leaves[i];
                string name = leaves.Count == 1 ? LeafName : LeafName + (hingeLeft ? " L" : " R");
                var t = old.Find(c => c.name == name);
                if (t == null)
                {
                    t = new GameObject(name).transform;
                    t.SetParent(m.transform, false);
                    t.gameObject.AddComponent<MeshFilter>();
                    t.gameObject.AddComponent<MeshRenderer>();
                }
                old.Remove(t);
                var pivot = new Vector3(hinge, spec.y0, zHinge);
                t.localPosition = pivot;
                t.localRotation = Quaternion.identity;
                t.localScale = Vector3.one;
                var mb = new MeshBuilder();
                var flat = outline.ConvertAll(p => p - new Vector2(pivot.x, pivot.y));
                float z0 = spec.z - spec.leaf * 0.5f - zHinge, z1 = spec.z + spec.leaf * 0.5f - zHinge;
                OpeningModelMesher.Leaf(mb, flat, z0, z1, spec, hingeLeft);
                // a submesh for each material it uses
                var used = new List<Material>();
                var map = new int[OpeningModelMesher.SlotCount];
                for (int k = 0; k < map.Length; k++)
                {
                    if (mb.TrianglesIn(k) == 0) continue;
                    map[k] = used.IndexOf(mats[k]);
                    if (map[k] < 0) { map[k] = used.Count; used.Add(mats[k]); }
                }
                mb.RemapSubmeshes(map, used.Count);
                var mf = t.GetComponent<MeshFilter>();
                // the same door built the same way in the scene: its leaf's mesh is shared (the model's signature covers it)
                string key = sig != null ? "Door Leaf|" + m.gameObject.scene.handle + "|" + sig + "|" + name : null;
                Mesh leafMesh;
                if (key != null && sameAs.TryGetValue(key, out var twin) && twin != null && built.TryGetValue(twin, out var twinKey) && twinKey == key)
                    leafMesh = twin;
                else
                {
                    leafMesh = mb.ToMesh(MeshPrefix + "Door Leaf " + m.name, used.ConvertAll(x => UvFor(x, m)),
                        BuilderSettings.instance.lightmapUvs, Owns(mf.sharedMesh, t) ? mf.sharedMesh : null); // a duplicate's leaf gets its own
                    owners[leafMesh] = t;
                    if (key != null) { sameAs[key] = leafMesh; built[leafMesh] = key; }
                }
                Use(leafMesh, t);
                if (mf.sharedMesh != leafMesh) mf.sharedMesh = leafMesh;
                t.GetComponent<MeshRenderer>().sharedMaterials = used.ToArray();
                t.GetComponent<MeshRenderer>().shadowCastingMode = DetailShadows;
                var box = t.GetComponent<BoxCollider>();
                if (box == null) box = t.gameObject.AddComponent<BoxCollider>();
                // the leaf alone, not its handles
                var bounds = new Bounds(new Vector3(flat[0].x, flat[0].y, z0), Vector3.zero);
                foreach (var p in flat) { bounds.Encapsulate(new Vector3(p.x, p.y, z0)); bounds.Encapsulate(new Vector3(p.x, p.y, z1)); }
                box.center = bounds.center;
                box.size = bounds.size;
                transforms[i] = t;
                // turning about up: a leaf reaching right of its hinge swings to +z (the front) for a negative angle
                directions[i] = (hingeLeft ? -1f : 1f) * side;
            }
            foreach (var c in old) Object.DestroyImmediate(c.gameObject);
            if (door == null) door = m.gameObject.AddComponent<BuilderDoor>();
            door.leaves = transforms;
            door.directions = directions;
            door.openAngle = m.openAngle;
        }

        // ------------------------------------------------------------------ spiral stairs

        public static float SpiralRise(BuilderSpiralStairs st)
        {
            var level = st.GetComponentInParent<BuildingLevel>();
            if (!st.autoRise || level == null) return Mathf.Max(0.05f, st.rise);
            float above = level.transform.InverseTransformPoint(st.transform.position).y;
            return Mathf.Max(0.05f, level.height - above);
        }

        public static SpiralSpec Describe(BuilderSpiralStairs st) => new SpiralSpec
        {
            columnRadius = Mathf.Max(0.02f, st.columnRadius),
            radius = Mathf.Max(0.4f, st.radius),
            turn = Mathf.Clamp(st.turn, 90f, 1080f),
            rise = SpiralRise(st),
            targetRiser = Mathf.Max(0.05f, st.targetRiser),
            thickness = Mathf.Max(0.01f, st.stepThickness),
            railingHeight = Mathf.Max(0.5f, st.railingHeight),
            clockwise = st.clockwise,
            column = st.column,
            railing = st.railing,
        };

        public static bool Refresh(BuilderSpiralStairs st, bool force = false)
        {
            if (Off(st)) return false;
            if (st == null) return false;
            var spec = Describe(st);
            var step = ThemeOps.Pick(st, "stepMaterial", st.stepMaterial, DefaultMaterial(BuilderSettings.instance.floorMaterial));
            var col = st.columnMaterial != null ? st.columnMaterial : step;
            var mats = new[] { step, col, ThemeOps.Pick(st, "railingMaterial", st.railingMaterial, col) };
            var sb = new StringBuilder("P");
            Add(sb, spec.columnRadius, spec.radius, spec.turn, spec.rise, spec.targetRiser, spec.thickness, spec.railingHeight,
                spec.clockwise ? 1 : 0, spec.column ? 1 : 0, spec.railing ? 1 : 0, st.generateCollider ? 1 : 0, (int)SpiralCollider(st));
            AddCommon(sb, mats, st);
            var booleans = Booleans(st, CutterTargets.OtherParts, sb);
            string sig = Hash128.Compute(sb.ToString()).ToString();
            var mf = st.GetComponent<MeshFilter>();
            if (!force && UpToDate(mf.sharedMesh, st, sig, st.signature)) return false;
            var mb = new MeshBuilder();
            SpiralMesher.Build(mb, spec);
            var mode = SpiralCollider(st);
            Apply(st, mb, mats, SpiralMesher.SlotCount, mode != StairCollider.None, "Spiral Stairs", Fields(st, "stepMaterial", "columnMaterial", "railingMaterial"), booleans, 0, sig);
            if (mode == StairCollider.Ramp)
            {
                // one smooth slope round the column, in its own mesh
                var smf = st.GetComponent<MeshFilter>();
                var smc = st.GetComponent<MeshCollider>();
                var reuse = smc.sharedMesh != null && smc.sharedMesh != smf.sharedMesh && Owns(smc.sharedMesh, st) ? smc.sharedMesh : null;
                var ramp = SpiralRamp(spec).ToMesh(MeshPrefix + "Spiral Ramp " + st.name, null, false, reuse);
                owners[ramp] = st;
                smc.sharedMesh = null;
                smc.sharedMesh = ramp;
            }
            st.signature = sig;
            built[mf.sharedMesh] = sig;
            EditorUtility.SetDirty(st);
            return true;
        }

        // ------------------------------------------------------------------ imported meshes

        /// <summary>Cuts the target's original mesh with its openings (Basic Builder's copy of the Basic Cutter engine).</summary>
        public static bool Refresh(BuilderCutTarget t, bool force = false)
        {
            if (Off(t)) return false;
            if (t == null) return false;
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null) return false;
            if (t.original == null && mf.sharedMesh != null && !Owns(mf.sharedMesh, t)) t.original = mf.sharedMesh;
            var orig = t.original;
            if (orig == null) return false;
            var openings = new List<BuilderOpening>();
            foreach (var o in t.GetComponentsInChildren<BuilderOpening>()) if (o.isActiveAndEnabled && o.CutTarget == t) openings.Add(o);
            var tt = t.transform;
            var cutters = BooleanOps.Touching(BooleanOps.PartBounds(t), CutterTargets.ImportedMeshes);
            var mc = t.GetComponent<MeshCollider>();
            var msgs = new List<string>();
            warnings[Ids.Of(t)] = msgs;
            if (openings.Count + cutters.Count == 0 || !orig.isReadable)
            {
                if (!orig.isReadable && openings.Count + cutters.Count > 0) msgs.Add($"'{orig.name}' cannot be read: turn on Read/Write in its import settings.");
                if (mf.sharedMesh == orig) return false;
                mf.sharedMesh = orig;
                if (mc != null && mc.sharedMesh != orig) mc.sharedMesh = orig;
                t.signature = "";
                EditorUtility.SetDirty(t);
                return true;
            }
            float depth = orig.bounds.size.magnitude * Mathf.Max(1f, tt.lossyScale.magnitude) + 1f;
            var volumes = new List<List<VolumeTri>>();
            var sb = new StringBuilder("X");
            sb.Append(Ids.Of(orig)).Append(':').Append(orig.vertexCount).Append(';');
            foreach (var o in openings)
            {
                var outline = OpeningOps.Outline(o);
                outline.RemoveAt(outline.Count - 1); // the closing point
                var ot = o.transform;
                Vector3 L(Vector3 p) => tt.InverseTransformPoint(ot.TransformPoint(p));
                var front = outline.ConvertAll(p => L(new Vector3(p.x, p.y, depth)));
                var back = outline.ConvertAll(p => L(new Vector3(p.x, p.y, -depth)));
                foreach (var p in front) Add(sb, p.x, p.y, p.z);
                foreach (var p in back) Add(sb, p.x, p.y, p.z);
                volumes.Add(Prism(front, back));
            }
            BooleanOps.Sign(sb, tt, cutters);
            foreach (var c in cutters) volumes.Add(BooleanOps.Volume(BooleanOps.Triangles(c, tt)));
            string sig = Hash128.Compute(sb.ToString()).ToString();
            if (!force && UpToDate(mf.sharedMesh, t, sig, t.signature)) return false;
            var source = SourceMesh.Get(orig);
            var cut = CutEngine.Cut(source, volumes);
            var mesh = Owns(mf.sharedMesh, t) ? mf.sharedMesh : new Mesh();
            if (mesh != mf.sharedMesh) MeshBuilder.Ledger?.Add(mesh);
            // the flat areas a cutter touched are filled again from quads where they can be
            if (cutters.Count > 0 && cut.AffectedCount > 0) BooleanOps.Requad(cut, source, out _);
            cut.WriteTo(mesh, source);
            mesh.name = MeshPrefix + "Cut " + orig.name;
            owners[mesh] = t;
            mf.sharedMesh = mesh;
            if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
            for (int i = 0; i < openings.Count; i++)
                if (cut.cutterAffected != null && i < cut.cutterAffected.Length && !cut.cutterAffected[i])
                    msgs.Add($"{openings[i].name}: does not go through the mesh (or the mesh is not closed).");
            for (int i = 0; i < cutters.Count; i++)
            {
                int k = openings.Count + i;
                bool hit = cut.cutterAffected == null || k >= cut.cutterAffected.Length || cut.cutterAffected[k];
                Report(cutters[i], t, hit ? "boolean" : "does not cut it");
            }
            t.signature = sig;
            built[mesh] = sig;
            EditorUtility.SetDirty(t);
            if (t.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
            return true;
        }

        /// <summary>A closed prism between two matching rings (front and back), with outward-facing triangles.</summary>
        static List<VolumeTri> Prism(List<Vector3> front, List<Vector3> back)
        {
            var tris = new List<VolumeTri>();
            Vector3 centre = Vector3.zero;
            foreach (var p in front) centre += p;
            foreach (var p in back) centre += p;
            centre /= front.Count + back.Count;
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, (a + b + c) / 3f - centre) < 0f) { (b, c) = (c, b); n = -n; }
                n.Normalize();
                var dn = new D3(n);
                tris.Add(new VolumeTri { p0 = new D3(a), p1 = new D3(b), p2 = new D3(c), n0 = dn, n1 = dn, n2 = dn });
            }
            int k = front.Count;
            for (int i = 1; i + 1 < k; i++) { Tri(front[0], front[i], front[i + 1]); Tri(back[0], back[i + 1], back[i]); }
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k;
                Tri(front[i], back[i], back[j]);
                Tri(front[i], back[j], front[j]);
            }
            return tris;
        }

        // ------------------------------------------------------------------ shared

        static void Add(StringBuilder sb, params float[] values)
        {
            foreach (float v in values) sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(';');
        }

        /// <summary>A material's texture mapping on this part: its tiling, adjusted by the part's <see cref="BuilderUv"/>.</summary>
        internal static SurfaceUv UvFor(Material m, Component part)
        {
            var map = SurfaceUv.For(m);
            if (part == null || !part.TryGetComponent<BuilderUv>(out var uv) || !uv.enabled) return map;
            var k = new Vector2(Mathf.Max(1e-3f, Mathf.Abs(uv.scale.x)), Mathf.Max(1e-3f, Mathf.Abs(uv.scale.y)));
            var tile = Vector2.Scale(map.tileSize, k);
            return new SurfaceUv(tile, map.rotation + uv.rotation, map.offset + new Vector2(uv.offset.x / tile.x, uv.offset.y / tile.y), map.textureSize);
        }

        static void AddCommon(StringBuilder sb, Material[] mats, Component part)
        {
            var s = BuilderSettings.instance;
            foreach (var m in mats)
            {
                var map = UvFor(m, part);
                // asset ids, not instance ids: those change between sessions and would rebuild every wall on load
                if (m != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out string guid, out long local)) sb.Append(guid).Append('/').Append(local);
                else sb.Append(m != null ? m.name : "-");
                sb.Append(':');
                Add(sb, map.tileSize.x, map.tileSize.y, map.rotation, map.offset.x, map.offset.y);
            }
            // GeometryVersion: meshes made by an older version are rebuilt once
            sb.Append(s.lightmapUvs ? "L" : "-").Append(s.detailShadows ? "S" : "-").Append(GeometryVersion);
            // the box colliders are tidied as asked (Standard leaves every signature as it was)
            if (s.colliderMerge != ColliderMerge.Standard) sb.Append('C').Append((int)s.colliderMerge);
            if (s.dirtMasks && VertexDirt.For(part)) sb.Append("D").Append(s.dirtHeight).Append('/').Append(s.cornerWidth);
        }

        /// <summary>
        /// Whether the part's mesh was built from this signature. Undo and redo restore a part's settings and its
        /// saved signature but never its mesh, so the signature a mesh was really built from is kept here; the saved
        /// signature is trusted only for a mesh this session has not built yet (a scene that was just opened).
        /// </summary>
        static bool UpToDate(Mesh mesh, Object part, string sig, string saved)
        {
            // no mesh (a scene saved without them): the one kept in the Library for this very signature, if there is one
            if (mesh == null && part is Component pc && MeshCache.Find(pc, sig) is Mesh kept)
            {
                pc.GetComponent<MeshFilter>().sharedMesh = kept;
                var mc = pc.GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh == null) mc.sharedMesh = kept;
                built[kept] = sig;
                Use(kept, pc);
                Revision++;
                return true;
            }
            if (mesh == null || EditorUtility.IsPersistent(mesh) || !mesh.name.StartsWith(MeshPrefix)) return false;
            // what the mesh holds now: right for every part using it whose signature is the same
            if (built.TryGetValue(mesh, out var b)) { if (b != sig) return false; }
            else if (sig != saved) return false;
            else built[mesh] = sig;
            if (part is Component c) Use(mesh, c);
            return true;
        }

        /// <summary>Whether the part may write into the mesh: a builder mesh no other part uses (a duplicate, a twin).</summary>
        static bool Owns(Mesh mesh, Object part)
        {
            if (mesh == null || EditorUtility.IsPersistent(mesh) || !mesh.name.StartsWith(MeshPrefix)) return false;
            if (owners.TryGetValue(mesh, out var o) && o != null && o != part && Uses(o, mesh)) return false; // shared with a duplicate
            if (Shared(mesh, part)) return false; // others use it: this part gets one of its own
            owners[mesh] = part;
            return true;
        }

        // ------------------------------------------------------------------ shared meshes

        /// <summary>The last mesh built for a kind, scene and signature (see Apply).</summary>
        static readonly Dictionary<string, Mesh> sameAs = new Dictionary<string, Mesh>();
        // the walls meshed in this pass by share key: what the mesher worked out, and the triangles per slot
        static readonly Dictionary<string, (WallMesher.Result res, int[] counts)> wallMeshed = new Dictionary<string, (WallMesher.Result, int[])>();

        /// <summary>The mesh a part built this way (key, signature) can share, or null.</summary>
        static Mesh TwinOf(string key, string sig) =>
            sameAs.TryGetValue(key, out var twin) && twin != null && built.TryGetValue(twin, out var s) && s == sig ? twin : null;
        /// <summary>The parts each mesh was given to (some may have moved on since: see <see cref="Users"/>).</summary>
        static readonly Dictionary<Mesh, HashSet<Component>> users = new Dictionary<Mesh, HashSet<Component>>();

        static void Use(Mesh mesh, Component part)
        {
            if (mesh == null) return;
            if (!users.TryGetValue(mesh, out var l)) users[mesh] = l = new HashSet<Component>();
            l.Add(part);
        }

        /// <summary>Whether a part besides <paramref name="except"/> still uses the mesh: stops at the first (those passed that moved on are forgotten).</summary>
        static bool Shared(Mesh mesh, Object except)
        {
            if (mesh == null || !users.TryGetValue(mesh, out var l)) return false;
            List<Component> gone = null;
            bool any = false;
            foreach (var c in l)
            {
                if (c == except) continue;
                if (c != null && Uses(c, mesh)) { any = true; break; }
                (gone ??= new List<Component>()).Add(c);
            }
            if (gone != null) foreach (var g in gone) l.Remove(g);
            return any;
        }

        static bool Uses(Object o, Mesh mesh)
        {
            var go = o is Component c && c != null ? c.gameObject : o as GameObject;
            if (go == null) return false;
            if (go.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh == mesh) return true;
            foreach (var mc in go.GetComponents<MeshCollider>()) if (mc.sharedMesh == mesh) return true;
            return false;
        }

        /// <summary>How many parts besides <paramref name="except"/> still use the mesh (those that moved on are forgotten).</summary>
        internal static int Users(Mesh mesh, Object except = null)
        {
            if (mesh == null || !users.TryGetValue(mesh, out var l)) return 0;
            l.RemoveWhere(c => c == null || !Uses(c, mesh));
            int n = 0;
            foreach (var c in l) if (c != except) n++;
            return n;
        }

        /// <summary>Writes the built mesh into the part's MeshFilter (reusing its own mesh), materials and collider.</summary>
        static (Object, string)[] Fields(Object part, params string[] names)
        {
            var r = new (Object, string)[names.Length];
            for (int i = 0; i < names.Length; i++) r[i] = (part, names[i]);
            return r;
        }

        /// <summary>Per generated mesh: which material field each run of triangles of each submesh comes from.</summary>
        internal sealed class SlotMap
        {
            public readonly List<(int submesh, int start, int count, Object owner, string field)> runs = new List<(int, int, int, Object, string)>();

            public bool Find(int submesh, int triangle, out Object owner, out string field)
            {
                foreach (var r in runs)
                    if (r.submesh == submesh && triangle >= r.start && triangle < r.start + r.count) { owner = r.owner; field = r.field; return owner != null; }
                owner = null; field = null;
                return false;
            }
        }

        // by part, not by mesh: parts built the same way share a mesh, but each face's material field is the part's own
        static readonly Dictionary<GameObject, SlotMap> slotMaps = new Dictionary<GameObject, SlotMap>();

        internal static SlotMap SlotsOf(GameObject part) => part != null && slotMaps.TryGetValue(part, out var m) ? m : null;

        /// <summary>Rebuilds whatever Basic Builder part is on the object (after a domain reload the slot maps are empty).</summary>
        internal static void RefreshPart(GameObject go)
        {
            if (go.TryGetComponent<BuilderWall>(out var w)) Refresh(w, true);
            else if (go.TryGetComponent<BuilderFloor>(out var f)) Refresh(f, true);
            else if (go.TryGetComponent<BuilderColumn>(out var c)) Refresh(c, true);
            else if (go.TryGetComponent<BuilderStairs>(out var st)) Refresh(st, true);
            else if (go.TryGetComponent<BuilderSpiralStairs>(out var sp)) Refresh(sp, true);
            else if (go.TryGetComponent<BuilderRailing>(out var rl)) Refresh(rl, true);
            else if (go.TryGetComponent<BuilderRoof>(out var rf)) Refresh(rf, true);
            else if (go.TryGetComponent<BuilderRoofWindow>(out var rw)) Refresh(rw, true);
            else if (go.TryGetComponent<BuilderChimney>(out var ch)) Refresh(ch, true);
            else if (go.TryGetComponent<BuilderSolar>(out var so)) Refresh(so, true);
            else if (go.TryGetComponent<BuilderRug>(out var ru)) Refresh(ru, true);
            else if (go.TryGetComponent<BuilderMoulding>(out var md)) Refresh(md, true);
            else if (go.TryGetComponent<BuilderOpeningModel>(out var om)) Refresh(om, true);
        }

        /// <summary>The cutters that cut this part with a boolean (all of them touch it), signed into its signature.</summary>
        static List<BuilderBooleanCutter> Booleans(Component part, CutterTargets kind, StringBuilder sb)
        {
            var cutters = BooleanOps.Touching(BooleanOps.PartBounds(part), kind);
            BooleanOps.Sign(sb, part.transform, cutters);
            foreach (var c in cutters) Report(c, part, "boolean");
            return cutters;
        }

        /// <summary>What every cutter did to every part it touched (shown in the cutter's inspector).</summary>
        static readonly Dictionary<int, Dictionary<int, (Object part, string how)>> reports = new Dictionary<int, Dictionary<int, (Object, string)>>();

        internal static void ReportCut(BuilderBooleanCutter c, Object part, string how) => Report(c, part, how);

        static void Report(BuilderBooleanCutter c, Object part, string how)
        {
            if (!reports.TryGetValue(Ids.Of(c), out var d)) reports[Ids.Of(c)] = d = new Dictionary<int, (Object, string)>();
            d[Ids.Of(part)] = (part, how);
        }

        internal static IEnumerable<(Object part, string how)> ReportOf(BuilderBooleanCutter c)
        {
            if (!reports.TryGetValue(Ids.Of(c), out var d)) yield break;
            foreach (var kv in d) if (kv.Value.part != null) yield return kv.Value;
        }

        static void Apply(Component part, MeshBuilder mb, Material[] slotMaterials, int slots, bool collider, string kind, (Object, string)[] fields = null,
            List<BuilderBooleanCutter> booleans = null, int revealSlot = 0, string sig = null, int[] knownCounts = null)
        {
            // mb null: a twin's mesh is taken (see the walls), with the triangles per slot it was made with
            var counts = knownCounts ?? new int[slots];
            if (knownCounts == null) for (int i = 0; i < slots; i++) counts[i] = mb.TrianglesIn(i);
            // one submesh per distinct material
            var distinct = new List<Material>();
            var map = new int[slots];
            for (int i = 0; i < slots; i++)
            {
                int k = distinct.IndexOf(slotMaterials[i]);
                if (k < 0) { k = distinct.Count; distinct.Add(slotMaterials[i]); }
                map[i] = k;
            }
            var mf = part.GetComponent<MeshFilter>();
            // a part built the same way as another in its scene (the walls of two same houses, a row of windows) uses
            // that one's mesh; a cut part never does (its cut is made in its own mesh)
            string key = sig != null && (booleans == null || booleans.Count == 0) ? kind + "|" + part.gameObject.scene.handle + "|" + sig : null;
            var twin = key != null ? TwinOf(key, sig) : null;
            if (mb == null && twin == null) throw new System.InvalidOperationException("Basic Builder: no mesh to share for " + part.name);
            Mesh mesh;
            if (twin != null)
            {
                mesh = twin;
                Count("meshes shared with a twin");
            }
            else
            {
                Count("meshes made");
                mb.RemapSubmeshes(map, distinct.Count);
                var surfaces = new List<SurfaceUv>();
                foreach (var m in distinct) surfaces.Add(UvFor(m, part));
                mesh = Owns(mf.sharedMesh, part) ? mf.sharedMesh : null;
                using (new Timed("apply: to mesh (uv2 " + (BuilderSettings.instance.lightmapUvs ? "on)" : "off)")))
                    mesh = mb.ToMesh(MeshPrefix + kind + " " + part.name, surfaces, BuilderSettings.instance.lightmapUvs, mesh);
                if (BuilderSettings.instance.dirtMasks && VertexDirt.For(part)) VertexDirt.Write(part, mesh);
                owners[mesh] = part;
                if (key != null) sameAs[key] = mesh;
            }
            var rest = new Timed("apply: slots, materials, colliders");
            Use(mesh, part);
            if (fields != null)
            {
                var sm = new SlotMap();
                for (int k = 0; k < distinct.Count; k++)
                {
                    int start = 0;
                    for (int i = 0; i < slots; i++)
                    {
                        if (map[i] != k) continue;
                        if (counts[i] > 0) sm.runs.Add((k, start, counts[i], i < fields.Length ? fields[i].Item1 : null, i < fields.Length ? fields[i].Item2 : null));
                        start += counts[i];
                    }
                }
                slotMaps[part.gameObject] = sm;
            }
            if (booleans != null && booleans.Count > 0) CutWithBooleans(part, mesh, booleans, fields, revealSlot, revealSlot < slots ? map[revealSlot] : -1);
            if (mf.sharedMesh != mesh) mf.sharedMesh = mesh;

            var r = part.GetComponent<MeshRenderer>();
            var current = r.sharedMaterials;
            bool same = current.Length == distinct.Count;
            for (int i = 0; same && i < current.Length; i++) same = current[i] == distinct[i];
            if (!same) r.sharedMaterials = distinct.ToArray();
            if (Detail(part)) r.shadowCastingMode = DetailShadows;

            var mc = part.GetComponent<MeshCollider>();
            if (collider)
            {
                if (mc == null) mc = part.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = null;
                mc.sharedMesh = mesh;
            }
            // our collider, no longer wanted (its mesh this part's, or one of our own made for it: stairs' ramp)
            else if (mc != null && (mc.sharedMesh == mesh || Owns(mc.sharedMesh, part))) Object.DestroyImmediate(mc);
            rest.Dispose();
            using (new Timed("apply: scene marked changed"))
                if (part.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(part.gameObject.scene);
            // every mesh made (and cut) is checked at once, so a problem shows where it happens
            using (new Timed("apply: mesh checks"))
            {
                if (BuilderSettings.instance.checkMeshes) geometry[Ids.Of(part)] = booleans != null && booleans.Count > 0 ? BakeChecks.Part(part) : BakeChecks.Part(part, sig);
                else geometry.Remove(Ids.Of(part));
            }
            Revision++;
        }

        /// <summary>
        /// Subtracts the cutters from the part's mesh (in place) and rebuilds the cut flat areas from quads; the slot
        /// map follows every triangle back to the face it came from (the cut's inner faces use the reveal slot).
        /// </summary>
        static void CutWithBooleans(Component part, Mesh mesh, List<BuilderBooleanCutter> booleans, (Object, string)[] fields, int revealSlot, int revealSubmesh)
        {
            var volumes = booleans.ConvertAll(c => BooleanOps.Volume(BooleanOps.Triangles(c, part.transform)));
            var before = SlotsOf(part.gameObject);
            var fieldOf = new List<(Object, string)>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int n = (int)mesh.GetIndexCount(s) / 3;
                for (int t = 0; t < n; t++)
                    fieldOf.Add(before != null && before.Find(s, t, out var o, out string f) ? (o, f) : (null, null));
            }
            if (!BooleanOps.Cut(mesh, mesh, volumes, out bool[] affected, out int[] origin, revealSubmesh))
            {
                foreach (var c in booleans) Report(c, part, "does not cut it");
                return;
            }
            for (int i = 0; i < booleans.Count; i++)
                if (i < affected.Length && !affected[i]) Report(booleans[i], part, "does not cut it");
            if (BuilderSettings.instance.lightmapUvs) LightmapUvs.Generate(mesh);
            if (fields == null) return;
            var reveal = revealSlot < fields.Length ? fields[revealSlot] : fields[0];
            var sm = new SlotMap();
            int k = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int n = (int)mesh.GetIndexCount(s) / 3;
                int start = 0;
                (Object, string) run = default;
                for (int t = 0; t < n; t++, k++)
                {
                    int o = origin != null && k < origin.Length ? origin[k] : -1;
                    var field = o >= 0 && o < fieldOf.Count && fieldOf[o].Item1 != null ? fieldOf[o] : reveal;
                    if (t > 0 && field != run) { sm.runs.Add((s, start, t - start, run.Item1, run.Item2)); start = t; }
                    run = field;
                }
                if (n > 0) sm.runs.Add((s, start, n - start, run.Item1, run.Item2));
            }
            slotMaps[part.gameObject] = sm;
        }

        /// <summary>The material for empty slots: the project's default, else the render pipeline's default.</summary>
        internal static Material DefaultMaterial(Material preferred)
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
