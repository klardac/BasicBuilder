using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Tools > Basic Builder > Building Manager: every building in the open scenes, 2.x and 3.0 (M8.4), with its system,
    /// levels, parts, renderers, triangles, colliders, latest backup and warnings, and what to do to many at once (select,
    /// focus, back up, restore, bake, export, theme, check, colliders, prefabs, probes). The list is made again only when the
    /// hierarchy changes; a row's numbers only when its building does; only the rows in view are drawn (3000 buildings).
    /// </summary>
    internal sealed class BuildingManager : EditorWindow
    {
        [MenuItem("Tools/Basic Builder/Building Manager", priority = 25)]
        public static void Open() => GetWindow<BuildingManager>("Building Manager");

        sealed class Row
        {
            public Building b;
            public BuildingData d; // M8.4: a 3.0 building
            public int revision = -1, levels, rooms, parts, renderers;
            public MeshStats.Counts stats;
            public string backup = "", warnings = "";
            public GameObject Go => b != null ? b.gameObject : d != null ? d.gameObject : null;
            public string System => d != null ? "3.0" : "2.x";
        }

        const float RowHeight = 20f;
        readonly List<Row> rows = new List<Row>();
        readonly HashSet<GameObject> picked = new HashSet<GameObject>();
        bool listDirty = true;
        string search = "";
        int filter; // 0 all, 1 editable, 2 baked, 3 hidden, 4 locked
        static readonly string[] Filters = { "All", "Editable", "Baked", "Hidden", "Locked" };
        Vector2 scroll;
        BuildingTheme theme;
        PartCollider collider = PartCollider.Simple;
        BakeMode bakeMode = BakeMode.Copy; // M8.4: how 3.0 buildings bake
        string renaming;

        void OnEnable()
        {
            EditorApplication.hierarchyChanged += MarkList;
            EditorApplication.hierarchyChanged += Repaint;
        }

        void OnDisable()
        {
            EditorApplication.hierarchyChanged -= MarkList;
            EditorApplication.hierarchyChanged -= Repaint;
        }

        void MarkList() { listDirty = true; Repaint(); }

        void List()
        {
            if (!listDirty) return;
            listDirty = false;
            var old = new Dictionary<GameObject, Row>();
            foreach (var r in rows) if (r.Go != null) old[r.Go] = r;
            rows.Clear();
            foreach (var b in Object.FindObjectsByType<Building>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                rows.Add(old.TryGetValue(b.gameObject, out var r) && r.b == b ? r : new Row { b = b });
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!EditorUtility.IsPersistent(d)) rows.Add(old.TryGetValue(d.gameObject, out var r) && r.d == d ? r : new Row { d = d });
            rows.Sort((x, y) => string.CompareOrdinal(x.Go.name, y.Go.name));
            picked.RemoveWhere(g => g == null);
        }

        static void Count(Row r)
        {
            int revision = r.d != null ? r.d.Revision : BuilderSystem.Revision;
            if (r.revision == revision) return;
            r.revision = revision;
            if (r.d != null)
            {
                var p = r.d.Plan;
                bool ok = r.d.Usable;
                r.levels = ok ? p.levels.Count : 0;
                r.rooms = ok ? p.rooms.Count : 0;
                r.parts = ok ? p.walls.Count + p.openings.Count + p.floors.Count + p.roofs.Count + p.stairs.Count + p.railings.Count
                               + (p.columns?.Count ?? 0) + (p.cutters?.Count ?? 0) + (p.arrays?.Count ?? 0) : 0;
                var w = new List<string>();
                if (!ok) w.Add("plan unreadable");
                else
                {
                    int failed = 0;
                    foreach (var id in PlanCutters.Failed.Keys) if (r.d.TryFind(id, out _)) failed++;
                    if (failed > 0) w.Add($"{failed} cut(s) failed");
                }
                r.warnings = string.Join(", ", w);
            }
            else
            {
                r.levels = r.b.GetLevels().Count;
                r.rooms = r.b.GetComponentsInChildren<BuilderRoom>(true).Length;
                r.parts = BuilderSystem.PartTypes.Sum(t => r.b.GetComponentsInChildren(t, true).Length);
                r.warnings = "";
            }
            r.renderers = r.Go.GetComponentsInChildren<Renderer>(true).Length;
            r.stats = MeshStats.Of(r.Go);
            // its latest backup (M8.1's folder of it): when
            var latest = HistoryOps.Latest(r.Go);
            r.backup = latest == null ? "none" : File.GetLastWriteTime(latest).ToString("MM-dd HH:mm");
            if (latest == null) r.warnings = r.warnings.Length > 0 ? r.warnings + ", no backup" : "no backup";
        }

        static bool Hidden(GameObject g) => SceneVisibilityManager.instance.IsHidden(g, true);
        static bool Locked(GameObject g) => SceneVisibilityManager.instance.IsPickingDisabled(g, true);

        bool Shown(Row r)
        {
            if (r.Go == null) return false;
            if (!string.IsNullOrEmpty(search) && r.Go.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) return false;
            switch (filter)
            {
                case 1: Count(r); return r.d != null || r.parts > 0;
                case 2: Count(r); return r.d == null && r.parts == 0;
                case 3: return Hidden(r.Go);
                case 4: return Locked(r.Go);
                default: return true;
            }
        }

        void OnGUI()
        {
            List();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
                filter = EditorGUILayout.Popup(filter, Filters, EditorStyles.toolbarPopup, GUILayout.Width(80));
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(56))) MarkList();
            }
            var shown = rows.Where(Shown).ToList();

            // header
            var head = GUILayoutUtility.GetRect(0, RowHeight, GUILayout.ExpandWidth(true));
            Columns(head, new[] { "Name", "System", "Levels", "Parts", "Renderers", "Tris", "Colliders", "Backup", "State" }, EditorStyles.miniBoldLabel);

            // only the rows in view are drawn
            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            var all = GUILayoutUtility.GetRect(0, shown.Count * RowHeight, GUILayout.ExpandWidth(true));
            int first = Mathf.Max(0, (int)(scroll.y / RowHeight)), last = Mathf.Min(shown.Count, first + (int)(position.height / RowHeight) + 2);
            for (int i = first; i < last; i++)
            {
                var r = shown[i];
                Count(r);
                var rect = new Rect(all.x, all.y + i * RowHeight, all.width, RowHeight);
                if (picked.Contains(r.Go)) EditorGUI.DrawRect(rect, new Color(0.24f, 0.48f, 0.9f, 0.35f));
                else if (i % 2 == 1) EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.08f));
                string state = (r.d != null || r.parts > 0 ? "Editable" : "Baked") + (Hidden(r.Go) ? " · hidden" : "") + (Locked(r.Go) ? " · locked" : "")
                               + (r.warnings.Length > 0 ? " · " + r.warnings : "");
                Columns(rect, new[] { r.Go.name, r.System, r.levels.ToString(), r.parts.ToString("N0"), r.renderers.ToString("N0"), r.stats.tris.ToString("N0"),
                    r.stats.colliders.ToString("N0"), r.backup, state }, r.warnings.Length > 0 ? Warned : EditorStyles.label);
                Click(rect, r.Go, shown);
            }
            EditorGUILayout.EndScrollView();

            // totals
            var sel = Targets(shown);
            var chosen = new HashSet<GameObject>(sel);
            int tris = 0, cols = 0, rooms = 0;
            foreach (var r in rows.Where(r => r.Go != null && chosen.Contains(r.Go))) { Count(r); tris += r.stats.tris; cols += r.stats.colliders; rooms += r.rooms; }
            EditorGUILayout.LabelField(picked.Count > 0 ? $"{sel.Count} picked of {rows.Count}" : $"{sel.Count} shown of {rows.Count}",
                $"{rooms:N0} rooms · {tris:N0} tris · {cols:N0} colliders", EditorStyles.miniLabel);

            Actions(sel);
        }

        static GUIStyle warned;
        static GUIStyle Warned => warned ??= new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(1f, 0.75f, 0.3f) } };

        static readonly float[] Widths = { 0.22f, 0.06f, 0.06f, 0.08f, 0.08f, 0.1f, 0.09f, 0.1f, 0.21f };

        static void Columns(Rect r, string[] texts, GUIStyle style)
        {
            float x = r.x + 4;
            for (int i = 0; i < texts.Length; i++) { float w = r.width * Widths[i]; GUI.Label(new Rect(x, r.y, w - 4, r.height), texts[i], style); x += w; }
        }

        int anchor = -1;

        void Click(Rect rect, GameObject b, List<Row> shown)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || !rect.Contains(e.mousePosition)) return;
            int i = shown.FindIndex(r => r.Go == b);
            if (e.shift && anchor >= 0)
                for (int k = Mathf.Min(anchor, i); k <= Mathf.Max(anchor, i); k++) picked.Add(shown[k].Go);
            else if (e.control || e.command) { if (!picked.Remove(b)) picked.Add(b); anchor = i; }
            else { picked.Clear(); picked.Add(b); anchor = i; }
            if (e.clickCount == 2) Frame(new List<GameObject> { b });
            e.Use();
        }

        /// <summary>What the buttons act on: the picked buildings, else every one shown.</summary>
        List<GameObject> Targets(List<Row> shown) =>
            picked.Count > 0 ? shown.Where(r => picked.Contains(r.Go)).Select(r => r.Go).ToList() : shown.Select(r => r.Go).ToList();

        static List<Building> Old(List<GameObject> sel) => sel.Select(g => g.GetComponent<Building>()).Where(b => b != null).ToList();
        static List<BuildingData> Plans(List<GameObject> sel) => sel.Select(g => g.GetComponent<BuildingData>()).Where(d => d != null).ToList();

        void Actions(List<GameObject> sel)
        {
            bool any = sel.Count > 0, one = sel.Count == 1;
            var old = Old(sel);
            var plans = Plans(sel);
            using (new EditorGUI.DisabledScope(!any))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Select")) Selection.objects = sel.Cast<Object>().ToArray();
                    if (GUILayout.Button("Focus")) Frame(sel);
                    if (GUILayout.Button("Hide")) SceneVisibilityManager.instance.Hide(sel.ToArray(), true);
                    if (GUILayout.Button("Show")) SceneVisibilityManager.instance.Show(sel.ToArray(), true);
                    if (GUILayout.Button("Isolate")) SceneVisibilityManager.instance.Isolate(sel.ToArray(), true);
                    if (GUILayout.Button("End Isolate")) SceneVisibilityManager.instance.ExitIsolation();
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Lock")) SceneVisibilityManager.instance.DisablePicking(sel.ToArray(), true);
                    if (GUILayout.Button("Unlock")) SceneVisibilityManager.instance.EnablePicking(sel.ToArray(), true);
                    if (GUILayout.Button("Duplicate")) Duplicate(sel);
                    using (new EditorGUI.DisabledScope(!one))
                        if (GUILayout.Button("Rename")) renaming = sel[0].name;
                }
                if (one && renaming != null)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        renaming = EditorGUILayout.TextField(renaming);
                        if (GUILayout.Button("OK", GUILayout.Width(40)) && !string.IsNullOrWhiteSpace(renaming))
                        {
                            Undo.RecordObject(sel[0].gameObject, "Rename Building");
                            sel[0].name = renaming;
                            renaming = null;
                            MarkList();
                        }
                        if (GUILayout.Button("Cancel", GUILayout.Width(56))) renaming = null;
                    }

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("For each building", EditorStyles.miniBoldLabel);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Bake", "2.x: each building on its own, with the Bake window's settings. 3.0: as the mode beside says (In Place backs them up first).")) &&
                        BakeOps.Confirm(sel.ToArray(), $"Bake {sel.Count} building(s)? Ctrl+Z undoes it{(old.Count > 0 || bakeMode == BakeMode.InPlace ? ", and a backup of each baked in place is kept" : "")}."))
                    {
                        var o = BakeWindow.Load();
                        if (old.Count > 0) Batch("Bake", old, b => BakeOps.Bake(new[] { b.gameObject }, o));
                        if (plans.Count > 0) { int n = PlanBake.Bake(plans, bakeMode).Count; if (n < plans.Count) Debug.LogWarning($"[Basic Builder] Bake: {plans.Count - n} 3.0 building(s) not baked."); }
                        MarkList();
                    }
                    bakeMode = (BakeMode)EditorGUILayout.EnumPopup(bakeMode, GUILayout.Width(70));
                    if (GUILayout.Button(new GUIContent("Validate", "2.x: the mesh checks of the bake. 3.0: its plan's checks. The problems go to the Console.")))
                        Batch("Validate", sel, g =>
                        {
                            if (g.TryGetComponent(out BuildingData d)) { if (!BuildingPlanOps.Validate(d.Plan)) throw new Exception("its plan does not pass its checks"); return; }
                            var issues = BakeChecks.Run(BakeOps.Collect(new[] { g }));
                            foreach (var i in issues) Debug.LogWarning($"[Basic Builder] {g.name}: {i}", i.part);
                            if (issues.Count > 0) throw new Exception($"{issues.Count} mesh problem(s)");
                        });
                    if (GUILayout.Button(new GUIContent("Export OBJ", "One .obj file per building, in a folder you pick.")))
                    {
                        string folder = EditorUtility.SaveFolderPanel("Export each building as OBJ", "", "");
                        if (!string.IsNullOrEmpty(folder)) Batch("Export", sel, g => ExportOps.WriteObj(Path.Combine(folder, Safe(g.name) + ".obj"), new[] { g }));
                    }
                    if (GUILayout.Button(new GUIContent("Save Prefab", "A prefab of each in Assets/Basic Builder Prefabs (not linked).")))
                        Batch("Save Prefab", sel, g =>
                        {
                            Directory.CreateDirectory(PrefabFolder);
                            PrefabUtility.SaveAsPrefabAsset(g, AssetDatabase.GenerateUniqueAssetPath($"{PrefabFolder}/{Safe(g.name)}.prefab"));
                        });
                    if (GUILayout.Button(new GUIContent("Save As Preset", "Each into the Library's Buildings.")))
                        Batch("Save As Preset", sel, g =>
                        {
                            if (g.TryGetComponent(out BuildingData d)) PlanPresets.SaveBuilding(d, d.name);
                            else BuildingPresets.SaveBuilding(g.GetComponent<Building>(), g.name);
                        });
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(old.Count == 0))
                        if (GUILayout.Button(new GUIContent("Probes & Portals", "2.x: reflection probes in each room and occlusion portals in each door and window.")))
                            Batch("Probes & Portals", old, b => { ProbeOps.AddReflectionProbes(b); ProbeOps.AddOcclusionPortals(b); });
                    if (GUILayout.Button(new GUIContent("Backup", "A backup of each now, listed in the History.")))
                    {
                        if (!HistoryOps.Record("Backup", sel, true)) Debug.LogWarning("[Basic Builder] Backup: some could not be backed up (see the Console).");
                        foreach (var r in rows) r.revision = -1;
                    }
                    if (GUILayout.Button(new GUIContent("Restore", "Puts back each building's latest backup (one step each in Edit > Undo).")) &&
                        EditorUtility.DisplayDialog("Restore", $"Put back the latest backup of {sel.Count} building(s)? Each is backed up first.", "Restore", "Cancel"))
                    {
                        Batch("Restore", sel, g =>
                        {
                            var latest = HistoryOps.Latest(g);
                            if (latest == null) throw new Exception("no backup");
                            HistoryOps.Restore(latest, g);
                        });
                        MarkList();
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    theme = (BuildingTheme)EditorGUILayout.ObjectField(theme, typeof(BuildingTheme), false);
                    using (new EditorGUI.DisabledScope(theme == null || old.Count == 0))
                        if (GUILayout.Button(new GUIContent("Set Theme", "2.x buildings."), GUILayout.Width(90)))
                            Batch("Set Theme", old, b =>
                            {
                                Undo.RecordObject(b, "Set Theme");
                                b.theme = theme;
                                BuilderSystem.MarkDirty(b);
                            });
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    collider = (PartCollider)EditorGUILayout.EnumPopup(collider);
                    if (GUILayout.Button(new GUIContent("Set Colliders", "2.x: the collider of every wall, floor, column and railing. 3.0: the building's colliders."), GUILayout.Width(90)))
                        Batch("Set Colliders", sel, g =>
                        {
                            if (g.TryGetComponent(out BuildingData d)) { var c = collider; if (!PlanEdits.Edit(d, "Set Colliders", q => { q.colliders = c; return true; })) throw new Exception("its plan refused it"); PlanMeshes.Build(d); }
                            else SetColliders(g.GetComponent<Building>(), collider);
                        });
                }
            }
        }

        const string PrefabFolder = "Assets/Basic Builder Prefabs";

        static string Safe(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));

        static void Frame(List<GameObject> sel)
        {
            Selection.objects = sel.Cast<Object>().ToArray();
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        static void Duplicate(List<GameObject> sel)
        {
            Undo.IncrementCurrentGroup();
            var made = new List<Object>();
            foreach (var b in sel)
            {
                var go = Object.Instantiate(b, b.transform.parent);
                go.name = GameObjectUtility.GetUniqueNameForSibling(b.transform.parent, b.name);
                if (go.TryGetComponent(out Building nb)) nb.backupKey = ""; // backups of its own
                if (go.TryGetComponent(out BuildingData nd)) { BuildingIds.Claim(nd); PlanMeshes.Build(nd); } // M8.4: an id (and backups) of its own
                Undo.RegisterCreatedObjectUndo(go, "Duplicate Buildings");
                made.Add(go);
            }
            Undo.SetCurrentGroupName("Duplicate Buildings");
            Selection.objects = made.ToArray();
            BuilderSystem.MarkDirty(made.ToArray());
        }

        internal static void SetColliders(Building b, PartCollider c)
        {
            foreach (var w in b.GetComponentsInChildren<BuilderWall>(true)) { Undo.RecordObject(w, "Set Colliders"); w.colliderType = c; }
            foreach (var f in b.GetComponentsInChildren<BuilderFloor>(true)) { Undo.RecordObject(f, "Set Colliders"); f.colliderType = c; }
            foreach (var col in b.GetComponentsInChildren<BuilderColumn>(true)) { Undo.RecordObject(col, "Set Colliders"); col.colliderType = c; }
            foreach (var r in b.GetComponentsInChildren<BuilderRailing>(true)) { Undo.RecordObject(r, "Set Colliders"); r.colliderType = c; }
            BuilderSystem.MarkDirty(b);
        }

        internal static List<string> Batch(string what, List<GameObject> list, Action<GameObject> op) => Batch(what, list, op, g => g.name);

        internal static List<string> Batch(string what, List<Building> list, Action<Building> op) => Batch(what, list, op, b => b.name);

        /// <summary>Does one thing to each building, with a progress bar that can be cancelled; what failed is listed at the end.</summary>
        static List<string> Batch<T>(string what, List<T> list, Action<T> op, Func<T, string> nameOf) where T : Object
        {
            var errors = new List<string>();
            int done = 0;
            try
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b == null) continue;
                    if (EditorUtility.DisplayCancelableProgressBar(what, $"{nameOf(b)} ({i + 1}/{list.Count})", (float)i / list.Count)) break;
                    try { op(b); done++; }
                    catch (Exception e) { errors.Add($"{nameOf(b)}: {e.Message}"); }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (errors.Count > 0)
            {
                foreach (var e in errors) Debug.LogWarning($"[Basic Builder] {what}: {e}");
                if (!Application.isBatchMode)
                    EditorUtility.DisplayDialog(what, $"{done} done, {errors.Count} not:\n\n" + string.Join("\n", errors.Take(10)) +
                        (errors.Count > 10 ? $"\n… and {errors.Count - 10} more (see the Console)" : ""), "OK");
            }
            else Debug.Log($"[Basic Builder] {what}: {done} building(s) done.");
            return errors;
        }
    }
}
