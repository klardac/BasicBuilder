using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Own models in openings (frame marker), wall material zones and painting a room, ramps, box colliders.</summary>
    public class RoadmapTests
    {
        Building b;
        readonly List<Object> created = new List<Object>();
        ColliderMode savedColliders;

        [SetUp]
        public void SetUp()
        {
            savedColliders = BuilderSettings.instance.colliders;
            b = LevelOps.CreateBuilding("Roadmap Test Building", Vector3.zero);
            b.GetLevels()[0].height = 3f;
            LevelOps.Restack(b);
        }

        [TearDown]
        public void TearDown()
        {
            BuilderSettings.instance.colliders = savedColliders;
            if (b != null) Object.DestroyImmediate(b.gameObject);
            foreach (var o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        BuildingLevel G => b.GetLevels()[0];

        BuilderWall Wall(bool closed, float t, params Vector2[] pts) =>
            PartOps.CreateWall(pts.Select(p => new PlanPoint(p)).ToList(), closed, G.transform, t);

        Material Mat(string name)
        {
            var m = new Material(Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            created.Add(m);
            return m;
        }

        BuilderOpening Opening(BuilderWall w, Vector3 local, float width = 1.2f, float height = 1.4f)
        {
            var go = new GameObject("Opening");
            go.transform.SetParent(w.transform, false);
            go.transform.localPosition = local;
            var o = go.AddComponent<BuilderOpening>();
            o.width = width; o.height = height;
            return o;
        }

        // ------------------------------------------------------------------ own models

        [Test]
        public void Frame_SetsTheHole_NotTheHandle()
        {
            var w = Wall(false, 0.25f, new Vector2(0, 0), new Vector2(6, 0));
            var o = Opening(w, new Vector3(3f, 0f, 0f));
            var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            model.transform.SetParent(o.transform, false);
            model.transform.localPosition = new Vector3(0.3f, 1.05f, 0f);
            model.transform.localScale = new Vector3(0.9f, 2.1f, 0.05f);
            var handle = GameObject.CreatePrimitive(PrimitiveType.Cube); // sticks out past the frame
            handle.transform.SetParent(o.transform, false);
            handle.transform.localPosition = new Vector3(0.9f, 1f, 0f);
            handle.transform.localScale = Vector3.one * 0.2f;
            var frameGo = new GameObject("Frame");
            frameGo.transform.SetParent(o.transform, false);
            frameGo.transform.localPosition = new Vector3(0.3f, 0f, 0f);
            var frame = frameGo.AddComponent<BuilderOpeningFrame>();
            frame.size = new Vector2(0.9f, 2.1f);

            OpeningOps.FitToModel(o);
            Assert.AreEqual(0.9f, o.width, 1e-4f);
            Assert.AreEqual(2.1f, o.height, 1e-4f);
            Assert.AreEqual(0.3f, o.holeOffset.x, 1e-4f);
            Assert.AreEqual(0f, o.holeOffset.y, 1e-4f);

            // without the frame the handle widens the hole
            Object.DestroyImmediate(frameGo);
            OpeningOps.FitToModel(o);
            Assert.Greater(o.width, 1f);
        }

        [Test]
        public void ScaleToHole_FitsTheModelToTheHole_AndFollowsIt()
        {
            var w = Wall(false, 0.25f, new Vector2(0, 0), new Vector2(6, 0));
            var o = Opening(w, new Vector3(3f, 0f, 0f), 1.5f, 2.4f);
            o.kind = OpeningKind.Door;
            o.holeOffset = new Vector2(0f, 0.1f);
            var modelGo = new GameObject("Door Model");
            modelGo.transform.SetParent(o.transform, false);
            var frame = modelGo.AddComponent<BuilderOpeningFrame>();
            frame.size = new Vector2(1f, 2f);
            frame.scaleToHole = true;
            BuilderSystem.Refresh(w, true);
            Assert.AreEqual(1.5f, modelGo.transform.localScale.x, 1e-4f);
            Assert.AreEqual(1.2f, modelGo.transform.localScale.y, 1e-4f);
            Assert.AreEqual(1f, modelGo.transform.localScale.z, 1e-4f, "depth untouched");
            Assert.AreEqual(0.1f, modelGo.transform.localPosition.y, 1e-4f, "at the hole's bottom");

            o.width = 1.0f;
            BuilderSystem.Refresh(w, true);
            Assert.AreEqual(1f, modelGo.transform.localScale.x, 1e-4f, "follows the hole");
            Assert.AreEqual(Vector3.one, o.transform.localScale, "the opening itself is never scaled");

            // undoing the hole's change brings the hole back in one step, and the model follows it
            UnityEditor.Undo.ClearAll();
            UnityEditor.Undo.IncrementCurrentGroup();
            UnityEditor.Undo.RecordObject(o, "Widen");
            o.width = 2f;
            UnityEditor.Undo.FlushUndoRecordObjects();
            BuilderSystem.Refresh(w, true);
            Assert.AreEqual(2f, modelGo.transform.localScale.x, 1e-4f);
            UnityEditor.Undo.PerformUndo();
            BuilderSystem.Refresh(w, true);
            Assert.AreEqual(1f, o.width, 1e-4f, "one Ctrl+Z undoes the width");
            Assert.AreEqual(1f, modelGo.transform.localScale.x, 1e-4f, "and the model follows");
            UnityEditor.Undo.ClearAll();
        }

        // ------------------------------------------------------------------ material zones, rooms

        [Test]
        public void Zone_PutsItsMaterialOnPartOfTheFace()
        {
            var w = Wall(false, 0.2f, new Vector2(0, 0), new Vector2(6, 0));
            var m = Mat("Zone Paint");
            w.zones.Add(new MaterialZone { back = false, from = 1f, to = 3f, material = m });
            BuilderSystem.Refresh(w, true);
            var r = w.GetComponent<MeshRenderer>();
            int sub = System.Array.IndexOf(r.sharedMaterials, m);
            Assert.GreaterOrEqual(sub, 0, "the zone's material is used");
            var mesh = w.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices;
            var tris = mesh.GetTriangles(sub);
            Assert.Greater(tris.Length, 0);
            float area = 0f;
            for (int i = 0; i < tris.Length; i += 3)
            {
                foreach (int k in new[] { tris[i], tris[i + 1], tris[i + 2] })
                    Assert.IsTrue(v[k].x > 1f - 1e-3f && v[k].x < 3f + 1e-3f, $"zone triangle outside 1..3 m at {v[k]}");
                area += Vector3.Cross(v[tris[i + 1]] - v[tris[i]], v[tris[i + 2]] - v[tris[i]]).magnitude * 0.5f;
            }
            Assert.AreEqual(2f * 3f, area, 0.01f, "2 m of one 3 m high face");
            var map = BuilderSystem.SlotsOf(mesh);
            Assert.IsTrue(map.Find(sub, 0, out var owner, out string field));
            Assert.AreSame(w, owner);
            Assert.AreEqual("zones.Array.data[0].material", field, "a material dropped on it goes to the zone");
        }

        [Test]
        public void PaintRoom_CoversEveryFaceAroundTheRoom_AndOnlyThose()
        {
            var outer = Wall(true, 0.2f, new Vector2(0, 0), new Vector2(6, 0), new Vector2(6, 4), new Vector2(0, 4));
            var inner = Wall(false, 0.2f, new Vector2(3, 0), new Vector2(3, 4));
            BuilderSystem.Refresh(outer, true);
            BuilderSystem.Refresh(inner, true);
            var m = Mat("Room Paint");
            int painted = RoomOps.PaintRoom(G, new Vector2(1.5f, 2f), m);
            Assert.GreaterOrEqual(painted, 2);
            // the dividing wall: one whole face, the one looking into the left room (x < 3)
            Assert.AreEqual(1, inner.zones.Count);
            var info = BuilderSystem.Describe(inner);
            Assert.AreEqual(0f, inner.zones[0].from, 0.01f);
            Assert.AreEqual(info.path.Length, inner.zones[0].to, 0.01f);
            Vector3 face = info.path.Position(info.path.Length * 0.5f, inner.zones[0].back ? info.XBack : info.XFront, 1.5f);
            Assert.Less(inner.transform.TransformPoint(face).x, 3f, "the left room's side");
            // the outer wall: only its inside, only around the left room (3 + 4 + 3 m along its centre line)
            float total = outer.zones.Sum(z => z.to - z.from);
            Assert.AreEqual(10f, total, 0.35f);
            Assert.IsTrue(outer.zones.All(z => z.back == outer.zones[0].back), "one side of the loop");
            BuilderSystem.Refresh(outer, true);
            Assert.Contains(m, outer.GetComponent<MeshRenderer>().sharedMaterials);
            // painting again replaces, it does not stack
            RoomOps.PaintRoom(G, new Vector2(1.5f, 2f), Mat("Other Paint"));
            Assert.AreEqual(1, inner.zones.Count);
        }

        // ------------------------------------------------------------------ ramps

        [Test]
        public void Ramp_IsOneSlopePerFlight()
        {
            var st = StairOps.Create(StairPreset.Straight, G.transform, Vector3.zero);
            st.style = StairStyle.Ramp;
            BuilderSystem.Refresh(st, true);
            var mesh = st.GetComponent<MeshFilter>().sharedMesh;
            var v = mesh.vertices; var t = mesh.triangles;
            var spec = BuilderSystem.Describe(st);
            var lay = StairMesher.Plan(spec);
            float expected = Mathf.Atan2(lay.riser, spec.going) * Mathf.Rad2Deg;
            int sloped = 0, risers = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                if (n.y > 0.2f && n.y < 0.999f) { sloped++; Assert.AreEqual(expected, Vector3.Angle(n, Vector3.up), 0.5f, "the ramp's slope is riser over going"); }
                if (Mathf.Abs(n.y) < 1e-3f && Vector3.Dot(n, -st.transform.forward) > 0.99f && v[t[i]].y > 0.01f) risers++;
            }
            Assert.Greater(sloped, 0);
            Assert.AreEqual(0, risers, "no steps");
            Assert.AreEqual(spec.rise, v.Max(p => p.y), 1e-3f, "up to the full rise");
        }

        // ------------------------------------------------------------------ colliders

        [Test]
        public void BoxColliders_FillTheWall_AroundItsWindow()
        {
            BuilderSettings.instance.colliders = ColliderMode.Boxes;
            var w = Wall(false, 0.2f, new Vector2(0, 0), new Vector2(4, 0));
            Opening(w, new Vector3(2f, 0.9f, 0f));
            BuilderSystem.Refresh(w, true);
            Assert.IsNull(w.GetComponent<MeshCollider>(), "no mesh collider");
            var boxes = w.GetComponentsInChildren<BoxCollider>();
            Assert.AreEqual(4, boxes.Length, "left, under, over and right of the window");
            float volume = boxes.Sum(bc => bc.size.x * bc.size.y * bc.size.z);
            Assert.AreEqual(4f * 3f * 0.2f - 1.2f * 1.4f * 0.2f, volume, 1e-3f);
            Physics.SyncTransforms();
            Assert.IsFalse(Physics.Raycast(new Vector3(2f, 1.6f, -2f), Vector3.forward, 4f), "through the window");
            Assert.IsTrue(Physics.Raycast(new Vector3(0.5f, 1.6f, -2f), Vector3.forward, 4f), "the wall");

            BuilderSettings.instance.colliders = ColliderMode.None;
            BuilderSystem.Refresh(w);
            Assert.IsEmpty(w.GetComponentsInChildren<Collider>(), "none");

            BuilderSettings.instance.colliders = ColliderMode.Mesh;
            BuilderSystem.Refresh(w);
            Assert.IsNotNull(w.GetComponent<MeshCollider>());
            Assert.AreEqual(0, w.GetComponentsInChildren<BoxCollider>().Length);
        }
    }
}
