using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Per level hide, lock and ghost; presets that keep a part's shape; per part texture tiling.</summary>
    public class WorkflowTests
    {
        Building b;

        [SetUp]
        public void SetUp()
        {
            b = LevelOps.CreateBuilding("Workflow Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.AddLevel(b, true);
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            if (b != null)
            {
                foreach (var l in b.GetLevels()) { LevelOps.SetHidden(l, false); LevelOps.SetLocked(l, false); }
                Object.DestroyImmediate(b.gameObject);
            }
        }

        BuilderWall Wall(BuildingLevel l, params Vector2[] pts) =>
            PartOps.CreateWall(pts.Select(p => new PlanPoint(p)).ToList(), false, l.transform, 0.2f);

        [Test]
        public void Levels_HideLockAndGhost_OneAtATime()
        {
            var g = b.GetLevels()[0];
            var u = b.GetLevels()[1];
            LevelOps.SetHidden(u, true);
            Assert.IsTrue(LevelOps.IsHidden(u));
            Assert.IsFalse(LevelOps.IsHidden(g), "only that level");

            LevelOps.SetLocked(g, true);
            Assert.IsTrue(LevelOps.IsLocked(g));
            Assert.IsFalse(LevelOps.IsLocked(u));
            LevelOps.SetLocked(g, false);
            Assert.IsFalse(LevelOps.IsLocked(g));

            LevelOps.SetHidden(u, false);
            LevelOps.SetGhost(u, true);
            Assert.IsTrue(LevelOps.IsGhost(u) && LevelOps.IsHidden(u), "a ghost is hidden and drawn as outlines");
            LevelOps.SetHidden(u, false);
            Assert.IsFalse(LevelOps.IsGhost(u), "showing a level ends its ghost");
            Assert.IsFalse(LevelOps.IsHidden(u));
        }

        [Test]
        public void Preset_CopiesSettings_NotTheShape()
        {
            var g = b.GetLevels()[0];
            var source = Wall(g, new Vector2(0, 0), new Vector2(4, 0), new Vector2(4, 3));
            var mat = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit")) { name = "Preset Test" };
            try
            {
                source.thickness = 0.4f;
                source.frontMaterial = mat;
                source.autoJoin = false;
                source.zones.Add(new MaterialZone { from = 1f, to = 3f, material = mat });
                var target = Wall(g, new Vector2(10, 0), new Vector2(12, 0));
                var preset = new Preset(source);
                Assert.IsTrue(PresetOps.Fits(preset, target));
                PresetOps.Apply(preset, target);
                Assert.AreEqual(0.4f, target.thickness, 1e-5f);
                Assert.AreSame(mat, target.frontMaterial);
                Assert.IsFalse(target.autoJoin);
                Assert.AreEqual(2, target.points.Count, "its own corners");
                Assert.IsEmpty(target.zones, "zones belong to a wall's own length");
                Assert.AreEqual(new Vector2(10, 0), target.points[0].position);
                Assert.IsFalse(PresetOps.Fits(preset, b.GetLevels()[0]), "a wall preset is not for other parts");
                Object.DestroyImmediate(preset);
            }
            finally { Object.DestroyImmediate(mat); }
        }

        [Test]
        public void PartTiling_ScalesTurnsAndMovesTheTexture()
        {
            var f = PartOps.CreateFloor(new[] { new PlanPoint(new Vector2(0, 0)), new PlanPoint(new Vector2(4, 0)), new PlanPoint(new Vector2(4, 4)), new PlanPoint(new Vector2(0, 4)) },
                b.GetLevels()[0].transform);
            BuilderSystem.Refresh(f, true);
            Vector2 Extent()
            {
                var uv = f.GetComponent<MeshFilter>().sharedMesh.uv;
                return new Vector2(uv.Max(q => q.x) - uv.Min(q => q.x), uv.Max(q => q.y) - uv.Min(q => q.y));
            }
            Vector2 plain = Extent();
            var t = f.gameObject.AddComponent<BuilderUv>();
            t.scale = new Vector2(2f, 2f);
            BuilderSystem.Refresh(f);
            Assert.AreEqual(plain.x * 0.5f, Extent().x, 1e-3f, "twice as big: half the repeats");
            t.scale = new Vector2(1f, 4f);
            BuilderSystem.Refresh(f);
            Assert.AreEqual(plain.x, Extent().x, 1e-3f);
            Assert.AreEqual(plain.y * 0.25f, Extent().y, 1e-3f, "each direction on its own");
            t.scale = Vector2.one;
            t.offset = new Vector2(0.5f, 0f);
            BuilderSystem.Refresh(f);
            Assert.AreEqual(plain.x, Extent().x, 1e-3f, "moving does not stretch");
            Object.DestroyImmediate(t);
            BuilderSystem.Refresh(f);
            Assert.AreEqual(plain.x, Extent().x, 1e-4f, "removed: as before");
        }
    }
}
