using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M9.3 (run by name, minutes): Play Mode, and a Windows player built and run (a window, a development build), of a scene
    /// with an editable 3.0 house (an Interactive and a Glass door), its baked copy, an editor-only object and 3000 generated
    /// houses; the probe's report written to BB_BENCH_OUT.
    /// </summary>
    [Explicit]
    public class PlanPlayerM93
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m93-player.md";
        static readonly Vector3 At = new Vector3(-60f, 0f, -40f);

        static Vector3 W(BuildingData d, float x, float z) => d.transform.TransformPoint(new Vector3(x, 0f, z));

        // a room 8 x 4 m with an Interactive door at 2 m and an Interactive glass door at 6 m on its first side (facing -z)
        static BuildingData DoorHouse()
        {
            var go = new GameObject("Editable");
            go.transform.position = At;
            var d = go.AddComponent<BuildingData>();
            Selection.activeGameObject = go;
            BuilderContext.Refresh();
            Undo.IncrementCurrentGroup();
            DirectEdit.ClearSelection();
            Assert.IsFalse(PlanDraw.Room(DrawTarget.Current(), W(d, 0f, 0f), W(d, 8f, 4f), 0.2f, null, null, false).IsNone, PlanDraw.Refusal);
            PartId Door(float along, OpeningModelStyle style)
            {
                var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = along, up = 1f };
                return PlanOpeningPlace.Place(h, OpeningKind.Door, along, 0.9f, 2.1f, 0f, o =>
                {
                    o.fill = OpeningFill.Generated;
                    o.model = PlanOpeningModel.For(OpeningKind.Door);
                    o.model.style = style;
                    o.model.doorMode = DoorMode.Interactive;
                    return o;
                });
            }
            Assert.IsFalse(Door(2f, OpeningModelStyle.Door).IsNone, PlanDraw.Refusal);
            Assert.IsFalse(Door(6f, OpeningModelStyle.GlassDoor).IsNone, PlanDraw.Refusal);
            d.Plan.colliders = PartCollider.Simple;
            PlanMeshes.Build(d);
            return d;
        }

        [UnityTest]
        public IEnumerator PlayMode_TheDoorsOpen_AndLetABodyThrough()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            DoorHouse();
            yield return new EnterPlayMode();
            var d = Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None).Single();
            var doors = d.GetComponentsInChildren<BuilderDoor>();
            Assert.AreEqual(2, doors.Length, "both doors are objects of their own in Play Mode");
            bool Through(float x)
            {
                Vector3 from = W(d, x, -2f) + Vector3.up * 0.4f, to = W(d, x, 2f) + Vector3.up * 0.4f;
                return !Physics.CapsuleCast(from, from + Vector3.up * 1.2f, 0.25f, (to - from).normalized, (to - from).magnitude);
            }
            Assert.IsFalse(Through(2f), "shut door: in the way");
            Assert.IsFalse(Through(6f), "shut glass door: in the way");
            foreach (var door in doors) door.Open();
            float until = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < until) yield return null;
            Physics.SyncTransforms();
            foreach (var door in doors) { Assert.IsTrue(door.IsOpen); Assert.AreEqual(door.openAngle, Mathf.Abs(door.Angle), 1f, "turned by Play Mode's own Update"); }
            Assert.IsTrue(Through(2f), "open door: through");
            Assert.IsTrue(Through(6f), "open glass door: through");
            File.WriteAllText(Out.Replace(".md", "-playmode.md"), "# M9.3 Play Mode\n\nAn editable 3.0 room with an Interactive door and an Interactive glass door: both shut in the way, both opened by their BuilderDoor's Update in 1.5 s, a 0.5 m capsule then through each.\n");
            yield return new ExitPlayMode();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static readonly FurnitureType[] Kinds =
        {
            FurnitureType.Sofa, FurnitureType.CoffeeTable, FurnitureType.Armchair, FurnitureType.TvUnit, FurnitureType.Bookcase, FurnitureType.DoubleBed,
            FurnitureType.Wardrobe, FurnitureType.Nightstand, FurnitureType.Desk, FurnitureType.OfficeChair, FurnitureType.Table, FurnitureType.Chair,
        };

        // four pieces a room, near its corners, without Undo (the plan as data); grow: their models' sizes scaled (new models)
        internal static void Furnish(BuildingData d, int seed, float grow = 1f)
        {
            var p = d.Plan;
            int k = seed;
            foreach (var r in p.rooms)
            {
                var lo = new Vector2(float.MaxValue, float.MaxValue); var hi = -lo;
                foreach (var c in PlanGeometry.RoomOutline(p, r)) { lo = Vector2.Min(lo, c.position); hi = Vector2.Max(hi, c.position); }
                for (int j = 0; j < 4; j++)
                {
                    var t = Kinds[k++ % Kinds.Length];
                    var at = new Vector2(Mathf.Lerp(lo.x + 0.9f, hi.x - 0.9f, j % 2), Mathf.Lerp(lo.y + 0.9f, hi.y - 0.9f, j / 2));
                    var id = BuildingPlanOps.AddFurniture(p, r.level, at, new PlanFurnitureModel { type = t, size = FurnitureMesher.DefaultSize(t) * grow, style = (seed + j) % FurnitureMesher.Styles, seed = seed % 7 }, FurnitureAnchor.Floor, FurnitureMesher.MountHeight(t));
                    BuildingPlanOps.Furniture(p, id).room = r.id;
                }
            }
            d.Changed();
        }

        [Test, Timeout(7200000)]
        public void APlayer_OfABakedAndAnEditableHouse_And3000More()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            const string folder = "Assets/__BBM93";
            var d = DoorHouse();
            var baked = PlanBake.Bake(d, folder, BakeMode.Copy);
            Assert.IsNotNull(baked);
            baked.transform.position = At + new Vector3(15f, 0f, 0f);
            new GameObject("EditorOnlyThing") { tag = "EditorOnly" };
            var theme = AssetDatabase.FindAssets("t:BuildingTheme").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<BuildingTheme>).FirstOrDefault();
            const int n = 3000;
            int side = Mathf.CeilToInt(Mathf.Sqrt(n));
            // M9.4f: BB_PLAYER_VARIED=1 gives each house its own size and seed (as StressBench's varied town)
            bool varied = System.Environment.GetEnvironmentVariable("BB_PLAYER_VARIED") == "1";
            // M9.8: BB_PLAYER_FURNISHED=1 furnishes each room (four pieces, the styles and models varied) and bakes every house in
            // place with its furniture (a player has no editor to draw it); =bare bakes them the same with none, to compare
            string furnished = System.Environment.GetEnvironmentVariable("BB_PLAYER_FURNISHED");
            var houses = new List<BuildingData>();
            for (int i = 0; i < n; i++)
            {
                var o = varied ? HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, theme, HouseSide.MinusZ, i) : HouseOptions.Box(11f, 9f, 2, theme, HouseSide.MinusZ);
                var h = PlanHouse.Create(new Vector3(i % side * 18f, 0f, i / side * 16f), o, "House " + i);
                if (furnished == "1") Furnish(h, i);
                PlanMeshes.Build(h);
                houses.Add(h);
            }
            string bakeNote = "";
            if (furnished == "1" || furnished == "bare")
            {
                var bw = Stopwatch.StartNew();
                int pieces = houses.Sum(h => h.Plan.furniture?.Count ?? 0);
                var bakedAll = PlanBake.Bake(houses, BakeMode.InPlace, new BakeOptions { uv2 = BakeUv2.Disabled, generateLods = true, includeFurniture = furnished == "1" }, folder, false);
                Assert.AreEqual(n, bakedAll.Count, "every house baked");
                bakeNote = $" Baked in place ({(furnished == "1" ? $"with {pieces} pieces of furniture" : "no furniture")}, Generate LODs) in {bw.Elapsed.TotalSeconds:0} s.";
            }
            var centre = new Vector3(side * 9f, 0f, side * 8f);
            var cam = Camera.main;
            cam.farClipPlane = 5000f;
            var turn = Quaternion.Euler(35f, 30f, 0f);
            cam.transform.SetPositionAndRotation(centre - turn * Vector3.forward * (side * 18f * 0.9f), turn);

            var probe = new GameObject("Probe").AddComponent<BB3PlayerProbeM93>();
            foreach (var dx in new[] { 0f, 15f })
                foreach (var x in new[] { 2f, 6f })
                {
                    probe.ways.Add(W(d, x, -2f) + new Vector3(dx, 0.4f, 0f));
                    probe.ways.Add(W(d, x, 2f) + new Vector3(dx, 0.4f, 0f));
                }
            probe.insides.Add(W(d, 4f, 2f) + Vector3.up);
            probe.insides.Add(W(d, 4f, 2f) + new Vector3(15f, 1f, 0f));
            probe.insides.Add(new Vector3(0f, 1f, 0f)); // in the first generated house

            string path = "Assets/PlanPlayerM93.unity";
            Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
            try
            {
                string exe = Path.GetFullPath("Temp/BB3PlayerM93/BB3.exe");
                var sw = Stopwatch.StartNew();
                var report = BuildPipeline.BuildPlayer(new[] { path }, exe, BuildTarget.StandaloneWindows64, BuildOptions.Development);
                Assert.AreEqual(UnityEditor.Build.Reporting.BuildResult.Succeeded, report.summary.result, "the build");
                double build = sw.Elapsed.TotalSeconds;
                string output = Path.GetFullPath("Temp/BB3PlayerM93/probe.txt");
                File.Delete(output);
                var run = Process.Start(new ProcessStartInfo(exe, $"-screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -logFile \"{Path.GetFullPath("Temp/BB3PlayerM93/player.log")}\" -bb3probe \"{output}\"") { UseShellExecute = false });
                Assert.IsTrue(run.WaitForExit(600000), "the player ran and quit");
                string said = File.ReadAllText(output);
                long size = new DirectoryInfo(Path.GetDirectoryName(exe)).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                File.WriteAllText(Out, $"# M9.3 Windows player (development build)\n\nBuild {build:0} s, {size / 1048576.0:0} MB.{bakeNote} The scene: an editable 3.0 room (Interactive door at 2 m, Interactive glass door at 6 m), its Bake As Copy 15 m to the east, an object tagged EditorOnly, {n} generated 3.0 houses ({(varied ? "varied: 8-14 x 7-11 m, 1-2 storeys, each its own seed" : "11 x 9 m, 2 storeys")}) seen whole from the main camera at 1920 x 1080. Ways 0-1: the editable house's doors; 2-3: the baked one's.\n\n```\n{said}```\n");
                Debug.Log("Player probe:\n" + said);
                if (bakeNote.Length == 0) StringAssert.Contains($"buildings {n + 1} usable {n + 1}", said);
                StringAssert.Contains("baked True", said);
                StringAssert.Contains("editor only gone True", said);
                StringAssert.DoesNotContain("open through False", said);
                StringAssert.DoesNotContain("shut through True", said);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.DeleteAsset(folder);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
