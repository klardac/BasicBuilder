using UnityEngine;

namespace BasicBuilder
{
    /// <summary>How a boolean cutter cuts.</summary>
    public enum CutterMode
    {
        /// <summary>Woven where it can be (a prism square to a wall or floor), a boolean elsewhere.</summary>
        Auto = 0,
        /// <summary>Always woven into the part's quad grid: its outline seen along the face's normal becomes an opening.</summary>
        Woven = 1,
        /// <summary>Always a true boolean of the shape (followed by a pass that turns the cut faces back into quads).</summary>
        Boolean = 2,
    }

    /// <summary>Which parts a cutter cuts.</summary>
    [System.Flags]
    public enum CutterTargets
    {
        Walls = 1,
        Floors = 2,
        Roofs = 4,
        /// <summary>Columns, stairs, railings, mouldings and generated models.</summary>
        OtherParts = 8,
        /// <summary>Imported meshes with a Cut Target.</summary>
        ImportedMeshes = 16,
        Everything = Walls | Floors | Roofs | OtherParts | ImportedMeshes,
    }

    /// <summary>
    /// Cuts its own closed mesh (the MeshFilter on this object: a box, a cylinder, a sphere or any closed model) out of
    /// the Basic Builder parts and Cut Targets it touches. A cutter that passes square through a wall or a floor is woven
    /// into the part's quad grid like an opening; any other shape is subtracted with a boolean and the cut faces are
    /// turned back into quads. Move, turn and scale it freely: the parts follow. Its renderer, if any, is hidden.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter))]
    [AddComponentMenu("Basic Builder/Boolean Cutter")]
    [ExecuteAlways]
    public sealed class BuilderBooleanCutter : MonoBehaviour
    {
        [SerializeField, Tooltip("Auto: woven into the quad grid where the cutter goes square through a wall or floor, a boolean elsewhere. Woven: always woven. Boolean: always a true boolean of the shape.")] internal CutterMode mode = CutterMode.Auto;

        [SerializeField, Tooltip("Which kinds of parts this cutter cuts.")] internal CutterTargets targets = CutterTargets.Everything;

        [SerializeField, Tooltip("Material of the reveals of a woven cut. Empty = the part's own reveal material (a boolean cut always uses the part's).")]
        internal Material revealMaterial;

        public CutterMode Mode => mode;

        // a cutter is a tool, not a part of the building: its own renderer (a primitive's, say) stays off
        void Reset() => HideRenderer();

        void OnEnable()
        {
#if UNITY_EDITOR
            Enabled.Add(this);
            // in edit mode only Reset hides it, as before (nothing changes a scene as it opens)
            if (!Application.isPlaying) return;
#endif
            HideRenderer();
        }

#if UNITY_EDITOR
        void OnDisable() => Enabled.Remove(this);

        /// <summary>The cutters on in loaded scenes and prefabs (editor only): the editor finds them here, not by a search of the scene.</summary>
        internal static readonly System.Collections.Generic.HashSet<BuilderBooleanCutter> Enabled = new System.Collections.Generic.HashSet<BuilderBooleanCutter>();
#endif

        void HideRenderer()
        {
            if (TryGetComponent<Renderer>(out var r) && r.enabled) r.enabled = false;
        }
    }
}
