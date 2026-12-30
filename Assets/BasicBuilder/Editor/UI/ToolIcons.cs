using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Basic Builder's own icons for the toolbar and the Quick Actions: line drawings in a unit square (y up), drawn once into
    /// small textures in the editor's ink colour.
    /// </summary>
    internal static class ToolIcons
    {
        const int Size = 64;
        const float Stroke = 0.07f;
        static readonly Dictionary<string, Texture2D> made = new Dictionary<string, Texture2D>();

        static Vector2[] P(params float[] xy)
        {
            var r = new Vector2[xy.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = new Vector2(xy[2 * i], xy[2 * i + 1]);
            return r;
        }

        static Vector2[] Arc(float cx, float cy, float rx, float ry, float from, float to, int n = 14)
        {
            var r = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)n) * Mathf.Deg2Rad;
                r[i] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            return r;
        }

        static Vector2[] Box(float x0, float y0, float x1, float y1) => P(x0, y0, x1, y0, x1, y1, x0, y1, x0, y0);

        static Vector2[][] L(params Vector2[][] lines) => lines;

        static Vector2[][] Join(params Vector2[][][] parts)
        {
            var l = new List<Vector2[]>();
            foreach (var p in parts) l.AddRange(p);
            return l.ToArray();
        }

        /// <summary>Lines moved and scaled: into the box (x0, y0) to (x1, y1) of the unit square.</summary>
        static Vector2[][] Into(Vector2[][] lines, float x0, float y0, float x1, float y1)
        {
            var r = new Vector2[lines.Length][];
            for (int i = 0; i < lines.Length; i++)
            {
                r[i] = new Vector2[lines[i].Length];
                for (int j = 0; j < lines[i].Length; j++) r[i][j] = new Vector2(Mathf.Lerp(x0, x1, lines[i][j].x), Mathf.Lerp(y0, y1, lines[i][j].y));
            }
            return r;
        }

        /// <summary>An arrow round an ellipse, from one angle to another (degrees), with a head (a V) at both ends.</summary>
        static Vector2[][] TurnArrow(float cx, float cy, float rx, float ry, float from, float to)
        {
            var arc = Arc(cx, cy, rx, ry, from, to, 18);
            Vector2 Turn(Vector2 v, float deg) { float a = deg * Mathf.Deg2Rad; return new Vector2(v.x * Mathf.Cos(a) - v.y * Mathf.Sin(a), v.x * Mathf.Sin(a) + v.y * Mathf.Cos(a)); }
            Vector2[] Head(Vector2 tip, Vector2 inward)
            {
                Vector2 b = inward.normalized * 0.11f, l = Turn(b, 38f), r = Turn(b, -38f);
                return P(tip.x + l.x, tip.y + l.y, tip.x, tip.y, tip.x + r.x, tip.y + r.y);
            }
            return L(arc, Head(arc[arc.Length - 1], arc[arc.Length - 3] - arc[arc.Length - 1]), Head(arc[0], arc[2] - arc[0]));
        }

        static Vector2[][] Plus(float x, float y, float s = 0.13f) => L(P(x - s, y, x + s, y), P(x, y - s, x, y + s));

        static readonly Vector2[][] HouseLines = L(P(0.12f, 0.5f, 0.5f, 0.88f, 0.88f, 0.5f), Box(0.2f, 0.08f, 0.8f, 0.55f), P(0.42f, 0.08f, 0.42f, 0.34f, 0.58f, 0.34f, 0.58f, 0.08f));
        static readonly Vector2[][] RoofLines = L(P(0.06f, 0.3f, 0.5f, 0.82f, 0.94f, 0.3f), P(0.18f, 0.3f, 0.18f, 0.12f, 0.82f, 0.12f, 0.82f, 0.3f));
        static readonly Vector2[][] WindowLines = L(Box(0.2f, 0.12f, 0.8f, 0.88f), P(0.5f, 0.12f, 0.5f, 0.88f), P(0.2f, 0.5f, 0.8f, 0.5f));
        /// <summary>A slab seen from above at an angle: a box flattened top to bottom (its top, its two front sides).</summary>
        static Vector2[][] Slab(float cx, float cy, float hw, float hd, float t) => L(
            P(cx, cy + hd, cx + hw, cy, cx, cy - hd, cx - hw, cy, cx, cy + hd),
            P(cx - hw, cy, cx - hw, cy - t, cx, cy - hd - t, cx + hw, cy - t, cx + hw, cy),
            P(cx, cy - hd, cx, cy - hd - t));

        static readonly Vector2[][] FloorLines = Slab(0.5f, 0.56f, 0.44f, 0.22f, 0.16f);
        static readonly Vector2[][] RailingLines = L(P(0.06f, 0.78f, 0.94f, 0.78f), P(0.1f, 0.12f, 0.1f, 0.78f), P(0.9f, 0.12f, 0.9f, 0.78f), P(0.36f, 0.2f, 0.36f, 0.78f), P(0.64f, 0.2f, 0.64f, 0.78f), P(0.06f, 0.2f, 0.94f, 0.2f));
        static readonly Vector2[][] ColumnLines = L(P(0.26f, 0.88f, 0.74f, 0.88f), P(0.32f, 0.8f, 0.68f, 0.8f), P(0.36f, 0.8f, 0.36f, 0.2f), P(0.64f, 0.8f, 0.64f, 0.2f), P(0.32f, 0.2f, 0.68f, 0.2f), P(0.24f, 0.12f, 0.76f, 0.12f));
        static readonly Vector2[][] StairLines = L(P(0.1f, 0.12f, 0.1f, 0.3f, 0.3f, 0.3f, 0.3f, 0.5f, 0.5f, 0.5f, 0.5f, 0.7f, 0.7f, 0.7f, 0.7f, 0.88f, 0.9f, 0.88f, 0.9f, 0.12f, 0.1f, 0.12f));
        static readonly Vector2[][] MirrorLines = L(P(0.5f, 0.06f, 0.5f, 0.16f), P(0.5f, 0.28f, 0.5f, 0.4f), P(0.5f, 0.52f, 0.5f, 0.64f), P(0.5f, 0.76f, 0.5f, 0.94f),
            P(0.4f, 0.2f, 0.4f, 0.8f, 0.08f, 0.2f, 0.4f, 0.2f), P(0.6f, 0.2f, 0.6f, 0.8f, 0.92f, 0.2f, 0.6f, 0.2f));
        static readonly Vector2[][] ArrayLines = L(Box(0.08f, 0.56f, 0.32f, 0.86f), Box(0.38f, 0.56f, 0.62f, 0.86f), Box(0.68f, 0.56f, 0.92f, 0.86f), Box(0.08f, 0.14f, 0.32f, 0.44f), Box(0.38f, 0.14f, 0.62f, 0.44f), Box(0.68f, 0.14f, 0.92f, 0.44f));
        static readonly Vector2[][] BakeLines = L(P(0.5f, 0.92f, 0.88f, 0.72f, 0.5f, 0.52f, 0.12f, 0.72f, 0.5f, 0.92f), P(0.12f, 0.72f, 0.12f, 0.3f, 0.5f, 0.1f, 0.88f, 0.3f, 0.88f, 0.72f), P(0.5f, 0.52f, 0.5f, 0.1f));
        static readonly Vector2[][] RefreshLines = L(Arc(0.5f, 0.5f, 0.34f, 0.34f, 30f, 300f), P(0.79f, 0.67f, 0.8f, 0.86f), P(0.79f, 0.67f, 0.62f, 0.7f));
        static readonly Vector2[][] SphereLines = L(Arc(0.5f, 0.5f, 0.38f, 0.38f, 0f, 360f, 24), Arc(0.5f, 0.5f, 0.38f, 0.13f, 180f, 360f), Arc(0.38f, 0.62f, 0.1f, 0.1f, 100f, 190f, 6));
        static readonly Vector2[][] RugLines = L(Box(0.16f, 0.24f, 0.84f, 0.76f), Box(0.26f, 0.34f, 0.74f, 0.66f), P(0.06f, 0.32f, 0.16f, 0.32f), P(0.06f, 0.5f, 0.16f, 0.5f), P(0.06f, 0.68f, 0.16f, 0.68f), P(0.84f, 0.32f, 0.94f, 0.32f), P(0.84f, 0.5f, 0.94f, 0.5f), P(0.84f, 0.68f, 0.94f, 0.68f));

        /// <summary>Every icon by its name.</summary>
        internal static readonly Dictionary<string, Vector2[][]> Drawings = new Dictionary<string, Vector2[][]>
        {
            ["house"] = HouseLines,
            ["room"] = L(Box(0.1f, 0.1f, 0.9f, 0.9f), P(0.22f, 0.22f, 0.4f, 0.22f), P(0.6f, 0.22f, 0.78f, 0.22f, 0.78f, 0.78f, 0.22f, 0.78f, 0.22f, 0.22f), P(0.4f, 0.1f, 0.4f, 0.22f), P(0.6f, 0.1f, 0.6f, 0.22f)),
            ["walls"] = L(Box(0.08f, 0.16f, 0.92f, 0.84f), P(0.08f, 0.38f, 0.92f, 0.38f), P(0.08f, 0.61f, 0.92f, 0.61f), P(0.36f, 0.16f, 0.36f, 0.38f), P(0.64f, 0.16f, 0.64f, 0.38f), P(0.5f, 0.38f, 0.5f, 0.61f), P(0.22f, 0.38f, 0.22f, 0.61f), P(0.78f, 0.38f, 0.78f, 0.61f), P(0.36f, 0.61f, 0.36f, 0.84f), P(0.64f, 0.61f, 0.64f, 0.84f)),
            ["floor"] = FloorLines,
            ["railing"] = RailingLines,
            ["openings"] = WindowLines,
            ["columns"] = ColumnLines,
            ["stairs"] = StairLines,
            ["roof"] = RoofLines,
            ["cutter"] = L(Box(0.08f, 0.2f, 0.62f, 0.8f), Arc(0.66f, 0.5f, 0.26f, 0.26f, 0f, 360f, 22)),
            ["mirror"] = MirrorLines,
            ["library"] = L(Box(0.1f, 0.12f, 0.28f, 0.86f), Box(0.32f, 0.12f, 0.5f, 0.8f), P(0.56f, 0.14f, 0.72f, 0.1f, 0.9f, 0.8f, 0.74f, 0.84f, 0.56f, 0.14f), P(0.06f, 0.12f, 0.94f, 0.12f)),
            ["lengths"] = L(P(0.08f, 0.5f, 0.92f, 0.5f), P(0.08f, 0.32f, 0.08f, 0.68f), P(0.92f, 0.32f, 0.92f, 0.68f), P(0.08f, 0.5f, 0.2f, 0.6f), P(0.08f, 0.5f, 0.2f, 0.4f), P(0.92f, 0.5f, 0.8f, 0.6f), P(0.92f, 0.5f, 0.8f, 0.4f)),
            ["rooms"] = L(Box(0.08f, 0.12f, 0.92f, 0.88f), P(0.55f, 0.12f, 0.55f, 0.88f), P(0.08f, 0.5f, 0.55f, 0.5f), P(0.18f, 0.7f, 0.42f, 0.7f), P(0.66f, 0.5f, 0.84f, 0.5f)),
            ["measure"] = L(P(0.06f, 0.36f, 0.66f, 0.94f, 0.94f, 0.66f, 0.36f, 0.06f, 0.06f, 0.36f), P(0.21f, 0.5f, 0.3f, 0.41f), P(0.36f, 0.66f, 0.49f, 0.53f), P(0.51f, 0.8f, 0.6f, 0.71f)),
            ["styles"] = L(P(0.28f, 0.08f, 0.28f, 0.9f, 0.72f, 0.9f, 0.72f, 0.08f, 0.5f, 0.28f, 0.28f, 0.08f)),
            ["bake"] = BakeLines,
            ["help"] = L(Arc(0.5f, 0.5f, 0.42f, 0.42f, 0f, 360f, 24), Arc(0.5f, 0.62f, 0.14f, 0.13f, 160f, -60f, 10), P(0.57f, 0.51f, 0.5f, 0.44f, 0.5f, 0.36f), P(0.5f, 0.24f, 0.5f, 0.2f)),
            ["add opening"] = Join(L(Box(0.08f, 0.1f, 0.58f, 0.7f), P(0.33f, 0.1f, 0.33f, 0.7f), P(0.08f, 0.4f, 0.58f, 0.4f)), Plus(0.78f, 0.78f)),
            ["moulding"] = L(P(0.12f, 0.9f, 0.12f, 0.1f, 0.88f, 0.1f), P(0.12f, 0.34f, 0.36f, 0.34f), Arc(0.36f, 0.22f, 0.12f, 0.12f, 90f, 0f, 6), P(0.48f, 0.22f, 0.48f, 0.1f)),
            ["add floor"] = Join(Slab(0.4f, 0.44f, 0.34f, 0.17f, 0.13f), Plus(0.8f, 0.8f)),
            ["materials"] = SphereLines,
            ["furniture"] = L(P(0.3f, 0.92f, 0.3f, 0.08f), P(0.3f, 0.46f, 0.76f, 0.46f, 0.76f, 0.08f), P(0.3f, 0.66f, 0.56f, 0.66f)), // M10.5: a chair from the side
            ["reverse"] = L(P(0.1f, 0.66f, 0.86f, 0.66f), P(0.7f, 0.8f, 0.86f, 0.66f, 0.7f, 0.52f), P(0.9f, 0.34f, 0.14f, 0.34f), P(0.3f, 0.48f, 0.14f, 0.34f, 0.3f, 0.2f)),
            ["hole"] = Join(Slab(0.5f, 0.56f, 0.44f, 0.22f, 0.16f), L(P(0.5f, 0.65f, 0.68f, 0.56f, 0.5f, 0.47f, 0.32f, 0.56f, 0.5f, 0.65f))),
            ["paint"] = L(Box(0.18f, 0.66f, 0.82f, 0.88f), P(0.82f, 0.77f, 0.92f, 0.77f, 0.92f, 0.54f, 0.5f, 0.54f, 0.5f, 0.42f), Box(0.45f, 0.08f, 0.55f, 0.42f)),
            ["rug"] = RugLines,
            ["fit"] = L(Box(0.3f, 0.3f, 0.7f, 0.7f), P(0.08f, 0.26f, 0.08f, 0.08f, 0.26f, 0.08f), P(0.74f, 0.08f, 0.92f, 0.08f, 0.92f, 0.26f), P(0.92f, 0.74f, 0.92f, 0.92f, 0.74f, 0.92f), P(0.26f, 0.92f, 0.08f, 0.92f, 0.08f, 0.74f)),
            ["model"] = L(Box(0.12f, 0.08f, 0.88f, 0.92f), Box(0.24f, 0.2f, 0.76f, 0.8f), P(0.5f, 0.2f, 0.5f, 0.8f)),
            ["array"] = ArrayLines,
            ["profile"] = L(P(0.3f, 0.92f, 0.3f, 0.84f, 0.4f, 0.8f, 0.4f, 0.2f, 0.3f, 0.16f, 0.3f, 0.08f), P(0.7f, 0.92f, 0.7f, 0.84f, 0.6f, 0.8f, 0.6f, 0.2f, 0.7f, 0.16f, 0.7f, 0.08f)),
            ["section"] = L(Box(0.08f, 0.3f, 0.48f, 0.7f), Arc(0.72f, 0.5f, 0.2f, 0.2f, 0f, 360f, 18)),
            ["pitch"] = L(P(0.08f, 0.16f, 0.92f, 0.16f), P(0.08f, 0.16f, 0.82f, 0.74f), Arc(0.08f, 0.16f, 0.44f, 0.44f, 0f, 38f, 8)),
            ["roof window"] = Join(RoofLines, L(P(0.38f, 0.5f, 0.5f, 0.62f, 0.62f, 0.5f))),
            ["chimney"] = Join(RoofLines, L(P(0.64f, 0.66f, 0.64f, 0.9f, 0.78f, 0.9f, 0.78f, 0.5f))),
            ["solar"] = L(P(0.06f, 0.22f, 0.34f, 0.8f, 0.94f, 0.8f, 0.66f, 0.22f, 0.06f, 0.22f), P(0.2f, 0.51f, 0.8f, 0.51f), P(0.36f, 0.22f, 0.64f, 0.8f)),
            ["front"] = Join(Into(HouseLines, 0.2f, 0.34f, 0.8f, 1f), TurnArrow(0.5f, 0.22f, 0.3f, 0.11f, 205f, 335f)),
            ["refresh"] = RefreshLines,
            ["room above"] = Join(L(Box(0.1f, 0.08f, 0.68f, 0.44f), Box(0.1f, 0.5f, 0.68f, 0.86f)), Plus(0.84f, 0.74f)),
            ["combine none"] = L(Box(0.08f, 0.56f, 0.4f, 0.88f), Box(0.6f, 0.56f, 0.92f, 0.88f), Box(0.08f, 0.12f, 0.4f, 0.44f), Box(0.6f, 0.12f, 0.92f, 0.44f)),
            ["combine material"] = L(Box(0.08f, 0.12f, 0.92f, 0.88f), P(0.08f, 0.37f, 0.92f, 0.37f), P(0.08f, 0.63f, 0.92f, 0.63f), Arc(0.25f, 0.75f, 0.06f, 0.06f, 0f, 360f, 8), Arc(0.25f, 0.5f, 0.06f, 0.06f, 0f, 360f, 8), Arc(0.25f, 0.25f, 0.06f, 0.06f, 0f, 360f, 8)),
            ["combine level"] = Join(Slab(0.5f, 0.7f, 0.42f, 0.16f, 0.08f), Slab(0.5f, 0.36f, 0.42f, 0.16f, 0.08f)),
            ["combine room"] = L(Box(0.08f, 0.12f, 0.92f, 0.88f), P(0.5f, 0.12f, 0.5f, 0.88f), P(0.5f, 0.52f, 0.92f, 0.52f)),
        };

        /// <summary>An icon by its name, or null when there is none.</summary>
        public static Texture2D Get(string name)
        {
            if (string.IsNullOrEmpty(name) || !Drawings.TryGetValue(name, out var lines)) return null;
            bool dark = EditorGUIUtility.isProSkin;
            string key = name + (dark ? "/d" : "/l");
            if (made.TryGetValue(key, out var t) && t != null) return t;
            return made[key] = Draw(lines, dark ? new Color(0.86f, 0.86f, 0.86f) : new Color(0.16f, 0.16f, 0.16f));
        }

        /// <summary>Lines into a texture: each pixel as dark as it is near a line (smooth edges), with mipmaps for small sizes.</summary>
        internal static Texture2D Draw(Vector2[][] lines, Color ink)
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[Size * Size];
            float half = Stroke * Size * 0.5f;
            var segs = new List<(Vector2 a, Vector2 b)>();
            foreach (var l in lines) for (int i = 0; i + 1 < l.Length; i++) segs.Add((l[i] * (Size - 4) + Vector2.one * 2f, l[i + 1] * (Size - 4) + Vector2.one * 2f));
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = float.MaxValue;
                    foreach (var (a, b) in segs)
                    {
                        Vector2 ab = b - a;
                        float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                        d = Mathf.Min(d, (a + ab * k - p).magnitude);
                    }
                    float alpha = Mathf.Clamp01(half + 0.5f - d);
                    px[y * Size + x] = new Color(ink.r, ink.g, ink.b, alpha);
                }
            t.SetPixels32(px);
            t.Apply(true, false);
            return t;
        }
    }
}
