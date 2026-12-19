Shader "Bakery/Studio Backdrop"
{
    Properties
    {
        _CenterColor ("Center", Color) = (0.36, 0.51, 0.51, 1)
        _EdgeColor ("Edge", Color) = (0.15, 0.25, 0.30, 1)
        _Center ("World Center", Vector) = (10.6, 0, -7.15, 0)
        _Radius ("Gradient Radius", Float) = 75
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Background" }
        Pass
        {
            Name "Backdrop"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _CenterColor;
                half4 _EdgeColor;
                float4 _Center;
                float _Radius;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                float distanceFromCenter = distance(input.positionWS.xz, _Center.xz);
                half blend = smoothstep(0.0, max(_Radius, 1.0), distanceFromCenter);
                return lerp(_CenterColor, _EdgeColor, blend);
            }
            ENDHLSL
        }
    }
}
