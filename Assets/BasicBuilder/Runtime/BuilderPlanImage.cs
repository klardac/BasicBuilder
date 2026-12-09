using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A floor plan image laid flat under a level, to trace walls over. Editor only: the object is tagged EditorOnly
    /// (left out of builds), sits outside the building (left out of bakes and exports) and cannot be picked in the
    /// Scene view. Set its scale from two points of known distance in its inspector.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Plan Image")]
    public sealed class BuilderPlanImage : MonoBehaviour
    {
        [SerializeField, Tooltip("The plan to trace (a scan, a PDF page saved as PNG, a sketch).")]
        internal Texture2D image;

        [SerializeField, Range(0.05f, 1f), Tooltip("How see-through the image is.")]
        internal float opacity = 0.6f;

        [SerializeField, Min(0.1f), Tooltip("Width of the whole image in metres (its height follows the picture). Set it from two points with Set Scale.")]
        internal float width = 10f;

        [SerializeField, Tooltip("The level the image lies on: it stays just above that level's floor.")]
        internal BuildingLevel level;
    }
}
