// Scene view overlay of Basic Builder's texel density checker (works with Built-in, URP and HDRP:
// it is drawn with Graphics.DrawMeshNow, not by the render pipeline).
// One cell = 64 texels of the material's texture; each texture tile gets its own tint, and the
// first row / column of a tile is red / green, so the tile's orientation and any seam are visible.
Shader "Hidden/BasicBuilder/TexelChecker"
{
    Properties
    {
        _Cells ("Cells per tile", Vector) = (16, 16, 0, 0)
        _Opacity ("Opacity", Float) = 0.9
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Cells;
            float _Opacity;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 cells = max(_Cells.xy, 1.0);
                float2 c = floor(i.uv * cells);
                float k = fmod(abs(c.x + c.y), 2.0);
                float3 col = lerp(float3(0.93, 0.93, 0.9), float3(0.32, 0.32, 0.34), k);

                // tint per texture tile
                float2 tile = floor(i.uv);
                float h = hash(tile);
                float3 tint = 0.5 + 0.5 * cos(6.2831 * (h + float3(0.0, 0.33, 0.67)));
                col *= lerp(float3(1, 1, 1), tint, 0.35);

                // orientation: first row of cells of a tile red (V = 0), first column green (U = 0)
                float2 inTile = frac(i.uv) * cells;
                if (inTile.y < 1.0) col = lerp(col, float3(0.9, 0.15, 0.1), 0.55);
                if (inTile.x < 1.0) col = lerp(col, float3(0.1, 0.75, 0.2), 0.55);

                // simple light so shapes stay readable
                float l = 0.65 + 0.35 * saturate(dot(normalize(i.normal), normalize(float3(0.35, 1.0, 0.2))));
                return fixed4(col * l, _Opacity);
            }
            ENDCG
        }
    }
}
