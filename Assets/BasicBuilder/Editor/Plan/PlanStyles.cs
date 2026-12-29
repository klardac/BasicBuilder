using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// M7.9e (G19): wall and opening styles on 3.0 parts. A part remembers the style it was made or last styled with; a style
    /// applied changes what still is that style's (a field the user changed since, or a material they gave a part never
    /// styled, is theirs and kept), unless every override is to go. New From Selected saves a 3.0 wall or opening as a style.
    /// </summary>
    internal static class PlanStyles
    {
        static readonly string[] WallFields = { "thickness", "alignment", "autoHeight", "height", "frontMaterial", "backMaterial", "edgeMaterial", "jambMaterial" };
        // an opening's: all but where it is, what fills it from your own prefab and the style itself
        static readonly HashSet<string> OpeningPlace = new HashSet<string> { "id", "wall", "edge", "along", "bottom", "faceBack", "holeOffset", "prefab", "style" };

        /// <summary>A wall as the style makes it (its other fields as they are).</summary>
        static PlanWall Styled(PlanWall w, WallStyle s)
        {
            var t = JsonUtility.FromJson<PlanWall>(JsonUtility.ToJson(w));
            t.thickness = s.thickness; t.alignment = s.alignment; t.autoHeight = s.autoHeight; t.height = s.height;
            t.frontMaterial = s.frontMaterial != null ? s.frontMaterial : StyleOps.MaterialFor(s.texture);
            t.backMaterial = s.backMaterial; t.edgeMaterial = s.edgeMaterial; t.jambMaterial = s.jambMaterial;
            return t;
        }

        /// <summary>
        /// An opening as the style makes it: its generated model's settings the style has (the others, a door's mode or a sash
        /// turned, as they are); a prefab style, or an opening filled with your own prefab, leaves what fills it as it is.
        /// </summary>
        static PlanOpening Styled(PlanOpening o, OpeningStyle s)
        {
            var t = PlanOpeningPlace.From(s, o);
            t.kind = s.kind; t.width = s.width; t.height = s.height;
            if (s.model == StyleModel.Prefab || o.fill == OpeningFill.Prefab) { t.fill = o.fill; t.prefab = o.prefab; t.model = o.model; return t; }
            if (t.fill != OpeningFill.Generated) { t.model = o.model; return t; }
            var m = o.fill == OpeningFill.Generated ? o.model : t.model;
            m.style = s.modelStyle; m.columns = s.columns; m.rows = s.rows; m.frameWidth = s.frameWidth; m.frameDepth = s.frameDepth;
            m.leafDesign = s.leafDesign; m.leafPanels = s.leafPanels; m.handle = s.handle; m.threshold = s.threshold; m.shutters = s.shutters;
            m.flowerBox = s.flowerBox;
            m.frameMaterial = s.frameMaterial; m.glassMaterial = s.glassMaterial; m.leafMaterial = s.leafMaterial;
            m.handleMaterial = s.handleMaterial; m.shutterMaterial = s.shutterMaterial;
            t.model = m;
            return t;
        }

        // the user's: changed since the style last applied, or (never styled) a material they gave it
        static bool Theirs(FieldInfo f, object part, object old, bool styled)
        {
            var v = f.GetValue(part);
            if (styled) return !Equals(v, f.GetValue(old));
            return typeof(Object).IsAssignableFrom(f.FieldType) && (Object)v != null;
        }

        // the new style's value into each field that is not the user's (a struct's fields one by one)
        static object Merge(object part, object target, object old, bool styled, bool all, IEnumerable<FieldInfo> fields, ref int kept)
        {
            foreach (var f in fields)
            {
                if (f.FieldType.IsValueType && !f.FieldType.IsPrimitive && !f.FieldType.IsEnum && f.FieldType.Namespace == "BasicBuilder")
                {
                    // a struct of settings (the generated model): field by field
                    var inner = f.GetValue(part);
                    inner = Merge(inner, f.GetValue(target), old != null ? f.GetValue(old) : null, styled, all, f.FieldType.GetFields(BindingFlags.Public | BindingFlags.Instance), ref kept);
                    f.SetValue(part, inner);
                    continue;
                }
                if (!all && Theirs(f, part, old, styled)) { if (!Equals(f.GetValue(part), f.GetValue(target))) kept++; continue; }
                f.SetValue(part, f.GetValue(target));
            }
            return part;
        }

        /// <summary>
        /// The style on these 3.0 walls, one Undo step: their settings and materials still the last style's (or never set)
        /// take its; <paramref name="all"/>: every override goes too (painted faces, zones, UV override, mouldings: the style's
        /// only). The style's skirting and cornice are added where the wall has none. Null, or why not.
        /// </summary>
        public static string Apply(BuildingData d, WallStyle s, IList<PartId> walls, bool all, out int kept)
        {
            int k = 0;
            kept = 0;
            if (s == null || d == null || walls.Count == 0) return "Select a 3.0 wall and a wall style.";
            var fields = new List<FieldInfo>();
            foreach (var n in WallFields) fields.Add(typeof(PlanWall).GetField(n));
            bool ok = PlanEdits.Edit(d, "Apply Wall Style", q =>
            {
                foreach (var id in walls)
                {
                    var w = BuildingPlanOps.Wall(q, id);
                    if (w == null) return false;
                    var old = w.style != null ? Styled(w, w.style) : null;
                    object box = w;
                    Merge(box, Styled(w, s), old, old != null, all, fields, ref k);
                    w.style = s;
                    if (all)
                    {
                        w.faces.Clear();
                        w.zones.Clear();
                        var uv = w.uv; uv.on = false; w.uv = uv;
                        w.mouldings.Clear();
                    }
                    Moulding(q, w, s, MouldingPreset.Skirting, s.skirting);
                    Moulding(q, w, s, MouldingPreset.Cornice, s.cornice);
                }
                return true;
            });
            kept = k;
            if (!ok) return "That would break the building's plan, so nothing was changed.";
            PlanMeshes.Build(d);
            return null;
        }

        static void Moulding(BuildingPlan q, PlanWall w, WallStyle s, MouldingPreset preset, bool on)
        {
            if (!on) return;
            var profile = MouldingMesher.Profile(preset, out var anchor, out float height);
            if (w.mouldings.Exists(m => m.anchor == anchor)) return; // one there: the user's
            var id = BuildingPlanOps.AddMoulding(q, w.id, anchor, height, profile, s.mouldingSides);
            var made = BuildingPlanOps.Moulding(q, id, out _);
            if (made != null) made.material = s.mouldingMaterial;
        }

        /// <summary>The style on these 3.0 openings, one Undo step, as <see cref="Apply(BuildingData, WallStyle, IList{PartId}, bool, out int)"/>. Null, or why not.</summary>
        public static string Apply(BuildingData d, OpeningStyle s, IList<PartId> openings, bool all, out int kept)
        {
            int k = 0;
            kept = 0;
            if (s == null || d == null || openings.Count == 0) return "Select a 3.0 opening and an opening style.";
            var fields = new List<FieldInfo>();
            foreach (var f in typeof(PlanOpening).GetFields(BindingFlags.Public | BindingFlags.Instance)) if (!OpeningPlace.Contains(f.Name)) fields.Add(f);
            string why = null;
            bool ok = PlanEdits.Edit(d, "Apply Opening Style", q =>
            {
                foreach (var id in openings)
                {
                    int i = q.openings.FindIndex(o => o.id == id);
                    if (i < 0) return false;
                    var o = q.openings[i];
                    var old = o.style != null ? (object)Styled(o, o.style) : null;
                    object box = o;
                    box = Merge(box, Styled(o, s), old, old != null, all, fields, ref k);
                    var n = (PlanOpening)box;
                    n.style = s;
                    q.openings[i] = n;
                    if (PlanOpeningRules.Clash(q, n) is string clash) { why = clash; return false; }
                }
                return true;
            });
            kept = k;
            if (!ok) return why ?? "That would break the building's plan, so nothing was changed.";
            PlanMeshes.Build(d);
            return null;
        }

        /// <summary>A wall style asset from a 3.0 wall (its thickness, height, materials, skirting and cornice).</summary>
        public static WallStyle Capture(PlanWall w, string path)
        {
            var s = ScriptableObject.CreateInstance<WallStyle>();
            s.thickness = w.thickness; s.alignment = w.alignment; s.autoHeight = w.autoHeight; s.height = w.height;
            s.frontMaterial = w.frontMaterial; s.texture = w.frontMaterial != null ? w.frontMaterial.mainTexture as Texture2D : null;
            s.backMaterial = w.backMaterial; s.edgeMaterial = w.edgeMaterial; s.jambMaterial = w.jambMaterial;
            foreach (var m in w.mouldings)
            {
                if (m.anchor == MouldingAnchor.Top) s.cornice = true; else s.skirting = true;
                s.mouldingSides = m.sides;
                s.mouldingMaterial = m.material;
            }
            Save(s, path);
            return s;
        }

        /// <summary>An opening style asset from a 3.0 opening (its size, shape, trim, sill and generated model).</summary>
        public static OpeningStyle Capture(BuildingPlan p, PlanOpening o, string path)
        {
            var s = ScriptableObject.CreateInstance<OpeningStyle>();
            s.kind = o.kind; s.shape = o.shape; s.width = o.width; s.height = o.height; s.archRise = o.archRise; s.smoothness = o.smoothness;
            s.nicheDepth = o.nicheDepth; s.jambMaterial = o.jambMaterial; s.sillHeight = o.bottom;
            s.trim = o.trim; s.trimSides = o.trimSides; s.trimWidth = o.trimWidth; s.trimDepth = o.trimDepth; s.trimMaterial = o.trimMaterial;
            s.sill = o.sill; s.sillDepth = o.sillDepth; s.sillOverhang = o.sillOverhang; s.sillThickness = o.sillThickness;
            s.model = o.fill == OpeningFill.Generated ? StyleModel.Generated : o.fill == OpeningFill.Prefab && o.prefab != null && EditorUtility.IsPersistent(o.prefab) ? StyleModel.Prefab : StyleModel.None;
            s.prefab = s.model == StyleModel.Prefab ? o.prefab : null;
            var m = o.model;
            if (s.model == StyleModel.Generated)
            {
                s.modelStyle = m.style; s.columns = m.columns; s.rows = m.rows; s.frameWidth = m.frameWidth; s.frameDepth = m.frameDepth;
                s.leafDesign = m.leafDesign; s.leafPanels = m.leafPanels; s.handle = m.handle; s.threshold = m.threshold; s.shutters = m.shutters; s.flowerBox = m.flowerBox;
                s.frameMaterial = m.frameMaterial; s.glassMaterial = m.glassMaterial; s.leafMaterial = m.leafMaterial;
                s.handleMaterial = m.handleMaterial; s.shutterMaterial = m.shutterMaterial;
            }
            Save(s, path);
            return s;
        }

        static void Save(ScriptableObject s, string path)
        {
            UvTestScene.EnsureFolder(System.IO.Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateAsset(s, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
        }
    }
}
