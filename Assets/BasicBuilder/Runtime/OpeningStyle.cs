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
        [Tooltip("Window, door or niche.")] public OpeningKind kind = OpeningKind.Window;
        [Tooltip("Rectangle, arch or circle.")] public OpeningShape shape = OpeningShape.Rectangle;
        [Tooltip("Width of the hole (m).")] [Min(0.05f)] public float width = 1.2f;
        [Tooltip("Height of the hole (m).")] [Min(0.05f)] public float height = 1.4f;
        [Min(0f), Tooltip("Arch rise; 0 = a half circle.")] public float archRise;
        [Range(1, 16)] public int smoothness = 4;
        [Min(0f), Tooltip("Height of a window's bottom above the wall's bottom (m).")] public float sillHeight = 0.9f;
        [Min(0.01f)] public float nicheDepth = 0.1f;

        [Header("Surfaces")]
        [Tooltip("Material of the hole's inner faces (reveals). Empty = the wall's.")] public Material jambMaterial;
        [Tooltip("A frame (casing) around the hole on the wall's face.")] public bool trim;
        [Tooltip("Which face gets the trim: Outside, Inside or both.")] public TrimSides trimSides = TrimSides.Outside;
        [Tooltip("Trim width on the wall's face (m).")] [Min(0.005f)] public float trimWidth = 0.08f;
        [Tooltip("How far the trim stands out from the wall (m).")] [Min(0.002f)] public float trimDepth = 0.03f;
        [Tooltip("Material of the trim and the sill.")] public Material trimMaterial;
        [Tooltip("A sill under the window.")] public bool sill;
        [Tooltip("How much further the sill stands out than the trim (m).")] [Min(0f)] public float sillDepth = 0.03f;
        [Tooltip("How far the sill runs past the trim on each side (m).")] [Min(0f)] public float sillOverhang = 0.04f;
        [Tooltip("Sill thickness (m).")] [Min(0.005f)] public float sillThickness = 0.05f;

        [Header("Model")]
        [Tooltip("What fills the hole: nothing, a generated window or door, or your own prefab.")] public StyleModel model = StyleModel.Generated;
        [Tooltip("Your own window or door model (used when Model is Prefab).")] public GameObject prefab;
        [Tooltip("Generated model: window, door or glass door.")] public OpeningModelStyle modelStyle = OpeningModelStyle.Window;
        [Tooltip("Panes across.")] [Min(1)] public int columns = 2;
        [Tooltip("Panes up.")] [Min(1)] public int rows = 1;
        [Tooltip("Width of the model's frame (m).")] [Min(0.01f)] public float frameWidth = 0.06f;
        [Tooltip("Depth of the model's frame (m).")] [Min(0.01f)] public float frameDepth = 0.07f;
        [Tooltip("What a door's leaf looks like.")] public LeafDesign leafDesign;
        [Tooltip("Panels on a door's leaf.")] [Range(1, 6)] public int leafPanels = 2;
        [Tooltip("A handle on a door's leaf.")] public bool handle;
        [Tooltip("Height of a door's threshold (m); its leaf is as much shorter. 0 = none.")] [Min(0f)] public float threshold;
        [Tooltip("Shutters beside a window.")] public bool shutters;
        [Tooltip("A flower box under a window.")] public bool flowerBox;
        [Tooltip("Material of the model's frame and bars.")] public Material frameMaterial;
        [Tooltip("Material of the glass.")] public Material glassMaterial;
        [Tooltip("Material of a door's leaf.")] public Material leafMaterial;
        [Tooltip("Material of a door's handle.")] public Material handleMaterial;
        [Tooltip("Material of the shutters and the flower box.")] public Material shutterMaterial;
    }
}
