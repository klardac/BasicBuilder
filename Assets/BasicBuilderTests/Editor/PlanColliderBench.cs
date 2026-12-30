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
    /// M9.9 A (run by name): how many box colliders 300 varied houses have (as the 3000-house town's), Merge Boxes off and on,
    /// and one house's boxes listed by what they are on, to BB_BENCH_OUT.
    /// </summary>
    [Explicit]
    public class PlanColliderBench
    {
        static string Out => System.Environment.GetEnvironmentVariable("BB_BENCH_OUT") ?? "Temp/m99-colliders.md";

        [Test, Timeout(3600000)]
        public void BoxesOf300VariedHouses_MergeOffAndOn()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var theme = AssetDatabase.FindAssets("t:BuildingTheme").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<BuildingTheme>).FirstOrDefault();
            var houses = new System.Collections.Generic.List<BuildingData>();
            for (int i = 0; i < 300; i++)
            {
                var d = PlanHouse.Create(new Vector3(i % 18 * 18f, 0f, i / 18 * 16f), HouseOptions.Box(8f + i % 7, 7f + i % 5, 1 + i / 7 % 2, theme, HouseSide.MinusZ, i), "House " + i);
                d.Plan.mergeColliders = false; // as before M9.9 (new buildings merge now)
                PlanMeshes.Build(d);
                houses.Add(d);
            }
            int Boxes() => houses.Sum(h => h.GetComponentsInChildren<BoxCollider>(true).Length);
            int Others() => houses.Sum(h => h.GetComponentsInChildren<Collider>(true).Length) - Boxes();
            var sb = new StringBuilder("# M9.9 A: box colliders of 300 varied houses\n\n");
            int off = Boxes(), offOther = Others();
            sb.Append($"- Merge Boxes off: {off} boxes ({off / 300.0:0.0} a house), {offOther} other colliders\n");
            // one house's boxes, by group, sorted by size
            var h0 = houses[7];
            sb.Append($"\n{h0.name} ({h0.Plan.walls.Count} walls, {h0.Plan.openings.Count} openings, {h0.Plan.floors.Count} floors, {h0.Plan.railings.Count} railings, {h0.Plan.columns?.Count ?? 0} columns): {h0.GetComponentsInChildren<BoxCollider>(true).Length} boxes\n\n```\n");
            foreach (var b in h0.GetComponentsInChildren<BoxCollider>(true).OrderBy(b => b.transform.name).ThenBy(b => b.center.y).ThenBy(b => b.center.x))
                sb.Append($"{b.transform.name,-12} c {b.center.x,7:0.00} {b.center.y,6:0.00} {b.center.z,7:0.00}  s {b.size.x,6:0.00} {b.size.y,5:0.00} {b.size.z,6:0.00}\n");
            sb.Append("```\n");
            foreach (var d in houses) { d.Plan.mergeColliders = true; d.Changed(); PlanMeshes.Build(d); }
            int on = Boxes();
            sb.Append($"\n- Merge Boxes on: {on} boxes ({on / 300.0:0.0} a house), {Others()} other colliders\n");
            sb.Append($"\n{h0.name} merged: {h0.GetComponentsInChildren<BoxCollider>(true).Length} boxes\n\n```\n");
            foreach (var b in h0.GetComponentsInChildren<BoxCollider>(true).OrderBy(b => b.transform.name).ThenBy(b => b.center.y).ThenBy(b => b.center.x))
                sb.Append($"{b.transform.name,-12} c {b.center.x,7:0.00} {b.center.y,6:0.00} {b.center.z,7:0.00}  s {b.size.x,6:0.00} {b.size.y,5:0.00} {b.size.z,6:0.00}\n");
            sb.Append("```\n");
            File.WriteAllText(Out, sb.ToString());
            Debug.Log(sb.ToString());
        }
    }
}
