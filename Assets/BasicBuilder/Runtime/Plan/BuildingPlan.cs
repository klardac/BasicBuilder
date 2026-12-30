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
        /// <summary>Stairs and railings (A4.2).</summary>
        public List<PlanStairs> stairs = new List<PlanStairs>();
        public List<PlanRailing> railings = new List<PlanRailing>();
        /// <summary>Columns (M7.1).</summary>
        public List<PlanColumn> columns = new List<PlanColumn>();
        /// <summary>Arrays (M7.2): copies of parts made from them, never written into the plan.</summary>
        public List<PlanArray> arrays = new List<PlanArray>();
        /// <summary>Boolean cutters (M7.3): shapes taken out of the parts they target.</summary>
        public List<PlanCutter> cutters = new List<PlanCutter>();
        /// <summary>The building's colliders (A4.3): boxes and few convex pieces (Simple), its exact mesh (Mesh), or none.</summary>
        public PartCollider colliders = PartCollider.Simple;
        /// <summary>
        /// Simple colliders only (M5.7c): boxes that together make exactly one box (side by side, the same section) become
        /// that one box. The same shape for physics, fewer colliders. Off: a box for each piece, as before.
        /// M9.9: on for new buildings (a 3000-house town: 99 boxes a house to 72); a saved building keeps its own.
        /// </summary>
        public bool mergeColliders = true;
        /// <summary>
        /// A foundation skirt (M7.4) round the outside of the first level's floors, from their slab down to this far below the
        /// level's floor (m), for uneven ground, as 2.43's. 0: none.
        /// </summary>
        public float foundationDepth;
        /// <summary>The foundation skirt's material. None: the theme's outside wall material, else the walls' default.</summary>
        public Material foundationMaterial;
        /// <summary>Floor-to-floor height of new levels (m), as 2.43's building's (M7.4).</summary>
        public float defaultLevelHeight = 3f;
        /// <summary>Slab thickness of new levels (m).</summary>
        public float defaultSlab = 0.2f;
        /// <summary>The building's UV override (M7.5): every part's, where neither it nor its face has one.</summary>
        public PlanUv uv;
        /// <summary>Furniture (M9.7): saved and undone with the plan, drawn apart from the building's mesh.</summary>
        public List<PlanFurniture> furniture = new List<PlanFurniture>();
    }

    /// <summary>What a piece of furniture holds on to (M9.7): the floor (its height follows the level), a wall's face (it
    /// follows the wall), the ceiling (it hangs from the level's clear height), or nothing (it keeps its place).</summary>
    public enum FurnitureAnchor { Floor = 0, Wall = 1, Ceiling = 2, Free = 3 }

    public enum FurnitureSource { Generated = 0, Prefab = 1 }

    /// <summary>The generated models (M9.7b).</summary>
    /// <summary>
    /// M9.8: what a prefab piece of furniture is in Play Mode. Persistent: made once near the camera or a player and kept (its
    /// state is the game's). Stateless: made near them and, when they are gone, back to a pool for the next house.
    /// </summary>
    public enum FurnitureLife { Persistent = 0, Stateless = 1 }

    public enum FurnitureType
    {
        Table = 0, Chair = 1, Sofa = 2, DoubleBed = 3, Wardrobe = 4, Bookcase = 5,
        // M9.8: the catalogue (living room, bedroom, kitchen, study, bathroom, general)
        Loveseat = 6, Armchair = 7, CoffeeTable = 8, TvUnit = 9,
        SingleBed = 10, Nightstand = 11, Dresser = 12,
        BaseCabinet = 13, WallCabinet = 14, Counter = 15, KitchenIsland = 16,
        Desk = 17, OfficeChair = 18, WallShelf = 19,
        Sink = 20, Toilet = 21, Bathtub = 22, Shower = 23,
        Console = 24, Bench = 25, ShoeCabinet = 26,
    }

    /// <summary>A piece of furniture's collider: a box round it, none, its mesh (convex), or the prefab's own.</summary>
    public enum FurnitureCollider { Box = 0, None = 1, Mesh = 2, Prefab = 3 }

    /// <summary>
    /// A piece of furniture (M9.7a). On its level; in a room and over a floor when given (By Room, Exterior Only, room
    /// presets). Floor / Ceiling: at <see cref="position"/> (plan), <see cref="height"/> above the floor (below the ceiling),
    /// turned <see cref="rotation"/> degrees about up. Wall: on one face of a wall's edge, <see cref="along"/> metres from the
    /// edge's start, <see cref="offset"/> out from the face, its back to the wall (plus <see cref="rotation"/>). Free: at
    /// <see cref="position"/> and <see cref="height"/> above the level's floor as placed; a wall or room change never moves it.
    /// Never scaled by a room change.
    /// </summary>
    [Serializable]
    public sealed class PlanFurniture
    {
        public PartId id;
        public PartId level;
        /// <summary>Optional: the room and the floor it belongs to.</summary>
        public PartId room, floor;
        public FurnitureAnchor anchor;
        public Vector2 position;
        public float height;
        public float rotation;
        /// <summary>Wall anchor: the wall, its edge, the face (left of the edge's direction or right), along it and out from it.</summary>
        public PartId wall, edge;
        public bool left;
        public float along, offset;
        public FurnitureSource source;
        public PlanFurnitureModel model = new PlanFurnitureModel();
        /// <summary>Prefab source: the prefab and its scale.</summary>
        public GameObject prefab;
        [Min(0.01f)] public float scale = 1f;
        /// <summary>M9.8: a prefab's Play Mode life.</summary>
        public FurnitureLife life;
        public FurnitureCollider collider;
        /// <summary>The generated model's materials by slot (an empty or missing one: the model's own).</summary>
        public List<Material> materials = new List<Material>();
    }

    /// <summary>A generated model (M9.7b): its type, its outside size (width x height x depth, m), a style and a seed.</summary>
    [Serializable]
    public sealed class PlanFurnitureModel
    {
        public FurnitureType type;
        public Vector3 size = new Vector3(1.6f, 0.75f, 0.9f);
        [Min(0)] public int style;
        public int seed;
        /// <summary>M9.8: its left and right swapped (a mirror's copy; a desk's pedestal on the other side).</summary>
        public bool mirrored;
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
        /// <summary>Its UV override (M7.5).</summary>
        public PlanUv uv;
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
        /// <summary>Roof windows, chimneys and solar panels on it (A4.2), placed by their plan point on its surface.</summary>
        public List<PlanRoofPart> parts = new List<PlanRoofPart>();
    }

    public enum RoofPartKind { Window = 0, Chimney = 1, Solar = 2 }

    /// <summary>
    /// A part on a roof: a roof window (cuts its hole in the roof, lies on the slope), a chimney (upright, from in the roof
    /// to over its ridge) or solar panels (on the slope; on a flat roof tilted up). It sits where its plan point
    /// <see cref="at"/> meets the roof's surface, so it goes with the roof when the roof changes, as 2.43's do.
    /// </summary>
    [Serializable]
    public sealed class PlanRoofPart
    {
        public PartId id;
        public RoofPartKind kind;
        /// <summary>Its middle in the building's plan (x, z).</summary>
        public Vector2 at;
        /// <summary>A chimney's or flat-roof panels' turn about the vertical (degrees).</summary>
        public float turn;
        /// <summary>Window: across (along the eaves) and up the slope. Chimney: along its x and z.</summary>
        [Min(0.1f)] public float width = 0.8f, depth = 1.2f;
        [Min(0.06f)] public float frameWidth = 0.1f;
        [Min(0f)] public float overRidge = 0.6f, down;
        [Range(0, 4)] public int pots = 2;
        public SolarKind solar;
        [Range(1, 12)] public int columns = 3;
        [Range(1, 6)] public int rows = 1;
        [Min(0.3f)] public float panelWidth = 1.05f, panelLength = 1.7f;
        [Range(0f, 60f)] public float tilt = 30f;
        /// <summary>Window: frame, glass. Chimney: stack, cap. Solar: panels, frames, tank. Empty ones as 2.43 fills them.</summary>
        public Material material, second, third;
    }

    /// <summary>Straight stairs (flights and landings) or spiral ones (M7.5).</summary>
    public enum StairsKind { Straight = 0, Spiral = 1 }

    /// <summary>A spiral stairs' collider (M7.5), with the building's Simple colliders; Mesh colliders take its mesh.</summary>
    public enum SpiralCollider
    {
        None = 0,
        /// <summary>A plain block over each step.</summary>
        Simple = 1,
        /// <summary>One smooth helical slope (characters walk up it): the default.</summary>
        Ramp = 2,
        /// <summary>The exact steps.</summary>
        Mesh = 3,
    }

    /// <summary>
    /// A spiral stairs' shape (M7.5, 2.43's Spiral Stairs): steps between two radii round a vertical axis at the stairs'
    /// position, turning <see cref="totalAngle"/> degrees from <see cref="startAngle"/> (clockwise from the stairs' forward).
    /// </summary>
    [Serializable]
    public struct PlanSpiralSettings
    {
        [Min(0.02f)] public float innerRadius;
        [Min(0.4f)] public float outerRadius;
        [Range(90f, 1080f)] public float totalAngle;
        public float startAngle;
        /// <summary>Turns clockwise seen from above, going up.</summary>
        public bool clockwise;
        public bool centerPost;
        [Min(0.02f)] public float postRadius;
        [Min(0.01f)] public float stepThickness;
        /// <summary>The stairwell a whole circle round the stairs, not only over the steps that need it.</summary>
        public bool circularWell;
        public SpiralCollider collider;

        public static PlanSpiralSettings Default => new PlanSpiralSettings
        {
            innerRadius = 0.1f, outerRadius = 1f, totalAngle = 360f, centerPost = true, postRadius = 0.1f, stepThickness = 0.05f, collider = SpiralCollider.Ramp,
        };
    }

    /// <summary>Stairs on a level, as 2.43's (flights and landings), standing at <see cref="position"/> turned by <see cref="rotation"/> degrees.</summary>
    [Serializable]
    public sealed class PlanStairs
    {
        public PartId id;
        /// <summary>Its UV override (M7.8); off: the building's.</summary>
        public PlanUv uv;
        /// <summary>Straight (its <see cref="modules"/>) or spiral (its <see cref="spiral"/>); the level, rise, riser and materials are shared.</summary>
        public StairsKind kind;
        public PlanSpiralSettings spiral = PlanSpiralSettings.Default;
        public PartId level;
        /// <summary>The level they go up to (M4.1); none or gone: the next one up. Their rise follows its height.</summary>
        public PartId toLevel;
        public Vector2 position;
        public float rotation;
        public float baseOffset;
        public List<StairModule> modules = new List<StairModule> { StairModule.Flight(16) };
        [Min(0.3f)] public float width = 1f;
        [Min(0.1f)] public float going = 0.28f;
        /// <summary>Rise up to the next level's floor; else <see cref="rise"/>.</summary>
        public bool autoRise = true;
        [Min(0.05f)] public float rise = 3f;
        public bool autoSteps = true;
        [Min(0.05f)] public float targetRiser = 0.175f;
        public StairStyle style;
        [Min(0.02f)] public float slabThickness = 0.15f;
        [Min(0f)] public float nosing = 0.02f;
        [Min(0.005f)] public float nosingThickness = 0.03f;
        [Min(0f)] public float uTurnGap = 0.1f;
        public Material stepMaterial, sideMaterial, undersideMaterial;
    }

    /// <summary>
    /// A railing on a level, as 2.43's: along its own <see cref="points"/>, or along stairs of the plan (<see cref="stairs"/>,
    /// on their <see cref="side"/>), going with them when they change.
    /// </summary>
    [Serializable]
    public sealed class PlanRailing
    {
        public PartId id;
        /// <summary>Its UV override (M7.8); off: the building's.</summary>
        public PlanUv uv;
        public PartId level;
        public List<Vector2> points = new List<Vector2>();
        public bool closed;
        /// <summary>Its foot over the level (m), when it does not follow stairs.</summary>
        public float baseOffset;
        public PartId stairs;
        /// <summary>
        /// A railing taken off its stairs (M4.3): each corner's height over its foot, as it was on them (empty: flat), and the
        /// going of the treads under its sloping parts.
        /// </summary>
        public List<float> heights = new List<float>();
        public float going;
        /// <summary>Taken off spiral stairs (M7.5): one smooth helix through its corners, not flights of treads.</summary>
        public bool smooth;
        public RailingSide side;
        [Min(0f)] public float inset = 0.05f;
        [Min(0.3f)] public float height = 1f;
        public RailingShape railShape;
        [Min(0.01f)] public float railWidth = 0.06f, railHeight = 0.05f;
        public bool bottomRail = true;
        [Min(0f)] public float bottomRailHeight = 0.1f;
        [Min(0.01f)] public float postSize = 0.08f;
        public PostCap postCap;
        public bool turnedBalusters;
        [Min(0.3f)] public float postSpacing = 1.5f;
        public RailingInfill infill;
        public RailingShape balusterShape;
        [Min(0.005f)] public float balusterSize = 0.025f;
        [Min(0.03f)] public float balusterGap = 0.11f;
        [Min(0.005f)] public float panelThickness = 0.02f;
        [Min(1)] public int barCount = 4;
        public Material railMaterial, postMaterial, infillMaterial;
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
        /// <summary>Its UV override (M7.5).</summary>
        public PlanUv uv;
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
        /// <summary>Stairs that come up through this floor cut a stairwell into it, made from the plan, never stored (M4.2, as 2.43's).</summary>
        public bool stairwells = true;
        /// <summary>The headroom a stairwell keeps over the treads (m), and its margin on the sides the stairs do not arrive at.</summary>
        [Min(1.5f)] public float headroom = 2.1f;
        [Min(0f)] public float stairwellMargin = 0.05f;
        /// <summary>Rugs lying on its top (M7.5, 2.43's).</summary>
        public List<PlanRug> rugs = new List<PlanRug>();
    }

    /// <summary>
    /// A rug on a floor (M7.5, 2.43's BuilderRug, for 2.x buildings brought to 3.0; not a furniture system): lying on the
    /// floor's top at <see cref="at"/> (its middle), turned by <see cref="rotation"/> degrees. A piece of the building's mesh.
    /// </summary>
    [Serializable]
    public sealed class PlanRug
    {
        public PartId id;
        public Vector2 at;
        public float rotation;
        [Min(0.1f)] public float width = 2f, depth = 1.4f;
        [Range(0.002f, 0.05f)] public float thickness = 0.012f;
        [Min(0f)] public float cornerRadius;
        [Min(0f)] public float border = 0.12f;
        public Material material, borderMaterial;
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
        /// <summary>
        /// Off (Auto Elevation, M7.4): stacked on the levels below (a basement under those above), as 2.43's, whenever a level's
        /// height changes or a level comes or goes. On: its elevation stays as set.
        /// </summary>
        public bool manualElevation;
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

    /// <summary>
    /// A column (M7.1), as 2.43's: its shaft's section (rectangle with rounded corners, round, polygon), its height (up to the
    /// next level's slab, or its own), taper, entasis, and base and capital rings. It stands at <see cref="position"/> on its
    /// level, turned <see cref="rotation"/> degrees about up.
    /// </summary>
    [Serializable]
    public sealed class PlanColumn
    {
        public PartId id;
        /// <summary>Its UV override (M7.8); off: the building's.</summary>
        public PlanUv uv;
        public PartId level;
        public Vector2 position;
        public float rotation;
        public float baseOffset;
        public ColumnSection section;
        [Min(0.02f)] public float width = 0.4f, depth = 0.4f;
        [Min(0f)] public float cornerRadius;
        [Min(1)] public int cornerSegments = 4;
        [Min(3)] public int sides = 24;
        public bool autoHeight = true;
        [Min(0.05f)] public float height = 2.8f;
        public float taper, entasis;
        [Min(1)] public int shaftSegments = 1;
        public List<ColumnRing> rings = new List<ColumnRing>();
        public bool capBottom = true;
        /// <summary>The shaft's; the rings' (empty: the shaft's); the top and bottom (empty: the rings').</summary>
        public Material material, trimMaterial, capMaterial;
    }

    public enum ArrayType { Linear = 0, Grid = 1, Mirror = 2, Path = 3, FillWall = 4 }

    public enum PlanCutterShape { Box = 0, Cylinder = 1, Prism = 2 }

    /// <summary>What a cutter cuts (on its level): the parts it names (none: nothing), every wall, every floor, or every part it can.</summary>
    public enum CutTargetMode { SelectedParts = 0, AllWalls = 1, AllFloors = 2, EntireLevel = 3 }

    /// <summary>
    /// How tall a cutter is (M7.9d): its own height about its middle (Manual Height), or from its level's floor to the top of
    /// the clear space of its <see cref="PlanCutter.toLevel"/> (Span Levels: both levels in it, following their heights).
    /// </summary>
    public enum CutterHeight { Manual = 0, SpanLevels = 1 }

    /// <summary>
    /// A boolean cutter (M7.3): a box, a cylinder or a prism of <see cref="sides"/> taken out of the parts it targets (walls,
    /// floors, roofs, columns, stairs; an array's copy too, by its id), after the arrays are made. Not an object: drawn and
    /// moved in the Scene view. <see cref="position"/> is its middle: plan x, height above its level's floor, plan z.
    /// </summary>
    [Serializable]
    public sealed class PlanCutter
    {
        public PartId id;
        public PartId level;
        public PlanCutterShape shape;
        public Vector3 position = new Vector3(0f, 1.2f, 0f);
        public float rotation;
        /// <summary>Width (x), height (y), depth (z); a cylinder's and a prism's are across their corners.</summary>
        public Vector3 size = new Vector3(1f, 1f, 1f);
        [Range(3, 64)] public int sides = 24;
        public CutTargetMode targetMode;
        public List<PartId> targets = new List<PartId>();
        /// <summary>The faces the cut opens (empty: the material of the part it cuts).</summary>
        public Material material;
        /// <summary>
        /// M7.9d: the level it cuts up (or down) to, both levels and those between them in its reach (none: its own level
        /// only, as before). What it cuts there is still what its box meets.
        /// </summary>
        public PartId toLevel;
        public CutterHeight heightMode;
    }

    /// <summary>A copy an array does not make (M7.2c: removed, or made a part of its own).</summary>
    [Serializable]
    public struct ArrayInstance
    {
        public int x, y;
        /// <summary>Made parts of their own (Make Unique): never restored.</summary>
        public bool unique;
        public ArrayInstance(int x, int y, bool unique = false) { this.x = x; this.y = y; this.unique = unique; }
    }

    /// <summary>
    /// An array (M7.2): copies of its sources (columns, walls with their openings, stairs with their railings, railings of
    /// their own) at (x, y) = x * step + y * secondStep, for x below countX and y below countY ((0, 0) is the source itself).
    /// The copies are not in the plan: they are made from their sources, so they change with them. A copy's id is
    /// <see cref="PartId.Derive"/>(array, its source's id, x, y): it stays when the counts change.
    /// </summary>
    [Serializable]
    public sealed class PlanArray
    {
        public PartId id;
        public List<PartId> sources = new List<PartId>();
        public ArrayType type;
        /// <summary>Plan x and z; y up (columns, stairs and railings).</summary>
        public Vector3 step = new Vector3(2f, 0f, 0f), secondStep = new Vector3(0f, 0f, 2f);
        [Min(1)] public int countX = 3, countY = 1;
        public Vector3 mirrorPoint, mirrorNormal = Vector3.right;
        public List<ArrayInstance> excluded = new List<ArrayInstance>();
        // M7.9b: an opening's Linear array is spacing apart along its side; a Fill Wall array spreads it along its side
        // between the margins (from the openings' outer edges, trim included): countX of them, or as many as fit spacing apart
        // M7.9a: a Path array's line of corners (plan points; the source stands at its start, so its copies stand along it)
        public List<Vector2> path = new List<Vector2>();
        public bool closed;
        /// <summary>countX elements (the source included) spread along it; else as many as fit <see cref="spacing"/> apart.</summary>
        public bool fitByCount = true;
        [Min(0.01f)] public float spacing = 2f;
        [Min(0f)] public float startMargin, endMargin;
        /// <summary>Each copy turned with the path (the source's way along its start kept).</summary>
        public bool alongPath = true;
    }

    /// <summary>
    /// A UV override (M7.5, 2.43's Texture Tiling): textures drawn <see cref="scale"/> times bigger, turned, moved (metres), on
    /// top of each material's own tiling. The finest one on wins: a face's, else its part's, else the building's.
    /// </summary>
    [Serializable]
    public struct PlanUv
    {
        public bool on;
        public Vector2 scale;
        public float rotation;
        public Vector2 offset;

        public static PlanUv Default => new PlanUv { on = true, scale = Vector2.one };
    }

    /// <summary>A material on one side of one wall edge (M6.5a), and its own UV override (M7.5).</summary>
    [Serializable]
    public struct PlanFace
    {
        public PartId edge;
        /// <summary>The edge's back (left of its direction), else its front.</summary>
        public bool back;
        /// <summary>Its material; none: the wall's (a face may have a UV override alone).</summary>
        public Material material;
        public PlanUv uv;
    }

    /// <summary>
    /// A moulding on a wall (M7.5, 2.43's BuilderMoulding): a profile swept along the wall's faces, at a height over its
    /// bottom or under its top; mitred at corners, broken where an opening crosses it. Made with the building, a piece of
    /// its own in its mesh (no object), selected and painted as a part.
    /// </summary>
    [Serializable]
    public sealed class PlanMoulding
    {
        public PartId id;
        public MouldingAnchor anchor;
        /// <summary>The profile's base over the wall's bottom (Bottom) or under its top (Top), m.</summary>
        public float heightOffset;
        /// <summary>The profile: x out from the wall's face, y up; closed against the wall.</summary>
        public List<MouldingPoint> profile = new List<MouldingPoint>();
        public MouldingSides sides;
        /// <summary>Its material; none: the wall's top and ends material.</summary>
        public Material material;
        /// <summary>The wall's edges it runs along; empty: all of them.</summary>
        public List<PartId> edges = new List<PartId>();
        public bool stopAtOpenings = true;
        public bool generateCollider;
    }

    /// <summary>A wall along a line of corners on a level, open or closed.</summary>
    [Serializable]
    public sealed class PlanWall
    {
        public PartId id;
        /// <summary>Its UV override (M7.5); a face's own wins on that face.</summary>
        public PlanUv uv;
        /// <summary>Profiles swept along its faces (M7.5, 2.43's mouldings): skirtings, chair rails, cornices.</summary>
        public List<PlanMoulding> mouldings = new List<PlanMoulding>();
        public PartId level;
        public List<PlanCorner> corners = new List<PlanCorner>();
        public bool closed;
        [Min(0.01f)] public float thickness = 0.2f;
        /// <summary>Auto Join (M7.4, 2.43's Join Other Walls): an open wall's ends cut where they meet other walls. Off: they stay square, as drawn (other walls still join it).</summary>
        public bool autoJoin = true;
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
        /// <summary>
        /// Faces painted one by one (M6.5a): a side of an edge, by the edge's id, the whole of it however long it gets. Split,
        /// both parts keep it; the wall turned round, it stays on the same side. Under the zones.
        /// </summary>
        public List<PlanFace> faces = new List<PlanFace>();
        /// <summary>The wall style it was drawn or last styled with (M7.9e): what of it still is that style's, a style applied changes.</summary>
        public WallStyle style;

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
        /// <summary>The sill's own material (M6.5b); empty: the trim's.</summary>
        public Material sillMaterial;
        /// <summary>Segments per quarter circle of a round top (arch, circle); 0: 2.43's 4.</summary>
        [Range(0, 16)] public int smoothness;
        /// <summary>A niche's depth into its wall from the face it faces (M7.5); 0: 2.43's 0.1 m. Never through: kept 1 cm short of the wall's thickness.</summary>
        [Min(0f)] public float nicheDepth;
        /// <summary>
        /// Where the hole is from the opening's anchor (2.43's hole offset, M7.5): x along its wall's side, y up. The anchor is
        /// what your own prefab and objects anchored to the opening sit on; the hole, its trim, sill and generated model are here.
        /// </summary>
        public Vector2 holeOffset;
        /// <summary>What fills the hole (M3.3): nothing (a door without one is a passage), a generated window or door, or your own prefab.</summary>
        public OpeningFill fill;
        /// <summary>The generated window or door (as 2.43's opening model), when <see cref="fill"/> is Generated.</summary>
        public PlanOpeningModel model;
        /// <summary>The opening style it was placed or last styled with (M7.9e).</summary>
        public OpeningStyle style;
        /// <summary>Your own window or door, when <see cref="fill"/> is Prefab: placed in the hole and anchored to it.</summary>
        public GameObject prefab;
    }

    /// <summary>How a generated door's leaves are made: in the building's mesh, or as objects that open.</summary>
    public enum DoorMode
    {
        Static = 0,
        Interactive = 1,
    }

    /// <summary>What fills an opening's hole.</summary>
    public enum OpeningFill
    {
        /// <summary>Nothing: a window hole, or a door without a leaf (a passage).</summary>
        None = 0,
        Generated = 1,
        Prefab = 2,
    }

    /// <summary>
    /// A generated window or door in a 3.0 opening: 2.43's opening model (frame, bars, glass, leaf, handle, shutters), made as
    /// part of the building's mesh. The materials: empty ones from the building's theme.
    /// </summary>
    [Serializable]
    public struct PlanOpeningModel
    {
        public OpeningModelStyle style;
        public float frameWidth, frameDepth, offset, barWidth, glassThickness, leafThickness, threshold;
        public int columns, rows, leafPanels;
        public LeafDesign leafDesign;
        public DoorLeaves leaves;
        public bool handle, shutters, flowerBox;
        /// <summary>A window's sash turned open (°, 0..120; 2.43's): two wings with two or more panes across, else one; rectangular windows only. Out to the face it faces when <see cref="swingsOut"/>.</summary>
        [Range(0f, 120f)] public float sashAngle;
        public Material frameMaterial, glassMaterial, leafMaterial, handleMaterial, shutterMaterial;
        /// <summary>
        /// A door's leaves (M4.5): Static, part of the building's mesh (no object; <see cref="blockPassage"/>: a collider
        /// over the shut leaf), or Interactive, each leaf an object of its own that a <see cref="BuilderDoor"/> turns on its
        /// hinge in Play mode. Saved before M4.5: Static.
        /// </summary>
        public DoorMode doorMode;
        public bool blockPassage;
        /// <summary>Interactive: the leaves swing out to the side the opening faces (else in, to its back).</summary>
        public bool swingsOut;
        /// <summary>Interactive: how far they turn (°; 0: 90) and in how long (s; 0: 0.6).</summary>
        public float openAngle, openDuration;
        public bool startOpen, autoClose;
        [Min(0f)] public float autoCloseDelay;

        /// <summary>2.43's defaults for a new window or door.</summary>
        public static PlanOpeningModel For(OpeningKind kind) => new PlanOpeningModel
        {
            style = kind == OpeningKind.Door ? OpeningModelStyle.Door : OpeningModelStyle.Window,
            frameWidth = 0.06f, frameDepth = 0.07f, barWidth = 0.035f, glassThickness = 0.008f, leafThickness = 0.045f,
            columns = 2, rows = 1, leafPanels = 2, leafDesign = LeafDesign.Plain, autoCloseDelay = 3f,
        };
    }
}
