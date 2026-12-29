using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>The piece of a part the user picked: a wall's face or corner, a floor's hole, a roof's edge...</summary>
    internal enum SubElementKind { None, WallFace, Corner, Opening, Floor, FloorEdge, FloorCorner, FloorHole, Roof, RoofEdge, RoofCorner, RoofPart, Stair, Railing, Room, Column, Array, Cutter, Moulding, Rug }

    /// <summary>
    /// What is selected, the same for every tool and inspector: the system, the building, the level, the part the inspector
    /// shows (a wall, an opening, a roof part...) and the piece of it that was picked (the face clicked, a corner). Ids only:
    /// it outlives edits, Undo and reopening, and never holds a mesh's triangle.
    /// </summary>
    internal readonly struct BuilderSelection
    {
        public readonly BackendKind Backend;
        /// <summary>A 2.x <see cref="Building"/> or a 3.0 <see cref="BuildingData"/>.</summary>
        public readonly Object Building;
        public readonly PartId LevelId;
        /// <summary>The 3.0 part the inspector shows.</summary>
        public readonly PartId PartId;
        public readonly PartKind PartKind;
        public readonly SubElementKind SubElementKind;
        /// <summary>The picked piece's id (the face's edge, a corner, a hole); the part's own id when the part itself was picked.</summary>
        public readonly PartId SubElementId;

        BuilderSelection(BackendKind backend, Object building, PartId level, PartId part, PartKind kind, SubElementKind sub, PartId subId)
        {
            Backend = backend; Building = building; LevelId = level; PartId = part; PartKind = kind; SubElementKind = sub; SubElementId = subId;
        }

        public bool IsNone => Backend == BackendKind.None;
        public BuildingData Data => Building as BuildingData;

        /// <summary>The selection now, from the context.</summary>
        public static BuilderSelection Current
        {
            get
            {
                var r = BuilderContext.ActivePlanPart;
                if (r.building != null) return Of(r.building, r.id);
                return new BuilderSelection(BuilderContext.ActiveBackend, BuilderContext.ActiveBuilding, BuilderContext.ActiveLevelId, PartId.None, PartKind.None, SubElementKind.None, PartId.None);
            }
        }

        /// <summary>A 3.0 selection of the part with this id (a face's edge selects its wall, a hole its floor).</summary>
        public static BuilderSelection Of(BuildingData d, PartId id)
        {
            if (d == null || !d.TryFind(id, out var found)) return default;
            var p = d.Plan;
            var level = BuilderContext.LevelOf(d, id);
            BuilderSelection S(PartId part, PartKind kind, SubElementKind sub) => new BuilderSelection(BackendKind.Plan, d, level, part, kind, sub, id);
            switch (found.kind)
            {
                case PartKind.Wall: return S(id, PartKind.Wall, SubElementKind.None);
                case PartKind.Edge: return S(p.walls[found.wall].id, PartKind.Wall, SubElementKind.WallFace);
                case PartKind.Corner: return S(p.walls[found.wall].id, PartKind.Wall, SubElementKind.Corner);
                case PartKind.Opening: return S(id, PartKind.Opening, SubElementKind.Opening);
                case PartKind.Floor: return S(id, PartKind.Floor, SubElementKind.Floor);
                case PartKind.FloorEdge: return S(p.floors[found.wall].id, PartKind.Floor, SubElementKind.FloorEdge);
                case PartKind.FloorCorner: return S(p.floors[found.wall].id, PartKind.Floor, SubElementKind.FloorCorner);
                case PartKind.Hole: return S(p.floors[found.wall].id, PartKind.Floor, SubElementKind.FloorHole);
                case PartKind.Roof: return S(id, PartKind.Roof, SubElementKind.Roof);
                case PartKind.RoofEdge: return S(p.roofs[found.wall].id, PartKind.Roof, SubElementKind.RoofEdge);
                case PartKind.RoofCorner: return S(p.roofs[found.wall].id, PartKind.Roof, SubElementKind.RoofCorner);
                case PartKind.RoofPart: return S(id, PartKind.RoofPart, SubElementKind.RoofPart);
                case PartKind.Stairs: return S(id, PartKind.Stairs, SubElementKind.Stair);
                case PartKind.Railing: return S(id, PartKind.Railing, SubElementKind.Railing);
                case PartKind.Column: return S(id, PartKind.Column, SubElementKind.Column);
                case PartKind.Moulding: return S(id, PartKind.Moulding, SubElementKind.Moulding);
                case PartKind.Rug: return S(id, PartKind.Rug, SubElementKind.Rug);
                case PartKind.Array: return S(id, PartKind.Array, SubElementKind.Array);
                case PartKind.Cutter: return S(id, PartKind.Cutter, SubElementKind.Cutter);
                case PartKind.Room: return S(id, PartKind.Room, SubElementKind.Room);
                case PartKind.Level: return new BuilderSelection(BackendKind.Plan, d, id, id, PartKind.Level, SubElementKind.None, id);
                default: return new BuilderSelection(BackendKind.Plan, d, level, id, found.kind, SubElementKind.None, id);
            }
        }
    }
}
