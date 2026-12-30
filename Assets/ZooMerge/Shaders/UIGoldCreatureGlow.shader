Shader "Custom/UI/GoldCreatureGlow"
{
 Properties {
  [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
  _Color ("Tint", Color) = (1,1,1,1)
  _GlowColor ("Golden Glow", Color) = (1,.69,.10,1)
  _GlowStrength ("Glow Strength", Range(0,2)) = .62
  _PulseAmount ("Pulse Amount", Range(0,1)) = .16
  _PulseSpeed ("Pulse Speed", Range(0,12)) = 5
  _StencilComp ("Stencil Comparison", Float)=8
  _Stencil ("Stencil ID", Float)=0
  _StencilOp ("Stencil Operation", Float)=0
  _StencilWriteMask ("Stencil Write Mask", Float)=255
  _StencilReadMask ("Stencil Read Mask", Float)=255
  _ColorMask ("Color Mask", Float)=15
  [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float)=0
 }
 SubShader {
  Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True"}
  Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
  Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
  Blend One OneMinusSrcAlpha
  ColorMask [_ColorMask]
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma target 2.0
   #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
   #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
   #include "UnityCG.cginc"
   #include "UnityUI.cginc"
   struct appdata { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct v2f { float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float4 localPos:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
   sampler2D _MainTex; fixed4 _Color,_GlowColor,_TextureSampleAdd; float4 _ClipRect;
   half _GlowStrength,_PulseAmount,_PulseSpeed;
   v2f vert(appdata v){v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.localPos=v.vertex;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color*_Color;return o;}
   half4 frag(v2f i):SV_Target {
    half4 tex=tex2D(_MainTex,i.uv)+_TextureSampleAdd;
    half opacity=i.color.a;
    #ifdef UNITY_UI_CLIP_RECT
       opacity*=UnityGet2DClipping(i.localPos.xy,_ClipRect);
    #endif
    half a=tex.a*opacity;
    #ifdef UNITY_UI_ALPHACLIP
       clip(a-.001);
    #endif
    // Preserve the painted creature, amplify its transparent golden rim and hot details.
    half brightness=smoothstep(.12,.92,tex.g);
    half pulse=1+_PulseAmount*sin(_Time.y*_PulseSpeed);
    half3 baseCol=tex.rgb*i.color.rgb* a;
    half glow=brightness*(.28+.72*(1-tex.a))*a*_GlowStrength*pulse;
    return half4(baseCol+_GlowColor.rgb*glow,a);
   }
   ENDCG
  }
 }
}