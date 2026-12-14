using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Sizing, flipping, aligning and spacing openings. Openings move along their wall by the edges of their
    /// holes (not their pivots), so different models line up. One undo step per action.
    /// </summary>
    internal static class OpeningOps
    {
        /// <summary>The hole's outline in the opening's local space (for drawing).</summary>
        public static List<Vector3> Outline(BuilderOpening o)
        {
            var pts = new List<Vector3>();
            float x0 = o.holeOffset.x - o.width * 0.5f, x1 = o.holeOffset.x + o.width * 0.5f;
            float y0 = o.holeOffset.y, y1 = y0 + o.height;
            int q = Mathf.Clamp(o.smoothness, 1, 16);
            var shape = o.kind == OpeningKind.Door && o.shape == OpeningShape.Circle ? OpeningShape.Arch : o.shape;
            float cx = o.holeOffset.x, rx = o.width * 0.5f;
            if (shape == OpeningShape.Circle)
            {
                float cy = (y0 + y1) * 0.5f, ry = o.height * 0.5f;
                for (int k = 0; k <= 4 * q; k++)
                {
                    float a = 2f * Mathf.PI * k / (4 * q);
                    pts.Add(new Vector3(cx + rx * Mathf.Cos(a), cy + ry * Mathf.Sin(a), 0f));
                }
                return pts;
            }
            float rise = shape == OpeningShape.Arch ? Mathf.Min(o.archRise > 0 ? o.archRise : rx, o.height) : 0f;
            float spring = y1 - rise;
            pts.Add(new Vector3(x0, y0, 0f));
            pts.Add(new Vector3(x1, y0, 0f));
            pts.Add(new Vector3(x1, spring, 0f));
            if (rise > 0.01f)
                for (int k = 1; k <= 2 * q; k++)
                {
                    float a = Mathf.PI * k / (2 * q);
                    pts.Add(new Vector3(cx + rx * Mathf.Cos(a), spring + rise * Mathf.Sin(a), 0f));
                }
            else pts.Add(new Vector3(x0, y1, 0f));
            pts.Add(new Vector3(x0, y0, 0f));
            return pts;
        }

        /// <summary>
        /// Sizes the hole to the model under the opening: its <see cref="BuilderOpeningFrame"/> if it has one, else its
        /// renderers' bounds seen from the front. A frame set to scale to the hole leaves the hole as it is.
        /// </summary>
        public static void FitToModel(BuilderOpening o)
        {
            var t = o.transform;
            var frame = o.GetComponentInChildren<BuilderOpeningFrame>();
            if (frame != null)
            {
                if (frame.scaleToHole) { FitModelToHole(o); return; }
                var ft = frame.transform;
                Vector3 bl = t.InverseTransformPoint(ft.TransformPoint(new Vector3(-frame.size.x * 0.5f, 0f, 0f)));
                Vector3 tr = t.InverseTransformPoint(ft.TransformPoint(new Vector3(frame.size.x * 0.5f, frame.size.y, 0f)));
                Undo.RecordObject(o, "Fit Opening To Model");
                o.width = Mathf.Max(0.05f, Mathf.Abs(tr.x - bl.x));
                o.height = Mathf.Max(0.05f, Mathf.Abs(tr.y - bl.y));
                o.holeOffset = new Vector2((bl.x + tr.x) * 0.5f, Mathf.Min(bl.y, tr.y));
                BuilderSystem.MarkDirty(o);
                return;
            }
            bool any = false;
            Bounds b = default;
            foreach (var r in o.GetComponentsInChildren<Renderer>())
            {
                if (r.GetComponent<BuilderOpeningModel>() != null) continue; // a generated model follows the hole

                // local bounds, so the result does not depend on how the opening is turned in the world
                var rb = r.localBounds;
                var m = r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var p = t.InverseTransformPoint(m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? rb.min.x : rb.max.x, (i & 2) == 0 ? rb.min.y : rb.max.y, (i & 4) == 0 ? rb.min.z : rb.max.z)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            if (!any)
            {
                Debug.LogWarning($"[Basic Builder] '{o.name}' has no model to fit to.", o);
                return;
            }
            Undo.RecordObject(o, "Fit Opening To Model");
            o.width = Mathf.Max(0.05f, b.size.x);
            o.height = Mathf.Max(0.05f, b.size.y);
            o.holeOffset = new Vector2(b.center.x, b.min.y);
            BuilderSystem.MarkDirty(o);
        }

        /// <summary>
        /// A frame set to scale to the hole: the model is scaled and moved so its frame is the hole (run with every
        /// wall rebuild, so it follows the hole's size). Only the frame's own object changes, never the opening's.
        /// </summary>
        public static void FitModelToHole(BuilderOpening o)
        {
            var frame = o.GetComponentInChildren<BuilderOpeningFrame>();
            if (frame == null || !frame.scaleToHole || frame.transform == o.transform || frame.size.x <= 0f || frame.size.y <= 0f) return;
            var ft = frame.transform;
            var parent = ft.parent;
            // the hole's size and bottom middle in the frame's parent space
            Vector3 a = parent.InverseTransformPoint(o.transform.TransformPoint(new Vector3(o.holeOffset.x - o.width * 0.5f, o.holeOffset.y, 0f)));
            Vector3 c = parent.InverseTransformPoint(o.transform.TransformPoint(new Vector3(o.holeOffset.x + o.width * 0.5f, o.holeOffset.y + o.height, 0f)));
            var scale = new Vector3(Mathf.Abs(c.x - a.x) / frame.size.x, Mathf.Abs(c.y - a.y) / frame.size.y, ft.localScale.z);
            var pos = new Vector3((a.x + c.x) * 0.5f, Mathf.Min(a.y, c.y), ft.localPosition.z);
            if ((ft.localScale - scale).sqrMagnitude < 1e-10f && (ft.localPosition - pos).sqrMagnitude < 1e-10f) return;
            // derived from the hole like a mesh, so not an undo step of its own (undoing the hole brings it back)
            ft.localScale = scale;
            ft.localPosition = pos;
            EditorUtility.SetDirty(ft);
        }

        public static void Flip(BuilderOpening o)
        {
            Undo.RecordObject(o, "Flip Opening");
            o.faceBack = !o.faceBack;
            BuilderSystem.MarkDirty(o);
        }

        /// <summary>
        /// Disables a Basic Cutter "Mesh Cutter" on the object (when that package is installed), so a window prefab
        /// made for Basic Cutter can be used on Basic Builder walls without being cut twice.
        /// </summary>
        public static void DisableBasicCutter(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && mb.GetType().FullName == "BasicCutter.MeshCutter" && mb.enabled)
                {
                    Undo.RecordObject(mb, "Use With Basic Builder");
                    mb.enabled = false;
                }
        }

        // ------------------------------------------------------------------ alignment

        struct Placed
        {
            public BuilderOpening o;
            public BuilderWall wall;
            public BuilderSystem.WallInfo info;
            public OpeningSpec spec;
        }

        static List<Placed> Resolve(IEnumerable<BuilderOpening> openings)
        {
            var r = new List<Placed>();
            var infos = new Dictionary<BuilderWall, BuilderSystem.WallInfo>();
            foreach (var o in openings.Where(x => x != null).Distinct())
            {
                var w = o.Wall;
                if (w == null) continue;
                if (!infos.TryGetValue(w, out var info)) infos[w] = info = BuilderSystem.Describe(w);
                r.Add(new Placed { o = o, wall = w, info = info, spec = BuilderSystem.OpeningSpecOf(o, w, info) });
            }
            return r;
        }

        /// <summary>Moves an opening by ds along its wall and dv up (wall space).</summary>
        static void Move(Placed p, float ds, float dv, string undo)
        {
            var path = p.info.path;
            var wt = p.wall.transform;
            Vector3 local = wt.InverseTransformPoint(p.o.transform.position);
            float s = path.Project(local, p.info.spec.offset, out _) + ds;
            if (path.closed) s = Mathf.Repeat(s, path.Length);
            Vector3 target = path.Position(s, p.info.spec.offset, local.y + dv);
            Undo.RecordObject(p.o.transform, undo);
            p.o.transform.position = wt.TransformPoint(target);
        }

        static void Run(string undo, IEnumerable<BuilderOpening> openings, System.Action body)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undo);
            body();
            Undo.CollapseUndoOperations(group);
            BuilderSystem.MarkDirty(openings.Cast<Object>().ToArray());
        }

        /// <summary>edge: 0 bottoms, 1 middles, 2 tops — to the reference's (or the first one's).</summary>
        public static void AlignHeights(IEnumerable<BuilderOpening> openings, BuilderOpening reference, int edge)
        {
            var list = Resolve(openings);
            if (list.Count == 0) return;
            var refP = list.FirstOrDefault(p => p.o == reference);
            if (refP.o == null) refP = list[0];
            float Pick(OpeningSpec s) => edge == 0 ? s.v0 : edge == 2 ? s.v1 : (s.v0 + s.v1) * 0.5f;
            float target = Pick(refP.spec) + refP.wall.transform.position.y;
            Run("Align Openings", openings, () =>
            {
                foreach (var p in list)
                    if (p.o.kind != OpeningKind.Door) Move(p, 0f, target - (Pick(p.spec) + p.wall.transform.position.y), "Align Openings");
            });
        }

        /// <summary>Puts every opening's bottom this far above its wall's bottom.</summary>
        public static void SetSillHeight(IEnumerable<BuilderOpening> openings, float height)
        {
            var list = Resolve(openings);
            Run("Set Sill Height", openings, () =>
            {
                foreach (var p in list)
                    if (p.o.kind != OpeningKind.Door) Move(p, 0f, p.info.Bottom + height - p.spec.v0, "Set Sill Height");
            });
        }

        /// <summary>Keeps the outer openings of each wall and spaces the others with equal gaps.</summary>
        public static void DistributeEvenly(IEnumerable<BuilderOpening> openings)
        {
            Run("Distribute Openings", openings, () =>
            {
                foreach (var row in Resolve(openings).GroupBy(p => p.wall))
                {
                    var l = row.OrderBy(p => p.spec.s0).ToList();
                    if (l.Count < 3) continue;
                    float span = l[l.Count - 1].spec.s1 - l[0].spec.s0;
                    float widths = l.Sum(p => p.spec.s1 - p.spec.s0);
                    float gap = (span - widths) / (l.Count - 1);
                    Space(l, gap, keepLast: true);
                }
            });
        }

        /// <summary>Keeps the first opening of each wall and puts the others this far apart, edge to edge.</summary>
        public static void SetSpacing(IEnumerable<BuilderOpening> openings, float gap)
        {
            Run("Space Openings", openings, () =>
            {
                foreach (var row in Resolve(openings).GroupBy(p => p.wall))
                {
                    var l = row.OrderBy(p => p.spec.s0).ToList();
                    if (l.Count >= 2) Space(l, gap, keepLast: false);
                }
            });
        }

        static void Space(List<Placed> l, float gap, bool keepLast)
        {
            float cursor = l[0].spec.s1 + gap;
            for (int i = 1; i < l.Count; i++)
            {
                if (keepLast && i == l.Count - 1) break;
                var p = l[i];
                Move(p, cursor - p.spec.s0, 0f, "Space Openings");
                cursor += (p.spec.s1 - p.spec.s0) + gap;
            }
        }

        /// <summary>Adds a generated model (frame, glazing bars, glass or a door leaf) to the opening.</summary>
        public static BuilderOpeningModel AddModel(BuilderOpening o)
        {
            var m = o.GetComponent<BuilderOpeningModel>();
            if (m != null) return m;
            m = Undo.AddComponent<BuilderOpeningModel>(o.gameObject);
            m.style = o.kind == OpeningKind.Door ? OpeningModelStyle.Door : OpeningModelStyle.Window;
            if (o.shape != OpeningShape.Rectangle) m.columns = 1;
            BuilderSystem.Refresh(m, true);
            return m;
        }

        /// <summary>
        /// Puts an opening into a mesh that is not a Basic Builder wall: the object gets a cut target (keeping its
        /// original mesh) and a window in the middle of its bounds, facing through its thinnest side.
        /// </summary>
        public static BuilderOpening AddToMesh(GameObject target)
        {
            var mf = target.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var ct = target.GetComponent<BuilderCutTarget>() ?? Undo.AddComponent<BuilderCutTarget>(target);
            if (ct.original == null) { Undo.RecordObject(ct, "Cut Opening"); ct.original = mf.sharedMesh; }
            var b = ct.original.bounds;
            Vector3 size = Vector3.Scale(b.size, target.transform.lossyScale);
            // through the thinnest horizontal axis
            Vector3 axis = Mathf.Abs(size.x) < Mathf.Abs(size.z) ? Vector3.right : Vector3.forward;
            var go = new GameObject("Window");
            Undo.RegisterCreatedObjectUndo(go, "Cut Opening");
            go.transform.SetParent(target.transform, false);
            go.transform.localRotation = Quaternion.LookRotation(axis, Vector3.up);
            var o = go.AddComponent<BuilderOpening>();
            o.snapToWall = false;
            o.width = Mathf.Min(1.2f, Mathf.Max(0.2f, Mathf.Max(b.size.x, b.size.z) * 0.3f));
            o.height = Mathf.Min(1.3f, Mathf.Max(0.2f, b.size.y * 0.4f));
            go.transform.localPosition = new Vector3(b.center.x, b.center.y - o.height * 0.5f, b.center.z);
            BuilderSystem.Refresh(ct, true);
            Undo.SetCurrentGroupName("Cut Opening");
            Undo.CollapseUndoOperations(group);
            return o;
        }
    }
}
