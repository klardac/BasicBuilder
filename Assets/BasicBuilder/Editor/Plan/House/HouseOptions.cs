using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>What a generated house's doors are (M5.3): in the building's mesh, opening, a bare doorway, your own model.</summary>
    internal enum HouseDoors
    {
        Static = 0,
        Interactive = 1,
        Passage = 2,
        Prefab = 3,
    }

    /// <summary>
    /// What a 3.0 house is made from (M5): its outline (the outer walls' outside faces, in the building's plan, square
    /// corners), storeys, walls, the side its front door is on, theme, roof, doors, and a seed. The same options and seed
    /// always give the same house.
    /// </summary>
    [Serializable]
    internal sealed class HouseOptions
    {
        public List<Vector2> outline = HouseOps.Rectangle(8f, 7f);
        [Range(1, 3)] public int floors = 1;
        [Min(0.05f)] public float thickness = 0.2f;
        [Min(2f)] public float levelHeight = 3f;
        [Min(0.05f)] public float slab = 0.2f;
        public HouseSide front = HouseSide.MinusZ;
        public BuildingTheme theme;
        /// <summary>0: the layout 2.43 makes; any other: the hall and the rooms a little elsewhere (the same each time).</summary>
        public int seed;
        public HouseDoors doors = HouseDoors.Static;
        /// <summary>Static doors: a collider over the shut leaf.</summary>
        public bool blockPassage;
        public GameObject doorPrefab;
        public RoofType roof = RoofType.Gable;
        [Range(5f, 70f)] public float roofPitch = 35f;

        public static HouseOptions Box(float width, float depth, int floors = 1, BuildingTheme theme = null, HouseSide front = HouseSide.MinusZ, int seed = 0) =>
            new HouseOptions { outline = HouseOps.Rectangle(Mathf.Max(3f, width), Mathf.Max(3f, depth)), floors = floors, theme = theme, front = front, seed = seed };

        public HouseOptions Copy()
        {
            var c = (HouseOptions)MemberwiseClone();
            c.outline = new List<Vector2>(outline);
            return c;
        }
    }

    /// <summary>
    /// A house worked out (M5.1), before or while it is written into a plan: the outer walls' centre line and the areas (halls
    /// and rooms, the same on every storey) in the front's plan (u along the front, v from it back), and per storey the
    /// rooms' names, its stairs and its doors and windows. No scene object.
    /// </summary>
    internal sealed class HouseLayout
    {
        public HouseOptions options;
        public HouseOps.Frame frame;
        public HouseOps.Layout plan;
        public List<HouseOps.Area> areas;
        public readonly List<HouseStorey> storeys = new List<HouseStorey>();
        public readonly List<HouseFlight> flights = new List<HouseFlight>();
        /// <summary>Doors that fit under a hall flight's high end: storey, the wall's line (along v), from lo to hi.</summary>
        public readonly List<(int level, float at, float lo, float hi)> under = new List<(int, float, float, float)>();
        /// <summary>How the stairs up to a third storey were placed.</summary>
        public HouseOps.UpperWay way;

        /// <summary>A point of the front's plan in the building's plan.</summary>
        public Vector2 Plan(float u, float v) => frame.Plan(u, v);

        /// <summary>An area's walls' centre lines in the building's plan: x0, z0, x1, z1.</summary>
        public float[] Box(HouseOps.Area a)
        {
            Vector2 p = frame.Plan(a.u0, a.v0), q = frame.Plan(a.u1, a.v1);
            return new[] { Mathf.Min(p.x, q.x), Mathf.Min(p.y, q.y), Mathf.Max(p.x, q.x), Mathf.Max(p.y, q.y) };
        }
    }

    /// <summary>One storey of a house: its rooms' names and kinds (by area), its doors and windows.</summary>
    internal sealed class HouseStorey
    {
        public readonly List<(string name, HouseOps.RoomKind kind)> rooms = new List<(string, HouseOps.RoomKind)>();
        public readonly List<HouseOpening> openings = new List<HouseOpening>();
        public HouseOpening entrance;
        /// <summary>The plan's ids, once written: the level, its outer wall, a room per area.</summary>
        public PartId level, outer;
        public readonly List<PartId> roomIds = new List<PartId>();
    }

    /// <summary>A door or window of a house: on the wall through a point of the front's plan (its centre line).</summary>
    internal sealed class HouseOpening
    {
        public int level;
        public bool alongU;
        public float at, pos;
        public string style;
        /// <summary>The hole's width (0: the style's).</summary>
        public float width;
        public bool door, doorway, outside;
        /// <summary>The areas a door joins (-1: outside).</summary>
        public int a = -1, b = -1;
        public PartId id;
        public Vector2 Point => alongU ? new Vector2(pos, at) : new Vector2(at, pos);
        /// <summary>Its wall's normal in the front's plan.</summary>
        public Vector2 Normal => alongU ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
    }

    /// <summary>Stairs of a house: the storey they start on, the area they stand in, footprint and part too low to walk under (front's plan).</summary>
    internal sealed class HouseFlight
    {
        public int level, area;
        public PlanStairs stairs;
        public RailingSide railing;
        public Rect foot, low;
        public PartId id;
    }
}
