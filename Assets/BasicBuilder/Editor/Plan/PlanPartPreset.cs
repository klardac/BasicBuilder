using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A 3.0 part's settings kept as an asset (M6.3): a wall's, an opening's, a floor's, a roof's, a stairs' or a railing's,
    /// without where it is or what it hangs on (its id, level, corners, the wall an opening is on...).
    /// </summary>
    internal sealed class PlanPartPreset : ScriptableObject
    {
        public PartKind kind;
        public PlanWall wall;
        public PlanOpening opening;
        public PlanFloor floor;
        public PlanRoof roof;
        public PlanStairs stairs;
        public PlanRailing railing;
        public PlanColumn column;

        public object Part => kind switch
        {
            PartKind.Wall => wall, PartKind.Opening => opening, PartKind.Floor => floor, PartKind.Roof => roof,
            PartKind.Stairs => stairs, PartKind.Railing => railing, PartKind.Column => column, _ => null,
        };
    }
}
