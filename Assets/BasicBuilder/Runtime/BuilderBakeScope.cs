using UnityEngine;

namespace BasicBuilder
{
    /// <summary>Whether a part counts as inside or outside the building for an exterior-only bake and the lowest LOD.</summary>
    public enum BakeScope
    {
        /// <summary>Worked out from the building: inside when both its sides are over the level's floors.</summary>
        Auto = 0,
        /// <summary>Always kept: seen from outside.</summary>
        Exterior = 1,
        /// <summary>Left out of an exterior-only bake and the lowest LOD.</summary>
        Interior = 2,
    }

    /// <summary>
    /// Overrides how a bake sees this object and everything under it: inside or outside the building (see the Bake window's
    /// Exterior Only and Generate LODs). Without it, Basic Builder works it out.
    /// </summary>
    [AddComponentMenu("Basic Builder/Bake Scope")]
    [DisallowMultipleComponent]
    public sealed class BuilderBakeScope : MonoBehaviour
    {
        [Tooltip("Auto: worked out from the building. Exterior: always kept. Interior: left out of an exterior-only bake and the lowest LOD.")]
        public BakeScope scope = BakeScope.Auto;
    }
}
