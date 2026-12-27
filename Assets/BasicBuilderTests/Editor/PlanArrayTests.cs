using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M7.2a: Linear and Grid arrays on 3.0 buildings. Their copies are made from their sources (never in the plan, never
    /// objects of their own), keep their ids when the array changes, follow their sources, and are in the building's mesh,
    /// colliders and doors; a copy picked selects its array, painted paints its source.
    /// </summary>
    public class PlanArrayTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            BuilderContext.Refresh();
        }

        [TearDown]
        public void TearDown()
        {
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            BuilderContext.Refresh();
        }

        static PartId Column(BuildingData d, Vector2 at)
        {
            var id = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Column", q => !(id = BuildingPlanOps.AddColumn(q, q.levels[0].id, at, ColumnOps.Settings(ColumnSection.Round, ColumnPreset.Classical))).IsNone));
            PlanMeshes.Build(d);
            Undo.IncrementCurrentGroup();
            return id;
        }

        static int Vertices(BuildingData d) => d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
        static int Objects() => Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        [Test]
        public void ALinearArray_OfAColumn_IsCopiesInTheMesh_NoObjects_FollowingTheSource_IdsKept()
        {
            var d = PlanStairsTests.House(made, 0f, 12f, 6f, 1);
            var col = Column(d, new Vector2(1f, 3f));
            int one = Vertices(d);
            int objects = Objects();
            var arr = PlanInspector.MakeArray(d, col, ArrayType.Linear);
            Assert.IsFalse(arr.IsNone);
            Assert.AreEqual(1, d.Plan.columns.Count, "the plan holds no copy");
            var copies = PlanArrays.Copies(d).Where(kv => kv.Value.array == arr).Select(kv => kv.Key).ToList();
            Assert.AreEqual(2, copies.Count, "3 in all, the source counted");
            Assert.AreEqual(3, PlanArrays.Resolved(d).columns.Count);
            Assert.Greater(Vertices(d), one, "in the building's mesh");
            Assert.AreEqual(objects, Objects(), "not one object more");
            var step = BuildingPlanOps.Array(d.Plan, arr).step;
            var second = PlanArrays.Resolved(d).columns.Single(c => c.id == PartId.Derive(arr, col, 2, 0));
            Assert.AreEqual(1f + 2f * step.x, second.position.x, 1e-4f);

            // more copies: the ones there keep their ids
            var before = new HashSet<PartId>(copies);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Count", q => BuildingPlanOps.Array(q, arr).countX = 5));
            var after = PlanArrays.Copies(d).Keys.ToList();
            Assert.AreEqual(4, after.Count);
            Assert.IsTrue(before.IsSubsetOf(after), "a copy keeps its id");

            // the source changed: every copy with it
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Width", q => BuildingPlanOps.Column(q, col).width = 0.7f));
            Assert.IsTrue(PlanArrays.Resolved(d).columns.All(c => Mathf.Approximately(c.width, 0.7f)));

            // Undo / Redo
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            Assert.IsTrue(PlanArrays.Resolved(d).columns.All(c => Mathf.Approximately(c.width, 0.4f)));
            Undo.PerformUndo();
            Assert.AreEqual(2, PlanArrays.Copies(d).Count);
            Undo.PerformUndo();
            Assert.AreEqual(0, d.Plan.arrays.Count, "made in one Undo step");
            Assert.AreEqual(0, PlanArrays.Copies(d).Count);
            Undo.PerformRedo();
            Assert.AreEqual(2, PlanArrays.Copies(d).Count);

            // the source deleted: its copies go
            Assert.IsTrue(DirectEdit.RemovePart(d, col));
            Assert.AreEqual(0, PlanArrays.Copies(d).Count);
            Assert.AreEqual(0, PlanArrays.Resolved(d).columns.Count);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void ACopy_PickedSelectsItsArray_PaintedPaintsItsSource()
        {
            var d = PlanStairsTests.House(made, 40f, 12f, 6f, 1);
            var col = Column(d, new Vector2(1f, 3f));
            var arr = PlanInspector.MakeArray(d, col, ArrayType.Linear);
            var copy = PlanArrays.Resolved(d).columns.Single(c => c.id == PartId.Derive(arr, col, 1, 0));
            var at = d.transform.TransformPoint(new Vector3(copy.position.x, 1.5f, copy.position.y));
            var ray = new Ray(at + new Vector3(0f, 0f, -2f), Vector3.forward);
            Assert.IsTrue(PlanPicking.Pick(ray, null, out var hit, out var target, out _));
            Assert.AreEqual(d, hit);
            Assert.AreEqual(copy.id, target.part);
            DirectEdit.Select(d, target);
            Assert.IsTrue(DirectEdit.SelectedPart(out _, out var sel));
            Assert.AreEqual(arr, sel, "its array selected");
            Assert.AreEqual(copy.id, PlanArrays.Picked);

            Assert.IsTrue(PlanPaint.Hit(d, ray, out var ph));
            Assert.AreEqual(PartKind.Column, ph.kind);
            Assert.AreEqual(d.Plan.columns.FindIndex(c => c.id == col), ph.index, "its source");
            var red = new Material(BuilderSystem.DefaultMaterial(null)) { name = "Red" };
            try
            {
                Assert.IsTrue(PlanPaint.Paint(ph, red, PaintScope.Part));
                Assert.AreSame(red, BuildingPlanOps.Column(d.Plan, col).material);
                Assert.IsTrue(PlanArrays.Resolved(d).columns.All(c => c.material == red), "every copy follows");
            }
            finally { Object.DestroyImmediate(red); }
        }

        [Test]
        public void AGridArray_OfAWall_CopiesItsOpenings_DoorsAndColliders_StableOverRebuilds()
        {
            var d = PlanStairsTests.House(made, 80f, 4f, 4f, 1);
            var wall = d.Plan.walls[0].id;
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 2f, up = 0f };
            var door = PlanOpeningPlace.Place(h, OpeningKind.Door, 2f, 0.9f, 2.1f, 0f, o =>
            {
                o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Door); o.model.doorMode = DoorMode.Interactive; return o;
            });
            Assert.IsFalse(door.IsNone);
            PlanMeshes.Build(d);
            int leaves = d.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().Length;
            Assert.Greater(leaves, 0);
            var arr = PlanInspector.MakeArray(d, wall, ArrayType.Grid);
            var a = BuildingPlanOps.Array(d.Plan, arr);
            Assert.AreEqual(3, a.countX);
            Assert.AreEqual(2, a.countY);
            var r = PlanArrays.Resolved(d);
            Assert.AreEqual(6, r.walls.Count, "3 x 2");
            Assert.AreEqual(6, r.openings.Count, "each with its door");
            Assert.IsTrue(BuildingPlanOps.Validate(r), "the copies make a sound plan");
            Assert.AreEqual(leaves * 6, d.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().Length, "their doors open too");

            int vertices = Vertices(d);
            int colliders = d.GetComponentsInChildren<Collider>(true).Length;
            int objects = Objects();
            for (int k = 0; k < 100; k++)
            {
                d.Changed();
                PlanMeshes.Build(d);
            }
            Assert.AreEqual(vertices, Vertices(d));
            Assert.AreEqual(colliders, d.GetComponentsInChildren<Collider>(true).Length, "2.40's array collider growth: never again");
            Assert.AreEqual(objects, Objects());

            var copy = r.walls.Single(w => w.id == PartId.Derive(arr, wall, 2, 1));
            var mid = (copy.corners[0].position + copy.corners[1].position) * 0.5f;
            Physics.SyncTransforms();
            Assert.IsTrue(Physics.CheckSphere(d.transform.TransformPoint(new Vector3(mid.x - 1.2f, 1f, mid.y)), 0.12f), "a copied wall is solid");
        }

        [Test]
        public void Arrays_SurviveARealSceneSavedClosedAndOpened()
        {
            const string path = "Assets/BasicBuilderTests/Array3Scene.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            try
            {
                var d = PlanStairsTests.House(new List<GameObject>(), 0f, 12f, 6f, 1);
                var col = Column(d, new Vector2(1f, 3f));
                var arr = PlanInspector.MakeArray(d, col, ArrayType.Grid);
                string plan = JsonUtility.ToJson(d.Plan);
                int vertices = Vertices(d);
                var ids = PlanArrays.Copies(d).Keys.OrderBy(x => x.ToString()).ToList();
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, path));
                Selection.objects = new Object[0];
                DirectEdit.ClearSelection();
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                var back = scene.GetRootGameObjects().Select(g => g.GetComponent<BuildingData>()).Single(x => x != null);
                Assert.AreEqual(plan, JsonUtility.ToJson(back.Plan));
                PlanMeshes.Build(back);
                Assert.AreEqual(vertices, Vertices(back));
                CollectionAssert.AreEqual(ids, PlanArrays.Copies(back).Keys.OrderBy(x => x.ToString()).ToList(), "the same copies, the same ids");
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                AssetDatabase.DeleteAsset(path);
            }
        }

        static int Flipped(Mesh m)
        {
            var v = m.vertices; var n = m.normals; var t = m.triangles;
            int bad = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                var c = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (c.sqrMagnitude < 1e-12f) continue;
                if (Vector3.Dot(c, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) bad++;
            }
            return bad;
        }

        static Vector2 Mirror(Vector2 q, float x) => new Vector2(2f * x - q.x, q.y);

        [Test]
        public void AMirroredWall_KeepsItsOutsideOut_ItsDoorHingedAndOpeningAsAMirrorWould_NoTriangleTurned()
        {
            var d = PlanStairsTests.House(made, 120f, 4f, 4f, 1);
            var wall = d.Plan.walls[0].id;
            var h = new PlanHover { valid = true, data = d, wall = 0, edge = 0, along = 1f, up = 0f };
            var door = PlanOpeningPlace.Place(h, OpeningKind.Door, 1f, 0.9f, 2.1f, 0f, o =>
            {
                o.fill = OpeningFill.Generated; o.model = PlanOpeningModel.For(OpeningKind.Door); o.model.doorMode = DoorMode.Interactive; o.model.leaves = DoorLeaves.HingeLeft; return o;
            });
            Assert.IsFalse(door.IsNone);
            PlanMeshes.Build(d);
            int flipped = Flipped(d.GetComponent<MeshFilter>().sharedMesh);
            var arr = PlanInspector.MakeArray(d, wall, ArrayType.Mirror);
            var a = BuildingPlanOps.Array(d.Plan, arr);
            Assert.AreEqual(ArrayType.Mirror, a.type);
            float mx = a.mirrorPoint.x;
            Assert.Greater(mx, 4f, "just past it");
            var r = PlanArrays.Resolved(d);
            Assert.IsTrue(BuildingPlanOps.Validate(r));
            var copy = r.walls.Single(w => w.id == PartId.Derive(arr, wall, 1, 0));
            var src = r.walls.Single(w => w.id == wall);

            // every corner mirrored; its outside still out
            foreach (var c in src.corners) Assert.IsTrue(copy.corners.Exists(q => Vector2.Distance(q.position, Mirror(c.position, mx)) < 1e-4f));
            Assert.AreEqual(PlanPaint.FrontLooksOut(src), PlanPaint.FrontLooksOut(copy), "outside stays outside");

            // its door: where a mirror puts it, hinged on the mirrored side, opening the same way out or in
            var so = r.openings.Single(o => o.id == door);
            var co = r.openings.Single(o => o.id == PartId.Derive(arr, door, 1, 0));
            Assert.AreEqual(DoorLeaves.HingeRight, co.model.leaves);
            Assert.AreEqual(so.model.swingsOut, co.model.swingsOut, "swingsOut is not turned round");
            PlanGeometry.OpeningModel(r, so, out var sat, out var sturn);
            PlanGeometry.OpeningModel(r, co, out var cat, out var cturn);
            var sl = PlanGeometry.Leaves(r, so, PlanGeometry.OpeningModelMaterials(r, so))[0];
            var cl = PlanGeometry.Leaves(r, co, PlanGeometry.OpeningModelMaterials(r, co))[0];
            Vector3 sh = sat + sturn * sl.pivot, ch = cat + cturn * cl.pivot;
            Assert.AreEqual(2f * mx - sh.x, ch.x, 1e-3f, "the hinge mirrored");
            Assert.AreEqual(sh.z, ch.z, 1e-3f);
            var sf = sturn * Vector3.forward; var cf = cturn * Vector3.forward;
            Assert.AreEqual(-sf.x, cf.x, 1e-3f, "facing the mirrored way");
            Assert.AreEqual(sf.z, cf.z, 1e-3f);
            Assert.AreEqual(2, d.transform.Find(PlanDoors.Holder).GetComponentsInChildren<BuilderDoor>().Length, "both doors open");

            Assert.AreEqual(2 * flipped, Flipped(d.GetComponent<MeshFilter>().sharedMesh), "no triangle turned the wrong way");
            Physics.SyncTransforms();
            var cm = (copy.corners[0].position + copy.corners[1].position) * 0.5f;
            Assert.IsTrue(Physics.CheckSphere(d.transform.TransformPoint(new Vector3(cm.x, 2.5f, cm.y)), 0.12f), "its colliders too");
        }

        [Test]
        public void MirroredStairs_TurnTheOtherWay_TheirRailingOnTheOtherSide_AColumnMirrored()
        {
            var d = PlanStairsTests.House(made, 160f, 10f, 8f, 2);
            Selection.activeGameObject = d.gameObject;
            BuilderContext.Refresh();
            var t = DrawTarget.Current();
            var foot = d.transform.TransformPoint(new Vector3(2f, 0f, 1f));
            var st = PlanDraw.Stairs(t, foot, foot + Vector3.forward * 2f, StairPreset.LShape);
            Assert.IsFalse(st.IsNone, PlanDraw.Refusal);
            var src = BuildingPlanOps.Stairs(d.Plan, st);
            var turns = src.modules.Select(m => m.turn).ToList();
            Assume.That(turns.Contains(StairTurn.Left) || turns.Contains(StairTurn.Right));
            var arr = PlanInspector.MakeArray(d, st, ArrayType.Mirror);
            Assert.IsTrue(PlanFields.Commit(d, "Mirror", q => { var a = BuildingPlanOps.Array(q, arr); a.mirrorPoint = new Vector3(5f, 0f, 0f); a.mirrorNormal = Vector3.right; }));
            var r = PlanArrays.Resolved(d);
            var copy = r.stairs.Single(s => s.id == PartId.Derive(arr, st, 1, 0));
            Assert.AreEqual(10f - src.position.x, copy.position.x, 1e-4f);
            Assert.AreEqual(src.position.y, copy.position.y, 1e-4f);
            for (int k = 0; k < turns.Count; k++)
                Assert.AreEqual(turns[k] == StairTurn.Left ? StairTurn.Right : turns[k] == StairTurn.Right ? StairTurn.Left : turns[k], copy.modules[k].turn);
            var srail = r.railings.Single(x => x.stairs == st);
            var crail = r.railings.Single(x => x.stairs == copy.id);
            Assert.AreNotEqual(srail.side, crail.side);
            Assert.IsTrue(BuildingPlanOps.Validate(r));
        }

        [Test]
        public void ACopy_MadeUnique_IsAPartOfItsOwn_RemovedAndRestored_OneUndoStepEach()
        {
            var d = PlanStairsTests.House(made, 200f, 12f, 6f, 1);
            var col = Column(d, new Vector2(1f, 3f));
            var arr = PlanInspector.MakeArray(d, col, ArrayType.Linear);
            Assert.IsTrue(PlanFields.Commit(d, "Count", q => BuildingPlanOps.Array(q, arr).countX = 4));
            var second = PartId.Derive(arr, col, 1, 0);
            var third = PartId.Derive(arr, col, 2, 0);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanArrays.MakeUnique(d, second));
            var own = BuildingPlanOps.Column(d.Plan, second);
            Assert.IsNotNull(own, "a part of its own, with the id it had");
            Assert.IsFalse(PlanArrays.CopyOf(d, second, out _));
            Assert.AreEqual(2, PlanArrays.Copies(d).Count);
            Assert.AreEqual(4, PlanArrays.Resolved(d).columns.Count, "where it was, once");
            // edited on its own: the source and the other copies keep theirs
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Width", q => BuildingPlanOps.Column(q, second).width = 0.9f));
            Assert.AreEqual(0.4f, BuildingPlanOps.Column(d.Plan, col).width, 1e-5f);
            Assert.AreEqual(0.4f, PlanArrays.Resolved(d).columns.Single(c => c.id == third).width, 1e-5f);

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanArrays.Remove(d, third));
            Assert.AreEqual(1, PlanArrays.Copies(d).Count);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanArrays.Restore(d, arr));
            Assert.AreEqual(2, PlanArrays.Copies(d).Count, "the removed one back, not the one made unique");
            Assert.IsNotNull(BuildingPlanOps.Column(d.Plan, second));
            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            Assert.AreEqual(1, PlanArrays.Copies(d).Count);
            Undo.PerformUndo();
            Assert.AreEqual(2, PlanArrays.Copies(d).Count);
            Undo.PerformUndo();
            Undo.PerformUndo();
            Assert.IsNull(BuildingPlanOps.Column(d.Plan, second), "Make Unique undone");
            Assert.AreEqual(3, PlanArrays.Copies(d).Count);
            Assert.IsTrue(BuildingPlanOps.Validate(d.Plan));
        }

        [Test]
        public void A243Array_OfAColumn_IsConverted_ToA30Array_ItsCopiesWhereTheyWere()
        {
            var b = LevelOps.CreateBuilding("Old Array", new Vector3(240f, 0f, 0f));
            made.Add(b.gameObject);
            b.foundationDepth = 0f;
            var level = b.GetLevels()[0];
            var c = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Plain, level.transform, new Vector3(1f, 0f, 2f));
            var ba = ArrayOps.Add(c.gameObject);
            ba.mode = ArrayMode.Grid; ba.count = 3; ba.countB = 2; ba.spacing = 2f; ba.spacingB = 3f;
            ArrayOps.UpdateIn(new[] { b.gameObject });
            var olds = b.GetComponentsInChildren<BuilderColumn>(true).Select(x => b.transform.InverseTransformPoint(x.transform.position)).ToList();
            Assert.AreEqual(6, olds.Count, "2.43 made its copies as objects");
            var d = PlanConvert.Convert(b, out var r);
            if (r.backup != null) AssetDatabase.DeleteAsset(r.backup);
            Assert.IsNotNull(d, r.ToMarkdown());
            Assert.AreEqual(1, d.Plan.columns.Count, "its copies are not parts");
            var a = d.Plan.arrays.Single();
            Assert.AreEqual(ArrayType.Grid, a.type);
            Assert.AreEqual(3, a.countX);
            Assert.AreEqual(2, a.countY);
            PlanMeshes.Build(d);
            var now = PlanArrays.Resolved(d).columns.Select(x => new Vector2(x.position.x, x.position.y)).ToList();
            Assert.AreEqual(6, now.Count);
            foreach (var o in olds) Assert.IsTrue(now.Exists(q => Vector2.Distance(q, new Vector2(o.x, o.z)) < 1e-3f), $"a copy at {o}");
            Assert.AreEqual(0, d.GetComponentsInChildren<BuilderArrayCopy>(true).Length);
        }
    }
}
