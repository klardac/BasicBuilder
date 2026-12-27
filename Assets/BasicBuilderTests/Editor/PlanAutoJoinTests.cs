using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.4: a wall's Auto Join (2.43's Join Other Walls): off, its ends stay square as drawn; other walls still join it.</summary>
    public class PlanAutoJoinTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
        }

        // how far wall ia reaches along x, as made in the building's mesh
        static float Reach(BuildingData d, int ia)
        {
            Assert.IsTrue(PlanMeshes.CutOf(d, PartKind.Wall, ia, out var mb, out _, out _, out _));
            float x = float.MinValue;
            for (int k = 0; k < mb.VertexCount; k++) x = Mathf.Max(x, mb.Position(k).x);
            return x;
        }

        [Test]
        public void AWallWithoutAutoJoin_KeepsItsEndsSquare_TheOtherStillJoinsIt_UndoneInOneStep()
        {
            var go = new GameObject("Auto Join");
            made.Add(go);
            var d = go.AddComponent<BuildingData>();
            PartId a = PartId.None, b = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Walls", p =>
            {
                a = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(0f, 0f), new Vector2(4f, 0f) }, false, 0.2f);
                b = BuildingPlanOps.AddWall(p, p.levels[0].id, new[] { new Vector2(4f, 0f), new Vector2(4f, 3f) }, false, 0.2f);
                return true;
            }));
            PlanMeshes.Build(d);
            int ia = d.Plan.walls.FindIndex(w => w.id == a), ib = d.Plan.walls.FindIndex(w => w.id == b);
            Assert.IsTrue(PlanGeometry.Spec(d.Plan, ia).endCap.HasValue, "joined by default");
            int vertices = d.GetComponent<MeshFilter>().sharedMesh.vertexCount;
            Assert.AreEqual(4.1f, Reach(d, ia), 1e-4f, "mitred out to the corner");

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFields.Commit(d, "Auto Join", q => q.walls[ia].autoJoin = false));
            var sa = PlanGeometry.Spec(d.Plan, ia);
            Assert.IsFalse(sa.endCap.HasValue, "its end square");
            Assert.AreEqual(new Vector2(4f, 0f), sa.path[sa.path.Count - 1].p, "as drawn");
            Assert.IsTrue(PlanGeometry.Spec(d.Plan, ib).startCap.HasValue, "the other still joins it");
            Assert.AreEqual(4f, Reach(d, ia), 1e-4f, "square, as drawn");

            Undo.IncrementCurrentGroup();
            Undo.PerformUndo();
            PlanMeshes.Build(d);
            Assert.IsTrue(d.Plan.walls[ia].autoJoin);
            Assert.AreEqual(vertices, d.GetComponent<MeshFilter>().sharedMesh.vertexCount);
            Assert.AreEqual(4.1f, Reach(d, ia), 1e-4f);
        }
    }
}
