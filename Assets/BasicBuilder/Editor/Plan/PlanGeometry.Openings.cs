using System.Globalization;
using System.Text;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    // M3.3: the generated windows and doors of 3.0 openings, made by 2.43's opening model mesher as pieces of the building's
    // mesh (shared like the walls; no object per window)
    internal static partial class PlanGeometry
    {
        /// <summary>Segments per quarter circle of an opening's round top (2.43's 4 when not set).</summary>
        public static int Segments(PlanOpening o) => o.smoothness > 0 ? o.smoothness : 4;

        /// <summary>
        /// The generated model of an opening in its own space (x along the wall, y up from the hole's bottom, z out of the face it
        /// faces, the origin in the wall's middle), and that space in the building (<paramref name="at"/>, <paramref name="turn"/>).
        /// Null when it has none.
        /// </summary>
        public static OpeningModelSpec OpeningModel(BuildingPlan p, PlanOpening o, out Vector3 at, out Quaternion turn)
        {
            at = Vector3.zero; turn = Quaternion.identity;
            if (o.fill != OpeningFill.Generated || o.kind == OpeningKind.Niche) return null;
            var w = BuildingPlanOps.Wall(p, o.wall);
            int e = w == null ? -1 : BuildingPlanOps.EdgeStart(w, o.edge);
            if (e < 0) return null;
            Vector2 a = w.corners[e].position, b = w.corners[(e + 1) % w.corners.Count].position;
            float len = Vector2.Distance(a, b);
            if (len < 1e-6f) return null;
            var along = new Vector3(b.x - a.x, 0f, b.y - a.y) / len;
            var normal = Vector3.Cross(Vector3.up, along); // the front face's side
            float t = Mathf.Max(0.01f, w.thickness);
            bool door = o.kind == OpeningKind.Door;
            at = new Vector3(a.x, PlanPicking.WallBottom(p, w) + (door ? 0f : o.bottom), a.y) + normal * PlanOps.CenterOffset(w.alignment, t) + along * o.along;
            turn = Quaternion.LookRotation(o.faceBack ? -normal : normal, Vector3.up);
            var m = o.model;
            bool trimOut = o.trim && o.trimSides != TrimSides.Inside;
            return new OpeningModelSpec
            {
                shape = o.shape,
                door = door,
                x0 = -o.width * 0.5f, x1 = o.width * 0.5f, y0 = 0f, y1 = o.height,
                rise = o.archRise,
                quarterSegments = Segments(o),
                style = m.style,
                frameWidth = Mathf.Max(0.01f, m.frameWidth),
                frameDepth = Mathf.Min(Mathf.Max(0.01f, m.frameDepth), t),
                z = m.offset,
                barWidth = Mathf.Max(0.005f, m.barWidth),
                glass = Mathf.Max(0.002f, m.glassThickness),
                leaf = Mathf.Max(0.01f, m.leafThickness),
                threshold = door ? Mathf.Clamp(m.threshold, 0f, o.height * 0.25f) : 0f,
                columns = Mathf.Max(1, m.columns),
                rows = Mathf.Max(1, m.rows),
                leaves = m.leaves,
                design = m.leafDesign,
                panels = Mathf.Clamp(m.leafPanels, 1, 6),
                handle = m.handle,
                shutters = m.shutters,
                flowerBox = m.flowerBox,
                face = t * 0.5f,
                beside = trimOut ? o.trimWidth : 0f,
                below = o.sill ? o.sillThickness : trimOut ? o.trimWidth : 0f,
            };
        }

        /// <summary>The model's five slots (frame, glass, leaf, handle, shutters), empty ones as 2.43 fills them: the theme, else the frame's.</summary>
        public static Material[] OpeningModelMaterials(BuildingPlan p, PlanOpening o)
        {
            var m = o.model;
            var theme = p.theme;
            var frame = Own(m.frameMaterial, theme != null ? theme.frame : null, BuilderSystem.DefaultMaterial(null));
            var leaf = Own(m.leafMaterial, theme != null ? theme.door : null, frame);
            return new[] { frame, Own(m.glassMaterial, theme != null ? theme.glass : null, frame), leaf, Own(m.handleMaterial, null, frame), Own(m.shutterMaterial, theme != null ? theme.door : null, leaf) };
        }

        public static string OpeningModelSignature(OpeningModelSpec s, Vector3 at, Quaternion turn, Material[] mats)
        {
            var sb = new StringBuilder(256);
            void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append('D').Append((int)s.shape).Append(s.door ? 'd' : 'w').Append(s.quarterSegments).Append(',').Append((int)s.style).Append(',');
            F(at.x); F(at.y); F(at.z); F(turn.x); F(turn.y); F(turn.z); F(turn.w);
            F(s.x0); F(s.x1); F(s.y0); F(s.y1); F(s.rise); F(s.frameWidth); F(s.frameDepth); F(s.z); F(s.barWidth); F(s.glass); F(s.leaf); F(s.threshold);
            sb.Append(s.columns).Append(',').Append(s.rows).Append(',').Append((int)s.leaves).Append((int)s.design).Append(s.panels).Append(s.handle ? 'h' : '-')
              .Append(s.shutters ? 's' : '-').Append(s.flowerBox ? 'f' : '-');
            F(s.face); F(s.beside); F(s.below);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        public static void MeshOpeningModel(MeshBuilder mb, OpeningModelSpec s, Vector3 at, Quaternion turn)
        {
            OpeningModelMesher.Build(mb, s);
            mb.Move(0, Vector3.zero, turn, at);
        }
    }
}
