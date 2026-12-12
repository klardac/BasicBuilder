using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BasicBuilder.Tests
{
    /// <summary>Mirroring parts by their settings (and other objects by scale), and arrays of copies.</summary>
    public class MirrorArrayTests
    {
        readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o is Component c ? c.gameObject : o);
            created.Clear();
            ArrayOps.UpdateAll(); // copies of arrays that are gone go too
        }

        BuilderWall Wall(bool closed, params Vector2[] pts)
        {
            var w = PartOps.CreateWall(pts.Select(p => new PlanPoint(p)).ToList(), closed, null, 0.2f);
            created.Add(w.gameObject);
            return w;
        }

        static BuilderOpening Window(BuilderWall w, float x, float z)
        {
            var go = new GameObject("Window");
            go.transform.SetParent(w.transform, false);
            go.transform.position = new Vector3(x, 0.9f, z);
            var o = go.AddComponent<BuilderOpening>();
            o.width = 1f;
            BuilderSystem.Refresh(w, true);
            return o;
        }

        static IEnumerable<Vector3> Corners(BuilderWall w) => w.points.Select(p => w.transform.TransformPoint(new Vector3(p.position.x, 0f, p.position.y)));

        [Test]
        public void AMirroredWall_IsMirroredByItsCorners()
        {
            var w = Wall(false, new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 3f));
            MirrorOps.Mirror(new[] { w.gameObject }, new Vector3(5f, 0f, 0f), Vector3.right, false);
            Assert.AreEqual(Vector3.one, w.transform.localScale, "no negative scale");
            var c = Corners(w).ToList();
            CollectionAssert.AreEquivalent(new[] { 10f, 6f, 6f }, c.Select(p => Mathf.Round(p.x * 1000f) / 1000f));
            var room = Wall(true, new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 3f), new Vector2(0f, 3f));
            MirrorOps.Mirror(new[] { room.gameObject }, Vector3.zero, Vector3.forward, false);
            Assert.Greater(PlanOps.Area(room.points), 0f, "a room's walls still face out");
        }

        [Test]
        public void AMirrorCopy_OfAPlainObject_HasANegativeScale()
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(g);
            g.transform.position = new Vector3(1f, 0f, 0f);
            var copy = MirrorOps.Mirror(new[] { g }, Vector3.zero, Vector3.right, true).Single();
            created.Add(copy);
            Assert.AreEqual(-1f, copy.transform.position.x, 1e-4f);
            Assert.AreEqual(-1f, copy.transform.localScale.x * Mathf.Sign(Vector3.Dot(copy.transform.right, Vector3.right)), 1e-4f);
            Assert.AreEqual(1f, g.transform.position.x, 1e-4f, "the original stays");
        }

        [Test]
        public void BuildingParts_AreNotMirroredUpsideDown()
        {
            var w = Wall(false, new Vector2(0f, 0f), new Vector2(4f, 0f));
            LogAssert.Expect(LogType.Warning, new Regex("upside down"));
            MirrorOps.Mirror(new[] { w.gameObject }, Vector3.up, Vector3.up, false);
            Assert.AreEqual(Vector3.zero, w.transform.position);
        }

        [Test]
        public void MirroredStairs_TurnTheOtherWay()
        {
            var st = StairOps.Create(StairPreset.LShape, null, Vector3.zero);
            created.Add(st.gameObject);
            MirrorOps.Mirror(new[] { st.gameObject }, Vector3.zero, Vector3.right, false);
            Assert.AreEqual(StairTurn.Right, st.modules[1].turn);
        }

        [Test]
        public void AMirroredWindow_GoesToTheWallFacingIt()
        {
            Wall(false, new Vector2(-3f, -2f), new Vector2(3f, -2f));
            var back = Wall(false, new Vector2(3f, 2f), new Vector2(-3f, 2f));
            var front = created[0] as GameObject;
            var o = Window(front.GetComponent<BuilderWall>(), 1f, -2f);
            MirrorOps.Mirror(new[] { o.gameObject }, Vector3.zero, Vector3.forward, false);
            Assert.AreEqual(back.transform, o.transform.parent);
            Assert.AreEqual(2f, o.transform.position.z, 1e-3f);
        }

        [Test]
        public void AnArray_LaysOutCopies_AndFollowsTheOriginal()
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(g);
            var a = g.AddComponent<BuilderArray>();
            a.count = 3;
            a.spacing = 2f;
            ArrayOps.UpdateAll();
            var copies = Object.FindObjectsByType<BuilderArrayCopy>(FindObjectsSortMode.None).Where(c => c.source == a).OrderBy(c => c.index).ToList();
            Assert.AreEqual(2, copies.Count);
            Assert.AreEqual(4f, copies[1].transform.position.x, 1e-4f);
            Assert.IsNull(copies[0].GetComponent<BuilderArray>(), "a copy has no array of its own");
            a.count = 5;
            new GameObject("Detail").transform.SetParent(g.transform, false);
            ArrayOps.UpdateAll();
            copies = Object.FindObjectsByType<BuilderArrayCopy>(FindObjectsSortMode.None).Where(c => c.source == a).ToList();
            Assert.AreEqual(4, copies.Count);
            Assert.IsTrue(copies.All(c => c.transform.Find("Detail") != null), "the copies follow a change to the original");
            a.mode = ArrayMode.Grid; a.count = 2; a.countB = 2; a.axisB = ArrayAxis.Z;
            ArrayOps.UpdateAll();
            Assert.AreEqual(3, Object.FindObjectsByType<BuilderArrayCopy>(FindObjectsSortMode.None).Count(c => c.source == a));
            a.mode = ArrayMode.Path; a.spacing = 1f; a.path = new List<Vector3> { new Vector3(4f, 0f, 0f) };
            ArrayOps.UpdateAll();
            Assert.AreEqual(4, Object.FindObjectsByType<BuilderArrayCopy>(FindObjectsSortMode.None).Count(c => c.source == a));
            var kept = Object.FindObjectsByType<BuilderArrayCopy>(FindObjectsSortMode.None).Where(c => c.source == a).Select(c => c.gameObject).ToList();
            created.AddRange(kept);
            ArrayOps.Apply(a);
            Assert.IsTrue(kept.All(k => k != null && k.GetComponent<BuilderArrayCopy>() == null), "Apply frees the copies");
            Assert.IsNull(g.GetComponent<BuilderArray>());
        }

        [Test]
        public void FillWall_SpreadsWindowsBetweenTheMargins()
        {
            var w = Wall(false, new Vector2(0f, 0f), new Vector2(10f, 0f));
            var o = Window(w, 3f, 0f);
            var a = o.gameObject.AddComponent<BuilderArray>();
            a.mode = ArrayMode.FillWall;
            a.count = 4;
            ArrayOps.UpdateAll();
            var xs = w.GetComponentsInChildren<BuilderOpening>().Select(x => Mathf.Round(x.transform.position.x * 100f) / 100f).OrderBy(x => x).ToList();
            CollectionAssert.AreEqual(new[] { 1.5f, 3.83f, 6.17f, 8.5f }, xs, "1 m from each end to the windows' edges");
            Assert.AreEqual(1.5f, o.transform.position.x, 1e-3f, "the original is the first");
            a.fitByCount = false;
            a.spacing = 2f;
            ArrayOps.UpdateAll();
            xs = w.GetComponentsInChildren<BuilderOpening>().Select(x => Mathf.Round(x.transform.position.x * 100f) / 100f).OrderBy(x => x).ToList();
            CollectionAssert.AreEqual(new[] { 2f, 4f, 6f, 8f }, xs, "as many as fit, in the middle");
        }

        [Test]
        public void AWindowArray_RunsAlongItsWall_AndLeavesOutWhatDoesNotFit()
        {
            var w = Wall(false, new Vector2(0f, 0f), new Vector2(6f, 0f));
            var o = Window(w, 1f, 0f);
            var a = o.gameObject.AddComponent<BuilderArray>();
            a.count = 5;
            a.spacing = 2f;
            ArrayOps.UpdateAll();
            var copies = w.GetComponentsInChildren<BuilderArrayCopy>().ToList();
            Assert.AreEqual(2, copies.Count);
            Assert.AreEqual(2, a.leftOut);
            CollectionAssert.AreEquivalent(new[] { 3f, 5f }, copies.Select(c => Mathf.Round(c.transform.position.x * 1000f) / 1000f));
            // a grid up the wall: rows over each other are not in each other's way
            w.autoHeight = false; w.height = 6f;
            a.mode = ArrayMode.Grid; a.count = 2; a.countB = 2; a.axisB = ArrayAxis.Y; a.spacingB = 2.5f;
            BuilderSystem.Refresh(w, true);
            ArrayOps.UpdateAll();
            Assert.AreEqual(3, w.GetComponentsInChildren<BuilderArrayCopy>().Length);
            Assert.AreEqual(0, a.leftOut);
            BuilderSystem.RefreshAll(true);
            foreach (var c in copies) Assert.IsFalse(BuilderSystem.OpeningIssues.ContainsKey(c.GetComponent<BuilderOpening>().GetInstanceID()), "every copy cuts the wall");
        }
    }
}
