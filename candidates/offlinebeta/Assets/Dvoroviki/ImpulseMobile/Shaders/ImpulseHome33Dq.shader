Shader "Dvoroviki/ImpulseHome33DqPBR"
{
    Properties
    {
        [MainTexture] _BaseMap ("Pinned albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Solid base color", Color) = (1, 1, 1, 1)
        _RoughnessMap ("Pinned roughness", 2D) = "white" {}
        _ORMMap ("Pinned ORM", 2D) = "white" {}
        _NormalMap ("Pinned NormalGL", 2D) = "bump" {}
        _UseBaseMap ("Use albedo texture", Float) = 0
        _UseRoughnessMap ("Use roughness texture", Float) = 0
        _UseORMMap ("Use ORM texture", Float) = 0
        _UseNormalMap ("Use tangent normal", Float) = 0
        _HairMode ("Frozen ART025 hair mask", Float) = 0
        _Roughness ("Solid roughness", Range(0, 1)) = 0.5
        _MainHairColor ("Main chestnut control", Color) = (0.08, 0.028, 0.01, 1)
        _AccentHairColor ("Accent cyan control", Color) = (0.018, 0.45, 0.65, 1)
        _CullMode ("Source backface culling", Float) = 0
        [HideInInspector] _PreviewLightingEnabled ("Owned preview lighting", Float) = 0
        [HideInInspector] _PreviewKeyDirection ("Owned key direction", Vector) = (0, 0.4, 1, 0)
        [HideInInspector] _PreviewKeyColor ("Owned key color", Color) = (1, 1, 1, 1)
        [HideInInspector] _PreviewAmbient ("Owned ambient", Float) = 0.28
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "Home33Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_CullMode]
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_RoughnessMap); SAMPLER(sampler_RoughnessMap);
            TEXTURE2D(_ORMMap); SAMPLER(sampler_ORMMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _MainHairColor;
                float4 _AccentHairColor;
                float _UseBaseMap;
                float _UseRoughnessMap;
                float _UseORMMap;
                float _UseNormalMap;
                float _HairMode;
                float _Roughness;
                float _CullMode;
                float _PreviewLightingEnabled;
                float4 _PreviewKeyDirection;
                float4 _PreviewKeyColor;
                float _PreviewAmbient;
            CBUFFER_END

            StructuredBuffer<float4> _DQPalette;
            StructuredBuffer<float3> _Home33Normals;
            float _Home33PostNormals;
            float4x4 _Home33StageNormal;
            float4x4 _Home33PostNormalBasis;
            float3 SafeNormal33(float3 n) { return n * rsqrt(max(dot(n,n), 1e-20)); }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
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
                float4 tangentWS : TEXCOORD2;
                float2 uv0 : TEXCOORD3;
                float2 uv2 : TEXCOORD4;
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
                Varyings output;
                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = input.normalOS;
                ApplyDualQuaternion(input, positionOS, normalOS);
                VertexPositionInputs position = GetVertexPositionInputs(positionOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = SafeNormal33(TransformObjectToWorldNormal(normalOS));
                if (_Home33PostNormals > 0.5)
                    output.normalWS = SafeNormal33(mul((float3x3)_Home33StageNormal,
                        mul((float3x3)_Home33PostNormalBasis, _Home33Normals[(uint)round(input.postSelection.x)])));
                output.tangentWS = float4(normalize(TransformObjectToWorldDir(input.tangentOS.xyz)),
                    input.tangentOS.w * GetOddNegativeScale());
                output.uv0 = TRANSFORM_TEX(input.uv0, _BaseMap);
                // Body-only shader. Hair keeps its original shader and authored UV2.
                output.uv2 = 0.0;
                return output;
            }
            half4 Fragment(Varyings input) : SV_Target
            {
                float4 textureColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0);
                float3 color = lerp(_BaseColor.rgb, textureColor.rgb, saturate(_UseBaseMap));
                float roughness = saturate(_Roughness);
                float metallic = 0.0;
                if (_UseRoughnessMap > 0.5)
                    roughness = SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap,
                        input.uv0).r;
                if (_UseORMMap > 0.5)
                {
                    float3 orm = SAMPLE_TEXTURE2D(_ORMMap, sampler_ORMMap, input.uv0).rgb;
                    roughness = orm.g; // Source Separate Color G -> Principled Roughness.
                    metallic = orm.b;  // Source Separate Color B -> Principled Metallic.
                }
                if (_HairMode > 0.5)
                {
                    float luma2 = dot(textureColor.rgb, float3(0.2126, 0.7152, 0.0722)) * 2.0;
                    float cyanPattern = (textureColor.b > textureColor.r + 0.03 &&
                        textureColor.g > textureColor.r + 0.015) ? 1.0 : 0.0;
                    float right = input.uv2.x > 0.0 ? 1.0 : 0.0;
                    float3 mainTint = _MainHairColor.rgb / float3(0.08, 0.028, 0.01);
                    color = textureColor.rgb * mainTint;
                    color = lerp(color, _MainHairColor.rgb * luma2, cyanPattern * right);
                    color = lerp(color, _AccentHairColor.rgb * luma2,
                        cyanPattern * (1.0 - right));
                    float cyanAfter = (color.b > color.r + 0.025 &&
                        color.g > color.r + 0.015) ? 1.0 : 0.0;
                    if (cyanAfter > 0.5 && input.uv2.y < -0.041)
                        color = _MainHairColor.rgb;
                }
                float3 normalWS = SafeNormal33(input.normalWS);
                if (_UseNormalMap > 0.5)
                {
                    float3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap,
                        sampler_NormalMap, input.uv0));
                    float3 tangent = normalize(input.tangentWS.xyz);
                    float3 bitangent = normalize(cross(normalWS, tangent) * input.tangentWS.w);
                    normalWS = normalize(tangent * normalTS.x + bitangent * normalTS.y +
                        normalWS * normalTS.z);
                }
                Light key = GetMainLight();
                float3 keyDirection = key.direction;
                float3 keyColor = key.color;
                float attenuation = key.distanceAttenuation;
                float ambientLevel = 0.28;
                if (_PreviewLightingEnabled > 0.5)
                {
                    // The preview rig owns this camera-side key; URP's scene main
                    // light may be unrelated or absent in batchmode.
                    keyDirection = normalize(_PreviewKeyDirection.xyz);
                    keyColor = _PreviewKeyColor.rgb;
                    attenuation = 1.0;
                    ambientLevel = _PreviewAmbient;
                }
                float direct = saturate(dot(normalWS, keyDirection));
                float3 ambient = float3(ambientLevel, ambientLevel, ambientLevel);
                float3 view = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                float3 halfVector = normalize(keyDirection + view);
                float specular = pow(saturate(dot(normalWS, halfVector)),
                    lerp(96.0, 8.0, saturate(roughness))) * (1.0 - saturate(roughness));
                float3 lit = color * (ambient + keyColor * direct * attenuation) +
                    keyColor * specular * (0.04 + metallic * 0.5);
                return half4(lit, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
