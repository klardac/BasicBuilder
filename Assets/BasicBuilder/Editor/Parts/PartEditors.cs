using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    [CustomEditor(typeof(BuilderWall)), CanEditMultipleObjects]
    internal sealed class BuilderWallEditor : Editor
    {
        static readonly Color HandleColor = new Color(1f, 0.6f, 0.15f, 1f);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            Prop("thickness", "Thickness (m)");
            Prop("alignment", "Line Is On");
            var auto = serializedObject.FindProperty("autoHeight");
            EditorGUILayout.PropertyField(auto, new GUIContent("Height From Level"));
            using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                Prop("height", "Height (m)");
            Prop("closed", "Closed Loop");
            Prop("frontMaterial", "Material");
            if (InspectorUI.Advanced("Wall"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Prop("baseOffset", "Base Offset (m)");
                    Prop("autoJoin", "Join Other Walls");
                    Prop("backMaterial", "Back");
                    Prop("edgeMaterial", "Top / Ends");
                    Prop("jambMaterial", "Openings");
                    Prop("zones", "Material Zones");
                    Prop("generateCollider", "Mesh Collider");
                    Prop("points", "Corners");
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderWall)t);
            }

            if (targets.Length == 1)
            {
                var w = (BuilderWall)target;
                var info = BuilderSystem.Describe(w);
                EditorGUILayout.HelpBox($"Length {info.path.Length:0.00} m, height {info.Top - info.Bottom:0.00} m, {info.openings.Count} opening(s).\n" +
                                        "Drag corners and edge middles in the Scene view. Shift + click an edge middle adds a corner, " +
                                        "click a corner and drag its blue handle to round it, Delete removes the selected corner. Hold Ctrl to move off the grid.",
                    MessageType.None);
                foreach (var msg in BuilderSystem.Warnings(w)) EditorGUILayout.HelpBox(msg, MessageType.Warning);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reverse Direction"))
                    foreach (var t in targets) PartOps.Reverse((BuilderWall)t);
                using (new EditorGUI.DisabledScope(!targets.Any(t => ((BuilderWall)t).closed)))
                {
                    if (GUILayout.Button("Add Floor Under Loop"))
                        foreach (var t in targets) if (((BuilderWall)t).closed) Selection.activeGameObject = PartOps.FloorFromWall((BuilderWall)t).gameObject;
                    if (GUILayout.Button("Add Roof"))
                        foreach (var t in targets) if (((BuilderWall)t).closed) Selection.activeGameObject = RoofOps.OnWall((BuilderWall)t).gameObject;
                }
            }
            if (GUILayout.Button("Add Moulding..."))
            {
                var menu = new GenericMenu();
                foreach (MouldingPreset p in System.Enum.GetValues(typeof(MouldingPreset)))
                    foreach (MouldingSides side in System.Enum.GetValues(typeof(MouldingSides)))
                    {
                        var pp = p; var ss = side;
                        menu.AddItem(new GUIContent(ObjectNames.NicifyVariableName(p.ToString()) + "/" + side), false, () =>
                        {
                            foreach (var t in targets) Selection.activeGameObject = MouldingOps.Add((BuilderWall)t, pp, ss).gameObject;
                        });
                    }
                menu.ShowAsContext();
            }
            if (GUILayout.Button("Bake (keep the mesh, remove the settings)")) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), new GUIContent(label), true);

        void OnSceneGUI()
        {
            var w = (BuilderWall)target;
            if (PlanHandles.Draw(w, w.transform, w.points, w.closed, w.baseOffset, HandleColor, w.closed ? 3 : 2))
                BuilderSystem.Refresh(w);
            HeightHandle(w);
        }

        static void HeightHandle(BuilderWall w)
        {
            if (w.points.Count < 2) return;
            var info = BuilderSystem.Describe(w);
            if (info.path.PieceCount == 0) return;
            float s = info.path.stations[1] * 0.5f;
            using (new Handles.DrawingScope(new Color(0.3f, 0.9f, 0.4f, 1f), w.transform.localToWorldMatrix))
            {
                Vector3 p = info.path.Position(s, info.spec.offset, info.Top);
                EditorGUI.BeginChangeCheck();
                Vector3 np = Handles.Slider(p, Vector3.up, HandleUtility.GetHandleSize(p) * 0.6f, Handles.ArrowHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float h = np.y - info.Bottom;
                    if (!Event.current.control) h = Mathf.Round(h / BuilderSettings.instance.SafeGrid) * BuilderSettings.instance.SafeGrid;
                    Undo.RecordObject(w, "Wall Height");
                    w.autoHeight = false;
                    w.height = Mathf.Max(0.1f, h);
                    BuilderSystem.Refresh(w);
                }
            }
        }
    }

    [CustomEditor(typeof(BuilderFloor)), CanEditMultipleObjects]
    internal sealed class BuilderFloorEditor : Editor
    {
        static Material roomPaint;

        static readonly Color HandleColor = new Color(0.3f, 0.75f, 1f, 1f);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var auto = serializedObject.FindProperty("autoThickness");
            EditorGUILayout.PropertyField(auto, new GUIContent("Thickness From Level"));
            using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("thickness"), new GUIContent("Thickness (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("topOffset"), new GUIContent("Top Offset (m)"));
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("topMaterial"), new GUIContent("Top"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("bottomMaterial"), new GUIContent("Underside"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("edgeMaterial"), new GUIContent("Edges"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), new GUIContent("Mesh Collider"));
            EditorGUILayout.Space();
            var wells = serializedObject.FindProperty("stairwells");
            EditorGUILayout.PropertyField(wells, new GUIContent("Stairwells", "Stairs that arrive at this floor cut their own hole."));
            if (wells.boolValue || wells.hasMultipleDifferentValues)
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("headroom"), new GUIContent("Headroom (m)"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("stairwellMargin"), new GUIContent("Margin (m)"));
                }
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("points"), new GUIContent("Corners"), true);
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderFloor)t);
            }
            EditorGUILayout.HelpBox("Drag corners and edge middles in the Scene view. Shift + click an edge middle adds a corner, " +
                                    "click a corner and drag its blue handle to round it (a radius of half the width makes a half circle).", MessageType.None);
            if (targets.Length == 1)
                foreach (var msg in BuilderSystem.Warnings((BuilderFloor)target)) EditorGUILayout.HelpBox(msg, MessageType.Warning);
            if (GUILayout.Button("Add Hole (shaft, skylight)"))
                foreach (var t in targets) Selection.activeGameObject = PartOps.AddFloorHole((BuilderFloor)t).gameObject;
            if (GUILayout.Button("Add Railing Along The Edge"))
                foreach (var t in targets) Selection.activeGameObject = RailingOps.AlongFloor((BuilderFloor)t).gameObject;
            using (new EditorGUILayout.HorizontalScope())
            {
                roomPaint = (Material)EditorGUILayout.ObjectField(roomPaint, typeof(Material), false);
                using (new EditorGUI.DisabledScope(roomPaint == null))
                    if (GUILayout.Button(new GUIContent("Paint The Room's Walls", "Every wall face around this floor's room gets the material (zones on the walls).")))
                        foreach (var t in targets)
                        {
                            var f = (BuilderFloor)t;
                            var level = f.GetComponentInParent<BuildingLevel>();
                            if (level == null || RoomOps.PaintRoom(level, RoomOps.PointIn(f), roomPaint) == 0)
                                Debug.LogWarning($"[Basic Builder] '{f.name}' is not inside a room closed by walls on its level.", f);
                        }
            }
            if (GUILayout.Button("Bake (keep the mesh, remove the settings)")) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void OnSceneGUI()
        {
            var f = (BuilderFloor)target;
            if (PlanHandles.Draw(f, f.transform, f.points, true, f.topOffset, HandleColor, 3))
                BuilderSystem.Refresh(f);
        }
    }

    [CustomEditor(typeof(BuilderOpening)), CanEditMultipleObjects]
    internal sealed class BuilderOpeningEditor : Editor
    {
        static float sill = 0.9f, spacing = 0.6f;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var kind = serializedObject.FindProperty("kind");
            var shape = serializedObject.FindProperty("shape");
            EditorGUILayout.PropertyField(kind);
            EditorGUILayout.PropertyField(shape);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("width"), new GUIContent("Width (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("height"), new GUIContent("Height (m)"));
            if (kind.enumValueIndex == (int)OpeningKind.Niche || kind.hasMultipleDifferentValues)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("nicheDepth"), new GUIContent("Niche Depth (m)"));
            if (InspectorUI.Advanced("Opening"))
                using (new EditorGUI.IndentLevelScope())
                {
                    if (shape.enumValueIndex == (int)OpeningShape.Arch || shape.hasMultipleDifferentValues)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("archRise"), new GUIContent("Arch Rise (m)"));
                    if (shape.enumValueIndex != (int)OpeningShape.Rectangle || shape.hasMultipleDifferentValues)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("smoothness"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("faceBack"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("holeOffset"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("snapToWall"));
                }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Surfaces", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("jambMaterial"), new GUIContent("Jamb Material", "Inner faces of the hole (and a niche's back). Empty = the wall's Openings material."));
            var trim = serializedObject.FindProperty("trim");
            EditorGUILayout.PropertyField(trim, new GUIContent("Trim", "A frame (casing) around the hole on the wall's face."));
            if (trim.boolValue || trim.hasMultipleDifferentValues)
                using (new EditorGUI.IndentLevelScope())
                {
                    if (kind.enumValueIndex != (int)OpeningKind.Niche || kind.hasMultipleDifferentValues)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("trimSides"), new GUIContent("Sides", "Outside is the face the opening faces."));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("trimWidth"), new GUIContent("Width (m)"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("trimDepth"), new GUIContent("Thickness (m)", "How far it stands out from the wall."));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("trimMaterial"), new GUIContent("Material", "Trim and sill. Empty = the jamb material."));
                }
            if (kind.enumValueIndex == (int)OpeningKind.Window || kind.hasMultipleDifferentValues)
            {
                var sillProp = serializedObject.FindProperty("sill");
                EditorGUILayout.PropertyField(sillProp, new GUIContent("Sill", "A sill under the window on the side it faces, standing out further than the trim."));
                if (sillProp.boolValue || sillProp.hasMultipleDifferentValues)
                    using (new EditorGUI.IndentLevelScope())
                    {
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("sillDepth"), new GUIContent("Depth (m)", "How much further it stands out than the trim."));
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("sillOverhang"), new GUIContent("Overhang (m)", "How far it runs past the trim on each side."));
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("sillThickness"), new GUIContent("Thickness (m)"));
                    }
            }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty();
            }

            var list = targets.Cast<BuilderOpening>().ToList();
            if (list.Any(o => o.Wall == null && o.CutTarget == null))
                EditorGUILayout.HelpBox("An opening cuts the Basic Builder wall (or the mesh with a Cut Target) it is placed under: make it a child of one.", MessageType.Warning);
            foreach (var ct in list.Select(o => o.CutTarget).Where(c => c != null).Distinct())
                foreach (var msg in BuilderSystem.Warnings(ct)) EditorGUILayout.HelpBox(msg, MessageType.Warning);
            foreach (var w in list.Select(o => o.Wall).Where(w => w != null).Distinct())
                foreach (var msg in BuilderSystem.Warnings(w))
                    if (list.Any(o => msg.StartsWith(o.name + ":"))) EditorGUILayout.HelpBox(msg, MessageType.Warning);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Fit To Model")) foreach (var o in list) OpeningOps.FitToModel(o);
                using (new EditorGUI.DisabledScope(list.All(o => o.GetComponent<BuilderOpeningModel>() != null)))
                    if (GUILayout.Button("Add Generated Model")) foreach (var o in list) OpeningOps.AddModel(o);
                if (GUILayout.Button("Flip Side")) foreach (var o in list) OpeningOps.Flip(o);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(list.Count > 1 ? "Align (by the hole's edges)" : "Height", EditorStyles.boldLabel);
            if (list.Count > 1)
                using (new EditorGUILayout.HorizontalScope())
                {
                    var reference = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<BuilderOpening>() : null;
                    if (GUILayout.Button("Bottoms")) OpeningOps.AlignHeights(list, reference, 0);
                    if (GUILayout.Button("Middles")) OpeningOps.AlignHeights(list, reference, 1);
                    if (GUILayout.Button("Tops")) OpeningOps.AlignHeights(list, reference, 2);
                }
            using (new EditorGUILayout.HorizontalScope())
            {
                sill = EditorGUILayout.FloatField("Sill Height (m)", sill);
                if (GUILayout.Button("Set", GUILayout.Width(50))) OpeningOps.SetSillHeight(list, sill);
            }
            if (list.Count > 1)
            {
                EditorGUILayout.LabelField("Along the Wall", EditorStyles.boldLabel);
                if (list.Count > 2 && GUILayout.Button("Distribute Evenly")) OpeningOps.DistributeEvenly(list);
                using (new EditorGUILayout.HorizontalScope())
                {
                    spacing = EditorGUILayout.FloatField("Gap (m)", spacing);
                    if (GUILayout.Button("Set", GUILayout.Width(50))) OpeningOps.SetSpacing(list, spacing);
                }
            }
        }

        void OnSceneGUI()
        {
            var o = (BuilderOpening)target;
            var t = o.transform;
            float snap = Event.current.control ? 0f : 0.05f;
            using (new Handles.DrawingScope(new Color(0.3f, 1f, 0.5f, 1f), Matrix4x4.TRS(t.position, t.rotation, Vector3.one)))
            {
                Vector2 off = o.holeOffset;
                var outline = OpeningOps.Outline(o);
                Handles.DrawAAPolyLine(3f, outline.ToArray());

                Vector3 right = new Vector3(off.x + o.width * 0.5f, off.y + o.height * 0.5f, 0f);
                EditorGUI.BeginChangeCheck();
                Vector3 nr = Handles.Slider(right, Vector3.right, HandleUtility.GetHandleSize(right) * 0.06f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(o, "Opening Width");
                    float w = Mathf.Max(0.1f, 2f * (nr.x - off.x));
                    o.width = snap > 0 ? Mathf.Round(w / snap) * snap : w;
                    BuilderSystem.MarkDirty();
                }
                Vector3 top = new Vector3(off.x, off.y + o.height, 0f);
                EditorGUI.BeginChangeCheck();
                Vector3 nt = Handles.Slider(top, Vector3.up, HandleUtility.GetHandleSize(top) * 0.06f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(o, "Opening Height");
                    float h = Mathf.Max(0.1f, nt.y - off.y);
                    o.height = snap > 0 ? Mathf.Round(h / snap) * snap : h;
                    BuilderSystem.MarkDirty();
                }
                Handles.Label(top, $"  {o.width:0.00} x {o.height:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }
    }

    [CustomEditor(typeof(BuilderFloorHole)), CanEditMultipleObjects]
    internal sealed class BuilderFloorHoleEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("width"), new GUIContent("Width X (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("depth"), new GUIContent("Depth Z (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("cornerRadius"), new GUIContent("Corner Radius (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("cornerSegments"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty();
            }
            if (targets.Cast<BuilderFloorHole>().Any(h => h.Floor == null))
                EditorGUILayout.HelpBox("A floor hole cuts the Basic Builder floor it is placed under (make it a child of the floor).", MessageType.Warning);
            EditorGUILayout.HelpBox("Move and turn the object to place the hole; drag the cubes to size it.", MessageType.None);
        }

        void OnSceneGUI()
        {
            var h = (BuilderFloorHole)target;
            var t = h.transform;
            bool snap = !Event.current.control;
            using (new Handles.DrawingScope(new Color(0.3f, 0.75f, 1f, 1f), Matrix4x4.TRS(t.position, t.rotation, Vector3.one)))
            {
                float w = h.width * 0.5f, d = h.depth * 0.5f;
                Handles.DrawAAPolyLine(3f, new Vector3(w, 0, -d), new Vector3(w, 0, d), new Vector3(-w, 0, d), new Vector3(-w, 0, -d), new Vector3(w, 0, -d));
                EditorGUI.BeginChangeCheck();
                Vector3 nx = Handles.Slider(new Vector3(w, 0f, 0f), Vector3.right, HandleUtility.GetHandleSize(t.position) * 0.07f, Handles.CubeHandleCap, 0f);
                Vector3 nz = Handles.Slider(new Vector3(0f, 0f, d), Vector3.forward, HandleUtility.GetHandleSize(t.position) * 0.07f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(h, "Floor Hole Size");
                    float nw = Mathf.Max(0.05f, 2f * nx.x), nd = Mathf.Max(0.05f, 2f * nz.z);
                    h.width = snap ? Mathf.Max(0.05f, Mathf.Round(nw / 0.05f) * 0.05f) : nw;
                    h.depth = snap ? Mathf.Max(0.05f, Mathf.Round(nd / 0.05f) * 0.05f) : nd;
                    BuilderSystem.MarkDirty();
                }
                Handles.Label(new Vector3(w, 0f, d), $"  {h.width:0.00} x {h.depth:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }
    }

    [CustomEditor(typeof(BuilderRoof)), CanEditMultipleObjects]
    internal sealed class BuilderRoofEditor : Editor
    {
        static readonly Color HandleColor = new Color(0.95f, 0.45f, 0.35f, 1f);

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var type = serializedObject.FindProperty("type");
            EditorGUILayout.PropertyField(type);
            var kind = type.hasMultipleDifferentValues ? (RoofType)(-1) : (RoofType)type.enumValueIndex;
            if (kind != RoofType.Flat) EditorGUILayout.PropertyField(serializedObject.FindProperty("pitch"), new GUIContent("Pitch (deg)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("overhang"), new GUIContent("Overhang (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("thickness"), new GUIContent("Thickness (m)"));
            if (kind == RoofType.Gable || kind == RoofType.Shed || (int)kind < 0)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("turn"), new GUIContent(kind == RoofType.Shed ? "Slope The Other Way" : "Ridge Across"));
            if (kind == RoofType.Gable || kind == RoofType.Shed || (int)kind < 0)
            {
                var fill = serializedObject.FindProperty("fillGables");
                EditorGUILayout.PropertyField(fill, new GUIContent("Gable Walls"));
                if (fill.boolValue || fill.hasMultipleDifferentValues)
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("gableThickness"), new GUIContent("Gable Thickness (m)"));
            }
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("roofMaterial"), new GUIContent("Roof"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("undersideMaterial"), new GUIContent("Underside"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("edgeMaterial"), new GUIContent("Eaves / Verges"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("gableMaterial"), new GUIContent("Gable Walls"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), new GUIContent("Mesh Collider"));
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("points"), new GUIContent("Corners"), true);
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderRoof)t);
            }
            if (targets.Length == 1)
                foreach (var msg in BuilderSystem.Warnings((BuilderRoof)target)) EditorGUILayout.HelpBox(msg, MessageType.Warning);
            if (targets.Cast<BuilderRoof>().Any(r => r.type != RoofType.Flat && !RoofOps.IsRectangle(r)) &&
                GUILayout.Button("Make The Outline A Rectangle"))
                foreach (var t in targets) RoofOps.MakeRectangle((BuilderRoof)t);
            EditorGUILayout.HelpBox("The origin is on top of the walls. Sloped roofs keep a rectangle: drag a corner (the opposite one stays) or a side's middle. " +
                                    "Flat roofs take any outline.", MessageType.None);
            if (GUILayout.Button("Bake (keep the mesh, remove the settings)")) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void OnSceneGUI()
        {
            var r = (BuilderRoof)target;
            // a sloped roof keeps its rectangle: corners and sides resize it instead of bending it
            if (r.type != RoofType.Flat && RoofOps.IsRectangle(r))
            {
                if (RoofOps.RectangleHandles(r, HandleColor)) BuilderSystem.Refresh(r);
                return;
            }
            if (PlanHandles.Draw(r, r.transform, r.points, true, 0f, HandleColor, 3)) BuilderSystem.Refresh(r);
        }
    }

    [CustomEditor(typeof(BuilderOpeningModel)), CanEditMultipleObjects]
    internal sealed class BuilderOpeningModelEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var style = serializedObject.FindProperty("style");
            EditorGUILayout.PropertyField(style);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("frameWidth"), new GUIContent("Frame Width (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("frameDepth"), new GUIContent("Frame Depth (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("depthOffset"), new GUIContent("Depth Offset (m)", "From the wall's middle; + moves it towards the opening's front."));
            if (style.enumValueIndex != (int)OpeningModelStyle.Door || style.hasMultipleDifferentValues)
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("columns"), new GUIContent("Panes Across"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("rows"), new GUIContent("Panes Up"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("barWidth"), new GUIContent("Bar Width (m)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("glassThickness"), new GUIContent("Glass (m)"));
            }
            if (style.enumValueIndex == (int)OpeningModelStyle.Door || style.hasMultipleDifferentValues)
                EditorGUILayout.PropertyField(serializedObject.FindProperty("leafThickness"), new GUIContent("Leaf Thickness (m)"));
            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("frameMaterial"), new GUIContent("Frame"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("glassMaterial"), new GUIContent("Glass"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("leafMaterial"), new GUIContent("Door Leaf"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderOpeningModel)t);
            }
            EditorGUILayout.HelpBox("The model follows the opening's size and shape (panes and bars on rectangular openings).", MessageType.None);
        }
    }
}
