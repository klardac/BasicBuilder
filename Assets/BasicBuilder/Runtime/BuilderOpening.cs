using UnityEngine;

namespace BasicBuilder
{
    public enum OpeningKind
    {
        /// <summary>A hole through the wall above its bottom.</summary>
        Window = 0,
        /// <summary>A hole through the wall that starts at the wall's bottom (no threshold).</summary>
        Door = 1,
        /// <summary>A recess in one face of the wall.</summary>
        Niche = 2,
    }

    /// <summary>Which faces of the wall get the trim (seen from the opening: Outside is the side it faces).</summary>
    public enum TrimSides
    {
        Outside = 0,
        Inside = 1,
        Both = 2,
    }

    public enum OpeningShape
    {
        Rectangle = 0,
        /// <summary>A rectangle with a round (or elliptical) top.</summary>
        Arch = 1,
        /// <summary>A circle or an ellipse.</summary>
        Circle = 2,
    }

    /// <summary>
    /// An opening in its parent <see cref="BuilderWall"/>. The object's origin is the bottom middle of the opening
    /// on the wall's centre plane; it faces out of the wall (+Z) and slides along the wall when moved.
    /// Put the window or door model under it, or on the same object.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Opening")]
    public sealed class BuilderOpening : MonoBehaviour
    {
        [SerializeField, Tooltip("Window: a hole at its sill height. Door: a hole from the floor up. Niche: a recess that does not go through.")] internal OpeningKind kind = OpeningKind.Window;
        [SerializeField, Tooltip("Rectangle, arch (a round top) or circle.")] internal OpeningShape shape = OpeningShape.Rectangle;

        [SerializeField, Tooltip("Width of the hole (m)."), Min(0.05f)] internal float width = 1.2f;
        [SerializeField, Tooltip("Height of the hole (m)."), Min(0.05f)] internal float height = 1.4f;

        [SerializeField, Min(0f), Tooltip("Arch: height of the round top. 0 = half the width (a half circle).")]
        internal float archRise;

        [SerializeField, Range(1, 16), Tooltip("Segments per quarter circle of round shapes.")]
        internal int smoothness = 4;

        [SerializeField, Min(0.01f), Tooltip("Niche: depth of the recess (m).")]
        internal float nicheDepth = 0.1f;

        [SerializeField, Tooltip("Face the wall's back side (the model and a niche are on the back).")]
        internal bool faceBack;

        [SerializeField, Tooltip("Position of the hole relative to this object (x along the wall, y up). Set by Fit To Model.")]
        internal Vector2 holeOffset;

        [SerializeField, Min(0f), Tooltip("Window: height of the hole's bottom above the wall's bottom when it is dropped onto a wall from the Project window or the Library.")]
        internal float placeHeight = 0.9f;

        [SerializeField, Tooltip("Keep the opening on the wall: centred in its thickness, facing out, inside the wall.")]
        internal bool snapToWall = true;

        [SerializeField, Tooltip("Material of the hole's inner faces (reveals) and a niche's back. Empty = the wall's Openings material.")]
        internal Material jambMaterial;

        [SerializeField, Tooltip("A frame (casing) around the hole on the wall's face.")]
        internal bool trim;

        [SerializeField, Tooltip("Which face gets the trim: Outside (the face the opening faces), Inside, or both.")] internal TrimSides trimSides = TrimSides.Outside;

        [SerializeField, Min(0.005f), Tooltip("Trim width on the wall's face (m).")]
        internal float trimWidth = 0.08f;

        [SerializeField, Min(0.002f), Tooltip("How far the trim stands out from the wall (m).")]
        internal float trimDepth = 0.03f;

        [SerializeField, Tooltip("Trim and sill material. Empty = the hole's reveal material.")]
        internal Material trimMaterial;

        [SerializeField, Tooltip("A sill under a window, standing out further than the trim.")]
        internal bool sill;

        [SerializeField, Min(0f), Tooltip("How much further the sill stands out than the trim (m).")]
        internal float sillDepth = 0.03f;

        [SerializeField, Min(0f), Tooltip("How far the sill runs past the trim on each side (m).")]
        internal float sillOverhang = 0.04f;

        [SerializeField, Min(0.005f), Tooltip("Sill thickness (m).")]
        internal float sillThickness = 0.05f;

        public OpeningKind Kind => kind;
        public OpeningShape Shape => shape;
        public float Width => width;
        public float Height => height;
        public bool FaceBack => faceBack;

        /// <summary>The wall this opening cuts.</summary>
        public BuilderWall Wall => transform.parent != null ? transform.parent.GetComponentInParent<BuilderWall>(true) : null;

        /// <summary>The imported mesh this opening cuts (when it is not under a Basic Builder wall).</summary>
        public BuilderCutTarget CutTarget => Wall == null && transform.parent != null ? transform.parent.GetComponentInParent<BuilderCutTarget>(true) : null;
    }
}
