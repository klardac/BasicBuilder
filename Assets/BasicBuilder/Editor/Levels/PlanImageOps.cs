using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BasicBuilder.EditorTools
{
    /// <summary>Plan images: adding one under the active level, drawing it, setting its scale from two points.</summary>
    internal static class PlanImageOps
    {
        /// <summary>A plan image on the level (outside the building, so bakes and exports leave it out).</summary>
        public static BuilderPlanImage Create(BuildingLevel level, Texture2D image = null)
        {
            var go = new GameObject("Plan Image (Basic Builder)") { tag = "EditorOnly" };
            Undo.RegisterCreatedObjectUndo(go, "Add Plan Image");
            var img = go.AddComponent<BuilderPlanImage>();
            img.image = image;
            img.level = level;
            if (level != null)
            {
                go.transform.rotation = level.transform.rotation;
                go.transform.position = level.transform.position;
            }
            Apply(img);
            SceneVisibilityManager.instance.DisablePicking(go, true);
            Selection.activeGameObject = go;
            return img;
        }

        /// <summary>
        /// A plan image on a 3.0 building's level (M7.5): beside the building (left out of its mesh, colliders, bakes and
        /// builds), its corner on the building's origin, just above that level's floor wherever the level moves.
        /// </summary>
        public static BuilderPlanImage Create(BuildingData d, PartId level, Texture2D image = null)
        {
            var go = new GameObject("Plan Image (Basic Builder)") { tag = "EditorOnly" };
            Undo.RegisterCreatedObjectUndo(go, "Add Plan Image");
            if (d != null && d.transform.parent != null) go.transform.SetParent(d.transform.parent, false);
            else if (d != null) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, d.gameObject.scene);
            var img = go.AddComponent<BuilderPlanImage>();
            img.image = image;
            img.building = d;
            img.planLevel = level;
            if (d != null) go.transform.SetPositionAndRotation(d.transform.position, d.transform.rotation);
            Apply(img);
            SceneVisibilityManager.instance.DisablePicking(go, true);
            Selection.activeGameObject = go;
            return img;
        }

        /// <summary>The images on a 3.0 building's levels put where the levels are now (after it is built).</summary>
        public static void Follow(BuildingData d)
        {
            if (BuilderPlanImage.All.Count == 0) return;
            foreach (var img in BuilderPlanImage.All) if (img != null && img.building == d) Apply(img);
        }

        // the height of a 3.0 building's level floor, in the world, under the image
        static bool PlanFloor(BuilderPlanImage img, out float y)
        {
            y = 0f;
            var d = img.building;
            if (d == null || d.Plan == null) return false;
            int i = d.Plan.levels.FindIndex(l => l.id == img.planLevel);
            if (i < 0) return false;
            y = d.transform.TransformPoint(new Vector3(0f, d.Plan.levels[i].elevation, 0f)).y;
            return true;
        }

        /// <summary>Puts the image's quad and material in line with its settings.</summary>
        public static void Apply(BuilderPlanImage img)
        {
            if (img == null) return;
            var go = img.gameObject;
            var quad = go.transform.Find("Quad");
            if (quad == null)
            {
                quad = new GameObject("Quad") { tag = "EditorOnly" }.transform;
                quad.SetParent(go.transform, false);
                quad.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var r = quad.gameObject.AddComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                SceneVisibilityManager.instance.DisablePicking(quad.gameObject, true);
            }
            float aspect = img.image != null && img.image.width > 0 ? (float)img.image.height / img.image.width : 1f;
            float w = Mathf.Max(0.1f, img.width);
            // flat, facing up, its bottom left corner on the object's origin
            quad.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.localScale = new Vector3(w, w * aspect, 1f);
            quad.localPosition = new Vector3(w * 0.5f, 0.005f, w * aspect * 0.5f);
            var mr = quad.GetComponent<MeshRenderer>();
            var m = mr.sharedMaterial;
            if (m == null || m.name != "Plan Image") mr.sharedMaterial = m = Material();
            var tint = new Color(1f, 1f, 1f, img.opacity);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", img.image);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", img.image);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (PlanFloor(img, out float floor))
            {
                var p = go.transform.position;
                if (Mathf.Abs(p.y - floor) > 1e-4f) go.transform.position = new Vector3(p.x, floor, p.z);
            }
            else if (img.level != null)
            {
                // just above the level's floor, wherever the level is
                var p = go.transform.position;
                float y = img.level.transform.position.y;
                if (Mathf.Abs(p.y - y) > 1e-4f) go.transform.position = new Vector3(p.x, y, p.z);
            }
        }

        /// <summary>An unlit see-through material (kept in the scene with the image).</summary>
        static Material Material()
        {
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            var shader = srp ? Shader.Find("Universal Render Pipeline/Unlit") : Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader) { name = "Plan Image" };
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        /// <summary>Scales the image about <paramref name="a"/> so that a to b measures <paramref name="real"/> metres.</summary>
        public static void SetScale(BuilderPlanImage img, Vector3 a, Vector3 b, float real)
        {
            float measured = new Vector2(b.x - a.x, b.z - a.z).magnitude;
            if (img == null || measured < 1e-4f || real <= 1e-4f) return;
            float k = real / measured;
            Undo.RecordObjects(new Object[] { img, img.transform }, "Set Plan Scale");
            var t = img.transform;
            var p = t.position;
            t.position = new Vector3(a.x + (p.x - a.x) * k, p.y, a.z + (p.z - a.z) * k);
            img.width *= k;
            Apply(img);
        }
    }

    [CustomEditor(typeof(BuilderPlanImage))]
    internal sealed class BuilderPlanImageEditor : UnityEditor.Editor
    {
        static bool calibrating;
        static readonly System.Collections.Generic.List<Vector3> clicks = new System.Collections.Generic.List<Vector3>();
        static float real = 1f;

        public override void OnInspectorGUI()
        {
            var img = (BuilderPlanImage)target;
            InspectorUI.Header("Plan Image", img.image != null ? $"{img.image.name} · {Units.Length(img.width)} wide" : "no image yet", null, "PlanImage");
            serializedObject.Update();
            using (InspectorUI.Section("Image", "Trace walls over a plan. The image is editor only and cannot be picked in the Scene view: move it with its Transform."))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("image"), InspectorUI.Tip(serializedObject.FindProperty("image"), "Image"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("opacity"), InspectorUI.Tip(serializedObject.FindProperty("opacity"), "Opacity"));
                if (img.building != null)
                {
                    // M7.5: on a 3.0 building's level
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("building"), new GUIContent("Building", "The 3.0 building it lies in."));
                    var levels = img.building.Plan != null ? img.building.Plan.levels : new System.Collections.Generic.List<PlanLevel>();
                    int at = levels.FindIndex(l => l.id == img.planLevel);
                    var names = levels.ConvertAll(l => $"Level {levels.IndexOf(l) + 1} ({Units.Length(l.elevation)})").ToArray();
                    int to = EditorGUILayout.Popup(new GUIContent("Level", "It stays just above this level's floor."), at, names);
                    if (to != at && to >= 0) { Undo.RecordObject(img, "Plan Image Level"); img.planLevel = levels[to].id; PlanImageOps.Apply(img); }
                }
                else EditorGUILayout.PropertyField(serializedObject.FindProperty("level"), InspectorUI.Tip(serializedObject.FindProperty("level"), "Level"));
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width", 0.1f, 200f);
            }
            if (serializedObject.ApplyModifiedProperties()) PlanImageOps.Apply(img);

            using (InspectorUI.Section("Scale", "Click two points on the image whose real distance you know (a wall, a dimension line), then type it."))
            {
                if (!calibrating)
                {
                    if (GUILayout.Button(new GUIContent("Set Scale From Two Points", "Click two points on the image in the Scene view, then type their real distance.")))
                    {
                        calibrating = true;
                        clicks.Clear();
                        SceneView.lastActiveSceneView?.Focus();
                    }
                }
                else if (clicks.Count < 2)
                {
                    EditorGUILayout.HelpBox(clicks.Count == 0 ? "Click the first point in the Scene view." : "Click the second point.", MessageType.Info);
                    if (GUILayout.Button("Cancel")) calibrating = false;
                }
                else
                {
                    float measured = new Vector2(clicks[1].x - clicks[0].x, clicks[1].z - clicks[0].z).magnitude;
                    EditorGUILayout.LabelField("Measured on the image", Units.Length(measured));
                    real = EditorGUILayout.FloatField(new GUIContent("Real Distance (m)", "The real distance between the two points."), real);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("Apply", "Scale the image so the two points lie this far apart.")))
                        {
                            PlanImageOps.SetScale(img, clicks[0], clicks[1], real);
                            calibrating = false;
                        }
                        if (GUILayout.Button("Cancel")) calibrating = false;
                    }
                }
            }
        }

        void OnSceneGUI()
        {
            if (!calibrating) return;
            var img = (BuilderPlanImage)target;
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            var plane = new Plane(img.transform.up, img.transform.position + img.transform.up * 0.005f);
            var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            bool hit = plane.Raycast(ray, out float t);
            Vector3 p = hit ? ray.GetPoint(t) : default;
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && hit && clicks.Count < 2)
            {
                clicks.Add(p);
                e.Use();
                Repaint();
            }
            if (e.type == EventType.MouseMove) SceneView.RepaintAll();
            Handles.color = new Color(1f, 0.85f, 0.2f, 1f);
            foreach (var c in clicks) Handles.DrawWireDisc(c, img.transform.up, HandleUtility.GetHandleSize(c) * 0.06f);
            if (clicks.Count == 1 && hit) Handles.DrawAAPolyLine(3f, clicks[0], p);
            if (clicks.Count == 2) Handles.DrawAAPolyLine(3f, clicks[0], clicks[1]);
        }
    }
}
