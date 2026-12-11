using System;
using System.Threading.Tasks;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Procedural, seamlessly tiling surface textures for the material library, made at the project's texel density
    /// (512 px per metre by default) so a brick is a brick's size. Each texture comes with a height field that becomes
    /// its normal map. Pure C# (runs on worker threads).
    /// </summary>
    internal static class LibraryTextures
    {
        public const float PxPerMetre = 512f;

        /// <summary>The largest texture side: 2K (4 m at 512 px/m).</summary>
        public const int MaxPixels = 2048;

        /// <summary>A surface: its size in metres (one repeat) and what is at a point (in metres).</summary>
        public sealed class Surface
        {
            public string name;
            public float width = 2f, height = 2f;
            /// <summary>Colour and height (m) at (x, y) in metres; y runs up (walls, roof slopes) or along Z (floors).</summary>
            public Func<Ctx, float, float, Sample> at;
            /// <summary>How strongly the height shows in the normal map.</summary>
            public float bump = 1f;
        }

        public struct Sample
        {
            public Color c;
            public float h;
            public Sample(Color c, float h) { this.c = c; this.h = h; }
        }

        /// <summary>Tiling noise and hashing for one surface (periods follow its size).</summary>
        public sealed class Ctx
        {
            public float W, H;
            public int seed;
            public object data;

            public static float Hash(int x, int y, int s)
            {
                unchecked
                {
                    uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    h ^= h >> 16;
                    return (h & 0xffffff) / 16777215f;
                }
            }

            public float Hash(int x, int y) => Hash(x, y, seed);

            static int Mod(int a, int m) => m <= 0 ? a : ((a % m) + m) % m;

            /// <summary>Value noise with cells of about this size (m), repeating with the surface.</summary>
            public float Noise(float x, float y, float cellX, float cellY, int salt = 0)
            {
                int px = Math.Max(1, (int)Math.Round(W / cellX)), py = Math.Max(1, (int)Math.Round(H / cellY));
                float fx = x / W * px, fy = y / H * py;
                int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
                float tx = fx - x0, ty = fy - y0;
                tx = tx * tx * tx * (tx * (tx * 6f - 15f) + 10f);
                ty = ty * ty * ty * (ty * (ty * 6f - 15f) + 10f);
                int s = seed * 31 + salt;
                float a = Hash(Mod(x0, px), Mod(y0, py), s), b = Hash(Mod(x0 + 1, px), Mod(y0, py), s);
                float c = Hash(Mod(x0, px), Mod(y0 + 1, py), s), d = Hash(Mod(x0 + 1, px), Mod(y0 + 1, py), s);
                return Lerp(Lerp(a, b, tx), Lerp(c, d, tx), ty);
            }

            public float Noise(float x, float y, float cell, int salt = 0) => Noise(x, y, cell, cell, salt);

            /// <summary>Fractal noise, 0..1, from cells of this size down.</summary>
            public float Fbm(float x, float y, float cellX, float cellY, int octaves = 4, int salt = 0)
            {
                float sum = 0f, amp = 0.5f, norm = 0f;
                for (int o = 0; o < octaves; o++)
                {
                    sum += Noise(x, y, cellX, cellY, salt + o * 7) * amp;
                    norm += amp;
                    amp *= 0.5f;
                    cellX *= 0.5f; cellY *= 0.5f;
                }
                return sum / norm;
            }

            public float Fbm(float x, float y, float cell, int octaves = 4, int salt = 0) => Fbm(x, y, cell, cell, octaves, salt);
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;
        static float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }
        static Color Mul(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        // ------------------------------------------------------------------ baking

        public static int Pixels(float metres) => Mathf.Clamp(Mathf.RoundToInt(metres * PxPerMetre), 8, MaxPixels);

        /// <summary>The colour and normal map pixels (rows bottom up).</summary>
        public static void Bake(Surface s, int seed, out int w, out int h, out Color32[] albedo, out Color32[] normal)
        {
            int pw = Pixels(s.width), ph = Pixels(s.height);
            w = pw; h = ph;
            var ctx = new Ctx { W = s.width, H = s.height, seed = seed };
            var col = new Color32[pw * ph];
            var hgt = new float[pw * ph];
            Parallel.For(0, ph, y =>
            {
                for (int x = 0; x < pw; x++)
                {
                    var smp = s.at(ctx, (x + 0.5f) / pw * s.width, (y + 0.5f) / ph * s.height);
                    col[y * pw + x] = (Color32)new Color(Mathf.Clamp01(smp.c.r), Mathf.Clamp01(smp.c.g), Mathf.Clamp01(smp.c.b), 1f);
                    hgt[y * pw + x] = smp.h;
                }
            });
            var nrm = new Color32[pw * ph];
            float step = 2f / PxPerMetre;
            Parallel.For(0, ph, y =>
            {
                int yu = (y + 1) % ph, yd = (y + ph - 1) % ph;
                for (int x = 0; x < pw; x++)
                {
                    int xr = (x + 1) % pw, xl = (x + pw - 1) % pw;
                    float dx = (hgt[y * pw + xr] - hgt[y * pw + xl]) / step * s.bump;
                    float dy = (hgt[yu * pw + x] - hgt[yd * pw + x]) / step * s.bump;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    nrm[y * pw + x] = new Color32((byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            });
            albedo = col;
            normal = nrm;
        }

        // ------------------------------------------------------------------ building blocks

        /// <summary>A grid of tiles or bricks: which one, where inside it, how far from its edge.</summary>
        public struct Cell
        {
            public int col, row;
            public float lx, ly, edge;
        }

        /// <summary>Rows of units (w x h), every other row moved by <paramref name="bond"/> of a unit.</summary>
        public static Cell Grid(Ctx c, float x, float y, float w, float h, float bond)
        {
            int rows = Math.Max(1, (int)Math.Round(c.H / h));
            int row = (int)Math.Floor(y / h);
            float xs = x + ((row % 2 + 2) % 2) * bond * w;
            int cols = Math.Max(1, (int)Math.Round(c.W / w));
            int col = (int)Math.Floor(xs / w);
            float lx = xs - col * w, ly = y - row * h;
            return new Cell
            {
                col = ((col % cols) + cols) % cols, row = ((row % rows) + rows) % rows, lx = lx, ly = ly,
                edge = Math.Min(Math.Min(lx, w - lx), Math.Min(ly, h - ly)),
            };
        }

        /// <summary>A tile with a joint: the joint colour in the joint, a bevelled raised face elsewhere.</summary>
        public static Sample Tile(Ctx c, float x, float y, Cell k, float joint, float bevel, Color face, float vary, Color jointColor, float depth, float grain = 0.04f)
        {
            float half = joint * 0.5f;
            if (k.edge < half)
                return new Sample(Mul(jointColor, 0.9f + 0.2f * c.Noise(x, y, 0.01f, 3)), 0f);
            float t = Smooth(half, half + bevel, k.edge);
            float hv = c.Hash(k.col, k.row) - 0.5f;
            float n = c.Fbm(x, y, 0.15f, 3, 11) - 0.5f;
            return new Sample(Mul(face, 1f + hv * vary + n * grain), depth * t);
        }

        /// <summary>Wood: grain running along X, rings warped by noise.</summary>
        public static Color Wood(Ctx c, float along, float across, int id, Color light, Color dark, float boardWidth)
        {
            float k = c.Hash(id, 7);
            float warp = c.Fbm(along, across, 0.5f, 0.05f, 3, 20 + id % 5) * 3f;
            float rings = 0.5f + 0.5f * Mathf.Sin((across / boardWidth * (5f + 6f * k) + warp + k * 10f) * Mathf.PI * 2f);
            float fine = c.Noise(along, across, 0.08f, 0.0015f, 31);
            float t = Mathf.Clamp01(0.35f + 0.35f * rings + 0.3f * fine);
            var col = Color.Lerp(dark, light, t);
            return Mul(col, 0.88f + 0.24f * k);
        }

        // ------------------------------------------------------------------ the surfaces

        public static Surface Tiles(string name, float w, float h, float joint, Color face, Color jointColor, float bond = 0f, float tileW = 0f, float tileH = 0f, float vary = 0.06f, float bevel = 0.004f)
        {
            return new Surface
            {
                name = name, width = tileW > 0f ? tileW : w, height = tileH > 0f ? tileH : h, bump = 1.2f,
                at = (c, x, y) => Tile(c, x, y, Grid(c, x, y, w, h, bond), joint, bevel, face, vary, jointColor, 0.003f),
            };
        }

        public static Surface Bricks(string name, Color a, Color b, Color mortar)
        {
            const float w = 0.25f, h = 4f / 52f; // 24 x 6.7 cm with 1 cm joints, 13 courses a metre
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.4f,
                at = (c, x, y) =>
                {
                    var k = Grid(c, x, y, w, h, 0.5f);
                    float jitter = (c.Noise(x, y, 0.02f, 5) - 0.5f) * 0.004f;
                    if (k.edge + jitter < 0.005f)
                    {
                        float m = 0.85f + 0.3f * c.Fbm(x, y, 0.03f, 2, 9);
                        return new Sample(Mul(mortar, m), -0.002f);
                    }
                    float hv = c.Hash(k.col, k.row);
                    var col = Color.Lerp(a, b, hv);
                    if (c.Hash(k.col + 13, k.row + 5) > 0.88f) col = Mul(col, 0.78f);
                    float n = c.Fbm(x, y, 0.12f, 4, 3);
                    float speck = c.Noise(x, y, 0.004f, 17) > 0.93f ? 0.8f : 1f;
                    float chip = Smooth(0.005f, 0.011f, k.edge + (c.Noise(x, y, 0.015f, 23) - 0.5f) * 0.006f);
                    return new Sample(Mul(col, (0.8f + 0.4f * n) * speck), 0.004f * chip + n * 0.0015f);
                },
            };
        }

        public static Surface Planks(string name, float boardW, float minLen, float maxLen, Color light, Color dark, float size = 4f)
        {
            var s = new Surface { name = name, width = size, height = size, bump = 0.8f };
            int rows = Mathf.Max(1, Mathf.RoundToInt(size / boardW));
            float[][] cuts = null;
            s.at = (c, x, y) =>
            {
                if (cuts == null)
                    lock (s)
                        if (cuts == null)
                        {
                            var all = new float[rows][];
                            for (int r = 0; r < rows; r++)
                            {
                                var l = new System.Collections.Generic.List<float>();
                                float off = Ctx.Hash(r, 91, c.seed) * size, pos = 0f;
                                int i = 0;
                                while (pos < size - minLen * 0.5f)
                                {
                                    l.Add((off + pos) % size);
                                    pos += Lerp(minLen, maxLen, Ctx.Hash(r, i++, c.seed + 5));
                                }
                                l.Sort();
                                all[r] = l.ToArray();
                            }
                            cuts = all;
                        }
                x -= Mathf.Floor(x / size) * size;
                y -= Mathf.Floor(y / size) * size;
                int row = Mathf.Clamp((int)(y / boardW), 0, rows - 1);
                float ly = y - row * boardW;
                var rc = cuts[row];
                int piece = 0;
                float d = float.MaxValue;
                for (int i = 0; i < rc.Length; i++)
                {
                    float e = Mathf.Abs(x - rc[i]);
                    e = Mathf.Min(e, size - e);
                    d = Mathf.Min(d, e);
                    if (x >= rc[i]) piece = i + 1;
                }
                int id = row * 97 + piece % Mathf.Max(1, rc.Length);
                var col = Wood(c, x + id * 0.37f, ly, id, light, dark, boardW);
                float edge = Mathf.Min(Mathf.Min(ly, boardW - ly), d);
                if (edge < 0.0012f) return new Sample(Mul(col, 0.45f), -0.0015f);
                return new Sample(col, 0.001f * Smooth(0.0012f, 0.004f, edge));
            };
            return s;
        }

        public static Surface Herringbone(string name, Color light, Color dark)
        {
            const float w = 0.1f; const int n = 5; // 50 x 10 cm blocks, repeating every 4 m
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 0.8f,
                at = (c, x, y) =>
                {
                    float fx = x / w, fy = y / w;
                    int cx = (int)Math.Floor(fx), cy = (int)Math.Floor(fy);
                    int d = cx - cy, j = (int)Math.Floor(d / (2f * n)), local = d - 2 * n * j;
                    float along, across;
                    int id;
                    if (local < n)
                    {
                        // horizontal block of row cy
                        along = (local + (fx - cx)) * w; across = (fy - cy) * w;
                        id = ((j % 4 + 4) % 4) * 1000 + ((cy % (8 * n)) + 8 * n) % (8 * n);
                    }
                    else
                    {
                        int t = cx - n - 2 * n * j;
                        along = (cy - (t - n + 1) + (fy - cy)) * w; across = (fx - cx) * w;
                        id = 500 + ((j % 4 + 4) % 4) * 1000 + ((t % (8 * n)) + 8 * n) % (8 * n);
                    }
                    var col = Wood(c, along + id * 0.31f, across, id, light, dark, w);
                    float edge = Mathf.Min(Mathf.Min(along, n * w - along), Mathf.Min(across, w - across));
                    if (edge < 0.001f) return new Sample(Mul(col, 0.45f), -0.0015f);
                    return new Sample(col, 0.001f * Smooth(0.001f, 0.004f, edge));
                },
            };
        }

        public static Surface BasketWeave(string name, Color light, Color dark)
        {
            const float sq = 0.25f, slat = sq / 3f;
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 0.8f,
                at = (c, x, y) =>
                {
                    int i = (int)Math.Floor(x / sq), j = (int)Math.Floor(y / sq);
                    float lx = x - i * sq, ly = y - j * sq;
                    bool horizontal = ((i + j) & 1) == 0;
                    float along = horizontal ? lx : ly, across = horizontal ? ly : lx;
                    int k = (int)(across / slat);
                    float la = across - k * slat;
                    int id = (((i % 16) + 16) % 16) * 31 + (((j % 16) + 16) % 16) * 7 + k;
                    var col = Wood(c, along + id * 0.21f, la, id, light, dark, slat);
                    float edge = Mathf.Min(Mathf.Min(along, sq - along), Mathf.Min(la, slat - la));
                    if (edge < 0.001f) return new Sample(Mul(col, 0.45f), -0.0015f);
                    return new Sample(col, 0.001f * Smooth(0.001f, 0.004f, edge));
                },
            };
        }

        public static Surface Marble(string name, Color baseColor, Color cloud, Color vein, float veinStrength)
        {
            const float slab = 0.6f;
            return new Surface
            {
                name = name, width = 3.6f, height = 3.6f, bump = 0.6f,
                at = (c, x, y) =>
                {
                    var k = Grid(c, x, y, slab, slab, 0f);
                    if (k.edge < 0.0012f) return new Sample(Mul(baseColor, 0.7f), 0f);
                    float ph = c.Hash(k.col, k.row) * 10f;
                    float warp = c.Fbm(x, y, 0.4f, 5, 3) * 2.2f + c.Fbm(x, y, 0.1f, 3, 8) * 0.4f;
                    float a = Mathf.Abs(Mathf.Sin(((x + y * (2f / 3f)) / 3.6f * 9f + warp + ph) * Mathf.PI)); // whole periods across the repeat
                    float b = Mathf.Abs(Mathf.Sin(((x * 0.25f - y) / 3.6f * 12f + warp * 1.4f + ph * 2f) * Mathf.PI));
                    float v = Mathf.Pow(1f - a, 28f) + 0.5f * Mathf.Pow(1f - b, 60f);
                    float cl = c.Fbm(x, y, 0.5f, 5, 13);
                    var col = Color.Lerp(baseColor, cloud, Smooth(0.35f, 0.8f, cl) * 0.6f);
                    col = Color.Lerp(col, vein, Mathf.Clamp01(v * veinStrength));
                    return new Sample(col, 0.002f * Smooth(0.0012f, 0.003f, k.edge));
                },
            };
        }

        public static Surface Concrete(string name, Color baseColor, float pores, float size = 4f, bool panels = false)
        {
            return new Surface
            {
                name = name, width = size, height = size, bump = 0.7f,
                at = (c, x, y) =>
                {
                    float m = c.Fbm(x, y, 0.6f, 5, 1);
                    float s = c.Fbm(x, y, 0.05f, 3, 2);
                    var col = Mul(baseColor, 0.82f + 0.3f * m + 0.08f * (s - 0.5f));
                    float hv = (s - 0.5f) * 0.0006f;
                    if (c.Noise(x, y, 0.003f, 19) > 1f - pores) { col = Mul(col, 0.6f); hv -= 0.001f; }
                    if (panels)
                    {
                        // formwork: 1 x 0.5 m panels, a fin at each joint and tie holes
                        var k = Grid(c, x, y, 1f, 0.5f, 0f);
                        col = Mul(col, 0.95f + 0.1f * c.Hash(k.col, k.row));
                        if (k.edge < 0.0025f) { col = Mul(col, 1.08f); hv += 0.0008f; }
                        float dx = Mathf.Min(Mathf.Abs(k.lx - 0.25f), Mathf.Abs(k.lx - 0.75f)), dy = Mathf.Abs(k.ly - 0.25f);
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        if (r < 0.014f) { col = Mul(col, 0.45f + 0.3f * Smooth(0.008f, 0.014f, r)); hv -= 0.004f * (1f - Smooth(0.008f, 0.014f, r)); }
                    }
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface Plaster(string name, Color baseColor, float rough, float size = 4f)
        {
            return new Surface
            {
                name = name, width = size, height = size, bump = 0.5f,
                at = (c, x, y) =>
                {
                    float a = c.Fbm(x, y, 0.25f, 4, 1), b = c.Fbm(x, y, 0.02f, 3, 4);
                    return new Sample(Mul(baseColor, 1f + (a - 0.5f) * 0.05f * rough + (b - 0.5f) * 0.03f * rough), (b - 0.5f) * 0.0006f * rough);
                },
            };
        }

        public static Surface Cladding(string name, Color light, Color dark)
        {
            const float board = 0.125f;
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.2f,
                at = (c, x, y) =>
                {
                    int rows = Mathf.RoundToInt(c.H / board), row = (int)Math.Floor(y / board);
                    float ly = y - row * board;
                    row = ((row % rows) + rows) % rows;
                    // two boards a row (one wraps over the edge): joints at j and j + len
                    float j0 = c.Hash(row, 3) * c.W, len = c.W * (0.3f + 0.4f * c.Hash(row, 4));
                    float dx = x - j0; dx -= Mathf.Floor(dx / c.W) * c.W;
                    float dj = Mathf.Min(Mathf.Min(dx, c.W - dx), Mathf.Abs(dx - len));
                    int id = row * 3 + (dx < len ? 1 : 0);
                    var col = Wood(c, x + id * 0.53f, ly, id, light, dark, board);
                    // shiplap: each board leans out at its bottom, in the shadow of the one above at its top
                    float hv = (1f - ly / board) * 0.012f;
                    if (ly > board - 0.004f) col = Mul(col, 0.55f);
                    if (dj < 0.0015f) { col = Mul(col, 0.5f); hv -= 0.002f; }
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface Adobe(string name, Color block, Color mortar)
        {
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.2f,
                at = (c, x, y) =>
                {
                    // hand-made mud blocks: uneven joints, a rough flat face, straw in the mud, the odd crack
                    float wx = (c.Fbm(x, y, 0.15f, 3, 1) - 0.5f) * 0.04f, wy = (c.Fbm(x, y, 0.15f, 3, 2) - 0.5f) * 0.03f;
                    var k = Grid(c, x + wx, y + wy, 0.4f, 0.2f, 0.5f);
                    float n = c.Fbm(x, y, 0.3f, 5, 3), fine = c.Fbm(x, y, 0.02f, 3, 4);
                    bool straw = c.Noise(x, y, 0.035f, 0.002f, 7) > 0.88f || c.Noise(x, y, 0.002f, 0.035f, 8) > 0.9f
                                 || c.Noise(x, y, 0.025f, 0.0025f, 9) > 0.9f;
                    float tone = (0.82f + 0.32f * n) * (0.94f + 0.12f * fine) * (straw ? 1.18f : 1f);
                    float joint = 0.016f + (c.Noise(x, y, 0.05f, 6) - 0.5f) * 0.01f;
                    if (k.edge < joint)
                        return new Sample(Mul(mortar, tone * 0.9f), -0.004f + fine * 0.002f);
                    var col = Mul(Color.Lerp(block, mortar, c.Hash(k.col, k.row) * 0.4f), tone);
                    float crack = Mathf.Abs(c.Noise(x, y, 0.08f, 0.012f, 12) - 0.5f);
                    float hv = 0.0015f * Smooth(joint, joint + 0.02f, k.edge) + (fine - 0.5f) * 0.003f;
                    if (crack < 0.012f && c.Hash(k.col + 3, k.row) > 0.6f) { col = Mul(col, 0.6f); hv -= 0.002f; }
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface ClayRoof(string name, Color a, Color b)
        {
            const float tw = 0.25f, th = 4f / 12f;
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.5f,
                at = (c, x, y) =>
                {
                    var k = Grid(c, x, y, tw, th, 0f);
                    float u = k.lx / tw, v = k.ly / th;
                    // a barrel across each tile (lit from its crown), leaning out toward its lower edge
                    float barrel = Mathf.Sin(u * Mathf.PI);
                    // its lower edge is rounded and wide enough to still show from far away
                    float lean = (1f - v) * Smooth(0f, 0.1f, v);
                    float hv = Mathf.Pow(barrel, 0.7f) * 0.065f + lean * 0.03f; // a real tile's height
                    var col = Color.Lerp(a, b, c.Hash(k.col, k.row));
                    float shade = 0.62f + 0.45f * Mathf.Pow(barrel, 0.8f);
                    col = Mul(col, shade * (0.94f + 0.12f * c.Fbm(x, y, 0.08f, 3, 5)));
                    if (v > 0.86f) col = Mul(col, Mathf.Lerp(1f, 0.42f, Smooth(0.86f, 1f, v))); // under the next row
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface Corrugated(string name, Color baseColor)
        {
            const int ribs = 52;
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.3f,
                at = (c, x, y) =>
                {
                    float p = 4f / ribs;
                    float w = Mathf.Cos(x / p * Mathf.PI * 2f);
                    float hv = 0.009f * (0.5f + 0.5f * w);
                    float spangle = c.Noise(x, y, 0.012f, 4);
                    float streak = c.Fbm(x, y, 0.03f, 0.6f, 3, 6);
                    var col = Mul(baseColor, (0.9f + 0.12f * spangle) * (0.88f + 0.2f * streak) * (0.92f + 0.08f * w));
                    float fx = x - Mathf.Floor(x), seam = Mathf.Min(fx, 1f - fx); // 1 m sheets
                    if (seam < 0.003f) col = Mul(col, 0.7f);
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface MetalTiles(string name, Color baseColor)
        {
            const float pitch = 0.2f, row = 0.35f;
            return new Surface
            {
                name = name, width = 4f, height = 3.85f, bump = 1.8f,
                at = (c, x, y) =>
                {
                    float r = y / row, v = r - Mathf.Floor(r);
                    float wave = 0.5f + 0.5f * Mathf.Cos(x / pitch * Mathf.PI * 2f);
                    // the step down to the next row is rounded, so it does not catch the light as a line
                    float hv = 0.026f * Mathf.Pow(wave, 0.8f) + 0.018f * (1f - Smooth(0f, 0.9f, v)) * Smooth(0f, 0.08f, v);
                    var col = Mul(baseColor, (0.8f + 0.28f * wave) * (0.95f + 0.1f * c.Fbm(x, y, 0.2f, 3, 2)));
                    if (v > 0.88f) col = Mul(col, Mathf.Lerp(1f, 0.55f, Smooth(0.88f, 1f, v)));
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface StandingSeam(string name, Color baseColor)
        {
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.2f,
                at = (c, x, y) =>
                {
                    float lx = x % 0.5f, d = Mathf.Min(lx, 0.5f - lx);
                    float hv = d < 0.012f ? 0.03f * (1f - Smooth(0.006f, 0.012f, d)) : 0f;
                    hv += (c.Fbm(x, y, 0.3f, 0.5f, 2, 3) - 0.5f) * 0.0015f; // oil canning
                    var col = Mul(baseColor, 0.92f + 0.12f * c.Fbm(x, y, 0.05f, 0.8f, 3, 5));
                    if (d < 0.012f) col = Mul(col, 1.08f);
                    return new Sample(col, hv);
                },
            };
        }

        public static Surface Slate(string name, Color a, Color b)
        {
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.4f,
                at = (c, x, y) =>
                {
                    var k = Grid(c, x, y, 0.25f, 0.2f, 0.5f);
                    float v = k.ly / 0.2f;
                    var col = Color.Lerp(a, b, c.Hash(k.col, k.row));
                    col = Mul(col, 0.85f + 0.3f * c.Fbm(x, y, 0.06f, 3, 4));
                    // each slate lies a little differently, its face is split stone
                    float hv = (1f - v) * Smooth(0f, 0.06f, v) * (0.01f + 0.012f * c.Hash(k.col + 7, k.row + 3)) + 0.01f * c.Fbm(x, y, 0.07f, 3, 8);
                    if (v > 0.9f) col = Mul(col, Mathf.Lerp(1f, 0.5f, Smooth(0.9f, 1f, v)));
                    float side = Mathf.Min(k.lx, 0.25f - k.lx);
                    if (side < 0.002f) { col = Mul(col, 0.4f); hv = 0f; }
                    return new Sample(col, hv);
                },
            };
        }

        /// <summary>Woven wool: a fine weave, and a pattern of diamonds when <paramref name="pattern"/>.</summary>
        public static Surface Rug(string name, Color a, Color b, bool pattern)
        {
            return new Surface
            {
                name = name, width = 2f, height = 2f, bump = 0.6f,
                at = (c, x, y) =>
                {
                    // a whole number of threads to a repeat, so it tiles
                    float weave = 0.5f + 0.25f * Mathf.Sin(x / c.W * 500f * Mathf.PI) * Mathf.Sin(y / c.H * 500f * Mathf.PI);
                    float fibre = c.Fbm(x, y, 0.02f, 3, 4);
                    float t = 0.15f * fibre;
                    if (pattern)
                    {
                        // diamonds 0.5 m across, a smaller one in each
                        float u = Mathf.Abs(x % 0.5f - 0.25f) + Mathf.Abs(y % 0.5f - 0.25f);
                        if (u < 0.22f && u > 0.18f || u < 0.08f) t = 1f - 0.15f * fibre;
                    }
                    else t += 0.25f * c.Fbm(x, y, 0.4f, 3, 9);
                    var col = Mul(Color.Lerp(a, b, t), 0.9f + 0.15f * weave);
                    return new Sample(col, 0.0015f * weave + 0.001f * fibre);
                },
            };
        }

        /// <summary>Photovoltaic cells: dark blue squares with thin silver lines between them and across them.</summary>
        public static Surface SolarCells(string name)
        {
            const float cell = 0.16f;
            return new Surface
            {
                name = name, width = 1.6f, height = 1.6f, bump = 0.5f,
                at = (c, x, y) =>
                {
                    var k = Grid(c, x, y, cell, cell, 0f);
                    var col = Mul(new Color(0.06f, 0.1f, 0.22f), 0.9f + 0.2f * c.Noise(x, y, 0.01f, 3));
                    float hv = 0f;
                    if (k.edge < 0.003f) { col = new Color(0.55f, 0.57f, 0.6f); hv = 0.0005f; }
                    else if (Mathf.Abs(k.lx - cell / 3f) < 0.001f || Mathf.Abs(k.lx - 2f * cell / 3f) < 0.001f) col = new Color(0.45f, 0.47f, 0.5f);
                    return new Sample(col, hv);
                },
            };
        }

        /// <summary>Wood with the grain running up (door leaves and frames).</summary>
        public static Surface WoodUp(string name, Color light, Color dark)
        {
            return new Surface
            {
                name = name, width = 2f, height = 4f, bump = 0.4f,
                at = (c, x, y) => new Sample(Wood(c, y, x % 0.2f, (int)(x / 0.2f) % Mathf.RoundToInt(c.W / 0.2f), light, dark, 0.2f), 0f),
            };
        }

        /// <summary>Sectional garage door panels: 50 cm sections with grooves.</summary>
        public static Surface GaragePanels(string name, Color baseColor)
        {
            return new Surface
            {
                name = name, width = 4f, height = 4f, bump = 1.2f,
                at = (c, x, y) =>
                {
                    float ly = y % 0.5f, d = Mathf.Min(ly, 0.5f - ly);
                    float g = (ly % 0.125f);
                    float hv = d < 0.006f ? -0.006f : (Mathf.Min(g, 0.125f - g) < 0.003f ? -0.002f : 0f);
                    var col = Mul(baseColor, 0.95f + 0.08f * c.Fbm(x, y, 0.2f, 2, 1));
                    if (d < 0.006f) col = Mul(col, 0.6f);
                    return new Sample(col, hv);
                },
            };
        }
    }
}
