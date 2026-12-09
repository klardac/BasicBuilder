namespace BasicBuilder
{
    /// <summary>The collider a wall, floor, column or railing gets.</summary>
    public enum PartCollider
    {
        /// <summary>Box colliders (a capsule for a round or polygon column): cheap, and smooth for characters.</summary>
        Simple = 0,
        /// <summary>A Mesh Collider of the exact mesh.</summary>
        Mesh = 1,
        /// <summary>No collider.</summary>
        None = 2,
    }
}
