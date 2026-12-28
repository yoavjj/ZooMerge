
Shader "Custom/UI/SpacePlanetMaterialization"
{
    Properties
    {
        [PerRendererData]
        _MainTex ("Sprite Texture", 2D) = "white" {}

        _Color ("Tint", Color) = (1,1,1,1)

        [Header(Materialization)]
        _DissolveAmount ("Dissolve Amount", Range(0,1)) = 0

        [Toggle]
        _Reverse ("Reverse Progress", Float) = 0

        [Toggle]
        _FlipVertical ("Flip Vertical Direction", Float) = 0

        [Header(Energy Edge)]
        [HDR]
        _EnergyColor ("Energy Color", Color) = (0.1,0.8,1,1)

        _EdgeWidth ("Edge Width", Range(0.001,0.15)) = 0.025
        _EdgeSoftness ("Edge Softness", Range(0.001,0.3)) = 0.08
        _EdgeIntensity ("Edge Intensity", Range(0,5)) = 0.4

        [Header(Cosmic Fog)]
        [HDR]
        _FogColor ("Fog Color", Color) = (0.15,0.65,1,1)

        _FogWidth ("Fog Width", Range(0.01,0.5)) = 0.22
        _FogSoftness ("Fog Softness", Range(0.01,0.4)) = 0.15
        _FogIntensity ("Fog Intensity", Range(0,3)) = 1.0
        _FogAlpha ("Fog Alpha", Range(0,1)) = 0.45

        _FogNoiseScale ("Fog Noise Scale", Range(1,30)) = 5
        _FogNoiseStrength ("Fog Noise Strength", Range(0,1)) = 0.65
        _FogSpeed ("Fog Speed", Range(0,2)) = 0.25

        [Header(Outer Fog)]
        _OuterFogRadius ("Outer Fog Radius", Range(0.1,0.7)) = 0.42
        _OuterFogSoftness ("Outer Fog Softness", Range(0.01,0.4)) = 0.12
        _OuterFogIntensity ("Outer Fog Intensity", Range(0,1)) = 0.6

        [Header(Cosmic Distortion)]
        _NoiseScale ("Noise Scale", Range(1,50)) = 8
        _NoiseStrength ("Noise Strength", Range(0,0.3)) = 0.1

        [Header(Energy Scan)]
        _ScanWidth ("Scan Width", Range(0.01,0.3)) = 0.12
        _ScanIntensity ("Scan Intensity", Range(0,3)) = 0.15

        [Header(Surface Sparkles)]
        _SparkleScale ("Sparkle Scale", Range(5,100)) = 45
        _SparkleIntensity ("Sparkle Intensity", Range(0,3)) = 0.5

        [HideInInspector]
        _StencilComp ("Stencil Comparison", Float) = 8

        [HideInInspector]
        _Stencil ("Stencil ID", Float) = 0

        [HideInInspector]
        _StencilOp ("Stencil Operation", Float) = 0

        [HideInInspector]
        _StencilWriteMask ("Stencil Write Mask", Float) = 255

        [HideInInspector]
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        [HideInInspector]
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
            "CanUseSpriteAtlas" = "False"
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
            Name "SpaceMaterialization"

            CGPROGRAM

            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 localPosition : TEXCOORD1;
            };

            sampler2D _MainTex;

            half4 _Color;
            half4 _EnergyColor;
            half4 _FogColor;
            half4 _TextureSampleAdd;

            float4 _ClipRect;

            float _DissolveAmount;
            float _Reverse;
            float _FlipVertical;

            float _EdgeWidth;
            float _EdgeSoftness;
            float _EdgeIntensity;

            float _FogWidth;
            float _FogSoftness;
            float _FogIntensity;
            float _FogAlpha;

            float _FogNoiseScale;
            float _FogNoiseStrength;
            float _FogSpeed;

            float _OuterFogRadius;
            float _OuterFogSoftness;
            float _OuterFogIntensity;

            float _NoiseScale;
            float _NoiseStrength;

            float _ScanWidth;
            float _ScanIntensity;

            float _SparkleScale;
            float _SparkleIntensity;

            // =============================================
            // LIGHTWEIGHT PROCEDURAL NOISE
            // =============================================

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);

                return frac(p.x * p.y);
            }

            float Noise(float2 uv)
            {
                float2 cell = floor(uv);
                float2 f = frac(uv);

                f = f * f * (3.0 - 2.0 * f);

                float a = Hash(cell);
                float b = Hash(cell + float2(1,0));
                float c = Hash(cell + float2(0,1));
                float d = Hash(cell + float2(1,1));

                return lerp(
                    lerp(a, b, f.x),
                    lerp(c, d, f.x),
                    f.y
                );
            }

            // =============================================
            // CLOUD NOISE
            // Two layers for softer organic fog.
            // =============================================

            float CloudNoise(float2 uv)
            {
                float cloud = Noise(uv) * 0.65;

                cloud += Noise(
                    uv * 2.03 + float2(7.2, 3.8)
                ) * 0.35;

                return cloud;
            }

            // =============================================
            // VERTEX
            // =============================================

            v2f vert(appdata v)
            {
                v2f o;

                o.localPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;

                return o;
            }

            // =============================================
            // FRAGMENT
            // =============================================

            half4 frag(v2f i) : SV_Target
            {
                half4 sprite =
                    tex2D(_MainTex, i.uv)
                    + _TextureSampleAdd;

                half4 col = sprite * i.color;

                float progress =
                    saturate(_DissolveAmount);

                // 0 = fully visible
                // 1 = fully dissolved

                if (_Reverse > 0.5)
                {
                    progress = 1.0 - progress;
                }

                // -----------------------------------------
                // CLEAN ANIMATION ENDPOINTS
                // Avoid unnecessary noise calculations
                // when the animation is finished.
                // -----------------------------------------

                if (progress >= 1.0)
                {
                    return half4(0,0,0,0);
                }

                if (progress <= 0.0)
                {
                    #ifdef UNITY_UI_CLIP_RECT
                    col.a *= UnityGet2DClipping(
                        i.localPosition.xy,
                        _ClipRect
                    );
                    #endif

                    #ifdef UNITY_UI_ALPHACLIP
                    clip(col.a - 0.001);
                    #endif

                    return col;
                }

                // -----------------------------------------
                // COSMIC REVEAL FIELD
                // -----------------------------------------

                float noise =
                    Noise(i.uv * _NoiseScale);

                float field =
                    i.uv.y +
                    (noise - 0.5) * _NoiseStrength;

                // Flip the same noisy boundary, rather than reversing time.
                field = lerp(field, 1.0 - field, step(0.5, _FlipVertical));

                float padding =
                    _NoiseStrength +
                    _EdgeSoftness +
                    _FogWidth +
                    _FogSoftness;

                float threshold =
                    lerp(
                        1.0 + padding,
                        -padding,
                        progress
                    );

                float distance =
                    threshold - field;

                // -----------------------------------------
                // SOFT PLANET MATERIALIZATION
                //
                // Unlike a hard dissolve, the sprite
                // gradually fades through the fog.
                // -----------------------------------------

                float reveal =
                    smoothstep(
                        -_EdgeSoftness,
                        _EdgeSoftness,
                        distance
                    );

                // -----------------------------------------
                // TRANSITION MASK
                // -----------------------------------------

                float transitionMask =
                    smoothstep(
                        0.0,
                        0.08,
                        progress
                    )
                    *
                    (
                        1.0 - smoothstep(
                            0.92,
                            1.0,
                            progress
                        )
                    );

                // -----------------------------------------
                // ANIMATED COSMIC CLOUDS
                // -----------------------------------------

                float2 fogUV =
                    i.uv * _FogNoiseScale;

                fogUV += float2(
                    _Time.y * _FogSpeed * 0.35,
                    -_Time.y * _FogSpeed
                );

                float cloudNoise =
                    CloudNoise(fogUV);

                float cloudVariation =
                    lerp(
                        1.0,
                        smoothstep(
                            0.15,
                            0.85,
                            cloudNoise
                        ),
                        _FogNoiseStrength
                    );

                // -----------------------------------------
                // WIDE FOG TRANSITION
                //
                // Exists on both sides of the reveal
                // boundary, including transparent pixels.
                // -----------------------------------------

                float fogDistance =
                    abs(distance);

                float fog =
                    1.0 - smoothstep(
                        0.0,
                        _FogWidth + _FogSoftness,
                        fogDistance
                    );

                fog *= cloudVariation;
                fog *= transitionMask;

                // -----------------------------------------
                // OUTER ATMOSPHERIC FOG
                //
                // Allows the cloud to extend beyond
                // the original sprite alpha.
                // -----------------------------------------

                float2 centeredUV =
                    i.uv - float2(0.5, 0.5);

                float radialDistance =
                    length(centeredUV);

                float outerMask =
                    1.0 - smoothstep(
                        _OuterFogRadius,
                        _OuterFogRadius +
                        _OuterFogSoftness,
                        radialDistance
                    );

                // Fade before reaching the UI quad edges.
                // Prevents visible rectangular clipping.

                float2 borderDistance =
                    min(i.uv, 1.0 - i.uv);

                float borderMask =
                    smoothstep(
                        0.0,
                        0.08,
                        min(
                            borderDistance.x,
                            borderDistance.y
                        )
                    );

                outerMask *= borderMask;

                // Keep stronger fog over the planet,
                // while allowing a softer outer cloud.

                float silhouetteMask =
                    max(
                        saturate(sprite.a),
                        outerMask * _OuterFogIntensity
                    );

                fog *= silhouetteMask;
                fog *= borderMask;

                // -----------------------------------------
                // SOFT ENERGY EDGE
                // -----------------------------------------

                float edge =
                    1.0 - smoothstep(
                        0.0,
                        _EdgeWidth + _EdgeSoftness,
                        abs(distance)
                    );

                edge *= reveal;
                edge *= transitionMask;

                // -----------------------------------------
                // SUBTLE SCANNING LIGHT
                // -----------------------------------------

                float scanDistance =
                    abs(
                        distance -
                        _ScanWidth * 0.5
                    );

                float scan =
                    1.0 - smoothstep(
                        0.0,
                        _ScanWidth,
                        scanDistance
                    );

                scan *= reveal;
                scan *= transitionMask;

                // -----------------------------------------
                // SMALL COSMIC SPARKLES
                // -----------------------------------------

                float2 sparkleUV =
                    i.uv * _SparkleScale;

                float2 sparkleCell =
                    floor(sparkleUV);

                float2 sparkleLocal =
                    frac(sparkleUV) - 0.5;

                float randomValue =
                    Hash(sparkleCell);

                float sparkleShape =
                    1.0 - smoothstep(
                        0.04,
                        0.22,
                        length(sparkleLocal)
                    );

                float sparkle =
                    step(0.94, randomValue) *
                    sparkleShape *
                    scan;

                // -----------------------------------------
                // PLANET COLOR
                // -----------------------------------------

                float3 planetRGB =
                    sprite.rgb * i.color.rgb;

                planetRGB +=
                    _EnergyColor.rgb *
                    edge *
                    _EdgeIntensity;

                planetRGB +=
                    _EnergyColor.rgb *
                    scan *
                    _ScanIntensity;

                planetRGB +=
                    _EnergyColor.rgb *
                    sparkle *
                    _SparkleIntensity;

                float planetAlpha =
                    saturate(sprite.a * reveal);

                // -----------------------------------------
                // FOG COLOR
                //
                // Independent from the original sprite RGB.
                // This avoids dark or colored artifacts
                // in transparent areas of the texture.
                // -----------------------------------------

                float3 fogRGB =
                    _FogColor.rgb *
                    _FogIntensity *
                    i.color.rgb;

                float fogAlpha =
                    saturate(
                        fog *
                        _FogAlpha *
                        _FogColor.a
                    );

                // -----------------------------------------
                // COMPOSITE FOG OVER PLANET
                //
                // Correct alpha composition allows the fog
                // to appear outside the original silhouette
                // without creating a hard colored rectangle.
                // -----------------------------------------

                float finalAlpha =
                    fogAlpha +
                    planetAlpha * (1.0 - fogAlpha);

                float3 finalRGB =
                    (
                        fogRGB * fogAlpha
                        +
                        planetRGB *
                        planetAlpha *
                        (1.0 - fogAlpha)
                    )
                    /
                    max(finalAlpha, 0.0001);

                col.rgb = finalRGB;

                // Preserve UI Image and CanvasGroup opacity.
                col.a =
                    saturate(
                        finalAlpha * i.color.a
                    );

                // -----------------------------------------
                // UNITY UI MASKING
                // -----------------------------------------

                #ifdef UNITY_UI_CLIP_RECT
                col.a *= UnityGet2DClipping(
                    i.localPosition.xy,
                    _ClipRect
                );
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(col.a - 0.001);
                #endif

                return col;
            }

            ENDCG
        }
    }
}
