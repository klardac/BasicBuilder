using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Ready-made moulding profiles.</summary>
    internal enum MouldingPreset
    {
        Skirting,
        ChairRail,
        Cornice,
        StringCourse,
    }

    /// <summary>
    /// Sweeps a moulding profile along a wall's faces. The profile (x out from the face, y up) is closed against the
    /// wall, so every run is a closed quad solid; runs stop at open wall ends and at openings, and are mitred at sharp
    /// corners. U runs along the wall, V around the profile.
    /// </summary>
    internal static class MouldingMesher
    {
        public static List<MouldingPoint> Profile(MouldingPreset p, out MouldingAnchor anchor, out float height)
        {
            anchor = MouldingAnchor.Bottom;
            height = 0f;
            switch (p)
            {
                case MouldingPreset.ChairRail:
                    height = 0.9f;
                    return new List<MouldingPoint> { new MouldingPoint(0f, 0f), new MouldingPoint(0.012f, 0f), new MouldingPoint(0.022f, 0.025f, 0.012f, 4), new MouldingPoint(0.012f, 0.05f), new MouldingPoint(0f, 0.05f) };
                case MouldingPreset.Cornice:
                    anchor = MouldingAnchor.Top;
                    return new List<MouldingPoint>
                    {
                        new MouldingPoint(0f, -0.14f), new MouldingPoint(0.015f, -0.14f), new MouldingPoint(0.015f, -0.12f),
                        new MouldingPoint(0.015f, -0.02f, 0.1f, 8), new MouldingPoint(0.12f, -0.02f), new MouldingPoint(0.12f, 0f), new MouldingPoint(0f, 0f),
                    };
                case MouldingPreset.StringCourse:
                    height = 1f;
                    return new List<MouldingPoint>
                    {
                        new MouldingPoint(0f, 0f), new MouldingPoint(0.04f, 0f, 0.01f, 2), new MouldingPoint(0.05f, 0.03f), new MouldingPoint(0.05f, 0.15f),
                        new MouldingPoint(0.06f, 0.15f), new MouldingPoint(0.06f, 0.18f), new MouldingPoint(0f, 0.18f),
                    };
                default:
                    return new List<MouldingPoint> { new MouldingPoint(0f, 0f), new MouldingPoint(0.015f, 0f), new MouldingPoint(0.015f, 0.08f), new MouldingPoint(0.008f, 0.1f), new MouldingPoint(0f, 0.1f) };
            }
        }

        /// <summary>The profile with its rounded points, counter-clockwise (x out, y up), closed against the wall.</summary>
        public static List<Node2> Section(IReadOnlyList<MouldingPoint> profile)
        {
            var pts = new List<Node2>();
            var radii = new List<float>();
            var segs = new List<int>();
            foreach (var p in profile)
            {
                var q = new Vector2(Mathf.Max(0f, p.position.x), p.position.y);
                if (pts.Count > 0 && (pts[pts.Count - 1].p - q).sqrMagnitude < 1e-12f) continue;
                pts.Add(new Node2(q));
                radii.Add(p.radius);
                segs.Add(Mathf.Max(1, p.segments));
            }
            if (pts.Count < 3) return pts;
            var r = Polyline.RoundCorners(pts, true, radii, segs);
            return Polyline.EnsureCounterClockwise(r);
        }

        /// <summary>
        /// Builds the runs. <paramref name="cuts"/> are station ranges to leave out (openings); y0 is the profile's base.
        /// </summary>
        public static int Build(MeshBuilder mb, WallPath path, float xFront, float xBack, MouldingSides sides, List<Node2> section, float y0,
            List<(float s0, float s1)> cuts, int slot, Vector2? startCap = null, Vector2? endCap = null)
        {
            if (section.Count < 3 || path.PieceCount == 0) return 0;
            int runs = 0;
            float L = path.Length;
            // the kept station ranges
            var keep = new List<(float, float)>();
            cuts.Sort((a, b) => a.s0.CompareTo(b.s0));
            float at = 0f;
            bool loop = path.closed && cuts.Count == 0;
            foreach (var c in cuts)
            {
                if (c.s0 > at + 1e-3f) keep.Add((at, Mathf.Min(c.s0, L)));
                at = Mathf.Max(at, c.s1);
            }
            if (at < L - 1e-3f) keep.Add((at, L));
            if (path.closed && cuts.Count > 0 && keep.Count > 1 && keep[0].Item1 < 1e-3f && keep[keep.Count - 1].Item2 > L - 1e-3f)
            {
                // the run through the loop's start joins its last one
                var first = keep[0];
                keep.RemoveAt(0);
                var last = keep[keep.Count - 1];
                keep[keep.Count - 1] = (last.Item1, L + first.Item2);
            }
            var profile = new SweepProfile { closed = true };
            foreach (var n in section) profile.Add(n, slot);
            foreach (int side in new[] { 1, -1 })
            {
                if (sides == MouldingSides.Front && side < 0 || sides == MouldingSides.Back && side > 0) continue;
                float x = side > 0 ? xFront : xBack;
                foreach (var (a, b) in keep)
                {
                    var nodes = new List<Node2>();
                    void Add(float st, bool hard)
                    {
                        float s = st > L ? st - L : st;
                        Vector3 p = path.Position(s, x, 0f);
                        Vector3 t = path.Tangent(s);
                        var n = new Node2(new Vector2(p.x, p.z), new Vector2(t.x, t.z), hard);
                        if (nodes.Count > 0 && (nodes[nodes.Count - 1].p - n.p).sqrMagnitude < 1e-12f) return;
                        nodes.Add(n);
                    }
                    if (loop)
                        for (int i = 0; i + 1 < path.stations.Length; i++) Add(path.stations[i], path.IsHard(i));
                    else
                    {
                        Add(a, true);
                        // the nodes inside the run, in order (a run may pass the loop's start)
                        var inside = new List<(float s, bool hard)>();
                        for (int i = 0; i < path.stations.Length; i++)
                            foreach (float s in new[] { path.stations[i], path.stations[i] + L })
                                if (s > a + 1e-4f && s < b - 1e-4f) inside.Add((s, path.IsHard(i)));
                        inside.Sort((p, q) => p.s.CompareTo(q.s));
                        foreach (var (s, hard) in inside) Add(s, hard);
                        Add(b, true);
                    }
                    if (nodes.Count < 2) continue;
                    if (side < 0)
                    {
                        // the back runs the other way, so the profile stands out of the back face
                        nodes.Reverse();
                        for (int i = 0; i < nodes.Count; i++) { var n = nodes[i]; n.tangent = -n.tangent; nodes[i] = n; }
                    }
                    if (loop) nodes = Shapes.StartAtHardNode(nodes);
                    // runs that reach a wall end are cut like the wall's end (mitred where it joins another wall)
                    Vector2? cs = a < 1e-3f ? startCap : null, ce = b > L - 1e-3f ? endCap : null;
                    if (side < 0) (cs, ce) = (ce, cs);
                    var frames = Frames.FromPlan(nodes, loop, y0, loop ? null : cs, loop ? null : ce);
                    var opt = SweepOptions.Default;
                    opt.capStart = opt.capEnd = !loop;
                    opt.capHingeEdge = 0;
                    Sweep.Build(mb, frames, loop, profile, opt);
                    runs++;
                }
            }
            return runs;
        }
    }
}
