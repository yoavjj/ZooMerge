Shader "Custom/UI/HealingStar"
{
 Properties {
  [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
  _Color ("Tint", Color) = (1,1,1,1)
  _StencilComp ("Stencil Comparison", Float)=8
  _Stencil ("Stencil ID", Float)=0
  _StencilOp ("Stencil Operation", Float)=0
  _StencilWriteMask ("Stencil Write Mask", Float)=255
  _StencilReadMask ("Stencil Read Mask", Float)=255
  _ColorMask ("Color Mask", Float)=15
  [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float)=0
 }
 SubShader {
  Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent"}
  Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
  Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode] Blend One One ColorMask [_ColorMask]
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
   fixed4 _Color; float4 _ClipRect;
   v2f vert(appdata v){v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.localPos=v.vertex;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color*_Color;return o;}
   half4 frag(v2f i):SV_Target {
    float2 d=(i.uv*2-1); float2 q=abs(d)*float2(1.16,.93);
    half radius=dot(d,d);
    half shape=sqrt(q.x)+sqrt(q.y);
    half star=1-smoothstep(.80,1.04,shape);
    half halo=exp2(-5.5*radius)*saturate(1-radius);
    half a=i.color.a;
    #ifdef UNITY_UI_CLIP_RECT
       a*=UnityGet2DClipping(i.localPos.xy,_ClipRect);
    #endif
    half3 rgb=i.color.rgb*halo*.37+lerp(i.color.rgb,half3(1,.98,.80),.85)*star*1.25;
    #ifdef UNITY_UI_ALPHACLIP
      clip(a*(halo+star)-.001);
    #endif
    return half4(rgb*a,0);
   }
   ENDCG
  }
 }
}