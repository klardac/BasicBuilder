namespace BasicBuilder.EditorTools
{
    /// <summary>Lengths for Scene view labels, in metres or centimetres (Project Settings > Basic Builder).</summary>
    internal static class Units
    {
        public static string Length(float metres) =>
            BuilderSettings.instance.centimetres ? $"{metres * 100f:0.#} cm" : $"{metres:0.00} m";
    }
}
