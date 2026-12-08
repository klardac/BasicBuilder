namespace BasicBuilder.EditorTools
{
    /// <summary>Triangle of a cutting volume with per-corner normals (used for the hole's inner faces).</summary>
    internal struct VolumeTri
    {
        public D3 p0, p1, p2;
        public D3 n0, n1, n2;
    }
}
