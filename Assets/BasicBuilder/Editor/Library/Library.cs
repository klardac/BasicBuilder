using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using T = BasicBuilder.EditorTools.LibraryTextures;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The ready-made library: floor, wall and roof materials (procedural textures with normal maps, made for the
    /// project's render pipeline) and windows, doors and niches as prefabs (drop them on a wall) and styles. Installed
    /// into the project once (Tools > Basic Builder > Library); installing again updates the assets in place.
    /// </summary>
    internal static class Library
    {
        public const string Folder = "Assets/Basic Builder Library";

        public sealed class MatDef
        {
            public string name, category;
            public T.Surface surface;   // null: a plain colour
            public string sharesTexture; // a tinted copy of another material's texture
            public Color tint = Color.white;
            public float smoothness = 0.2f, metallic, normal = 1f;
            public bool transparent;
        }

        public sealed class OpeningDef
        {
            public string name, category;
            public Action<OpeningStyle> set;
            public float placeHeight = 0.9f;
        }

        static Color C(float r, float g, float b) => new Color(r, g, b);

        // ------------------------------------------------------------------ the catalogue

        public static readonly MatDef[] Materials =
        {
            // floors
            new MatDef { name = "Floor Tiles 60", category = "Floor", smoothness = 0.55f, surface = T.Tiles("Floor Tiles 60", 0.6f, 0.6f, 0.003f, C(0.72f, 0.69f, 0.64f), C(0.48f, 0.46f, 0.43f), 0f, 3.6f, 3.6f) },
            new MatDef { name = "Floor Tiles Dark", category = "Floor", smoothness = 0.5f, surface = T.Tiles("Floor Tiles Dark", 0.6f, 0.3f, 0.003f, C(0.32f, 0.32f, 0.33f), C(0.2f, 0.2f, 0.2f), 0.5f, 3.6f, 3.6f, 0.1f) },
            new MatDef { name = "Oak Planks", category = "Floor", smoothness = 0.35f, surface = T.Planks("Oak Planks", 0.2f, 0.9f, 2f, C(0.78f, 0.6f, 0.4f), C(0.58f, 0.4f, 0.24f)) },
            new MatDef { name = "Walnut Planks", category = "Floor", smoothness = 0.35f, surface = T.Planks("Walnut Planks", 0.18f, 0.9f, 1.8f, C(0.45f, 0.3f, 0.2f), C(0.26f, 0.16f, 0.1f), 3.6f) },
            new MatDef { name = "Herringbone Parquet", category = "Floor", smoothness = 0.35f, surface = T.Herringbone("Herringbone Parquet", C(0.8f, 0.62f, 0.42f), C(0.6f, 0.42f, 0.26f)) },
            new MatDef { name = "Basket Weave Parquet", category = "Floor", smoothness = 0.35f, surface = T.BasketWeave("Basket Weave Parquet", C(0.74f, 0.55f, 0.36f), C(0.52f, 0.35f, 0.2f)) },
            new MatDef { name = "White Marble", category = "Floor", smoothness = 0.8f, surface = T.Marble("White Marble", C(0.86f, 0.85f, 0.83f), C(0.76f, 0.76f, 0.76f), C(0.42f, 0.42f, 0.44f), 0.9f) },
            new MatDef { name = "Black Marble", category = "Floor", smoothness = 0.85f, surface = T.Marble("Black Marble", C(0.1f, 0.1f, 0.11f), C(0.16f, 0.16f, 0.17f), C(0.85f, 0.83f, 0.8f), 0.8f) },
            new MatDef { name = "Concrete Floor", category = "Floor", smoothness = 0.45f, surface = T.Concrete("Concrete Floor", C(0.62f, 0.61f, 0.59f), 0.02f) },

            new MatDef { name = "Wool Rug", category = "Floor", smoothness = 0.05f, surface = T.Rug("Wool Rug", C(0.78f, 0.72f, 0.62f), C(0.68f, 0.6f, 0.5f), false) },
            new MatDef { name = "Red Rug", category = "Floor", smoothness = 0.05f, surface = T.Rug("Red Rug", C(0.55f, 0.12f, 0.1f), C(0.82f, 0.7f, 0.45f), true) },

            // walls
            new MatDef { name = "Wall Tiles White", category = "Wall", smoothness = 0.8f, surface = T.Tiles("Wall Tiles White", 0.3f, 0.6f, 0.003f, C(0.84f, 0.84f, 0.83f), C(0.62f, 0.62f, 0.6f), 0f, 3.6f, 3.6f, 0.02f) },
            new MatDef { name = "Subway Tiles", category = "Wall", smoothness = 0.85f, surface = T.Tiles("Subway Tiles", 0.15f, 0.075f, 0.002f, C(0.85f, 0.85f, 0.84f), C(0.56f, 0.56f, 0.55f), 0.5f, 3.6f, 3.6f, 0.03f, 0.006f) },
            new MatDef { name = "Red Brick", category = "Wall", smoothness = 0.1f, surface = T.Bricks("Red Brick", C(0.56f, 0.24f, 0.17f), C(0.7f, 0.36f, 0.25f), C(0.7f, 0.68f, 0.64f)) },
            new MatDef { name = "Buff Brick", category = "Wall", smoothness = 0.1f, surface = T.Bricks("Buff Brick", C(0.78f, 0.66f, 0.47f), C(0.86f, 0.75f, 0.56f), C(0.62f, 0.6f, 0.56f)) },
            new MatDef { name = "Concrete Wall", category = "Wall", smoothness = 0.15f, surface = T.Concrete("Concrete Wall", C(0.66f, 0.66f, 0.64f), 0.04f, 2f, true) },
            new MatDef { name = "Drywall", category = "Wall", smoothness = 0.1f, surface = T.Plaster("Drywall", C(0.82f, 0.82f, 0.8f), 0.5f) },
            new MatDef { name = "Wood Cladding", category = "Wall", smoothness = 0.25f, surface = T.Cladding("Wood Cladding", C(0.72f, 0.52f, 0.34f), C(0.5f, 0.33f, 0.2f)) },
            new MatDef { name = "Adobe", category = "Wall", smoothness = 0.05f, surface = T.Adobe("Adobe", C(0.55f, 0.42f, 0.3f), C(0.6f, 0.5f, 0.38f)) },
            new MatDef { name = "Painted Wall", category = "Wall", smoothness = 0.15f, surface = T.Plaster("Painted Wall", C(0.86f, 0.86f, 0.85f), 1f) },
            new MatDef { name = "Painted Sage", category = "Wall", sharesTexture = "Painted Wall", tint = C(0.66f, 0.73f, 0.62f), smoothness = 0.15f },
            new MatDef { name = "Painted Terracotta", category = "Wall", sharesTexture = "Painted Wall", tint = C(0.8f, 0.5f, 0.38f), smoothness = 0.15f },
            new MatDef { name = "Painted Blue Gray", category = "Wall", sharesTexture = "Painted Wall", tint = C(0.55f, 0.62f, 0.7f), smoothness = 0.15f },
            new MatDef { name = "Painted Cream", category = "Wall", sharesTexture = "Painted Wall", tint = C(0.97f, 0.9f, 0.76f), smoothness = 0.15f },

            // roofs
            new MatDef { name = "Clay Roof Tiles", category = "Roof", smoothness = 0.2f, surface = T.ClayRoof("Clay Roof Tiles", C(0.55f, 0.25f, 0.16f), C(0.66f, 0.34f, 0.22f)) },
            new MatDef { name = "Corrugated Metal", category = "Roof", smoothness = 0.5f, metallic = 0.7f, surface = T.Corrugated("Corrugated Metal", C(0.66f, 0.68f, 0.7f)) },
            new MatDef { name = "Metal Roof Tiles", category = "Roof", smoothness = 0.45f, metallic = 0.3f, surface = T.MetalTiles("Metal Roof Tiles", C(0.2f, 0.21f, 0.22f)) },
            new MatDef { name = "Metal Roof Tiles Red", category = "Roof", sharesTexture = "Metal Roof Tiles", tint = C(2.6f, 0.75f, 0.6f), smoothness = 0.45f, metallic = 0.3f },
            new MatDef { name = "Standing Seam", category = "Roof", smoothness = 0.5f, metallic = 0.6f, surface = T.StandingSeam("Standing Seam", C(0.42f, 0.45f, 0.48f)) },
            new MatDef { name = "Solar Cells", category = "Roof", smoothness = 0.9f, metallic = 0.3f, surface = T.SolarCells("Solar Cells") },
            new MatDef { name = "Slate Roof", category = "Roof", smoothness = 0.35f, surface = T.Slate("Slate Roof", C(0.24f, 0.26f, 0.3f), C(0.34f, 0.35f, 0.38f)) },

            // windows and doors
            new MatDef { name = "Frame White", category = "Openings", tint = C(0.86f, 0.86f, 0.85f), smoothness = 0.5f },
            new MatDef { name = "Frame Anthracite", category = "Openings", tint = C(0.16f, 0.17f, 0.18f), smoothness = 0.45f, metallic = 0.4f },
            new MatDef { name = "Frame Oak", category = "Openings", smoothness = 0.35f, surface = T.WoodUp("Frame Oak", C(0.72f, 0.52f, 0.32f), C(0.5f, 0.33f, 0.19f)) },
            new MatDef { name = "Door Walnut", category = "Openings", smoothness = 0.35f, surface = T.WoodUp("Door Walnut", C(0.42f, 0.27f, 0.17f), C(0.24f, 0.14f, 0.08f)) },
            new MatDef { name = "Door White", category = "Openings", tint = C(0.84f, 0.84f, 0.82f), smoothness = 0.4f },
            new MatDef { name = "Garage Panels", category = "Openings", smoothness = 0.4f, metallic = 0.2f, surface = T.GaragePanels("Garage Panels", C(0.78f, 0.78f, 0.77f)) },
            new MatDef { name = "Stone Trim", category = "Openings", smoothness = 0.15f, surface = T.Plaster("Stone Trim", C(0.84f, 0.8f, 0.71f), 3f) },
            new MatDef { name = "Glass", category = "Openings", tint = new Color(0.62f, 0.75f, 0.82f, 0.28f), smoothness = 0.95f, transparent = true },
        };

        public static readonly OpeningDef[] Openings =
        {
            // windows
            W("Casement Window", s => { Size(s, 1.2f, 1.4f, 0.9f); Trim(s, 0.07f, "Frame White"); Sill(s); Model(s, 2, 1, "Frame White"); }),
            W("Shuttered Window", s => { Size(s, 1.2f, 1.4f, 0.9f); Trim(s, 0.07f, "Frame White"); Sill(s); Model(s, 2, 2, "Frame White"); s.shutters = s.flowerBox = true; s.shutterMaterial = Mat("Frame Oak"); }),
            W("Georgian Window", s => { Size(s, 1.0f, 1.6f, 0.85f); Trim(s, 0.12f, "Frame White"); Sill(s, 0.04f, 0.06f); Model(s, 2, 3, "Frame White", 0.05f); }),
            W("Picture Window", s => { Size(s, 2.0f, 1.5f, 0.8f); Trim(s, 0.06f, "Frame White"); Sill(s); Model(s, 1, 1, "Frame White"); }),
            W("Modern Slim Window", s => { Size(s, 1.4f, 2.0f, 0.5f); Model(s, 1, 1, "Frame Anthracite", 0.04f); }),
            W("Ribbon Window", s => { Size(s, 2.6f, 0.6f, 1.5f); Sill(s, 0.02f, 0.02f, 0.03f); s.trimMaterial = Mat("Frame Anthracite"); Model(s, 3, 1, "Frame Anthracite", 0.045f); }, 1.5f),
            W("Floor To Ceiling Window", s => { Size(s, 1.2f, 2.5f, 0.05f); Model(s, 1, 1, "Frame Anthracite", 0.05f); }, 0.05f),
            W("Transom Window", s => { Size(s, 1.0f, 2.0f, 0.6f); Trim(s, 0.08f, "Frame Oak"); Sill(s); Model(s, 2, 2, "Frame Oak"); }, 0.6f),
            W("Cottage Window", s => { Size(s, 0.9f, 1.1f, 1.0f); Trim(s, 0.1f, "Frame Oak", TrimSides.Both); Sill(s, 0.06f, 0.05f, 0.06f); Model(s, 2, 2, "Frame Oak"); }, 1.0f),
            W("Stone Surround Window", s => { Size(s, 1.1f, 1.5f, 0.9f); Trim(s, 0.18f, "Stone Trim", TrimSides.Outside, 0.05f); Sill(s, 0.04f, 0.06f, 0.08f); Model(s, 2, 2, "Frame White"); }),
            W("Arched Window", s => { Size(s, 1.0f, 1.8f, 0.8f); s.shape = OpeningShape.Arch; Trim(s, 0.08f, "Frame White"); Sill(s); Model(s, 1, 1, "Frame White"); }, 0.8f),
            W("Arched Stone Window", s => { Size(s, 1.2f, 2.1f, 0.7f); s.shape = OpeningShape.Arch; Trim(s, 0.2f, "Stone Trim", TrimSides.Outside, 0.05f); Sill(s, 0.04f, 0.08f, 0.08f); Model(s, 1, 1, "Frame Oak"); }, 0.7f),
            W("Round Window", s => { Size(s, 0.8f, 0.8f, 1.4f); s.shape = OpeningShape.Circle; Trim(s, 0.1f, "Frame White"); Model(s, 1, 1, "Frame White"); }, 1.4f),
            W("Small Bathroom Window", s => { Size(s, 0.6f, 0.6f, 1.6f); Trim(s, 0.05f, "Frame White"); Sill(s, 0.02f, 0.02f); Model(s, 1, 1, "Frame White"); }, 1.6f),
            // doors
            D("Oak Front Door", s => { s.threshold = 0.02f; Size(s, 1.0f, 2.1f, 0f); Trim(s, 0.1f, "Frame White"); Door(s, OpeningModelStyle.Door, "Frame Oak", "Door Walnut"); Leaf(s, LeafDesign.Panels, 6); }),
            D("Glazed Door", s => { s.threshold = 0.02f; Size(s, 1.0f, 2.1f, 0f); Trim(s, 0.1f, "Frame White"); Door(s, OpeningModelStyle.Door, "Frame White", "Door White"); Leaf(s, LeafDesign.Glazed); }),
            D("Arched Front Door", s => { s.threshold = 0.02f; Size(s, 1.1f, 2.4f, 0f); s.shape = OpeningShape.Arch; Trim(s, 0.16f, "Stone Trim", TrimSides.Outside, 0.05f); Door(s, OpeningModelStyle.Door, "Frame Oak", "Door Walnut"); Leaf(s, LeafDesign.Panels); }),
            D("Interior Door", s => { Size(s, 0.8f, 2.0f, 0f); Trim(s, 0.07f, "Frame White", TrimSides.Both); Door(s, OpeningModelStyle.Door, "Frame White", "Door White"); Leaf(s, LeafDesign.Panels); }),
            D("Glass Door", s => { s.threshold = 0.02f; Size(s, 0.9f, 2.2f, 0f); Door(s, OpeningModelStyle.GlassDoor, "Frame Anthracite", null, 1, 1, 0.05f); }),
            D("French Doors", s => { s.threshold = 0.02f; Size(s, 1.4f, 2.2f, 0f); Trim(s, 0.08f, "Frame White", TrimSides.Both); Door(s, OpeningModelStyle.GlassDoor, "Frame White", null, 2, 3); }),
            D("Patio Doors", s => { s.threshold = 0.02f; Size(s, 2.0f, 2.2f, 0f); Door(s, OpeningModelStyle.GlassDoor, "Frame Anthracite", null, 2, 1, 0.05f); }),
            D("Garage Door", s => { Size(s, 2.5f, 2.2f, 0f); Trim(s, 0.06f, "Frame Anthracite"); Door(s, OpeningModelStyle.Door, "Frame Anthracite", "Garage Panels"); }),
            D("Open Doorway", s => { Size(s, 0.9f, 2.1f, 0f); Trim(s, 0.07f, "Frame White", TrimSides.Both); s.model = StyleModel.None; }),
            D("Arched Passage", s => { Size(s, 1.2f, 2.4f, 0f); s.shape = OpeningShape.Arch; Trim(s, 0.1f, "Stone Trim", TrimSides.Both); s.model = StyleModel.None; }),
            // niches
            new OpeningDef { name = "Arched Niche", category = "Niches", placeHeight = 1.0f, set = s => { s.kind = OpeningKind.Niche; s.shape = OpeningShape.Arch; Size(s, 0.6f, 1.0f, 1.0f); s.nicheDepth = 0.15f; s.model = StyleModel.None; } },
            new OpeningDef { name = "Display Niche", category = "Niches", placeHeight = 1.2f, set = s => { s.kind = OpeningKind.Niche; Size(s, 0.8f, 0.5f, 1.2f); s.nicheDepth = 0.2f; Trim(s, 0.05f, "Stone Trim"); s.model = StyleModel.None; } },
        };

        /// <summary>Ready themes for a whole building.</summary>
        public static readonly (string name, Action<BuildingTheme> set)[] Themes =
        {
            ("Brick", t =>
            {
                t.wallOutside = Mat("Red Brick"); t.wallInside = Mat("Drywall"); t.wallEdge = t.trim = t.floorEdge = t.column = Mat("Stone Trim");
                t.reveal = t.ceiling = Mat("Painted Wall"); t.floor = t.stairs = Mat("Oak Planks"); t.roof = Mat("Clay Roof Tiles");
                t.eaves = t.frame = Mat("Frame White"); t.glass = Mat("Glass"); t.door = Mat("Door Walnut"); t.railing = Mat("Frame Anthracite");
            }),
            ("Modern", t =>
            {
                t.wallOutside = t.wallInside = t.reveal = t.ceiling = Mat("Painted Wall"); t.wallEdge = t.column = t.floorEdge = Mat("Concrete Wall");
                t.floor = t.stairs = Mat("Concrete Floor"); t.roof = Mat("Standing Seam"); t.glass = Mat("Glass");
                t.trim = t.eaves = t.frame = t.door = t.railing = Mat("Frame Anthracite");
            }),
            ("Rustic", t =>
            {
                t.wallOutside = Mat("Adobe"); t.wallInside = t.reveal = t.ceiling = Mat("Painted Cream"); t.floor = t.stairs = Mat("Walnut Planks");
                t.roof = Mat("Slate Roof"); t.glass = Mat("Glass"); t.door = Mat("Door Walnut");
                t.wallEdge = t.trim = t.floorEdge = t.eaves = t.frame = t.railing = t.column = Mat("Frame Oak");
            }),
        };

        static OpeningDef W(string name, Action<OpeningStyle> set, float placeHeight = 0.9f) =>
            new OpeningDef { name = name, category = "Windows", set = s => { s.kind = OpeningKind.Window; set(s); }, placeHeight = placeHeight };

        static OpeningDef D(string name, Action<OpeningStyle> set) =>
            new OpeningDef { name = name, category = "Doors", set = s => { s.kind = OpeningKind.Door; set(s); }, placeHeight = 0f };

        static void Size(OpeningStyle s, float w, float h, float sill) { s.width = w; s.height = h; s.sillHeight = sill; }

        static void Trim(OpeningStyle s, float width, string mat, TrimSides sides = TrimSides.Outside, float depth = 0.03f)
        {
            s.trim = true; s.trimWidth = width; s.trimSides = sides; s.trimDepth = depth; s.trimMaterial = Mat(mat);
        }

        static void Sill(OpeningStyle s, float depth = 0.03f, float overhang = 0.04f, float thickness = 0.05f)
        {
            s.sill = true; s.sillDepth = depth; s.sillOverhang = overhang; s.sillThickness = thickness;
            if (s.trimMaterial == null) s.trimMaterial = Mat("Stone Trim");
        }

        static void Model(OpeningStyle s, int columns, int rows, string frame, float frameWidth = 0.06f)
        {
            s.model = StyleModel.Generated; s.modelStyle = OpeningModelStyle.Window; s.columns = columns; s.rows = rows; s.frameWidth = frameWidth;
            s.frameMaterial = Mat(frame); s.glassMaterial = Mat("Glass");
        }

        static void Door(OpeningStyle s, OpeningModelStyle style, string frame, string leaf, int columns = 1, int rows = 1, float frameWidth = 0.07f)
        {
            s.model = StyleModel.Generated; s.modelStyle = style; s.columns = columns; s.rows = rows; s.frameWidth = frameWidth;
            s.frameMaterial = Mat(frame); s.glassMaterial = Mat("Glass"); s.leafMaterial = leaf != null ? Mat(leaf) : null;
        }

        /// <summary>A door's leaf: its design, with a handle.</summary>
        static void Leaf(OpeningStyle s, LeafDesign design, int panels = 2)
        {
            s.leafDesign = design; s.leafPanels = panels; s.handle = true; s.handleMaterial = Mat("Frame Anthracite");
        }

        // ------------------------------------------------------------------ finding

        static string root = Folder;

        public static bool Installed => AssetDatabase.LoadAssetAtPath<Material>($"{Folder}/Materials/Glass.mat") != null;

        /// <summary>Raise it when the library's textures, materials or prefabs change: installed ones are offered an update.</summary>
        const string Version = "4";

        /// <summary>What the installed library was made with, kept with one of its materials (so in version control too).</summary>
        static AssetImporter Stamp(string folder) => AssetImporter.GetAtPath($"{folder}/Materials/Glass.mat");

        /// <summary>The library in the project was made by an older Basic Builder.</summary>
        public static bool OutOfDate(string folder = Folder)
        {
            var stamp = Stamp(folder);
            return stamp != null && stamp.userData != Version;
        }

        public static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{root}/Materials/{name}.mat");

        public static GameObject Prefab(string name, string folder = Folder) => AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/Openings/{name}.prefab");

        public static OpeningStyle Style(string name, string folder = Folder) => AssetDatabase.LoadAssetAtPath<OpeningStyle>($"{folder}/Styles/{name}.asset");

        public static Texture2D Icon(string name, string folder = Folder) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/Icons/{name}.png");

        // ------------------------------------------------------------------ installing

        [MenuItem("Tools/Basic Builder/Library/Install Or Update Library", false, 46)]
        static void InstallMenu()
        {
            Install();
            LibraryWindow.Open();
        }

        /// <summary>Makes (or updates) every texture, material, style, prefab and icon of the library.</summary>
        public static void Install(string folder = Folder, bool icons = true)
        {
            root = folder;
            try
            {
                foreach (var sub in new[] { "Textures", "Materials", "Styles", "Openings", "Icons", "Themes" }) UvTestScene.EnsureFolder($"{folder}/{sub}");
                var made = new List<MatDef>();
                int i = 0;
                foreach (var d in Materials)
                {
                    EditorUtility.DisplayProgressBar("Basic Builder Library", "Textures: " + d.name, (float)i++ / Materials.Length * 0.6f);
                    if (d.surface != null) BakeTextures(folder, d, i);
                }
                foreach (var d in Materials) MakeMaterial(folder, d);
                foreach (var d in Themes) MakeTheme(folder, d);
                AssetDatabase.SaveAssets();
                i = 0;
                foreach (var d in Openings)
                {
                    EditorUtility.DisplayProgressBar("Basic Builder Library", "Windows and doors: " + d.name, 0.6f + (float)i++ / Openings.Length * 0.2f);
                    MakeOpening(folder, d);
                }
                AssetDatabase.SaveAssets();
                if (icons)
                {
                    i = 0;
                    foreach (var d in Openings)
                    {
                        EditorUtility.DisplayProgressBar("Basic Builder Library", "Icons: " + d.name, 0.8f + (float)i++ / Openings.Length * 0.2f);
                        LibraryIcons.Render(folder, d.name, Prefab(d.name, folder));
                    }
                }
                AssetDatabase.SaveAssets();
                var stamp = Stamp(folder);
                stamp.userData = Version;
                stamp.SaveAndReimport();
            }
            finally
            {
                root = Folder;
                EditorUtility.ClearProgressBar();
            }
        }

        static void BakeTextures(string folder, MatDef d, int seed)
        {
            T.Bake(d.surface, seed * 17 + 3, out int w, out int h, out var albedo, out var normal);
            string a = $"{folder}/Textures/{d.name}.png", n = $"{folder}/Textures/{d.name} Normal.png";
            Write(a, w, h, albedo);
            Write(n, w, h, normal);
            AssetDatabase.ImportAsset(a);
            AssetDatabase.ImportAsset(n);
            Configure(a, false);
            Configure(n, true);
        }

        static void Write(string path, int w, int h, Color32[] px)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply(false);
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        static void Configure(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.npotScale = TextureImporterNPOTScale.None; // keep the size: it sets the tile size in metres
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 2048;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.SaveAndReimport();
        }

        // ------------------------------------------------------------------ materials

        static Shader litShader;

        /// <summary>The render pipeline's default lit shader (the one a new cube gets).</summary>
        static Shader Lit()
        {
            if (litShader != null) return litShader;
            var pipe = GraphicsSettings.currentRenderPipeline;
            var m = pipe != null ? pipe.defaultMaterial : null;
            litShader = m != null ? m.shader : Shader.Find("Standard");
            return litShader;
        }

        static void MakeMaterial(string folder, MatDef d)
        {
            string path = $"{folder}/Materials/{d.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(Lit()) { name = d.name };
            else if (m.shader != Lit()) m.shader = Lit();
            string tex = d.surface != null ? d.name : d.sharesTexture;
            var albedo = tex != null ? AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/Textures/{tex}.png") : null;
            var normal = tex != null ? AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/Textures/{tex} Normal.png") : null;
            m.mainTexture = albedo;
            SetTex(m, albedo, "_BaseMap", "_MainTex", "_BaseColorMap");
            SetTex(m, normal, "_BumpMap", "_NormalMap");
            if (normal != null) { m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); }
            else { m.DisableKeyword("_NORMALMAP"); m.DisableKeyword("_NORMALMAP_TANGENT_SPACE"); }
            SetFloat(m, d.normal, "_BumpScale", "_NormalScale");
            SetColor(m, d.tint, "_BaseColor", "_Color");
            SetFloat(m, d.smoothness, "_Smoothness", "_Glossiness");
            SetFloat(m, d.metallic, "_Metallic");
            if (d.transparent) Transparent(m);
            if (created) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
        }

        static void MakeTheme(string folder, (string name, Action<BuildingTheme> set) d)
        {
            string path = $"{folder}/Themes/{d.name}.asset";
            var t = AssetDatabase.LoadAssetAtPath<BuildingTheme>(path);
            bool created = t == null;
            if (created) t = ScriptableObject.CreateInstance<BuildingTheme>();
            d.set(t);
            if (created) AssetDatabase.CreateAsset(t, path);
            else EditorUtility.SetDirty(t);
        }

        public static BuildingTheme Theme(string name, string folder = Folder) => AssetDatabase.LoadAssetAtPath<BuildingTheme>($"{folder}/Themes/{name}.asset");

        /// <summary>Your own materials, shown in the Library under Mine.</summary>
        public const string MyFolder = Folder + "/My Materials";

        public static List<Material> MyMaterials(string folder = MyFolder) =>
            AssetDatabase.IsValidFolder(folder)
                ? AssetDatabase.FindAssets("t:Material", new[] { folder }).Select(g => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g))).Where(m => m != null).ToList()
                : new List<Material>();

        /// <summary>
        /// A material of the project's render pipeline from a texture, in <paramref name="folder"/>. A texture next to it
        /// named like it plus Normal (_Normal, _N, " Normal") becomes its normal map.
        /// </summary>
        public static Material MaterialFromTexture(Texture2D albedo, string folder = MyFolder)
        {
            UvTestScene.EnsureFolder(folder);
            string src = AssetDatabase.GetAssetPath(albedo), dir = System.IO.Path.GetDirectoryName(src).Replace('\\', '/');
            Texture2D normal = null;
            foreach (var suffix in new[] { "_Normal", "_normal", "_N", " Normal", "_nrm", "_Nrm" })
                foreach (var ext in new[] { ".png", ".jpg", ".tga", ".tif", ".psd", ".exr" })
                    normal ??= AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{albedo.name}{suffix}{ext}");
            if (normal != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal)) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            var m = new Material(Lit()) { name = albedo.name };
            m.mainTexture = albedo;
            SetTex(m, albedo, "_BaseMap", "_MainTex", "_BaseColorMap");
            if (normal != null)
            {
                SetTex(m, normal, "_BumpMap", "_NormalMap");
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            }
            SetColor(m, Color.white, "_BaseColor", "_Color");
            AssetDatabase.CreateAsset(m, AssetDatabase.GenerateUniqueAssetPath($"{folder}/{albedo.name}.mat"));
            AssetDatabase.SaveAssets();
            return m;
        }

        static void SetTex(Material m, Texture t, params string[] names) { foreach (var n in names) if (m.HasProperty(n)) m.SetTexture(n, t); }
        static void SetFloat(Material m, float v, params string[] names) { foreach (var n in names) if (m.HasProperty(n)) m.SetFloat(n, v); }
        static void SetColor(Material m, Color c, params string[] names) { foreach (var n in names) if (m.HasProperty(n)) m.SetColor(n, c); }

        /// <summary>See-through (URP Lit and Built-in Standard; other shaders stay opaque and tinted).</summary>
        static void Transparent(Material m)
        {
            if (m.HasProperty("_Surface"))
            {
                // URP Lit
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                SetFloat(m, (float)BlendMode.SrcAlpha, "_SrcBlend");
                SetFloat(m, (float)BlendMode.OneMinusSrcAlpha, "_DstBlend");
                SetFloat(m, (float)BlendMode.One, "_SrcBlendAlpha");
                SetFloat(m, (float)BlendMode.OneMinusSrcAlpha, "_DstBlendAlpha");
                SetFloat(m, 0f, "_ZWrite");
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else if (m.HasProperty("_Mode"))
            {
                // Built-in Standard
                m.SetFloat("_Mode", 3f);
                m.SetFloat("_SrcBlend", (float)BlendMode.One);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
        }

        // ------------------------------------------------------------------ windows and doors

        static void MakeOpening(string folder, OpeningDef d)
        {
            string stylePath = $"{folder}/Styles/{d.name}.asset";
            var s = AssetDatabase.LoadAssetAtPath<OpeningStyle>(stylePath);
            bool created = s == null;
            if (created) s = ScriptableObject.CreateInstance<OpeningStyle>();
            var fresh = ScriptableObject.CreateInstance<OpeningStyle>();
            d.set(fresh);
            EditorUtility.CopySerialized(fresh, s);
            UnityEngine.Object.DestroyImmediate(fresh);
            s.name = d.name;
            if (created) AssetDatabase.CreateAsset(s, stylePath);
            else EditorUtility.SetDirty(s);

            // the prefab: an opening (and its model) to drop on a wall
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var go = new GameObject(d.name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
                var o = go.AddComponent<BuilderOpening>();
                CopyStyle(s, o);
                o.placeHeight = d.placeHeight;
                if (s.model == StyleModel.Generated)
                {
                    var m = go.AddComponent<BuilderOpeningModel>();
                    StyleOps.CopyModel(s, m);
                    go.GetComponent<MeshRenderer>().sharedMaterials = new[] { s.frameMaterial, s.glassMaterial, s.leafMaterial != null ? s.leafMaterial : s.frameMaterial };
                }
                PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/Openings/{d.name}.prefab");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>An opening's settings from a style, without undo (for new objects).</summary>
        public static void CopyStyle(OpeningStyle s, BuilderOpening o)
        {
            o.kind = s.kind; o.shape = s.shape; o.width = s.width; o.height = s.height; o.archRise = s.archRise; o.smoothness = s.smoothness;
            o.nicheDepth = s.nicheDepth; o.jambMaterial = s.jambMaterial;
            o.trim = s.trim; o.trimSides = s.trimSides; o.trimWidth = s.trimWidth; o.trimDepth = s.trimDepth; o.trimMaterial = s.trimMaterial;
            o.sill = s.sill; o.sillDepth = s.sillDepth; o.sillOverhang = s.sillOverhang; o.sillThickness = s.sillThickness;
            o.placeHeight = s.kind == OpeningKind.Door ? 0f : s.sillHeight;
        }
    }
}
