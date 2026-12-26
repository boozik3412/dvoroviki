Shader "Hidden/Dvoroviki/Uv01MaterialIdDepth"
{
    Properties
    {
        _IdColor ("Diagnostic material ID", Color) = (1, 0, 0, 1)
        _DepthMode ("Diagnostic eye-depth mode", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Uv01Diagnostic"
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
                float4 _IdColor;
                float _DepthMode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };
            Varyings Vertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                return output;
            }
            float4 Fragment(Varyings input) : SV_Target
            {
                if (_DepthMode > 0.5)
                {
                    float eyeDepth = -mul(UNITY_MATRIX_V, float4(input.positionWS, 1.0)).z;
                    return float4(eyeDepth, 0.0, 0.0, 1.0);
                }
                return _IdColor;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
