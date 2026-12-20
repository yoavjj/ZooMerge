Shader "Custom/UI/HintSpotlight"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture (unused)", 2D) = "white" {}
        [HideInInspector] _FocusRect ("Focus (local center XY, half size ZW)", Vector) = (0,0,100,50)
        [HideInInspector] _AccentEllipse ("Accent oval (local center XY, radii ZW)", Vector) = (0,0,0,0)
        [HideInInspector] _DimRect ("Dim Rect (local min XY, size ZW)", Vector) = (0,0,1,1)
        _CornerRadius ("Corner Radius", Float) = 32
        _Feather ("Edge Feather", Float) = 22
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Attributes
            {
                float4 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            float4 _FocusRect;
            float4 _DimRect;
            float4 _AccentEllipse;
            float _CornerRadius;
            float _Feather;

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float radius = clamp(_CornerRadius, 0.0, min(_FocusRect.z, _FocusRect.w));
                float2 localPosition = _DimRect.xy + input.uv * _DimRect.zw;
                float2 q = abs(localPosition - _FocusRect.xy) - _FocusRect.zw + radius;
                float distanceToHole = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
                if (_AccentEllipse.z > 0.0 && _AccentEllipse.w > 0.0)
                {
                    float2 radii = max(_AccentEllipse.zw, 0.001);
                    float2 scaled = (localPosition - _AccentEllipse.xy) / radii;
                    // Approximate edge distance without a second square root.
                    float ellipseDistance = (dot(scaled, scaled) - 1.0) * (0.5 * min(radii.x, radii.y));
                    distanceToHole = min(distanceToHole, ellipseDistance);
                }
                half alpha = smoothstep(0.0, max(0.001, _Feather), distanceToHole);
                return half4(input.color.rgb, input.color.a * alpha);
            }
            ENDCG
        }
    }
}
