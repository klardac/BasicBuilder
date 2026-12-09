using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Put on your own window or door model (a child of the opening): this object's position is the bottom middle of
    /// the frame and <see cref="size"/> its outer width and height. The hole then fits the frame exactly (handles, sills
    /// or anything else sticking out do not count), or, with Scale To Hole, the model is scaled to the hole.
    /// Scripts and animations on the model stay as they are.
    /// </summary>
    [AddComponentMenu("Basic Builder/Opening Frame")]
    public sealed class BuilderOpeningFrame : MonoBehaviour
    {
        [Tooltip("The frame's outer width and height in this object's units (before its scale).")]
        public Vector2 size = new Vector2(1f, 2f);

        [Tooltip("Scale the model so its frame matches the hole. Off: the hole takes the frame's size.")]
        public bool scaleToHole;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, size.y * 0.5f, 0f), new Vector3(size.x, size.y, 0f));
        }
    }
}
