using UnityEngine;

namespace BasicBuilder
{
    /// <summary>A copy made by a <see cref="BuilderArray"/>: it comes from the original and is laid out again with it.</summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class BuilderArrayCopy : MonoBehaviour
    {
        [SerializeField, HideInInspector] internal BuilderArray source;
        [SerializeField, HideInInspector] internal int index;

        public BuilderArray Source => source;
    }
}
