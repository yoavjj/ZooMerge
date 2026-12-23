Shader "Game/UI/PremiumColorFlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Mask", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _ColorA ("Mint Highlight", Color) = (0.89,0.996,0.969,1)
        _ColorB ("Cyan", Color) = (0.294,0.961,0.925,1)
        _ColorC ("Lavender", Color) = (0.706,0.6,0.98,1)
        _ColorD ("Pink", Color) = (0.792,0.541,0.878,1)
        _LoopSeconds ("Loop Seconds", Range(1,20)) = 6
        _ColorSpread ("Color Spread", Range(0.5,6)) = 3
        _PhaseOffset ("Phase Offset (Turns)", Range(0,1)) = 0.1
        _Opacity ("Opacity", Range(0,1)) = 1
        _FlowCenter ("Flow Center (Screen XY)", Vector) = (0.5,0.5,0,0)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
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
            Name "ColorFlow"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 vertex : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 flow : TEXCOORD1;
                float4 localPosition : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            half4 _Color, _ColorA, _ColorB, _ColorC, _ColorD, _TextureSampleAdd;
            float4 _ClipRect, _FlowCenter;
            float _LoopSeconds, _PhaseOffset, _ColorSpread;
            half _Opacity;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.localPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                // Screen coordinates keep the color field continuous across all nine slices.
                float4 screen = ComputeScreenPos(o.vertex);
                float2 p = screen.xy / max(screen.w, 0.0001) - _FlowCenter.xy;
                float angle = frac(_Time.y / max(_LoopSeconds, 0.05) + _PhaseOffset) * 6.2831853;
                float s, c;
                sincos(angle, s, c);
                o.flow = float2(c*p.x - s*p.y, s*p.x + c*p.y);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                // Four broad, softly overlapping lobes; the rotation is calculated per vertex.
                half4 w = saturate(0.5 + half4(i.flow.x, i.flow.y, -i.flow.x, -i.flow.y) * _ColorSpread);
                w = w*w*(3.0h - 2.0h*w);
                w *= w;
                half3 rgb = (_ColorA.rgb*w.x + _ColorB.rgb*w.y + _ColorC.rgb*w.z + _ColorD.rgb*w.w)
                          / max(dot(w, half4(1,1,1,1)), 0.001h);
                half alpha = (tex2D(_MainTex, i.uv).a + _TextureSampleAdd.a) * i.color.a * _Opacity;
                #ifdef UNITY_UI_CLIP_RECT
                    alpha *= UnityGet2DClipping(i.localPosition.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(alpha - 0.001h);
                #endif
                return half4(rgb * i.color.rgb, alpha);
            }
            ENDCG
        }
    }
}
