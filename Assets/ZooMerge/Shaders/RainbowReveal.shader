Shader "Game/UI/RainbowReveal"
{
    Properties
    {
        [PerRendererData]
        _MainTex ("Sprite Texture", 2D) = "white" {}

        _Color ("Tint", Color) = (1,1,1,1)

        [Header(Reveal)]
        _Reveal ("Reveal", Range(0,1)) = 1
        _RevealSoftness ("Reveal Softness", Range(0.001,0.2)) = 0.03

        [Toggle]
        _CenterOut ("Reveal From Center", Float) = 1

        [Header(Rainbow)]
        _Brightness ("Brightness", Range(0,3)) = 1
        _Saturation ("Saturation", Range(0,2)) = 1

        [Header(Motion)]
        _MotionStrength ("Motion Strength", Range(0,1)) = 0.2
        _MotionSpeed ("Motion Speed", Range(0,5)) = 0.8
        _MotionScale ("Motion Scale", Range(1,20)) = 6

        [Header(Glow)]
        _GlowColor ("Glow Color", Color) = (1,0.8,0.3,1)
        _GlowIntensity ("Glow Intensity", Range(0,5)) = 1.5
        _GlowSize ("Glow Size", Range(0,12)) = 3

        [Header(Glow Pulse)]
        _GlowPulseAmount ("Glow Pulse Amount", Range(0,1)) = 0.25
        _GlowPulseSpeed ("Glow Pulse Speed", Range(0,5)) = 1.2

        // ========================================================
        // UNITY UI
        // ========================================================

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)]
        _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off

        ZTest [unity_GUIZTestMode]

        Blend SrcAlpha OneMinusSrcAlpha

        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"

            CGPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;

                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;

                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;

            float4 _MainTex_TexelSize;

            fixed4 _Color;
            fixed4 _TextureSampleAdd;

            float4 _ClipRect;

            float _Reveal;
            float _RevealSoftness;
            float _CenterOut;

            float _Brightness;
            float _Saturation;

            float _MotionStrength;
            float _MotionSpeed;
            float _MotionScale;

            fixed4 _GlowColor;
            float _GlowIntensity;
            float _GlowSize;

            float _GlowPulseAmount;
            float _GlowPulseSpeed;

            // ====================================================
            // VERTEX
            // ====================================================

            v2f vert(
                appdata_t v)
            {
                v2f output;

                UNITY_SETUP_INSTANCE_ID(v);

                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(
                    output
                );

                output.worldPosition =
                    v.vertex;

                output.vertex =
                    UnityObjectToClipPos(
                        v.vertex
                    );

                output.texcoord =
                    v.texcoord;

                output.color =
                    v.color *
                    _Color;

                return output;
            }

            // ====================================================
            // GLOW SAMPLE
            // ====================================================

            float GetGlowAlpha(
                float2 uv)
            {
                float2 texel =
                    _MainTex_TexelSize.xy *
                    _GlowSize;

                float alpha =
                    0.0;

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv +
                        float2(texel.x, 0)
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv -
                        float2(texel.x, 0)
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv +
                        float2(0, texel.y)
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv -
                        float2(0, texel.y)
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv +
                        texel
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv -
                        texel
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv +
                        float2(
                            texel.x,
                            -texel.y
                        )
                    ).a
                );

                alpha = max(
                    alpha,
                    tex2D(
                        _MainTex,
                        uv +
                        float2(
                            -texel.x,
                            texel.y
                        )
                    ).a
                );

                return alpha;
            }

            // ====================================================
            // FRAGMENT
            // ====================================================

            fixed4 frag(
                v2f i) : SV_Target
            {
                fixed4 source =
                    tex2D(
                        _MainTex,
                        i.texcoord
                    ) +
                    _TextureSampleAdd;

                fixed4 color =
                    source *
                    i.color;

                // =================================================
                // REVEAL
                // =================================================

                float revealPosition;

                if (_CenterOut > 0.5)
                {
                    revealPosition =
                        abs(
                            i.texcoord.x -
                            0.5
                        ) *
                        2.0;
                }
                else
                {
                    revealPosition =
                        i.texcoord.x;
                }

                float softness =
                    max(
                        _RevealSoftness,
                        0.0001
                    );

                float threshold =
                    lerp(
                        -softness,
                        1.0 + softness,
                        _Reveal
                    );

                float revealMask =
                    1.0 -
                    smoothstep(
                        threshold -
                        softness,
                        threshold +
                        softness,
                        revealPosition
                    );

                // =================================================
                // SATURATION
                // =================================================

                float luminance =
                    dot(
                        color.rgb,
                        float3(
                            0.2126,
                            0.7152,
                            0.0722
                        )
                    );

                color.rgb =
                    lerp(
                        luminance.xxx,
                        color.rgb,
                        _Saturation
                    );

                // =================================================
                // MOVING LIGHT
                // =================================================

                float motion =
                    sin(
                        (
                            i.texcoord.x +
                            i.texcoord.y * 0.35
                        ) *
                        _MotionScale +
                        _Time.y *
                        _MotionSpeed
                    );

                motion =
                    motion *
                    0.5 +
                    0.5;

                // Sharpen the wave slightly.
                motion =
                    pow(
                        motion,
                        3.0
                    );

                float motionBoost =
                    1.0 +
                    motion *
                    _MotionStrength;

                color.rgb *=
                    motionBoost;

                color.rgb *=
                    _Brightness;

                // =================================================
                // GLOW
                // =================================================

                float glowAlpha =
                    GetGlowAlpha(
                        i.texcoord
                    );

                // Don't put the strongest glow
                // directly over opaque rainbow pixels.
                float outerGlow =
                    saturate(
                        glowAlpha -
                        source.a
                    );

                float pulse =
                    sin(
                        _Time.y *
                        _GlowPulseSpeed *
                        6.283185
                    ) *
                    0.5 +
                    0.5;

                float pulseStrength =
                    lerp(
                        1.0,
                        1.0 +
                        _GlowPulseAmount,
                        pulse
                    );

                float glow =
                    outerGlow *
                    _GlowIntensity *
                    pulseStrength;

                glow *=
                    revealMask;

                color.rgb +=
                    _GlowColor.rgb *
                    glow;

                color.a =
                    max(
                        color.a *
                        revealMask,
                        glow *
                        _GlowColor.a
                    );

                // =================================================
                // UI CLIPPING
                // =================================================

                #ifdef UNITY_UI_CLIP_RECT

                color.a *=
                    UnityGet2DClipping(
                        i.worldPosition.xy,
                        _ClipRect
                    );

                #endif

                #ifdef UNITY_UI_ALPHACLIP

                clip(
                    color.a -
                    0.001
                );

                #endif

                return color;
            }

            ENDCG
        }
    }
}