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
        [Tooltip("Wall thickness (m).")] [Min(0.01f)] public float thickness = 0.2f;
        [Tooltip("Where the drawn line runs: the wall's middle, its front face or its back face.")] public WallAlignment alignment = WallAlignment.Center;
        [Tooltip("Height from the level (up to the next slab).")] public bool autoHeight = true;
        [Min(0.05f)] public float height = 2.8f;
        [Tooltip("A texture for the wall: a material is made for it (used when Front Material is empty).")]
        public Texture2D texture;
        [Tooltip("Material of the wall's front face.")] public Material frontMaterial;
        [Tooltip("Material of the wall's back face. Empty = the front's.")] public Material backMaterial;
        [Tooltip("Material of the wall's top and ends.")] public Material edgeMaterial;
        [Tooltip("Material of the openings' inner faces.")] public Material jambMaterial;

        [Header("Mouldings")]
        [Tooltip("Add a skirting along the wall.")] public bool skirting;
        [Tooltip("Add a cornice along the wall's top.")] public bool cornice;
        [Tooltip("Which faces get the skirting and cornice.")] public MouldingSides mouldingSides = MouldingSides.Both;
        [Tooltip("Material of the skirting and cornice.")] public Material mouldingMaterial;
    }
}
