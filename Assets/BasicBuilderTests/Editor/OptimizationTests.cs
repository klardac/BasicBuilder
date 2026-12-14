using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.Tests
{
    /// <summary>Hidden faces, occluders, index formats, small parts' shadows, deferred lightmap UVs and rebuilds.</summary>
    public class OptimizationTests
    {
        Building b;
        BuildingLevel G => b.GetLevels()[0];

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Optimization Test Building", Vector3.zero);
            G.height = 3f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null) Object.DestroyImmediate(b.gameObject);
            GUIUtility.hotControl = 0;
        }

        static PlanPoint P(float x, float z) => new PlanPoint(new Vector2(x, z));

        static int Triangles(GameObject go) => (int)Enumerable.Range(0, go.GetComponent<MeshFilter>().sharedMesh.subMeshCount)
            .Sum(s => go.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(s)) / 3;

        static int Facing(GameObject go, Vector3 dir, float y)
        {
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            int n = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = go.transform.TransformPoint(v[t[i]]), bb = go.transform.TransformPoint(v[t[i + 1]]), c = go.transform.TransformPoint(v[t[i + 2]]);
                    var nn = Vector3.Cross(bb - a, c - a).normalized;
                    if (Vector3.Dot(nn, dir) > 0.99f && Mathf.Abs((a.y + bb.y + c.y) / 3f - y) < 0.01f) n++;
                }
            }
            return n;
        }

        [Test]
        public void Bake_DropsTheWallBottomsOnTheFloor_AndKeepsTheFloor()
        {
            var w = PartOps.CreateWall(new[] { P(0, 0), P(4, 0), P(4, 3), P(0, 3) }, true, G.transform, 0.2f);
            var f = PartOps.CreateFloor(new[] { P(-0.1f, -0.1f), P(4.1f, -0.1f), P(4.1f, 3.1f), P(-0.1f, 3.1f) }, G.transform);
            f.topOffset = 0f;
            BuilderSystem.Refresh(w, true);
            BuilderSystem.Refresh(f, true);
            var wallGo = w.gameObject;
            var floorGo = f.gameObject;
            Assert.Greater(Facing(wallGo, Vector3.down, 0f), 0, "the wall has a bottom before");
            int floorBefore = Triangles(floorGo);
            var report = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions());
            Assert.Greater(report.hiddenFaces, 0);
            Assert.AreEqual(0, Facing(wallGo, Vector3.down, 0f), "the wall's bottom is gone");
            Assert.AreEqual(floorBefore, Triangles(floorGo), "the floor keeps its top (only partly under the wall)");
            Assert.Greater(Facing(wallGo, Vector3.up, 3f), 0, "the wall keeps its top");
        }

        [Test]
        public void HiddenFaces_OnlyBetweenOneBuildingsParts_InEveryCell()
        {
            // 20 m long: its bottom spans several 4 m cells
            var w = PartOps.CreateWall(new[] { P(0, 0), P(20, 0), P(20, 3), P(0, 3) }, true, G.transform, 0.2f);
            var f = PartOps.CreateFloor(new[] { P(-0.1f, -0.1f), P(20.1f, -0.1f), P(20.1f, 3.1f), P(-0.1f, 3.1f) }, G.transform);
            f.topOffset = 0f;
            var other = LevelOps.CreateBuilding("Other Building", Vector3.zero);
            try
            {
                other.GetLevels()[0].height = 3f;
                LevelOps.Restack(other);
                var w2 = PartOps.CreateWall(new[] { P(30, 0), P(34, 0), P(34, 3), P(30, 3) }, true, other.GetLevels()[0].transform, 0.2f);
                // this building's floor under the other building's wall
                var f2 = PartOps.CreateFloor(new[] { P(29.9f, -0.1f), P(34.1f, -0.1f), P(34.1f, 3.1f), P(29.9f, 3.1f) }, G.transform);
                f2.topOffset = 0f;
                BuilderSystem.RefreshAll(true);
                var wallGo = w.gameObject;
                var otherWallGo = w2.gameObject;
                Assert.Greater(Facing(otherWallGo, Vector3.down, 0f), 0);
                BakeOps.Bake(new[] { b.gameObject, other.gameObject }, new BakeOptions());
                Assert.AreEqual(0, Facing(wallGo, Vector3.down, 0f), "a long wall on its building's floor: its bottom is gone all along");
                Assert.Greater(Facing(otherWallGo, Vector3.down, 0f), 0, "a wall on another building's floor keeps its bottom");
            }
            finally { if (other != null) Object.DestroyImmediate(other.gameObject); }
        }

        [Test]
        public void Bake_GlassAndRailingsAreNoOccluders_And16BitIndices()
        {
            var w = PartOps.CreateWall(new[] { P(0, 0), P(4, 0) }, false, G.transform, 0.2f);
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = new Vector3(2f, 1f, 0f);
            var o = go.AddComponent<BuilderOpening>();
            var m = OpeningOps.AddModel(o);
            var glass = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { renderQueue = 3000, name = "Test Glass" };
            m.glassMaterial = glass;
            var r = RailingOps.Create(new[] { P(0, 2), P(3, 2) }, false, G.transform, Vector3.zero);
            BuilderSystem.Refresh(w, true);
            BuilderSystem.Refresh(m, true);
            BuilderSystem.Refresh(r, true);
            var wallGo = w.gameObject; var railGo = r.gameObject;
            BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { markStatic = true });
            var flags = GameObjectUtility.GetStaticEditorFlags(wallGo);
            Assert.IsTrue((flags & StaticEditorFlags.OccluderStatic) != 0, "a wall occludes");
            Assert.IsTrue((GameObjectUtility.GetStaticEditorFlags(go) & StaticEditorFlags.OccluderStatic) == 0, "a window does not");
            Assert.IsTrue((GameObjectUtility.GetStaticEditorFlags(railGo) & StaticEditorFlags.OccluderStatic) == 0, "nor a railing");
            Assert.IsTrue((GameObjectUtility.GetStaticEditorFlags(go) & StaticEditorFlags.OccludeeStatic) != 0, "but it can be hidden");
            Object.DestroyImmediate(glass);
        }

        [Test]
        public void Combine_Uses16BitIndices_WhenTheyReach()
        {
            PartOps.CreateWall(new[] { P(0, 0), P(4, 0) }, false, G.transform, 0.2f);
            var results = BakeOps.Bake(new[] { b.gameObject }, new BakeOptions { combine = CombineMode.ByLevel });
            var merged = b.GetComponentsInChildren<MeshFilter>().First(mf => mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Baked") && mf.name.Contains("Combined"));
            Assert.AreEqual(IndexFormat.UInt16, merged.sharedMesh.indexFormat);
        }

        [Test]
        public void SmallParts_CastNoShadows_WhenTurnedOff()
        {
            var s = BuilderSettings.instance;
            bool saved = s.detailShadows;
            try
            {
                var r = RailingOps.Create(new[] { P(0, 0), P(3, 0) }, false, G.transform, Vector3.zero);
                var w = PartOps.CreateWall(new[] { P(0, 2), P(4, 2) }, false, G.transform, 0.2f);
                s.detailShadows = false;
                BuilderSystem.Refresh(r);
                BuilderSystem.Refresh(w);
                Assert.AreEqual(ShadowCastingMode.Off, r.GetComponent<MeshRenderer>().shadowCastingMode, "a railing: off");
                Assert.AreEqual(ShadowCastingMode.On, w.GetComponent<MeshRenderer>().shadowCastingMode, "a wall: still on");
                s.detailShadows = true;
                BuilderSystem.Refresh(r);
                Assert.AreEqual(ShadowCastingMode.On, r.GetComponent<MeshRenderer>().shadowCastingMode);
            }
            finally { s.detailShadows = saved; }
        }

        [Test]
        public void WhileDragging_OnlyTheSelectionIsRebuilt_TheRestOnRelease()
        {
            var a = PartOps.CreateWall(new[] { P(0, 0), P(4, 0) }, false, G.transform, 0.2f);
            var c = PartOps.CreateWall(new[] { P(0, 3), P(4, 3) }, false, G.transform, 0.2f);
            BuilderSystem.RefreshAll();
            Vector3[] Points(BuilderWall w) => w.GetComponent<MeshFilter>().sharedMesh.vertices;
            var aWas = Points(a);
            var cWas = Points(c);
            try
            {
                Selection.activeGameObject = a.gameObject;
                GUIUtility.hotControl = 12345;
                a.thickness = 0.4f;
                c.thickness = 0.4f;
                BuilderSystem.RefreshAll();
                Assert.IsFalse(Points(a).SequenceEqual(aWas), "the selected wall follows the drag");
                Assert.IsTrue(Points(c).SequenceEqual(cWas), "the other waits");
                GUIUtility.hotControl = 0;
                BuilderSystem.RefreshAll();
                Assert.IsFalse(Points(c).SequenceEqual(cWas), "and is rebuilt on release");
            }
            finally { Selection.activeGameObject = null; }
        }

        [Test]
        public void LightmapUvs_WaitWhileDragging()
        {
            if (!BuilderSettings.instance.lightmapUvs) Assert.Ignore("lightmap UVs are off in this project");
            var w = PartOps.CreateWall(new[] { P(0, 0), P(4, 0) }, false, G.transform, 0.2f);
            var mesh = w.GetComponent<MeshFilter>().sharedMesh;
            Assert.Greater(mesh.uv2.Length, 0, "unwrapped at once when nothing is dragged");
            GUIUtility.hotControl = 12345;
            w.thickness = 0.317f; // no other wall is built so (it would lend its mesh, already unwrapped)
            BuilderSystem.Refresh(w);
            Assert.IsTrue(LightmapUvs.Waiting(w.GetComponent<MeshFilter>().sharedMesh), "waits while dragging");
            GUIUtility.hotControl = 0;
            LightmapUvs.Finish();
            Assert.IsFalse(LightmapUvs.Waiting(w.GetComponent<MeshFilter>().sharedMesh));
            Assert.Greater(w.GetComponent<MeshFilter>().sharedMesh.uv2.Length, 0, "then unwrapped");
        }
    }
}
