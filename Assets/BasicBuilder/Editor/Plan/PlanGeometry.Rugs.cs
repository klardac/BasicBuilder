using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>M7.5: rugs on 3.0 floors (2.43's, kept for 2.x buildings; no furniture system), made by 2.43's rug mesher.</summary>
    internal static partial class PlanGeometry
    {
        /// <summary>The floor's top, in the building's space.</summary>
        public static float FloorTop(BuildingPlan p, PlanFloor f) => LevelOf(p, f.level).elevation + f.topOffset;

        /// <summary>The rug and its border: their own materials, else the pipeline's default (2.43's).</summary>
        public static Material[] RugMaterials(PlanRug r)
        {
            var rug = r.material != null ? r.material : BuilderSystem.DefaultMaterial(null);
            return new[] { rug, r.borderMaterial != null ? r.borderMaterial : rug };
        }

        public static string RugSignature(float top, PlanRug r, Material[] mats)
        {
            var sb = new StringBuilder(96);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("RG");
            F(r.width); F(r.depth); F(r.thickness); F(r.cornerRadius); F(r.border); F(r.at.x); F(top); F(r.at.y); F(r.rotation);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        /// <summary>The rug lying on the floor's top at its place, turned by its rotation, as 2.43's mesher makes it.</summary>
        public static void MeshRug(MeshBuilder mb, float top, PlanRug r)
        {
            float w = Mathf.Max(0.1f, r.width) * 0.5f, d = Mathf.Max(0.1f, r.depth) * 0.5f, radius = Mathf.Min(Mathf.Max(0f, r.cornerRadius), Mathf.Min(w, d));
            RoofPartMesher.Rug(mb, new List<PlanPoint>
            {
                new PlanPoint(-w, -d, radius, 8), new PlanPoint(w, -d, radius, 8), new PlanPoint(w, d, radius, 8), new PlanPoint(-w, d, radius, 8),
            }, Mathf.Clamp(r.thickness, 0.002f, 0.05f), Mathf.Min(Mathf.Max(0f, r.border), Mathf.Min(w, d) - 0.05f));
            mb.Move(0, Vector3.zero, Quaternion.Euler(0f, r.rotation, 0f), new Vector3(r.at.x, top, r.at.y));
        }

        /// <summary>The rug at <paramref name="index"/>, counted floor after floor as the mesh lists them.</summary>
        public static bool RugAt(BuildingPlan p, int index, out int floor, out int k)
        {
            floor = k = -1;
            if (index < 0) return false;
            for (int i = 0; i < p.floors.Count; i++)
            {
                int n = p.floors[i].rugs?.Count ?? 0;
                if (index < n) { floor = i; k = index; return true; }
                index -= n;
            }
            return false;
        }

        static bool RugPoint(BuildingPlan p, PartId id, out Vector3 at)
        {
            at = default;
            var r = BuildingPlanOps.Rug(p, id, out var f);
            if (r == null) return false;
            at = new Vector3(r.at.x, FloorTop(p, f), r.at.y);
            return true;
        }
    }
}
