using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M7.9e (G19): wall and opening styles on 3.0 parts: the user's changes kept unless every override is to go.</summary>
    public class PlanStyleTests
    {
        const string Folder = "Assets/__BBStyleTests";
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            DirectEdit.ClearSelection();
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            AssetDatabase.DeleteAsset(Folder);
        }

        Material Mat(string name) { var m = new Material(Shader.Find("Standard")) { name = name }; made.Add(m); return m; }
        T Asset<T>() where T : ScriptableObject { var s = ScriptableObject.CreateInstance<T>(); made.Add(s); return s; }

        BuildingData House(float x)
        {
            var list = new List<GameObject>();
            var d = PlanStairsTests.House(list, x, 8f, 6f, 1);
            made.AddRange(list);
            return d;
        }

        [Test]
        public void OnAWallNeverStyled_ItsSettingsTakeTheStyle_TheMaterialsItHasStay_UnlessAllGo()
        {
            var d = House(7000f);
            var mine = Mat("Mine");
            var front = Mat("Front"); var back = Mat("Back");
            var id = d.Plan.walls[0].id;
            Assert.IsTrue(PlanFields.Commit(d, "Mine", q => { q.walls[0].frontMaterial = mine; q.walls[0].faces.Add(new PlanFace { edge = q.walls[0].corners[0].edge, material = mine }); }));
            var s = Asset<WallStyle>();
            s.thickness = 0.35f; s.frontMaterial = front; s.backMaterial = back; s.skirting = true;
            Undo.IncrementCurrentGroup();
            Assert.IsNull(PlanStyles.Apply(d, s, new[] { id }, false, out int kept));
            var w = d.Plan.walls[0];
            Assert.AreEqual(0.35f, w.thickness, 1e-5f);
            Assert.AreSame(mine, w.frontMaterial, "the material they gave it");
            Assert.AreSame(back, w.backMaterial, "an empty one: the style's");
            Assert.AreEqual(1, w.faces.Count, "its painted face");
            Assert.AreEqual(1, w.mouldings.Count, "the style's skirting");
            Assert.AreSame(s, w.style);
            Assert.AreEqual(1, kept);
            Undo.PerformUndo();
            Assert.AreEqual(0.2f, d.Plan.walls[0].thickness, 1e-5f, "one Undo step");

            Assert.IsNull(PlanStyles.Apply(d, s, new[] { id }, true, out _));
            w = d.Plan.walls[0];
            Assert.AreSame(front, w.frontMaterial, "every override replaced");
            Assert.AreEqual(0, w.faces.Count);
        }

        [Test]
        public void OnAStyledWall_WhatTheUserChangedSinceStays_TheRestTakesTheNewStyle()
        {
            var d = House(7040f);
            var a = Asset<WallStyle>(); a.thickness = 0.2f; a.frontMaterial = Mat("A front"); a.backMaterial = Mat("A back");
            var b = Asset<WallStyle>(); b.thickness = 0.3f; b.frontMaterial = Mat("B front"); b.backMaterial = Mat("B back");
            var id = d.Plan.walls[0].id;
            Assert.IsNull(PlanStyles.Apply(d, a, new[] { id }, false, out _));
            var mine = Mat("Mine");
            Assert.IsTrue(PlanFields.Commit(d, "Mine", q => { q.walls[0].thickness = 0.25f; q.walls[0].backMaterial = mine; }));
            Assert.IsNull(PlanStyles.Apply(d, b, new[] { id }, false, out int kept));
            var w = d.Plan.walls[0];
            Assert.AreEqual(0.25f, w.thickness, 1e-5f, "theirs");
            Assert.AreSame(mine, w.backMaterial, "theirs");
            Assert.AreSame(b.frontMaterial, w.frontMaterial, "still the last style's: the new one's");
            Assert.AreEqual(2, kept);
        }

        [Test]
        public void OnAnOpening_TheUsersWidthAndModelSettingsStay_TheStylesTrimComes()
        {
            var d = House(7080f);
            var w = d.Plan.walls[0];
            PartId win = PartId.None;
            var a = Asset<OpeningStyle>(); a.kind = OpeningKind.Window; a.width = 1.2f; a.height = 1.2f; a.model = StyleModel.Generated;
            Assert.IsTrue(PlanFields.Commit(d, "Window", q =>
            {
                win = BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 3f, 1.2f, 1.2f, 0.9f, OpeningKind.Window);
                q.openings[0] = PlanOpeningPlace.From(a, q.openings[0]);
            }));
            Assert.AreSame(a, d.Plan.openings[0].style, "placed with it");
            Assert.IsTrue(PlanFields.Commit(d, "Mine", q => { var o = q.openings[0]; o.width = 1.5f; o.model.sashAngle = 30f; q.openings[0] = o; }));
            var b = Asset<OpeningStyle>(); b.kind = OpeningKind.Window; b.width = 1f; b.height = 1.4f; b.trim = true; b.trimWidth = 0.1f; b.model = StyleModel.Generated; b.columns = 3;
            Assert.IsNull(PlanStyles.Apply(d, b, new[] { win }, false, out _));
            var r = d.Plan.openings[0];
            Assert.AreEqual(1.5f, r.width, 1e-5f, "theirs");
            Assert.AreEqual(1.4f, r.height, 1e-5f);
            Assert.IsTrue(r.trim);
            Assert.AreEqual(3, r.model.columns);
            Assert.AreEqual(30f, r.model.sashAngle, 1e-4f, "a model setting styles do not have");
            Assert.AreEqual(3f, r.along, 1e-5f, "where it is");
            Assert.IsNull(PlanStyles.Apply(d, b, new[] { win }, true, out _));
            Assert.AreEqual(1f, d.Plan.openings[0].width, 1e-5f);
        }

        [Test]
        public void NewFromSelected_SavesA30WallAndOpening()
        {
            var d = House(7120f);
            var front = Mat("Front");
            Assert.IsTrue(PlanFields.Commit(d, "Set", q => { q.walls[0].thickness = 0.33f; q.walls[0].frontMaterial = front; }));
            var ws = PlanStyles.Capture(d.Plan.walls[0], Folder + "/Wall.asset");
            Assert.IsTrue(AssetDatabase.Contains(ws));
            Assert.AreEqual(0.33f, ws.thickness, 1e-5f);
            var w = d.Plan.walls[0];
            Assert.IsTrue(PlanFields.Commit(d, "Door", q => BuildingPlanOps.AddOpening(q, w.id, w.corners[0].edge, 2f, 0.9f, 2.1f, 0f, OpeningKind.Door)));
            var os = PlanStyles.Capture(d.Plan, d.Plan.openings[0], Folder + "/Door.asset");
            Assert.AreEqual(OpeningKind.Door, os.kind);
            Assert.AreEqual(0.9f, os.width, 1e-5f);
        }

        [Test]
        public void AnOldPlan_HasNoStyles_AndStillLoads()
        {
            var d = House(7160f);
            var json = JsonUtility.ToJson(d.Plan).Replace("\"style\":", "\"oldStyle\":");
            var p = JsonUtility.FromJson<BuildingPlan>(json);
            Assert.IsNull(p.walls[0].style);
            Assert.IsTrue(BuildingPlanOps.Validate(p));
        }
    }
}
