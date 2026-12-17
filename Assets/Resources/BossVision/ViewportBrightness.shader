Shader "Western Lemegeton/Boss Vision/Viewport Brightness"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _OverallBrightness ("Overall brightness", Range(0, 1)) = 1
        _EdgeBrightness ("Outer brightness multiplier", Range(0, 1)) = 1
        _ViewportScale ("Viewport size in short-side units", Vector) = (1, 1, 0, 0)
        _ClearRadius ("Clear radius in short-side units", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        ZTest Always
        ColorMask RGB
        // 화면에 이미 그려진 RGB에 같은 밝기 배율을 곱한다.
        Blend Zero SrcColor
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _OverallBrightness;
            float _EdgeBrightness;
            float4 _ViewportScale;
            float _ClearRadius;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 fromCenter : TEXCOORD0;
            };

            Varyings vert(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(vertex);
                output.fromCenter = (uv - 0.5) * _ViewportScale.xy;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float distanceFromCenter = length(input.fromCenter);
                float edge = smoothstep(_ClearRadius, _ClearRadius + 0.13, distanceFromCenter);
                half brightness = _OverallBrightness * lerp(1.0, _EdgeBrightness, edge);
                return half4(brightness, brightness, brightness, 1);
            }
            ENDCG
        }
    }
}
