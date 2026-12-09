using UnityEngine;

namespace BasicBuilder
{
    public enum OpeningModelStyle
    {
        /// <summary>A frame with glazing bars (mullions and transoms) and glass.</summary>
        Window = 0,
        /// <summary>A frame and a solid leaf.</summary>
        Door = 1,
        /// <summary>A frame with glazing bars and glass down to the floor.</summary>
        GlassDoor = 2,
    }

    /// <summary>
    /// A window or door model generated for the <see cref="BuilderOpening"/> on the same object: a frame that follows
    /// the hole (rectangle, arch or circle), glazing bars and glass, or a door leaf. No model prefab is needed; the
    /// model resizes with the hole. Its mesh is generated in the editor; bake it to keep the mesh.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BuilderOpening), typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Opening Model")]
    public sealed class BuilderOpeningModel : MonoBehaviour
    {
        [SerializeField, Tooltip("Window: frame, glazing bars and glass. Door: frame and a leaf. Glass Door: a frame with glass down to the floor.")] internal OpeningModelStyle style = OpeningModelStyle.Window;

        [SerializeField, Min(0.01f), Tooltip("Frame width seen from the front (m).")]
        internal float frameWidth = 0.06f;

        [SerializeField, Min(0.01f), Tooltip("Frame depth through the wall (m).")]
        internal float frameDepth = 0.07f;

        [SerializeField, Tooltip("Where the frame sits in the wall's thickness, from its middle (m, + = towards the opening's front).")]
        internal float depthOffset;

        [SerializeField, Min(1), Tooltip("Panes across (rectangular openings).")]
        internal int columns = 2;

        [SerializeField, Min(1), Tooltip("Panes up (rectangular openings).")]
        internal int rows = 1;

        [SerializeField, Min(0.005f), Tooltip("Width of the glazing bars (m).")]
        internal float barWidth = 0.035f;

        [SerializeField, Tooltip("Thickness of the glass (m)."), Min(0.002f)] internal float glassThickness = 0.008f;

        [SerializeField, Min(0.01f), Tooltip("Door leaf thickness (m).")]
        internal float leafThickness = 0.045f;

        [SerializeField, Tooltip("Material of the frame and the bars.")] internal Material frameMaterial;

        [SerializeField, Tooltip("Glass. Empty = a transparent-looking default is not made: the frame material is used.")]
        internal Material glassMaterial;

        [SerializeField, Tooltip("Door leaf. Empty = frame material.")]
        internal Material leafMaterial;

        [SerializeField, HideInInspector] internal string signature = "";
    }
}
