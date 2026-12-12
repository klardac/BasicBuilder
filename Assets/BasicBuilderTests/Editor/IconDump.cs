using System.IO;
using BasicBuilder.EditorTools;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Writes Basic Builder's own icons to Logs/icons, to look at them.</summary>
    public static class IconDump
    {
        public static void Run()
        {
            Directory.CreateDirectory("Logs/icons");
            foreach (var kv in ToolIcons.Drawings)
                File.WriteAllBytes($"Logs/icons/{kv.Key}.png", ToolIcons.Draw(kv.Value, new Color(0.86f, 0.86f, 0.86f)).EncodeToPNG());
            Debug.Log("[Icons] done");
        }
    }
}
