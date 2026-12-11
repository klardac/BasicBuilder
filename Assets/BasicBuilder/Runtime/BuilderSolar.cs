using UnityEngine;

namespace BasicBuilder
{
    /// <summary>What sits on the roof to use the sun.</summary>
    public enum SolarKind
    {
        /// <summary>Photovoltaic panels in rows and columns.</summary>
        Panels = 0,
        /// <summary>A solar water heater: collectors with a hot water tank along their top.</summary>
        WaterHeater = 1,
    }

    /// <summary>
    /// Solar panels or a solar water heater on a <see cref="BuilderRoof"/> it is placed under. They lie on the slope where
    /// they are moved to; on a flat roof they stand on a frame, tilted to the sun. Its mesh is generated in the editor;
    /// bake it to keep the mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Solar")]
    public sealed class BuilderSolar : MonoBehaviour
    {
        [SerializeField, Tooltip("Photovoltaic panels, or a water heater: collectors and a hot water tank.")]
        internal SolarKind kind = SolarKind.Panels;

        [SerializeField, Range(1, 12), Tooltip("Panels side by side, along the eaves.")]
        internal int columns = 3;

        [SerializeField, Range(1, 6), Tooltip("Rows of panels, up the slope.")]
        internal int rows = 1;

        [SerializeField, Min(0.3f), Tooltip("Width of one panel (m).")]
        internal float panelWidth = 1.05f;

        [SerializeField, Min(0.3f), Tooltip("Length of one panel, up the slope (m).")]
        internal float panelLength = 1.7f;

        [SerializeField, Range(0f, 60f), Tooltip("On a flat roof: how far they are tilted up to the sun (degrees). On a slope they lie on it.")]
        internal float tilt = 30f;

        [SerializeField, Tooltip("The panels' glass. Empty = the pipeline's default material.")]
        internal Material panelMaterial;

        [SerializeField, Tooltip("Frames and stand. Empty = panel material.")]
        internal Material frameMaterial;

        [SerializeField, Tooltip("The water heater's tank. Empty = frame material.")]
        internal Material tankMaterial;

        [SerializeField, HideInInspector] internal string signature = "";

        /// <summary>The roof it is on.</summary>
        public BuilderRoof Roof => transform.parent != null ? transform.parent.GetComponentInParent<BuilderRoof>(true) : null;
    }
}
