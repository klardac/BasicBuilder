using System.Collections.Generic;
using System.Text.RegularExpressions;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.9e: plans (and backups) saved before M7.9's fields read with the defaults that keep them as they were.</summary>
    public class PlanCompatTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown() { foreach (var g in made) if (g != null) Object.DestroyImmediate(g); made.Clear(); }

        [Test]
        public void APlanWithoutM79Fields_ReadsAsBefore_AndMakesTheSameMesh()
        {
            var d = PlanStairsTests.House(made, 8000f, 10f, 6f, 2);
            Assert.IsTrue(PlanFields.Commit(d, "Parts", q =>
            {
                var w = q.walls[0];
                var win = BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 3f, 1.2f, 1.2f, 0.9f, OpeningKind.Window);
                var arr = BuildingPlanOps.AddArray(q, new[] { win }, 3, new Vector3(2f, 0f, 0f));
                BuildingPlanOps.AddCutter(q, q.levels[0].id, new PlanCutter { position = new Vector3(5f, 1.5f, 3f), size = Vector3.one });
            }));
            PlanMeshes.Build(d);
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            // what a plan saved before M7.9 holds: none of its fields
            string json = JsonUtility.ToJson(d.Plan);
            foreach (var f in new[] { "path", "fitByCount", "spacing", "startMargin", "endMargin", "alongPath", "toLevel", "heightMode", "style" })
                Assert.IsTrue(json.Contains("\"" + f), f + " is in the plan now");
            string old = json;
            old = Regex.Replace(old, ",\"(path|fitByCount|spacing|startMargin|endMargin|alongPath|heightMode)\":(\\[[^\\]]*\\]|[^,}\\]]+)", "");
            old = Regex.Replace(old, ",\"toLevel\":\\{[^}]*\\}", "");
            old = Regex.Replace(old, ",\"style\":\\{[^}]*\\}", "");
            foreach (var f in new[] { "\"toLevel\"", "\"heightMode\"", "\"fitByCount\"", "\"style\":{" }) // a model's own style is an old field
            {
                int at = old.IndexOf(f);
                Assert.Less(at, 0, f + " left: " + (at < 0 ? "" : old.Substring(Mathf.Max(0, at - 40), Mathf.Min(120, old.Length - Mathf.Max(0, at - 40)))));
            }
            var p = JsonUtility.FromJson<BuildingPlan>(old);
            BuildingPlanOps.Upgrade(p);
            Assert.IsTrue(BuildingPlanOps.Validate(p));
            Assert.IsTrue(p.cutters[0].toLevel.IsNone, "its own level only");
            Assert.AreEqual(CutterHeight.Manual, p.cutters[0].heightMode);
            Assert.AreEqual(ArrayType.Linear, p.arrays[0].type);
            Assert.IsTrue(p.arrays[0].fitByCount, "the default a Fill Wall keeps the count with");
            Assert.IsNull(p.walls[0].style);
            Assert.IsNull(p.openings[0].style);
            d.SetPlan(p);
            PlanMeshes.Build(d);
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount, "the same building");
        }
    }
}
