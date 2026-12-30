using System.Collections.Generic;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.7a/b: the furniture in the plan (ids, checks, walls, rooms, levels) and the generated models.</summary>
    public class PlanFurnitureTests
    {
        static BuildingPlan House(out PartId level, out PlanWall wall)
        {
            var p = BuildingPlanOps.New();
            level = p.levels[0].id;
            wall = BuildingPlanOps.Wall(p, BuildingPlanOps.AddWall(p, level, new List<Vector2> { new Vector2(0f, 0f), new Vector2(6f, 0f), new Vector2(6f, 5f), new Vector2(0f, 5f) }, true));
            return p;
        }

        [Test]
        public void Furniture_IsPartOfThePlan_AndChecked()
        {
            var p = House(out var level, out var wall);
            var id = BuildingPlanOps.AddFurniture(p, level, new Vector2(3f, 2.5f), new PlanFurnitureModel { type = FurnitureType.Table, size = FurnitureMesher.DefaultSize(FurnitureType.Table) });
            Assert.IsFalse(id.IsNone);
            { var problems = new List<string>(); Assert.IsTrue(BuildingPlanOps.Validate(p, problems), string.Join("; ", problems)); }
            var copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            Assert.AreEqual(FurnitureType.Table, BuildingPlanOps.Furniture(copy, id).model.type, "saved with the plan");
            BuildingPlanOps.Furniture(p, id).model.size = new Vector3(0f, 1f, 1f);
            Assert.IsFalse(BuildingPlanOps.Validate(p), "a size of 0 is refused");
            Assert.IsTrue(BuildingPlanOps.AddFurniture(p, PartId.New(), Vector2.zero, null).IsNone, "no such level");
            Assert.IsTrue(BuildingPlanOps.RemoveFurniture(p, id));
            Assert.IsNull(BuildingPlanOps.Furniture(p, id));
        }

        [Test]
        public void WallFurniture_FollowsItsWall_AndStaysWhenTheWallGoes()
        {
            var p = House(out var level, out var wall);
            var edge = wall.corners[0].edge; // (0,0) -> (6,0); inside is +z, on its left
            var model = new PlanFurnitureModel { type = FurnitureType.Wardrobe, size = FurnitureMesher.DefaultSize(FurnitureType.Wardrobe) };
            var id = BuildingPlanOps.AddFurnitureOnWall(p, wall.id, edge, true, 2f, model);
            var f = BuildingPlanOps.Furniture(p, id);
            Assert.IsTrue(BuildingPlanOps.FurniturePlace(p, f, out var at, out var yaw));
            Assert.AreEqual(2f, at.x, 1e-4f);
            Assert.AreEqual(wall.thickness * 0.5f + model.size.z * 0.5f, at.y, 1e-4f, "its back on the inner face");
            Assert.AreEqual(0f, Mathf.DeltaAngle(yaw, 0f), 1e-3f, "facing into the room (+z)");
            // the wall moves 1 m out: the wardrobe goes with it, its size kept
            BuildingPlanOps.MoveCornerAt(p, 0, 0, new Vector2(0f, -1f));
            BuildingPlanOps.MoveCornerAt(p, 0, 1, new Vector2(6f, -1f));
            BuildingPlanOps.FurniturePlace(p, f, out var moved, out _);
            Assert.AreEqual(at.y - 1f, moved.y, 1e-4f);
            Assert.AreEqual(model.size, f.model.size, "never scaled");
            // the wall deleted: it stays where it was, on the floor
            BuildingPlanOps.FurniturePlace(p, f, out var before, out var turned);
            Assert.IsTrue(BuildingPlanOps.RemoveWall(p, wall.id));
            Assert.AreEqual(FurnitureAnchor.Floor, f.anchor);
            Assert.AreEqual(before, f.position);
            Assert.AreEqual(turned, f.rotation, 1e-4f);
            { var problems = new List<string>(); Assert.IsTrue(BuildingPlanOps.Validate(p, problems), string.Join("; ", problems)); }
        }

        [Test]
        public void RoomRemoved_KeepsOrDeletesItsFurniture_AndLevelRemovedTakesIt()
        {
            var p = House(out var level, out var wall);
            var room = new PlanRoom { id = PartId.New(), level = level, name = "Living" };
            p.rooms.Add(room);
            var a = BuildingPlanOps.AddFurniture(p, level, new Vector2(2f, 2f), null);
            var b = BuildingPlanOps.AddFurniture(p, level, new Vector2(4f, 2f), null);
            BuildingPlanOps.Furniture(p, a).room = room.id;
            BuildingPlanOps.Furniture(p, b).room = room.id;
            var copy = JsonUtility.FromJson<BuildingPlan>(JsonUtility.ToJson(p));
            Assert.IsTrue(BuildingPlanOps.RemoveRoom(p, room.id, keepFurniture: true));
            Assert.AreEqual(2, p.furniture.Count);
            Assert.IsTrue(p.furniture.TrueForAll(f => f.room.IsNone), "in no room now");
            Assert.IsTrue(BuildingPlanOps.RemoveRoom(copy, room.id, keepFurniture: false));
            Assert.AreEqual(0, copy.furniture.Count);
            var upper = BuildingPlanOps.AddLevel(p, 1, 3f, 3f, 0.2f);
            BuildingPlanOps.AddFurniture(p, upper, Vector2.one, null);
            Assert.IsTrue(BuildingPlanOps.RemoveLevel(p, upper, false));
            Assert.AreEqual(2, p.furniture.Count, "the upper level's went with it");
        }

        [Test]
        public void EveryModel_FitsItsSize_FacesOut_AndIsMoreThanABox()
        {
            var mb = new MeshBuilder { keepPrimitives = false };
            foreach (FurnitureType t in System.Enum.GetValues(typeof(FurnitureType)))
                for (int style = 0; style < FurnitureMesher.Styles; style++)
                {
                    var size = FurnitureMesher.DefaultSize(t);
                    FurnitureMesher.Build(mb, new PlanFurnitureModel { type = t, size = size, style = style, seed = 3 });
                    var lo = Vector3.one * float.MaxValue; var hi = -lo;
                    for (int i = 0; i < mb.VertexCount; i++) { lo = Vector3.Min(lo, mb.Position(i)); hi = Vector3.Max(hi, mb.Position(i)); }
                    string what = t + " style " + style;
                    Assert.AreEqual(0f, lo.y, 0.002f, what + " stands on the floor");
                    Assert.LessOrEqual(hi.y, size.y + 0.01f, what + " height");
                    Assert.LessOrEqual(hi.x - lo.x, size.x + 0.1f, what + " width");
                    Assert.LessOrEqual(hi.z - lo.z, size.z + 0.1f, what + " depth");
                    int triangles = 0;
                    for (int s = 0; s < mb.SubmeshCount; s++) triangles += mb.TrianglesIn(s);
                    Assert.Greater(triangles, 150, what + " has detail");
                    Assert.Less(triangles, 6000, what + " stays low-poly");
                    // every vertex's normal is its face's (flat): triangles wound to face the way their normals point
                    var mesh = mb.ToMesh("probe", null, false);
                    var v = mesh.vertices; var n = mesh.normals;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        var tri = mesh.GetTriangles(s);
                        for (int i = 0; i < tri.Length; i += 3)
                        {
                            var c = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                            if (c.sqrMagnitude < 1e-12f) continue; // a sliver (a chamfer on a thin panel)
                            Assert.Greater(Vector3.Dot(c, n[tri[i]]), 0f, $"{what} winding: {v[tri[i]].ToString("F4")} {v[tri[i + 1]].ToString("F4")} {v[tri[i + 2]].ToString("F4")} normal {n[tri[i]].ToString("F3")} cross {c.ToString("F6")}");
                        }
                    }
                    Object.DestroyImmediate(mesh);
                }
        }
    }
}
