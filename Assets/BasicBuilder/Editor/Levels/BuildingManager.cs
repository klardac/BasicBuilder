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
    /// Tools > Basic Builder > Building Manager: every building in the open scenes, with its size, and what to do to many at
    /// once (bake, theme, check, colliders, export, prefabs, probes, restore). The list is made again only when the hierarchy
    /// changes; the numbers only when the meshes do.
    /// </summary>
    internal sealed class BuildingManager : EditorWindow
    {
        [MenuItem("Tools/Basic Builder/Building Manager", priority = 25)]
        public static void Open() => GetWindow<BuildingManager>("Building Manager");

        sealed class Row
        {
            public Building b;
            public int revision = -1, levels, rooms, parts;
            public MeshStats.Counts stats;
        }

        const float RowHeight = 20f;
        readonly List<Row> rows = new List<Row>();
        readonly HashSet<Building> picked = new HashSet<Building>();
        bool listDirty = true;
        string search = "";
        int filter; // 0 all, 1 editable, 2 baked, 3 hidden, 4 locked
        static readonly string[] Filters = { "All", "Editable", "Baked", "Hidden", "Locked" };
        Vector2 scroll;
        BuildingTheme theme;
        PartCollider collider = PartCollider.Simple;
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
            var old = rows.ToDictionary(r => r.b, r => r);
            rows.Clear();
            foreach (var b in Object.FindObjectsByType<Building>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(x => x.name))
                rows.Add(old.TryGetValue(b, out var r) ? r : new Row { b = b });
            picked.RemoveWhere(b => b == null);
        }

        static void Count(Row r)
        {
            if (r.revision == BuilderSystem.Revision) return;
            r.revision = BuilderSystem.Revision;
            r.levels = r.b.GetLevels().Count;
            r.rooms = r.b.GetComponentsInChildren<BuilderRoom>(true).Length;
            r.parts = BuilderSystem.PartTypes.Sum(t => r.b.GetComponentsInChildren(t, true).Length);
            r.stats = MeshStats.Of(r.b.gameObject);
        }

        static bool Hidden(Building b) => SceneVisibilityManager.instance.IsHidden(b.gameObject, true);
        static bool Locked(Building b) => SceneVisibilityManager.instance.IsPickingDisabled(b.gameObject, true);

        bool Shown(Row r)
        {
            if (r.b == null) return false;
            if (!string.IsNullOrEmpty(search) && r.b.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) return false;
            switch (filter)
            {
                case 1: Count(r); return r.parts > 0;
                case 2: Count(r); return r.parts == 0;
                case 3: return Hidden(r.b);
                case 4: return Locked(r.b);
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
            Columns(head, "Name", "Levels", "Rooms", "Tris", "Colliders", "State", EditorStyles.miniBoldLabel);

            // only the rows in view are drawn
            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            var all = GUILayoutUtility.GetRect(0, shown.Count * RowHeight, GUILayout.ExpandWidth(true));
            int first = Mathf.Max(0, (int)(scroll.y / RowHeight)), last = Mathf.Min(shown.Count, first + (int)(position.height / RowHeight) + 2);
            for (int i = first; i < last; i++)
            {
                var r = shown[i];
                Count(r);
                var rect = new Rect(all.x, all.y + i * RowHeight, all.width, RowHeight);
                if (picked.Contains(r.b)) EditorGUI.DrawRect(rect, new Color(0.24f, 0.48f, 0.9f, 0.35f));
                else if (i % 2 == 1) EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.08f));
                string state = (r.parts > 0 ? "Editable" : "Baked") + (Hidden(r.b) ? " · hidden" : "") + (Locked(r.b) ? " · locked" : "");
                Columns(rect, r.b.name, r.levels.ToString(), r.rooms.ToString(), r.stats.tris.ToString("N0"), r.stats.colliders.ToString("N0"), state, EditorStyles.label);
                Click(rect, r.b, shown);
            }
            EditorGUILayout.EndScrollView();

            // totals
            var sel = Targets(shown);
            int tris = 0, cols = 0, rooms = 0;
            foreach (var r in rows.Where(r => r.b != null && sel.Contains(r.b))) { Count(r); tris += r.stats.tris; cols += r.stats.colliders; rooms += r.rooms; }
            EditorGUILayout.LabelField(picked.Count > 0 ? $"{sel.Count} picked of {rows.Count}" : $"{sel.Count} shown of {rows.Count}",
                $"{rooms:N0} rooms · {tris:N0} tris · {cols:N0} colliders", EditorStyles.miniLabel);

            Actions(sel);
        }

        static void Columns(Rect r, string name, string levels, string rooms, string tris, string colliders, string state, GUIStyle style)
        {
            float w = r.width, x = r.x + 4;
            float[] widths = { w * 0.30f, w * 0.09f, w * 0.09f, w * 0.15f, w * 0.13f, w * 0.24f };
            string[] texts = { name, levels, rooms, tris, colliders, state };
            for (int i = 0; i < texts.Length; i++) { GUI.Label(new Rect(x, r.y, widths[i] - 4, r.height), texts[i], style); x += widths[i]; }
        }

        int anchor = -1;

        void Click(Rect rect, Building b, List<Row> shown)
        {
            var e = Event.current;
            if (e.type != EventType.MouseDown || !rect.Contains(e.mousePosition)) return;
            int i = shown.FindIndex(r => r.b == b);
            if (e.shift && anchor >= 0)
                for (int k = Mathf.Min(anchor, i); k <= Mathf.Max(anchor, i); k++) picked.Add(shown[k].b);
            else if (e.control || e.command) { if (!picked.Remove(b)) picked.Add(b); anchor = i; }
            else { picked.Clear(); picked.Add(b); anchor = i; }
            if (e.clickCount == 2) Frame(new List<Building> { b });
            e.Use();
        }

        /// <summary>What the buttons act on: the picked buildings, else every one shown.</summary>
        List<Building> Targets(List<Row> shown) =>
            picked.Count > 0 ? shown.Where(r => picked.Contains(r.b)).Select(r => r.b).ToList() : shown.Select(r => r.b).ToList();

        void Actions(List<Building> sel)
        {
            bool any = sel.Count > 0, one = sel.Count == 1;
            using (new EditorGUI.DisabledScope(!any))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Select / Frame")) Frame(sel);
                    if (GUILayout.Button("Hide")) SceneVisibilityManager.instance.Hide(sel.Select(b => b.gameObject).ToArray(), true);
                    if (GUILayout.Button("Show")) SceneVisibilityManager.instance.Show(sel.Select(b => b.gameObject).ToArray(), true);
                    if (GUILayout.Button("Isolate")) SceneVisibilityManager.instance.Isolate(sel.Select(b => b.gameObject).ToArray(), true);
                    if (GUILayout.Button("End Isolate")) SceneVisibilityManager.instance.ExitIsolation();
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Lock")) SceneVisibilityManager.instance.DisablePicking(sel.Select(b => b.gameObject).ToArray(), true);
                    if (GUILayout.Button("Unlock")) SceneVisibilityManager.instance.EnablePicking(sel.Select(b => b.gameObject).ToArray(), true);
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
                    if (GUILayout.Button(new GUIContent("Bake", "Each building on its own, with the Bake window's settings.")) &&
                        BakeOps.Confirm(sel.Select(b => b.gameObject).ToArray(), $"Bake {sel.Count} building(s), each on its own? Ctrl+Z undoes it, and a backup of each is kept."))
                    {
                        var o = BakeWindow.Load();
                        Batch("Bake", sel, b => BakeOps.Bake(new[] { b.gameObject }, o));
                    }
                    if (GUILayout.Button(new GUIContent("Validate", "The mesh checks of the bake; the problems go to the Console.")))
                        Batch("Validate", sel, b =>
                        {
                            var issues = BakeChecks.Run(BakeOps.Collect(new[] { b.gameObject }));
                            foreach (var i in issues) Debug.LogWarning($"[Basic Builder] {b.name}: {i}", i.part);
                            if (issues.Count > 0) throw new Exception($"{issues.Count} mesh problem(s)");
                        });
                    if (GUILayout.Button(new GUIContent("Export OBJ", "One .obj file per building, in a folder you pick.")))
                    {
                        string folder = EditorUtility.SaveFolderPanel("Export each building as OBJ", "", "");
                        if (!string.IsNullOrEmpty(folder)) Batch("Export", sel, b => ExportOps.WriteObj(Path.Combine(folder, Safe(b.name) + ".obj"), new[] { b.gameObject }));
                    }
                    if (GUILayout.Button(new GUIContent("Save Prefab", "A prefab of each in Assets/Basic Builder Prefabs (not linked).")))
                        Batch("Save Prefab", sel, b =>
                        {
                            Directory.CreateDirectory(PrefabFolder);
                            PrefabUtility.SaveAsPrefabAsset(b.gameObject, AssetDatabase.GenerateUniqueAssetPath($"{PrefabFolder}/{Safe(b.name)}.prefab"));
                        });
                    if (GUILayout.Button(new GUIContent("Save As Preset", "Each into the Library's Buildings.")))
                        Batch("Save As Preset", sel, b => BuildingPresets.SaveBuilding(b, b.name));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Probes & Portals", "Reflection probes in each room and occlusion portals in each door and window.")))
                        Batch("Probes & Portals", sel, b => { ProbeOps.AddReflectionProbes(b); ProbeOps.AddOcclusionPortals(b); });
                    if (GUILayout.Button(new GUIContent("Restore", "Puts back each building's latest backup (one step each in Edit > Undo).")) &&
                        EditorUtility.DisplayDialog("Restore", $"Put back the latest backup of {sel.Count} building(s)? Each is backed up first.", "Restore", "Cancel"))
                        Batch("Restore", sel, b =>
                        {
                            var latest = HistoryOps.Latest(b.gameObject);
                            if (latest == null) throw new Exception("no backup");
                            HistoryOps.Restore(latest, b.gameObject);
                        });
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    theme = (BuildingTheme)EditorGUILayout.ObjectField(theme, typeof(BuildingTheme), false);
                    using (new EditorGUI.DisabledScope(theme == null))
                        if (GUILayout.Button("Set Theme", GUILayout.Width(90)))
                            Batch("Set Theme", sel, b =>
                            {
                                Undo.RecordObject(b, "Set Theme");
                                b.theme = theme;
                                BuilderSystem.MarkDirty(b);
                            });
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    collider = (PartCollider)EditorGUILayout.EnumPopup(collider);
                    if (GUILayout.Button(new GUIContent("Set Colliders", "The collider of every wall, floor, column and railing."), GUILayout.Width(90)))
                        Batch("Set Colliders", sel, b => SetColliders(b, collider));
                }
            }
        }

        const string PrefabFolder = "Assets/Basic Builder Prefabs";

        static string Safe(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));

        static void Frame(List<Building> sel)
        {
            Selection.objects = sel.Select(b => (Object)b.gameObject).ToArray();
            SceneView.lastActiveSceneView?.FrameSelected();
        }

        static void Duplicate(List<Building> sel)
        {
            Undo.IncrementCurrentGroup();
            var made = new List<Object>();
            foreach (var b in sel)
            {
                var go = Object.Instantiate(b.gameObject, b.transform.parent);
                go.name = GameObjectUtility.GetUniqueNameForSibling(b.transform.parent, b.name);
                go.GetComponent<Building>().backupKey = ""; // backups of its own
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

        /// <summary>Does one thing to each building, with a progress bar that can be cancelled; what failed is listed at the end.</summary>
        internal static List<string> Batch(string what, List<Building> list, Action<Building> op)
        {
            var errors = new List<string>();
            int done = 0;
            try
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b == null) continue;
                    if (EditorUtility.DisplayCancelableProgressBar(what, $"{b.name} ({i + 1}/{list.Count})", (float)i / list.Count)) break;
                    try { op(b); done++; }
                    catch (Exception e) { errors.Add($"{b.name}: {e.Message}"); }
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
