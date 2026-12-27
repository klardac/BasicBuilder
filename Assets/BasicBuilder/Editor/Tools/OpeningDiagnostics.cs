using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Tools > Basic Builder > Diagnostics > Analyze Selected Opening: a report on what one sees in and round an opening,
    /// for faults that only show in a user's scene (S1.4). It reads the scene and changes nothing in it: no object is
    /// shown, hidden, moved or rebuilt, and nothing goes on the undo history. Writes Logs/Basic Builder Diagnostics/.
    /// </summary>
    internal static class OpeningDiagnostics
    {
        const string Menu = "Tools/Basic Builder/Diagnostics/Analyze Selected Opening";
        internal const string Folder = "Logs/Basic Builder Diagnostics";

        static BuilderOpening Selected() => Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<BuilderOpening>() : null;

        [MenuItem(Menu, true)]
        static bool CanAnalyze() => Selected() != null;

        [MenuItem(Menu, false, 61)]
        static void AnalyzeSelected()
        {
            var o = Selected();
            string path = Analyze(o, true);
            Debug.Log($"Basic Builder: the report on {o.name} is in {path}", o);
            EditorUtility.RevealInFinder(path);
        }

        /// <summary>Writes the report on an opening (with pictures when asked); its path.</summary>
        internal static string Analyze(BuilderOpening o, bool pictures)
        {
            Directory.CreateDirectory(Folder);
            string stamp = System.DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string name = string.Concat(o.name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)) + "-" + stamp;
            var sb = new StringBuilder($"# {o.name}\n");
            var w = o.GetComponentInParent<BuilderWall>();
            var root = o.GetComponentInParent<Building>() is Building b ? b.transform : (w != null ? w.transform.root : o.transform.root);
            BuilderSystem.OpeningIssues.TryGetValue(o, out string issue);
            sb.AppendLine($"- {o.kind}, {o.shape}, {o.width:0.###} x {o.height:0.###} m, rise {o.archRise:0.###}, smoothness {o.smoothness}, trim {o.trim} ({o.trimSides}), sill {o.sill}, faces back {o.faceBack}");
            sb.AppendLine($"- wall: {(w != null ? PathOf(w.transform) : "none")}; refused: {issue ?? "no"}");
            if (w == null) { File.WriteAllText($"{Folder}/{name}.md", sb.ToString()); return $"{Folder}/{name}.md"; }

            // walls and openings at the same place
            var at = o.transform.position + Vector3.up * Mathf.Min(1f, o.height * 0.5f);
            var walls = Object.FindObjectsByType<BuilderWall>(FindObjectsSortMode.None)
                .Where(x => x != w && x.TryGetComponent<MeshRenderer>(out var r) && r.enabled && Grown(r.bounds, 0.02f).Contains(at)).ToList();
            sb.AppendLine($"- other walls through it: {(walls.Count == 0 ? "none" : string.Join(", ", walls.Select(x => PathOf(x.transform))))}");
            var near = Object.FindObjectsByType<BuilderOpening>(FindObjectsSortMode.None)
                .Where(x => x != o && (x.transform.position - o.transform.position).magnitude < (x.width + o.width) * 0.5f).ToList();
            sb.AppendLine($"- other openings over it: {(near.Count == 0 ? "none" : string.Join(", ", near.Select(x => PathOf(x.transform))))}");

            // the parts' meshes: materials for every submesh, broken triangles, UV seams
            sb.AppendLine("\n## Meshes");
            foreach (var r in new[] { w.transform }.Concat(o.GetComponentsInChildren<Transform>()).Select(t => t.GetComponent<MeshRenderer>()).Where(r => r != null))
            {
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) { sb.AppendLine($"- {PathOf(r.transform)}: no mesh"); continue; }
                var mats = r.sharedMaterials;
                sb.AppendLine($"- {PathOf(r.transform)}: {mesh.vertexCount} vertices, {mesh.subMeshCount} submeshes, {mats.Length} materials [{string.Join(", ", mats.Select(m => m != null ? m.name : "NONE"))}]" +
                              (mats.Length != mesh.subMeshCount ? " MISMATCH" : "") + $", enabled {r.enabled && r.gameObject.activeInHierarchy}");
                sb.AppendLine("  " + Check(mesh, r == w.GetComponent<MeshRenderer>() ? Local(w.transform, o) : (Bounds?)null));
            }

            // the wall built again now (in memory only) against the mesh it has
            sb.AppendLine("\n## The wall built again");
            sb.AppendLine(Fresh(w));

            // the nearest surface along rays square to the wall, from each side
            sb.AppendLine("\n## What one sees (W wall: digit = submesh, O another wall, F the opening's frame, L a leaf, R other parts, . nothing)");
            foreach (float side in new[] { 1f, -1f }) sb.Append(Map(root, w, o, side));

            if (pictures)
            {
                sb.AppendLine("\n## Pictures");
                var p = o.transform.position + Vector3.up * o.height * 0.6f;
                var n = o.transform.forward;
                foreach (var (label, dir) in new[] { ("a", n), ("b", -n), ("a-left", (n - o.transform.right).normalized), ("b-right", (-n + o.transform.right).normalized) })
                {
                    string file = $"{Folder}/{name}-{label}.png";
                    Shot(file, p + dir * Mathf.Max(1.5f, o.width * 1.8f), p);
                    sb.AppendLine($"- {file}");
                }
            }
            string report = $"{Folder}/{name}.md";
            File.WriteAllText(report, sb.ToString());
            return report;
        }

        static string PathOf(Transform t) => t.parent != null ? PathOf(t.parent) + "/" + t.name : t.name;

        static Bounds Grown(Bounds b, float by) { b.Expand(by * 2f); return b; }

        /// <summary>The opening's box in its wall's space, with room round it: the part of the wall checked.</summary>
        static Bounds Local(Transform wall, BuilderOpening o)
        {
            var c = wall.InverseTransformPoint(o.transform.position + Vector3.up * o.height * 0.5f);
            return new Bounds(c, new Vector3(o.width + 0.8f, o.height + 0.8f, 2f));
        }

        // degenerate and flipped triangles, bad UVs and UV seams (two corners at one place with other UVs), near the opening
        static string Check(Mesh m, Bounds? near)
        {
            var v = m.vertices; var n = m.normals; var uv = m.uv;
            int tris = 0, degenerate = 0, flipped = 0, badUv = 0, seams = 0;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                var seen = new Dictionary<Vector3Int, Vector2>();
                for (int i = 0; i < t.Length; i += 3)
                {
                    if (near.HasValue && !near.Value.Contains((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f)) continue;
                    tris++;
                    var c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    if (c.magnitude < 1e-7f) { degenerate++; continue; }
                    if (n.Length == v.Length && Vector3.Dot(c, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) flipped++;
                    for (int k = 0; k < 3; k++)
                    {
                        int j = t[i + k];
                        if (uv.Length != v.Length) continue;
                        if (float.IsNaN(uv[j].x) || float.IsNaN(uv[j].y) || float.IsInfinity(uv[j].x) || float.IsInfinity(uv[j].y)) { badUv++; continue; }
                        var key = new Vector3Int(Mathf.RoundToInt(v[j].x * 1000f), Mathf.RoundToInt(v[j].y * 1000f), Mathf.RoundToInt(v[j].z * 1000f));
                        if (seen.TryGetValue(key, out var other)) { if ((other - uv[j]).sqrMagnitude > 1e-4f) seams++; }
                        else seen[key] = uv[j];
                    }
                }
            }
            return $"{(near.HasValue ? "near the opening: " : "")}{tris} triangles, degenerate {degenerate}, against their normals {flipped}, bad UVs {badUv}, UV seams {seams}";
        }

        // the wall's mesher run again on its present settings, compared with its mesh (positions to 1 mm)
        static string Fresh(BuilderWall w)
        {
            var mesh = w.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) return "- the wall has no mesh";
            if (w.GetComponentsInChildren<BuilderBooleanCutter>().Length > 0) return "- the wall has boolean cutters: not compared";
            var (mb, res) = BuilderSystem.BuildAgain(w);
            static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
            var now = new HashSet<Vector3Int>(mesh.vertices.Select(Key));
            var again = new HashSet<Vector3Int>(Enumerable.Range(0, mb.VertexCount).Select(i => Key(mb.Position(i))));
            int onlyNow = now.Count(k => !again.Contains(k)), onlyAgain = again.Count(k => !now.Contains(k));
            int triangles = Enumerable.Range(0, mesh.subMeshCount).Sum(s => (int)mesh.GetIndexCount(s) / 3);
            int again3 = Enumerable.Range(0, mb.SubmeshCount).Sum(mb.TrianglesIn);
            string same = onlyNow == 0 && onlyAgain == 0 && triangles == again3 ? "the same" : "DIFFERENT";
            return $"- {same}: {triangles} triangles now, {again3} built again; corners only in the present mesh {onlyNow}, only in the new one {onlyAgain}; refused {res.refused.Count}, warnings {res.warnings.Count}";
        }

        static char Kind(Transform t)
        {
            if (t.name.StartsWith(BuilderSystem.LeafName)) return 'L';
            if (t.GetComponent<BuilderOpening>() != null) return 'F';
            if (t.GetComponent<BuilderWall>() != null) return 'W';
            return 'R';
        }

        // the nearest surface along rays square to the opening's wall, from one side, over its outline and 0.3 m round it
        static string Map(Transform root, BuilderWall w, BuilderOpening o, float side)
        {
            var meshes = root.GetComponentsInChildren<MeshFilter>().Where(f => f.sharedMesh != null && f.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && mr.gameObject.activeInHierarchy).ToList();
            Vector3 p = o.transform.position, n = o.transform.forward * side, right = o.transform.right;
            float half = o.width * 0.5f + 0.3f, top = o.height + 0.3f;
            const int cols = 34, rows = 26;
            var sb = new StringBuilder($"```\nside {(side > 0 ? "a (the way the opening faces)" : "b")}: rows from {top:0.00} m down to 0, columns {-half:0.00} to {half:0.00} m\n");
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
            return sb.Append("```\n").ToString();
        }

        // the nearest hit of a ray on a mesh's triangles (both faces), closer than best
        static bool Hit(MeshFilter f, Vector3 from, Vector3 dir, ref float best, out int sub)
        {
            sub = -1;
            if (!f.GetComponent<MeshRenderer>().bounds.IntersectRay(new Ray(from, dir))) return false;
            var m = f.sharedMesh; var t = f.transform; var v = m.vertices;
            bool any = false;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tri = m.GetTriangles(s);
                for (int i = 0; i < tri.Length; i += 3)
                {
                    Vector3 a = t.TransformPoint(v[tri[i]]), e1 = t.TransformPoint(v[tri[i + 1]]) - a, e2 = t.TransformPoint(v[tri[i + 2]]) - a, pv = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, pv);
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    Vector3 tv = from - a;
                    float u = Vector3.Dot(tv, pv) / det;
                    if (u < 0f || u > 1f) continue;
                    Vector3 q = Vector3.Cross(tv, e1);
                    float vv = Vector3.Dot(dir, q) / det, d = Vector3.Dot(e2, q) / det;
                    if (vv < 0f || u + vv > 1f || d <= 1e-4f || d >= best) continue;
                    best = d; sub = s; any = true;
                }
            }
            return any;
        }

        // a picture of the scene as it is, from a camera of the report's own (not kept, not on the undo history)
        static void Shot(string file, Vector3 pos, Vector3 target)
        {
            var go = new GameObject("Basic Builder Diagnostics Camera") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(900, 600, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.transform.position = pos;
                cam.transform.LookAt(target);
                cam.fieldOfView = 55f;
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 300f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.55f, 0.65f, 0.75f);
                cam.targetTexture = rt;
                cam.Render();
                var was = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = was;
                File.WriteAllBytes(file, tex.EncodeToPNG());
                cam.targetTexture = null;
            }
            finally
            {
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(go);
            }
        }
    }
}
