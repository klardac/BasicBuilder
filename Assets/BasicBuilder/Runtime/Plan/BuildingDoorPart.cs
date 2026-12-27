using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Marks an object a 3.0 building made for one of its Interactive doors (M4.5): the opening it belongs to (an id in the
    /// building it is under) and which of its leaves it is (-1: the parent of a double door's two leaves). Made and kept up
    /// to date by the building; it is moved, never made again, when the opening moves.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BuildingDoorPart : MonoBehaviour
    {
        [Tooltip("The opening (in the building this is under) whose door this is. Set by the building.")]
        public PartId opening;
        [Tooltip("Which of the door's leaves this is (-1: the parent of a double door's two). Set by the building.")]
        public int leaf;
    }
}
