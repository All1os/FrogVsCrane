Shader "Duel/SanctuaryWave"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _BeforeTex ("Battle", 2D) = "white" {}
        _SpringTex ("Spring", 2D) = "white" {}
        _WaveShape ("Origin, reach, progress", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; float2 world : TEXCOORD1; };
            sampler2D _BeforeTex, _SpringTex;
            float4 _WaveShape;
            Varyings vert(Input v)
            {
                Varyings o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xy;
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                float2 delta = i.world - _WaveShape.xy;
                float edge = abs(delta.x) / _WaveShape.z + 0.06 * sin(delta.y * 1.35 + delta.x * 0.42);
                float front = lerp(-0.25, 1.28, _WaveShape.w);
                float mask = smoothstep(-0.15, 0.15, front - edge);
                fixed4 a = tex2D(_BeforeTex, i.uv);
                fixed4 b = tex2D(_SpringTex, i.uv);
                // Premultiplication keeps soft boundaries clean across the transparent tree silhouettes.
                a.rgb *= a.a;
                b.rgb *= b.a;
                return lerp(a, b, mask);
            }
            ENDCG
        }
    }
}
