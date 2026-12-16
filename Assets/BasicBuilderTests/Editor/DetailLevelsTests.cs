using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>The detail levels a camera wants (decided only: nothing drawn differently yet).</summary>
    public class DetailLevelsTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        SpatialGrid<GameObject> index;
        Camera cam;

        [SetUp]
        public void SetUp()
        {
            index = new SpatialGrid<GameObject>(50f);
            var go = new GameObject("Detail Camera");
            made.Add(go);
            cam = go.AddComponent<Camera>();
            cam.farClipPlane = 2000f;
            cam.transform.SetPositionAndRotation(new Vector3(0f, 2f, 0f), Quaternion.LookRotation(Vector3.forward));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        Building House(float z)
        {
            var go = new GameObject("House at " + z);
            made.Add(go);
            go.transform.position = new Vector3(0f, 0f, z);
            index.Register(go, new Bounds(new Vector3(0f, 4f, z), new Vector3(10f, 8f, 10f)));
            return go.AddComponent<Building>();
        }

        [Test]
        public void Next_StaysNearALimit_AndChangesPastTheMargin()
        {
            Assert.AreEqual(Detail.Full, DetailView.Next(Detail.Full, 45f), "45 m: not yet past 46");
            Assert.AreEqual(Detail.Exterior, DetailView.Next(Detail.Full, 47f));
            Assert.AreEqual(Detail.Exterior, DetailView.Next(Detail.Exterior, 35f), "35 m: not yet within 34");
            Assert.AreEqual(Detail.Full, DetailView.Next(Detail.Exterior, 33f));
            Assert.AreEqual(Detail.Distant, DetailView.Next(Detail.Full, 400f), "several levels at once");
            Assert.AreEqual(Detail.Full, DetailView.Next(Detail.Distant, 5f));
        }

        [Test]
        public void ACamera_WantsLessFurtherAway_TheSelectedInFull_AndNothingForWhatItNeverSaw()
        {
            Building near = House(20f), mid = House(85f), far = House(205f), farthest = House(500f), behind = House(-60f), chosen = House(600f);
            var view = new DetailView(new SimulatedDetail());
            view.Evaluate(cam, index, new HashSet<Building> { chosen });
            Assert.AreEqual(Detail.Full, view.WantedOf(near));
            Assert.AreEqual(Detail.Exterior, view.WantedOf(mid));
            Assert.AreEqual(Detail.Proxy, view.WantedOf(far));
            Assert.AreEqual(Detail.Distant, view.WantedOf(farthest));
            Assert.AreEqual(Detail.Full, view.WantedOf(chosen), "selected: full however far");
            Assert.AreEqual(Detail.Full, view.WantedOf(behind), "never seen: left as it is");
            Assert.AreEqual(3, view.Pending, "mid, far and farthest change; near and the selected one do not");
            view.Process(1000.0);
            Assert.AreEqual(0, view.Pending);
            Assert.AreEqual(Detail.Proxy, view.LevelOf(far));
            Assert.AreEqual(3, view.stats.transitions);
        }

        [Test]
        public void TheQueue_MovesOneAtLeastEachTime_AndDropsWhatIsNoLongerWanted()
        {
            var houses = new[] { House(85f), House(90f), House(95f) };
            var view = new DetailView(new SimulatedDetail());
            view.Evaluate(cam, index, new HashSet<Building>());
            Assert.AreEqual(3, view.Pending);
            view.Process(0.0);
            Assert.AreEqual(2, view.Pending, "no time at all: still one");
            Assert.AreEqual(Detail.Exterior, view.LevelOf(houses[0]), "the nearest first");

            // the camera comes up to them before the rest changed: they are wanted in full again, and nothing is left to do
            // for the two still in full; the one that changed must come back
            cam.transform.position = new Vector3(0f, 2f, 60f);
            Assert.IsTrue(view.NeedsLook(cam, 1.0));
            view.Evaluate(cam, index, new HashSet<Building>(), 1.0);
            Assert.AreEqual(1, view.Pending);
            view.Process(1000.0);
            foreach (var h in houses) Assert.AreEqual(Detail.Full, view.LevelOf(h));
            Assert.IsFalse(view.NeedsLook(cam, 2.0), "the camera did not move since");
        }

        [Test]
        public void TheCamera_IsFollowedInSteps_AndNotTooOften()
        {
            House(85f);
            var view = new DetailView(new SimulatedDetail());
            view.Evaluate(cam, index, new HashSet<Building>(), 10.0);
            cam.transform.position += Vector3.forward * 1f;
            Assert.IsFalse(view.NeedsLook(cam, 11.0), "1 m: not a step yet");
            cam.transform.position += Vector3.forward * 1.5f;
            Assert.IsFalse(view.NeedsLook(cam, 10.05), "a step, but too soon after the last look");
            Assert.IsTrue(view.NeedsLook(cam, 10.2), "and once the time is up, even if it stopped meanwhile");
            view.Evaluate(cam, index, new HashSet<Building>(), 10.2);
            cam.transform.rotation = Quaternion.Euler(0f, 4f, 0f);
            Assert.IsTrue(view.NeedsLook(cam, 10.4), "turned 4 degrees");
            view.Evaluate(cam, index, new HashSet<Building>(), 10.4);
            view.MarkDirty();
            Assert.IsTrue(view.NeedsLook(cam, 10.41), "something changed: at once");
        }

        [Test]
        public void ABigBuilding_CountsAsNearer_ThanAHouseAtTheSameDistance()
        {
            var b = new Bounds(new Vector3(0f, 4f, 100f), new Vector3(10f, 8f, 10f));
            var big = new Bounds(new Vector3(0f, 15f, 100f), new Vector3(40f, 30f, 40f));
            Assert.Less(DetailView.DistanceOf(cam, big), DetailView.DistanceOf(cam, b));
        }

        [Test]
        public void AnOrthographicCamera_GoesByHowMuchItShows()
        {
            var h = House(20f);
            cam.orthographic = true;
            cam.orthographicSize = 300f;
            var view = new DetailView(new SimulatedDetail());
            view.Evaluate(cam, index, new HashSet<Building>());
            Assert.AreEqual(Detail.Distant, view.WantedOf(h), "a 600 m tall view: every house is small");
            cam.orthographicSize = 10f;
            view.Evaluate(cam, index, new HashSet<Building>());
            Assert.AreEqual(Detail.Full, view.WantedOf(h));
        }
    }
}
