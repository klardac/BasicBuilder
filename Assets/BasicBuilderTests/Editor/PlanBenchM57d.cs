using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M5.7d (run by name; BB_STRESS_GRD=1 for the GPU Resident Drawer on): a door previewed open in a town of houses with
    /// Interactive doors. Its shut leaf is not drawn (a close-up the same as with its renderer off), an overview frame costs
    /// what it did, and opening and closing the preview takes little. The Scene view's own FPS is for the window (GUI).
    /// </summary>
    [Explicit]
    public class PlanBenchM57d
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m57d-bench.md";
        static string Ms(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        static Color32[] Shot(Vector3 eye, Vector3 at)
        {
            var go = new GameObject("Bench camera");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = eye;
            cam.transform.LookAt(at);
            var rt = new RenderTexture(320, 240, 24);
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(320, 240, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, 320, 240), 0, 0, false);
            RenderTexture.active = null;
            var px = tex.GetPixels32();
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            return px;
        }

        static int Differ(Color32[] a, Color32[] b) => a.Where((c, i) => Mathf.Abs(c.r - b[i].r) + Mathf.Abs(c.g - b[i].g) + Mathf.Abs(c.b - b[i].b) > 12).Count();

        [Test, Timeout(7200000)]
        public void MeasureDoorPreview()
        {
            bool grd = System.Environment.GetEnvironmentVariable("BB_STRESS_GRD") == "1";
            int n = int.TryParse(System.Environment.GetEnvironmentVariable("BB_BENCH_HOUSES"), out int h) ? h : 3000;
            if (grd) StressBench.ResidentDrawer(true);
            var sb = new StringBuilder($"# M5.7d Door preview, GPU Resident Drawer {(grd ? "on" : "off")}\n\n");
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                var o = HouseOptions.Box(11f, 9f, 2);
                o.doors = HouseDoors.Interactive;
                var houses = new List<BuildingData>();
                for (int i = 0; i < n; i++) houses.Add(PlanHouse.Create(new Vector3(i % 60 * 20f, 0f, i / 60 * 20f), o));
                var d = houses[0];
                var door = d.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().First();
                var id = door.GetComponent<BuildingDoorPart>().opening;
                var leaf = door.leaves[0].GetComponent<MeshRenderer>();
                var c = leaf.bounds.center;
                var outward = (c - d.transform.TransformPoint(new Vector3(5.5f, 0f, 4.5f)));
                outward.y = 0f;
                var eye = c + outward.normalized * 3f + Vector3.up * 0.3f;
                var shut = Shot(eye, c);
                PlanDoors.Preview(d, id, true);
                var previewed = Shot(eye, c);
                PlanDoors.Preview(d, id, false);
                leaf.enabled = false;
                var off = Shot(eye, c);
                leaf.enabled = true;
                int hidden = Differ(shut, previewed), sameAsOff = Differ(previewed, off);
                sb.Append($"Close-up of a shut leaf (320 x 240): {hidden} pixels change when it is previewed open (its shut leaf not drawn); {sameAsOff} differ from the leaf's renderer turned off.\n\n");
                Assert.Greater(hidden, 200, "the shut leaf is not drawn");
                Assert.Less(sameAsOff, 20, "as if its renderer were off");

                var centre = new Vector3(30 * 20f, 0f, (n / 60) * 10f);
                float extent = Mathf.Max(600f, n / 60 * 10f);
                double before = PlanBenchA6.Render(centre, extent);
                PlanDoors.Preview(d, id, true);
                double during = PlanBenchA6.Render(centre, extent);
                PlanDoors.Preview(d, id, false);
                double after = PlanBenchA6.Render(centre, extent);
                sb.Append($"Overview of {n} houses (1920 x 1080, offscreen camera, median frame): no preview {Ms(before)} ms, one door previewed open {Ms(during)} ms, after {Ms(after)} ms.\n\n");
                var sw = Stopwatch.StartNew();
                for (int k = 0; k < 200; k++) PlanDoors.Preview(d, id, true);
                double open = sw.Elapsed.TotalMilliseconds / 200;
                sw.Restart();
                for (int k = 0; k < 200; k++) PlanDoors.Preview(d, id, false);
                double close = sw.Elapsed.TotalMilliseconds / 200;
                sb.Append($"Preview Open {Ms(open)} ms, Preview Close {Ms(close)} ms (mean of 200).\n");
            }
            finally
            {
                File.WriteAllText(Out, sb.ToString());
                Debug.Log(sb.ToString());
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (grd) StressBench.ResidentDrawer(false);
            }
        }
    }
}
