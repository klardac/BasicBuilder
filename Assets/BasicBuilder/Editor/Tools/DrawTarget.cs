using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Where a drawing tool draws and which system its drawing goes to (M2: one tool set, each system its own data): the
    /// selected 2.x building's active level, the selected 3.0 building's level, or a new building of the system new buildings
    /// are made with. Mouse input, snapping, the measurements, the preview and Esc are the tool's own, the same for both.
    /// </summary>
    internal readonly struct DrawTarget
    {
        /// <summary>Legacy or Plan: what the drawing is written to.</summary>
        public readonly BackendKind system;
        /// <summary>The space the drawing's plan is in: a 2.x level, a 3.0 building; null for a new building (the world).</summary>
        public readonly Transform frame;
        /// <summary>The world height of the floor drawn on.</summary>
        public readonly float floorY;
        /// <summary>A 3.0 building drawn on (null: a new one is made when the drawing is finished).</summary>
        public readonly BuildingData data;
        /// <summary>The 3.0 level drawn on.</summary>
        public readonly PartId level;
        /// <summary>The stage drawn in (the scene, or the prefab being edited).</summary>
        public readonly UnityEditor.SceneManagement.Stage stage;

        DrawTarget(BackendKind system, Transform frame, float floorY, BuildingData data, PartId level)
        {
            this.system = system; this.frame = frame; this.floorY = floorY; this.data = data; this.level = level;
            stage = UnityEditor.SceneManagement.StageUtility.GetCurrentStage();
        }

        /// <summary>The same system, building, level (2.x: level object) and stage: a drawing started on one can go on.</summary>
        public bool Same(DrawTarget o) => system == o.system && data == o.data && level == o.level && frame == o.frame && stage == o.stage;

        /// <summary>The target of the current context (a Mixed selection draws nothing: the router keeps the tool off).</summary>
        public static DrawTarget Current()
        {
            var kind = BuilderContext.ActiveBackend;
            if (kind == BackendKind.Plan && BuilderContext.ActiveBuilding is BuildingData d && d.Plan != null && d.Plan.levels.Count > 0)
            {
                var level = BuilderContext.ActiveLevelId;
                int i = d.Plan.levels.FindIndex(l => l.id == level);
                if (i < 0) { i = 0; level = d.Plan.levels[0].id; }
                float y = d.transform.TransformPoint(new Vector3(0f, d.Plan.levels[i].elevation, 0f)).y;
                return new DrawTarget(BackendKind.Plan, d.transform, y, d, level);
            }
            if (kind == BackendKind.None && BuilderContext.NewBuildingSystem == BackendKind.Plan)
                return new DrawTarget(BackendKind.Plan, null, 0f, null, PartId.None);
            var parent = PartOps.DefaultParent(out float floorY);
            return new DrawTarget(BackendKind.Legacy, parent, floorY, null, PartId.None);
        }

        public bool IsPlan => system == BackendKind.Plan;

        /// <summary>A world point in the drawing's plan (x, z).</summary>
        public Vector3 ToLocal(Vector3 world) => frame != null ? frame.InverseTransformPoint(world) : world;
        public Vector3 ToWorld(Vector3 local) => frame != null ? frame.TransformPoint(local) : local;
    }
}
