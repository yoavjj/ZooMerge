Shader "Custom/UI/GoldenEclipse"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture (unused)", 2D) = "white" {}
        _EclipseProgress ("Eclipse Progress", Range(0,1)) = 0
        _Center ("Focus (X, Y)", Vector) = (0.5,0.75,0,0)
        _EdgeSoftness ("Edge Softness", Range(0.001,0.12)) = 0.018
        _RimWidth ("Gold Rim Width", Range(0,0.1)) = 0.020
        _RimOpacity ("Gold Rim Opacity", Range(0,1)) = 0.85
        _RimColor ("Gold Rim Color", Color) = (1,0.65,0.19,1)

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
            Name "GoldenEclipse"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            float _EclipseProgress, _EdgeSoftness, _RimWidth;
            float4 _Center, _ClipRect;
            half4 _RimColor;
            half _RimOpacity;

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
                float2 eclipsePosition : TEXCOORD1;
                float maxRadius : TEXCOORD2;
                half alpha : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            VertexOutput vert(VertexInput v)
            {
                VertexOutput o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.localPosition = v.vertex.xy;

                // Normalize distances to the short screen axis so the window stays round in portrait.
                float2 size = _ScreenParams.xy;
                float2 aspect = size / max(min(size.x, size.y), 1.0);
                float2 center = saturate(_Center.xy);
                o.eclipsePosition = (v.uv - center) * aspect;
                o.maxRadius = length(max(center, 1.0 - center) * aspect);
                o.alpha = v.color.a;
                return o;
            }

            half4 frag(VertexOutput i) : SV_Target
            {
                half coverage = 0;
                half rim = 0;

                if (_EclipseProgress >= 1.0)
                {
                    coverage = 1;
                }
                else if (_EclipseProgress > 0.0)
                {
                    float softness = max(_EdgeSoftness, 0.001);
                    float rimWidth = max(_RimWidth, 0.001);
                    float pad = softness + 2.0 * rimWidth;
                    float radius = lerp(i.maxRadius + pad, -pad, _EclipseProgress);
                    float signedDistance = length(i.eclipsePosition) - radius;
                    coverage = smoothstep(-softness, softness, signedDistance);

                    // A narrow hot edge and softer halo. Both die away before full black.
                    float edge = abs(signedDistance);
                    float core = 1.0 - smoothstep(0.0, rimWidth, edge);
                    float halo = 1.0 - smoothstep(0.0, 2.0 * rimWidth, edge);
                    float life = smoothstep(0.0, 0.16, _EclipseProgress)
                               * (1.0 - smoothstep(0.78, 1.0, _EclipseProgress));
                    rim = (0.72 * core + 0.28 * halo) * life * _RimOpacity * _RimColor.a;
                    rim *= step(0.0001, _RimWidth);
                }

                half opacity = i.alpha;
                #ifdef UNITY_UI_CLIP_RECT
                    opacity *= UnityGet2DClipping(i.localPosition, _ClipRect);
                #endif

                half alpha = (coverage + rim * (1.0h - coverage)) * opacity;
                #ifdef UNITY_UI_ALPHACLIP
                    clip(alpha - 0.001h);
                #endif
                return half4(_RimColor.rgb * rim * opacity, alpha);
            }
            ENDCG
        }
    }
}
