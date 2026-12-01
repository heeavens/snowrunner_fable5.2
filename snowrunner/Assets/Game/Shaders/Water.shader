Shader "Offroad/Water"
{
    Properties
    {
        _ShallowColor ("Shallow Tint", Color) = (0.42,0.47,0.33,1)
        _DeepColor ("Murk Colour", Color) = (0.07,0.10,0.07,1)
        _Absorption ("Absorption (per m, RGB)", Vector) = (1.6,1.1,1.4,0)
        _NormalMap ("Wave Normals", 2D) = "bump" {}
        _WaveScale ("Wave Scale (m)", Float) = 7
        _WaveScale2 ("Ripple Scale (m)", Float) = 1.6
        _WaveStrength ("Wave Strength", Range(0,2)) = 0.55
        _Flow ("Flow Direction XY / Speed", Vector) = (0.3,0.2,0.04,0)
        _Refraction ("Refraction", Range(0,0.2)) = 0.035
        _FoamColor ("Foam Colour", Color) = (0.78,0.75,0.66,1)
        _FoamDistance ("Foam Distance (m)", Float) = 0.6
        _Smoothness ("Smoothness", Range(0,1)) = 0.94
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back
            Blend Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #define _SURFACE_TYPE_TRANSPARENT 1

            #include "OffroadCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _FoamColor;
                float4 _Absorption, _Flow;
                float _WaveScale, _WaveScale2, _WaveStrength, _Refraction, _FoamDistance, _Smoothness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.screenPos = ComputeScreenPos(p.positionCS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half3 WaveNormal(float2 xz)
            {
                float t = _Time.y;
                float2 flow = _Flow.xy * _Flow.z;
                half3 a = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, xz / _WaveScale + flow * t), _WaveStrength);
                half3 b = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, xz / _WaveScale2 * float2(1, -1) + flow.yx * t * 1.7 + 0.37), _WaveStrength * 0.6);
                half3 c = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, xz / (_WaveScale * 3.1) - flow * t * 0.6 + 0.71), _WaveStrength * 0.8);
                half3 n = half3(a.xy + b.xy + c.xy, a.z * b.z * c.z);
                return normalize(half3(n.x, n.z, n.y));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 suv = i.screenPos.xy / i.screenPos.w;
                float surfEye = i.positionCS.w;
                half3 n = WaveNormal(i.positionWS.xz);
                float3 V = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));

                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float thick = max(0, sceneEye - surfEye);

                float2 ruv = suv + n.xz * _Refraction * saturate(thick * 0.5);
                float rEye = LinearEyeDepth(SampleSceneDepth(ruv), _ZBufferParams);
                if (rEye < surfEye) { ruv = suv; rEye = sceneEye; }
                float rThick = max(0, rEye - surfEye);

                half3 scene = SampleSceneColor(ruv);
                // light travels down and back up through murky water
                float path = rThick * (0.6 + 0.4 * saturate(1 - V.y));
                half3 trans = exp(-_Absorption.rgb * path);
                half3 under = scene * _ShallowColor.rgb * 1.6;
                half3 col = lerp(_DeepColor.rgb, under, trans);

                // reflections
                half NdotV = saturate(dot(n, V));
                half fres = 0.02 + 0.98 * pow(1 - NdotV, 5);
                half3 R = reflect(-V, n);
                half3 env = GlossyEnvironmentReflection(R, i.positionWS, 1 - _Smoothness, 1, suv);
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 H = SafeNormalize(L.direction + V);
                half spec = pow(saturate(dot(n, H)), 380) * 6 * L.shadowAttenuation;
                half3 lit = col * (0.35 + 0.65 * saturate(L.direction.y)) ;
                col = lerp(lit, env, fres) + spec * L.color;

                // foam along shores and around anything breaking the surface
                float shore = saturate(1 - thick / _FoamDistance);
                float fn = OffroadFbm(i.positionWS.xz * 1.8 + _Time.y * 0.15);
                half foam = saturate(shore * 1.4 - fn * 0.9) * smoothstep(0.0, 0.08, thick);
                col = lerp(col, _FoamColor.rgb * (0.4 + 0.6 * saturate(L.direction.y)), foam * 0.75);

                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
