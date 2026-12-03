// A moon on a camera-facing quad far away: a round disc (with an optional moon photo) and a soft
// halo around it, drawn after the sky. No fog, so it stays bright through the scene's haze.
// The disc is opaque (alpha 1, so passthrough never shows through it); the halo only adds light.
// _GlowStrength and _Intensity can be animated (for example by the music).
Shader "PianoMR/Moon"
{
    Properties
    {
        _MoonTex ("Moon Photo (square, moon filling it)", 2D) = "white" {}
        _Color ("Moon Colour", Color) = (0.93, 0.95, 1, 1)
        _Intensity ("Moon Brightness", Range(0, 4)) = 1.4
        _DiscRadius ("Disc Radius (part of the quad)", Range(0.05, 0.5)) = 0.25
        _GlowColor ("Halo Colour", Color) = (0.55, 0.62, 1, 1)
        _GlowStrength ("Halo Strength", Range(0, 2)) = 0.55
        _GlowFalloff ("Halo Falloff", Range(0.5, 8)) = 3
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Moon"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MoonTex);
            SAMPLER(sampler_MoonTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MoonTex_ST;
                float4 _Color;
                float _Intensity;
                float _DiscRadius;
                float4 _GlowColor;
                float _GlowStrength;
                float _GlowFalloff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv - 0.5;
                float r = length(p);
                float edge = fwidth(r) * 1.5;
                float disc = 1.0 - smoothstep(_DiscRadius - edge, _DiscRadius, r);

                float2 moonUV = p / (2.0 * _DiscRadius) + 0.5;
                half3 moon = SAMPLE_TEXTURE2D(_MoonTex, sampler_MoonTex, TRANSFORM_TEX(moonUV, _MoonTex)).rgb
                             * _Color.rgb * _Intensity;

                float t = saturate((r - _DiscRadius) / max(0.5 - _DiscRadius, 1e-4));
                half3 glow = _GlowColor.rgb * _GlowStrength * pow(1.0 - t, _GlowFalloff);

                // Premultiplied: the disc covers the sky, the halo adds to it.
                return half4(moon * disc + glow * (1.0 - disc), disc);
            }
            ENDHLSL
        }
    }
}
