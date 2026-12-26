using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// On a 3.0 building's "Colliders" child: what its colliders are made with. They are made again from the plan when it
    /// changes (on release, never during a drag); this child, its layer and these settings stay, as does anything on the
    /// building itself (a Rigidbody, its layer, scripts).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class BuildingColliders : MonoBehaviour
    {
        [Tooltip("The colliders are triggers.")] public bool isTrigger;
        [Tooltip("Physics material for every collider. Empty: the project's default.")] public PhysicsMaterial material;
        [SerializeField, HideInInspector] internal string key = "";
    }
}
