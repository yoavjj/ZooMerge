Shader "Custom/UI/BurningPaper"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture (unused)", 2D) = "white" {}
        _BurnProgress ("Burn Progress", Range(0,1)) = 0

        [Header(Burn Edge Gradient)]
        _HotEdgeColor ("Hot Rim", Color) = (1,0.88,0.54,1)
        _FlameColor ("Flame Middle", Color) = (1,0.29,0.06,1)
        _CharEdgeColor ("Char Edge", Color) = (0.29,0.035,0.025,1)
        _EdgeWidth ("Gradient Width", Range(0,0.075)) = 0.024
        _EdgeOpacity ("Gradient Opacity", Range(0,1)) = 0.85

        [Header(Cosmic Glow)]
        _GlowColor ("Glow Color", Color) = (0.22,0.43,1,1)
        _GlowWidth ("Glow Spread", Range(0,0.14)) = 0.060
        _GlowOpacity ("Glow Intensity", Range(0,1)) = 0.52

        [HideInInspector] _BurnField ("Baked Spots", 2D) = "black" {}
        [HideInInspector] _BurnFieldData ("Layout Data", Vector) = (0,0,0,0)

        [Header(Paper Texture)]
        _Roughness ("Edge Roughness", Range(0,0.075)) = 0.036
        _GrainScale ("Grain Scale", Range(3,40)) = 10
        _Softness ("Edge Softness", Range(0.001,0.02)) = 0.003

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
        [HideInInspector] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "BurningPaper"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            float _BurnProgress, _EdgeWidth, _Roughness, _GrainScale, _Softness;
            half _EdgeOpacity;
            float4 _ClipRect, _BurnFieldData;
            float _GlowWidth;
            half _GlowOpacity;
            half4 _GlowColor;
            sampler2D _BurnField;
            half4 _HotEdgeColor, _FlameColor, _CharEdgeColor;

            static const float2 SeedA = float2(0.13, 0.19);
            static const float2 SeedB = float2(0.84, 0.27);
            static const float2 SeedC = float2(0.43, 0.52);
            static const float2 SeedD = float2(0.23, 0.86);
            static const float2 SeedE = float2(0.82, 0.75);

            struct VertexInput
            {
                float4 vertex : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct VertexOutput
            {
                float4 vertex : SV_POSITION;
                float2 localPosition : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float2 aspect : TEXCOORD2;
                float front : TEXCOORD3;
                half alpha : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float DistanceSq(float2 uv, float2 seed, float2 aspect)
            {
                float2 delta = (uv - seed) * aspect;
                return dot(delta, delta);
            }

            float TileBound(float2 seed, float2 lower, float2 upper, float2 aspect)
            {
                float2 farthest = max(abs(lower - seed), abs(upper - seed)) * aspect;
                return dot(farthest, farthest);
            }

            float Hash(float2 p)
            {
                float3 v = frac(p.xyx * 0.1031);
                v += dot(v, v.yzx + 33.33);
                return frac((v.x + v.y) * v.z);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1,0)), f.x),
                            lerp(Hash(cell + float2(0,1)), Hash(cell + float2(1,1)), f.x), f.y);
            }

            VertexOutput vert(VertexInput v)
            {
                VertexOutput o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.localPosition = v.vertex.xy;
                o.uv = v.uv;
                o.alpha = v.color.a;
                float2 size = max(_ScreenParams.xy, 1.0);
                o.aspect = size / max(size.x, size.y);

                // Each quadrant has a seed; the farthest point per quadrant bounds the final radius.
                float bottom = max(TileBound(SeedA, float2(0,0), float2(.5,.5), o.aspect),
                                   TileBound(SeedB, float2(.5,0), float2(1,.5), o.aspect) + .0008);
                float top = max(TileBound(SeedD, float2(0,.5), float2(.5,1), o.aspect) + .0020,
                                TileBound(SeedE, float2(.5,.5), float2(1,1), o.aspect) + .0004);
                float glowSpread = _GlowWidth * step(0.0001, _GlowOpacity) * step(0.0001, _GlowColor.a);
                float pad = 0.5 * _Roughness + max(_EdgeWidth, glowSpread) + _Softness;
                float maxArrival = _BurnFieldData.y > 0.5 ? _BurnFieldData.x : sqrt(max(bottom, top));
                o.front = lerp(-pad, maxArrival + pad, saturate(_BurnProgress));
                return o;
            }

            half4 frag(VertexOutput i) : SV_Target
            {
                half coverage = 0;
                half edge = 0;
                half glow = 0;
                half3 edgeColor = 0;
                if (_BurnProgress >= 1.0)
                {
                    coverage = 1;
                }
                else if (_BurnProgress > 0.0)
                {
                    // The baked layout is one sample regardless of how many spots it contains.
                    float arrival;
                    if (_BurnFieldData.y > 0.5)
                    {
                        float2 packedField = tex2D(_BurnField, i.uv).rg;
                        float distance01 = dot(packedField, float2(65280.0, 255.0) / 65535.0);
                        arrival = distance01 * _BurnFieldData.x;
                    }
                    else
                    {
                        float nearest = min(DistanceSq(i.uv, SeedA, i.aspect),
                                            DistanceSq(i.uv, SeedB, i.aspect) + .0008);
                        nearest = min(nearest, DistanceSq(i.uv, SeedC, i.aspect) + .0031);
                        nearest = min(nearest, DistanceSq(i.uv, SeedD, i.aspect) + .0020);
                        nearest = min(nearest, DistanceSq(i.uv, SeedE, i.aspect) + .0004);
                        arrival = sqrt(nearest);
                    }

                    float2 grainUV = i.uv * i.aspect * _GrainScale;
                    float broad = Noise(grainUV);
                    float fine = Noise(grainUV * 4.7 + float2(8.7, 2.9));
                    float ragged = (lerp(broad, fine, 0.28) - 0.5) * _Roughness;
                    float depth = i.front - arrival + ragged;
                    coverage = smoothstep(-_Softness, _Softness, depth);

                    float width = max(_EdgeWidth, 0.0001);
                    float intoPaper = saturate(max(depth, 0.0) / width);
                    half4 hotToFlame = lerp(_HotEdgeColor, _FlameColor, smoothstep(0.0, 0.42, intoPaper));
                    half4 color = lerp(hotToFlame, _CharEdgeColor, smoothstep(0.40, 1.0, intoPaper));
                    float band = smoothstep(-0.26 * width - _Softness, 0.0, depth)
                               * (1.0 - smoothstep(0.58 * width, width, depth));
                    edge = band * color.a * _EdgeOpacity * lerp(0.67, 1.0, fine)
                         * step(0.0001, _EdgeWidth);
                    edgeColor = color.rgb;

                    // A broad blue halo catches the torn edge without a screen copy or bloom pass.
                    float spread = max(_GlowWidth, 0.0001);
                    float halo = 1.0 - smoothstep(0.0, spread, abs(depth));
                    float life = smoothstep(0.0, 0.13, _BurnProgress)
                               * (1.0 - smoothstep(0.82, 1.0, _BurnProgress));
                    glow = halo * halo * life * saturate(_GlowOpacity * _GlowColor.a)
                         * lerp(0.52, 1.0, broad) * step(0.0001, _GlowWidth);
                }

                half opacity = i.alpha;
                #ifdef UNITY_UI_CLIP_RECT
                    opacity *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif
                half effects = edge + glow * (1.0h - edge);
                half alpha = (coverage + effects * (1.0h - coverage)) * opacity;
                half3 rgb = edgeColor * edge + _GlowColor.rgb * glow * (1.0h - edge);
                #ifdef UNITY_UI_ALPHACLIP
                    clip(alpha - 0.001h);
                #endif
                return half4(rgb * opacity, alpha);
            }
            ENDCG
        }
    }
    CustomEditor "LittleArk.Editor.BurningPaperShaderGUI"
}
