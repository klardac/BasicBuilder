using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A button of the Quick Actions bar: what it says, its icon and what it does.</summary>
    internal struct QuickAction
    {
        public string label, icon, tip;
        public Action run;
        public bool enabled;

        public QuickAction(string label, string icon, string tip, Action run, bool enabled = true)
        {
            this.label = label; this.icon = icon; this.tip = tip; this.run = run; this.enabled = enabled;
        }
    }

    /// <summary>
    /// Quick Actions (Scene view, right middle): a few buttons for what is selected, a wall's, a floor's, an opening's, stairs',
    /// a column's, a roof's... Several parts of one kind share the bar; parts of different kinds get what they have in common.
    /// Settings > Quick Actions turns it off.
    /// </summary>
    [Overlay(typeof(SceneView), Id, "Basic Builder Actions", true, defaultDockZone = DockZone.RightColumn)]
    internal sealed class QuickActionsOverlay : IMGUIOverlay
    {
        public const string Id = "basic-builder-actions";
        static GUIStyle button, title;
        static int picker = -1;
        static Action<Material> picked;

        public override void OnCreated()
        {
            Selection.selectionChanged += Show;
            BuilderSettings.Changed += Show;
            Show();
        }

        public override void OnWillBeDestroyed()
        {
            Selection.selectionChanged -= Show;
            BuilderSettings.Changed -= Show;
        }

        void Show() => displayed = BuilderSettings.instance.quickActions && QuickActions.For(Selection.gameObjects).Count > 0;

        public override void OnGUI()
        {
            var sel = Selection.gameObjects;
            var actions = QuickActions.For(sel);
            button ??= new GUIStyle(EditorStyles.miniButton) { fixedHeight = 46f, fixedWidth = 86f, imagePosition = ImagePosition.ImageAbove, fontSize = 10, wordWrap = true };
            title ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
            // a material picked for an action that asked for one
            var e = Event.current;
            if (e.type == EventType.ExecuteCommand && e.commandName == "ObjectSelectorClosed" && EditorGUIUtility.GetObjectPickerControlID() == picker)
            {
                var m = EditorGUIUtility.GetObjectPickerObject() as Material;
                picker = -1;
                if (m != null) picked?.Invoke(m);
                picked = null;
            }
            if (actions.Count == 0) { GUILayout.Label("Select a Basic Builder part.", EditorStyles.miniLabel); return; }
            GUILayout.Label(QuickActions.Title(sel), title);
            for (int i = 0; i < actions.Count; i += 3)
                using (new GUILayout.HorizontalScope())
                    for (int k = i; k < Mathf.Min(i + 3, actions.Count); k++)
                    {
                        var a = actions[k];
                        var tex = ToolIcons.Get(a.icon);
                        using (new EditorGUI.DisabledScope(!a.enabled))
                            if (GUILayout.Button(new GUIContent(a.label, tex, a.tip), button)) a.run();
                    }
            QuickActions.DrawSettings(sel);
        }

        /// <summary>Asks for a material, then does something with it.</summary>
        internal static void PickMaterial(Action<Material> then)
        {
            picker = GUIUtility.GetControlID(FocusType.Passive) + 7919;
            picked = then;
            EditorGUIUtility.ShowObjectPicker<Material>(null, false, "", picker);
        }
    }

    /// <summary>The Quick Actions of a selection.</summary>
    internal static class QuickActions
    {
        /// <summary>
        /// The main settings of each kind of part, shown under the buttons: its field, its label, and the switch that
        /// makes it unused when on (Height From Level makes Height unused).
        /// </summary>
        internal static readonly (Type type, Func<Component, bool> when, (string field, string label, string offWhen)[] fields)[] Settings =
        {
            (typeof(BuilderWall), null, new[] { ("thickness", "Thickness", null), ("autoHeight", "Height From Level", null), ("height", "Height", "autoHeight") }),
            (typeof(BuilderFloor), null, new[] { ("autoThickness", "Thickness From Level", null), ("thickness", "Thickness", "autoThickness"), ("topOffset", "Top Offset", null) }),
            (typeof(BuilderOpening), null, new[] { ("width", "Width", null), ("height", "Height", null), ("trim", "Trim", (string)null) }),
            (typeof(BuilderOpeningModel), c => c.GetComponent<BuilderOpening>() is BuilderOpening o && o.kind == OpeningKind.Door, new[] { ("threshold", "Threshold", (string)null) }),
            (typeof(BuilderRailing), null, new[] { ("infill", "Infill", null), ("height", "Height", null), ("postSpacing", "Post Spacing", (string)null) }),
            (typeof(BuilderStairs), null, new[] { ("style", "Style", null), ("width", "Width", null), ("going", "Going", (string)null) }),
            (typeof(BuilderSpiralStairs), null, new[] { ("radius", "Radius", null), ("turn", "Turn", null), ("clockwise", "Clockwise", (string)null) }),
            (typeof(BuilderColumn), null, new[] { ("section", "Section", null), ("width", "Width", null), ("autoHeight", "Height From Level", null), ("height", "Height", "autoHeight") }),
            (typeof(BuilderRoof), null, new[] { ("type", "Type", null), ("pitch", "Pitch", null), ("overhang", "Overhang", (string)null) }),
            (typeof(BuilderRoom), null, new[] { ("width", "Width", null), ("depth", "Depth", null), ("thickness", "Wall Thickness", null), ("roof", "Roof", (string)null) }),
            (typeof(BuilderRug), null, new[] { ("width", "Width", null), ("depth", "Depth", (string)null) }),
        };

        /// <summary>The main settings the selected parts share, editable together (under the Quick Actions buttons).</summary>
        public static void DrawSettings(GameObject[] sel)
        {
            bool first = true;
            float label = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 118f;
            foreach (var (type, when, fields) in Settings)
            {
                var parts = sel.Select(g => g.GetComponent(type)).Where(c => c != null && (when == null || when(c))).ToArray();
                if (parts.Length == 0 || parts.Length != sel.Length) continue;
                if (first) { EditorGUILayout.Space(4f); GUILayout.Label("Settings", EditorStyles.miniBoldLabel); first = false; }
                var so = new SerializedObject(parts);
                EditorGUI.BeginChangeCheck();
                foreach (var (field, text, offWhen) in fields)
                {
                    var p = so.FindProperty(field);
                    if (p == null) continue;
                    var off = offWhen != null ? so.FindProperty(offWhen) : null;
                    using (new EditorGUI.DisabledScope(off != null && off.boolValue && !off.hasMultipleDifferentValues))
                        EditorGUILayout.PropertyField(p, new GUIContent(text, p.tooltip), GUILayout.Width(262f));
                }
                if (EditorGUI.EndChangeCheck())
                {
                    so.ApplyModifiedProperties();
                    foreach (var c in parts) BuilderSystem.Refresh(c, true);
                    BuilderSystem.MarkDirty(parts);
                }
            }
            EditorGUIUtility.labelWidth = label;
        }

        static T[] All<T>(GameObject[] sel) where T : Component => sel.Select(g => g.GetComponent<T>()).Where(c => c != null).ToArray();

        /// <summary>What the bar's title says: "Wall Selected", "3 Walls Selected"...</summary>
        public static string Title(GameObject[] sel)
        {
            string kind = Kind(sel);
            return sel.Length == 1 ? kind + " Selected" : $"{sel.Length} {(kind == "Parts" ? "Parts" : kind + "s")} Selected";
        }

        static string Kind(GameObject[] sel)
        {
            var kinds = sel.Select(KindOf).Distinct().ToList();
            return kinds.Count == 1 && kinds[0] != null ? kinds[0] : "Parts";
        }

        static string KindOf(GameObject g) =>
            g.GetComponent<BuilderWall>() ? "Wall" : g.GetComponent<BuilderFloor>() ? "Floor" : g.GetComponent<BuilderOpening>() ? "Opening" :
            g.GetComponent<BuilderStairs>() ? "Stairs" : g.GetComponent<BuilderColumn>() ? "Column" : g.GetComponent<BuilderRoof>() ? "Roof" :
            g.GetComponent<BuilderRoom>() ? "Room" : g.GetComponent<BuilderHouse>() ? "House" : g.GetComponent<BuilderRailing>() ? "Railing" :
            g.GetComponent<BuilderRug>() ? "Rug" : g.GetComponent<Building>() ? "Building" : null;

        static void Each<T>(T[] parts, string undo, Action<T> act) where T : Component
        {
            Undo.RecordObjects(parts, undo);
            foreach (var p in parts) { act(p); BuilderSystem.Refresh(p, true); }
            BuilderSystem.MarkDirty(parts);
        }

        static void Menu<TEnum, T>(T[] parts, string undo, Func<T, TEnum> now, Action<T, TEnum> set) where T : Component where TEnum : Enum
        {
            var m = new GenericMenu();
            foreach (TEnum v in Enum.GetValues(typeof(TEnum)))
            {
                var value = v;
                m.AddItem(new GUIContent(ObjectNames.NicifyVariableName(v.ToString())), parts.All(p => now(p).Equals(v)), () => Each(parts, undo, p => set(p, value)));
            }
            m.ShowAsContext();
        }

        static void Select(IEnumerable<Component> made)
        {
            var objs = made.Where(c => c != null).Select(c => (UnityEngine.Object)c.gameObject).ToArray();
            if (objs.Length > 0) Selection.objects = objs;
        }

        static QuickAction BakeAction(GameObject[] sel) => new QuickAction("Bake", "bake", "Keep the meshes, remove the settings (Ctrl+Z undoes it).", () => BakeOps.BakeWithConfirm(sel));

        public static List<QuickAction> For(GameObject[] sel)
        {
            var list = new List<QuickAction>();
            if (sel == null || sel.Length == 0) return list;
            switch (Kind(sel))
            {
                case "Wall":
                {
                    var w = All<BuilderWall>(sel);
                    list.Add(new QuickAction("Add Opening", "add opening", "Click on the wall to add windows, doors and niches.", PlaceOpeningsTool.Activate));
                    list.Add(new QuickAction("Add Moulding", "moulding", "A skirting on both faces.", () => Select(w.Select(x => (Component)MouldingOps.Add(x, MouldingPreset.Skirting, MouldingSides.Both)).ToList())));
                    list.Add(new QuickAction("Add Floor", "add floor", "A floor under a closed wall.", () => Select(w.Where(x => x.closed).Select(x => (Component)PartOps.FloorFromWall(x)).ToList()), w.Any(x => x.closed && x.points.Count >= 3)));
                    list.Add(new QuickAction("Materials", "materials", "The library's materials: drag one onto a face.", LibraryWindow.Open));
                    list.Add(new QuickAction("Reverse", "reverse", "Run the wall the other way: front and back swap.", () => { foreach (var x in w) PartOps.Reverse(x); }));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "Floor":
                {
                    var f = All<BuilderFloor>(sel);
                    list.Add(new QuickAction("Add Hole", "hole", "A hole in the floor's middle: move and size it.", () => Select(f.Select(x => (Component)PartOps.AddFloorHole(x)).ToList())));
                    list.Add(new QuickAction("Add Railing", "railing", "A railing along the floor's edge.", () => Select(f.Select(x => (Component)RailingOps.AlongFloor(x)).ToList())));
                    list.Add(new QuickAction("Paint Room", "paint", "Paint the walls round this floor with a material.", () => QuickActionsOverlay.PickMaterial(m =>
                    {
                        foreach (var x in f)
                        {
                            var level = x.GetComponentInParent<BuildingLevel>();
                            if (level != null) RoomOps.PaintRoom(level, RoomOps.PointIn(x), m);
                        }
                    }), f.Any(x => x.GetComponentInParent<BuildingLevel>() != null)));
                    list.Add(new QuickAction("Add Rug", "rug", "A rug in the floor's middle.", () => Select(f.Select(x => (Component)PartOps.AddRug(x)).ToList())));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "Opening":
                {
                    var o = All<BuilderOpening>(sel);
                    list.Add(new QuickAction("Flip Side", "reverse", "Face the wall's other side.", () => { foreach (var x in o) OpeningOps.Flip(x); }));
                    list.Add(new QuickAction("Fit To Model", "fit", "Size the hole to the model on it.", () => { foreach (var x in o) OpeningOps.FitToModel(x); }));
                    list.Add(new QuickAction("Add Model", "model", "A generated window or door frame in the hole.", () => Select(o.Select(x => (Component)OpeningOps.AddModel(x)).ToList()), o.Any(x => x.GetComponent<BuilderOpeningModel>() == null)));
                    list.Add(new QuickAction("Add Array", "array", "Copies along the wall.", () => { foreach (var x in o) ArrayOps.Add(x.gameObject); }));
                    break;
                }
                case "Stairs":
                {
                    var s = All<BuilderStairs>(sel);
                    list.Add(new QuickAction("Railing Left", "railing", "A railing on the left, walking up.", () => Select(s.Select(x => (Component)RailingOps.ForStairs(x, RailingSide.Left)).ToList())));
                    list.Add(new QuickAction("Railing Right", "railing", "A railing on the right, walking up.", () => Select(s.Select(x => (Component)RailingOps.ForStairs(x, RailingSide.Right)).ToList())));
                    list.Add(new QuickAction("Railing Both", "railing", "Railings on both sides.", () => Select(s.SelectMany(x => new Component[] { RailingOps.ForStairs(x, RailingSide.Left), RailingOps.ForStairs(x, RailingSide.Right) }).ToList())));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "Column":
                {
                    var c = All<BuilderColumn>(sel);
                    list.Add(new QuickAction("Profile Preset", "profile", "Plain, classical, pillar...: its base, rings and capital.", () =>
                    {
                        var m = new GenericMenu();
                        foreach (ColumnPreset p in Enum.GetValues(typeof(ColumnPreset)))
                        {
                            var preset = p;
                            m.AddItem(new GUIContent(ObjectNames.NicifyVariableName(p.ToString())), false, () => { foreach (var x in c) ColumnOps.ApplyPreset(x, preset); });
                        }
                        m.ShowAsContext();
                    }));
                    list.Add(new QuickAction("Change Section", "section", "Square, round or polygon.", () => Menu<ColumnSection, BuilderColumn>(c, "Column Section", x => x.section, (x, v) => x.section = v)));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "Roof":
                {
                    var r = All<BuilderRoof>(sel);
                    list.Add(new QuickAction("Change Type", "roof", "Flat, shed, gable or hip.", () => Menu<RoofType, BuilderRoof>(r, "Roof Type", x => x.type, (x, v) => x.type = v)));
                    list.Add(new QuickAction("Adjust Pitch", "pitch", "The slope, in degrees.", () =>
                    {
                        var m = new GenericMenu();
                        foreach (float p in new[] { 15f, 20f, 25f, 30f, 35f, 40f, 45f, 55f })
                        {
                            float pitch = p;
                            m.AddItem(new GUIContent(p + "°"), r.All(x => Mathf.Approximately(x.pitch, p)), () => Each(r, "Roof Pitch", x => x.pitch = pitch));
                        }
                        m.ShowAsContext();
                    }, r.Any(x => x.type != RoofType.Flat)));
                    list.Add(new QuickAction("Roof Window", "roof window", "A window on the largest slope.", () => Select(r.Select(x => (Component)RoofOps.AddWindow(x)).ToList()), r.Any(x => x.type != RoofType.Flat)));
                    list.Add(new QuickAction("Chimney", "chimney", "A chimney: move it where you want it.", () => Select(r.Select(x => (Component)RoofOps.AddChimney(x)).ToList())));
                    list.Add(new QuickAction("Solar Panels", "solar", "Panels on the roof.", () => Select(r.Select(x => (Component)RoofOps.AddSolar(x, SolarKind.Panels)).ToList())));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "Room":
                {
                    var rm = All<BuilderRoom>(sel);
                    list.Add(new QuickAction(rm.All(x => x.roof) ? "No Roof" : "Add Roof", "roof", "A roof over the room (touching rooms share one).", () =>
                    {
                        bool on = !rm.All(x => x.roof);
                        Undo.RecordObjects(rm, "Room Roof");
                        foreach (var x in rm) x.roof = on;
                        BuilderSystem.MarkDirty(rm);
                    }));
                    list.Add(new QuickAction("Room Above", "room above", "The same room on the level above (a new level if there is none); a roof goes up to it.",
                        () => Select(rm.Select(x => (Component)RoomLayout.AddAbove(x)).ToList()), rm.All(x => x.GetComponentInParent<Building>() != null)));
                    list.Add(new QuickAction("Add Opening", "add opening", "Click on the room's walls to add windows and doors.", PlaceOpeningsTool.Activate));
                    list.Add(new QuickAction("Mirror", "mirror", "Mirror or mirror-copy the room.", MirrorArrayTool.Activate));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "House":
                {
                    var h = All<BuilderHouse>(sel);
                    list.Add(new QuickAction("Front", "front", "The side the front door is on: the house is built again.", () => Menu<HouseSide, BuilderHouse>(h, "House Front", x => x.front, (x, v) =>
                    {
                        x.front = v;
                        if (!HouseOps.Build(x)) HouseOps.ShowProblem();
                    })));
                    list.Add(new QuickAction("Build Again", "refresh", "Build the house again from its settings.", () => { foreach (var x in h) if (!HouseOps.Build(x)) HouseOps.ShowProblem(); }));
                    list.Add(BakeAction(sel));
                    break;
                }
                case "Railing":
                case "Rug":
                case "Building":
                case "Parts":
                    if (sel.Any(g => g.GetComponent<BuildingData>() != null)) // M7.6b: a 3.0 building
                    {
                        list.Add(new QuickAction("Bake", "bake", "Keep the meshes, remove the plan (Ctrl+Z undoes it).", () => { var plans = new List<BuildingData>(); foreach (var g in sel) if (g.TryGetComponent(out BuildingData d)) plans.Add(d); PlanBake.Bake(plans, BakeMode.Copy); }));
                        break;
                    }
                    if (sel.Any(g => g.GetComponentInChildren<MonoBehaviour>() is MonoBehaviour c && c.GetType().Namespace == "BasicBuilder"))
                    {
                        list.Add(new QuickAction("Mirror", "mirror", "Mirror or mirror-copy the selection.", MirrorArrayTool.Activate));
                        list.Add(new QuickAction("Add Array", "array", "Copies in a line, a path or a grid.", () => ArrayOps.Add(sel[0]), sel.Length == 1));
                        list.Add(BakeAction(sel));
                    }
                    break;
            }
            return list;
        }
    }
}
