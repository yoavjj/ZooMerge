Shader "Custom/Particles/AdditiveOpacityGlow"
{
    Properties
    {
        _MainTex ("Particle Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Opacity ("Opacity", Range(0,1)) = 1

        [Header(Star)]
        _CoreSize ("Core Size", Range(0.1,1)) = 1
        _CoreIntensity ("Core Intensity", Range(0,4)) = 1

        [Header(Glow)]
        _GlowColor ("Glow Tint", Color) = (1,1,1,1)
        _GlowIntensity ("Glow Intensity", Range(0,4)) = 0.65
        _GlowRadius ("Glow Radius", Range(0.1,1)) = 1
        _GlowFalloff ("Glow Falloff", Range(1,12)) = 3
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
        }

        // RGB is premultiplied here. Keep the old alpha channel blend.
        Blend One One, SrcAlpha One
        Cull Off
        Lighting Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color, _GlowColor;
            half _Opacity, _CoreIntensity, _GlowIntensity, _GlowFalloff;
            float _CoreSize, _GlowRadius;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                // Standard billboard UVs, with a centered star texture.
                float2 p = i.uv - 0.5;
                float2 coreUV = p / max(_CoreSize, 0.001) + 0.5;
                float2 texUV = TRANSFORM_TEX(coreUV, _MainTex);
                half4 tex = tex2D(_MainTex, texUV);
                float2 edge = abs(coreUV - 0.5);
                half inside = step(max(edge.x, edge.y), 0.5);
                half fade = i.color.a * _Opacity;
                half coreAlpha = tex.a * inside * fade;
                half3 core = tex.rgb * i.color.rgb * coreAlpha * _CoreIntensity;

                // Fade to zero at the circle boundary, even in transparent texels.
                float2 q = p * (2.0 / max(_GlowRadius, 0.001));
                float r2 = dot(q, q);
                half halo = saturate(1.0 - r2) * exp2(-r2 * _GlowFalloff);
                half3 glow = i.color.rgb * _GlowColor.rgb *
                    (_GlowColor.a * _GlowIntensity * halo * fade);

                return half4(core + glow, coreAlpha);
            }
            ENDCG
        }
    }
}