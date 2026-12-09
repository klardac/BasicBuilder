using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Column inspector and Scene view handles: drag a ring (the base and capital mouldings) up, down, in and out,
    /// click a dot between two rings to add one, Delete removes the selected ring. The arrows change the
    /// height (the shaft stretches, base and capital keep their size) and the width / depth.
    /// </summary>
    [CustomEditor(typeof(BuilderColumn)), CanEditMultipleObjects]
    internal sealed class BuilderColumnEditor : Editor
    {
        static readonly Color RingColor = new Color(1f, 0.6f, 0.15f, 1f);
        static readonly Color SizeColor = new Color(0.3f, 0.9f, 0.4f, 1f);
        const float RingSnap = 0.01f;

        static int selectedOwner;
        static int selectedRing = -1;
        static ColumnPreset preset = ColumnPreset.Classical;

        static int Selected(Object owner) => owner != null && selectedOwner == owner.GetInstanceID() ? selectedRing : -1;

        static void Select(Object owner, int ring)
        {
            selectedOwner = owner != null ? owner.GetInstanceID() : 0;
            selectedRing = ring;
        }

        /// <summary>The column's outline from the side: the shaft (with its taper) and every ring standing out or cut in.</summary>
        static Vector2[][] Profile(BuilderColumn c)
        {
            float h = Mathf.Max(0.1f, BuilderSystem.ColumnHeight(c)), r = Mathf.Max(0.02f, c.width * 0.5f);
            float Shaft(float y) => r - c.taper * 0.5f * (y / h);
            var pts = new List<(float y, float x)> { (0f, Shaft(0f)), (h, Shaft(h)) };
            foreach (var ring in c.rings)
            {
                float y = ring.anchor == RingAnchor.Top ? h - ring.height : ring.height;
                pts.Add((Mathf.Clamp(y, 0f, h), Shaft(y) + ring.offset));
            }
            pts.Sort((a, b) => a.y.CompareTo(b.y));
            var right = pts.Select(p => new Vector2(p.x, p.y)).ToList();
            right.Insert(0, new Vector2(0f, 0f));
            right.Add(new Vector2(0f, h));
            var left = right.Select(p => new Vector2(-p.x, p.y)).ToArray();
            return InspectorUI.Fit(right.ToArray(), left);
        }

        public override void OnInspectorGUI()
        {
            var c0 = (BuilderColumn)target;
            InspectorUI.Header("Column", targets.Length > 1 ? $"{targets.Length} columns selected"
                : $"{(c0.section == ColumnSection.Rectangle ? "Square" : c0.section.ToString())} · {Units.Length(BuilderSystem.ColumnHeight(c0))} high · {c0.rings.Count} rings", null, "Column");
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            var section = serializedObject.FindProperty("section");
            var kind = section.hasMultipleDifferentValues ? (ColumnSection)(-1) : (ColumnSection)section.enumValueIndex;
            using (InspectorUI.Section("Shape", "Drag the ring dots in the Scene view to shape the base and the capital; click a dot between rings to add one."))
            {
                InspectorUI.IconEnum(section, "Section", InspectorUI.ColumnSections);
                InspectorUI.Length(serializedObject.FindProperty("width"), kind == ColumnSection.Rectangle ? "Width X" : "Diameter", 0.05f, 2f);
                if (kind == ColumnSection.Rectangle)
                {
                    InspectorUI.Length(serializedObject.FindProperty("depth"), "Depth Z", 0.05f, 2f);
                    InspectorUI.Length(serializedObject.FindProperty("cornerRadius"), "Corner Radius", 0f, 0.5f);
                }
                else if (kind == ColumnSection.Polygon) EditorGUILayout.IntSlider(serializedObject.FindProperty("sides"), 3, 16, InspectorUI.Tip(serializedObject.FindProperty("sides"), "Sides"));
                var auto = serializedObject.FindProperty("autoHeight");
                EditorGUILayout.PropertyField(auto, InspectorUI.Tip(auto, "Height From Level"));
                using (new EditorGUI.DisabledScope(auto.boolValue && !auto.hasMultipleDifferentValues))
                    InspectorUI.Length(serializedObject.FindProperty("height"), "Height", 0.3f, 10f);
                InspectorUI.Length(serializedObject.FindProperty("taper"), "Taper", 0f, 0.3f);
                InspectorUI.Length(serializedObject.FindProperty("entasis"), "Entasis", 0f, 0.1f);
                if (targets.Length == 1) InspectorUI.Preview(140f, Profile(c0), "profile");
            }
            using (InspectorUI.Section("Surfaces"))
                InspectorUI.Swatches(serializedObject, ("material", "Shaft"), ("trimMaterial", "Base / Capital"), ("capMaterial", "Top / Bottom"));
            if (InspectorUI.Advanced("Column"))
                using (new EditorGUI.IndentLevelScope())
                {
                    if (kind == ColumnSection.Rectangle) Prop("cornerSegments", "Corner Segments");
                    else if (kind == ColumnSection.Round) Prop("sides", "Segments Around");
                    Prop("shaftSegments", "Bands");
                    Prop("capBottom", "Close Bottom");
                    Prop("generateCollider", "Collider");
                    Prop("rings", "Rings");
                }
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) BuilderSystem.Refresh((BuilderColumn)t);
            }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                preset = (ColumnPreset)EditorGUILayout.EnumPopup(new GUIContent("Profile Preset", "A ready base and capital: pick one, then Apply. It replaces the rings."), preset);
                if (GUILayout.Button(new GUIContent("Apply", "Apply the chosen preset to the selected parts."), GUILayout.Width(60)))
                    foreach (var t in targets) ColumnOps.ApplyPreset((BuilderColumn)t, preset);
            }

            if (targets.Length == 1)
            {
                var c = (BuilderColumn)target;
                SelectedRingGUI(c);
                var pr = ColumnMesher.BuildProfile(BuilderSystem.Describe(c));
                EditorGUILayout.HelpBox(
                    $"Height {pr.height:0.00} m: base {pr.shaftBottom:0.00} m, shaft {pr.shaftTop - pr.shaftBottom:0.00} m, capital {pr.height - pr.shaftTop:0.00} m.\n" +
                    "Drag the orange rings in the Scene view (up / down and in / out). Click a dot between two rings to add a ring, " +
                    "Delete removes the selected one. Base rings keep their height above the bottom, capital rings their distance below the top: " +
                    "the shaft stretches. Hold Ctrl to move without snapping.", MessageType.None);
                if (pr.squeeze < 0.999f)
                    EditorGUILayout.HelpBox($"The base and capital are taller than the column: they are squeezed to {pr.squeeze:P0}.", MessageType.Warning);
            }
            if (GUILayout.Button(new GUIContent("Bake (keep the mesh, remove the settings)", "Keeps the mesh as it is now and removes the Basic Builder settings. A bake cannot be undone."))) BakeOps.BakeWithConfirm(targets.Select(t => ((Component)t).gameObject).ToArray());
        }

        void Prop(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), InspectorUI.Tip(serializedObject.FindProperty(name), label), true);

        static void SelectedRingGUI(BuilderColumn c)
        {
            int sel = Selected(c);
            if (sel < 0 || sel >= c.rings.Count) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField($"Selected Ring ({sel})", EditorStyles.boldLabel);
            var r = c.rings[sel];
            EditorGUI.BeginChangeCheck();
            r.anchor = (RingAnchor)EditorGUILayout.EnumPopup(new GUIContent("Anchor", "Bottom = part of the base, Top = part of the capital."), r.anchor);
            r.height = Mathf.Max(0f, EditorGUILayout.FloatField(r.anchor == RingAnchor.Bottom ? "Height Above Bottom" : "Distance Below Top", r.height));
            r.offset = EditorGUILayout.FloatField(new GUIContent("Offset", "How far the ring stands out from the shaft (m). Negative cuts in."), r.offset);
            r.radius = Mathf.Max(0f, EditorGUILayout.FloatField(new GUIContent("Round Radius", "Rounds the ring's edge (m)."), r.radius));
            r.segments = Mathf.Max(1, EditorGUILayout.IntField(new GUIContent("Round Segments", "Segments of the rounding."), r.segments));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(c, "Edit Ring");
                c.rings[sel] = r;
                BuilderSystem.Refresh(c);
            }
            if (GUILayout.Button(new GUIContent("Delete Ring", "Deletes the selected ring of the profile.")))
            {
                ColumnOps.RemoveRing(c, sel);
                Select(c, -1);
            }
        }

        void OnSceneGUI()
        {
            var c = (BuilderColumn)target;
            var e = Event.current;
            var spec = BuilderSystem.Describe(c);
            var pr = ColumnMesher.BuildProfile(spec);
            var section = ColumnMesher.Section(spec);
            float half = ColumnMesher.HalfWidth(spec);
            bool snap = !e.control;
            int sel = Selected(c);
            if (sel >= c.rings.Count) sel = -1;

            using (new Handles.DrawingScope(RingColor, c.transform.localToWorldMatrix))
            {
                // the profile on the +X side, and the rings around the column
                var curve = pr.nodes.Select(n => new Vector3(half + n.p.x, n.p.y, 0f)).ToArray();
                Handles.DrawAAPolyLine(3f, curve);
                for (int i = 0; i < pr.control.Count; i++)
                {
                    var cp = pr.control[i];
                    if (cp.ring < 0) continue;
                    Handles.color = cp.ring == sel ? Color.yellow : new Color(RingColor.r, RingColor.g, RingColor.b, 0.55f);
                    Handles.DrawAAPolyLine(cp.ring == sel ? 3f : 1.5f, ColumnMesher.RingOutline(section, cp.p.x, cp.p.y).ToArray());
                }

                // ring handles
                for (int i = 0; i < pr.control.Count; i++)
                {
                    var cp = pr.control[i];
                    if (cp.ring < 0) continue;
                    Vector3 p = new Vector3(half + cp.p.x, cp.p.y, 0f);
                    float size = HandleUtility.GetHandleSize(p) * 0.06f;
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    Handles.color = cp.ring == sel ? Color.yellow : RingColor;
                    EditorGUI.BeginChangeCheck();
                    Vector3 np = Handles.Slider2D(id, p, Vector3.forward, Vector3.right, Vector3.up, size, Handles.CubeHandleCap, Vector2.zero);
                    if (GUIUtility.hotControl == id && sel != cp.ring)
                    {
                        Select(c, cp.ring);
                        sel = cp.ring;
                        Repaint();
                    }
                    if (EditorGUI.EndChangeCheck())
                    {
                        float y = Snap(np.y, snap), off = Snap(np.x - half, snap);
                        ColumnOps.MoveRing(c, cp.ring, y, off);
                        Repaint();
                    }
                    if (cp.ring == sel)
                        Handles.Label(p, $"  h {c.rings[cp.ring].height:0.000}  off {c.rings[cp.ring].offset:0.000}", EditorStyles.whiteMiniLabel);
                }

                // between two control points: a click adds a ring
                for (int i = 0; i + 1 < pr.control.Count; i++)
                {
                    Vector2 a = pr.control[i].p, b = pr.control[i + 1].p;
                    if ((b - a).sqrMagnitude < 1e-6f) continue;
                    Vector2 m = (a + b) * 0.5f;
                    Vector3 mid = new Vector3(half + m.x, m.y, 0f);
                    int id = GUIUtility.GetControlID(FocusType.Passive);
                    if (e.type == EventType.Layout) HandleUtility.AddControl(id, HandleUtility.DistanceToCircle(mid, HandleUtility.GetHandleSize(mid) * 0.04f));
                    if (e.type == EventType.Repaint)
                    {
                        bool hot = HandleUtility.nearestControl == id;
                        Handles.color = hot ? Color.white : new Color(1f, 0.85f, 0.4f, 0.8f);
                        Handles.DotHandleCap(id, mid, Quaternion.identity, HandleUtility.GetHandleSize(mid) * (hot ? 0.045f : 0.03f), EventType.Repaint);
                        if (hot) Handles.Label(mid, "  click: add a ring here", EditorStyles.whiteMiniLabel);
                    }
                    if (e.type == EventType.MouseMove) HandleUtility.Repaint();
                    if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && HandleUtility.nearestControl == id)
                    {
                        int ring = ColumnOps.AddRing(c, m.y, m.x + (m.y > pr.shaftTop - 1e-4f ? spec.taper : 0f));
                        Select(c, ring);
                        e.Use();
                        Repaint();
                        return;
                    }
                }

                SizeHandles(c, spec, pr, half, snap);
            }

            if (sel >= 0 && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
            {
                ColumnOps.RemoveRing(c, sel);
                Select(c, -1);
                e.Use();
                Repaint();
            }
        }

        static float Snap(float v, bool snap) => snap ? Mathf.Round(v / RingSnap) * RingSnap : v;

        static void SizeHandles(BuilderColumn c, ColumnSpec spec, ColumnMesher.Profile pr, float half, bool snap)
        {
            Handles.color = SizeColor;
            float grid = BuilderSettings.instance.SafeGrid;
            float midY = (pr.shaftBottom + pr.shaftTop) * 0.5f;

            // height
            Vector3 top = new Vector3(0f, pr.height, 0f);
            EditorGUI.BeginChangeCheck();
            Vector3 nt = Handles.Slider(top, Vector3.up, HandleUtility.GetHandleSize(top) * 0.6f, Handles.ArrowHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                float h = snap ? Mathf.Round(nt.y / grid) * grid : nt.y;
                Undo.RecordObject(c, "Column Height");
                c.autoHeight = false;
                c.height = Mathf.Max(0.1f, h);
                BuilderSystem.Refresh(c);
            }
            Handles.Label(top, $"  {pr.height:0.00} m", EditorStyles.whiteMiniLabel);

            // width (on the -X side, the rings are on +X) and depth
            Vector3 left = new Vector3(-half, midY, 0f);
            EditorGUI.BeginChangeCheck();
            Vector3 nl = Handles.Slider(left, Vector3.left, HandleUtility.GetHandleSize(left) * 0.07f, Handles.CubeHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                float w = Mathf.Max(0.05f, -2f * nl.x);
                Undo.RecordObject(c, "Column Width");
                c.width = snap ? Mathf.Max(0.05f, Mathf.Round(w / 0.05f) * 0.05f) : w;
                BuilderSystem.Refresh(c);
            }
            Handles.Label(left, $"  {spec.width:0.00} m", EditorStyles.whiteMiniLabel);
            if (spec.section != ColumnSection.Rectangle) return;
            Vector3 front = new Vector3(0f, midY, -spec.depth * 0.5f);
            EditorGUI.BeginChangeCheck();
            Vector3 nf = Handles.Slider(front, Vector3.back, HandleUtility.GetHandleSize(front) * 0.07f, Handles.CubeHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                float d = Mathf.Max(0.05f, -2f * nf.z);
                Undo.RecordObject(c, "Column Depth");
                c.depth = snap ? Mathf.Max(0.05f, Mathf.Round(d / 0.05f) * 0.05f) : d;
                BuilderSystem.Refresh(c);
            }
            Handles.Label(front, $"  {spec.depth:0.00} m", EditorStyles.whiteMiniLabel);
        }
    }
}
