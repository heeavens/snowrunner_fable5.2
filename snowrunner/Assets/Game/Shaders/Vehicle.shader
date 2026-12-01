Shader "Offroad/Vehicle"
{
    Properties
    {
        _BaseColor ("Colour", Color) = (1,1,1,1)
        _BaseMap ("Detail Albedo (triplanar)", 2D) = "white" {}
        _DetailScale ("Detail Scale (m)", Float) = 1
        _DetailStrength ("Detail Strength", Range(0,1)) = 0
        _BumpMap ("Detail Normal (triplanar)", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0,2)) = 0
        _Metallic ("Metallic", Range(0,1)) = 0
        _Smoothness ("Smoothness", Range(0,1)) = 0.5
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,1)
        _DirtMap ("Mud Albedo", 2D) = "white" {}
        _DirtNormal ("Mud Normal", 2D) = "bump" {}
        _DirtTint ("Mud Tint", Color) = (0.32,0.25,0.18,1)
        _DirtScale ("Mud Scale (m)", Float) = 0.9
        _DirtBottom ("Mud Full Below (m)", Float) = 0.6
        _DirtTop ("Mud Fades By (m)", Float) = 2.2
        _DirtAccept ("Accepts Mud", Range(0,1)) = 1
        _Dirt ("Dirt Amount", Range(0,1)) = 0.15
        _Wear ("Edge Wear / Grime", Range(0,1)) = 0.25
        _MudSmooth ("Mud Gloss", Range(0,1)) = 0.3
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "OffroadCommon.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        TEXTURE2D(_DirtMap);
        TEXTURE2D(_DirtNormal);

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _EmissionColor, _DirtTint;
            float _DetailScale, _DetailStrength, _BumpScale, _Metallic, _Smoothness;
            float _DirtScale, _DirtBottom, _DirtTop, _DirtAccept, _Dirt, _Wear, _MudSmooth;
            float4 _BaseMap_ST;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            float3 positionVS : TEXCOORD2;   // position in the vehicle root space (via object space)
            half3 normalOS : TEXCOORD3;
            float fog : TEXCOORD4;
            half4 color : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings vert(Attributes v)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
            o.positionCS = p.positionCS;
            o.positionWS = p.positionWS;
            o.normalWS = TransformObjectToWorldNormal(v.normalOS);
            o.positionVS = v.positionOS.xyz;
            o.normalOS = v.normalOS;
            o.fog = ComputeFogFactor(p.positionCS.z);
            o.color = v.color;
            return o;
        }

        // object-space triplanar sampling (meshes are exported without careful UVs)
        half4 Tri(TEXTURE2D_PARAM(tex, samp), float3 p, half3 n, float scale)
        {
            half3 w = pow(abs(n), 4);
            w /= (w.x + w.y + w.z + 1e-4);
            half4 x = SAMPLE_TEXTURE2D(tex, samp, p.zy / scale);
            half4 y = SAMPLE_TEXTURE2D(tex, samp, p.xz / scale);
            half4 z = SAMPLE_TEXTURE2D(tex, samp, p.xy / scale);
            return x * w.x + y * w.y + z * w.z;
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
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 nOS = normalize(i.normalOS);
                float3 p = i.positionVS;
                // world height relative to the vehicle: object space of the part is close to the root
                float h = p.y;

                half4 detail = Tri(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), p, nOS, _DetailScale);
                half3 albedo = _BaseColor.rgb * lerp(1, detail.rgb * 2, _DetailStrength);
                half metallic = _Metallic;
                half smooth = _Smoothness;

                half3 nWS = normalize(i.normalWS);
                if (_BumpScale > 0)
                {
                    half3 bn = UnpackNormalScale(Tri(TEXTURE2D_ARGS(_BumpMap, sampler_BaseMap), p, nOS, _DetailScale), _BumpScale);
                    nWS = normalize(nWS + TransformObjectToWorldDir(half3(bn.x, 0, bn.y)) * 0.6);
                }

                // grime in crevices and on lower edges
                float g = OffroadFbm(p.xz * 3.1 + p.y * 2.3);
                half grime = saturate(_Wear * (0.6 + g) * (1 - saturate(h / 3)) );
                albedo *= lerp(1, 0.7, grime * 0.6);
                smooth *= lerp(1, 0.7, grime);

                // mud: thick near the ground, splattered upward, more on surfaces facing down/sideways
                half4 mudTex = Tri(TEXTURE2D_ARGS(_DirtMap, sampler_BaseMap), p, nOS, _DirtScale);
                // large caked patches + vertical drips running down from them
                float patches = OffroadFbm(p.xz * 1.1 + p.y * 0.9 + 11.3);
                float drips = OffroadValueNoise(float2(p.x * 7.0 + p.z * 5.0, p.y * 0.9));
                float grain = dot(mudTex.rgb, half3(0.33, 0.33, 0.33));
                float heightMask = 1 - smoothstep(_DirtBottom, _DirtTop, h);
                float facing = 1 - saturate(nOS.y) * 0.35;
                float amount = _Dirt * _DirtAccept;
                float coverage = amount * 1.5 * (heightMask * 0.95 + 0.05) * facing + (patches - 0.5) * 0.6 + (drips - 0.5) * 0.22 * heightMask;
                float mud = smoothstep(0.42, 0.62, coverage);
                float dust = saturate(amount * 0.5 * (heightMask * 0.4 + 0.6)) * (1 - mud) * smoothstep(0.2, 0.6, patches + 0.2);
                // keep the photo texture as a subtle grain: at full strength its pebbles read as speckle
                half3 mudCol = lerp(_DirtTint.rgb * 1.2, mudTex.rgb * _DirtTint.rgb * 2.6, 0.3);
                half3 dustCol = lerp(albedo, _DirtTint.rgb * 1.6, 0.6);
                albedo = lerp(albedo, dustCol, dust * 0.7);
                albedo = lerp(albedo, mudCol, mud);
                metallic = lerp(metallic, 0, saturate(mud + dust * 0.6));
                // fresh mud is damp with a soft sheen, dust is matte
                smooth = lerp(smooth, _MudSmooth * (0.85 + grain * 0.2), mud);
                smooth = lerp(smooth, 0.12, dust * 0.8);
                if (mud > 0.05)
                {
                    half3 mn = UnpackNormalScale(Tri(TEXTURE2D_ARGS(_DirtNormal, sampler_BaseMap), p, nOS, _DirtScale), 0.6);
                    nWS = normalize(nWS + TransformObjectToWorldDir(half3(mn.x, 0, mn.y)) * mud);
                }

                half occ = lerp(1, i.color.a > 0 ? i.color.a : 1, 0.0);
                return OffroadShade(i.positionWS, nWS, i.positionCS, albedo, metallic, smooth, occ, _EmissionColor.rgb, 1, i.fog);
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
            float4 vs(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return OffroadShadowPositionCS(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS));
            }
            half4 fs() : SV_Target { return 0; }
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
            half4 fd(Varyings i) : SV_Target { return 0; }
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
            half4 fdn(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
