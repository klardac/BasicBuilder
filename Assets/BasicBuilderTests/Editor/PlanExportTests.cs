using System.Collections.Generic;
using System.IO;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M8.3: 3.0 buildings to OBJ / MTL: whole (roofs hidden for editing too), doors where they are, materials and UVs, the scene unchanged.</summary>
    public class PlanExportTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        string dir;

        [SetUp] public void SetUp() { dir = Path.Combine(Path.GetTempPath(), "BB3Export_" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); }

        [TearDown]
        public void TearDown()
        {
            PlanMeshes.HideRoofs = false;
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }

        BuildingData House(float x)
        {
            var d = DirectEdit.CreateSample();
            made.Add(d.gameObject);
            d.transform.position = new Vector3(x, 0f, 0f);
            PlanEdits.Edit(d, "Roof", p => !BuildingPlanOps.AddRoofOn(p, p.walls[0].id).IsNone);
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1.2f, up = 1f };
            PlanOpeningPlace.Place(h, OpeningKind.Door, 1.2f, 0.9f, 2.1f, 0f, o =>
            {
                o.fill = OpeningFill.Generated;
                o.model = PlanOpeningModel.For(OpeningKind.Door);
                o.model.doorMode = DoorMode.Interactive;
                return o;
            });
            PlanMeshes.Build(d);
            return d;
        }

        static List<Vector3> Vertices(string obj) => File.ReadAllLines(obj).Where(l => l.StartsWith("v ")).Select(l =>
        {
            var p = l.Split(' ');
            float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            return new Vector3(-F(p[1]), F(p[2]), F(p[3]));
        }).ToList();

        [Test]
        public void TwoBuildings_ExportWhole_TheirDoorsWhereTheyAre_TheSceneUnchanged()
        {
            var a = House(9000f);
            var b = House(9040f);
            string plan = JsonUtility.ToJson(a.Plan);
            PlanMeshes.HideRoofs = true;
            PlanMeshes.Build(a); PlanMeshes.Build(b);
            int hidden = a.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            int objects = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Length; // as shown, roofs hidden
            string path = Path.Combine(dir, "Town.obj");
            int n = ExportOps.WriteObj(path, new[] { a.gameObject, b.gameObject });
            Assert.GreaterOrEqual(n, 4, "two buildings and their doors' leaves");
            var v = Vertices(path);
            PlanMeshes.HideRoofs = false;
            PlanMeshes.Build(a);
            int whole = a.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            Assert.Greater(whole, hidden, "Assume: the roof has vertices");
            Assert.GreaterOrEqual(v.Count, 2 * whole, "the roofs in, hidden for editing or not");
            // each door's leaf at its door, in its building
            var leafA = a.transform.Find(PlanDoors.Holder).GetComponentInChildren<MeshFilter>();
            var at = leafA.transform.TransformPoint(leafA.sharedMesh.vertices[0]);
            Assert.IsTrue(v.Any(q => (q - at).sqrMagnitude < 1e-4f), "the leaf where it is");
            Assert.IsTrue(v.All(q => q.x > 8980f && q.x < 9070f), "nothing elsewhere");
            // materials and UVs
            string text = File.ReadAllText(path);
            StringAssert.Contains("vt ", text);
            StringAssert.Contains("usemtl ", text);
            Assert.IsTrue(File.Exists(Path.Combine(dir, "Town.mtl")));
            // the scene as it was
            Assert.AreEqual(plan, JsonUtility.ToJson(a.Plan));
            PlanMeshes.HideRoofs = true;
            PlanMeshes.Build(a);
            Assert.AreEqual(objects, Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Length, "no object made or lost");
        }

        [Test]
        public void ARoofHiddenForEditing_IsStillHiddenAfterAnExport()
        {
            var a = House(9080f);
            PlanMeshes.HideRoofs = true;
            PlanMeshes.Build(a);
            int hidden = a.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            ExportOps.WriteObj(Path.Combine(dir, "One.obj"), new[] { a.gameObject });
            Assert.IsTrue(PlanMeshes.HideRoofs);
            Assert.AreEqual(hidden, a.GetComponent<MeshFilter>().sharedMesh.vertexCount, "shown as it was");
        }
    }
}
