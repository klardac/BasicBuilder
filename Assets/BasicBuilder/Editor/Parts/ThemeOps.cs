using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>A building's theme: which of its materials a part's empty material field takes.</summary>
    internal static class ThemeOps
    {
        /// <summary>The theme's material for a part's field, or null (no theme, or none for this field).</summary>
        public static Material For(Component part, string field)
        {
            var b = part != null ? part.GetComponentInParent<Building>(true) : null;
            var t = b != null ? b.theme : null;
            if (t == null) return null;
            return (part, field) switch
            {
                (BuilderWall w, "frontMaterial") => Faces(w, true) ? t.wallOutside : t.wallInside,
                (BuilderWall w, "backMaterial") => Faces(w, false) ? t.wallOutside : t.wallInside,
                (BuilderWall _, "edgeMaterial") => t.wallEdge,
                (BuilderWall _, "jambMaterial") => t.reveal,
                (BuilderOpening _, "jambMaterial") => t.reveal,
                (BuilderOpening _, "trimMaterial") => t.trim,
                (BuilderOpeningModel _, "frameMaterial") => t.frame,
                (BuilderOpeningModel _, "glassMaterial") => t.glass,
                (BuilderOpeningModel _, "leafMaterial") => t.door,
                (BuilderOpeningModel _, "shutterMaterial") => t.door,
                (BuilderMoulding _, "material") => t.trim,
                (BuilderFloor _, "topMaterial") => t.floor,
                (BuilderFloor _, "edgeMaterial") => t.floorEdge,
                (BuilderFloor _, "bottomMaterial") => t.ceiling,
                (BuilderRoof _, "roofMaterial") => t.roof,
                (BuilderRoof _, "undersideMaterial") => t.ceiling,
                (BuilderRoof _, "edgeMaterial") => t.eaves,
                (BuilderRoof _, "gutterMaterial") => t.eaves,
                (BuilderRoof _, "gableMaterial") => t.wallOutside,
                (BuilderRoofWindow _, "frameMaterial") => t.frame,
                (BuilderRoofWindow _, "glassMaterial") => t.glass,
                (BuilderChimney _, "material") => t.wallOutside,
                (BuilderChimney _, "capMaterial") => t.trim,
                (BuilderStairs _, "stepMaterial") => t.stairs,
                (BuilderSpiralStairs _, "stepMaterial") => t.stairs,
                (BuilderSpiralStairs _, "railingMaterial") => t.railing,
                (BuilderRailing _, "railMaterial") => t.railing,
                (BuilderColumn _, "material") => t.column,
                _ => null,
            };
        }

        /// <summary>A closed wall's front (or back) faces out of the room; a room's walls face out at the front, cut or not.</summary>
        static bool Faces(BuilderWall w, bool front) =>
            w.closed && w.points.Count >= 3 ? PlanOps.Area(w.points) > 0f == front : front && w.transform.parent != null && w.transform.parent.GetComponent<BuilderRoom>() != null;

        /// <summary>The part's own material, else the theme's for that field, else the first that is there.</summary>
        public static Material Pick(Component part, string field, Material own, params Material[] others)
        {
            if (own != null) return own;
            var themed = For(part, field);
            return themed != null ? themed : others.FirstOrDefault(m => m != null);
        }

        /// <summary>Takes the materials given by hand off the building's parts wherever its theme has one. One undo step. Returns how many.</summary>
        public static int UseEverywhere(Building b)
        {
            int cleared = 0;
            Undo.IncrementCurrentGroup();
            foreach (var c in b.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (c == null || c.GetType().Namespace != "BasicBuilder") continue;
                var so = new SerializedObject(c);
                var p = so.GetIterator();
                for (bool enter = true; p.NextVisible(enter); enter = false)
                    if (p.propertyType == SerializedPropertyType.ObjectReference && p.objectReferenceValue is Material && For(c, p.name) != null)
                    {
                        p.objectReferenceValue = null;
                        cleared++;
                    }
                so.ApplyModifiedProperties();
            }
            Undo.SetCurrentGroupName("Use The Theme Everywhere");
            BuilderSystem.MarkDirty(b);
            return cleared;
        }
    }
}
