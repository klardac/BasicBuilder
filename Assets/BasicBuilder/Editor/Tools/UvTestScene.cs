using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Builds the sample scene: a finished house (<see cref="SampleHouse"/>) and, beside it, the UV test building, which shows the mesh and UV core on two levels: an L wall with a rounded and a sharp corner,
    /// a slab with a half-round end, round, square and octagonal columns, U and L stairs with railings, a railing along the slab's round end, and a room on the first floor. The test
    /// textures carry an "F" so mirrored or turned UVs are easy to spot.
    /// </summary>
    internal static class UvTestScene
    {
        public const string Folder = "Assets/BasicBuilderDemo";

        public static void Create()
        {
            if (!Library.Installed && !EditorUtility.DisplayDialog("Sample Scene",
                    "The sample house uses the library's materials, windows and doors. Install the library first (about half a minute)?", "Install", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!Library.Installed) Library.Install();
            Build(Folder).transform.position = new Vector3(28f, 0f, 0f);
            var house = SampleHouse.Build();

            var lawn = GameObject.CreatePrimitive(PrimitiveType.Plane);
            lawn.name = "Ground";
            lawn.transform.position = new Vector3(15f, -0.01f, 5f);
            lawn.transform.localScale = Vector3.one * 10f;
            var grass = Mat(Folder, "Ground", null);
            foreach (var p in new[] { "_BaseColor", "_Color" }) if (grass.HasProperty(p)) grass.SetColor(p, new Color(0.36f, 0.42f, 0.28f));
            foreach (var p in new[] { "_Smoothness", "_Glossiness" }) if (grass.HasProperty(p)) grass.SetFloat(p, 0.05f);
            lawn.GetComponent<MeshRenderer>().sharedMaterial = grass;

            // the house in view, in the game and in the editor
            Vector3 eye = new Vector3(-7f, 7f, -11f), centre = new Vector3(4.5f, 3f, 4f);
            if (Camera.main != null) Camera.main.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye));
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.LookAt(centre, Quaternion.LookRotation(centre - eye), 9f);

            EditorSceneManager.SaveScene(house.gameObject.scene, Folder + "/BasicBuilderSample.unity");
            Selection.activeGameObject = house.gameObject;
            Debug.Log("[Basic Builder] Sample scene created in " + Folder + ": a finished house and, beside it, one of every part.");
        }

        internal static Building Build(string folder)
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EnsureFolder(folder + "/Textures");
            EnsureFolder(folder + "/Materials");
            var planks = Mat(folder, "Planks", TestTextures.Planks(folder + "/Textures/TestPlanks.png"));
            var tiles = Mat(folder, "Tiles", TestTextures.Tiles(folder + "/Textures/TestTiles.png"));

            var b = LevelOps.CreateBuilding("UV Test Building", Vector3.zero);
            var ground = b.ActiveLevel;
            var first = LevelOps.AddLevel(b, true);

            // ground floor slab: 10 x 7 m with a half-round end (both +X corners rounded by half the width)
            var slab = PartOps.CreateFloor(new[]
            {
                new PlanPoint(5f, -3.5f, 3.5f, 16), new PlanPoint(5f, 3.5f, 3.5f, 16), new PlanPoint(-5f, 3.5f), new PlanPoint(-5f, -3.5f),
            }, ground.transform, "Floor (half-round end)");
            slab.topMaterial = tiles;
            slab.edgeMaterial = planks;
            BuilderSystem.Refresh(slab, true);

            // L wall: a rounded corner and a sharp corner, with a window, an arched door, a round window and a niche
            var wall = PartOps.CreateWall(new[]
            {
                new PlanPoint(-4.5f, 3f), new PlanPoint(-4.5f, -3f, 1f, 12), new PlanPoint(1.5f, -3f), new PlanPoint(1.5f, -1.5f),
            }, false, ground.transform, 0.25f, "Wall (openings, rounded + sharp corner)");
            wall.frontMaterial = planks;
            var window = Opening(wall, "Window (trim, sill)", OpeningKind.Window, OpeningShape.Rectangle, 1.2f, 1.3f, new Vector3(-4.5f, 0.9f, 1.2f));
            window.trim = true;
            window.sill = true;
            window.trimMaterial = tiles;
            var arched = Opening(wall, "Arched Door (trim both sides)", OpeningKind.Door, OpeningShape.Arch, 1.0f, 2.3f, new Vector3(-1.5f, 0f, -3f));
            arched.trim = true;
            arched.trimSides = TrimSides.Both;
            var roundWindow = Opening(wall, "Round Window (trim, tiled reveal)", OpeningKind.Window, OpeningShape.Circle, 0.8f, 0.8f, new Vector3(0.5f, 1.4f, -3f));
            roundWindow.trim = true;
            roundWindow.jambMaterial = tiles;
            Opening(wall, "Niche", OpeningKind.Niche, OpeningShape.Arch, 0.6f, 1.0f, new Vector3(-4.5f, 0.8f, -0.8f)).nicheDepth = 0.12f;
            BuilderSystem.Refresh(wall, true);

            // columns: a classical round one, a square pillar with rounded corners and an octagonal one
            var round = ColumnOps.Create(ColumnSection.Round, ColumnPreset.Classical, ground.transform, new Vector3(3f, 0f, 1.5f), "Round Column (classical)");
            round.material = planks;
            BuilderSystem.Refresh(round, true);
            var square = ColumnOps.Create(ColumnSection.Rectangle, ColumnPreset.Pillar, ground.transform, new Vector3(-1f, 0f, 1.5f), "Square Column (pillar)");
            square.cornerRadius = 0.06f;
            square.material = planks;
            BuilderSystem.Refresh(square, true);
            var octagon = ColumnOps.Create(ColumnSection.Polygon, ColumnPreset.Pillar, ground.transform, new Vector3(3.2f, 0f, -1.4f), "Octagonal Column");
            octagon.sides = 8;
            octagon.width = 0.36f;
            octagon.material = planks;
            octagon.trimMaterial = tiles;
            BuilderSystem.Refresh(octagon, true);

            // stairs up to the first floor: a solid U and a slab L
            var uStairs = StairOps.Create(StairPreset.UShape, ground.transform, new Vector3(6.5f, 0f, -2f), "Stairs (U, solid)");
            uStairs.modules[1] = StairModule.Landing(StairTurn.UTurnRight);
            uStairs.stepMaterial = planks;
            BuilderSystem.Refresh(uStairs, true);
            var lStairs = StairOps.Create(StairPreset.LShape, ground.transform, new Vector3(10f, 0f, -2f), "Stairs (L, slab)");
            lStairs.modules[1] = StairModule.Landing(StairTurn.Right);
            lStairs.style = StairStyle.Slab;
            lStairs.stepMaterial = planks;
            lStairs.sideMaterial = tiles;
            BuilderSystem.Refresh(lStairs, true);

            // railings: both sides of the U stairs (balusters), the L stairs' outer side (a panel), and a half round
            // railing with bars along the slab's round end
            foreach (var side in new[] { RailingSide.Left, RailingSide.Right })
            {
                var r = RailingOps.ForStairs(uStairs, side);
                r.railMaterial = planks;
                BuilderSystem.Refresh(r, true);
            }
            var panel = RailingOps.ForStairs(lStairs, RailingSide.Left);
            panel.infill = RailingInfill.Panel;
            panel.railMaterial = planks;
            panel.infillMaterial = tiles;
            BuilderSystem.Refresh(panel, true);
            var balcony = RailingOps.Create(new[]
            {
                new PlanPoint(1.5f, -3.4f), new PlanPoint(4.9f, -3.4f, 3.4f, 16), new PlanPoint(4.9f, 3.4f, 3.4f, 16), new PlanPoint(1.5f, 3.4f),
            }, false, ground.transform, Vector3.zero, "Railing (round end, bars)");
            balcony.railShape = RailingShape.Round;
            balcony.infill = RailingInfill.Bars;
            balcony.balusterShape = RailingShape.Round;
            balcony.railMaterial = planks;
            BuilderSystem.Refresh(balcony, true);

            // first floor: a room drawn as a closed wall with rounded corners, with its floor
            var room = PartOps.CreateWall(new[]
            {
                new PlanPoint(1f, -2f, 0.6f, 8), new PlanPoint(1f, 2f), new PlanPoint(-4f, 2f, 0.6f, 8), new PlanPoint(-4f, -2f),
            }, true, first.transform, 0.2f, "Room (closed wall)");
            room.frontMaterial = planks;
            Opening(room, "Window", OpeningKind.Window, OpeningShape.Arch, 1.0f, 1.5f, new Vector3(-1.5f, 0.9f, 2f));
            BuilderSystem.Refresh(room, true);
            var roomFloor = PartOps.FloorFromWall(room);
            roomFloor.topMaterial = tiles;
            roomFloor.edgeMaterial = planks;
            BuilderSystem.Refresh(roomFloor, true);

            // the room's roof, mouldings and a skylight in its floor; a generated model in the L wall's window
            var roof = RoofOps.OnWall(room);
            roof.roofMaterial = tiles;
            roof.edgeMaterial = planks;
            roof.gableMaterial = planks;
            BuilderSystem.Refresh(roof, true);
            MouldingOps.Add(room, MouldingPreset.Skirting, MouldingSides.Both);
            MouldingOps.Add(room, MouldingPreset.Cornice, MouldingSides.Back);
            var skylight = PartOps.AddFloorHole(roomFloor);
            skylight.transform.localPosition += new Vector3(1f, 0f, 0f);
            skylight.cornerRadius = 0.5f;
            BuilderSystem.Refresh(roomFloor, true);
            var model = OpeningOps.AddModel(window);
            model.frameMaterial = planks;
            model.glassMaterial = Mat(folder, "Glass", null);
            if (model.glassMaterial.HasProperty("_BaseColor")) model.glassMaterial.SetColor("_BaseColor", new Color(0.55f, 0.75f, 0.85f));
            if (model.glassMaterial.HasProperty("_Color")) model.glassMaterial.SetColor("_Color", new Color(0.55f, 0.75f, 0.85f));
            if (model.glassMaterial.HasProperty("_Smoothness")) model.glassMaterial.SetFloat("_Smoothness", 0.9f);
            BuilderSystem.Refresh(model, true);

            // spiral stairs beside the slab, and an imported box (a plain mesh) cut by an opening
            var spiral = StairOps.CreateSpiral(ground.transform, new Vector3(-7f, 0f, -1f));
            spiral.stepMaterial = planks;
            BuilderSystem.Refresh(spiral, true);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(box, "Create Imported Wall");
            box.name = "Imported Wall (cut target)";
            box.transform.SetParent(ground.transform, false);
            box.transform.localPosition = new Vector3(0f, 1.5f, -6f);
            box.transform.localScale = new Vector3(4f, 3f, 0.3f);
            box.GetComponent<MeshRenderer>().sharedMaterial = planks;
            OpeningOps.AddToMesh(box);

            return b;
        }

        static BuilderOpening Opening(BuilderWall wall, string name, OpeningKind kind, OpeningShape shape, float w, float h, Vector3 localPos)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            go.transform.SetParent(wall.transform, false);
            go.transform.localPosition = localPos;
            var o = go.AddComponent<BuilderOpening>();
            o.kind = kind;
            o.shape = shape;
            o.width = w;
            o.height = h;
            return o;
        }

        static Material Mat(string folder, string name, Texture2D texture)
        {
            string path = $"{folder}/Materials/{name}.mat";
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var baseMat = probe.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(probe);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
                m.name = name;
                AssetDatabase.CreateAsset(m, path);
            }
            else if (baseMat != null && m.shader != baseMat.shader) m.shader = baseMat.shader;
            m.mainTexture = texture;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }

        internal static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>Procedural test textures (1024 px) with an orientation mark.</summary>
    internal static class TestTextures
    {
        const int Size = 1024;

        /// <summary>Horizontal planks, 8 rows (25 cm each at 512 px/m), staggered joints, tileable.</summary>
        public static Texture2D Planks(string path)
        {
            var px = new Color32[Size * Size];
            var rnd = new System.Random(7);
            const int rows = 8, rowH = Size / rows;
            for (int r = 0; r < rows; r++)
            {
                // joints of this row (wrapping, so the texture tiles)
                var joints = new List<int>();
                int x0 = rnd.Next(Size);
                for (int x = 0; x < Size - 200; x += 260 + rnd.Next(300)) joints.Add((x0 + x) % Size);
                joints.Sort();
                for (int y = r * rowH; y < (r + 1) * rowH; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        int plank = 0;
                        foreach (int j in joints) if (x >= j) plank++;
                        if (plank == joints.Count) plank = 0; // wraps into the first plank
                        double tone = Hash(r * 31 + plank * 7) * 0.25;
                        double grain = 0.06 * System.Math.Sin(x * 0.05 + y * 0.9 + Hash(r + plank) * 20) + 0.04 * System.Math.Sin(y * 0.31 + plank);
                        double v = 0.62 + tone + grain;
                        bool groove = y - r * rowH < 3;
                        foreach (int j in joints) if (System.Math.Abs(x - j) < 2) groove = true;
                        if (groove) v *= 0.45;
                        px[y * Size + x] = new Color((float)(v * 0.78), (float)(v * 0.56), (float)(v * 0.34), 1f);
                    }
            }
            DrawF(px, 40, 40, new Color(0.15f, 0.08f, 0.03f));
            return Save(path, px);
        }

        /// <summary>Square tiles, 4 x 4 per texture (50 cm at 512 px/m), with grout.</summary>
        public static Texture2D Tiles(string path)
        {
            var px = new Color32[Size * Size];
            const int n = 4, s = Size / n;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int tx = x / s, ty = y / s;
                    bool grout = x % s < 5 || y % s < 5;
                    float v = grout ? 0.35f : 0.78f + (float)Hash(tx * 13 + ty * 5) * 0.12f;
                    px[y * Size + x] = new Color(v, v * 0.97f, v * 0.92f, 1f);
                }
            DrawF(px, 40, 40, new Color(0.6f, 0.1f, 0.1f));
            return Save(path, px);
        }

        static double Hash(int i)
        {
            uint h = (uint)i * 2654435761u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (h & 0xFFFF) / 65535.0;
        }

        /// <summary>Draws an "F" (it reads correctly only when the UVs are neither mirrored nor turned).</summary>
        static void DrawF(Color32[] px, int ox, int oy, Color c)
        {
            string[] glyph = { "#####", "#....", "#....", "####.", "#....", "#....", "#...." }; // top row first
            const int scale = 12;
            for (int gy = 0; gy < glyph.Length; gy++)
                for (int gx = 0; gx < 5; gx++)
                {
                    if (glyph[gy][gx] != '#') continue;
                    int y0 = oy + (glyph.Length - 1 - gy) * scale; // texture rows go up
                    for (int y = y0; y < y0 + scale; y++)
                        for (int x = ox + gx * scale; x < ox + (gx + 1) * scale; x++)
                            px[y * Size + x] = c;
                }
        }

        static Texture2D Save(string path, Color32[] px)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.maxTextureSize = Size;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
