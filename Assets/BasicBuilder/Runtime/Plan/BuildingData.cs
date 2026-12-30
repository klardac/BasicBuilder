using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    public enum PartKind { None = 0, Building, Level, Wall, Corner, Edge, Opening, Floor, FloorCorner, FloorEdge, Hole, Room, Roof, RoofCorner, RoofEdge, RoofPart, Stairs, Railing, Column, Array, Cutter, Moulding, Rug, Furniture }

    /// <summary>Where a part is in its plan's lists, found from its id: valid until the plan changes.</summary>
    public readonly struct PlanPart
    {
        public readonly PartKind kind;
        /// <summary>Index in its own list; for a corner or an edge, the corner's index within <see cref="wall"/>.</summary>
        public readonly int index;
        /// <summary>The owner's index: the wall for a corner or an edge, the floor for a floor corner, floor edge or hole; else -1.</summary>
        public readonly int wall;

        public PlanPart(PartKind kind, int index, int wall = -1) { this.kind = kind; this.index = index; this.wall = wall; }
    }

    /// <summary>
    /// A 3.0 building: its <see cref="BuildingPlan"/> is all that is saved. Look parts up by id through <see cref="TryFind"/>;
    /// edit the plan through the editor's plan edits, which keep one Undo step per change.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Building Data (3.0)")]
    public sealed class BuildingData : MonoBehaviour, ISerializationCallbackReceiver
    {
        /// <summary>A building came or went (the editor makes and drops its geometry).</summary>
        internal static event Action<BuildingData> Enabled, Disabled;

        /// <summary>Goes up at every change of the plan, Undo and Redo included: geometry made at another revision is out of date.</summary>
        public int Revision { get; private set; }

        void OnEnable() => Enabled?.Invoke(this);
        void OnDisable() => Disabled?.Invoke(this);
        void OnValidate() => Changed();

        [SerializeField, Tooltip("The building as data: its levels, walls and openings, each with an id of its own. Its geometry is made from this and never saved.")]
        BuildingPlan plan = BuildingPlanOps.New();

        // id -> place, made again after any change (Undo and Redo included)
        [NonSerialized] Dictionary<PartId, PlanPart> index;
        [NonSerialized] bool usable;

        public BuildingPlan Plan => plan;
        public PartId Id => plan != null ? plan.building : PartId.None;

        /// <summary>The plan is of a version this code reads and has no broken part. A plan that is not is never edited or rebuilt.</summary>
        public bool Usable { get { Index(); return usable; } }

        internal void SetPlan(BuildingPlan value) { plan = value; Changed(); }

        /// <summary>Call after the plan was changed.</summary>
        public void Changed() { index = null; Revision++; Revisions++; }

        /// <summary>Counts every building's changes (for the drawing tools' snap points: gathered again when it moves on).</summary>
        public static int Revisions { get; private set; }

        public void OnBeforeSerialize() { }
        public void OnAfterDeserialize() { index = null; Revision++; Revisions++; }

        void Reset() { plan = BuildingPlanOps.New(); Changed(); }

        public bool TryFind(PartId id, out PlanPart part)
        {
            part = default;
            return !id.IsNone && Index().TryGetValue(id, out part);
        }

        Dictionary<PartId, PlanPart> Index()
        {
            if (index != null) return index;
            index = new Dictionary<PartId, PlanPart>();
            usable = BuildingPlanOps.Upgrade(plan) && BuildingPlanOps.Validate(plan);
            if (!usable) return index;
            index[plan.building] = new PlanPart(PartKind.Building, 0);
            for (int i = 0; i < plan.levels.Count; i++) index[plan.levels[i].id] = new PlanPart(PartKind.Level, i);
            for (int w = 0; w < plan.walls.Count; w++)
            {
                var wall = plan.walls[w];
                index[wall.id] = new PlanPart(PartKind.Wall, w);
                for (int c = 0; c < wall.corners.Count; c++)
                {
                    index[wall.corners[c].id] = new PlanPart(PartKind.Corner, c, w);
                    if (!wall.corners[c].edge.IsNone) index[wall.corners[c].edge] = new PlanPart(PartKind.Edge, c, w);
                }
                if (wall.mouldings != null) for (int k = 0; k < wall.mouldings.Count; k++) index[wall.mouldings[k].id] = new PlanPart(PartKind.Moulding, k, w);
            }
            for (int i = 0; i < plan.openings.Count; i++) index[plan.openings[i].id] = new PlanPart(PartKind.Opening, i);
            if (plan.floors != null)
                for (int f = 0; f < plan.floors.Count; f++)
                {
                    var floor = plan.floors[f];
                    index[floor.id] = new PlanPart(PartKind.Floor, f);
                    for (int c = 0; c < floor.corners.Count; c++)
                    {
                        index[floor.corners[c].id] = new PlanPart(PartKind.FloorCorner, c, f);
                        index[floor.corners[c].edge] = new PlanPart(PartKind.FloorEdge, c, f);
                    }
                    for (int h = 0; h < floor.holes.Count; h++) index[floor.holes[h].id] = new PlanPart(PartKind.Hole, h, f);
                    if (floor.rugs != null) for (int k = 0; k < floor.rugs.Count; k++) index[floor.rugs[k].id] = new PlanPart(PartKind.Rug, k, f);
                }
            if (plan.rooms != null) for (int r = 0; r < plan.rooms.Count; r++) index[plan.rooms[r].id] = new PlanPart(PartKind.Room, r);
            if (plan.roofs != null)
                for (int r = 0; r < plan.roofs.Count; r++)
                {
                    var roof = plan.roofs[r];
                    index[roof.id] = new PlanPart(PartKind.Roof, r);
                    if (roof.corners == null) continue;
                    for (int c = 0; c < roof.corners.Count; c++)
                    {
                        index[roof.corners[c].id] = new PlanPart(PartKind.RoofCorner, c, r);
                        index[roof.corners[c].edge] = new PlanPart(PartKind.RoofEdge, c, r);
                    }
                    if (roof.parts != null) for (int k = 0; k < roof.parts.Count; k++) index[roof.parts[k].id] = new PlanPart(PartKind.RoofPart, k, r);
                }
            if (plan.stairs != null) for (int i = 0; i < plan.stairs.Count; i++) index[plan.stairs[i].id] = new PlanPart(PartKind.Stairs, i);
            if (plan.railings != null) for (int i = 0; i < plan.railings.Count; i++) index[plan.railings[i].id] = new PlanPart(PartKind.Railing, i);
            if (plan.columns != null) for (int i = 0; i < plan.columns.Count; i++) index[plan.columns[i].id] = new PlanPart(PartKind.Column, i);
            if (plan.furniture != null) for (int i = 0; i < plan.furniture.Count; i++) index[plan.furniture[i].id] = new PlanPart(PartKind.Furniture, i);
            if (plan.arrays != null) for (int i = 0; i < plan.arrays.Count; i++) index[plan.arrays[i].id] = new PlanPart(PartKind.Array, i);
            if (plan.cutters != null) for (int i = 0; i < plan.cutters.Count; i++) index[plan.cutters[i].id] = new PlanPart(PartKind.Cutter, i);
            return index;
        }
    }

    /// <summary>
    /// A reference to one part of a 3.0 building that outlives edits, save and reopen: the building and the part's id.
    /// It finds the part again after an Undo, and nothing once the part is deleted; it never finds another part.
    /// </summary>
    [Serializable]
    public struct PartRef
    {
        public BuildingData building;
        public PartId id;

        public PartRef(BuildingData building, PartId id) { this.building = building; this.id = id; }

        public bool TryResolve(out PlanPart part)
        {
            part = default;
            return building != null && building.TryFind(id, out part);
        }
    }
}
