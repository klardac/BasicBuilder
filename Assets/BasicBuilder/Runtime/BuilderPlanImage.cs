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
    [ExecuteAlways] // OnEnable in the editor too: the registry the 3.0 buildings move their images with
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

        [SerializeField, Tooltip("A 3.0 building the image lies in (M7.5), on its level below.")]
        internal BuildingData building;

        [SerializeField, Tooltip("The 3.0 building's level the image lies on: it stays just above its floor.")]
        internal PartId planLevel;

#if UNITY_EDITOR
        /// <summary>The images open, so a 3.0 building's change can move those on its levels.</summary>
        internal static readonly System.Collections.Generic.HashSet<BuilderPlanImage> All = new System.Collections.Generic.HashSet<BuilderPlanImage>();
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
#endif
    }
}
