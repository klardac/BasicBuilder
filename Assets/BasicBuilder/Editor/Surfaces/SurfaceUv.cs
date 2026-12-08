using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Turns metric UVs (metres along the surface) into texture UVs for one material:
    /// rotate, divide by the tile size, then offset.
    /// </summary>
    internal readonly struct SurfaceUv
    {
        /// <summary>Size of one texture tile on the surface, in metres.</summary>
        public readonly Vector2 tileSize;
        /// <summary>Rotation of the texture on the surface, in degrees.</summary>
        public readonly float rotation;
        /// <summary>Offset in tiles.</summary>
        public readonly Vector2 offset;
        /// <summary>Texture resolution the tile size was derived from (pixels).</summary>
        public readonly Vector2Int textureSize;

        public SurfaceUv(Vector2 tileSize, float rotation, Vector2 offset, Vector2Int textureSize)
        {
            this.tileSize = new Vector2(Mathf.Max(1e-4f, tileSize.x), Mathf.Max(1e-4f, tileSize.y));
            this.rotation = rotation;
            this.offset = offset;
            this.textureSize = textureSize;
        }

        /// <summary>1 UV unit = 1 metre (for tests and metric output).</summary>
        public static SurfaceUv Metric => new SurfaceUv(Vector2.one, 0f, Vector2.zero, new Vector2Int(512, 512));

        /// <summary>Texel density this mapping gives, in pixels per metre (along U and V).</summary>
        public Vector2 TexelDensity => new Vector2(textureSize.x / tileSize.x, textureSize.y / tileSize.y);

        public Vector2 Apply(Vector2 metres)
        {
            Vector2 p = metres;
            if (Mathf.Abs(rotation) > 1e-4f)
            {
                float r = rotation * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
                p = new Vector2(c * p.x - s * p.y, s * p.x + c * p.y);
            }
            return new Vector2(p.x / tileSize.x + offset.x, p.y / tileSize.y + offset.y);
        }

        /// <summary>The mapping for a material: its surface rule, else the project's texel density.</summary>
        public static SurfaceUv For(Material material) => For(material, BuilderSettings.instance);

        internal static SurfaceUv For(Material material, BuilderSettings s) =>
            For(material, s.FindRule(material), s.texelDensity, s.defaultTextureSize);

        internal static SurfaceUv For(Material material, SurfaceRule rule, float projectDensity, int defaultTextureSize)
        {
            Vector2Int tex = TextureSize(material, rule, defaultTextureSize);
            if (rule != null && rule.mode == TileSizeMode.RealWorldSize)
                return new SurfaceUv(rule.worldSize, rule.rotation, rule.offset, tex);
            float density = rule != null && rule.texelDensity > 0f ? rule.texelDensity : projectDensity;
            density = Mathf.Max(1f, density);
            var tile = new Vector2(tex.x / density, tex.y / density);
            return new SurfaceUv(tile, rule != null ? rule.rotation : 0f, rule != null ? rule.offset : Vector2.zero, tex);
        }

        static Vector2Int TextureSize(Material m, SurfaceRule rule, int fallback)
        {
            if (rule != null && rule.textureSize.x > 0 && rule.textureSize.y > 0) return rule.textureSize;
            Texture t = null;
            if (m != null)
            {
                // URP / HDRP mark _BaseMap / _BaseColorMap as [MainTexture]; Built-in uses _MainTex
                try { t = m.mainTexture; } catch { t = null; }
                if (t == null && m.HasProperty("_BaseColorMap")) t = m.GetTexture("_BaseColorMap");
            }
            if (t != null && t.width > 0 && t.height > 0) return new Vector2Int(t.width, t.height);
            fallback = Mathf.Max(1, fallback);
            return new Vector2Int(fallback, fallback);
        }
    }
}
