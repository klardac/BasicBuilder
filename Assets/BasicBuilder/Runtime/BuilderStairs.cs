using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>What a stair module is.</summary>
    public enum StairModuleKind
    {
        /// <summary>A run of steps.</summary>
        Flight = 0,
        /// <summary>A flat landing; it can turn the stairs.</summary>
        Landing = 1,
    }

    /// <summary>Where the stairs go after a landing.</summary>
    public enum StairTurn
    {
        Straight = 0,
        /// <summary>90° to the left (seen walking up).</summary>
        Left = 1,
        /// <summary>90° to the right.</summary>
        Right = 2,
        /// <summary>Back the other way, the next flight on the left.</summary>
        UTurnLeft = 3,
        /// <summary>Back the other way, the next flight on the right.</summary>
        UTurnRight = 4,
    }

    /// <summary>How the stairs are filled.</summary>
    public enum StairStyle
    {
        /// <summary>Solid down to the stairs' bottom (a block of steps).</summary>
        Solid = 0,
        /// <summary>A slab of even thickness under the steps (concrete stairs).</summary>
        Slab = 1,
        /// <summary>A ramp: each flight one slope (its riser over its going), the landings flat.</summary>
        Ramp = 2,
    }

    /// <summary>One module of a staircase: a flight of steps or a landing.</summary>
    [Serializable]
    public struct StairModule
    {
        [Tooltip("Flight: a run of steps. Landing: a flat rest between flights.")] public StairModuleKind kind;

        [Min(1), Tooltip("Steps of a flight (risers). With Auto Steps on this is the flight's share of the steps.")]
        public int steps;

        [Min(0f), Tooltip("Depth of a straight landing (m). 0 = the stairs' width.")]
        public float depth;

        [Tooltip("Where the stairs go after this landing.")]
        public StairTurn turn;

        public static StairModule Flight(int steps) => new StairModule { kind = StairModuleKind.Flight, steps = Mathf.Max(1, steps) };
        public static StairModule Landing(StairTurn turn, float depth = 0f) => new StairModule { kind = StairModuleKind.Landing, steps = 1, turn = turn, depth = depth };
    }

    /// <summary>
    /// Modular stairs: flights and landings in any order (straight, L, U and longer runs). The rise comes from the
    /// level (floor to the next floor); the steps share it evenly. The object's origin is the middle of the first
    /// step's front edge, on the floor, and the stairs climb along +Z. Its mesh is generated in the editor; bake it
    /// to keep the mesh and drop the settings.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Basic Builder/Stairs")]
    public sealed class BuilderStairs : MonoBehaviour
    {
        [SerializeField, Tooltip("The flights and landings, bottom to top, with their turns. The steps share the rise evenly.")] internal List<StairModule> modules = new List<StairModule> { StairModule.Flight(16) };

        [SerializeField, Min(0.3f), Tooltip("Width of the flights (m).")]
        internal float width = 1.0f;

        [SerializeField, Min(0.1f), Tooltip("Tread depth: how far each step goes forward (m).")]
        internal float going = 0.28f;

        [SerializeField, Tooltip("Rise from the level: up to the next level's floor.")]
        internal bool autoRise = true;

        [SerializeField, Min(0.05f), Tooltip("Total rise (m) when it does not come from the level.")]
        internal float rise = 3f;

        [SerializeField, Tooltip("Choose the number of steps from the rise and the preferred riser height.")]
        internal bool autoSteps = true;

        [SerializeField, Min(0.05f), Tooltip("Preferred riser height for Auto Steps (m).")]
        internal float targetRiser = 0.175f;

        [SerializeField, Tooltip("Solid: a block of steps down to the floor. Slab: concrete stairs, an even slab under the steps. Ramp: each flight one slope.")] internal StairStyle style = StairStyle.Solid;

        [SerializeField, Min(0.02f), Tooltip("Thickness of a slab stair, measured square to the slope (m).")]
        internal float slabThickness = 0.15f;

        [SerializeField, Min(0f), Tooltip("How far a tread overhangs the riser below it (m).")]
        internal float nosing = 0.02f;

        [SerializeField, Min(0.005f), Tooltip("Thickness of the overhanging tread edge (m).")]
        internal float nosingThickness = 0.03f;

        [SerializeField, Min(0f), Tooltip("Gap between the two flights of a U-turn (m).")]
        internal float uTurnGap = 0.1f;

        [SerializeField, Tooltip("Treads and risers.")]
        internal Material stepMaterial;

        [SerializeField, Tooltip("Side faces (stringers). Empty = step material.")]
        internal Material sideMaterial;

        [SerializeField, Tooltip("Underside, back and bottom. Empty = side material.")]
        internal Material undersideMaterial;

        [SerializeField, Tooltip("Mesh: the exact steps. Ramp: smooth slopes, easier to walk with a character controller.")]
        internal StairCollider colliderMode = StairCollider.Ramp;

        [SerializeField, HideInInspector] internal string signature = "";

        public IReadOnlyList<StairModule> Modules => modules;
    }

    /// <summary>The collider kept with the stairs' mesh.</summary>
    public enum StairCollider
    {
        None = 0,
        /// <summary>A Mesh Collider with the exact steps.</summary>
        Mesh = 1,
        /// <summary>A Mesh Collider with smooth slopes over the flights.</summary>
        Ramp = 2,
    }
}
