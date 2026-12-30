using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.Tests
{
    public static partial class StressBench
    {
        /// <summary>
        /// M9.6 (BB_STRESS_LODSWITCH=1, with LOD on): how the LOD behaves when it switches. Back and forth across LOD1's
        /// threshold on one house, a sudden zoom from the overview onto it, a teleport to the far corner at eye height (each:
        /// the frames for 3 s after, and how long till every LOD1 asked for is made), a second Scene View and a Game View
        /// camera drawing too, and a far building selected (how long till the next frame, drawn at LOD0).
        /// </summary>
        static IEnumerator LodSwitch(SceneView view, List<GameObject> buildings, Bounds all, StringBuilder notes)
        {
            var turn = Quaternion.Euler(35f, 30f, 0f);
            var centre = buildings.OrderBy(b => (b.transform.position - all.center).sqrMagnitude).First();
            var cb = centre.GetComponent<MeshRenderer>().bounds;
            var far = buildings.OrderByDescending(b => (b.transform.position - all.center).sqrMagnitude).First();
            var cam = view.camera;
            // where the house's screen height is LOD1's threshold (as LODGroup sees it: its bounds' size over the distance)
            float k = 1f / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * QualitySettings.lodBias;
            float at = cb.size.magnitude * k / PlanLod.Lod1;
            notes.AppendLine($"- M9.6 LOD switches (LOD1 at {PlanLod.Lod1:0.###}, LOD2 at {PlanLod.Lod2:0.###}; the centre house's LOD1 threshold at {at:0} m):");

            IEnumerator Frames(string what, Action<float> move, float seconds, bool waitForLod)
            {
                var frames = new List<double>();
                var sw = Stopwatch.StartNew();
                double last = 0, made = -1;
                while (sw.Elapsed.TotalSeconds < seconds)
                {
                    move?.Invoke((float)sw.Elapsed.TotalSeconds);
                    view.Repaint();
                    yield return null;
                    double now = sw.Elapsed.TotalMilliseconds;
                    frames.Add(now - last); last = now;
                    if (waitForLod && made < 0 && sw.Elapsed.TotalSeconds > 0.15 && PlanLod.Waiting == 0) made = now;
                }
                frames.Sort();
                notes.AppendLine($"  - {what}: {frames.Count} frames, median {Percentile(frames, 0.5):0.0} ms, P95 {Percentile(frames, 0.95):0.0}, P99 {Percentile(frames, 0.99):0.0}, max {frames[frames.Count - 1]:0.0}" +
                                 (waitForLod ? made >= 0 ? $"; every LOD1 asked for made {made:0} ms after" : "; LOD1 still being made at the end" : "") + $" ({PlanLod.Stats().ones} LOD1 meshes).");
            }

            // steady at the threshold, then back and forth across it (10% either side, 4 times a second)
            view.LookAt(cb.center, turn, 1f, false, true);
            void Put(float distance) { view.pivot = cb.center; view.rotation = turn; view.size = distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad); }
            Put(at * 1.1f);
            var it = Frames("steady just past it", null, 3f, false);
            while (it.MoveNext()) yield return null;
            it = Frames("back and forth across it", t => Put(at * ((int)(t * 4f) % 2 == 0 ? 0.9f : 1.1f)), 6f, false);
            while (it.MoveNext()) yield return null;

            // a sudden zoom from the overview onto the centre house, and a teleport to the far corner at eye height, with no
            // LOD1 made yet (all let go: made on demand, as after an open)
            float cap = PlanLod.CapMB;
            PlanLod.CapMB = 0f;
            PlanLod.Flush();
            PlanLod.CapMB = cap;
            notes.AppendLine($"  - (every LOD1 let go: {PlanLod.Stats().ones} left)");
            view.LookAt(all.center, turn, all.extents.magnitude, false, true);
            for (int i = 0; i < 30; i++) { view.Repaint(); yield return null; }
            it = Frames("sudden zoom, overview to 20 m", t => { if (t < 0.01f) view.LookAt(cb.center, turn, 20f, false, true); }, 3f, true);
            while (it.MoveNext()) yield return null;
            var fb = far.GetComponent<MeshRenderer>().bounds;
            view.LookAt(new Vector3(fb.center.x, 1.7f, fb.min.z - 6f), Quaternion.LookRotation((all.center - fb.center).WithY(0f)), 0.5f, false, true);
            it = Frames("teleport to the far corner, eye height", null, 3f, true);
            while (it.MoveNext()) yield return null;

            // a second Scene View (on the district) and a Game View camera (street) drawing every frame too
            var second = ScriptableObject.CreateInstance<SceneView>();
            second.Show();
            second.LookAt(all.center, turn, 150f, false, true);
            var go = new GameObject("LOD switch camera") { hideFlags = HideFlags.HideAndDontSave };
            var game = go.AddComponent<Camera>();
            game.enabled = false;
            game.transform.SetPositionAndRotation(new Vector3(all.min.x, 1.7f, cb.max.z + 2f), Quaternion.LookRotation(Vector3.right));
            var rt = new RenderTexture(1280, 720, 24) { hideFlags = HideFlags.HideAndDontSave };
            game.targetTexture = rt;
            var gameMs = new List<double>();
            view.LookAt(cb.center, turn, 60f, false, true);
            it = Frames("three cameras (this view at 60 m, a second Scene View on the district, a 1280 x 720 Game camera in the street)", _ =>
            {
                second.Repaint();
                var g = Stopwatch.StartNew();
                game.Render();
                gameMs.Add(g.Elapsed.TotalMilliseconds);
            }, 5f, true);
            while (it.MoveNext()) yield return null;
            gameMs.Sort();
            notes.AppendLine($"    the Game camera's own render: median {Percentile(gameMs, 0.5):0.0} ms, max {gameMs[gameMs.Count - 1]:0.0}.");
            second.Close();
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(rt);

            // a far building selected from the overview: LOD0 by the next frame
            view.LookAt(all.center, turn, all.extents.magnitude, false, true);
            for (int i = 0; i < 30; i++) { view.Repaint(); yield return null; }
            var s = Stopwatch.StartNew();
            Selection.activeGameObject = far;
            view.Repaint();
            yield return null;
            notes.AppendLine($"  - a far building selected from the overview: the next frame drawn {s.Elapsed.TotalMilliseconds:0.0} ms after (it is forced to LOD0 when the selection changes).");
            Selection.activeObject = null;
            yield return null;
        }

        static Vector3 WithY(this Vector3 v, float y) => new Vector3(v.x, y, v.z);
    }
}
