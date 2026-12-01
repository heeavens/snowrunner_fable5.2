Shader "Offroad/Foliage"
{
    Properties
    {
        _BaseMap ("Albedo (A = cutout)", 2D) = "white" {}
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0,2)) = 1
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.45
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
        _Translucency ("Translucency", Range(0,2)) = 0.6
        _WindStrength ("Wind Strength", Range(0,1)) = 0.25
        _WindSpeed ("Wind Speed", Float) = 1.2
        _Variation ("Per-instance Colour Variation", Range(0,1)) = 0.25
        _VariationColor ("Variation Colour", Color) = (1,0.55,0.2,1)
        _TrunkMode ("Bark Mode", Range(0,1)) = 0
        _UVScale ("Bark UV Scale", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "OffroadCommon.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _Color, _VariationColor;
            half _Cutoff, _Smoothness, _Translucency, _WindStrength, _WindSpeed, _Variation, _TrunkMode, _BumpScale, _UVScale;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            half4 color : COLOR;     // R flexibility, G ambient occlusion, B phase
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
            half4 tangentWS : TEXCOORD3;
            half4 color : TEXCOORD4;
            float fog : TEXCOORD5;
            half instanceHash : TEXCOORD6;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        float3 Wind(float3 posOS, half4 col, float3 rootWS)
        {
            float t = _Time.y * _WindSpeed;
            float phase = col.b * 6.2831 + dot(rootWS.xz, float2(0.07, 0.11));
            float flex = col.r;
            float sway = sin(t + phase) * 0.6 + sin(t * 2.3 + phase * 1.7) * 0.25;
            float flutter = sin(t * 9.0 + phase * 13.0 + posOS.y * 3.0) * 0.12 * flex;
            float3 dir = float3(0.8, 0, 0.6);
            float3 offset = dir * sway * flex * flex * _WindStrength + float3(flutter, flutter * 0.5, -flutter) * _WindStrength;
            return posOS + mul((float3x3)GetWorldToObjectMatrix(), offset);
        }

        Varyings vert(Attributes v)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 root = GetObjectToWorldMatrix()._m03_m13_m23;
            float3 pos = Wind(v.positionOS.xyz, v.color, root);
            VertexPositionInputs p = GetVertexPositionInputs(pos);
            VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
            o.positionCS = p.positionCS;
            o.positionWS = p.positionWS;
            o.normalWS = n.normalWS;
            o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
            o.uv = v.uv * _UVScale;
            o.color = v.color;
            o.fog = ComputeFogFactor(p.positionCS.z);
            o.instanceHash = OffroadHash(root.xz * 0.37);
            return o;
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
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 frag(Varyings i, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                clip(tex.a - _Cutoff);
                half3 albedo = tex.rgb * _Color.rgb;
                // per-tree hue shift (towards the autumn variation colour) and brightness jitter
                half v = i.instanceHash;
                albedo = lerp(albedo, albedo * _VariationColor.rgb * 1.6, v * _Variation * (1 - _TrunkMode));
                albedo *= 0.85 + 0.3 * frac(v * 7.13);

                half3 nWS = normalize(i.normalWS) * (facing > 0 ? 1 : -1);
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, i.uv), _BumpScale);
                half3 bit = cross(nWS, i.tangentWS.xyz) * i.tangentWS.w;
                nWS = normalize(nTS.x * i.tangentWS.xyz + nTS.y * bit + nTS.z * nWS);

                half ao = lerp(1, i.color.g, 0.85);
                half4 c = OffroadShade(i.positionWS, nWS, i.positionCS, albedo, 0, _Smoothness, ao, 0, 1, i.fog);

                // light scattering through thin leaves
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 V = SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
                half back = pow(saturate(dot(V, -L.direction)), 3) * 0.7 + saturate(dot(-nWS, L.direction)) * 0.35;
                c.rgb += albedo * L.color * back * _Translucency * L.shadowAttenuation * (1 - _TrunkMode) * ao;
                c.rgb = MixFog(c.rgb, i.fog);
                return c;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vs
            #pragma fragment fs
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            Varyings vs(Attributes v)
            {
                Varyings o = vert(v);
                o.positionCS = OffroadShadowPositionCS(o.positionWS, o.normalWS);
                return o;
            }
            half4 fs(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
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
            #pragma fragment fd
            #pragma multi_compile_instancing
            half4 fd(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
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
            #pragma fragment fdn
            #pragma multi_compile_instancing
            half4 fdn(Varyings i, half facing : VFACE) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return half4(normalize(i.normalWS) * (facing > 0 ? 1 : -1), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
