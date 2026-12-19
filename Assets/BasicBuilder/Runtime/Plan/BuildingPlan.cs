using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Everything a 3.0 building is, as data: one list per kind of part, each part with a <see cref="PartId"/>. Geometry is made
    /// from it when needed and never saved. Version <see cref="Current"/>; an older plan is brought up to it by
    /// <see cref="BuildingPlanOps.Upgrade"/>, a newer or broken one is refused and left untouched.
    /// </summary>
    [Serializable]
    public sealed class BuildingPlan
    {
        public const int Current = 2;

        public int schema = Current;
        public PartId building;
        public List<PlanLevel> levels = new List<PlanLevel>();
        public List<PlanWall> walls = new List<PlanWall>();
        public List<PlanOpening> openings = new List<PlanOpening>();
        /// <summary>Slabs (schema 2).</summary>
        public List<PlanFloor> floors = new List<PlanFloor>();
        /// <summary>Rooms: named groups of wall faces, with no geometry of their own (schema 2).</summary>
        public List<PlanRoom> rooms = new List<PlanRoom>();
        /// <summary>Roofs (schema 2).</summary>
        public List<PlanRoof> roofs = new List<PlanRoof>();
        /// <summary>The building's materials: every part takes its material from here wherever it has none of its own (A3.2).</summary>
        public BuildingTheme theme;
    }

    /// <summary>
    /// A roof: flat, shed, gable or hip, over its own corners or following a closed wall's outer face or a room's walls by id,
    /// so it moves with them. Its underside meets the outline at the top of the walls it follows (its own: the level's top),
    /// raised by <see cref="raise"/>.
    /// </summary>
    [Serializable]
    public sealed class PlanRoof
    {
        public PartId id;
        public PartId level;
        public OutlineSource source;
        public PartId follow;
        /// <summary>The outline of an independent roof; empty while it follows something.</summary>
        public List<PlanCorner> corners = new List<PlanCorner>();
        public RoofType type = RoofType.Gable;
        [Range(5f, 70f)] public float pitch = 30f;
        [Min(0f)] public float overhang = 0.3f;
        [Min(0.02f)] public float thickness = 0.15f;
        /// <summary>Gable on a rectangle: the ridge across the short side. Shed: the slope the other way.</summary>
        public bool turn;
        public bool fillGables = true;
        /// <summary>The gable walls' thickness, for an independent roof (one that follows takes its walls').</summary>
        [Min(0.02f)] public float gableThickness = 0.2f;
        public float raise;
        /// <summary>A flat ceiling on the walls, under the slopes.</summary>
        public bool ceiling;
        /// <summary>Gutters along the eaves, downpipes from them to the building's ground, tiles along the ridges.</summary>
        public bool gutters, downpipes = true, ridgeTiles;
        /// <summary>Height of the wall round a flat roof (0: none).</summary>
        [Min(0f)] public float parapet;
        public Material roofMaterial, undersideMaterial, edgeMaterial, gableMaterial, gutterMaterial;
    }

    /// <summary>
    /// A room: the wall faces round it, in order, each an edge of a wall and the side of it the room is on. Two rooms can
    /// share a wall, one on each side; when it moves, both change. A floor or roof can follow a room's boundary.
    /// </summary>
    [Serializable]
    public sealed class PlanRoom
    {
        public PartId id;
        public PartId level;
        public string name = "Room";
        public List<RoomSide> sides = new List<RoomSide>();
    }

    /// <summary>One side of a room: a wall's edge, and whether the room is on its left (looking from the edge's start to its end).</summary>
    [Serializable]
    public struct RoomSide
    {
        public PartId wall;
        public PartId edge;
        public bool left;
    }

    /// <summary>Where a floor's (or roof's) outline comes from.</summary>
    public enum OutlineSource
    {
        /// <summary>Its own corners.</summary>
        Independent = 0,
        /// <summary>The outer face of a closed wall, followed by its id: it moves with the wall.</summary>
        FollowWall = 1,
        /// <summary>A room's boundary, followed by its id.</summary>
        FollowRoom = 2,
    }

    /// <summary>
    /// A slab on a level: its top is <see cref="topOffset"/> above the level's floor, its thickness the level's slab (or its own).
    /// The outline is its own corners, or a closed wall's outer face it follows (<see cref="follow"/>), so it moves with that wall.
    /// </summary>
    [Serializable]
    public sealed class PlanFloor
    {
        public PartId id;
        public PartId level;
        public OutlineSource source;
        /// <summary>The wall (or room) followed; none for an independent floor.</summary>
        public PartId follow;
        /// <summary>The outline of an independent floor (edges as walls have them); empty while it follows something.</summary>
        public List<PlanCorner> corners = new List<PlanCorner>();
        public List<PlanHole> holes = new List<PlanHole>();
        public bool autoThickness = true;
        [Min(0.01f)] public float thickness = 0.2f;
        public float topOffset;
        public Material topMaterial, bottomMaterial, edgeMaterial;
    }

    /// <summary>A hole through a floor (a stairwell, a shaft), with an id of its own and its corners.</summary>
    [Serializable]
    public sealed class PlanHole
    {
        public PartId id;
        public List<PlanCorner> corners = new List<PlanCorner>();
    }

    /// <summary>One storey: its floor is <see cref="elevation"/> above the building's origin.</summary>
    [Serializable]
    public struct PlanLevel
    {
        public PartId id;
        public int index;
        public float elevation;
        [Min(0.5f)] public float height;
        [Min(0f)] public float slab;
    }

    /// <summary>A corner of a wall, and the edge that leaves it towards the next corner (none on an open wall's last corner).</summary>
    [Serializable]
    public struct PlanCorner
    {
        public PartId id;
        public Vector2 position;
        [Min(0f)] public float radius;
        public PartId edge;
    }

    /// <summary>A wall along a line of corners on a level, open or closed.</summary>
    [Serializable]
    public sealed class PlanWall
    {
        public PartId id;
        public PartId level;
        public List<PlanCorner> corners = new List<PlanCorner>();
        public bool closed;
        [Min(0.01f)] public float thickness = 0.2f;
        public bool autoHeight = true;
        [Min(0.05f)] public float height = 2.8f;
        public float baseOffset;
        public WallAlignment alignment;
        public Material frontMaterial, backMaterial, edgeMaterial, jambMaterial;
        /// <summary>The lower part of the wall (tiles, panelling, a stone base) on the faces <see cref="wainscotSides"/>; none when empty.</summary>
        public Material wainscotMaterial;
        [Min(0.05f)] public float wainscotHeight = 1f;
        public MouldingSides wainscotSides = MouldingSides.Both;
        /// <summary>Other materials on parts of a face, in metres along the wall from its start (later ones win).</summary>
        public List<MaterialZone> zones = new List<MaterialZone>();

        public int EdgeCount => closed ? corners.Count : Mathf.Max(0, corners.Count - 1);
    }

    /// <summary>
    /// An opening on one edge of a wall: its middle is <see cref="along"/> metres from the edge's start corner, its bottom
    /// <see cref="bottom"/> above the wall's bottom. It stays on its edge's id when corners are added, removed or the wall turned round.
    /// </summary>
    [Serializable]
    public struct PlanOpening
    {
        public PartId id;
        public PartId wall;
        public PartId edge;
        public float along;
        [Min(0f)] public float bottom;
        [Min(0.05f)] public float width;
        [Min(0.05f)] public float height;
        public OpeningKind kind;
        public OpeningShape shape;
        [Min(0f)] public float archRise;
        public bool faceBack;
        /// <summary>The hole's inner faces; empty: the wall's (A3.2).</summary>
        public Material jambMaterial;
        /// <summary>A frame round the hole on the wall's faces <see cref="trimSides"/>, and a sill under a window (as 2.43's opening).</summary>
        public bool trim, sill;
        public TrimSides trimSides;
        public float trimWidth, trimDepth, sillDepth, sillOverhang, sillThickness;
        /// <summary>The trim's and sill's material; empty: the reveal's.</summary>
        public Material trimMaterial;
    }
}
