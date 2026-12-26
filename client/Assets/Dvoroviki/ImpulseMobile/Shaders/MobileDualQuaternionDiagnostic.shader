Shader "Dvoroviki/ImpulseMobile/DualQuaternionDiagnostic"
{
    Properties
    {
        [MainColor] _BaseColor ("Technical base color", Color) = (0.68, 0.79, 0.94, 1)
        [HideInInspector] _UseDQ ("Vertex dual quaternion mode", Float) = 0
        [HideInInspector] _DebugNormals ("World normal RGB diagnostic", Float) = 0
        [HideInInspector] _UsePostNormals ("Bounded post-normal diagnostic", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "MatchedTechnicalForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _UseDQ;
                float _DebugNormals;
                float _UsePostNormals;
            CBUFFER_END
            StructuredBuffer<float4> _DQPalette;
            StructuredBuffer<float3> _PostNormalPalette;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv0 : TEXCOORD0;
                float4 boneIndices : TEXCOORD1;
                float4 boneWeights : TEXCOORD2;
                float2 postSelection : TEXCOORD3;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            float4 MultiplyQuaternion(float4 a, float4 b)
            {
                return float4(a.w * b.xyz + b.w * a.xyz + cross(a.xyz, b.xyz),
                    a.w * b.w - dot(a.xyz, b.xyz));
            }

            float3 RotateQuaternion(float4 q, float3 direction)
            {
                float3 doubled = 2.0 * cross(q.xyz, direction);
                return direction + q.w * doubled + cross(q.xyz, doubled);
            }

            void ApplyDualQuaternion(in Attributes input, inout float3 positionOS,
                inout float3 normalOS)
            {
                float4 reference = float4(0.0, 0.0, 0.0, 1.0);
                float4 realSum = 0.0;
                float4 dualSum = 0.0;
                bool hasReference = false;
                [unroll]
                for (int influence = 0; influence < 4; influence++)
                {
                    float weight = input.boneWeights[influence];
                    if (weight <= 0.0) continue;
                    uint bone = (uint)round(input.boneIndices[influence]);
                    float4 boneReal = _DQPalette[bone * 2];
                    float4 boneDual = _DQPalette[bone * 2 + 1];
                    if (!hasReference)
                    {
                        reference = boneReal;
                        hasReference = true;
                    }
                    float signedWeight = dot(reference, boneReal) < 0.0 ? -weight : weight;
                    realSum += signedWeight * boneReal;
                    dualSum += signedWeight * boneDual;
                }
                float inverseLength = rsqrt(max(dot(realSum, realSum), 1e-12));
                float4 realBlend = realSum * inverseLength;
                float4 dualBlend = dualSum * inverseLength;
                dualBlend -= dot(realBlend, dualBlend) * realBlend;
                float4 conjugate = float4(-realBlend.xyz, realBlend.w);
                float4 translated = MultiplyQuaternion(dualBlend, conjugate);
                float3 translation = 2.0 * translated.xyz;
                positionOS = RotateQuaternion(realBlend, positionOS) + translation;
                normalOS = normalize(RotateQuaternion(realBlend, normalOS));
            }

            Varyings Vertex(Attributes input)
            {
                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = input.normalOS;
                if (_UseDQ > 0.5)
                    ApplyDualQuaternion(input, positionOS, normalOS);
                VertexPositionInputs position = GetVertexPositionInputs(positionOS);
                Varyings output;
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                float3 normalWS = normalize(TransformObjectToWorldNormal(normalOS));
                if (_UseDQ > 0.5 && _UsePostNormals > 0.5 &&
                    input.postSelection.x >= 0.0)
                {
                    uint selected = (uint)round(input.postSelection.x);
                    // The pinned sidecar is already post-skin and in Unity world space.
                    normalWS = normalize(_PostNormalPalette[selected]);
                }
                output.normalWS = normalWS;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.normalWS);
                if (_DebugNormals > 0.5)
                    return half4(normal * 0.5 + 0.5, 1.0);
                Light key = GetMainLight();
                float diffuse = saturate(dot(normal, key.direction));
                float3 view = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                float3 halfway = normalize(key.direction + view);
                float specular = pow(saturate(dot(normal, halfway)), 32.0) * 0.02;
                float3 color = _BaseColor.rgb * (0.28 + key.color * diffuse *
                    key.distanceAttenuation) + key.color * specular;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
