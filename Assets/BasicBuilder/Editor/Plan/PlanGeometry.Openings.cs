using System.Collections.Generic;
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
                // Interactive: the leaves are objects of their own (M4.5), the frame and threshold stay in the building's mesh
                separateLeaves = Interactive(o),
                columns = Mathf.Max(1, m.columns),
                rows = Mathf.Max(1, m.rows),
                leaves = m.leaves,
                design = m.leafDesign,
                panels = Mathf.Clamp(m.leafPanels, 1, 6),
                handle = m.handle,
                shutters = m.shutters,
                flowerBox = m.flowerBox,
                sash = m.style == OpeningModelStyle.Window ? Mathf.Clamp(m.sashAngle, 0f, 120f) : 0f,
                sashOut = m.swingsOut,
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
            sb.Append(s.separateLeaves ? 'L' : '-').Append(s.columns).Append(',').Append(s.rows).Append(',').Append((int)s.leaves).Append((int)s.design).Append(s.panels).Append(s.handle ? 'h' : '-')
              .Append(s.shutters ? 's' : '-').Append(s.flowerBox ? 'f' : '-').Append(s.sashOut ? 'o' : 'i');
            F(s.sash);
            F(s.face); F(s.beside); F(s.below);
            Materials(sb, mats);
            sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
            return sb.ToString();
        }

        /// <summary>A generated door whose leaves open (objects of their own).</summary>
        public static bool Interactive(PlanOpening o) =>
            o.fill == OpeningFill.Generated && o.kind == OpeningKind.Door && CanOpen(o.model) && o.model.doorMode == DoorMode.Interactive;

        /// <summary>A model with a leaf to open: a door, or a glass door (its glazing the leaf).</summary>
        public static bool CanOpen(PlanOpeningModel m) => m.style == OpeningModelStyle.Door || m.style == OpeningModelStyle.GlassDoor;

        /// <summary>Why a door asked to be Interactive cannot open (null when it can, or is not asked to).</summary>
        public static string NotInteractive(PlanOpening o)
        {
            if (o.kind != OpeningKind.Door || o.model.doorMode != DoorMode.Interactive) return null;
            if (o.fill != OpeningFill.Generated) return "Only a generated model opens: a passage has no leaf, and your own prefab opens as you make it.";
            if (!CanOpen(o.model)) return "A Window model has no leaf to open: choose the Door or Glass Door style.";
            return null;
        }

        public static float OpenAngle(PlanOpeningModel m) => m.openAngle > 0f ? m.openAngle : 90f;
        public static float OpenDuration(PlanOpeningModel m) => m.openDuration > 0f ? m.openDuration : 0.6f;

        /// <summary>One leaf of an Interactive door: its mesh made about its hinge, where that hinge is, and how it turns open.</summary>
        internal sealed class Leaf
        {
            public int index;
            public bool hingeLeft;
            /// <summary>The hinge in the opening's space (x along, y up from the hole's bottom, z out of the face it faces).</summary>
            public Vector3 pivot;
            /// <summary>+1 or -1: the way it turns about up to open.</summary>
            public float direction;
            /// <summary>The leaf alone (not its handles), about its hinge: its collider.</summary>
            public Bounds box;
            public List<Vector2> outline;
            public float z0, z1;
            public OpeningModelSpec spec;
            /// <summary>Its geometry and materials only (not where it is, nor how far open): the same leaf shares one mesh.</summary>
            public string signature;
        }

        /// <summary>The leaves of an Interactive door (none for any other opening), as 2.43's openable door model makes them.</summary>
        public static List<Leaf> Leaves(BuildingPlan p, PlanOpening o, Material[] mats)
        {
            var list = new List<Leaf>();
            if (!Interactive(o)) return list;
            var s = OpeningModel(p, o, out _, out _);
            if (s == null) return list;
            // a glass door's leaf: its pane in a slim frame, with a handle to take it by
            if (o.model.style == OpeningModelStyle.GlassDoor) { s = s.Clone(); s.handle = true; }
            float side = o.model.swingsOut ? 1f : -1f;
            float zHinge = s.z + side * s.leaf * 0.5f;
            var leaves = OpeningModelMesher.Leaves(s, o.model.leaves);
            for (int i = 0; i < leaves.Count; i++)
            {
                var (outline, hinge, hingeLeft) = leaves[i];
                var pivot = new Vector3(hinge, s.y0, zHinge);
                var flat = outline.ConvertAll(q => q - new Vector2(pivot.x, pivot.y));
                float z0 = s.z - s.leaf * 0.5f - zHinge, z1 = s.z + s.leaf * 0.5f - zHinge;
                var box = new Bounds(new Vector3(flat[0].x, flat[0].y, z0), Vector3.zero);
                foreach (var q in flat) { box.Encapsulate(new Vector3(q.x, q.y, z0)); box.Encapsulate(new Vector3(q.x, q.y, z1)); }
                var sb = new StringBuilder(256);
                void F(float v) => sb.Append(v.ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append("Leaf").Append(hingeLeft ? 'l' : 'r').Append((int)s.style).Append((int)s.design).Append(s.panels).Append(s.handle ? 'h' : '-').Append(',');
                foreach (var q in flat) { F(q.x); F(q.y); }
                F(z0); F(z1); F(s.glass);
                Materials(sb, mats);
                sb.Append(BuilderSystem.GeometryVersionId).Append(Version);
                list.Add(new Leaf
                {
                    index = i, hingeLeft = hingeLeft, pivot = pivot, box = box, outline = flat, z0 = z0, z1 = z1, spec = s,
                    // turning about up: a leaf reaching right of its hinge swings to +z (the front) for a negative angle (as 2.43's)
                    direction = (hingeLeft ? -1f : 1f) * side,
                    signature = sb.ToString(),
                });
            }
            return list;
        }

        public static void MeshLeaf(MeshBuilder mb, Leaf l) => OpeningModelMesher.Leaf(mb, l.outline, l.z0, l.z1, l.spec, l.hingeLeft);

        public static void MeshOpeningModel(MeshBuilder mb, OpeningModelSpec s, Vector3 at, Quaternion turn)
        {
            OpeningModelMesher.Build(mb, s);
            mb.Move(0, Vector3.zero, turn, at);
        }
    }
}
