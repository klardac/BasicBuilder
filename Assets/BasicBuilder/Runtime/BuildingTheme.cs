using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// The materials of a whole building (Building > Theme). A part takes its material from here wherever it has none of its
    /// own, so changing the theme, or a material in it, changes every part at once; materials given by hand stay.
    /// </summary>
    [CreateAssetMenu(menuName = "Basic Builder/Building Theme", fileName = "Building Theme", order = 302)]
    public sealed class BuildingTheme : ScriptableObject
    {
        [Header("Walls")]
        [Tooltip("Outer face of closed walls, gable walls, parapets and chimneys.")] public Material wallOutside;
        [Tooltip("Inner face of closed walls, and both faces of the others.")] public Material wallInside;
        [Tooltip("Tops and ends of walls.")] public Material wallEdge;
        [Tooltip("Inner faces of the openings (reveals).")] public Material reveal;
        [Tooltip("Trims and sills of the openings, mouldings, chimney caps.")] public Material trim;

        [Header("Floors")]
        [Tooltip("Tops of floors.")] public Material floor;
        [Tooltip("Edges of floors.")] public Material floorEdge;
        [Tooltip("Undersides of floors and roofs.")] public Material ceiling;

        [Header("Roof")]
        [Tooltip("Roof surface.")] public Material roof;
        [Tooltip("Eaves, verges and gutters.")] public Material eaves;

        [Header("Doors and windows")]
        [Tooltip("Frames of windows and doors.")] public Material frame;
        [Tooltip("Glass.")] public Material glass;
        [Tooltip("Door leaves and shutters.")] public Material door;

        [Header("Stairs, railings and columns")]
        [Tooltip("Stairs.")] public Material stairs;
        [Tooltip("Railings.")] public Material railing;
        [Tooltip("Columns.")] public Material column;
    }
}
