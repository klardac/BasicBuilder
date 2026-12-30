using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.4: the selected part's handles and what moving them does.</summary>
    public class PlanSmartHandleTests
    {
        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [Test]
        public void AFacesHeight_AndAnOpeningsSidesTopAndSill_Move()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 1), "House");
            PlanMeshes.Build(d);
            var p = d.Plan;
            Assert.IsTrue(d.TryFind(p.walls[0].corners[0].edge, out var face));
            var hs = SmartHandles.Of(d, face);
            Assert.AreEqual(1, hs.Count, "its height");
            var copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, face, SmartHandles.Grip.WallHeight, 0.5f)(copy);
            Assert.AreEqual(PlanGeometry.WallHeight(p, p.walls[0]) + 0.5f, copy.walls[0].height, 1e-4f);
            Assert.IsFalse(copy.walls[0].autoHeight);

            int wi = p.openings.FindIndex(o => o.kind == OpeningKind.Window);
            Assert.IsTrue(d.TryFind(p.openings[wi].id, out var win));
            Assert.AreEqual(4, SmartHandles.Of(d, win).Count, "left, right, top, sill");
            var o0 = p.openings[wi];
            copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, win, SmartHandles.Grip.OpeningRight, 0.4f)(copy);
            Assert.AreEqual(o0.width + 0.4f, copy.openings[wi].width, 1e-4f);
            Assert.AreEqual(o0.along - o0.width * 0.5f, copy.openings[wi].along - copy.openings[wi].width * 0.5f, 1e-4f, "its left side kept");
            copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            SmartHandles.Change(d, win, SmartHandles.Grip.OpeningSill, 0.2f)(copy);
            Assert.AreEqual(o0.bottom + o0.height, copy.openings[wi].bottom + copy.openings[wi].height, 1e-4f, "its top kept");
            Assert.AreEqual(o0.bottom - 0.2f, copy.openings[wi].bottom, 1e-4f);

            int di = p.openings.FindIndex(o => o.kind == OpeningKind.Door);
            Assert.IsTrue(d.TryFind(p.openings[di].id, out var door));
            Assert.AreEqual(3, SmartHandles.Of(d, door).Count, "no sill");
        }
    }
}
