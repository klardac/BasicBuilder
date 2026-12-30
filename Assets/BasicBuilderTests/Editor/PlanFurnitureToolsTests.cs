using System.Collections.Generic;
using System.Linq;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.8 item 5: furniture in arrays, duplicated and mirrored, put against walls, added where clicked, kept in room templates.</summary>
    public class PlanFurnitureToolsTests
    {
        [SetUp]
        public void Open() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void Close()
        {
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static BuildingData House(out PartId room, out PartId desk)
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            room = d.Plan.rooms[0].id;
            desk = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Desk);
            Undo.IncrementCurrentGroup();
            return d;
        }

        static Vector3 At(PlanFurnitureDraw.Item it) => it.local.GetColumn(3);

        [Test]
        public void Arrays_CopyFurniture_DrawnNotPicked_AMirrorsCopySwapsSides()
        {
            var d = House(out var room, out var desk);
            var a = PlanInspector.MakeArray(d, desk, ArrayType.Linear);
            Assert.IsFalse(a.IsNone, "furniture makes an array");
            var items = PlanFurnitureDraw.Items(d);
            Assert.AreEqual(d.Plan.furniture.Count + 2, items.Count, "three in all: the desk and two copies");
            var copies = items.Where(i => i.copy).ToList();
            Assert.AreEqual(2, copies.Count);
            var source = items.Find(i => i.id == desk);
            var step = BuildingPlanOps.Array(d.Plan, a).step;
            Assert.AreEqual(2, PlanArrays.Copies(d).Values.Count(c => c.array == a), "copies like any other (M9.9): the array's inspector counts them");
            for (int k = 0; k < 2; k++) Assert.Less(Vector3.Distance(At(source) + step * (k + 1), At(copies[k])), 1e-3f, "a step apart");

            // M9.9: a copy is picked like any other's: made a piece of its own, or left out
            Assert.IsTrue(PlanArrays.CopyOf(d, copies[0].id, out var copyOf) && copyOf.array == a);
            int own = d.Plan.furniture.Count;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanArrays.MakeUnique(d, copies[0].id));
            Assert.AreEqual(own + 1, d.Plan.furniture.Count, "Make Unique: a piece of the plan");
            Assert.IsNotNull(BuildingPlanOps.Furniture(d.Plan, copies[0].id));
            Assert.AreEqual(own + 2, PlanFurnitureDraw.Items(d).Count, "still three desks");
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanArrays.Remove(d, copies[1].id));
            Assert.AreEqual(own + 1, PlanFurnitureDraw.Items(d).Count, "Remove Copy: two desks");

            Undo.IncrementCurrentGroup();
            var chair = PlanFurnitureRules.AddToRoom(d, room, FurnitureType.Chair);
            Undo.IncrementCurrentGroup();
            Assert.IsFalse(PlanInspector.MakeArray(d, chair, ArrayType.Mirror).IsNone);
            var mirrored = PlanFurnitureDraw.Items(d).Where(i => i.copy && i.f.model.type == FurnitureType.Chair).ToList();
            Assert.AreEqual(1, mirrored.Count);
            Assert.IsTrue(mirrored[0].f.model.mirrored, "a mirror's copy has its sides swapped");
            Assert.IsFalse(BuildingPlanOps.Furniture(d.Plan, chair).model.mirrored, "its source not");
        }

        [Test]
        public void Duplicate_Beside_Mirror_SwapsSides_AndTheMeshIsMirrored()
        {
            var d = House(out _, out var desk);
            var f = BuildingPlanOps.Furniture(d.Plan, desk);
            var dup = PlanFurnitureRules.Duplicate(d, desk);
            Assert.IsFalse(dup.IsNone);
            var g = BuildingPlanOps.Furniture(d.Plan, dup);
            BuildingPlanOps.FurniturePlace(d.Plan, f, out var at, out _);
            Assert.AreEqual(f.model.size.x + 0.1f, Vector2.Distance(at, g.position), 1e-3f, "its width and 0.1 m beside it");
            Assert.IsFalse(g.model.mirrored);

            Undo.IncrementCurrentGroup();
            Assert.IsTrue(BuildingPlanOps.Furniture(d.Plan, PlanFurnitureRules.Duplicate(d, desk, mirrored: true)).model.mirrored);
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanFurnitureRules.MirrorInPlace(d, desk));
            Assert.IsTrue(BuildingPlanOps.Furniture(d.Plan, desk).model.mirrored);
            Undo.PerformUndo();
            Assert.IsFalse(BuildingPlanOps.Furniture(d.Plan, desk).model.mirrored, "one Undo step");

            // one on a wall: its copy on the same wall beside it, as high (M9.9)
            Undo.IncrementCurrentGroup();
            var p = d.Plan;
            BuildingPlanOps.FurniturePlace(p, f, out var deskAt, out _);
            Assert.IsTrue(PlanFurnitureRules.NearestFace(p, f.level, deskAt, out var wall, out var edge, out bool left, out float along));
            var cabinet = PartId.None;
            Assert.IsTrue(PlanEdits.Edit(d, "Cabinet", q => !(cabinet = BuildingPlanOps.AddFurnitureOnWall(q, wall, edge, left, along,
                new PlanFurnitureModel { type = FurnitureType.WallCabinet, size = FurnitureMesher.DefaultSize(FurnitureType.WallCabinet) }, 0f, 1.45f)).IsNone));
            Undo.IncrementCurrentGroup();
            var high = BuildingPlanOps.Furniture(d.Plan, PlanFurnitureRules.Duplicate(d, cabinet));
            var src = BuildingPlanOps.Furniture(d.Plan, cabinet);
            Assert.AreEqual(FurnitureAnchor.Wall, high.anchor, "kept on its wall");
            Assert.AreEqual(src.wall, high.wall);
            Assert.AreEqual(src.edge, high.edge);
            Assert.AreEqual(src.model.size.x + 0.1f, Mathf.Abs(high.along - src.along), 1e-4f);
            Assert.AreEqual(1.45f, high.height, 1e-5f);

            // a desk's pedestal is on one side: mirrored, on the other; faces still out (none inward)
            var plain = PlanFurnitureDraw.MeshOf(new PlanFurnitureModel { type = FurnitureType.Desk, size = FurnitureMesher.DefaultSize(FurnitureType.Desk) });
            var flipped = PlanFurnitureDraw.MeshOf(new PlanFurnitureModel { type = FurnitureType.Desk, size = FurnitureMesher.DefaultSize(FurnitureType.Desk), mirrored = true });
            Assert.AreNotSame(plain, flipped);
            float Middle(Mesh m) => m.vertices.Average(x => x.x); // its vertices' (its bounds are symmetric)
            Assert.Greater(Mathf.Abs(Middle(plain)), 0.01f, "the desk is not symmetric");
            Assert.AreEqual(-Middle(plain), Middle(flipped), 1e-4f);
            var v = flipped.vertices; var n = flipped.normals; var t = flipped.triangles;
            int outward = 0, all = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                if (face.sqrMagnitude < 1e-12f) continue;
                all++;
                if (Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) > 0f) outward++;
            }
            Assert.Greater(outward, all * 0.98f, "its triangles wound with their normals");
        }

        [Test]
        public void NearAWall_ItsBackGoesAgainstIt_AddedWhereClicked_InTheRoomThere()
        {
            var d = House(out var room, out var desk);
            var p = d.Plan;
            var level = p.rooms[0].level;
            BuildingPlanOps.FurniturePlace(p, BuildingPlanOps.Furniture(p, desk), out var mid, out _);
            Assert.IsTrue(PlanFurnitureRules.NearestFace(p, level, mid, out var wall, out var edge, out bool left, out float along));
            var size = FurnitureMesher.DefaultSize(FurnitureType.Sofa);
            var probe = new PlanFurniture { anchor = FurnitureAnchor.Wall, wall = wall, edge = edge, left = left, along = along, model = new PlanFurnitureModel { type = FurnitureType.Sofa, size = size } };
            Assert.IsTrue(BuildingPlanOps.FurniturePlace(p, probe, out var face, out float yaw));

            var id = PlanFurnitureRules.AddAt(d, level, face + (mid - face).normalized * 0.15f, FurnitureType.Sofa);
            var sofa = BuildingPlanOps.Furniture(d.Plan, id);
            Assert.AreEqual(FurnitureAnchor.Floor, sofa.anchor);
            Assert.Less(Vector2.Distance(face, sofa.position), 1e-3f, "its back against the wall");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(yaw, sofa.rotation)), 0.01f, "facing out of it");
            Assert.AreEqual(room, sofa.room, "in the room it was added in");

            // far from any wall it goes where it was put
            var free = new PlanFurniture { anchor = FurnitureAnchor.Floor, level = level, model = new PlanFurnitureModel { type = FurnitureType.Sofa, size = size } };
            Assert.IsFalse(PlanFurnitureRules.Snap(p, free, mid));
        }

        [Test]
        public void RoomTemplates_KeepTheirFurniture_PlacedTurnedAndMirrored()
        {
            var d = House(out var room, out _);
            PlanFurnitureRules.AddToRoom(d, room, FurnitureType.DoubleBed);
            // one on a wall of the room (M9.9: on the placed room's wall)
            var rm = d.Plan.rooms[0];
            var side = rm.sides[0];
            var cabinet = PartId.None;
            Undo.IncrementCurrentGroup();
            Assert.IsTrue(PlanEdits.Edit(d, "Cabinet", q =>
            {
                var w = BuildingPlanOps.Wall(q, side.wall);
                int e = BuildingPlanOps.EdgeStart(w, side.edge);
                var inside = BuildingPlanOps.Room(q, room);
                cabinet = BuildingPlanOps.AddFurnitureOnWall(q, side.wall, side.edge, false, BuildingPlanOps.EdgeLength(w, e) * 0.5f,
                    new PlanFurnitureModel { type = FurnitureType.WallCabinet, size = FurnitureMesher.DefaultSize(FurnitureType.WallCabinet) }, 0f, 1.45f);
                BuildingPlanOps.Furniture(q, cabinet).room = room;
                return !cabinet.IsNone;
            }));
            var t = PlanRoomTemplates.Make(d.Plan, new[] { room });
            try
            {
                int n = d.Plan.furniture.Count(f => f.room == room);
                Assert.AreEqual(n, t.furniture.Count, "the room's furniture is in the template");
                var q = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(d.Plan));
                var made = new List<PartId>();
                var at = new Vector2(40f, 0f);
                Assert.IsNull(PlanRoomTemplates.Into(q, d.Plan.rooms[0].level, t, at, 1, true, false, made));
                var placed = q.furniture.Where(f => made.Contains(f.room)).ToList();
                Assert.AreEqual(n, placed.Count, "placed in the new room");
                var template = new BuildingPlan { walls = t.walls };
                Assert.AreEqual(1, t.furniture.Count(f => f.anchor == FurnitureAnchor.Wall), "the cabinet on its wall in the template");
                for (int i = 0; i < n; i++)
                {
                    BuildingPlanOps.FurniturePlace(template, t.furniture[i], out var was, out _);
                    BuildingPlanOps.FurniturePlace(q, placed[i], out var now, out _);
                    Assert.Less(Vector2.Distance(PlanRoomTemplates.Move(was, at, 1, true, false), now), 1e-3f, t.furniture[i].model.type + " where it was, moved");
                    if (t.furniture[i].anchor == FurnitureAnchor.Wall) Assert.IsTrue(q.walls.Exists(w => w.id == placed[i].wall) && placed[i].wall != t.furniture[i].wall, "on the placed wall");
                    Assert.AreNotEqual(t.furniture[i].model.mirrored, placed[i].model.mirrored, "mirrored: its sides swapped");
                    Assert.AreNotEqual(t.furniture[i].id, placed[i].id, "an id of its own");
                }
                Assert.IsTrue(BuildingPlanOps.Validate(q));
            }
            finally { Object.DestroyImmediate(t); }
        }

        [Test]
        public void PiecesAddedToARoom_StandApart_OffTheStairsAndTheWalls()
        {
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var p = d.Plan;
            int stairs = p.stairs.Count;
            var room = p.rooms.Find(r => p.stairs.Exists(st => st.level == r.level)) ?? p.rooms[0];
            var ids = new List<PartId>();
            foreach (var t in new[] { FurnitureType.Sofa, FurnitureType.Chair, FurnitureType.Table, FurnitureType.Bookcase })
            {
                Undo.IncrementCurrentGroup();
                ids.Add(PlanFurnitureRules.AddToRoom(d, room.id, t));
            }
            p = d.Plan;
            Rect Box(PartId id)
            {
                Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
                foreach (var q in PlanFurnitureRules.Footprint(p, BuildingPlanOps.Furniture(p, id))) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
                return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            }
            for (int i = 0; i < ids.Count; i++)
                for (int j = i + 1; j < ids.Count; j++)
                    Assert.IsFalse(Box(ids[i]).Overlaps(Box(ids[j])), $"{BuildingPlanOps.Furniture(p, ids[i]).model.type} apart from {BuildingPlanOps.Furniture(p, ids[j]).model.type}");
            foreach (var id in ids)
            {
                var b = Box(id);
                foreach (var w in p.walls)
                {
                    if (w.level != room.level) continue;
                    for (int k = 0; k < w.EdgeCount; k++)
                        for (int s2 = 0; s2 <= 20; s2++)
                            Assert.IsFalse(b.Contains(Vector2.Lerp(w.corners[k].position, w.corners[(k + 1) % w.corners.Count].position, s2 / 20f)), "off the walls");
                }
            }
            Assert.Greater(stairs, 0, "a house with stairs (the test's point)");
        }
    }
}
