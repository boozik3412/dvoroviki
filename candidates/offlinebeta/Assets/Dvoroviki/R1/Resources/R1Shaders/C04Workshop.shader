Shader "Dvoroviki/C04Workshop"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        _EmissionColor ("Emission Color", Color) = (0,0,0,0)
        _Smoothness ("Prototype Smoothness", Range(0,1)) = 0.2
        _Metallic ("Prototype Metallic", Range(0,1)) = 0.1
        [HideInInspector] _ZWrite ("Depth Write", Float) = 1
        _MainTex ("Environment Only", 2D) = "white" {}
        [HideInInspector] _EnvironmentOnly ("Environment Only Mode", Float) = 0
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "C04Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half _Smoothness;
            half _Metallic;
            float4 _MainTex_ST;
            half _EnvironmentOnly;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; float2 uv : TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                if (_EnvironmentOnly > 0.5h) return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                // Preview-local studio lighting: no scene lights or HQ global state are modified.
                half3 normal = normalize(input.normalWS);
                half3 toView = SafeNormalize(GetCameraPositionWS() - input.positionWS);
                half3 key = normalize(half3(-0.35h, 0.8h, -0.55h));
                half3 halfway = SafeNormalize(key + toView);
                half diffuse = saturate(dot(normal, key));
                half fill = saturate(dot(normal, normalize(half3(0.7h, 0.25h, -0.6h))));
                half metal = saturate(_Metallic), smoothness = saturate(_Smoothness);
                half3 f0 = lerp(half3(0.035h, 0.035h, 0.035h), _BaseColor.rgb, metal);
                half exponent = lerp(10.0h, 180.0h, smoothness * smoothness);
                half highlight = pow(saturate(dot(normal, halfway)), exponent) * lerp(0.12h, 1.1h, smoothness);
                half rim = pow(1.0h - saturate(dot(normal, toView)), 4.0h);
                half3 light = half3(0.34h, 0.31h, 0.27h) + half3(0.67h, 0.62h, 0.52h) * diffuse +
                    half3(0.12h, 0.17h, 0.23h) * fill;
                half3 color = _BaseColor.rgb * light * (1.0h - metal * 0.32h) +
                    f0 * highlight * 1.8h + lerp(_BaseColor.rgb, half3(0.65h, 0.78h, 0.9h), metal) * rim * 0.12h +
                    _EmissionColor.rgb * 0.25h;
                return half4(color, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
