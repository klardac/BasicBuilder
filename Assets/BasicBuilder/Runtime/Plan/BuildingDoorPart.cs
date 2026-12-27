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
        public PartId opening;
        public int leaf;
    }
}
