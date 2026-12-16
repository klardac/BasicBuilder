using System.Collections;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>Performance Mode: the insides left out only where no view wants them, and only what it switched off drawn again.</summary>
    public class PerformanceModeTests
    {
        Building b;
        BuilderWall partition;
        GameObject door;

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            InsideVisibility.ShowAll();
            b = LevelOps.CreateBuilding("Performance Mode House", new Vector3(300f, 0f, 0f));
            var level = b.GetLevels()[0];
            RoomLayout.Create(level.transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            partition = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(0.8f, 2f)), new PlanPoint(new Vector2(3.2f, 2f)) }, false, level.transform, 0.1f, "Partition");
            door = new GameObject("Door");
            door.transform.SetParent(partition.transform, false);
            door.transform.localPosition = new Vector3(2f, 0f, 2f);
            var o = door.AddComponent<BuilderOpening>();
            o.kind = OpeningKind.Door; o.width = 0.8f; o.height = 2f;
            // something drawn on the door, as a door model is
            door.AddComponent<MeshFilter>();
            door.AddComponent<MeshRenderer>();
            BuilderSystem.RefreshAll();
        }

        [TearDown]
        public void TearDown()
        {
            InsideVisibility.ShowAll();
            if (b != null) Object.DestroyImmediate(b.gameObject);
            Undo.ClearAll();
        }

        static bool Hidden(GameObject g)
        {
            var rs = g.GetComponents<Renderer>();
            Assert.Greater(rs.Length, 0, g.name + " draws something");
            return rs.All(r => r.forceRenderingOff);
        }

        BuilderWall AnOuterWall() => b.GetComponentsInChildren<BuilderWall>().First(w => w != partition);

        [Test]
        public void AFarBuilding_HasItsInsidesLeftOut_NotItsOuterWalls_AndBackWhenNear()
        {
            InsideVisibility.Set(1, b, Detail.Exterior);
            Assert.IsTrue(Hidden(partition.gameObject), "the inside wall");
            Assert.IsTrue(Hidden(door), "and its door");
            Assert.IsFalse(Hidden(AnOuterWall().gameObject), "an outer wall stays");
            Assert.Greater(InsideVisibility.HiddenCount, 0);
            InsideVisibility.Set(1, b, Detail.Full);
            Assert.IsFalse(Hidden(partition.gameObject));
            Assert.IsFalse(Hidden(door));
            Assert.AreEqual(0, InsideVisibility.HiddenCount);
        }

        [Test]
        public void OneViewNearIsEnough_AndAClosedViewNoLongerCounts()
        {
            InsideVisibility.Set(1, b, Detail.Distant);
            InsideVisibility.Set(2, b, Detail.Full);
            Assert.IsFalse(Hidden(partition.gameObject), "view 2 is near it");
            InsideVisibility.ForgetView(2);
            Assert.IsTrue(Hidden(partition.gameObject), "only view 1 is left, far from it");
        }

        [Test]
        public void WhatSomeoneElseSwitchedOff_StaysOff()
        {
            var r = door.GetComponent<Renderer>();
            r.forceRenderingOff = true;
            InsideVisibility.Set(1, b, Detail.Proxy);
            InsideVisibility.Set(1, b, Detail.Full);
            Assert.IsTrue(r.forceRenderingOff, "off before: not switched on by Performance Mode");
            Assert.IsFalse(Hidden(partition.gameObject));
            InsideVisibility.Set(1, b, Detail.Proxy);
            InsideVisibility.ShowAll();
            Assert.IsTrue(r.forceRenderingOff, "not even when everything is drawn again");
            r.forceRenderingOff = false;
        }

        [Test]
        public void InteriorViewAndPerformanceMode_KeepARendererOffWhileEitherWantsIt()
        {
            var r = partition.GetComponent<Renderer>();
            Assert.IsTrue(RenderingOff.Hold(r), "Interior View");
            InsideVisibility.Set(1, b, Detail.Exterior);
            InsideVisibility.Set(1, b, Detail.Full);
            Assert.IsTrue(r.forceRenderingOff, "Performance Mode is done with it, Interior View is not");
            InsideVisibility.Set(1, b, Detail.Exterior);
            RenderingOff.Release(r);
            Assert.IsTrue(r.forceRenderingOff, "now the other way round");
            InsideVisibility.Set(1, b, Detail.Full);
            Assert.IsFalse(r.forceRenderingOff);
            Assert.AreEqual(0, RenderingOff.Count);
        }

        [Test]
        public void ASavedScene_HasEverythingDrawn()
        {
            InsideVisibility.Set(1, b, Detail.Exterior);
            const string path = "Assets/__BBPerformanceModeCopy.unity";
            try
            {
                Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(b.gameObject.scene, path, true));
                var text = System.IO.File.ReadAllText(path);
                StringAssert.DoesNotContain("ForceRenderingOff: 1", text);
                Assert.IsTrue(Hidden(partition.gameObject), "still left out in the open scene");
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [UnityTest]
        public IEnumerator HidingSomething_DoesNotRebuildTheScene()
        {
            BuilderSystem.RefreshAll(true);
            // what the set-up changed is looked at first
            for (int i = 0; i < 5; i++) yield return null;
            int checkedBefore = BuilderSystem.Checked;
            SceneVisibilityManager.instance.Hide(partition.gameObject, false);
            for (int i = 0; i < 5; i++) yield return null;
            SceneVisibilityManager.instance.Show(partition.gameObject, false);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(checkedBefore, BuilderSystem.Checked, "the visibility's own asset changing is not a change to the buildings: nothing looked at; " + BuilderSystem.Why);
        }

        [Test]
        public void LeavingInsidesOut_AddsNothingToUndo()
        {
            Undo.ClearAll();
            InsideVisibility.Set(1, b, Detail.Exterior);
            Undo.PerformUndo();
            Assert.IsTrue(Hidden(partition.gameObject), "nothing was recorded for an undo to take back");
            Assert.IsNotNull(b, "and the undo took nothing else back");
        }

        [Test]
        public void ARebuiltBuilding_HasItsNewInsidesLeftOutToo()
        {
            InsideVisibility.Set(1, b, Detail.Exterior);
            var extra = new GameObject("New Inside Part");
            extra.transform.SetParent(partition.transform, false);
            extra.AddComponent<MeshFilter>();
            extra.AddComponent<MeshRenderer>();
            InsideVisibility.Touched(partition);
            // as the delayed call does
            InsideVisibility.Set(1, b, Detail.Full);
            InsideVisibility.Set(1, b, Detail.Exterior);
            Assert.IsTrue(Hidden(extra), "found again after the rebuild");
        }

        [Test]
        public void TheModeWaits_WhileTheResidentDrawerIsOn()
        {
            var was = BuilderSettings.instance.performanceMode;
            try
            {
                BuilderSettings.instance.performanceMode = true;
                string why = DetailSimulation.PausedBecause;
                if (RenderingInfo.ResidentDrawerOn) Assert.AreEqual("the GPU Resident Drawer is on", why);
                else Assert.IsNull(why);
            }
            finally { BuilderSettings.instance.performanceMode = was; }
        }
    }
}
