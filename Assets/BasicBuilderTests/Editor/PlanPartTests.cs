using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>3.0 alpha A4.2: stairs, railings, roof windows, chimneys and solar panels, in the building's one mesh, as 2.43.1 makes them.</summary>
    public class PlanPartTests
    {
        readonly List<Object> made = new List<Object>();

        [SetUp]
        public void SetUp() { Undo.ClearAll(); PlanMeshes.HideRoofs = false; }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            made.Clear();
            Undo.ClearAll();
        }

        T Keep<T>(T o) where T : Object { made.Add(o is Component c ? c.gameObject : o); return o; }

        static readonly Vector2[] Box = { new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4) };

        BuildingData NewPlan()
        {
            var d = Keep(new GameObject("Plan").AddComponent<BuildingData>());
            d.SetPlan(BuildingPlanOps.New());
            return d;
        }

        static (Mesh, Matrix4x4, Material[]) Of(Component c) =>
            (c.GetComponent<MeshFilter>().sharedMesh, c.transform.localToWorldMatrix, c.GetComponent<MeshRenderer>().sharedMaterials);

        static void Same(BuildingData d, params Component[] old)
        {
            PlanMeshes.Build(d);
            PlanMeshTests.SameGeometry(System.Array.ConvertAll(old, Of), d.GetComponent<MeshFilter>().sharedMesh, d.GetComponent<MeshRenderer>().sharedMaterials);
        }

        [TestCase(0, StairStyle.Solid)] // straight
        [TestCase(1, StairStyle.Slab)]  // L
        [TestCase(2, StairStyle.Solid)] // U
        public void StairsAndTheirRailing_AreTheSameAs243(int shape, StairStyle style)
        {
            var preset = (StairPreset)shape;
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            var st = StairOps.Create(preset, b.GetLevels()[0].transform, new Vector3(1f, 0f, 0.5f));
            st.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            st.autoRise = false; st.rise = 2.8f; st.style = style;
            BuilderSystem.Refresh(st, true);
            var rl = RailingOps.ForStairs(st, RailingSide.Left);
            rl.railShape = RailingShape.Square;
            BuilderSystem.Refresh(rl, true);

            var d = NewPlan();
            Assert.IsTrue(PlanEdits.Edit(d, "Stairs", p =>
            {
                var id = BuildingPlanOps.AddStairs(p, p.levels[0].id, new Vector2(1f, 0.5f), 90f);
                var x = BuildingPlanOps.Stairs(p, id);
                x.modules = StairOps.Modules(preset); x.autoRise = false; x.rise = 2.8f; x.style = style;
                return !BuildingPlanOps.AddRailing(p, p.levels[0].id, null, false, id, RailingSide.Left).IsNone;
            }));
            Same(d, st, rl);
        }

        [Test]
        public void ARailingOfItsOwn_IsTheSameAs243()
        {
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            var corners = new[] { new PlanPoint(0, 0), new PlanPoint(3, 0), new PlanPoint(3, 2) };
            var rl = RailingOps.Create(corners, false, b.GetLevels()[0].transform, new Vector3(0f, 0.4f, 0f));
            var d = NewPlan();
            Assert.IsTrue(PlanEdits.Edit(d, "Railing", p =>
            {
                var id = BuildingPlanOps.AddRailing(p, p.levels[0].id, new[] { new Vector2(0, 0), new Vector2(3, 0), new Vector2(3, 2) });
                BuildingPlanOps.Railing(p, id).baseOffset = 0.4f;
                return true;
            }));
            Same(d, rl);
        }

        [TestCase(RoofType.Gable)]
        [TestCase(RoofType.Flat)]
        public void ARoofWindowChimneyAndSolarPanels_AreTheSameAs243(RoofType type)
        {
            var b = Keep(LevelOps.CreateBuilding("Old", Vector3.zero));
            b.foundationDepth = 0f;
            var w = PartOps.CreateWall(System.Array.ConvertAll(Box, q => new PlanPoint(q.x, q.y)), true, b.GetLevels()[0].transform, 0.2f);
            BuilderSystem.Refresh(w, true);
            var r = RoofOps.OnWall(w);
            r.type = type;
            T On<T>(Vector2 at) where T : Component
            {
                var go = new GameObject(typeof(T).Name);
                go.transform.SetParent(r.transform, false);
                go.transform.position = new Vector3(at.x, 6f, at.y);
                return go.AddComponent<T>();
            }
            var win = On<BuilderRoofWindow>(new Vector2(1.5f, 1f));
            var ch = On<BuilderChimney>(new Vector2(4.5f, 2.6f));
            var so = On<BuilderSolar>(new Vector2(3f, 0.9f));
            BuilderSystem.Refresh(r, true);
            BuilderSystem.Refresh(win, true); BuilderSystem.Refresh(ch, true); BuilderSystem.Refresh(so, true);

            var d = NewPlan();
            Assert.IsTrue(PlanEdits.Edit(d, "House", p =>
            {
                var roof = BuildingPlanOps.AddRoofOn(p, BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true), type);
                return !BuildingPlanOps.AddRoofPart(p, roof, RoofPartKind.Window, new Vector2(1.5f, 1f)).IsNone
                    && !BuildingPlanOps.AddRoofPart(p, roof, RoofPartKind.Chimney, new Vector2(4.5f, 2.6f)).IsNone
                    && !BuildingPlanOps.AddRoofPart(p, roof, RoofPartKind.Solar, new Vector2(3f, 0.9f)).IsNone;
            }));
            Same(d, w, r, win, ch, so);
        }

        [Test]
        public void AChimney_IsPickedAndMovedOnItsRoof_StoppingAtItsEdge_AsOneUndo()
        {
            var d = NewPlan();
            PartId chimney = default;
            Assert.IsTrue(PlanEdits.Edit(d, "House", p =>
            {
                var roof = BuildingPlanOps.AddRoofOn(p, BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true), RoofType.Gable);
                chimney = BuildingPlanOps.AddRoofPart(p, roof, RoofPartKind.Chimney, new Vector2(3f, 2f));
                return true;
            }));
            PlanMeshes.Build(d);
            Undo.ClearAll();
            int trianglesWithIt = d.GetComponent<MeshFilter>().sharedMesh.triangles.Length;

            // from above, onto its cap
            Assert.IsTrue(PlanPicking.Pick(new Ray(new Vector3(3f, 20f, 2f), Vector3.down), null, out var hit, out var t, out _));
            Assert.AreSame(d, hit);
            Assert.AreEqual(DragKind.Part, t.kind);
            Assert.AreEqual(chimney, t.part);

            Assert.IsTrue(PlanGeometry.PartPoint(d.Plan, chimney, out var was));
            var drag = new PlanDrag(d, t);
            drag.Move(new Vector2(1f, -0.6f), true);
            drag.Show();
            Assert.IsTrue(drag.Commit());
            var part = BuildingPlanOps.RoofPart(d.Plan, chimney, out _);
            Assert.AreEqual(new Vector2(4f, 1.4f), part.at, "moved in 10 cm steps");
            Assert.IsTrue(PlanGeometry.PartPoint(d.Plan, chimney, out var now));
            Assert.Less(now.y, was.y, "lower down the slope: it sits on the roof where it is");
            Assert.AreEqual(trianglesWithIt, d.GetComponent<MeshFilter>().sharedMesh.triangles.Length, "still one chimney");

            var off = new PlanDrag(d, t);
            off.Move(new Vector2(20f, 0f), true);
            Assert.IsTrue(off.Stopped, "it stops at the roof's edge");
            off.Cancel();

            Undo.PerformUndo();
            Assert.AreEqual(new Vector2(3f, 2f), BuildingPlanOps.RoofPart(d.Plan, chimney, out _).at, "one Undo");
        }

        [Test]
        public void MovingStairs_TakesTheirRailing_AndDeletingThemTakesItToo()
        {
            var d = NewPlan();
            PartId stairs = default;
            Assert.IsTrue(PlanEdits.Edit(d, "Stairs", p =>
            {
                stairs = BuildingPlanOps.AddStairs(p, p.levels[0].id, Vector2.zero);
                return !BuildingPlanOps.AddRailing(p, p.levels[0].id, null, false, stairs).IsNone;
            }));
            PlanMeshes.Build(d);
            var before = d.GetComponent<MeshFilter>().sharedMesh.bounds;
            var t = new PlanTarget { kind = DragKind.Part, part = stairs, wall = -1, edge = -1, corner = -1, opening = -1, floor = -1, floorHole = -1, roof = -1 };
            var drag = new PlanDrag(d, t);
            drag.Move(new Vector2(2f, 0f), true);
            drag.Show();
            Assert.IsTrue(drag.Commit());
            var after = d.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.AreEqual(before.center.x + 2f, after.center.x, 1e-3f, "stairs and railing together");
            Assert.AreEqual(before.size, after.size);

            Assert.IsTrue(DirectEdit.RemovePart(d, stairs));
            Assert.AreEqual(0, d.Plan.stairs.Count);
            Assert.AreEqual(0, d.Plan.railings.Count, "no railing left on stairs that are gone");
        }

        [Test]
        public void HousesWithTheSameParts_ShareOneMesh()
        {
            BuildingData House()
            {
                var d = NewPlan();
                PlanEdits.Edit(d, "House", p =>
                {
                    var roof = BuildingPlanOps.AddRoofOn(p, BuildingPlanOps.AddWall(p, p.levels[0].id, Box, true));
                    BuildingPlanOps.AddRoofPart(p, roof, RoofPartKind.Chimney, new Vector2(4.5f, 2.6f));
                    BuildingPlanOps.AddRoofPart(p, roof, RoofPartKind.Window, new Vector2(1.5f, 1f));
                    var st = BuildingPlanOps.AddStairs(p, p.levels[0].id, new Vector2(1f, 1f));
                    BuildingPlanOps.AddRailing(p, p.levels[0].id, null, false, st);
                    return true;
                });
                PlanMeshes.Build(d);
                return d;
            }
            var a = House();
            var b = House();
            b.transform.position = new Vector3(20f, 0f, 0f);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreEqual(1, a.GetComponentsInChildren<MeshRenderer>().Length, "no GameObject per detail");
        }
    }
}
