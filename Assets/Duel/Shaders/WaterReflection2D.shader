Shader "Duel/WaterReflection2D"
{
    Properties
    {
        _MainTex ("Reflection Texture", 2D) = "black" {}
        _Tint ("Water Tint", Color) = (0.58, 0.72, 0.78, 0.92)
        _ShoreColor ("Shoreline Glow", Color) = (0.72, 0.88, 0.86, 0.55)
        _WaveSpeed ("Wave Speed", Float) = 3.2
        _WaveAmountX ("Wave Amount X", Float) = 0.0045
        _WaveFreqX ("Wave Freq X", Float) = 36.0
        _WaveAmountY ("Wave Amount Y", Float) = 0.003
        _WaveFreqY ("Wave Freq Y", Float) = 24.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
            };

            sampler2D _MainTex;
            fixed4 _Tint;
            fixed4 _ShoreColor;
            float _WaveSpeed;
            float _WaveAmountX;
            float _WaveFreqX;
            float _WaveAmountY;
            float _WaveFreqY;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // depth = 0 at shoreline (top edge uv.y = 1), 1 at bottom (uv.y = 0)
                float depth = saturate(1.0 - i.uv.y);
                float t = _Time.y * _WaveSpeed;

                float wx = sin(t + depth * _WaveFreqX) * _WaveAmountX * (0.15 + depth * 1.4);
                float wy = sin(t * 0.8 + depth * _WaveFreqY) * _WaveAmountY * (0.1 + depth);

                // Flip Y to mirror what is above the water plane
                float2 reflUV = float2(saturate(i.uv.x + wx), saturate(depth + wy));
                fixed4 col = tex2D(_MainTex, reflUV);

                // Darker and more teal with depth
                float fade = lerp(0.95, 0.52, depth);
                col.rgb = col.rgb * _Tint.rgb * fade;
                col.a = _Tint.a;

                // Pixel water line and ripples
                float shore = smoothstep(0.035, 0.0, depth);
                float shimmer = step(0.92, sin(i.uv.x * 160.0 + t * 1.3) * sin(depth * 90.0 - t)) * (1.0 - depth) * 0.14;
                col.rgb = lerp(col.rgb, _ShoreColor.rgb, shore * _ShoreColor.a + shimmer);

                return col;
            }
            ENDCG
        }
    }
}
