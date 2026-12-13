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

    /// <summary>How a door's leaf is hung.</summary>
    public enum DoorLeaves
    {
        /// <summary>One leaf, hinged on its left (seen from the opening's front).</summary>
        HingeLeft = 0,
        /// <summary>One leaf, hinged on its right.</summary>
        HingeRight = 1,
        /// <summary>Two leaves meeting in the middle, hinged on both sides.</summary>
        Double = 2,
    }

    /// <summary>What a door's leaf looks like.</summary>
    public enum LeafDesign
    {
        /// <summary>A flat board.</summary>
        Plain = 0,
        /// <summary>Raised panels on both faces.</summary>
        Panels = 1,
        /// <summary>Glass in its upper half, a panel in its lower half.</summary>
        Glazed = 2,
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

        [SerializeField, Min(0f), Tooltip("Doors: height of a threshold across the bottom of the opening (m), in the frame's material. The leaf is as much shorter from below. 0 = none.")]
        internal float threshold;

        [SerializeField, Tooltip("Plain: a flat board. Panels: raised panels on both faces. Glazed: glass in the upper half.")]
        internal LeafDesign leafDesign = LeafDesign.Plain;

        [SerializeField, Range(1, 6), Tooltip("Panels on the leaf.")]
        internal int leafPanels = 2;

        [SerializeField, Tooltip("A lever handle on both faces of the leaf.")]
        internal bool handle;

        [SerializeField, Range(0f, 120f), Tooltip("Turns the window's sash open (degrees): two wings when there are two or more panes across, else one. Rectangular windows only.")]
        internal float sashAngle;

        [SerializeField, Tooltip("Louvred shutters, folded back on the wall on both sides of the window. Not on round ones.")]
        internal bool shutters;

        [SerializeField, Tooltip("A flower box under the window.")]
        internal bool flowerBox;

        [SerializeField, Tooltip("Material of the frame and the bars.")] internal Material frameMaterial;

        [SerializeField, Tooltip("Glass. Empty = a transparent-looking default is not made: the frame material is used.")]
        internal Material glassMaterial;

        [SerializeField, Tooltip("Door leaf. Empty = frame material.")]
        internal Material leafMaterial;

        [SerializeField, Tooltip("Door handle. Empty = frame material.")]
        internal Material handleMaterial;

        [SerializeField, Tooltip("Shutters and flower box. Empty = leaf material.")]
        internal Material shutterMaterial;

        [SerializeField, Tooltip("Doors: the leaf is a part of its own that swings on its hinges; a Door component opens and closes it in Play mode. Off: the leaf is part of the model's mesh.")]
        internal bool openable = true;

        [SerializeField, Tooltip("One leaf hinged on the left or the right (seen from the opening's front), or two leaves meeting in the middle.")]
        internal DoorLeaves leaves = DoorLeaves.HingeLeft;

        [SerializeField, Tooltip("On: the leaf swings out to the opening's front (the side it faces). Off: to its back.")]
        internal bool swingsToFront;

        [SerializeField, Range(10f, 180f), Tooltip("How far the leaf turns when the door is open (°).")]
        internal float openAngle = 90f;

        [SerializeField, HideInInspector] internal string signature = "";
    }
}
