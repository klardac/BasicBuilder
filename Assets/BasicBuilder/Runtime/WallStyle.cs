using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A reusable wall: thickness, alignment, height, materials and mouldings. Pick it in Draw Walls (or the Styles
    /// window); apply it to selected walls to change them all at once.
    /// </summary>
    [CreateAssetMenu(menuName = "Basic Builder/Wall Style", fileName = "Wall Style", order = 301)]
    public sealed class WallStyle : ScriptableObject
    {
        [Min(0.01f)] public float thickness = 0.2f;
        public WallAlignment alignment = WallAlignment.Center;
        [Tooltip("Height from the level (up to the next slab).")] public bool autoHeight = true;
        [Min(0.05f)] public float height = 2.8f;
        [Tooltip("A texture for the wall: a material is made for it (used when Front Material is empty).")]
        public Texture2D texture;
        public Material frontMaterial;
        public Material backMaterial;
        public Material edgeMaterial;
        public Material jambMaterial;

        [Header("Mouldings")]
        public bool skirting;
        public bool cornice;
        public MouldingSides mouldingSides = MouldingSides.Both;
        public Material mouldingMaterial;
    }
}
