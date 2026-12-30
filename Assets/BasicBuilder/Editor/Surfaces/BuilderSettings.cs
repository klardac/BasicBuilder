using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>What colliders the parts get.</summary>
    internal enum ColliderMode
    {
        /// <summary>A mesh collider of the part's mesh.</summary>
        Mesh = 0,
        /// <summary>Box colliders: cheaper, and smooth for characters. Walls only; other parts keep their mesh.</summary>
        Boxes = 1,
        /// <summary>No colliders.</summary>
        None = 2,
    }

    /// <summary>How the box colliders built for a part are tidied (see Settings).</summary>
    internal enum ColliderMerge { Standard = 0, Deduplicate = 1, Optimized = 2 }

    /// <summary>How a surface rule decides the size of one texture tile in the world.</summary>
    internal enum TileSizeMode
    {
        /// <summary>Tile size = texture resolution / texel density, so every material has the same texel density.</summary>
        TexelDensity = 0,
        /// <summary>The texture shows a known real-world size (for example a 2 x 2 m brick texture).</summary>
        RealWorldSize = 1,
    }

    /// <summary>UV settings for every builder surface that uses one material.</summary>
    [Serializable]
    internal sealed class SurfaceRule
    {
        [Tooltip("Builder surfaces with this material use this rule.")]
        public Material material;

        public TileSizeMode mode = TileSizeMode.TexelDensity;

        [Tooltip("Texture resolution in pixels. 0 reads it from the material's main texture.")]
        public Vector2Int textureSize = Vector2Int.zero;

        [Tooltip("Texel density in pixels per metre. 0 uses the project's density.")]
        public float texelDensity;

        [Tooltip("Real World Size mode: the area one texture tile covers, in metres.")]
        public Vector2 worldSize = new Vector2(2f, 2f);

        [Tooltip("Turns the texture on the surface, for example 90 to run planks vertically.")]
        public float rotation;

        [Tooltip("Moves the texture, in tiles.")]
        public Vector2 offset;
    }

    /// <summary>Project-wide settings, stored in ProjectSettings/BasicBuilderSettings.asset.</summary>
    [FilePath("ProjectSettings/BasicBuilderSettings.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class BuilderSettings : ScriptableSingleton<BuilderSettings>
    {
        [Tooltip("Pixels of texture per metre of surface. Every material without its own rule uses it, so textures look equally sharp everywhere.")]
        public float texelDensity = 512f;

        [Tooltip("Texture resolution assumed for materials without a main texture.")]
        public int defaultTextureSize = 1024;

        [Tooltip("Snap step for handles and drawing (metres). Hold Ctrl to move freely.")]
        public float gridSize = 0.1f; // M10.5a: 10 cm for new projects (a saved setting stays as it is)

        [Tooltip("Floor-to-floor height of new levels (metres).")]
        public float levelHeight = 3f;

        [Tooltip("Slab (floor) thickness of new levels (metres).")]
        public float slabThickness = 0.2f;

        [Tooltip("Draw the grid of the active level while a building is selected.")]
        public bool showLevelGrid = true;

        [Tooltip("Thickness of new walls (metres).")]
        public float wallThickness = 0.2f;

        [Tooltip("Segments of new rounded corners.")]
        public int cornerSegments = 8;

        [Tooltip("Material of walls without their own. Empty = the render pipeline's default material.")]
        public Material wallMaterial;

        [Tooltip("Material of floors without their own. Empty = the render pipeline's default material.")]
        public Material floorMaterial;

        [Tooltip("Generate lightmap UVs (UV2) for builder meshes.")]
        public bool lightmapUvs = true;

        [Tooltip("Railings, mouldings and window and door models cast shadows. Off: a cheaper shadow pass, and the difference is hard to see.")]
        public bool detailShadows = true;

        [Tooltip("Check every mesh as it is made: open or badly shared edges, faces turned inside out, degenerate triangles, broken UVs, missing materials. Problems show in the Scene view, the inspector and the Problems list.")]
        public bool checkMeshes = true;

        [Tooltip("In the editor, draw what is inside (inside walls and their doors, inside stairs, railings, rugs) only for the selected buildings: a scene of many buildings draws quicker. Colliders, saved scenes, play mode and builds are not affected, but in edit mode the Game view and camera previews leave the insides out too.")]
        public bool selectedInsidesOnly;

        [Tooltip("Improves editor performance by hiding distant building interiors. Affects all editor cameras, including Game View. Automatically disabled when entering Play Mode. The insides (inside walls and their doors, inside stairs, railings, rugs) of the buildings no Scene View camera is near and that are not selected are not drawn; their colliders stay, and saved scenes and builds draw everything. Works only while the GPU Resident Drawer is off.")]
        public bool performanceMode;

        [Tooltip("Keep every part's mesh in the Library too (one file a building, written when the scene is saved): a part that has lost its mesh gets it back from there instead of being built again, when what it is made of has not changed.")]
        public bool meshCache;

        [Tooltip("Store the parts' meshes in the Library only, not in the scene (much smaller scene files). They come back from the Library when the scene opens, or are built again. Play mode, builds, bakes and prefab exports get them as always.")]
        public bool compactStorage;

        [Tooltip("Standard: the box colliders as built. Deduplicate: a box exactly like another of the same part is left out. Optimized: also boxes of a part that meet face to face with the same section are merged into one, and a part's boxes share one object a direction. Trigger colliders are never touched.")]
        public ColliderMerge colliderMerge = ColliderMerge.Standard;

        [Tooltip("Automatic backups kept per building (Assets/Basic Builder Backups); checkpoints are never thrown away."), Min(1)]
        public int backupsToKeep = 10;

        [Tooltip("Write dirt and corner masks into the vertex colours of walls, floors, columns and stairs (red: near the bottom, green: in corners and along floor edges), for a shader such as Basic Builder/Lit Dirt.")]
        public bool dirtMasks;

        [Tooltip("How high the dirt reaches up a wall, a column or stairs (m)."), Min(0.01f)]
        public float dirtHeight = 0.6f;

        [Tooltip("How far from a corner (or a floor's edge) the corner shade reaches (m)."), Min(0.01f)]
        public float cornerWidth = 0.4f;

        [Tooltip("A bar of buttons for what is selected, at the Scene view's right.")]
        public bool quickActions = true;

        [Tooltip("The toolbar's buttons show their icon only (those without an icon keep their name).")]
        public bool toolbarIconsOnly;

        [Tooltip("The toolbar's buttons in this order (the ones missing go at the end).")]
        public List<string> toolbarOrder = new List<string>();

        [Tooltip("The toolbar's buttons that are hidden.")]
        public List<string> toolbarHidden = new List<string>();

        [Tooltip("Buttons the Parts and Details menus hold, shown on the toolbar too.")]
        public List<string> toolbarShown = new List<string>();

        // no longer shown: each wall, floor, column and railing has its own Collider choice; read once to carry
        // older parts over
        [Tooltip("Colliders of parts made before each part had its own Collider choice.")]
        public ColliderMode colliders = ColliderMode.Mesh;

        [Tooltip("Show lengths in the Scene view in centimetres instead of metres.")]
        public bool centimetres;

        [Tooltip("Per-material UV settings. Materials without a rule use the project's texel density.")]
        public List<SurfaceRule> surfaces = new List<SurfaceRule>();

        /// <summary>Raised when a setting that changes generated meshes was edited.</summary>
        public static event Action Changed;

        public void SaveSettings() => Save(true);

        internal static void RaiseChanged() => Changed?.Invoke();

        public SurfaceRule FindRule(Material m)
        {
            if (m == null) return null;
            foreach (var r in surfaces)
                if (r != null && r.material == m) return r;
            return null;
        }

        /// <summary>Grid step, never zero.</summary>
        public float SafeGrid => gridSize > 1e-4f ? gridSize : 0.1f;
    }

    internal static class BuilderSettingsProvider
    {
        public const string Path = "Project/Basic Builder";

        static SerializedObject so;

        [SettingsProvider]
        static SettingsProvider Create()
        {
            return new SettingsProvider(Path, SettingsScope.Project)
            {
                label = "Basic Builder",
                keywords = new HashSet<string> { "building", "wall", "floor", "level", "texel", "uv", "density", "grid" },
                guiHandler = _ =>
                {
                    var s = BuilderSettings.instance;
                    s.hideFlags &= ~HideFlags.NotEditable;
                    if (so == null || so.targetObject != s) so = new SerializedObject(s);
                    so.Update();
                    EditorGUIUtility.labelWidth = 220;
                    EditorGUI.BeginChangeCheck();

                    EditorGUILayout.LabelField("Texturing", EditorStyles.boldLabel);
                    Field("texelDensity", "Texel Density (px/m)");
                    Field("defaultTextureSize", "Default Texture Size (px)");
                    float tile = s.defaultTextureSize / Mathf.Max(1f, s.texelDensity);
                    EditorGUILayout.HelpBox($"A {s.defaultTextureSize} px texture covers {tile:0.##} m at {s.texelDensity:0} px/m.", MessageType.None);
                    Field("lightmapUvs", "Lightmap UVs");
                    Field("detailShadows", "Small Parts Cast Shadows");
                    Field("checkMeshes", "Check Meshes");
                    Field("backupsToKeep", "Backups To Keep");
                    Field("quickActions", "Quick Actions");
                    Field("dirtMasks", "Dirt Masks (vertex colours)");
                    if (s.dirtMasks)
                    {
                        EditorGUI.indentLevel++;
                        Field("dirtHeight", "Dirt Height (m)");
                        Field("cornerWidth", "Corner Width (m)");
                        EditorGUI.indentLevel--;
                    }
                    Field("centimetres", "Lengths In Centimetres");

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Large Scenes", EditorStyles.boldLabel);
                    Field("performanceMode", "Performance Mode");
                    if (BuilderSettings.instance.performanceMode)
                        EditorGUILayout.HelpBox("Improves editor performance by hiding distant building interiors. Affects all editor cameras, including Game View. Automatically disabled when entering Play Mode.", MessageType.None);
                    Field("selectedInsidesOnly", "Insides Of Selected Buildings Only");
                    Field("meshCache", "Mesh Cache In Library");
                    Field("compactStorage", "Compact Building Storage");
                    Field("colliderMerge", "Box Colliders");
                    PerformanceDiagnostics.OnGUI();

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Levels and Grid", EditorStyles.boldLabel);
                    Field("gridSize", "Grid Size (m)");
                    Field("levelHeight", "Default Level Height (m)");
                    Field("slabThickness", "Default Slab Thickness (m)");
                    Field("showLevelGrid", "Show Level Grid");

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Walls and Floors", EditorStyles.boldLabel);
                    Field("wallThickness", "New Wall Thickness (m)");
                    Field("cornerSegments", "Rounded Corner Segments");
                    Field("wallMaterial", "Default Wall Material");
                    Field("floorMaterial", "Default Floor Material");

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Toolbar", EditorStyles.boldLabel);
                    Field("toolbarIconsOnly", "Icons Only");
                    ToolbarItems.Settings();

                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Surfaces", EditorStyles.boldLabel);
                    EditorGUILayout.PropertyField(so.FindProperty("surfaces"), new GUIContent("Material Rules"), true);

                    if (EditorGUI.EndChangeCheck())
                    {
                        so.ApplyModifiedPropertiesWithoutUndo();
                        s.texelDensity = Mathf.Max(1f, s.texelDensity);
                        s.defaultTextureSize = Mathf.Max(1, s.defaultTextureSize);
                        s.gridSize = Mathf.Max(0.001f, s.gridSize);
                        s.levelHeight = Mathf.Max(0.5f, s.levelHeight);
                        s.slabThickness = Mathf.Max(0f, s.slabThickness);
                        s.wallThickness = Mathf.Max(0.01f, s.wallThickness);
                        s.cornerSegments = Mathf.Clamp(s.cornerSegments, 1, 64);
                        s.SaveSettings();
                        BuilderSettings.RaiseChanged();
                        SceneView.RepaintAll();
                    }
                },
            };

            void Field(string prop, string label) => EditorGUILayout.PropertyField(so.FindProperty(prop), new GUIContent(label));
        }
    }
}
