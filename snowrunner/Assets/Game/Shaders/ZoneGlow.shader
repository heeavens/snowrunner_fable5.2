Shader "Offroad/ZoneGlow"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1,0.7,0.2,1)
        _Intensity ("Intensity", Float) = 2
        _StripeScale ("Stripe Scale", Float) = 6
        _StripeSpeed ("Stripe Speed", Float) = 0.6
        _Pulse ("Pulse", Range(0,1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Glow"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _StripeScale, _StripeSpeed, _Pulse;
            CBUFFER_END

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : TEXCOORD1; float fog : TEXCOORD2; };

            V vert(A v)
            {
                V o;
                o.pos = TransformObjectToHClip(v.pos.xyz);
                o.uv = v.uv;
                o.col = v.col;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float stripes = 0.65 + 0.35 * sin((i.uv.x * _StripeScale - _Time.y * _StripeSpeed) * 6.2831);
                float pulse = 1 - _Pulse * 0.5 * (1 + sin(_Time.y * 2.4));
                float fade = i.col.a;
                half3 c = _Color.rgb * _Intensity * stripes * pulse;
                c = MixFogColor(c, half3(0,0,0), i.fog);
                return half4(c, fade * _Color.a);
            }
            ENDHLSL
        }
    }
}
