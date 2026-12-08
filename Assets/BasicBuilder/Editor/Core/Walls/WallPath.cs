using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// A wall's path measured along its centre line: station s (metres from the start) and a lateral offset x
    /// (positive = right / front side) map to a point. Between two path nodes the wall is straight (arcs are
    /// already split into short straight pieces), so every face strip between nodes is flat.
    /// On a straight piece a station is a line square to the wall: front and back points of one station face each
    /// other, so openings go straight through. Only the node stations themselves follow the mitre of a sharp
    /// corner. Pieces of a rounded corner keep the radial lines of the arc.
    /// </summary>
    internal sealed class WallPath
    {
        public readonly List<SweepFrame> frames;
        public readonly bool closed;
        /// <summary>Station of every node; a closed path repeats the first node at the end (station = length).</summary>
        public readonly float[] stations;
        readonly Dictionary<float, float[]> trackLengths = new Dictionary<float, float[]>();
        /// <summary>Per piece: straight (both ends square to it or sharp), so stations map square to the wall.</summary>
        readonly bool[] straight;

        public WallPath(IReadOnlyList<Node2> nodes, bool closed, Vector2? startCap = null, Vector2? endCap = null)
        {
            this.closed = closed && nodes.Count >= 3;
            frames = Frames.FromPlan(nodes, this.closed, 0f, this.closed ? null : startCap, this.closed ? null : endCap);
            int m = frames.Count + (this.closed ? 1 : 0);
            stations = new float[m];
            for (int i = 1; i < m; i++)
                stations[i] = stations[i - 1] + (Frame(i).origin - Frame(i - 1).origin).magnitude;
            straight = new bool[Mathf.Max(0, m - 1)];
            for (int p = 0; p < straight.Length; p++)
            {
                Vector3 n = FaceNormal(p);
                bool Square(int i) => IsHard(i) || Vector3.Dot(Frame(i).right.normalized, n) > 0.99999f;
                straight[p] = Square(p) && Square(p + 1);
            }
        }

        public int NodeCount => stations.Length;
        public int PieceCount => Mathf.Max(0, stations.Length - 1);
        public float Length => stations.Length > 0 ? stations[stations.Length - 1] : 0f;
        public SweepFrame Frame(int i) => frames[i % frames.Count];

        /// <summary>A sharp node: faces before and after it have their own normals (open ends count as sharp).</summary>
        public bool IsHard(int i) => Frame(i).hard || !closed && (i == 0 || i == stations.Length - 1);

        /// <summary>The piece (between node p and p + 1) that contains station s.</summary>
        public int Piece(float s)
        {
            int lo = 0, hi = PieceCount - 1;
            if (hi < 0) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (stations[mid] <= s) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        public Vector3 NodePoint(int i, float x) => Frame(i).Point(new Vector2(x, 0f));

        float Fraction(int p, float s)
        {
            float len = stations[p + 1] - stations[p];
            return len > 1e-9f ? Mathf.Clamp01((s - stations[p]) / len) : 0f;
        }

        /// <summary>Point at station s, lateral offset x, height y (path space).</summary>
        public Vector3 Position(float s, float x, float y)
        {
            if (PieceCount == 0) return NodePoint(0, x) + Vector3.up * y;
            int p = Piece(s);
            return OnPiece(p, s, x) + Vector3.up * y;
        }

        /// <summary>
        /// The point of station s at offset x on piece p. Straight pieces: square to the wall, except the node
        /// stations, which sit on the corner's mitre (points that would pass the mitre stop on it).
        /// </summary>
        Vector3 OnPiece(int p, float s, float x)
        {
            Vector3 na = NodePoint(p, x), nb = NodePoint(p + 1, x);
            if (!straight[p]) return Vector3.LerpUnclamped(na, nb, Fraction(p, s));
            float len = stations[p + 1] - stations[p], along = s - stations[p];
            if (along <= 1e-6f) return na;
            if (along >= len - 1e-6f) return nb;
            Vector3 a = Frame(p).origin, d = Direction(p);
            float startX = Vector3.Dot(na - a, d), endX = len + Vector3.Dot(nb - Frame(p + 1).origin, d);
            if (along <= startX) return na;
            if (along >= endX) return nb;
            return a + d * along + FaceNormal(p) * x;
        }

        /// <summary>
        /// How far from its sharp ends an opening must stay on piece p, so its reveal is square to the wall on both
        /// faces (the inside of a corner is shorter than the centre line).
        /// </summary>
        public void CornerClearance(int p, float xFront, float xBack, out float start, out float end)
        {
            start = end = 0f;
            if (p < 0 || p >= PieceCount || !straight[p]) return;
            Vector3 d = Direction(p);
            foreach (float x in new[] { xFront, xBack })
            {
                start = Mathf.Max(start, Vector3.Dot(NodePoint(p, x) - Frame(p).origin, d));
                end = Mathf.Max(end, -Vector3.Dot(NodePoint(p + 1, x) - Frame(p + 1).origin, d));
            }
        }

        /// <summary>Length measured along the line at lateral offset x, from the start to station s (exact on every piece).</summary>
        public float TrackLength(float s, float x)
        {
            if (!trackLengths.TryGetValue(x, out var cum))
            {
                cum = new float[stations.Length];
                for (int i = 1; i < cum.Length; i++) cum[i] = cum[i - 1] + (NodePoint(i, x) - NodePoint(i - 1, x)).magnitude;
                trackLengths.Add(x, cum);
            }
            if (PieceCount == 0) return 0f;
            int p = Piece(s);
            if (!straight[p]) return Mathf.LerpUnclamped(cum[p], cum[p + 1], Fraction(p, s));
            Vector3 q = OnPiece(p, s, x) - NodePoint(p, x);
            q.y = 0f;
            return cum[p] + q.magnitude;
        }

        public Vector3 Direction(int piece)
        {
            Vector3 d = Frame(piece + 1).origin - Frame(piece).origin;
            d.y = 0f;
            return d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.forward;
        }

        /// <summary>Front-side normal of a piece's flat faces.</summary>
        public Vector3 FaceNormal(int piece) => Vector3.Cross(Vector3.up, Direction(piece)).normalized;

        /// <summary>Smooth front-side normal at station s on piece p (sharp nodes take the piece's own normal).</summary>
        public Vector3 Normal(float s, int p)
        {
            if (PieceCount == 0) return Frame(0).right;
            p = Mathf.Clamp(p, 0, PieceCount - 1);
            Vector3 n0 = IsHard(p) ? FaceNormal(p) : Frame(p).right.normalized;
            Vector3 n1 = IsHard(p + 1) ? FaceNormal(p) : Frame(p + 1).right.normalized;
            return Slerp(n0, n1, Fraction(p, s));
        }

        /// <summary>Spherical interpolation between two unit vectors (managed, so the mesher runs outside the editor too).</summary>
        static Vector3 Slerp(Vector3 a, Vector3 b, float t)
        {
            float dot = Mathf.Clamp(Vector3.Dot(a, b), -1f, 1f);
            float theta = Mathf.Acos(dot);
            if (theta < 1e-4f) return Vector3.Lerp(a, b, t).normalized;
            float sin = Mathf.Sin(theta);
            return (a * (Mathf.Sin((1f - t) * theta) / sin) + b * (Mathf.Sin(t * theta) / sin)).normalized;
        }

        /// <summary>Direction of travel at station s.</summary>
        public Vector3 Tangent(float s)
        {
            int p = Piece(s);
            return Vector3.Cross(Normal(s, p), Vector3.up).normalized;
        }

        /// <summary>True when s is (within eps) the station of a sharp node.</summary>
        public bool AtHardNode(float s, float eps = 1e-5f)
        {
            for (int i = 0; i < stations.Length; i++)
                if (Mathf.Abs(stations[i] - s) < eps && IsHard(i)) return true;
            return false;
        }

        /// <summary>Stations of the sharp nodes strictly between s0 and s1.</summary>
        public bool HasHardNodeInside(float s0, float s1, float eps = 1e-4f)
        {
            for (int i = 0; i < stations.Length; i++)
                if (stations[i] > s0 + eps && stations[i] < s1 - eps && IsHard(i)) return true;
            return false;
        }

        /// <summary>Nearest station on the line at lateral offset x for a point in path space (its height is ignored).</summary>
        public float Project(Vector3 p, float x, out float lateral)
        {
            float best = float.MaxValue, bestS = 0f;
            lateral = 0f;
            var q = new Vector2(p.x, p.z);
            for (int i = 0; i < PieceCount; i++)
            {
                Vector3 a3 = NodePoint(i, x), b3 = NodePoint(i + 1, x);
                Vector2 a = new Vector2(a3.x, a3.z), b = new Vector2(b3.x, b3.z), ab = b - a;
                float t = ab.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude) : 0f;
                Vector2 on = a + ab * t;
                float sAt = Mathf.Lerp(stations[i], stations[i + 1], t);
                if (straight[i])
                {
                    // square stations: the station is the distance along the centre line
                    Vector3 o = Frame(i).origin, dir = Direction(i);
                    float len = stations[i + 1] - stations[i];
                    sAt = stations[i] + Mathf.Clamp(Vector2.Dot(q - new Vector2(o.x, o.z), new Vector2(dir.x, dir.z)), 0f, len);
                    Vector3 p3 = OnPiece(i, sAt, x);
                    on = new Vector2(p3.x, p3.z);
                }
                float d = (on - q).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    bestS = sAt;
                    Vector3 n = FaceNormal(i);
                    lateral = Vector2.Dot(q - on, new Vector2(n.x, n.z));
                }
            }
            return bestS;
        }

        /// <summary>
        /// The first hit of a ray (path space) on the wall's front or back face between bottom and top.
        /// side: +1 front, -1 back.
        /// </summary>
        public bool Raycast(Ray ray, float xFront, float xBack, float bottom, float top, out float s, out float y, out int side, out float distance)
        {
            s = y = 0f; side = 1; distance = float.MaxValue;
            bool any = false;
            for (int i = 0; i < PieceCount; i++)
                for (int k = 0; k < 2; k++)
                {
                    float x = k == 0 ? xFront : xBack;
                    Vector3 a = NodePoint(i, x), b = NodePoint(i + 1, x);
                    Vector3 n = FaceNormal(i);
                    float denom = Vector3.Dot(ray.direction, n);
                    if (Mathf.Abs(denom) < 1e-6f) continue;
                    float t = Vector3.Dot(a - ray.origin, n) / denom;
                    if (t <= 0f || t >= distance) continue;
                    Vector3 h = ray.origin + ray.direction * t;
                    Vector3 ab = b - a;
                    ab.y = 0f;
                    float f = ab.sqrMagnitude > 1e-12f ? Vector3.Dot(h - a, ab) / ab.sqrMagnitude : 0f;
                    if (f < 0f || f > 1f || h.y < bottom || h.y > top) continue;
                    any = true;
                    distance = t;
                    s = Mathf.Lerp(stations[i], stations[i + 1], f);
                    if (straight[i])
                    {
                        Vector3 o = Frame(i).origin;
                        s = stations[i] + Mathf.Clamp(Vector3.Dot(h - o, Direction(i)), 0f, stations[i + 1] - stations[i]);
                    }
                    y = h.y;
                    side = k == 0 ? 1 : -1;
                }
            return any;
        }
    }
}
