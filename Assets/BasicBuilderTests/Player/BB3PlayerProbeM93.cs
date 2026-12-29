using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// For the M9.3 player check only (in this test project, never in the package): in a built player, writes to the file
    /// after "-bb3probe" what the scene's buildings have (editable and baked), whether their doors open and let a body
    /// through, whether a floor is underfoot, whether the editor-only object is gone, how the meshes are shared, the memory,
    /// and the frames a second from the main camera; then quits.
    /// </summary>
    public sealed class BB3PlayerProbeM93 : MonoBehaviour
    {
        [Tooltip("Each door's way through, outside to inside: pairs of points (from, to), editable house first, then baked.")]
        public List<Vector3> ways = new List<Vector3>();
        [Tooltip("Points inside the houses a floor should be under.")]
        public List<Vector3> insides = new List<Vector3>();
        public string editorOnlyName = "EditorOnlyThing";

        static bool Through(Vector3 from, Vector3 to) =>
            !Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, (to - from).magnitude);

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            var sb = new StringBuilder();
            var all = FindObjectsByType<BuildingData>(FindObjectsSortMode.InstanceID);
            sb.Append("buildings ").Append(all.Length).Append(" usable ").Append(all.Count(d => d.Usable)).Append('\n');
            var baked = GameObject.Find("Editable (baked)");
            sb.Append("baked ").Append(baked != null).Append(" vertices ").Append(baked != null && baked.TryGetComponent(out MeshFilter bf) && bf.sharedMesh != null ? bf.sharedMesh.vertexCount : -1)
              .Append(" colliders ").Append(baked != null ? baked.GetComponentsInChildren<Collider>().Length : -1).Append('\n');
            var doors = FindObjectsByType<BuilderDoor>(FindObjectsSortMode.InstanceID);
            sb.Append("doors ").Append(doors.Length).Append('\n');
            for (int i = 0; i + 1 < ways.Count; i += 2) sb.Append("way ").Append(i / 2).Append(" shut through ").Append(Through(ways[i], ways[i + 1])).Append('\n');
            foreach (var door in doors) door.Open();
            yield return new WaitForSeconds(1.5f);
            Physics.SyncTransforms();
            foreach (var door in doors) sb.Append("door ").Append(door.transform.parent != null ? door.transform.parent.name : "").Append('/').Append(door.name).Append(" open ").Append(door.IsOpen).Append(" angle ").Append(door.Angle.ToString("F1")).Append('\n');
            for (int i = 0; i + 1 < ways.Count; i += 2) sb.Append("way ").Append(i / 2).Append(" open through ").Append(Through(ways[i], ways[i + 1])).Append('\n');
            foreach (var p in insides)
                sb.Append("floor under ").Append(p.ToString("F1")).Append(' ').Append(Physics.Raycast(p, Vector3.down, out var h, 3f) ? h.point.y.ToString("F2") + " " + h.collider.name : "none").Append('\n');
            sb.Append("editor only gone ").Append(GameObject.Find(editorOnlyName) == null).Append('\n');
            var meshes = all.Select(d => d.GetComponent<MeshFilter>()).Where(f => f != null && f.sharedMesh != null).Select(f => f.sharedMesh).Distinct().ToList();
            long meshBytes = meshes.Sum(m => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m));
            sb.Append("distinct building meshes ").Append(meshes.Count).Append(" mesh memory MB ").Append((meshBytes / 1048576.0).ToString("F1")).Append('\n');
            sb.Append("renderers ").Append(FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Length).Append(" objects ").Append(FindObjectsByType<Transform>(FindObjectsSortMode.None).Length).Append('\n');
            System.GC.Collect();
            sb.Append("managed MB ").Append((System.GC.GetTotalMemory(false) / 1048576.0).ToString("F1"))
              .Append(" allocated MB ").Append((UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0).ToString("F0"))
              .Append(" process MB ").Append((System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / 1048576.0).ToString("F0")).Append('\n');

            // frames a second from the main camera (an overview of the town): 3 s to settle, then 3 x 10 s
            yield return new WaitForSeconds(3f);
            var frames = new List<float>();
            for (int r = 0; r < 3; r++)
            {
                int n = 0;
                float t0 = Time.realtimeSinceStartup, last = t0;
                while (Time.realtimeSinceStartup - t0 < 10f)
                {
                    yield return null;
                    float now = Time.realtimeSinceStartup;
                    frames.Add((now - last) * 1000f);
                    last = now;
                    n++;
                }
                sb.Append("fps ").Append((n / (Time.realtimeSinceStartup - t0)).ToString("F1")).Append('\n');
            }
            frames.Sort();
            sb.Append("frame median ms ").Append(frames[frames.Count / 2].ToString("F2")).Append(" P95 ms ").Append(frames[(int)(frames.Count * 0.95f)].ToString("F2"))
              .Append(" P99 ms ").Append(frames[(int)(frames.Count * 0.99f)].ToString("F2")).Append(" screen ").Append(Screen.width).Append('x').Append(Screen.height).Append('\n');
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-bb3probe") System.IO.File.WriteAllText(args[i + 1], sb.ToString());
            Application.Quit();
        }
    }
}
