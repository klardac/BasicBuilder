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
        [SerializeField] internal OpeningKind kind = OpeningKind.Window;
        [SerializeField] internal OpeningShape shape = OpeningShape.Rectangle;

        [SerializeField, Min(0.05f)] internal float width = 1.2f;
        [SerializeField, Min(0.05f)] internal float height = 1.4f;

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

        [SerializeField, Tooltip("Keep the opening on the wall: centred in its thickness, facing out, inside the wall.")]
        internal bool snapToWall = true;

        public OpeningKind Kind => kind;
        public OpeningShape Shape => shape;
        public float Width => width;
        public float Height => height;
        public bool FaceBack => faceBack;

        /// <summary>The wall this opening cuts.</summary>
        public BuilderWall Wall => transform.parent != null ? transform.parent.GetComponentInParent<BuilderWall>() : null;
    }
}
