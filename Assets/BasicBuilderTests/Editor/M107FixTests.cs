using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// M10.7 (the Inspector-free walk-through in a real Scene view): the wall toolbar's +Door starts a door and +Window a
    /// window (both started whatever kind was used last), and a material tile clicked paints with that material.
    /// </summary>
    public class M107FixTests
    {
        const string P = "BasicBuilder.Place.";
        int kind; float width, height, sill; bool model; string style, prefab;
        BackendKind system;
        BuildingData made;

        [SetUp]
        public void SetUp()
        {
            kind = EditorPrefs.GetInt(P + "Kind", 0);
            width = EditorPrefs.GetFloat(P + "Width", 1.2f);
            height = EditorPrefs.GetFloat(P + "Height", 1.4f);
            sill = EditorPrefs.GetFloat(P + "Sill", 0.9f);
            model = EditorPrefs.GetBool(P + "Model", false);
            style = EditorPrefs.GetString(P + "Style", "");
            prefab = EditorPrefs.GetString(P + "Prefab", "");
            system = BuilderContext.NewBuildingSystem;
            BuilderContext.NewBuildingSystem = BackendKind.Plan;
            made = DirectEdit.CreateSample();
            Selection.activeGameObject = made.gameObject;
            BuilderContext.Refresh();
        }

        [TearDown]
        public void TearDown()
        {
            if (ToolManager.activeToolType == typeof(PlaceOpeningsTool) || ToolManager.activeToolType == typeof(PaintTool))
                ToolManager.RestorePreviousPersistentTool();
            EditorPrefs.SetInt(P + "Kind", kind);
            EditorPrefs.SetFloat(P + "Width", width);
            EditorPrefs.SetFloat(P + "Height", height);
            EditorPrefs.SetFloat(P + "Sill", sill);
            EditorPrefs.SetBool(P + "Model", model);
            EditorPrefs.SetString(P + "Style", style);
            EditorPrefs.SetString(P + "Prefab", prefab);
            Selection.objects = new Object[0];
            DirectEdit.ClearSelection();
            if (made != null) Object.DestroyImmediate(made.gameObject);
            BuilderContext.NewBuildingSystem = system;
            BuilderContext.Refresh();
        }

        [Test]
        public void TheWallToolbarsDoorAndWindow_StartTheirOwnKind_NotTheLastOneUsed()
        {
            EditorPrefs.SetInt(P + "Kind", (int)OpeningKind.Window);
            EditorPrefs.SetBool(P + "Model", false);
            PlaceOpeningsTool.Activate(OpeningKind.Door);
            Assert.AreEqual((int)OpeningKind.Door, EditorPrefs.GetInt(P + "Kind", -1), "+Door: a door, though a window was used last");
            Assert.AreEqual(0.9f, EditorPrefs.GetFloat(P + "Width", 0f), 1e-4f);
            Assert.AreEqual(2.1f, EditorPrefs.GetFloat(P + "Height", 0f), 1e-4f, "a door's height, not a window's");
            Assert.IsTrue(EditorPrefs.GetBool(P + "Model", false), "with its leaf");

            PlaceOpeningsTool.Activate(OpeningKind.Window);
            Assert.AreEqual((int)OpeningKind.Window, EditorPrefs.GetInt(P + "Kind", -1), "+Window: a window, though a door was used last");
            Assert.AreEqual(1.4f, EditorPrefs.GetFloat(P + "Height", 0f), 1e-4f);
            Assert.AreEqual(0.9f, EditorPrefs.GetFloat(P + "Sill", 0f), 1e-4f);
        }

        static Event Down(char c) => new Event { type = EventType.KeyDown, character = c };
        static Event Down(KeyCode k) => new Event { type = EventType.KeyDown, keyCode = k };

        [Test]
        public void ASizeLabelClicked_TakesTheKeysTyped_TheFirstReplacingTheSizeShown()
        {
            DimensionLabels.Begin(DimensionLabels.Size.Width, default, "1,10");
            try
            {
                Assert.AreEqual("1,10", DimensionLabels.Typing);
                foreach (char c in "1.35") Assert.IsTrue(DimensionLabels.Key(Down(c)));
                Assert.AreEqual("1.35", DimensionLabels.Typing, "the first key replaced the size shown, as a field with its text selected");
                Assert.IsTrue(DimensionLabels.Key(Down(KeyCode.Backspace)));
                Assert.AreEqual("1.3", DimensionLabels.Typing);
                Assert.IsFalse(DimensionLabels.Key(new Event { type = EventType.KeyDown, character = 'z', modifiers = EventModifiers.Control }), "a shortcut stays the editor's");
                Assert.IsTrue(DimensionLabels.Key(Down(KeyCode.Escape)));
                Assert.IsNull(DimensionLabels.Typing, "Esc: the size kept");
                Assert.IsFalse(EditorGUIUtility.editingTextField);
            }
            finally { DimensionLabels.Key(Down(KeyCode.Escape)); }
        }

        [Test]
        public void AMaterialTileClicked_IsWhatTheNextClickPaints()
        {
            var was = PaintTool.Current;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            try
            {
                PaintTool.Use(m);
                Assert.AreSame(m, PaintTool.Current, "the paint is the tile's material, not the face's taken by the first click");
                Assert.AreEqual(typeof(PaintTool), ToolManager.activeToolType, "painting started");
                var other = new Material(m);
                PaintTool.Use(other);
                Assert.AreSame(other, PaintTool.Current, "another tile while painting: painting with that one");
                Object.DestroyImmediate(other);
            }
            finally
            {
                PaintTool.Current = was;
                Object.DestroyImmediate(m);
            }
        }
    }
}
