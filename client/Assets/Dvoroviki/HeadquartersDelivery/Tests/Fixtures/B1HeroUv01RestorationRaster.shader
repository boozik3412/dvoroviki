Shader "Hidden/Dvoroviki/B1HeroUv01RestorationRaster"
{
    Properties { _RasterSlotId ("Diagnostic material slot", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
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
                float _RasterSlotId;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings Vertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                return output;
            }
            float4 Fragment(Varyings input, uint primitiveId : SV_PrimitiveID) : SV_Target
            {
                float eyeDepth = -mul(UNITY_MATRIX_V, float4(input.positionWS, 1.0)).z;
                return float4(eyeDepth, _RasterSlotId, (float)primitiveId, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
