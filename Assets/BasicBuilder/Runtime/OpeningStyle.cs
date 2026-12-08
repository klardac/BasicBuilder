using UnityEngine;

namespace BasicBuilder
{
    public enum StyleModel
    {
        /// <summary>Only the hole.</summary>
        None = 0,
        /// <summary>A generated frame with glass or a door leaf.</summary>
        Generated = 1,
        /// <summary>A window or door prefab.</summary>
        Prefab = 2,
    }

    /// <summary>
    /// A reusable window, door or niche: size, shape, trim, sill, materials and model. Pick it in Place Openings (or the
    /// Styles window) and click on walls; apply it to selected openings to change them all at once.
    /// </summary>
    [CreateAssetMenu(menuName = "Basic Builder/Opening Style", fileName = "Opening Style", order = 300)]
    public sealed class OpeningStyle : ScriptableObject
    {
        public OpeningKind kind = OpeningKind.Window;
        public OpeningShape shape = OpeningShape.Rectangle;
        [Min(0.05f)] public float width = 1.2f;
        [Min(0.05f)] public float height = 1.4f;
        [Min(0f), Tooltip("Arch rise; 0 = a half circle.")] public float archRise;
        [Range(1, 16)] public int smoothness = 4;
        [Min(0f), Tooltip("Height of a window's bottom above the wall's bottom (m).")] public float sillHeight = 0.9f;
        [Min(0.01f)] public float nicheDepth = 0.1f;

        [Header("Surfaces")]
        public Material jambMaterial;
        public bool trim;
        public TrimSides trimSides = TrimSides.Outside;
        [Min(0.005f)] public float trimWidth = 0.08f;
        [Min(0.002f)] public float trimDepth = 0.03f;
        public Material trimMaterial;
        public bool sill;
        [Min(0f)] public float sillDepth = 0.03f;
        [Min(0f)] public float sillOverhang = 0.04f;
        [Min(0.005f)] public float sillThickness = 0.05f;

        [Header("Model")]
        public StyleModel model = StyleModel.Generated;
        public GameObject prefab;
        public OpeningModelStyle modelStyle = OpeningModelStyle.Window;
        [Min(1)] public int columns = 2;
        [Min(1)] public int rows = 1;
        [Min(0.01f)] public float frameWidth = 0.06f;
        [Min(0.01f)] public float frameDepth = 0.07f;
        public Material frameMaterial;
        public Material glassMaterial;
        public Material leafMaterial;
    }
}
