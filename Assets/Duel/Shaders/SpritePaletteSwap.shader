Shader "Duel/SpritePaletteSwap"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _PalTex ("Palette LUT", 2D) = "black" {}
        _PaletteId ("Palette Column", Float) = 0
        _UsePalette ("Use Palette", Float) = 0
        _FlashColor ("Flash Color", Color) = (1,1,1,1)
        _FlashAmount ("Flash Amount", Range(0, 1)) = 0
        _SwapRedGreen ("Swap Red and Green", Range(0, 1)) = 0
        _BladeGlint ("Blade Glint", Range(0, 1)) = 0
        _GlintColor ("Blade Glint Color", Color) = (1,0.54,0,1)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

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

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            sampler2D _PalTex;
            float4 _PalTex_TexelSize;
            float _PaletteId;
            float _UsePalette;
            fixed4 _FlashColor;
            float _FlashAmount;
            float _SwapRedGreen;
            float _BladeGlint;
            fixed4 _GlintColor;
            bool IsBlade(half4 p) { return p.a > 0.1 && abs(p.r - 1.0) < 0.04 && abs(p.g - 0.141) < 0.04 && abs(p.b - 0.141) < 0.04; }
            bool IsCrest(half4 p) { return p.a > 0.1 && abs(p.r - 0.376) < 0.03 && abs(p.g - 0.220) < 0.03 && abs(p.b - 0.227) < 0.03; }


            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color * _Color;
                return OUT;
            }

            half4 frag(v2f IN) : SV_Target
            {
                half4 orig = tex2D(_MainTex, IN.texcoord);
                if (orig.a <= 0.001) discard;
                half4 c = orig;

                if (_UsePalette > 0.5 && _PaletteId > 0.5)
                {
                    float rows = min(_PalTex_TexelSize.w, 64.0);
                    float uSrc = 0.5 * _PalTex_TexelSize.x;
                    float uDst = (_PaletteId + 0.5) * _PalTex_TexelSize.x;
                    [loop]
                    for (float r = 0.0; r < rows; r += 1.0)
                    {
                        // Top-to-bottom row lookup in Unity UV space
                        float v = 1.0 - (r + 0.5) * _PalTex_TexelSize.y;
                        fixed4 srcCol = tex2D(_PalTex, float2(uSrc, v));
                        if (srcCol.a > 0.5 && distance(srcCol.rgb, c.rgb) < 0.012)
                        {
                            fixed4 dstCol = tex2D(_PalTex, float2(uDst, v));
                            if (dstCol.a > 0.01) c.rgb = dstCol.rgb;
                            break;
                        }
                    }
                }

                c.rgb = lerp(c.rgb, c.grb, _SwapRedGreen);
                c *= IN.color;
                // Attack warning: sword and crest blink, then glow while the parry window is open
                if (_BladeGlint > 0.01)
                {
                    // Only the sword (#FF2424) and the head crest (#60383A) glow; slash trails stay red.
                    bool isBlade = IsBlade(orig);
                    if (_BladeGlint >= 0.90 && !isBlade)
                    {
                        // Thicken the thin blade by one pixel while the parry window is open
                        float2 tx = _MainTex_TexelSize.xy;
                        isBlade = IsBlade(tex2D(_MainTex, IN.texcoord + float2(tx.x, 0)))
                               || IsBlade(tex2D(_MainTex, IN.texcoord - float2(tx.x, 0)))
                               || IsBlade(tex2D(_MainTex, IN.texcoord + float2(0, tx.y)))
                               || IsBlade(tex2D(_MainTex, IN.texcoord - float2(0, tx.y)));
                    }
                    if (isBlade || IsCrest(orig))
                        c.rgb = _BladeGlint >= 0.90
                            ? _GlintColor.rgb * 1.15  // a little over 1 for bloom; more would wash orange into yellow
                            : lerp(c.rgb, _GlintColor.rgb, saturate(_BladeGlint));
                }
                c.rgb = lerp(c.rgb, _FlashColor.rgb, _FlashAmount);
                return c;
            }
            ENDCG
        }
    }
}
