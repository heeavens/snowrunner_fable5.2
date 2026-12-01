Shader "Offroad/HeightFog"
{
    Properties
    {
        _FogColor ("Fog Colour", Color) = (0.66,0.69,0.70,1)
        _SunColor ("Sun Inscatter Colour", Color) = (1.0,0.86,0.66,1)
        _Density ("Density", Float) = 0.0035
        _HeightFalloff ("Height Falloff", Float) = 0.045
        _BaseHeight ("Base Height", Float) = 20
        _StartDistance ("Start Distance", Float) = 15
        _MaxOpacity ("Max Opacity", Range(0,1)) = 0.92
        _SkyHaze ("Horizon Haze on Sky", Range(0,1)) = 0.75
        _SunPower ("Sun Inscatter Power", Float) = 6
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "HeightFog"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            half4 _FogColor, _SunColor;
            float _Density, _HeightFalloff, _BaseHeight, _StartDistance, _MaxOpacity, _SkyHaze, _SunPower;

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                bool sky = depth <= 1e-6;
            #else
                bool sky = depth >= 1 - 1e-6;
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
            #endif
                float3 ws = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 cam = _WorldSpaceCameraPos;
                float3 d = ws - cam;
                float dist = length(d);
                float3 rd = d / max(dist, 1e-4);

                Light L = GetMainLight();
                float sunAmt = pow(saturate(dot(rd, L.direction)), _SunPower);
                half3 fogCol = lerp(_FogColor.rgb, _SunColor.rgb * _FogColor.rgb * 1.6, sunAmt * 0.7);
                fogCol *= lerp(0.5, 1.0, saturate(L.direction.y * 2 + 0.3));

                if (sky)
                {
                    float haze = _SkyHaze * (1 - smoothstep(0.0, 0.32, rd.y));
                    return half4(lerp(col.rgb, fogCol, haze), col.a);
                }

                // analytic integral of exp(-falloff * (h - base)) along the view ray
                float k = _HeightFalloff;
                float camH = cam.y - _BaseHeight;
                float effDist = max(0, dist - _StartDistance);
                float ry = rd.y;
                float fogAmount;
                if (abs(ry * k) > 1e-4)
                    fogAmount = _Density * exp(-k * camH) * (1 - exp(-effDist * ry * k)) / (ry * k);
                else
                    fogAmount = _Density * exp(-k * camH) * effDist;
                float f = saturate(1 - exp(-max(0, fogAmount)));
                f = min(f, _MaxOpacity);
                return half4(lerp(col.rgb, fogCol, f), col.a);
            }
            ENDHLSL
        }
    }
}
