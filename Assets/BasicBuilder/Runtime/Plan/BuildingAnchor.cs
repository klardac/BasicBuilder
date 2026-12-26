using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// Keeps a GameObject on one part of a 3.0 building (a wall face, an opening, a floor), so it goes with the part when the
    /// part is edited: a picture or a socket on a wall, a door or window model in its opening, a lamp on a floor, an object
    /// with scripts of its own. Its place is kept in the part's own frame:
    /// <list type="bullet">
    /// <item>a wall edge: x metres along the edge from its start corner, y above the wall's bottom, z out of the face;</item>
    /// <item>an opening: from the middle of its bottom on the face, x along the wall, y up, z out of the face;</item>
    /// <item>a floor: x and z in the building's plan, y above the floor's top.</item>
    /// </list>
    /// When the part is deleted the object stays where it was and the anchor says so (<see cref="Lost"/>); it never moves to
    /// another part. In a player build it does nothing: the object is already where the editor put it.
    /// </summary>
    [DisallowMultipleComponent, ExecuteAlways]
    [AddComponentMenu("Basic Builder/Building Anchor")]
    public sealed class BuildingAnchor : MonoBehaviour
    {
        /// <summary>The part it is on: a wall edge, an opening or a floor.</summary>
        [Tooltip("The part it is on: a wall edge, an opening or a floor of a 3.0 building.")] public PartRef target;
        /// <summary>On the wall's back face (for a wall edge or an opening).</summary>
        [Tooltip("On the wall's back face (for a wall edge or an opening).")] public bool back;
        /// <summary>Its place in the part's frame (see the class).</summary>
        [Tooltip("Its place on the part (m): along the wall, up, out of the face; on a floor: plan x, up, plan z.")] public Vector3 local;
        /// <summary>Its turn in the part's frame: none faces out of the wall (forward is the face's normal).</summary>
        [Tooltip("Its turn on the part: none faces out of the wall.")] public Quaternion turn = Quaternion.identity;

        /// <summary>True when its part is no longer in its building (deleted, or the building gone).</summary>
        public bool Lost => !target.TryResolve(out _);

        internal static readonly List<BuildingAnchor> All = new List<BuildingAnchor>();

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
    }
}
