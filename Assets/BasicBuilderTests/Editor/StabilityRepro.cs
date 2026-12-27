using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// S0 diagnosis (explicit): the five problems found by hand in the alpha, measured and pictured.
    /// Writes Logs/stability_repro.md and Logs/stability_repro/*.png.
    /// </summary>
    [Explicit]
    public class StabilityRepro
    {
        const string Folder = "Assets/__BBRepro";
        const string Out = "Logs/stability_repro";
        readonly StringBuilder log = new StringBuilder();

        [Test]
        public void Diagnose()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Directory.CreateDirectory(Out);
            Library.Install(Folder, false);
            HouseOps.LibraryFolder = Folder;
            try
            {
                foreach (var theme in new[] { "Brick", "Modern", "Rustic" })
                    foreach (var (w, d) in new[] { (11f, 9f), (8f, 7f), (14f, 10f) })
                        House(theme, w, d);
                Sill();
                Arch();
                WallSettings();
            }
            finally
            {
                HouseOps.LibraryFolder = Library.Folder;
                File.WriteAllText("Logs/stability_repro.md", log.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        static float x0;
        static string wallTheme = "Brick";

        [Test]
        public void ArchEdited()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Directory.CreateDirectory(Out);
            Library.Install(Folder, false);
            try
            {
                float x = 0f;
                var steps = new (string name, System.Action<BuilderOpening> change)[]
                {
                    ("rise 0.3", o => o.archRise = 0.3f), ("rise 1.0", o => o.archRise = 1.0f), ("smooth 1", o => o.smoothness = 1),
                    ("smooth 8", o => o.smoothness = 8), ("width 1.6", o => o.width = 1.6f), ("rise 0", o => o.archRise = 0f),
                };
                foreach (var th in new[] { "Rustic", "Brick" })
                    foreach (var style in new[] { (string)null, "Arched Front Door", "Arched Passage" })
                    {
                        wallTheme = th;
                        var w = Wall($"E {th} {style}", x);
                        var o = Opening(w, OpeningKind.Door, style);
                        o.shape = OpeningShape.Arch; o.trim = true;
                        BuilderSystem.RefreshAll();
                        foreach (var (name, change) in steps)
                        {
                            Undo.RecordObject(o, name);
                            change(o);
                            EditorUtility.SetDirty(o);
                            BuilderSystem.RefreshAll();
                            // the same opening made fresh beside it
                            var w2 = Wall($"F {th} {style} {name}", x + 200f);
                            var o2 = Opening(w2, OpeningKind.Door, style);
                            EditorUtility.CopySerialized(o, o2);
                            BuilderSystem.RefreshAll();
                            string Models(BuilderOpening op) => string.Join("/", op.GetComponentsInChildren<MeshFilter>().Where(m => m.gameObject != w.gameObject && m.gameObject != w2.gameObject && m.sharedMesh != null).Select(m => m.sharedMesh.vertexCount));
                            log.AppendLine($"- {th} {style ?? "plain"} after {name}: edited wall {Check(w.GetComponent<MeshFilter>().sharedMesh, w.transform)} models {Models(o)} | fresh wall {Check(w2.GetComponent<MeshFilter>().sharedMesh, w2.transform)} models {Models(o2)}");
                            string n = $"E_{th}_{(style ?? "plain").Replace(' ', '_')}_{name.Replace(' ', '_')}";
                            Shot(n, w.transform.position + new Vector3(0.3f, 1.2f, -2.6f), o.transform.position + Vector3.up * 1.5f, 55f, null);
                            Shot(n + "_out", w.transform.position + new Vector3(0.3f, 1.2f, 2.6f), o.transform.position + Vector3.up * 1.5f, 55f, null);
                            Shot(n + "_fresh", w2.transform.position + new Vector3(0.3f, 1.2f, 2.6f), o2.transform.position + Vector3.up * 1.5f, 55f, null);
                            Object.DestroyImmediate(w2.GetComponentInParent<Building>().gameObject);
                        }
                        x += 8f;
                    }
            }
            finally
            {
                wallTheme = "Brick";
                File.WriteAllText("Logs/stability_arch_edit.md", log.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [Test]
        public void ArchInHouse()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Directory.CreateDirectory(Out);
            Library.Install(Folder, false);
            HouseOps.LibraryFolder = Folder;
            try
            {
                var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
                var h = HouseOps.Create(Vector3.zero, 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
                BuilderSystem.RefreshAll();
                var b = h.GetComponent<Building>();
                foreach (var rf in b.GetComponentsInChildren<BuilderRoof>()) rf.gameObject.SetActive(false);
                b.GetLevels()[1].gameObject.SetActive(false);
                var front = b.GetComponentsInChildren<BuilderOpening>().Single(o => o.name == "Oak Front Door");
                var inside = b.GetComponentsInChildren<BuilderOpening>().First(o => o.name == "Interior Door");
                foreach (var (label, o) in new[] { ("front", front), ("inside", inside) })
                {
                    var p = o.transform.position;
                    var n = o.transform.forward;
                    void Snap(string step)
                    {
                        BuilderSystem.RefreshAll();
                        BuilderSystem.OpeningIssues.TryGetValue(o, out string why);
                        var wall = o.GetComponentInParent<BuilderWall>();
                        log.AppendLine($"- {label} {step}: wall {wall.name} {Check(wall.GetComponent<MeshFilter>().sharedMesh, wall.transform)} {why}");
                        Shot($"H_{label}_{step}_a", p - n * 2.6f + Vector3.up * 1.2f + o.transform.right * 0.3f, p + Vector3.up * 1.6f, 55f, null);
                        Shot($"H_{label}_{step}_b", p + n * 2.6f + Vector3.up * 1.2f + o.transform.right * 0.3f, p + Vector3.up * 1.6f, 55f, null);
                    }
                    Snap("start");
                    log.AppendLine($"  models under {label}: {string.Join(", ", o.GetComponentsInChildren<Component>().Select(c => c.gameObject.name + ":" + c.GetType().Name))}");
                    o.shape = OpeningShape.Arch; o.trim = true; o.trimSides = TrimSides.Both; EditorUtility.SetDirty(o);
                    Snap("arch");
                    o.archRise = 0.3f; EditorUtility.SetDirty(o);
                    Snap("rise03");
                    o.archRise = 1.2f; EditorUtility.SetDirty(o);
                    Snap("rise12");
                }
            }
            finally
            {
                HouseOps.LibraryFolder = Library.Folder;
                File.WriteAllText("Logs/stability_arch_house.md", log.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        [Test]
        public void ArchOnly()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Directory.CreateDirectory(Out);
            Library.Install(Folder, false);
            try
            {
                float x = 0f;
                foreach (var th in new[] { "Brick", "Rustic" })
                    foreach (var style in new[] { (string)null, "Arched Front Door", "Arched Passage" })
                        foreach (float rise in new[] { 0f, 0.2f, 1.0f })
                            foreach (int smooth in new[] { 1, 4 })
                            {
                                wallTheme = th;
                                var w = Wall($"A {th} {style} {rise} {smooth}", x);
                                var o = Opening(w, OpeningKind.Door, style);
                                o.shape = OpeningShape.Arch;
                                o.archRise = rise; o.smoothness = smooth; o.trim = true;
                                if (style == "Arched Front Door") { var md = o.GetComponentInChildren<BuilderOpeningModel>(); if (md != null) { if (md.gameObject == o.gameObject) Object.DestroyImmediate(md); else Object.DestroyImmediate(md.gameObject); } }
                                BuilderSystem.RefreshAll();
                                BuilderSystem.OpeningIssues.TryGetValue(o, out string why);
                                log.AppendLine($"- {th} {style ?? "plain"} rise {rise} smooth {smooth}: {Check(w.GetComponent<MeshFilter>().sharedMesh, w.transform)} {why}");
                                string n = $"A_{th}_{(style ?? "plain").Replace(' ', '_')}_{rise}_{smooth}";
                                Shot(n, w.transform.position + new Vector3(0.5f, 1.3f, -2.4f), o.transform.position + Vector3.up * 1.9f, 50f, null);
                                Shot(n + "_in", w.transform.position + new Vector3(-0.4f, 1.3f, 2.4f), o.transform.position + Vector3.up * 1.9f, 50f, null);
                                x += 8f;
                            }
            }
            finally
            {
                wallTheme = "Brick";
                File.WriteAllText("Logs/stability_arch.md", log.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        /// <summary>
        /// S1.4: what one sees through and round an arched door, from both sides, in a house (a door made a rectangle and then
        /// edited to an arch) and on a lone wall (built as an arch from the start): a map of the nearest surface along rays
        /// square to the wall, letter per part (W its wall: digit = submesh, O another wall, F the opening's frame, L a leaf,
        /// R other parts, . nothing), with parts hidden one at a time; and colour-coded pictures.
        /// </summary>
        [Test]
        public void ArchSweep()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Directory.CreateDirectory(Out);
            Library.Install(Folder, false);
            HouseOps.LibraryFolder = Folder;
            try
            {
                var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/Brick.asset");
                var h = HouseOps.Create(Vector3.zero, 11f, 9f, 2, 0.2f, theme, HouseSide.MinusZ);
                BuilderSystem.RefreshAll();
                var b = h.GetComponent<Building>();
                foreach (var rf in b.GetComponentsInChildren<BuilderRoof>()) rf.gameObject.SetActive(false);
                b.GetLevels()[1].gameObject.SetActive(false);
                var cases = new List<(string label, BuilderOpening o)>
                {
                    ("house_front", b.GetComponentsInChildren<BuilderOpening>().Single(o => o.name == "Oak Front Door")),
                    ("house_inside", b.GetComponentsInChildren<BuilderOpening>().First(o => o.name == "Interior Door")),
                };
                // duplicate walls: two walls on one line round each case's door
                foreach (var (label, o) in cases)
                {
                    var w = o.GetComponentInParent<BuilderWall>();
                    var others = b.GetComponentsInChildren<BuilderWall>().Where(x => x != w && Overlaps(x, w, o.transform.position)).Select(x => $"{x.transform.parent.name}/{x.name}");
                    log.AppendLine($"- {label}: wall {w.transform.parent.name}/{w.name}; other walls through the door: [{string.Join(", ", others)}]");
                }
                foreach (var (label, o) in cases)
                {
                    o.shape = OpeningShape.Arch; o.trim = true; o.trimSides = TrimSides.Both; EditorUtility.SetDirty(o);
                }
                wallTheme = "Brick";
                var lone = Wall("Arch fresh", 40f);
                var fresh = Opening(lone, OpeningKind.Door, "Arched Front Door");
                fresh.shape = OpeningShape.Arch; fresh.trim = true;
                var lone2 = Wall("Arch fresh interior", 50f);
                var fresh2 = Opening(lone2, OpeningKind.Door, "Interior Door");
                fresh2.shape = OpeningShape.Arch; fresh2.trim = true;
                cases.Add(("fresh_arched_style", fresh));
                cases.Add(("fresh_interior_style", fresh2));
                BuilderSystem.RefreshAll();
                foreach (var (label, o) in cases)
                    foreach (var r in new Renderer[] { o.GetComponentInParent<BuilderWall>().GetComponent<MeshRenderer>(), o.GetComponent<MeshRenderer>() })
                        if (r != null)
                        {
                            var m = r.GetComponent<MeshFilter>().sharedMesh;
                            log.AppendLine($"- {label} {r.name}: {m.subMeshCount} submeshes, {r.sharedMaterials.Length} materials [{string.Join(", ", r.sharedMaterials.Select(x => x ? x.name : "none"))}]");
                        }
                var conv = PlanConvert.Analyze(lone2.GetComponentInParent<Building>());
                log.AppendLine("- 3.0 analysis of the fresh interior wall:\n" + conv);
                Paint(b.gameObject); Paint(lone.GetComponentInParent<Building>().gameObject); Paint(lone2.GetComponentInParent<Building>().gameObject);

                foreach (var (label, o) in cases)
                {
                    var leaves = o.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(BuilderSystem.LeafName)).Select(t => t.gameObject).ToList();
                    var frame = o.GetComponent<MeshRenderer>();
                    foreach (var step in new[] { "all", "no_leaf", "no_frame", "no_trim", "wall_only" })
                    {
                        foreach (var l in leaves) l.SetActive(step == "all" || step == "no_frame" || step == "no_trim");
                        if (frame != null) frame.enabled = step == "all" || step == "no_leaf" || step == "no_trim";
                        o.trim = step != "no_trim" && step != "wall_only";
                        EditorUtility.SetDirty(o);
                        BuilderSystem.RefreshAll();
                        Paint(o.GetComponentInParent<Building>().gameObject);
                        BuilderSystem.OpeningIssues.TryGetValue(o, out string why);
                        log.AppendLine($"\n### {label} {step} (width {o.width}, height {o.height}, rise {o.archRise}) {why}");
                        Map(o, 1f); Map(o, -1f);
                        var p = o.transform.position; var n = o.transform.forward;
                        foreach (float side in new[] { 1f, -1f })
                        {
                            var eye = p + Vector3.up * 1.5f;
                            float far = 2.4f;
                            if (Physics.Raycast(eye + n * side * 0.4f, n * side, out var hit, far)) far = Mathf.Max(0.6f, hit.distance + 0.3f);
                            Shot($"S_{label}_{step}_{(side > 0 ? "a" : "b")}", eye + n * side * far + o.transform.right * 0.2f, p + Vector3.up * (o.height * 0.75f), 60f, null);
                        }
                    }
                    foreach (var l in leaves) l.SetActive(true);
                    if (frame != null) frame.enabled = true;
                    o.trim = true;
                }

                // the mesh cache on: a rectangle made an arch again
                bool cache = BuilderSettings.instance.meshCache;
                try
                {
                    BuilderSettings.instance.meshCache = true;
                    var (_, door) = cases[1];
                    door.shape = OpeningShape.Rectangle; EditorUtility.SetDirty(door); BuilderSystem.RefreshAll();
                    door.shape = OpeningShape.Arch; EditorUtility.SetDirty(door); BuilderSystem.RefreshAll();
                    Paint(b.gameObject);
                    log.AppendLine("\n### house_inside with the mesh cache, rectangle then arch");
                    Map(door, 1f); Map(door, -1f);
                }
                finally { BuilderSettings.instance.meshCache = cache; }

                // 3.0: the fresh interior wall converted, seen along the same rays
                var (_, d2) = cases[3];
                Transform ot = d2.transform;
                Vector3 at = ot.position, fwd = ot.forward, rt = ot.right;
                float dw = d2.width, dh = d2.height;
                var data = PlanConvert.Convert(lone2.GetComponentInParent<Building>(), out var report);
                log.AppendLine("\n### 3.0 conversion of the fresh interior wall\n" + report);
                if (data != null)
                {
                    BuilderSystem.RefreshAll();
                    Paint(data.gameObject);
                    MapAt(data.transform, null, at, fwd, rt, dw, dh, 1f); MapAt(data.transform, null, at, fwd, rt, dw, dh, -1f);
                    Shot("S_plan_fresh_interior_a", at + Vector3.up * 1.5f + fwd * 2.4f, at + Vector3.up * 1.5f, 60f, null);
                    Shot("S_plan_fresh_interior_b", at + Vector3.up * 1.5f - fwd * 2.4f, at + Vector3.up * 1.5f, 60f, null);
                    if (report.backup != null) AssetDatabase.DeleteAsset(report.backup);
                }
            }
            finally
            {
                HouseOps.LibraryFolder = Library.Folder;
                File.WriteAllText("Logs/stability_arch_sweep.md", log.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        /// <summary>S1.4 side bug: a door's leaf under a tall arch (rise 1.4 m), seen close, with the frame on and off.</summary>
        [Test]
        public void TallArchLeaf()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Directory.CreateDirectory(Out);
            Library.Install(Folder, false);
            try
            {
                float x = 0f;
                foreach (float rise in new[] { 0f, 0.6f, 1.0f, 1.4f })
                    foreach (int smooth in new[] { 1, 4, 8 })
                    {
                        wallTheme = "Brick";
                        var w = Wall($"Leaf {rise} {smooth}", x += 8f);
                        var o = Opening(w, OpeningKind.Door, "Interior Door");
                        o.shape = OpeningShape.Arch; o.archRise = rise; o.smoothness = smooth; o.height = 2.1f; o.width = 1.0f;
                        BuilderSystem.RefreshAll();
                        var leaf = o.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.name.StartsWith(BuilderSystem.LeafName));
                        log.AppendLine($"- rise {rise} smooth {smooth}: leaf {(leaf != null ? Check(leaf.sharedMesh, leaf.transform) : "none")}, frame {Check(o.GetComponent<MeshFilter>().sharedMesh, o.transform)}");
                        var p = o.transform.position + Vector3.up * 1.7f;
                        Paint(w.GetComponentInParent<Building>().gameObject);
                        Shot($"Leaf_{rise}_{smooth}", p + o.transform.forward * 1.3f, p, 50f, null);
                        var frame = o.GetComponent<MeshRenderer>();
                        frame.enabled = false;
                        Shot($"Leaf_{rise}_{smooth}_noframe", p + o.transform.forward * 1.3f, p, 50f, null);
                        frame.enabled = true;
                    }
            }
            finally
            {
                File.WriteAllText("Logs/stability_leaf.md", log.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(Folder);
            }
        }

        static bool Overlaps(BuilderWall x, BuilderWall w, Vector3 at)
        {
            var mf = x.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return false;
            var bounds = x.GetComponent<MeshRenderer>().bounds;
            bounds.Expand(0.02f);
            return bounds.Contains(at + Vector3.up * 1.0f);
        }

        // colour per renderer kind (and shade per submesh) so a surface's owner shows in a picture
        static void Paint(GameObject root)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Color c = Kind(r.transform) switch
                {
                    'W' => new Color(0.75f, 0.35f, 0.25f), 'F' => new Color(0.2f, 0.7f, 0.2f), 'L' => new Color(0.95f, 0.85f, 0.2f),
                    'R' => new Color(0.5f, 0.5f, 0.9f), _ => new Color(0.6f, 0.6f, 0.6f),
                };
                int n = r.sharedMaterials.Length;
                var mats = new Material[n];
                for (int i = 0; i < n; i++) mats[i] = new Material(shader) { color = Color.Lerp(c, i % 2 == 0 ? Color.white : Color.black, 0.12f * i) };
                r.sharedMaterials = mats;
            }
        }

        static char Kind(Transform t)
        {
            if (t.name.StartsWith(BuilderSystem.LeafName)) return 'L';
            if (t.GetComponent<BuilderOpening>() != null) return 'F';
            if (t.GetComponent<BuilderWall>() != null) return 'W';
            return 'R';
        }

        // the nearest surface along rays square to the opening's wall, from one side, over its outline and 0.3 m round it
        void Map(BuilderOpening o, float side) =>
            MapAt(o.GetComponentInParent<Building>().transform, o.GetComponentInParent<BuilderWall>(), o.transform.position, o.transform.forward, o.transform.right, o.width, o.height, side);

        void MapAt(Transform root, BuilderWall w, Vector3 p, Vector3 forward, Vector3 right, float width, float height, float side)
        {
            var meshes = root.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>() is MeshRenderer mr && mr.enabled && mr.gameObject.activeInHierarchy).ToList();
            Vector3 n = forward * side;
            float half = width * 0.5f + 0.3f, top = height + 0.3f;
            const int cols = 34, rows = 26;
            var sb = new StringBuilder($"side {(side > 0 ? "a" : "b")} (rows from {top:0.00} m down to 0, columns {-half:0.00}..{half:0.00} m)\n");
            for (int j = rows - 1; j >= 0; j--)
            {
                float y = top * (j + 0.5f) / rows;
                for (int i = 0; i < cols; i++)
                {
                    float x = -half + 2f * half * (i + 0.5f) / cols;
                    var from = p + right * x + Vector3.up * y + n * 1.0f;
                    float best = 1.6f; char ch = '.';
                    foreach (var f in meshes)
                        if (Hit(f, from, -n, ref best, out int sub))
                        {
                            char k = Kind(f.transform);
                            ch = k == 'W' ? (f.GetComponent<BuilderWall>() == w ? (char)('0' + Mathf.Min(9, sub)) : 'O') : k;
                        }
                    sb.Append(ch);
                }
                sb.Append('\n');
            }
            log.Append("```\n").Append(sb).Append("```\n");
        }

        // the nearest hit of a ray on a mesh's triangles (both faces), closer than best
        static bool Hit(MeshFilter f, Vector3 from, Vector3 dir, ref float best, out int sub)
        {
            sub = -1;
            var m = f.sharedMesh;
            var t = f.transform;
            var b = f.GetComponent<MeshRenderer>().bounds;
            if (!b.IntersectRay(new Ray(from, dir))) return false;
            var v = m.vertices;
            bool any = false;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tri = m.GetTriangles(s);
                for (int i = 0; i < tri.Length; i += 3)
                {
                    Vector3 a = t.TransformPoint(v[tri[i]]), c1 = t.TransformPoint(v[tri[i + 1]]), c2 = t.TransformPoint(v[tri[i + 2]]);
                    Vector3 e1 = c1 - a, e2 = c2 - a, pv = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    float inv = 1f / det;
                    Vector3 tv = from - a;
                    float u = Vector3.Dot(tv, pv) * inv;
                    if (u < 0f || u > 1f) continue;
                    Vector3 q = Vector3.Cross(tv, e1);
                    float vv = Vector3.Dot(dir, q) * inv;
                    if (vv < 0f || u + vv > 1f) continue;
                    float d = Vector3.Dot(e2, q) * inv;
                    if (d > 1e-4f && d < best) { best = d; sub = s; any = true; }
                }
            }
            return any;
        }

        void House(string themeName, float width, float depth)
        {
            var theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/{themeName}.asset");
            var h = HouseOps.Create(new Vector3(x0, 0f, 0f), width, depth, 2, 0.2f, theme, HouseSide.MinusZ);
            x0 += 40f;
            BuilderSystem.RefreshAll();
            var b = h.GetComponent<Building>();
            log.AppendLine($"## House {themeName} {width}x{depth}");
            var levels = b.GetLevels();
            foreach (var st in b.GetComponentsInChildren<BuilderStairs>())
            {
                var spec = BuilderSystem.Describe(st);
                float top = st.transform.TransformPoint(new Vector3(0f, spec.rise, 0f)).y;
                log.AppendLine($"- stairs {st.name}: rise {spec.rise:0.###}, top y {top:0.###}");
                // the high end of the last flight: should have no floor above it
                var lay = StairMesher.Plan(spec);
                var last = lay.modules.Last();
                var p = st.transform.TransformPoint(last.Point(last.length * 0.6f, (last.acrossMin + last.acrossMax) * 0.5f, 0f));
                foreach (var f in levels[1].GetComponentsInChildren<BuilderFloor>())
                {
                    float fTop = f.transform.TransformPoint(new Vector3(0f, f.topOffset, 0f)).y;
                    var holes = FloorHoles.Collect(f, levels[1].slabThickness);
                    bool covered = Covered(f.GetComponent<MeshFilter>(), new Vector2(p.x, p.z), fTop);
                    log.AppendLine($"  - floor {f.transform.parent.name}/{f.name}: top y {fTop:0.###} (stairs top - floor top {top - fTop:0.###}), stairwells on {f.stairwells}, holes [{string.Join(", ", holes.Select(x => x.name))}], floor over the stairs' high end: {covered}");
                }
            }
            foreach (var level in levels)
            {
                var doors = level.GetComponentsInChildren<BuilderOpening>().Where(o => o.kind == OpeningKind.Door).ToList();
                foreach (var r in level.GetComponentsInChildren<BuilderRoom>())
                {
                    var rt = r.transform;
                    int n = doors.Count(o =>
                    {
                        var l = rt.InverseTransformPoint(o.transform.position);
                        float hx = r.width * 0.5f, hz = r.depth * 0.5f, t = r.thickness;
                        return Mathf.Abs(Mathf.Abs(l.x) - hx) < t && Mathf.Abs(l.z) < hz || Mathf.Abs(Mathf.Abs(l.z) - hz) < t && Mathf.Abs(l.x) < hx;
                    });
                    if (n == 0) log.AppendLine($"- NO DOOR: {level.name}/{r.name} {r.width:0.##}x{r.depth:0.##}");
                }
                log.AppendLine($"- {level.name}: {level.GetComponentsInChildren<BuilderRoom>().Length} rooms, {doors.Count} doors ({string.Join(", ", doors.Select(o => o.name).Distinct())})");
            }
            foreach (var o in b.GetComponentsInChildren<BuilderOpening>())
                if (BuilderSystem.OpeningIssues.TryGetValue(o, out string why)) log.AppendLine($"- ISSUE {o.name}: {why}");
            Shot($"house_{themeName}_{width}x{depth}_upper", h.transform.position + new Vector3(0f, 20f, -0.01f), h.transform.position, 45f, () => { foreach (var rf in b.GetComponentsInChildren<BuilderRoof>()) rf.gameObject.SetActive(false); });
            Shot($"house_{themeName}_{width}x{depth}_ground", h.transform.position + new Vector3(0f, 20f, -0.01f), h.transform.position, 45f, () => levels[1].gameObject.SetActive(false));
        }

        /// <summary>Whether an upward face of the mesh lies over a point (world XZ) at about this height.</summary>
        static bool Covered(MeshFilter mf, Vector2 p, float y)
        {
            if (mf == null || mf.sharedMesh == null) return false;
            var m = mf.sharedMesh;
            var v = m.vertices.Select(mf.transform.TransformPoint).ToArray();
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                if (Mathf.Abs(a.y - y) > 0.05f || Mathf.Abs(b.y - y) > 0.05f || Mathf.Abs(c.y - y) > 0.05f) continue;
                if (Vector3.Cross(b - a, c - a).y <= 0f) continue;
                if (InTri(p, new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z))) return true;
            }
            return false;
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            return !((d1 < 0 || d2 < 0 || d3 < 0) && (d1 > 0 || d2 > 0 || d3 > 0));
        }

        BuilderWall Wall(string name, float x)
        {
            var b = LevelOps.CreateBuilding(name, new Vector3(x, 0f, 60f));
            b.GetLevels()[0].height = 3f;
            LevelOps.Restack(b);
            b.theme = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/{wallTheme}.asset");
            return PartOps.CreateWall(new[] { new PlanPoint(new Vector2(-2.5f, 0)), new PlanPoint(new Vector2(2.5f, 0)) }, false, b.GetLevels()[0].transform, 0.2f);
        }

        BuilderOpening Opening(BuilderWall w, OpeningKind kind, string style = null)
        {
            var go = new GameObject(style ?? kind.ToString());
            go.transform.SetParent(w.transform, false);
            var o = go.AddComponent<BuilderOpening>();
            if (style != null) StyleOps.Apply(Library.Style(style, Folder), o, false);
            o.kind = kind;
            go.transform.localPosition = new Vector3(0f, kind == OpeningKind.Door ? 0f : 0.9f, 0f);
            return o;
        }

        int Verts(BuilderWall w) => w.GetComponent<MeshFilter>().sharedMesh is Mesh m ? m.vertexCount : -1;

        void Sill()
        {
            log.AppendLine("## Sill");
            float x = 0f;
            foreach (var (label, kind, style, trim) in new[] { ("plain window", OpeningKind.Window, (string)null, false), ("plain window + trim", OpeningKind.Window, null, true),
                         ("Casement Window", OpeningKind.Window, "Casement Window", false), ("Stone Surround Window", OpeningKind.Window, "Stone Surround Window", false), ("plain door", OpeningKind.Door, null, false) })
            {
                var w = Wall("Sill " + label, x);
                var o = Opening(w, kind, style);
                o.trim = trim || o.trim;
                o.sill = false;
                BuilderSystem.RefreshAll();
                int before = Verts(w);
                Undo.RecordObject(o, "sill");
                o.sill = true;
                BuilderSystem.RefreshAll();
                int after = Verts(w);
                BuilderSystem.OpeningIssues.TryGetValue(o, out string why);
                log.AppendLine($"- {label}: trim {o.trim}, model {(o.GetComponentInChildren<BuilderOpeningModel>() != null)}, wall verts {before} -> {after} with sill{(why != null ? ", issue: " + why : "")}");
                Shot("sill_" + label.Replace(' ', '_'), w.transform.position + new Vector3(1.2f, 1.6f, -3.2f), o.transform.position + Vector3.up * 0.6f, 40f, null);
                x += 12f;
            }
        }

        void Arch()
        {
            log.AppendLine("## Arch");
            float x = 100f;
            foreach (var (label, style) in new[] { ("plain", (string)null), ("Arched Front Door", "Arched Front Door"), ("Arched Passage", "Arched Passage") })
                foreach (float rise in new[] { 0f, 0.3f, 0.8f, 1.4f })
                    foreach (bool trim in new[] { false, true })
                    {
                        var w = Wall($"Arch {label} {rise} {trim}", x);
                        var o = Opening(w, OpeningKind.Door, style);
                        o.shape = OpeningShape.Arch;
                        o.width = 1.2f; o.height = 2.3f; o.archRise = rise; o.trim = trim;
                        BuilderSystem.RefreshAll();
                        var m = w.GetComponent<MeshFilter>().sharedMesh;
                        BuilderSystem.OpeningIssues.TryGetValue(o, out string why);
                        log.AppendLine($"- {label} rise {rise} trim {trim}: {Check(m, w.transform)}{(why != null ? ", issue: " + why : "")}");
                        Shot($"arch_{label.Replace(' ', '_')}_{rise}_{trim}", w.transform.position + new Vector3(0.6f, 1.6f, -3.6f), o.transform.position + Vector3.up * 1.4f, 45f, null);
                        Shot($"arch_{label.Replace(' ', '_')}_{rise}_{trim}_back", w.transform.position + new Vector3(0.6f, 1.6f, 3.6f), o.transform.position + Vector3.up * 1.4f, 45f, null);
                        x += 8f;
                    }
        }

        /// <summary>Degenerate triangles, triangles facing against their neighbours' normals, bad UVs.</summary>
        static string Check(Mesh m, Transform t)
        {
            if (m == null) return "no mesh";
            var v = m.vertices; var n = m.normals; var uv = m.uv;
            int degenerate = 0, flipped = 0, badUv = 0;
            var subs = new List<string>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tri = m.GetTriangles(s);
                subs.Add((tri.Length / 3).ToString());
                for (int i = 0; i < tri.Length; i += 3)
                {
                    var c = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                    if (c.magnitude < 1e-7f) { degenerate++; continue; }
                    if (n.Length == v.Length && Vector3.Dot(c, n[tri[i]] + n[tri[i + 1]] + n[tri[i + 2]]) < 0f) flipped++;
                }
            }
            foreach (var u in uv) if (float.IsNaN(u.x) || float.IsNaN(u.y) || Mathf.Abs(u.x) > 1000f || Mathf.Abs(u.y) > 1000f) badUv++;
            return $"{m.vertexCount} verts, triangles per submesh [{string.Join(",", subs)}], degenerate {degenerate}, against normal {flipped}, bad UVs {badUv}";
        }

        void WallSettings()
        {
            log.AppendLine("## Wall settings on a room's wall");
            var b = LevelOps.CreateBuilding("Room Walls", new Vector3(0f, 0f, 120f));
            var r = RoomLayout.Create(b.GetLevels()[0].transform, Vector3.zero, Quaternion.identity, 5f, 4f, 0.2f, false);
            BuilderSystem.RefreshAll();
            var walls = b.GetComponentsInChildren<BuilderWall>();
            log.AppendLine($"- room walls: {walls.Length}, closed {string.Join(",", walls.Select(w => w.closed))}, thickness {string.Join(",", walls.Select(w => w.thickness))}");
            var w0 = walls[0];
            var so = new SerializedObject(w0);
            so.FindProperty("thickness").floatValue = 0.4f;
            so.FindProperty("closed").boolValue = !w0.closed;
            so.ApplyModifiedProperties();
            log.AppendLine($"- set by inspector: thickness {w0.thickness}, closed {w0.closed}");
            BuilderSystem.RefreshAll();
            log.AppendLine($"- after refresh: thickness {w0.thickness}, closed {w0.closed} (room thickness {r.Thickness})");
        }

        static void Shot(string name, Vector3 pos, Vector3 target, float fov, System.Action hide)
        {
            hide?.Invoke();
            var go = new GameObject("Repro Camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(target);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.65f, 0.75f);
            var rt = new RenderTexture(900, 600, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes($"{Out}/{name}.png", tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
        }
    }
}
