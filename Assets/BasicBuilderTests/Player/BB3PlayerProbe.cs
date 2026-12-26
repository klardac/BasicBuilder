using System.Collections;
using System.Text;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// For the A4.4 player build check only (in this test project, never in the package): in a built player, writes what
    /// the scene's 3.0 buildings have (meshes, colliders, anchors and their parts) to the file after "-bb3probe", then quits.
    /// </summary>
    public sealed class BB3PlayerProbe : MonoBehaviour
    {
        [Tooltip("A ray from here, along the probe's forward, is cast and its hit written.")] public float reach = 30f;

        IEnumerator Start()
        {
            yield return null;
            var sb = new StringBuilder();
            foreach (var d in FindObjectsByType<BuildingData>(FindObjectsSortMode.InstanceID))
            {
                var mf = d.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                sb.Append("building ").Append(d.name).Append(" usable ").Append(d.Usable)
                  .Append(" vertices ").Append(mesh != null ? mesh.vertexCount : -1)
                  .Append(" submeshes ").Append(mesh != null ? mesh.subMeshCount : -1)
                  .Append(" colliders ").Append(d.GetComponentsInChildren<Collider>().Length).Append('\n');
            }
            foreach (var a in FindObjectsByType<BuildingAnchor>(FindObjectsSortMode.InstanceID))
                sb.Append("anchor ").Append(a.name).Append(" lost ").Append(a.Lost).Append(" at ").Append(a.transform.position.ToString("F3")).Append('\n');
            bool hit = Physics.Raycast(transform.position, transform.forward, out var h, reach);
            sb.Append("ray ").Append(hit ? h.point.ToString("F3") + " " + h.collider.name : "none").Append('\n');
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-bb3probe") System.IO.File.WriteAllText(args[i + 1], sb.ToString());
            Application.Quit();
        }
    }
}
