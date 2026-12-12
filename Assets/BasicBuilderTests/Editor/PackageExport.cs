using System.IO;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>Writes Assets/BasicBuilder alone (no tests, no deck tools) as a .unitypackage under Builds/.</summary>
    public static class PackageExport
    {
        public static void Run()
        {
            var json = JsonUtility.FromJson<Version>(File.ReadAllText("Assets/BasicBuilder/package.json"));
            Directory.CreateDirectory("Builds");
            string path = $"Builds/BasicBuilder_{json.version}.unitypackage";
            AssetDatabase.ExportPackage("Assets/BasicBuilder", path, ExportPackageOptions.Recurse);
            Debug.Log("[Export] " + path);
        }

        [System.Serializable]
        class Version { public string version; }
    }
}
