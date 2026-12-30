using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M10.5a: the Scene view's View commands (Isolate Level, Show All) and the Grid's quick choices.</summary>
    public class PlanViewTests
    {
        [TearDown]
        public void PutBack()
        {
            PlanMeshes.Isolate(null, default);
            BasicBuilderWindow.Snap = true;
            foreach (var d in Object.FindObjectsByType<BuildingData>(FindObjectsSortMode.None)) Object.DestroyImmediate(d.gameObject);
        }

        [Test]
        public void IsolateLevel_ShowsOneLevel_AndShowAll_EveryLevel()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var p = d.Plan;
            float upper = p.levels[1].elevation;
            Bounds Shown() => d.GetComponent<MeshFilter>().sharedMesh.bounds;
            float full = Shown().max.y;
            Assert.Greater(full, upper + 2f, "both levels and the roof");
            PlanMeshes.Isolate(d, p.levels[0].id);
            Assert.IsTrue(PlanMeshes.Isolating(d, out var lv) && lv == p.levels[0].id);
            // the ground level alone (its stairs' handrail reaches 1 m over the floor above)
            Assert.LessOrEqual(Shown().max.y, upper + 1.05f, "the ground level alone");
            // picked: nothing above the ground level's walls
            var down = new Ray(d.transform.TransformPoint(new Vector3(0f, upper + 5f, 0f)), Vector3.down);
            if (PlanPicking.Raycast(d, down, out float t, out _, out _, out _)) Assert.Greater(t, 5f - 1.05f, "the upper level is not picked");
            PlanMeshes.Whole(new[] { d }, () => Assert.AreEqual(full, Shown().max.y, 0.01f, "a bake's whole building"));
            Assert.LessOrEqual(Shown().max.y, upper + 1.05f, "isolated again after it");
            ViewCommands.ShowAll();
            Assert.IsFalse(PlanMeshes.Isolating(d, out _));
            Assert.AreEqual(full, Shown().max.y, 0.01f, "every level again");
        }

        [Test]
        public void TheGrid_HasQuickChoices_AndSnapOff_MovesFreely()
        {
            Assert.AreEqual(2, BasicBuilderWindow.GridChoice(0.1f), "10 cm");
            Assert.AreEqual(5, BasicBuilderWindow.GridChoice(1f), "1 m");
            Assert.AreEqual(6, BasicBuilderWindow.GridChoice(0.3f), "Custom");
            BasicBuilderWindow.Snap = true;
            Assert.IsFalse(BasicBuilderWindow.Free(new Event()));
            Assert.IsTrue(BasicBuilderWindow.Free(new Event { control = true }), "Ctrl: free");
            BasicBuilderWindow.Snap = false;
            Assert.IsTrue(BasicBuilderWindow.Free(new Event()), "Snap off: free");
        }
    }
}
