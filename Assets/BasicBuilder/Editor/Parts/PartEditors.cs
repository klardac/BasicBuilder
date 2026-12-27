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
            var w0 = (BuilderWall)target;
            string summary = targets.Length > 1 ? $"{targets.Length} walls selected" : Summary(w0);
            InspectorUI.Header("Wall", summary, targets.Length == 1 ? BuilderSystem.Warnings(w0) : null, "Wall");
            // a room's wall: its path, loop, alignment and joining come from the room, its thickness is the room's
            var rooms = targets.Select(t => BuilderRoomEditor.Owner((Component)t)).Where(r => r != null).Distinct().ToArray();
            bool roomed = rooms.Length > 0;
            if (roomed) RoomNote(rooms);
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Shape", "Drag corners and edge middles in the Scene view. Shift + click an edge middle adds a corner, " +
                                                "click a corner and drag its blue handle to round it, Delete removes the selected corner. " +
                                                "Hold Ctrl to move off the grid. Right click a wall for more."))
            {
                if (roomed) RoomThickness(rooms);
                else InspectorUI.Length(serializedObject.FindProperty("thickness"), "Thickness", 0.05f, 1f);
                using (new EditorGUI.DisabledScope(roomed))
                    InspectorUI.IconEnum(serializedObject.FindProperty("alignment"), "Line Is On", InspectorUI.WallAlignments);
                var auto = serializedObject.FindProperty("autoHeight");
                EditorGUILayout.PropertyField(auto, InspectorUI.Tip(auto, "Height From Level"));
                using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                    InspectorUI.Length(serializedObject.FindProperty("height"), "Height", 0.5f, 10f);
                using (new EditorGUI.DisabledScope(roomed))
                    Prop("closed", "Closed Loop");
            }
            using (InspectorUI.Section("Surfaces", "Drop a material on a swatch or on the wall's face in the Scene view. Material Zones (Advanced) put other materials on parts of a face."))
            {
                InspectorUI.Swatches(serializedObject, ("frontMaterial", "Front"), ("backMaterial", "Back"), ("edgeMaterial", "Top / Ends"), ("jambMaterial", "Openings"), ("wainscotMaterial", "Lower Part"));
                if (serializedObject.FindProperty("wainscotMaterial").objectReferenceValue != null)
                {
                    InspectorUI.Length(serializedObject.FindProperty("wainscotHeight"), "Lower Part Height", 0.1f, 2.5f);
                    Prop("wainscotSides", "Lower Part On");
                }
            }
            if (InspectorUI.Advanced("Wall"))
                using (new EditorGUI.IndentLevelScope())
                {
                    InspectorUI.Length(serializedObject.FindProperty("baseOffset"), "Base Offset", -3f, 3f);
                    using (new EditorGUI.DisabledScope(roomed)) Prop("autoJoin", "Join Other Walls");
                    Prop("zones", "Material Zones");
                    Prop("colliderType", "Collider");
                    using (new EditorGUI.DisabledScope(roomed)) Prop("points", "Corners");
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderWall)t);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(roomed))
                    if (GUILayout.Button(new GUIContent("Reverse Direction", "Turns the wall round: its front and back faces (and their materials) swap sides.")))
                        foreach (var t in targets) PartOps.Reverse((BuilderWall)t);
                using (new EditorGUI.DisabledScope(!targets.Any(t => ((BuilderWall)t).closed)))
                {
                    if (GUILayout.Button(new GUIContent("Add Floor Under Loop", "Adds a floor inside this closed wall.")))
                        foreach (var t in targets) if (((BuilderWall)t).closed) Selection.activeGameObject = PartOps.FloorFromWall((BuilderWall)t).gameObject;
                    if (GUILayout.Button(new GUIContent("Add Roof", "Adds a roof on this closed wall (flat if the outline is not a rectangle).")))
                        foreach (var t in targets) if (((BuilderWall)t).closed) Selection.activeGameObject = RoofOps.OnWall((BuilderWall)t).gameObject;
                }
            }
            if (GUILayout.Button(new GUIContent("Add Moulding...", "Adds a skirting, chair rail, cornice or string course along the wall.")))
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
            if (GUILayout.Button(new GUIContent("Bake (keep the mesh, remove the settings)", "Keeps the mesh as it is now and removes the Basic Builder settings. Ctrl+Z undoes it; a backup of the building is kept (History)."))) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        static void RoomNote(BuilderRoom[] rooms)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                string names = string.Join(", ", rooms.Select(r => r.name));
                EditorGUILayout.HelpBox($"Controlled by Room — {names}\nWall thickness applies to all walls of this room. The room layout controls the wall path and alignment.", MessageType.Info);
                if (GUILayout.Button("Select Room", GUILayout.Width(90f), GUILayout.Height(38f))) Selection.objects = rooms.Select(r => (Object)r.gameObject).ToArray();
            }
        }

        /// <summary>The thickness field of a room's wall: it is the room's, so it sets every wall of the room (one undo step).</summary>
        static void RoomThickness(BuilderRoom[] rooms)
        {
            var so = new SerializedObject(rooms);
            InspectorUI.Length(so.FindProperty("thickness"), "Thickness", 0.05f, 1f, "Set by the room: changes the thickness of all its walls.");
            if (so.ApplyModifiedProperties()) BuilderSystem.MarkDirty(rooms);
        }

        /// <summary>Sets the rooms' wall thickness as the wall inspector does: one undo step, each room once.</summary>
        internal static void SetRoomThickness(BuilderRoom[] rooms, float thickness)
        {
            rooms = rooms.Distinct().ToArray();
            var so = new SerializedObject(rooms);
            so.FindProperty("thickness").floatValue = thickness;
            if (so.ApplyModifiedProperties()) BuilderSystem.MarkDirty(rooms);
        }

        static string Summary(BuilderWall w)
        {
            var info = BuilderSystem.Describe(w);
            return $"{Units.Length(info.path.Length)} long · {Units.Length(info.Top - info.Bottom)} high · {info.openings.Count} opening(s){(w.closed ? " · closed" : "")}";
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), InspectorUI.Tip(serializedObject.FindProperty(name), label), true);

        void OnSceneGUI()
        {
            var w = (BuilderWall)target;
            if (BuilderRoomEditor.Owner(w) != null) return; // its room shapes it
            if (PlanHandles.Draw(w, w.transform, w.points, w.closed, w.baseOffset, HandleColor, w.closed ? 3 : 2))
                BuilderSystem.Refresh(w);
            if (WallHandles.Draw(w, HandleColor)) BuilderSystem.Refresh(w);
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
        static float Area(BuilderFloor f)
        {
            float a = 0f;
            var p = f.points;
            for (int i = 0; i < p.Count; i++) a += p[i].position.x * p[(i + 1) % p.Count].position.y - p[(i + 1) % p.Count].position.x * p[i].position.y;
            return Mathf.Abs(a) * 0.5f;
        }

        static Material roomPaint;
        static float roomPaintHeight;

        static readonly Color HandleColor = new Color(0.3f, 0.75f, 1f, 1f);

        public override void OnInspectorGUI()
        {
            var f0 = (BuilderFloor)target;
            string summary = targets.Length > 1 ? $"{targets.Length} floors selected" : $"{Area(f0):0.0} m² · {f0.points.Count} corners · {Units.Length(BuilderSystem.FloorThickness(f0))} thick";
            InspectorUI.Header("Floor", summary, targets.Length == 1 ? BuilderSystem.Warnings(f0) : null, "Floor");
            BuilderRoomEditor.Note(f0);
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("Shape", "Drag corners and edge middles in the Scene view. Shift + click an edge middle adds a corner, " +
                                                "click a corner and drag its blue handle to round it (a radius of half the width makes a half circle)."))
            {
                var auto = serializedObject.FindProperty("autoThickness");
                EditorGUILayout.PropertyField(auto, InspectorUI.Tip(auto, "Thickness From Level"));
                using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                    InspectorUI.Length(serializedObject.FindProperty("thickness"), "Thickness", 0.02f, 1f);
                InspectorUI.Length(serializedObject.FindProperty("topOffset"), "Top Offset", -1f, 1f);
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("topMaterial", "Top"), ("bottomMaterial", "Underside"), ("edgeMaterial", "Edges"));
            using (InspectorUI.Section("Stairwells", "Stairs that arrive at this floor cut their own hole, sized for the headroom."))
            {
                var wells = serializedObject.FindProperty("stairwells");
                EditorGUILayout.PropertyField(wells, InspectorUI.Tip(wells, "Cut Stairwells"));
                if (wells.boolValue || wells.hasMultipleDifferentValues)
                {
                    InspectorUI.Length(serializedObject.FindProperty("headroom"), "Headroom", 1.5f, 3f);
                    InspectorUI.Length(serializedObject.FindProperty("stairwellMargin"), "Margin", 0f, 0.5f);
                }
            }
            if (InspectorUI.Advanced("Floor"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("colliderType"), InspectorUI.Tip(serializedObject.FindProperty("colliderType"), "Collider"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("points"), InspectorUI.Tip(serializedObject.FindProperty("points"), "Corners"), true);
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderFloor)t);
            }
            if (GUILayout.Button(new GUIContent("Add Hole (shaft, skylight)", "Adds a hole to the floor: move it, size it and round its corners in the Scene view.")))
                foreach (var t in targets) Selection.activeGameObject = PartOps.AddFloorHole((BuilderFloor)t).gameObject;
            if (GUILayout.Button(new GUIContent("Add Rug", "A rug on this floor: move, turn and size it in the Scene view.")))
                foreach (var t in targets) Selection.activeGameObject = PartOps.AddRug((BuilderFloor)t).gameObject;
            if (GUILayout.Button(new GUIContent("Add Railing Along The Edge", "Adds a railing that runs round this floor's edge.")))
                foreach (var t in targets) Selection.activeGameObject = RailingOps.AlongFloor((BuilderFloor)t).gameObject;
            using (new EditorGUILayout.HorizontalScope())
            {
                roomPaint = (Material)EditorGUILayout.ObjectField(roomPaint, typeof(Material), false);
                roomPaintHeight = Mathf.Max(0f, EditorGUILayout.FloatField(roomPaintHeight, GUILayout.Width(44f)));
                GUILayout.Label(new GUIContent("m", "Up to this height (m). 0: the whole wall."), GUILayout.Width(14f));
                using (new EditorGUI.DisabledScope(roomPaint == null))
                    if (GUILayout.Button(new GUIContent("Paint The Room's Walls", "Every wall face around this floor's room gets the material (zones on the walls).")))
                        foreach (var t in targets)
                        {
                            var f = (BuilderFloor)t;
                            var level = f.GetComponentInParent<BuildingLevel>();
                            if (level == null || RoomOps.PaintRoom(level, RoomOps.PointIn(f), roomPaint, roomPaintHeight) == 0)
                                Debug.LogWarning($"[Basic Builder] '{f.name}' is not inside a room closed by walls on its level.", f);
                        }
            }
            if (GUILayout.Button(new GUIContent("Bake (keep the mesh, remove the settings)", "Keeps the mesh as it is now and removes the Basic Builder settings. Ctrl+Z undoes it; a backup of the building is kept (History)."))) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void OnSceneGUI()
        {
            var f = (BuilderFloor)target;
            if (BuilderRoomEditor.Owner(f) != null) return;
            if (PlanHandles.Draw(f, f.transform, f.points, true, f.topOffset, HandleColor, 3))
                BuilderSystem.Refresh(f);
        }
    }

    [CustomEditor(typeof(BuilderOpening)), CanEditMultipleObjects]
    internal sealed class BuilderOpeningEditor : Editor
    {
        /// <summary>The opening seen from the front (metres): its hole, its trim and its sill.</summary>
        static Vector2[][] Outline(BuilderOpening o)
        {
            float w = o.width, h = o.height;
            var lines = new List<Vector2[]> { Hole(o, 0f) };
            if (o.trim) lines.Add(Hole(o, o.trimWidth));
            if (o.sill && o.kind == OpeningKind.Window)
            {
                float t = o.trim ? o.trimWidth : 0f, x = w * 0.5f + t + o.sillOverhang, y = -t;
                lines.Add(new[] { new Vector2(-x, y), new Vector2(x, y), new Vector2(x, y - o.sillThickness), new Vector2(-x, y - o.sillThickness), new Vector2(-x, y) });
            }
            return InspectorUI.Fit(lines.ToArray());
        }

        static Vector2[] Hole(BuilderOpening o, float grow)
        {
            float w = o.width * 0.5f + grow, h = o.height + grow, b = o.kind == OpeningKind.Door ? 0f : -grow;
            if (o.shape == OpeningShape.Circle)
                return InspectorUI.Arc(0f, o.height * 0.5f, w, o.height * 0.5f + grow, 0f, 360f, 32);
            if (o.shape == OpeningShape.Arch)
            {
                float rise = o.archRise > 1e-4f ? o.archRise : o.width * 0.5f;
                float spring = o.height - rise;
                var arc = InspectorUI.Arc(0f, spring, w, rise + grow, 180f, 0f, 16);
                var l = new List<Vector2> { new Vector2(-w, b) };
                l.AddRange(arc);
                l.Add(new Vector2(w, b));
                if (o.kind != OpeningKind.Door || grow <= 0f) l.Add(new Vector2(-w, b));
                return l.ToArray();
            }
            var r = new List<Vector2> { new Vector2(-w, b), new Vector2(-w, h), new Vector2(w, h), new Vector2(w, b) };
            if (o.kind != OpeningKind.Door || grow <= 0f) r.Add(new Vector2(-w, b));
            return r.ToArray();
        }

        static float sill = 0.9f, spacing = 0.6f;

        public override void OnInspectorGUI()
        {
            var list = targets.Cast<BuilderOpening>().ToList();
            var o0 = list[0];
            var warnings = new List<string>();
            if (list.Any(o => o.Wall == null && o.CutTarget == null))
                warnings.Add("An opening cuts the Basic Builder wall (or the mesh with a Cut Target) it is placed under: make it a child of one.");
            foreach (var ct in list.Select(o => o.CutTarget).Where(c => c != null).Distinct()) warnings.AddRange(BuilderSystem.Warnings(ct));
            foreach (var w in list.Select(o => o.Wall).Where(w => w != null).Distinct())
                warnings.AddRange(BuilderSystem.Warnings(w).Where(m => list.Any(o => m.StartsWith(o.name + ":"))));
            string summary = list.Count > 1 ? $"{list.Count} openings selected"
                : $"{ObjectNames.NicifyVariableName(o0.shape.ToString())} {o0.kind.ToString().ToLowerInvariant()} · {Units.Length(o0.width)} × {Units.Length(o0.height)}" +
                  (o0.Wall != null ? $" · on {o0.Wall.name}" : o0.CutTarget != null ? $" · cuts {o0.CutTarget.name}" : "");
            InspectorUI.Header(ObjectNames.NicifyVariableName(o0.kind.ToString()), summary, warnings, "Opening");

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var kind = serializedObject.FindProperty("kind");
            var shape = serializedObject.FindProperty("shape");
            using (InspectorUI.Section("Shape"))
            {
                InspectorUI.IconEnum(kind, "Kind", InspectorUI.OpeningKinds);
                InspectorUI.IconEnum(shape, "Shape", InspectorUI.OpeningShapes);
                InspectorUI.Length(serializedObject.FindProperty("width"), "Width", 0.2f, 4f);
                InspectorUI.Length(serializedObject.FindProperty("height"), "Height", 0.2f, 4f);
                if (kind.enumValueIndex == (int)OpeningKind.Niche || kind.hasMultipleDifferentValues)
                    InspectorUI.Length(serializedObject.FindProperty("nicheDepth"), "Niche Depth", 0.02f, 0.5f);
                if (list.Count == 1) InspectorUI.Preview(110f, Outline(o0), "front view");
            }
            using (InspectorUI.Section("Surfaces", "Reveals: the hole's inner faces (empty = the wall's Openings material). Trim and sill share one material."))
            {
                InspectorUI.Swatches(serializedObject, ("jambMaterial", "Reveals"), ("trimMaterial", "Trim / Sill"));
                var trim = serializedObject.FindProperty("trim");
                EditorGUILayout.PropertyField(trim, new GUIContent("Trim", "A frame (casing) around the hole on the wall's face."));
                if (trim.boolValue || trim.hasMultipleDifferentValues)
                    using (new EditorGUI.IndentLevelScope())
                    {
                        if (kind.enumValueIndex != (int)OpeningKind.Niche || kind.hasMultipleDifferentValues)
                            EditorGUILayout.PropertyField(serializedObject.FindProperty("trimSides"), new GUIContent("Sides", "Outside is the face the opening faces."));
                        InspectorUI.Length(serializedObject.FindProperty("trimWidth"), "Width", 0.01f, 0.4f);
                        InspectorUI.Length(serializedObject.FindProperty("trimDepth"), "Thickness", 0.005f, 0.15f, "How far it stands out from the wall.");
                    }
                if (kind.enumValueIndex == (int)OpeningKind.Window || kind.hasMultipleDifferentValues)
                {
                    var sillProp = serializedObject.FindProperty("sill");
                    EditorGUILayout.PropertyField(sillProp, new GUIContent("Sill", "A sill under the window on the side it faces, standing out further than the trim."));
                    if (sillProp.boolValue || sillProp.hasMultipleDifferentValues)
                        using (new EditorGUI.IndentLevelScope())
                        {
                            InspectorUI.Length(serializedObject.FindProperty("sillDepth"), "Depth", 0f, 0.2f, "How much further it stands out than the trim.");
                            InspectorUI.Length(serializedObject.FindProperty("sillOverhang"), "Overhang", 0f, 0.2f, "How far it runs past the trim on each side.");
                            InspectorUI.Length(serializedObject.FindProperty("sillThickness"), "Thickness", 0.01f, 0.15f);
                        }
                }
                if (kind.enumValueIndex == (int)OpeningKind.Door && !kind.hasMultipleDifferentValues)
                {
                    // a door's sill is its model's threshold: one setting, edited here or on the model
                    var models = list.Select(o => o.GetComponentInChildren<BuilderOpeningModel>()).Where(m => m != null).ToArray();
                    if (models.Length > 0)
                    {
                        var mso = new SerializedObject(models);
                        InspectorUI.Length(mso.FindProperty("threshold"), "Threshold", 0f, 0.1f, "A sill across the bottom of the door, in its frame's material: the leaf gets as much shorter from below.");
                        if (mso.ApplyModifiedProperties()) BuilderSystem.MarkDirty(models);
                    }
                    else EditorGUILayout.HelpBox("Doors have no sill: a threshold comes with a door model (Add Generated Model).", MessageType.None);
                }
            }
            using (InspectorUI.Section("Placement", "Which face it faces, how high Place Openings puts it, and whether it keeps to its wall."))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("faceBack"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("placeHeight"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("holeOffset"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("snapToWall"));
            }
            // a rectangle has no curve to set
            if ((shape.enumValueIndex != (int)OpeningShape.Rectangle || shape.hasMultipleDifferentValues) && InspectorUI.Advanced("Opening"))
                using (new EditorGUI.IndentLevelScope())
                {
                    if (shape.enumValueIndex == (int)OpeningShape.Arch || shape.hasMultipleDifferentValues)
                        InspectorUI.Length(serializedObject.FindProperty("archRise"), "Arch Rise (0 = half circle)", 0f, 2f);
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("smoothness"));
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty(targets);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Fit To Model", "Sizes the hole to the model under the opening: its Opening Frame if it has one, else the model's outline seen from the front."))) foreach (var o in list) OpeningOps.FitToModel(o);
                using (new EditorGUI.DisabledScope(list.All(o => o.GetComponent<BuilderOpeningModel>() != null)))
                    if (GUILayout.Button(new GUIContent("Add Generated Model", "Adds a window or door model that follows the hole's size and shape (frame, glass and bars, or a leaf)."))) foreach (var o in list) OpeningOps.AddModel(o);
                if (GUILayout.Button(new GUIContent("Flip Side", "The opening faces the wall's other side: its model, outside trim, sill and a niche's recess move across."))) foreach (var o in list) OpeningOps.Flip(o);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(list.Count > 1 ? "Align (by the hole's edges)" : "Height", EditorStyles.boldLabel);
            if (list.Count > 1)
                using (new EditorGUILayout.HorizontalScope())
                {
                    var reference = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<BuilderOpening>() : null;
                    if (GUILayout.Button(new GUIContent("Bottoms", "Line up the selected openings' bottoms with the active one."))) OpeningOps.AlignHeights(list, reference, 0);
                    if (GUILayout.Button(new GUIContent("Middles", "Line up the selected openings' middles with the active one."))) OpeningOps.AlignHeights(list, reference, 1);
                    if (GUILayout.Button(new GUIContent("Tops", "Line up the selected openings' tops with the active one."))) OpeningOps.AlignHeights(list, reference, 2);
                }
            using (new EditorGUI.DisabledScope(list.All(o => o.kind == OpeningKind.Door)))
            using (new EditorGUILayout.HorizontalScope())
            {
                sill = EditorGUILayout.FloatField(new GUIContent("Sill Height (m)", "Height of the hole's bottom above the floor, for every selected window (doors stay on the floor). Press Set to apply."), sill);
                if (GUILayout.Button(new GUIContent("Set", "Apply the value on the left to the selected openings."), GUILayout.Width(50))) OpeningOps.SetSillHeight(list, sill);
            }
            if (list.Count > 1)
            {
                EditorGUILayout.LabelField("Along the Wall", EditorStyles.boldLabel);
                if (list.Count > 2 && GUILayout.Button(new GUIContent("Distribute Evenly", "Spaces the selected openings evenly between the two outermost ones."))) OpeningOps.DistributeEvenly(list);
                using (new EditorGUILayout.HorizontalScope())
                {
                    spacing = EditorGUILayout.FloatField(new GUIContent("Gap (m)", "Gap between the selected openings when spaced evenly."), spacing);
                    if (GUILayout.Button(new GUIContent("Set", "Apply the value on the left to the selected openings."), GUILayout.Width(50))) OpeningOps.SetSpacing(list, spacing);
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

                if (PartHandles.Size(new Vector3(off.x, off.y + o.height * 0.5f, 0f), Vector3.right, o.width, 0.1f, out float w, out var shift))
                {
                    Undo.RecordObjects(new Object[] { o, t }, "Opening Width");
                    o.width = w;
                    t.position += t.rotation * shift;
                    BuilderSystem.MarkDirty(o);
                }
                Vector3 top = new Vector3(off.x, off.y + o.height, 0f);
                EditorGUI.BeginChangeCheck();
                Vector3 nt = Handles.Slider(top, Vector3.up, HandleUtility.GetHandleSize(top) * 0.06f, Handles.CubeHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(o, "Opening Height");
                    float h = Mathf.Max(0.1f, nt.y - off.y);
                    o.height = snap > 0 ? Mathf.Round(h / snap) * snap : h;
                    BuilderSystem.MarkDirty(o);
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
            var h0 = (BuilderFloorHole)target;
            InspectorUI.Header("Floor Hole", targets.Length > 1 ? $"{targets.Length} holes selected" : $"{Units.Length(h0.width)} × {Units.Length(h0.depth)}" + (h0.Floor != null ? $" · in {h0.Floor.name}" : ""),
                null, "Hole");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("width"), InspectorUI.Tip(serializedObject.FindProperty("width"), "Width X (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("depth"), InspectorUI.Tip(serializedObject.FindProperty("depth"), "Depth Z (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("cornerRadius"), InspectorUI.Tip(serializedObject.FindProperty("cornerRadius"), "Corner Radius (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("cornerSegments"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                BuilderSystem.MarkDirty(targets);
            }
            if (targets.Cast<BuilderFloorHole>().Any(h => h.Floor == null))
                EditorGUILayout.HelpBox("A floor hole cuts the Basic Builder floor it is placed under (make it a child of the floor).", MessageType.Warning);
            EditorGUILayout.HelpBox("Move the orange square to place the hole on the grid (Ctrl: freely), turn the object to turn it. Drag a cube to stretch that side (Ctrl: both sides).", MessageType.None);
        }

        void OnSceneGUI()
        {
            var h = (BuilderFloorHole)target;
            var t = h.transform;
            PartHandles.Move(t, false);
            using (new Handles.DrawingScope(new Color(0.3f, 0.75f, 1f, 1f), Matrix4x4.TRS(t.position, t.rotation, Vector3.one)))
            {
                float w = h.width * 0.5f, d = h.depth * 0.5f;
                Handles.DrawAAPolyLine(3f, new Vector3(w, 0, -d), new Vector3(w, 0, d), new Vector3(-w, 0, d), new Vector3(-w, 0, -d), new Vector3(w, 0, -d));
                // one side stretches, the other stays (Ctrl: both)
                foreach (var (axis, isWidth) in new[] { (Vector3.right, true), (Vector3.forward, false) })
                {
                    if (!PartHandles.Size(Vector3.zero, axis, isWidth ? h.width : h.depth, 0.05f, out float size, out var shift)) continue;
                    Undo.RecordObjects(new Object[] { h, t }, "Floor Hole Size");
                    if (isWidth) h.width = size; else h.depth = size;
                    t.position += t.rotation * shift;
                    BuilderSystem.MarkDirty(h);
                }
                Handles.Label(new Vector3(w, 0f, d), $"  {h.width:0.00} x {h.depth:0.00} m", EditorStyles.whiteMiniLabel);
            }
        }
    }

    [CustomEditor(typeof(BuilderRoof)), CanEditMultipleObjects]
    internal sealed class BuilderRoofEditor : Editor
    {
        /// <summary>A section across the roof: a 6 m span with its pitch, overhang and thickness.</summary>
        static Vector2[][] Section(BuilderRoof r)
        {
            const float half = 3f;
            float o = r.overhang, t = Mathf.Max(0.05f, r.thickness), k = Mathf.Tan(Mathf.Clamp(r.pitch, 0f, 80f) * Mathf.Deg2Rad);
            var walls = new[] { new Vector2(-half, -1.2f), new Vector2(-half, 0f), new Vector2(half, 0f), new Vector2(half, -1.2f) };
            Vector2[] top, under;
            switch (r.type)
            {
                case RoofType.Flat:
                    top = new[] { new Vector2(-half - o, t), new Vector2(half + o, t) };
                    under = new[] { new Vector2(-half - o, 0f), new Vector2(half + o, 0f) };
                    break;
                case RoofType.Shed:
                    top = new[] { new Vector2(-half - o, -o * k + t), new Vector2(half + o, (2f * half + o) * k + t) };
                    under = new[] { new Vector2(-half - o, -o * k), new Vector2(half + o, (2f * half + o) * k) };
                    break;
                default:
                    float ridge = half * k;
                    top = new[] { new Vector2(-half - o, -o * k + t), new Vector2(0f, ridge + t), new Vector2(half + o, -o * k + t) };
                    under = new[] { new Vector2(-half - o, -o * k), new Vector2(0f, ridge), new Vector2(half + o, -o * k) };
                    break;
            }
            return InspectorUI.Fit(walls, top, under);
        }

        static readonly Color HandleColor = new Color(0.95f, 0.45f, 0.35f, 1f);

        public override void OnInspectorGUI()
        {
            var r0 = (BuilderRoof)target;
            string summary = targets.Length > 1 ? $"{targets.Length} roofs selected"
                : r0.type == RoofType.Flat ? $"Flat · {Units.Length(r0.thickness)} thick · {Units.Length(r0.overhang)} overhang"
                : $"{r0.type} · {r0.pitch:0}° · {Units.Length(r0.overhang)} overhang";
            InspectorUI.Header("Roof", summary, targets.Length == 1 ? BuilderSystem.Warnings(r0) : null, "Roof");
            BuilderRoomEditor.Note(RoomLayout.RoofOwner(r0), "its outline follows the rooms under it, and its gable walls are as thick as this room's walls (set that on the room).");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var type = serializedObject.FindProperty("type");
            var kind = type.hasMultipleDifferentValues ? (RoofType)(-1) : (RoofType)type.enumValueIndex;
            var wall = serializedObject.FindProperty("wall");
            bool follows = wall.objectReferenceValue != null && !wall.hasMultipleDifferentValues;
            // a room's roof (or lean-to): its outline and gable walls are the room's, its wall thickness the room's
            var rooms = targets.Select(t => RoomLayout.RoofOwner((BuilderRoof)t)).ToArray();
            bool someRoomed = rooms.Any(x => x != null);
            using (InspectorUI.Section("Shape", "A roof that follows a wall takes its outline, top and thickness. Without one, drag the corners and side middles in the Scene view."))
            {
                using (new EditorGUI.DisabledScope(someRoomed))
                    EditorGUILayout.PropertyField(wall, InspectorUI.Tip(wall, "Follows Wall"));
                InspectorUI.IconEnum(type, "Type", InspectorUI.RoofTypes);
                if (kind != RoofType.Flat) InspectorUI.Angle(serializedObject.FindProperty("pitch"), "Pitch", 5f, 70f);
                InspectorUI.Length(serializedObject.FindProperty("overhang"), "Overhang", 0f, 1.5f);
                InspectorUI.Length(serializedObject.FindProperty("thickness"), "Thickness", 0.03f, 0.6f);
                if (kind == RoofType.Gable || kind == RoofType.Shed || (int)kind < 0)
                {
                    if (kind == RoofType.Shed || targets.Length > 1 || RoofOps.IsRectangle(r0)) // an L or T has its ridges along its wings
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("turn"), new GUIContent(kind == RoofType.Shed ? "Slope The Other Way" : "Ridge Across"));
                    var fill = serializedObject.FindProperty("fillGables");
                    EditorGUILayout.PropertyField(fill, InspectorUI.Tip(fill, "Gable Walls"));
                }
                // a room's roof: its gable walls are as thick as the walls of the room it is on (the oldest of the rooms under it),
                // shown, not set here (set the room's thickness)
                if (kind != RoofType.Flat && !follows)
                    using (new EditorGUI.DisabledScope(someRoomed))
                        InspectorUI.Length(serializedObject.FindProperty("gableThickness"), someRoomed ? "Wall Thickness (room)" : "Wall Thickness", 0.05f, 1f);
                if (kind != RoofType.Flat)
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("ceiling"));
                    var gutters = serializedObject.FindProperty("gutters");
                    EditorGUILayout.PropertyField(gutters);
                    if (gutters.boolValue)
                        using (new EditorGUI.IndentLevelScope()) EditorGUILayout.PropertyField(serializedObject.FindProperty("downpipes"));
                    if (kind != RoofType.Shed) EditorGUILayout.PropertyField(serializedObject.FindProperty("ridgeTiles"));
                }
                if (kind == RoofType.Flat || (int)kind < 0) InspectorUI.Length(serializedObject.FindProperty("parapet"), "Parapet", 0f, 1.5f);
                if (targets.Length == 1 && (int)kind >= 0) InspectorUI.Preview(90f, Section(r0), "cross-section");
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("roofMaterial", "Roof"), ("undersideMaterial", "Underside"), ("edgeMaterial", "Eaves"), ("gableMaterial", "Gables"), ("gutterMaterial", "Gutters"));
            if (InspectorUI.Advanced("Roof"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("generateCollider"), InspectorUI.Tip(serializedObject.FindProperty("generateCollider"), "Collider"));
                    using (new EditorGUI.DisabledScope(follows))
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("points"), InspectorUI.Tip(serializedObject.FindProperty("points"), "Corners"), true);
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderRoof)t);
            }
            if (targets.Length == 1)
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Add Roof Window", "A window in the largest slope: move it where you want it. Or right click the roof in the Scene view.")))
                        Selection.activeGameObject = RoofOps.AddWindow(r0).gameObject;
                    if (GUILayout.Button(new GUIContent("Add Solar Panels", "Solar panels on the largest slope: move them where you want them.")))
                        Selection.activeGameObject = RoofOps.AddSolar(r0, SolarKind.Panels).gameObject;
                    if (GUILayout.Button(new GUIContent("Add Water Heater", "A solar water heater, collectors and a tank, on the largest slope.")))
                        Selection.activeGameObject = RoofOps.AddSolar(r0, SolarKind.WaterHeater).gameObject;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Add Chimney", "A chimney on the largest slope: move it where you want it. Or right click the roof in the Scene view.")))
                        Selection.activeGameObject = RoofOps.AddChimney(r0).gameObject;
                }
            if (targets.Cast<BuilderRoof>().Any(r => r.wall == null) &&
                GUILayout.Button(new GUIContent("Follow The Wall Under It", "Ties the roof to the closed wall it sits on: move, reshape or thicken the wall and the roof goes along.")))
                foreach (BuilderRoof r in targets)
                {
                    var under = r.wall == null ? RoofOps.WallUnder(r) : null;
                    if (under == null) { if (r.wall == null) Debug.LogWarning("[Basic Builder] No closed wall under this roof.", r); continue; }
                    Undo.RecordObjects(new Object[] { r, r.transform }, "Follow Wall");
                    r.wall = under;
                    BuilderSystem.Refresh(r);
                }
            if (targets.Cast<BuilderRoof>().Any(r => r.wall == null && !RoofOps.CanSlope(r)) &&
                GUILayout.Button(new GUIContent("Make The Outline A Rectangle", "Sloped roofs need square corners: moves the corners onto the outline's bounding rectangle.")))
                foreach (var t in targets) RoofOps.MakeRectangle((BuilderRoof)t);
            EditorGUILayout.HelpBox(follows ? "The roof is on its wall: change the wall, or clear Follows Wall to move and reshape the roof by hand."
                : "The origin is on top of the walls. A sloped roof over a rectangle keeps it: drag a corner (the opposite one stays) or a side's middle. " +
                  "Gable and hip roofs take any outline with square corners (L, T...), flat roofs any outline.", MessageType.None);
            if (GUILayout.Button(new GUIContent("Bake (keep the mesh, remove the settings)", "Keeps the mesh as it is now and removes the Basic Builder settings. Ctrl+Z undoes it; a backup of the building is kept (History)."))) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void OnSceneGUI()
        {
            var r = (BuilderRoof)target;
            if (r.wall != null || BuilderRoomEditor.Owner(r) != null) return; // its outline is the wall's, or its rooms'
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
            var m0 = (BuilderOpeningModel)target;
            InspectorUI.Header(ObjectNames.NicifyVariableName(m0.style.ToString()) + " Model",
                targets.Length > 1 ? $"{targets.Length} models selected" : m0.style == OpeningModelStyle.Door ? "A leaf in a frame, following the opening" : $"{m0.columns} × {m0.rows} panes, following the opening", null, "Model");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var style = serializedObject.FindProperty("style");
            using (InspectorUI.Section("Model", "The model follows the opening's size and shape (panes and bars on rectangular openings)."))
            {
                EditorGUILayout.PropertyField(style);
                InspectorUI.Length(serializedObject.FindProperty("frameWidth"), "Frame Width", 0.02f, 0.2f);
                InspectorUI.Length(serializedObject.FindProperty("frameDepth"), "Frame Depth", 0.02f, 0.3f);
                InspectorUI.Length(serializedObject.FindProperty("depthOffset"), "Depth Offset", -0.3f, 0.3f, "From the wall's middle; + moves it towards the opening's front.");
                if (style.enumValueIndex != (int)OpeningModelStyle.Door || style.hasMultipleDifferentValues)
                {
                    EditorGUILayout.IntSlider(serializedObject.FindProperty("columns"), 1, 8, InspectorUI.Tip(serializedObject.FindProperty("columns"), "Panes Across"));
                    EditorGUILayout.IntSlider(serializedObject.FindProperty("rows"), 1, 8, InspectorUI.Tip(serializedObject.FindProperty("rows"), "Panes Up"));
                    InspectorUI.Length(serializedObject.FindProperty("barWidth"), "Bar Width", 0.01f, 0.1f);
                    InspectorUI.Length(serializedObject.FindProperty("glassThickness"), "Glass", 0.002f, 0.04f);
                }
                if (style.enumValueIndex == (int)OpeningModelStyle.Door || style.hasMultipleDifferentValues)
                {
                    InspectorUI.Length(serializedObject.FindProperty("leafThickness"), "Leaf Thickness", 0.02f, 0.1f);
                    var design = serializedObject.FindProperty("leafDesign");
                    EditorGUILayout.PropertyField(design, InspectorUI.Tip(design, "Leaf Design"));
                    if (design.enumValueIndex == (int)LeafDesign.Panels || design.hasMultipleDifferentValues)
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("leafPanels"), InspectorUI.Tip(serializedObject.FindProperty("leafPanels"), "Panels"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("handle"));
                }
                if (style.enumValueIndex != (int)OpeningModelStyle.Window || style.hasMultipleDifferentValues)
                    InspectorUI.Length(serializedObject.FindProperty("threshold"), "Threshold", 0f, 0.1f, "Raises the bottom of the door: the leaf gets as much shorter from below.");
                if (style.enumValueIndex == (int)OpeningModelStyle.Window || style.hasMultipleDifferentValues)
                {
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("sashAngle"), InspectorUI.Tip(serializedObject.FindProperty("sashAngle"), "Open Sash"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("shutters"));
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("flowerBox"));
                }
            }
            if (style.enumValueIndex == (int)OpeningModelStyle.Door && !style.hasMultipleDifferentValues)
                using (InspectorUI.Section("Door", "Openable: the leaf swings on its hinges in Play mode. The Door component below opens it: " +
                    "call Open(), Close() or Toggle(), or turn on Open When Near. The Scene view shows how it swings."))
                {
                    var openable = serializedObject.FindProperty("openable");
                    EditorGUILayout.PropertyField(openable, InspectorUI.Tip(openable, "Openable"));
                    if (openable.boolValue || openable.hasMultipleDifferentValues)
                    {
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("leaves"), InspectorUI.Tip(serializedObject.FindProperty("leaves"), "Leaves"));
                        EditorGUILayout.PropertyField(serializedObject.FindProperty("swingsToFront"), InspectorUI.Tip(serializedObject.FindProperty("swingsToFront"), "Swings To The Front"));
                        InspectorUI.Angle(serializedObject.FindProperty("openAngle"), "Open Angle", 10f, 180f);
                    }
                }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("frameMaterial", "Frame"), ("glassMaterial", "Glass"), ("leafMaterial", "Leaf"), ("handleMaterial", "Handle"), ("shutterMaterial", "Shutters"));
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderOpeningModel)t);
            }
        }

        void OnSceneGUI() => DoorSwing.Draw(((BuilderOpeningModel)target).GetComponent<BuilderDoor>());
    }

    /// <summary>A door's swing in the Scene view: an arc from each closed leaf to where it stops when open.</summary>
    internal static class DoorSwing
    {
        public static void Draw(BuilderDoor door)
        {
            if (door == null || door.leaves == null) return;
            for (int i = 0; i < door.leaves.Length; i++)
            {
                var leaf = door.leaves[i];
                var mf = leaf != null ? leaf.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                float reach = Mathf.Abs(b.center.x) + b.extents.x;
                Transform parent = leaf.parent;
                Vector3 up = parent.up, hinge = parent.TransformPoint(leaf.localPosition);
                Vector3 closedDir = parent.TransformDirection(new Vector3(Mathf.Sign(b.center.x), 0f, 0f)).normalized;
                float angle = (i < door.directions.Length ? door.directions[i] : 1f) * door.openAngle;
                float r = reach * parent.lossyScale.x;
                Handles.color = new Color(0.3f, 0.85f, 0.45f, 0.12f);
                Handles.DrawSolidArc(hinge, up, closedDir, angle, r);
                Handles.color = new Color(0.3f, 0.85f, 0.45f, 1f);
                Handles.DrawWireArc(hinge, up, closedDir, angle, r, 2f);
                Handles.DrawAAPolyLine(3f, hinge, hinge + Quaternion.AngleAxis(angle, up) * closedDir * r);
            }
        }
    }
}
