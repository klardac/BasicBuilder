using System.Collections.Generic;
using System.IO;
using BasicBuilder.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// For the M1 report: opens a 3.0 sample in a new scene, selects each kind of part and saves pictures of the Basic Builder
    /// Inspector and the Scene view (its toolbar's system indicator). Run with -executeMethod (not batch mode); it quits itself.
    /// </summary>
    public static class InspectorCapture
    {
        const string Out = "D:/Unity Projects/BB3-results/m1-shots";
        static BuildingData d;
        static readonly List<(string name, PartId id)> shots = new List<(string, PartId)>();
        static int frame, next;
        static string pending;

        public static void Run()
        {
            Directory.CreateDirectory(Out);
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            d = DirectEdit.CreateRoofedSample();
            var p = d.Plan;
            var level = p.levels[0].id;
            if (p.roofs.Count > 0) DirectEdit.AddRoofPart(d, p.roofs[0].id, RoofPartKind.Window, Vector2.zero);
            DirectEdit.AddStairs(d, level, new Vector2(0.5f, 0.5f));
            p = d.Plan;
            shots.Add(("2-wall", p.walls[0].corners[0].edge));
            if (p.openings.Count > 0) shots.Add(("3-opening", p.openings[0].id));
            if (p.rooms.Count > 0) shots.Add(("4-room", p.rooms[0].id));
            if (p.floors.Count > 0) shots.Add(("5-floor", p.floors[0].id));
            if (p.roofs.Count > 0) shots.Add(("6-roof", p.roofs[0].id));
            if (p.roofs.Count > 0 && p.roofs[0].parts.Count > 0) shots.Add(("7-roof-window", p.roofs[0].parts[0].id));
            if (p.stairs.Count > 0) shots.Add(("8-stairs", p.stairs[0].id));
            shots.Add(("1-building", PartId.None)); // last: Unity's selection changed clears the part selection
            Selection.activeObject = null;
            var w = EditorWindow.GetWindow<BasicBuilderInspector>(true, "Basic Builder", true);
            w.position = new Rect(80f, 80f, 440f, 900f);
            var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            view.Frame(new Bounds(d.transform.position + Vector3.up * 2f, new Vector3(12f, 6f, 12f)), true);
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (++frame % 40 != 0) return;
            var w = Resources.FindObjectsOfTypeAll<BasicBuilderInspector>();
            if (pending != null && w.Length > 0)
            {
                Grab(w[0], pending);
                if (pending == "2-wall") { var v = SceneView.lastActiveSceneView; if (v != null) Grab(v, "0-scene-view-indicator"); }
            }
            if (next >= shots.Count)
            {
                EditorApplication.update -= Tick;
                EditorApplication.Exit(0);
                return;
            }
            var (name, id) = shots[next++];
            if (id.IsNone) { DirectEdit.ClearSelection(); Selection.activeGameObject = d.gameObject; }
            else DirectEdit.SelectId(d, id);
            BuilderContext.Refresh();
            pending = name;
            foreach (var x in w) x.Repaint();
            SceneView.RepaintAll();
        }

        static void Grab(EditorWindow w, string name)
        {
            float k = EditorGUIUtility.pixelsPerPoint;
            var r = w.position;
            int width = Mathf.RoundToInt(r.width * k), height = Mathf.RoundToInt(r.height * k);
            var px = InternalEditorUtility.ReadScreenPixel(new Vector2(r.x * k, r.y * k), width, height);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(Out, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
