using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Applying and capturing styles. Every change can be undone.</summary>
    internal static class StyleOps
    {
        /// <summary>Gives the opening the style's settings (and its model, built now unless <paramref name="build"/> is false: the next refresh does it).</summary>
        public static void Apply(OpeningStyle s, BuilderOpening o, bool build = true)
        {
            Undo.RecordObject(o, "Apply Opening Style");
            o.kind = s.kind; o.shape = s.shape; o.width = s.width; o.height = s.height; o.archRise = s.archRise; o.smoothness = s.smoothness;
            o.nicheDepth = s.nicheDepth; o.jambMaterial = s.jambMaterial;
            o.trim = s.trim; o.trimSides = s.trimSides; o.trimWidth = s.trimWidth; o.trimDepth = s.trimDepth; o.trimMaterial = s.trimMaterial;
            o.sill = s.sill; o.sillDepth = s.sillDepth; o.sillOverhang = s.sillOverhang; o.sillThickness = s.sillThickness;
            var m = o.GetComponent<BuilderOpeningModel>();
            if (s.model == StyleModel.Generated)
            {
                if (m == null) m = Undo.AddComponent<BuilderOpeningModel>(o.gameObject);
                Undo.RecordObject(m, "Apply Opening Style");
                CopyModel(s, m);
                if (build) BuilderSystem.Refresh(m, true);
            }
            else if (m != null)
            {
                Undo.DestroyObjectImmediate(m);
                foreach (var c in new Component[] { o.GetComponent<MeshRenderer>(), o.GetComponent<MeshFilter>() })
                    if (c != null) Undo.DestroyObjectImmediate(c);
            }
            BuilderSystem.MarkDirty(o);
        }

        /// <summary>A generated model's settings from a style.</summary>
        public static void CopyModel(OpeningStyle s, BuilderOpeningModel m)
        {
            m.style = s.modelStyle; m.columns = s.columns; m.rows = s.rows; m.frameWidth = s.frameWidth; m.frameDepth = s.frameDepth;
            m.leafDesign = s.leafDesign; m.leafPanels = s.leafPanels; m.handle = s.handle; m.threshold = s.threshold; m.shutters = s.shutters; m.flowerBox = s.flowerBox;
            m.frameMaterial = s.frameMaterial; m.glassMaterial = s.glassMaterial; m.leafMaterial = s.leafMaterial;
            m.handleMaterial = s.handleMaterial; m.shutterMaterial = s.shutterMaterial;
        }

        public static void Apply(WallStyle s, BuilderWall w)
        {
            Undo.RecordObject(w, "Apply Wall Style");
            w.thickness = s.thickness; w.alignment = s.alignment; w.autoHeight = s.autoHeight; w.height = s.height;
            w.frontMaterial = s.frontMaterial != null ? s.frontMaterial : MaterialFor(s.texture);
            w.backMaterial = s.backMaterial; w.edgeMaterial = s.edgeMaterial; w.jambMaterial = s.jambMaterial;
            SetMoulding(w, MouldingPreset.Skirting, s.skirting, s);
            SetMoulding(w, MouldingPreset.Cornice, s.cornice, s);
            BuilderSystem.Refresh(w, true);
        }

        static void SetMoulding(BuilderWall w, MouldingPreset preset, bool on, WallStyle s)
        {
            string name = ObjectNames.NicifyVariableName(preset.ToString());
            BuilderMoulding found = null;
            foreach (var md in w.GetComponentsInChildren<BuilderMoulding>()) if (md.Wall == w && md.name == name) found = md;
            if (!on)
            {
                if (found != null) Undo.DestroyObjectImmediate(found.gameObject);
                return;
            }
            if (found == null) found = MouldingOps.Add(w, preset, s.mouldingSides);
            Undo.RecordObject(found, "Apply Wall Style");
            found.sides = s.mouldingSides;
            found.material = s.mouldingMaterial;
            BuilderSystem.Refresh(found, true);
        }

        /// <summary>A new style asset with the settings of an opening.</summary>
        public static OpeningStyle Capture(BuilderOpening o, string path)
        {
            var s = ScriptableObject.CreateInstance<OpeningStyle>();
            s.kind = o.kind; s.shape = o.shape; s.width = o.width; s.height = o.height; s.archRise = o.archRise; s.smoothness = o.smoothness;
            s.nicheDepth = o.nicheDepth; s.jambMaterial = o.jambMaterial;
            s.trim = o.trim; s.trimSides = o.trimSides; s.trimWidth = o.trimWidth; s.trimDepth = o.trimDepth; s.trimMaterial = o.trimMaterial;
            s.sill = o.sill; s.sillDepth = o.sillDepth; s.sillOverhang = o.sillOverhang; s.sillThickness = o.sillThickness;
            var w = o.Wall;
            if (w != null) s.sillHeight = Mathf.Max(0f, w.transform.InverseTransformPoint(o.transform.position).y + o.holeOffset.y - w.baseOffset);
            var m = o.GetComponent<BuilderOpeningModel>();
            s.model = m != null ? StyleModel.Generated : StyleModel.None;
            if (m != null)
            {
                s.modelStyle = m.style; s.columns = m.columns; s.rows = m.rows; s.frameWidth = m.frameWidth; s.frameDepth = m.frameDepth;
                s.leafDesign = m.leafDesign; s.leafPanels = m.leafPanels; s.handle = m.handle; s.threshold = m.threshold; s.shutters = m.shutters; s.flowerBox = m.flowerBox;
                s.frameMaterial = m.frameMaterial; s.glassMaterial = m.glassMaterial; s.leafMaterial = m.leafMaterial;
                s.handleMaterial = m.handleMaterial; s.shutterMaterial = m.shutterMaterial;
            }
            AssetDatabase.CreateAsset(s, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            return s;
        }

        public static WallStyle Capture(BuilderWall w, string path)
        {
            var s = ScriptableObject.CreateInstance<WallStyle>();
            s.thickness = w.thickness; s.alignment = w.alignment; s.autoHeight = w.autoHeight; s.height = w.height;
            s.frontMaterial = w.frontMaterial; s.texture = w.frontMaterial != null ? w.frontMaterial.mainTexture as Texture2D : null; s.backMaterial = w.backMaterial; s.edgeMaterial = w.edgeMaterial; s.jambMaterial = w.jambMaterial;
            foreach (var md in w.GetComponentsInChildren<BuilderMoulding>())
            {
                if (md.Wall != w) continue;
                if (md.anchor == MouldingAnchor.Top) s.cornice = true; else s.skirting = true;
                s.mouldingSides = md.sides;
                s.mouldingMaterial = md.material;
            }
            AssetDatabase.CreateAsset(s, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            return s;
        }

        /// <summary>A material showing the texture (made once, next to the styles), or null.</summary>
        public static Material MaterialFor(Texture2D texture)
        {
            if (texture == null) return null;
            const string folder = "Assets/BasicBuilderStyles/Materials";
            string path = $"{folder}/{texture.name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            UvTestScene.EnsureFolder(folder);
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var baseMat = probe.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(probe);
            m = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
            m.name = texture.name;
            m.mainTexture = texture;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            AssetDatabase.CreateAsset(m, path);
            AssetDatabase.SaveAssets();
            return m;
        }

        public static List<T> All<T>() where T : Object
        {
            var l = new List<T>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                var a = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (a != null) l.Add(a);
            }
            return l;
        }
    }
}
