using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A whole 3.0 building kept as an asset (M6.3): its plan, without its building id. Placed, it is a building of its own.</summary>
    internal sealed class PlanBuildingPreset : ScriptableObject
    {
        public BuildingPlan plan;
    }
}
