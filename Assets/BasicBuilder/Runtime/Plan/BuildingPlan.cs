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
        public const int Current = 1;

        public int schema = Current;
        public PartId building;
        public List<PlanLevel> levels = new List<PlanLevel>();
        public List<PlanWall> walls = new List<PlanWall>();
        public List<PlanOpening> openings = new List<PlanOpening>();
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
    }
}
