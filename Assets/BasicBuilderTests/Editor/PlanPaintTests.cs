using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M6.1, M6.2, M6.4: which material a 3.0 face shows, painting it, and that only materials changed makes no mesh.</summary>
    public class PlanPaintTests
    {
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() { Selection.objects = new Object[0]; DirectEdit.ClearSelection(); }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        Material Mat(string name)
        {
            var m = new Material(BuilderSystem.DefaultMaterial(null)) { name = name };
            made.Add(m);
            return m;
        }

        BuildingTheme Theme(string name)
        {
            var t = ScriptableObject.CreateInstance<BuildingTheme>();
            t.name = name;
            t.wallOutside = Mat(name + " Outside");
            t.wallInside = Mat(name + " Inside");
            t.floor = Mat(name + " Floor");
            made.Add(t);
            return t;
        }

        // an 8 x 4 m room, its first side along z = 0 (facing out to -z), with a theme
        BuildingData Room(float x, BuildingTheme theme)
        {
            var go = new GameObject("Paint Test");
            go.transform.position = new Vector3(x, 0f, 0f);
            var d = go.AddComponent<BuildingData>();
            made.Add(go);
            Selection.activeGameObject = go;
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
            PlanDraw.Room(DrawTarget.Current(), go.transform.TransformPoint(Vector3.zero), go.transform.TransformPoint(new Vector3(8f, 0f, 4f)), 0.2f, null, null, false);
            Assert.IsTrue(PlanFields.Commit(d, "Theme", q => q.theme = theme));
            PlanMeshes.Build(d);
            Undo.IncrementCurrentGroup();
            return d;
        }

        static PaintHit At(BuildingData d, Vector3 from, Vector3 dir)
        {
            Assert.IsTrue(PlanPaint.Hit(d, new Ray(d.transform.TransformPoint(from), dir), out var h), $"a face from {from}");
            return h;
        }

        // the first side from outside and inside, another side from outside
        static PaintHit Out1(BuildingData d) => At(d, new Vector3(2f, 1f, -3f), Vector3.forward);
        static PaintHit In1(BuildingData d) => At(d, new Vector3(2f, 1f, 2f), Vector3.back);
        static PaintHit Out2(BuildingData d) => At(d, new Vector3(11f, 1f, 2f), Vector3.left);

        [Test]
        public void AFace_ShowsItsOwn_ThenItsParts_ThenTheTheme_AndANewThemeKeepsWhatTheUserChose()
        {
            var a = Theme("A");
            var d = Room(0f, a);
            Assert.AreSame(a.wallOutside, PlanPaint.Shown(d.Plan, Out1(d)), "the theme's outside");
            Assert.AreSame(a.wallInside, PlanPaint.Shown(d.Plan, In1(d)), "the theme's inside");
            var own = Mat("Own");
            int outer = Out1(d).index;
            bool front = PlanPaint.FrontLooksOut(d.Plan.walls[outer]).Value;
            Assert.IsTrue(PlanFields.Commit(d, "Own", q => { if (front) q.walls[outer].frontMaterial = own; else q.walls[outer].backMaterial = own; }));
            PlanMeshes.Build(d);
            Assert.AreSame(own, PlanPaint.Shown(d.Plan, Out1(d)), "the part's own over the theme");
            var face = Mat("Face");
            Assert.IsTrue(PlanPaint.Paint(Out1(d), face, PaintScope.Face));
            Assert.AreSame(face, PlanPaint.Shown(d.Plan, Out1(d)), "a face's own over the part's");
            Assert.AreSame(own, PlanPaint.Shown(d.Plan, Out2(d)), "the other sides keep the part's");
            // another theme: what the user chose stays
            var b = Theme("B");
            Assert.IsTrue(PlanFields.Commit(d, "Theme", q => q.theme = b));
            PlanMeshes.Build(d);
            Assert.AreSame(face, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.AreSame(own, PlanPaint.Shown(d.Plan, Out2(d)));
            Assert.AreSame(b.wallInside, PlanPaint.Shown(d.Plan, In1(d)), "the rest follows the theme");
            // Reset Override: the theme again
            Assert.IsTrue(PlanPaint.Overridden(d.Plan, PartKind.Wall, outer));
            Assert.IsTrue(PlanFields.Commit(d, "Reset Override", q => PlanPaint.ResetOverrides(q, PartKind.Wall, outer)));
            PlanMeshes.Build(d);
            Assert.IsFalse(PlanPaint.Overridden(d.Plan, PartKind.Wall, outer));
            Assert.AreSame(b.wallOutside, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.AreSame(b.wallOutside, PlanPaint.Shown(d.Plan, Out2(d)));
        }

        [Test]
        public void Painting_AFace_APart_TheSameMaterial_TheOutsideOrInsideWalls_EachOneUndoStep()
        {
            var a = Theme("A");
            var d = Room(100f, a);
            var red = Mat("Red");
            // a face: one side of one edge
            Assert.IsTrue(PlanPaint.Paint(Out1(d), red, PaintScope.Face));
            Assert.AreSame(red, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.AreSame(a.wallOutside, PlanPaint.Shown(d.Plan, Out2(d)));
            Assert.AreSame(a.wallInside, PlanPaint.Shown(d.Plan, In1(d)));
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreSame(a.wallOutside, PlanPaint.Shown(d.Plan, Out1(d)), "one Undo step");
            // the same material: every face showing it
            Assert.IsTrue(PlanPaint.Paint(Out1(d), red, PaintScope.SameMaterial));
            Assert.AreSame(red, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.AreSame(red, PlanPaint.Shown(d.Plan, Out2(d)));
            Assert.AreSame(a.wallInside, PlanPaint.Shown(d.Plan, In1(d)));
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            // inside walls, then outside ones
            var blue = Mat("Blue");
            Assert.IsTrue(PlanPaint.Paint(Out1(d), blue, PaintScope.InsideWalls));
            Assert.AreSame(blue, PlanPaint.Shown(d.Plan, In1(d)));
            Assert.AreSame(a.wallOutside, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.IsTrue(PlanPaint.Paint(Out1(d), red, PaintScope.OutsideWalls));
            Assert.AreSame(red, PlanPaint.Shown(d.Plan, Out2(d)));
            Assert.AreSame(blue, PlanPaint.Shown(d.Plan, In1(d)));
            // the whole part
            var green = Mat("Green");
            Assert.IsTrue(PlanPaint.Paint(Out1(d), green, PaintScope.Part));
            Assert.AreSame(green, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.AreSame(green, PlanPaint.Shown(d.Plan, In1(d)));
            // a stroke over two faces: one Undo step
            Undo.IncrementCurrentGroup();
            int stroke = Undo.GetCurrentGroup();
            PlanPaint.Paint(Out1(d), red, PaintScope.Face);
            PlanPaint.Paint(Out2(d), red, PaintScope.Face);
            Undo.CollapseUndoOperations(stroke);
            Assert.AreSame(red, PlanPaint.Shown(d.Plan, Out2(d)));
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.AreSame(green, PlanPaint.Shown(d.Plan, Out1(d)));
            Assert.AreSame(green, PlanPaint.Shown(d.Plan, Out2(d)));
            // the eyedropper: what the face shows
            Assert.AreSame(green, PlanPaint.Shown(d.Plan, Out1(d)));
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void OnlyMaterialsChanged_MakesNoMesh_AndAHundredBuildingsOfOtherMaterialsShareOne()
        {
            var a = Theme("A");
            var d = Room(200f, a);
            var mesh = d.GetComponent<MeshFilter>().sharedMesh;
            int made0 = PlanMeshes.GeometryMade;
            var red = Mat("Red");
            Assert.IsTrue(PlanPaint.Paint(Out1(d), red, PaintScope.SameMaterial));
            Assert.AreEqual(made0, PlanMeshes.GeometryMade, "no part meshed again");
            Assert.AreSame(mesh, d.GetComponent<MeshFilter>().sharedMesh, "the same mesh, other materials");
            Assert.Contains(red, d.GetComponent<MeshRenderer>().sharedMaterials);

            var meshes = new HashSet<Mesh>();
            for (int i = 0; i < 100; i++)
            {
                var b = Room(300f + i * 12f, a);
                var own = Mat("Own " + i);
                Assert.IsTrue(PlanPaint.Paint(Out1(b), own, PaintScope.SameMaterial));
                meshes.Add(b.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(own, b.GetComponent<MeshRenderer>().sharedMaterials.First(m => m == own));
            }
            Assert.AreEqual(1, meshes.Count, "a hundred buildings, other materials, one mesh");
            Assert.Less(PlanMeshes.GeometryMade - made0, 10, "their parts meshed once");
        }

        [Test]
        public void APaintedBuilding_SurvivesARealSceneSavedClosedAndOpened_AndUndoRedo()
        {
            const string folder = "Assets/__BBPaintTest";
            const string path = folder + "/Paint.unity";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "__BBPaintTest");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var red = new Material(BuilderSystem.DefaultMaterial(null));
                AssetDatabase.CreateAsset(red, folder + "/Red.mat");
                var d = Room(0f, null);
                Assert.IsTrue(PlanPaint.Paint(Out1(d), red, PaintScope.Face));
                Undo.PerformUndo();
                PlanMeshes.Build(d);
                Assert.AreNotEqual(folder + "/Red.mat", AssetDatabase.GetAssetPath(PlanPaint.Shown(d.Plan, Out1(d))));
                Undo.PerformRedo();
                PlanMeshes.Build(d);
                Assert.AreEqual(folder + "/Red.mat", AssetDatabase.GetAssetPath(PlanPaint.Shown(d.Plan, Out1(d))), "redone");
                Assert.AreSame(d.gameObject, Selection.activeGameObject, "still selected");
                string plan = JsonUtility.ToJson(d.Plan);
                made.Remove(d.gameObject);
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan));
                PlanMeshes.Build(back);
                Assert.AreEqual(folder + "/Red.mat", AssetDatabase.GetAssetPath(PlanPaint.Shown(back.Plan, Out1(back))));
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
