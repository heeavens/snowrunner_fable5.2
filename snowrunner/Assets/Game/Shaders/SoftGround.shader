Shader "Offroad/SoftGround"
{
    Properties
    {
        _BaseMap ("Undisturbed Albedo", 2D) = "white" {}
        _BumpMap ("Undisturbed Normal", 2D) = "bump" {}
        _RoughMap ("Undisturbed Roughness", 2D) = "white" {}
        _ChurnMap ("Churned Albedo", 2D) = "white" {}
        _ChurnBump ("Churned Normal", 2D) = "bump" {}
        _ChurnRough ("Churned Roughness", 2D) = "white" {}
        _Tiling ("Tiling (m)", Float) = 2.5
        _ChurnTiling ("Churned Tiling (m)", Float) = 1.6
        _Tint ("Tint", Color) = (1,1,1,1)
        _ChurnTint ("Churned Tint", Color) = (0.8,0.75,0.7,1)
        _PuddleColor ("Puddle Colour", Color) = (0.16,0.14,0.10,1)
        _WetDarken ("Wet Darkening", Range(0,1)) = 0.45
        _NormalStrength ("Normal Strength", Range(0,2)) = 1
        _Snow ("Snow Mode", Range(0,1)) = 0
        _EdgeNoise ("Edge Noise Scale", Float) = 1.3
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }

        HLSLINCLUDE
        #include "OffroadCommon.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_RoughMap);
        TEXTURE2D(_ChurnMap);
        TEXTURE2D(_ChurnBump);
        TEXTURE2D(_ChurnRough);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float _Tiling, _ChurnTiling;
            half4 _Tint, _ChurnTint, _PuddleColor;
            half _WetDarken, _NormalStrength, _Snow, _EdgeNoise;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half4 color : TEXCOORD2;
            float fog : TEXCOORD3;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings vert(Attributes v)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
            o.positionCS = p.positionCS;
            o.positionWS = p.positionWS;
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.color = v.color;
            o.fog = ComputeFogFactor(p.positionCS.z);
            return o;
        }

        // Ragged edge where the soft layer thins out, so it melts into the terrain texture.
        void EdgeClip(float3 positionWS, half vis)
        {
            float n = OffroadFbm(positionWS.xz * _EdgeNoise);
            clip(vis - (0.25 + n * 0.6));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half3 SampleTopNormal(TEXTURE2D_PARAM(tex, samp), float2 uv)
            {
                return UnpackNormalScale(SAMPLE_TEXTURE2D(tex, samp, uv), _NormalStrength);
            }

            half4 frag(Varyings i) : SV_Target
            {
                half disturb = i.color.r, wet = i.color.g, rut = i.color.b, vis = i.color.a;
                EdgeClip(i.positionWS, vis);

                float2 uvA = i.positionWS.xz / _Tiling;
                float2 uvB = i.positionWS.xz / _ChurnTiling;
                half3 albA = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvA).rgb * _Tint.rgb;
                half3 albB = SAMPLE_TEXTURE2D(_ChurnMap, sampler_BaseMap, uvB).rgb * _ChurnTint.rgb;
                half roughA = SAMPLE_TEXTURE2D(_RoughMap, sampler_BaseMap, uvA).r;
                half roughB = SAMPLE_TEXTURE2D(_ChurnRough, sampler_BaseMap, uvB).r;
                half3 nA = SampleTopNormal(TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), uvA);
                half3 nB = SampleTopNormal(TEXTURE2D_ARGS(_ChurnBump, sampler_BumpMap), uvB);

                // Churned soil breaks up with noise so tracks read as torn mud, not a decal.
                float n = OffroadFbm(i.positionWS.xz * 2.7);
                half churn = saturate(disturb * 1.35 + rut * 0.6 - (n - 0.5) * 0.5);
                half3 albedo = lerp(albA, albB, churn);
                half rough = lerp(roughA, roughB, churn);
                half3 nTS = normalize(lerp(nA, nB, churn));

                // Wetness: base wetness + fresh disturbance + water pooling in ruts
                half w = saturate(wet * 0.8 + disturb * 0.35 + rut * 0.5);
                half puddle = saturate((rut - 0.45) * 2.2) * saturate(wet * 1.5 + 0.2) * (1 - _Snow * 0.6);
                puddle *= smoothstep(0.35, 0.65, OffroadFbm(i.positionWS.xz * 0.6 + 3.1) + rut * 0.3);

                if (_Snow > 0.5)
                {
                    // compacted snow turns grey-brown slush where tyres churned it
                    half slush = saturate(churn * 0.9 + rut * 0.5);
                    albedo = lerp(albA, albB, slush);
                    rough = lerp(roughA * 0.9, 0.35, slush * 0.7);
                    w *= slush;
                }

                albedo *= lerp(1.0, 1.0 - _WetDarken, w);
                half smooth = saturate(1.0 - rough);
                // wet sheen comes in patches; an even gloss mirrors the overcast sky and reads grey
                half sheen = smoothstep(0.3, 0.7, OffroadFbm(i.positionWS.xz * 0.9 + 7.7));
                smooth = lerp(smooth, 0.66, w * (0.25 + 0.45 * sheen));

                half3 nWS = OffroadTopNormal(nTS, normalize(i.normalWS));
                // puddles: flat, dark, mirror-like with a faint ripple
                float2 rip = float2(OffroadValueNoise(i.positionWS.xz * 3.0 + _Time.y * 0.6),
                                    OffroadValueNoise(i.positionWS.zx * 3.0 - _Time.y * 0.5)) - 0.5;
                half3 nPuddle = normalize(half3(rip.x * 0.05, 1, rip.y * 0.05));
                nWS = normalize(lerp(nWS, nPuddle, puddle));
                albedo = lerp(albedo, _PuddleColor.rgb, puddle * 0.85);
                smooth = lerp(smooth, 0.96, puddle);

                half occ = lerp(1.0, 0.7, rut);
                return OffroadShade(i.positionWS, nWS, i.positionCS, albedo, 0, smooth, occ, 0, 1, i.fog);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0

            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            Varyings vertShadow(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float3 nws = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = OffroadShadowPositionCS(ws, nws);
                o.positionWS = ws;
                o.color = v.color;
                return o;
            }

            half4 fragShadow(Varyings i) : SV_Target
            {
                EdgeClip(i.positionWS, i.color.a);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            half4 fragDepth(Varyings i) : SV_Target
            {
                EdgeClip(i.positionWS, i.color.a);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            half4 fragDN(Varyings i) : SV_Target
            {
                EdgeClip(i.positionWS, i.color.a);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
