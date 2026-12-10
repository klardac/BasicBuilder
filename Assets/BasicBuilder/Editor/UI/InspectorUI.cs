using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The look of the Basic Builder inspectors: a header strip (what the part is, a one-line summary, a warning
    /// badge), section cards, material swatches, enums as drawn icon buttons, fields with units and small previews.
    /// </summary>
    internal static class InspectorUI
    {
        internal static readonly Color Accent = new Color(1f, 0.55f, 0.15f);
        static Color Card => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.035f) : new Color(0f, 0f, 0f, 0.045f);
        static Color Line => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.12f);
        static Color Ink => EditorGUIUtility.isProSkin ? new Color(0.85f, 0.85f, 0.85f) : new Color(0.15f, 0.15f, 0.15f);

        static GUIStyle title, summary, sectionTitle, badge, swatchLabel, cardStyle;

        static void Styles()
        {
            if (title != null) return;
            title = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 };
            summary = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
            sectionTitle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 11 };
            badge = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            swatchLabel = new GUIStyle(EditorStyles.centeredGreyMiniLabel) { clipping = TextClipping.Clip };
            cardStyle = new GUIStyle { padding = new RectOffset(8, 6, 4, 4) };
        }

        // ------------------------------------------------------------------ header

        /// <summary>
        /// The strip at the top: an accent bar, the part's kind, a summary line, and a badge with the number of warnings
        /// (click it to show or hide them).
        /// </summary>
        public static void Header(string kind, string summaryLine, IReadOnlyList<string> warnings, string key)
        {
            Styles();
            var r = GUILayoutUtility.GetRect(0f, 44f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, Card);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 3f, r.height), Accent);
            GUI.Label(new Rect(r.x + 10f, r.y + 3f, r.width - 90f, 20f), kind, title);
            GUI.Label(new Rect(r.x + 10f, r.y + 23f, r.width - 20f, 18f), summaryLine, summary);
            int n = warnings?.Count ?? 0;
            if (n > 0)
            {
                string k = "BasicBuilder.Warnings." + key;
                bool open = SessionState.GetBool(k, true);
                var b = new Rect(r.xMax - 74f, r.y + 6f, 66f, 18f);
                EditorGUI.DrawRect(b, new Color(0.85f, 0.45f, 0.1f));
                GUI.Label(b, n == 1 ? "1 warning" : $"{n} warnings", badge);
                if (Event.current.type == EventType.MouseDown && b.Contains(Event.current.mousePosition)) { SessionState.SetBool(k, !open); Event.current.Use(); }
                if (open) foreach (var w in warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
            }
            GUILayout.Space(4f);
        }

        // ------------------------------------------------------------------ sections

        sealed class SectionScope : IDisposable
        {
            public void Dispose()
            {
                GUILayout.Space(2f);
                EditorGUILayout.EndVertical();
                GUILayout.Space(4f);
            }
        }

        /// <summary>A titled card around a group of settings: <c>using (InspectorUI.Section("Shape")) { ... }</c>.</summary>
        public static IDisposable Section(string name, string help = null)
        {
            Styles();
            var r = EditorGUILayout.BeginVertical(cardStyle);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, Card);
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1f), Line);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(name.ToUpperInvariant(), sectionTitle);
                GUILayout.FlexibleSpace();
                if (!string.IsNullOrEmpty(help)) HelpIcon(help);
            }
            return new SectionScope();
        }

        /// <summary>A remembered foldout for the settings most people never touch.</summary>
        public static bool Advanced(string key)
        {
            string k = "BasicBuilder.Advanced." + key;
            bool open = SessionState.GetBool(k, false);
            bool now = EditorGUILayout.Foldout(open, "Advanced", true);
            if (now != open) SessionState.SetBool(k, now);
            return now;
        }

        /// <summary>A label with the property's own tooltip (its [Tooltip] attribute), for fields drawn with another name.</summary>
        public static GUIContent Tip(SerializedProperty p, string label) => new GUIContent(label, p != null ? p.tooltip : null);

        /// <summary>A small "?" whose tooltip holds the help text (instead of a help box).</summary>
        public static void HelpIcon(string text)
        {
            var icon = EditorGUIUtility.IconContent("_Help");
            GUILayout.Label(new GUIContent(icon.image, text), GUILayout.Width(18), GUILayout.Height(16));
        }

        // ------------------------------------------------------------------ fields

        /// <summary>A length in metres with its unit (centimetres when the settings ask) and a slider.</summary>
        public static void Length(SerializedProperty p, string label, float min, float max, string tooltip = null)
        {
            if (p == null) return;
            bool cm = BuilderSettings.instance.centimetres;
            float k = cm ? 100f : 1f;
            EditorGUI.showMixedValue = p.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            float v = EditorGUILayout.Slider(new GUIContent($"{label} ({(cm ? "cm" : "m")})", tooltip ?? p.tooltip), p.floatValue * k, min * k, Mathf.Max(max, p.floatValue) * k);
            if (EditorGUI.EndChangeCheck()) p.floatValue = v / k;
            EditorGUI.showMixedValue = false;
        }

        /// <summary>An angle in degrees with a slider.</summary>
        public static void Angle(SerializedProperty p, string label, float min, float max)
        {
            if (p == null) return;
            EditorGUI.showMixedValue = p.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            float v = EditorGUILayout.Slider(new GUIContent(label + " (°)", p.tooltip), p.floatValue, min, max);
            if (EditorGUI.EndChangeCheck()) p.floatValue = v;
            EditorGUI.showMixedValue = false;
        }

        // ------------------------------------------------------------------ icon buttons

        /// <summary>A drawn icon: lines in a unit square (0..1, y up) and a name.</summary>
        public sealed class Icon
        {
            public readonly string label;
            public readonly Vector2[][] lines;
            public Icon(string label, params Vector2[][] lines) { this.label = label; this.lines = lines; }
        }

        public static Vector2[] P(params float[] xy)
        {
            var r = new Vector2[xy.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return r;
        }

        public static Vector2[] Arc(float cx, float cy, float rx, float ry, float a0, float a1, int n = 12)
        {
            var r = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(a0, a1, (float)i / n) * Mathf.Deg2Rad;
                r[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            return r;
        }

        /// <summary>An enum as a row of buttons, each with a small drawing and its name.</summary>
        public static void IconEnum(SerializedProperty p, string label, params Icon[] icons)
        {
            if (p == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(label, p.tooltip));
                for (int i = 0; i < icons.Length; i++)
                {
                    bool on = !p.hasMultipleDifferentValues && p.enumValueIndex == i;
                    var style = icons.Length == 1 ? EditorStyles.miniButton : i == 0 ? EditorStyles.miniButtonLeft : i == icons.Length - 1 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;
                    style = Tall(style);
                    var r = GUILayoutUtility.GetRect(new GUIContent(icons[i].label), style, GUILayout.Height(40), GUILayout.MinWidth(40));
                    if (GUI.Toggle(r, on, new GUIContent("", icons[i].label + (string.IsNullOrEmpty(p.tooltip) ? "" : "\n\n" + p.tooltip)), style) && !on) p.enumValueIndex = i;
                    if (Event.current.type == EventType.Repaint)
                    {
                        Draw(new Rect(r.center.x - 10f, r.y + 4f, 20f, 18f), icons[i].lines, on ? Accent : Ink, 2f);
                        GUI.Label(new Rect(r.x, r.yMax - 16f, r.width, 14f), icons[i].label, EditorStyles.centeredGreyMiniLabel);
                    }
                }
            }
        }

        static readonly Dictionary<GUIStyle, GUIStyle> tall = new Dictionary<GUIStyle, GUIStyle>();

        /// <summary>A mini button as high as its rect (the style's own height is fixed, and a drawing hangs out of it).</summary>
        static GUIStyle Tall(GUIStyle style)
        {
            if (!tall.TryGetValue(style, out var t)) tall[style] = t = new GUIStyle(style) { fixedHeight = 0f };
            return t;
        }

        /// <summary>Lines from a unit square (y up) drawn into a GUI rect.</summary>
        public static void Draw(Rect r, Vector2[][] lines, Color c, float width = 2f)
        {
            var old = Handles.color;
            Handles.color = c;
            foreach (var l in lines)
            {
                if (l == null || l.Length < 2) continue;
                var pts = new Vector3[l.Length];
                for (int i = 0; i < l.Length; i++) pts[i] = new Vector3(r.x + l[i].x * r.width, r.yMax - l[i].y * r.height, 0f);
                Handles.DrawAAPolyLine(width, pts);
            }
            Handles.color = old;
        }

        /// <summary>A small framed drawing (a profile, a section, a shape): lines in a unit square, kept in proportion.</summary>
        public static void Preview(float height, Vector2[][] lines, string caption = null)
        {
            var r = GUILayoutUtility.GetRect(0f, height, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0f, 0f, 0f, 0.25f) : new Color(1f, 1f, 1f, 0.5f));
            float s = Mathf.Min(r.width - 16f, r.height - 20f);
            Draw(new Rect(r.center.x - s * 0.5f, r.y + 6f, s, s), lines, Accent, 2f);
            if (caption != null) GUI.Label(new Rect(r.x + 4f, r.yMax - 15f, r.width - 8f, 14f), caption, EditorStyles.centeredGreyMiniLabel);
        }

        /// <summary>Scales points so the whole drawing fits the unit square, keeping its proportions.</summary>
        public static Vector2[][] Fit(params Vector2[][] lines)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var l in lines) foreach (var p in l) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            float s = Mathf.Max(1e-4f, Mathf.Max(max.x - min.x, max.y - min.y));
            Vector2 off = new Vector2((s - (max.x - min.x)) * 0.5f, (s - (max.y - min.y)) * 0.5f);
            var r = new Vector2[lines.Length][];
            for (int i = 0; i < lines.Length; i++)
            {
                r[i] = new Vector2[lines[i].Length];
                for (int j = 0; j < lines[i].Length; j++) r[i][j] = (lines[i][j] - min + off) / s;
            }
            return r;
        }

        // ------------------------------------------------------------------ material swatches

        /// <summary>
        /// Material fields as swatches: click to pick, drop a material on one, right click to clear. Works with several
        /// selected parts (a dash when they differ).
        /// </summary>
        public static void Swatches(SerializedObject so, params (string prop, string label)[] slots)
        {
            Styles();
            const float size = 52f;
            int perRow = Mathf.Max(1, Mathf.FloorToInt((EditorGUIUtility.currentViewWidth - 40f) / (size + 8f)));
            for (int start = 0; start < slots.Length; start += perRow)
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int i = start; i < Mathf.Min(slots.Length, start + perRow); i++)
                    {
                        var p = so.FindProperty(slots[i].prop);
                        if (p == null) continue;
                        var r = GUILayoutUtility.GetRect(size + 8f, size + 16f, GUILayout.Width(size + 8f));
                        Swatch(new Rect(r.x + 4f, r.y, size, size), p, slots[i].label);
                        GUI.Label(new Rect(r.x, r.y + size + 1f, r.width, 14f), slots[i].label, swatchLabel);
                    }
                    GUILayout.FlexibleSpace();
                }
        }

        static void Swatch(Rect r, SerializedProperty p, string label)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive, r);
            var e = Event.current;
            var m = p.hasMultipleDifferentValues ? null : p.objectReferenceValue as Material;
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, new Color(0.13f, 0.13f, 0.13f));
                var tex = m != null ? AssetPreview.GetAssetPreview(m) ?? AssetPreview.GetMiniThumbnail(m) : null;
                if (tex != null) GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), tex, ScaleMode.ScaleAndCrop);
                else GUI.Label(r, p.hasMultipleDifferentValues ? "—" : "none", EditorStyles.centeredGreyMiniLabel);
                if (r.Contains(e.mousePosition)) EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2f, r.width, 2f), Accent);
                // the preview is made in the background: draw again until it is there
                if (m != null && AssetPreview.IsLoadingAssetPreview(m.GetInstanceID())) EditorApplication.delayCall += UnityEditorInternal.InternalEditorUtility.RepaintAllViews;
            }
            GUI.Label(r, new GUIContent("", $"{label}: {(m != null ? m.name : "none")}\n{(string.IsNullOrEmpty(p.tooltip) ? "" : p.tooltip + "\n")}Click to pick, drop a material here, right click to clear."));
            switch (e.type)
            {
                case EventType.MouseDown when r.Contains(e.mousePosition) && e.button == 0:
                    EditorGUIUtility.ShowObjectPicker<Material>(m, false, "", id);
                    e.Use();
                    break;
                case EventType.MouseDown when r.Contains(e.mousePosition) && e.button == 1:
                    p.objectReferenceValue = null;
                    GUI.changed = true;
                    e.Use();
                    break;
                case EventType.ExecuteCommand when e.commandName == "ObjectSelectorUpdated" && EditorGUIUtility.GetObjectPickerControlID() == id:
                    p.objectReferenceValue = EditorGUIUtility.GetObjectPickerObject() as Material;
                    GUI.changed = true;
                    e.Use();
                    break;
                case EventType.DragUpdated when r.Contains(e.mousePosition):
                case EventType.DragPerform when r.Contains(e.mousePosition):
                    var dropped = DragAndDrop.objectReferences.Length > 0 ? DragAndDrop.objectReferences[0] as Material : null;
                    if (dropped == null) break;
                    DragAndDrop.visualMode = DragAndDropVisualMode.Link;
                    if (e.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); p.objectReferenceValue = dropped; GUI.changed = true; }
                    e.Use();
                    break;
            }
        }

        // ------------------------------------------------------------------ the shared icons

        public static readonly Icon[] OpeningShapes =
        {
            new Icon("Rectangle", P(0.2f, 0f, 0.2f, 1f, 0.8f, 1f, 0.8f, 0f)),
            new Icon("Arch", P(0.2f, 0f, 0.2f, 0.6f), Arc(0.5f, 0.6f, 0.3f, 0.4f, 180f, 0f), P(0.8f, 0.6f, 0.8f, 0f)),
            new Icon("Circle", Arc(0.5f, 0.5f, 0.42f, 0.42f, 0f, 360f, 20)),
        };

        public static readonly Icon[] OpeningKinds =
        {
            new Icon("Window", P(0.15f, 0.2f, 0.15f, 0.95f, 0.85f, 0.95f, 0.85f, 0.2f, 0.15f, 0.2f), P(0.5f, 0.2f, 0.5f, 0.95f), P(0.05f, 0.15f, 0.95f, 0.15f)),
            new Icon("Door", P(0.25f, 0f, 0.25f, 1f, 0.75f, 1f, 0.75f, 0f), P(0.62f, 0.5f, 0.65f, 0.5f)),
            new Icon("Niche", P(0.2f, 0.2f, 0.2f, 0.9f, 0.8f, 0.9f, 0.8f, 0.2f, 0.2f, 0.2f), P(0.3f, 0.3f, 0.3f, 0.8f, 0.7f, 0.8f, 0.7f, 0.3f, 0.3f, 0.3f)),
        };

        public static readonly Icon[] RoofTypes =
        {
            new Icon("Flat", P(0f, 0.45f, 1f, 0.45f, 1f, 0.6f, 0f, 0.6f, 0f, 0.45f)),
            new Icon("Shed", P(0f, 0.2f, 1f, 0.75f), P(0f, 0.2f, 1f, 0.2f)),
            new Icon("Gable", P(0f, 0.2f, 0.5f, 0.85f, 1f, 0.2f), P(0f, 0.2f, 1f, 0.2f)),
            new Icon("Hip", P(0f, 0.2f, 0.3f, 0.8f, 0.7f, 0.8f, 1f, 0.2f), P(0f, 0.2f, 1f, 0.2f)),
        };

        public static readonly Icon[] ColumnSections =
        {
            new Icon("Square", P(0.2f, 0.2f, 0.8f, 0.2f, 0.8f, 0.8f, 0.2f, 0.8f, 0.2f, 0.2f)),
            new Icon("Round", Arc(0.5f, 0.5f, 0.35f, 0.35f, 0f, 360f, 20)),
            new Icon("Polygon", Arc(0.5f, 0.5f, 0.38f, 0.38f, 0f, 360f, 6)),
        };

        public static readonly Icon[] StairStyles =
        {
            new Icon("Solid", P(0f, 0f, 0f, 0.25f, 0.25f, 0.25f, 0.25f, 0.5f, 0.5f, 0.5f, 0.5f, 0.75f, 0.75f, 0.75f, 0.75f, 1f, 1f, 1f, 1f, 0f, 0f, 0f)),
            new Icon("Slab", P(0f, 0.25f, 0.25f, 0.25f, 0.25f, 0.5f, 0.5f, 0.5f, 0.5f, 0.75f, 0.75f, 0.75f, 0.75f, 1f, 1f, 1f), P(0f, 0f, 1f, 0.75f)),
            new Icon("Ramp", P(0f, 0f, 1f, 0.6f, 1f, 0f, 0f, 0f)),
        };

        public static readonly Icon[] RailingInfills =
        {
            new Icon("Balusters", P(0.1f, 0.9f, 0.9f, 0.9f), P(0.1f, 0.1f, 0.9f, 0.1f), P(0.3f, 0.1f, 0.3f, 0.9f), P(0.5f, 0.1f, 0.5f, 0.9f), P(0.7f, 0.1f, 0.7f, 0.9f)),
            new Icon("Panel", P(0.1f, 0.9f, 0.9f, 0.9f), P(0.15f, 0.2f, 0.85f, 0.2f, 0.85f, 0.8f, 0.15f, 0.8f, 0.15f, 0.2f)),
            new Icon("Bars", P(0.1f, 0.9f, 0.9f, 0.9f), P(0.1f, 0.65f, 0.9f, 0.65f), P(0.1f, 0.4f, 0.9f, 0.4f), P(0.1f, 0.15f, 0.9f, 0.15f)),
            new Icon("None", P(0.1f, 0.9f, 0.9f, 0.9f), P(0.1f, 0.9f, 0.1f, 0.1f), P(0.9f, 0.9f, 0.9f, 0.1f)),
        };

        public static readonly Icon[] WallAlignments =
        {
            new Icon("Centre", P(0.2f, 0.3f, 0.8f, 0.3f), P(0.2f, 0.7f, 0.8f, 0.7f), P(0f, 0.5f, 1f, 0.5f)),
            new Icon("Front", P(0.2f, 0.5f, 0.8f, 0.5f), P(0.2f, 0.9f, 0.8f, 0.9f), P(0f, 0.5f, 1f, 0.5f)),
            new Icon("Back", P(0.2f, 0.1f, 0.8f, 0.1f), P(0.2f, 0.5f, 0.8f, 0.5f), P(0f, 0.5f, 1f, 0.5f)),
        };
    }
}
