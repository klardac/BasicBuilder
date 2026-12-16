using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Regional HLOD for the City Preview: the buildings of a region (200 m squares by default; a building belongs to the
    /// one square its middle is in, so it is never drawn twice) merged into one mesh, a sub-mesh a material. A region all of
    /// whose buildings are far (Distant) is merged from their boxes; one whose buildings are all at least that far
    /// (Proxy or Distant) from their proxies. A region with a selected building, or one nearer, is not merged: its
    /// buildings are drawn one by one. A region is made again when a building in it changed or moved, a few a frame
    /// (until then its buildings are drawn one by one). Kept in memory only, never saved.
    /// </summary>
    internal static class CityRegions
    {
        /// <summary>The side of a region (m).</summary>
        internal static float Size = 200f;
        /// <summary>How many regions are made a frame.</summary>
        internal static int MakePerFrame = 4;

        enum Kind { Boxes, Proxies }

        sealed class Region
        {
            public Hash128 key;
            public Kind kind;
            public int stamp; // the version its key was last found equal at
            public Mesh mesh;
            public Material[] materials;
        }

        static readonly Dictionary<Vector2Int, Region> regions = new Dictionary<Vector2Int, Region>();
        // the buildings of each square, found once and again when a building moved, came or went
        static readonly Dictionary<Vector2Int, List<Building>> members = new Dictionary<Vector2Int, List<Building>>();
        static readonly Dictionary<Building, Vector2Int> cellOf = new Dictionary<Building, Vector2Int>();
        static bool membersStale = true;
        // counts the changes that may change a region (a building moved, came, went or was rebuilt): a region whose stamp
        // is this version needs no new key
        static int version, seenRevision = -1;
        static readonly List<Region> toDraw = new List<Region>();
        static float madeFor;
        internal static int Made;
        /// <summary>Time spent making regions so far (ms), for the stress bench.</summary>
        internal static double MakeMs;

        static CityRegions()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += (_, __) => Clear();
        }

        internal static int Count => regions.Count;

        /// <summary>What the merged regions in memory take (bytes).</summary>
        internal static long MemoryBytes => regions.Values.Where(r => r.mesh != null).Sum(r => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(r.mesh));
        /// <summary>Regions the last frame wanted merged but left for later frames.</summary>
        internal static int LeftToMake;

        /// <summary>A building moved, came or went: the squares are filled again.</summary>
        internal static void MembersChanged()
        {
            membersStale = true;
            version++;
        }

        internal static void Clear()
        {
            foreach (var r in regions.Values) if (r.mesh != null) Object.DestroyImmediate(r.mesh);
            regions.Clear();
            toDraw.Clear();
            members.Clear();
            cellOf.Clear();
            membersStale = true;
        }

        static Vector2Int CellOf(Building b)
        {
            if (cellOf.TryGetValue(b, out var c)) return c;
            var p = b.transform.TransformPoint(BuildingLook.Of(b).local.center);
            return cellOf[b] = new Vector2Int(Mathf.FloorToInt(p.x / Size), Mathf.FloorToInt(p.z / Size));
        }

        static List<Building> MembersOf(Vector2Int cell, SpatialGrid<GameObject> index)
        {
            if (members.TryGetValue(cell, out var list)) return list;
            // every building whose middle is in the square, in view or not
            var square = new Bounds(new Vector3((cell.x + 0.5f) * Size, 0f, (cell.y + 0.5f) * Size), new Vector3(Size, 1e5f, Size));
            list = new List<Building>();
            foreach (var root in index.QueryBounds(square))
            {
                var b = root != null ? root.GetComponent<Building>() : null;
                if (b != null && CellOf(b) == cell) list.Add(b);
            }
            list.Sort((a, c) => a.GetInstanceID().CompareTo(c.GetInstanceID()));
            return members[cell] = list;
        }

        /// <summary>
        /// The regions to draw merged this frame: the buildings they stand for, which are then not drawn one by one.
        /// <paramref name="proxyReady"/> makes a building's proxy if the frame has time left, and says whether it is there.
        /// </summary>
        internal static HashSet<Building> Take(List<Building> inView, DetailView levels, ICollection<Building> selected, SpatialGrid<GameObject> index, Func<Building, bool> proxyReady)
        {
            if (!Mathf.Approximately(madeFor, Size)) { Clear(); madeFor = Size; }
            if (seenRevision != BuilderSystem.Revision) { seenRevision = BuilderSystem.Revision; version++; }
            if (membersStale) { members.Clear(); cellOf.Clear(); membersStale = false; }
            toDraw.Clear();
            var covered = new HashSet<Building>();
            var cells = new HashSet<Vector2Int>();
            foreach (var b in inView)
            {
                if (b == null) continue;
                var level = levels.LevelOf(b);
                if (level == Detail.Proxy || level == Detail.Distant) cells.Add(CellOf(b));
            }
            int made = 0;
            LeftToMake = 0;
            foreach (var cell in cells)
            {
                var list = MembersOf(cell, index);
                if (list.Count == 0 || list.Any(m => m == null)) { membersStale = true; continue; }
                bool allFar = true, skip = false;
                foreach (var m in list)
                {
                    if (selected.Contains(m)) { skip = true; break; }
                    var level = levels.LevelOf(m);
                    if (level == Detail.Full || level == Detail.Exterior) { skip = true; break; }
                    if (level != Detail.Distant) allFar = false;
                }
                if (skip) continue;
                var kind = allFar ? Kind.Boxes : Kind.Proxies;
                if (kind == Kind.Proxies && !list.All(proxyReady)) continue; // drawn one by one until every proxy is there
                if (regions.TryGetValue(cell, out var known) && known.kind == kind && known.stamp == version && known.mesh != null)
                {
                    toDraw.Add(known);
                    foreach (var m in list) covered.Add(m);
                    continue;
                }
                var key = new Hash128();
                key.Append((int)kind);
                foreach (var m in list)
                {
                    var look = BuildingLook.Of(m);
                    key.Append(m.GetInstanceID());
                    var mx = m.transform.localToWorldMatrix;
                    for (int i = 0; i < 16; i++) key.Append(mx[i]);
                    if (kind == Kind.Boxes) { var lc = look.local.center; var ls = look.local.size; key.Append(lc.x); key.Append(lc.y); key.Append(lc.z); key.Append(ls.x); key.Append(ls.y); key.Append(ls.z); key.Append(look.boxMaterial != null ? look.boxMaterial.GetInstanceID() : 0); }
                    else key.Append(look.proxyKey.ToString());
                }
                if (!regions.TryGetValue(cell, out var region) || region.key != key || region.mesh == null)
                {
                    if (made >= MakePerFrame) { LeftToMake++; continue; } // its buildings are drawn one by one meanwhile
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    if (region?.mesh != null) Object.DestroyImmediate(region.mesh);
                    regions[cell] = region = Make(list, key, kind);
                    MakeMs += sw.Elapsed.TotalMilliseconds;
                    made++;
                    Made++;
                }
                region.stamp = version;
                toDraw.Add(region);
                foreach (var m in list) covered.Add(m);
            }
            return covered;
        }

        static Region Make(List<Building> list, Hash128 key, Kind kind)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            void Add(Material mat, CombineInstance ci)
            {
                if (mat == null) return;
                if (!groups.TryGetValue(mat, out var l)) groups[mat] = l = new List<CombineInstance>();
                l.Add(ci);
            }
            foreach (var b in list)
            {
                var look = BuildingLook.Of(b);
                if (kind == Kind.Boxes) Add(look.boxMaterial, new CombineInstance { mesh = CityPreviewWindow.BoxMesh, transform = CityPreviewWindow.BoxMatrix(b, look) });
                else
                {
                    var p = look.proxy;
                    for (int i = 0; i < p.materials.Length && i < p.mesh.subMeshCount; i++)
                        Add(p.materials[i], new CombineInstance { mesh = p.mesh, subMeshIndex = i, transform = b.transform.localToWorldMatrix });
                }
            }
            var subs = new List<CombineInstance>();
            var mats = new List<Material>();
            var temps = new List<Mesh>();
            foreach (var kv in groups)
            {
                var one = new Mesh { indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
                one.CombineMeshes(kv.Value.ToArray(), true, true);
                temps.Add(one);
                // an empty one would be left out of the merge below, and the materials after it would slip
                if (one.vertexCount == 0 || one.GetIndexCount(0) == 0) continue;
                subs.Add(new CombineInstance { mesh = one, transform = Matrix4x4.identity });
                mats.Add(kv.Key);
            }
            var mesh = new Mesh { name = "Basic Builder Region", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.HideAndDontSave };
            if (subs.Count > 0) mesh.CombineMeshes(subs.ToArray(), false, false);
            foreach (var t in temps) Object.DestroyImmediate(t);
            mesh.RecalculateBounds();
            return new Region { key = key, kind = kind, mesh = mesh, materials = mats.ToArray() };
        }

        /// <summary>The regions taken this frame drawn; how many.</summary>
        internal static int Draw(PreviewRenderUtility preview, ref int draws)
        {
            foreach (var r in toDraw)
                for (int i = 0; i < r.materials.Length && i < r.mesh.subMeshCount; i++) { preview.DrawMesh(r.mesh, Matrix4x4.identity, r.materials[i], i); draws++; }
            return toDraw.Count;
        }
    }
}
