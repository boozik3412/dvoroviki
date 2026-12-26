Shader "Hidden/Dvoroviki/Uv01NormalUv"
{
    Properties
    {
        _DiagnosticMode ("0 normal, 1 UV0", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Uv01NormalUvDiagnostic"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _DiagnosticMode;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv0 : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float2 uv0 : TEXCOORD1;
            };
            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = GetVertexPositionInputs(input.positionOS.xyz).positionCS;
                output.normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
                output.uv0 = input.uv0;
                return output;
            }
            float4 Fragment(Varyings input) : SV_Target
            {
                if (_DiagnosticMode > 0.5)
                    return float4(input.uv0.x, input.uv0.y, 0.0, 1.0);
                return float4(normalize(input.normalWS), 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
