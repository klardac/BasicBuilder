using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.6d: 2.43's generator houses (the 96 of the matrix, L and U shapes, three storeys) converted to 3.0: each looks as
    /// it did (its renderers' bounds, its materials), keeps its openings, stairs and colliders; the conversion is undone and
    /// done again, and the 3.0 building is saved, closed and opened as it was. Written to Logs/convert_matrix.md.
    /// </summary>
    public class PlanConversionMatrixTests
    {
        const string Folder = "Assets/__BBConvertMatrix";
        readonly List<string> backups = new List<string>();

        [OneTimeSetUp]
        public void Install()
        {
            Library.Install(Folder, false);
            HouseOps.LibraryFolder = Folder;
        }

        [OneTimeTearDown]
        public void Remove()
        {
            HouseOps.LibraryFolder = Library.Folder;
            foreach (var path in backups) if (path != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.DeleteAsset(Folder);
        }

        struct Look
        {
            public Bounds bounds;
            public HashSet<Material> mats;
            public int openings, stairs;
            public bool colliders;
        }

        static Look Of(GameObject root)
        {
            var l = new Look { mats = new HashSet<Material>() };
            bool any = false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled || r.GetComponent<MeshFilter>()?.sharedMesh == null) continue;
                if (any) l.bounds.Encapsulate(r.bounds); else { l.bounds = r.bounds; any = true; }
                foreach (var m in r.sharedMaterials) if (m != null) l.mats.Add(m);
            }
            l.colliders = root.GetComponentsInChildren<Collider>(false).Length > 0;
            return l;
        }

        static string Names(IEnumerable<Material> m) => string.Join(", ", m.Select(x => x.name).OrderBy(x => x));

        // converts one house; what differs, in words (none: the same)
        string Convert(Building b, string label, List<string> report, bool undoAndReopen)
        {
            var before = Of(b.gameObject);
            before.openings = b.GetComponentsInChildren<BuilderOpening>(true).Length;
            before.stairs = b.GetComponentsInChildren<BuilderStairs>(true).Length + b.GetComponentsInChildren<BuilderSpiralStairs>(true).Length;
            int parts = b.GetComponentsInChildren<BuilderWall>(true).Length;
            var analysis = PlanConvert.Analyze(b);
            if (!analysis.Supported) return "blocked: " + string.Join("; ", analysis.blockers);
            var d = PlanConvert.Convert(b, out var r);
            backups.Add(r.backup);
            if (d == null) return "not converted: " + string.Join("; ", r.blockers);
            var after = Of(d.gameObject);
            var diff = new List<string>();
            if ((after.bounds.min - before.bounds.min).magnitude > 0.02f || (after.bounds.max - before.bounds.max).magnitude > 0.02f)
                diff.Add($"bounds {before.bounds.min:F2}..{before.bounds.max:F2} became {after.bounds.min:F2}..{after.bounds.max:F2}");
            var lost = before.mats.Where(m => !after.mats.Contains(m)).ToList();
            if (lost.Count > 0) diff.Add("materials gone: " + Names(lost));
            if (d.Plan.openings.Count != before.openings) diff.Add($"{before.openings} openings became {d.Plan.openings.Count}");
            if (d.Plan.stairs.Count != before.stairs) diff.Add($"{before.stairs} stairs became {d.Plan.stairs.Count}");
            foreach (var st in d.Plan.stairs) if (st.toLevel.IsNone && d.Plan.levels.Count > 1) diff.Add("stairs going up to no level");
            if (before.colliders != after.colliders) diff.Add(before.colliders ? "its colliders went" : "colliders came");
            if (!BuildingPlanOps.Validate(d.Plan)) diff.Add("its plan is not valid");
            report.Add($"- {label}: {r.walls} walls, {r.openings} openings, {r.stairs} stairs, {r.roofs} roofs" + (diff.Count > 0 ? " — " + string.Join("; ", diff) : ""));
            if (!undoAndReopen) { Object.DestroyImmediate(d.gameObject); return diff.Count > 0 ? string.Join("; ", diff) : null; }

            // undone: the 2.x building back, whole; done again: the same plan
            string plan = JsonUtility.ToJson(d.Plan);
            var go = d.gameObject;
            Undo.PerformUndo();
            if (go.GetComponent<BuildingData>() != null || go.GetComponent<Building>() == null || go.GetComponentsInChildren<BuilderWall>(true).Length != parts) diff.Add("Undo did not bring the 2.x building back");
            Undo.PerformRedo();
            d = go.GetComponent<BuildingData>();
            if (d == null || JsonUtility.ToJson(d.Plan) != plan) diff.Add("Redo did not make the same plan");
            else
            {
                // saved, closed and opened: the same plan and mesh
                const string path = "Assets/BasicBuilderTests/__ConvertReopen.unity";
                PlanMeshes.Build(d);
                int verts = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                string name = go.name;
                try
                {
                    // the scene saved as a file (the test's own scene left as it is), then opened beside it
                    Assert.IsTrue(EditorSceneManager.SaveScene(go.scene, path, true));
                    var again = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    var d2 = again.GetRootGameObjects().Where(x => x.name == name).Select(x => x.GetComponent<BuildingData>()).Single(x => x != null);
                    PlanMeshes.Build(d2);
                    if (JsonUtility.ToJson(d2.Plan) != plan) diff.Add("opened again, its plan changed");
                    if (d2.GetComponent<MeshFilter>().sharedMesh.vertexCount != verts) diff.Add("opened again, its mesh changed");
                    EditorSceneManager.CloseScene(again, true);
                }
                finally { AssetDatabase.DeleteAsset(path); }
            }
            if (go != null) Object.DestroyImmediate(go);
            return diff.Count > 0 ? string.Join("; ", diff) : null;
        }

        [Test]
        public void The96GeneratorHouses_LAndU_ThreeStoreys_ConvertAsTheyWere_UndoRedo_SavedAndOpened()
        {
            var report = new List<string>();
            var wrong = new List<string>();
            int n = 0;
            void One(Building b, string label, bool deep)
            {
                b.name = label;
                string why;
                try { why = Convert(b, label, report, deep); }
                finally { if (b != null) Object.DestroyImmediate(b.gameObject); }
                if (why != null) wrong.Add($"{label}: {why}");
                n++;
            }
            foreach (var theme in new[] { "Brick", "Modern", "Rustic" })
                foreach (int floors in new[] { 1, 2 })
                    foreach (var (w, dp) in PlanHouseTests.Sizes)
                    {
                        var t = AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{Folder}/Themes/{theme}.asset");
                        var h = HouseOps.Create(new Vector3(1000f, 0f, 0f), w, dp, floors, 0.2f, t, HouseSide.MinusZ);
                        One(h.GetComponent<Building>(), $"{theme} {w}x{dp} {floors} storey(s)", n == 17);
                    }
            foreach (var (shape, outline) in PlanHouseTests.Shapes)
                for (int floors = 1; floors <= 3; floors++)
                {
                    var h = HouseOps.Create(new Vector3(1000f, 0f, 0f), outline, floors, 0.2f, null, HouseSide.MinusZ);
                    One(h.GetComponent<Building>(), $"{shape} {floors} storey(s)", floors == 3);
                }
            var tall = HouseOps.Create(new Vector3(1000f, 0f, 0f), 10f, 8f, 3, 0.2f, null, HouseSide.MinusZ);
            One(tall.GetComponent<Building>(), "rectangle 10x8 3 storeys", true);

            var text = $"# 2.43 to 3.0 conversion matrix\n{n - wrong.Count} of {n} as they were.\n\n" + string.Join("\n", report) + (wrong.Count > 0 ? "\n\n## Different\n" + string.Join("\n", wrong) : "");
            System.IO.File.WriteAllText("Logs/convert_matrix.md", text);
            Assert.IsEmpty(wrong, text);
        }
    }
}
