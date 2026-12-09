using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// This part's textures, scaled, turned and moved on top of each material's own tiling (Basic Builder settings):
    /// planks running the other way in one room, bigger tiles on one wall. Add it to any Basic Builder part.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Basic Builder/Texture Tiling (UV)")]
    public sealed class BuilderUv : MonoBehaviour
    {
        [Tooltip("How many times bigger the texture is drawn (2 = twice as big).")]
        public Vector2 scale = Vector2.one;

        [Tooltip("Turns the texture (degrees).")]
        public float rotation;

        [Tooltip("Moves the texture (metres).")]
        public Vector2 offset;
    }
}
