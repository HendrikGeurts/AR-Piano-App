// Additive glow for the note particles (NoteParticles: the press flash, the rising sparkles and the
// smoke wisps' trails). The texture is greyscale (red channel used), tinted by the particle colour.
// _Twinkle makes each particle flicker on its own beat: it needs the particle system's custom vertex
// stream StableRandom.x packed after the UV (TEXCOORD0.z); trails don't have it, so leave it at 0 there.
//
// Like the bar halo (NoteBarGlow) it writes alpha as well as colour, so over the passthrough cutout
// (the real keys) it glows over the room instead of vanishing. Fog fades it out with distance.
//
// _CameraOffset draws each particle that many meters closer to the camera (same place on screen). A big
// camera-facing glow sitting on a surface (the press flash on the piano case's deck) otherwise dips into it,
// and the surface cuts a hard-edged wedge out of the glow; set it to about the glow's radius there.
Shader "PianoMR/NoteParticleGlow"
{
    Properties
    {
        _MainTex ("Texture (grey)", 2D) = "white" {}
        _Intensity ("Intensity", Range(0, 4)) = 1
        _Twinkle ("Twinkle", Range(0, 1)) = 0
        _TwinkleSpeed ("Twinkle Speed", Range(0, 20)) = 7
        _CameraOffset ("Camera Offset (m)", Range(0, 0.2)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Intensity;
                float _Twinkle;
                float _TwinkleSpeed;
                float _CameraOffset;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float3 texcoord : TEXCOORD0;   // xy: UV, z: StableRandom.x (custom vertex stream)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float3 uv : TEXCOORD0;
                float fogFactor : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS += normalize(GetCameraPositionWS() - positionWS) * _CameraOffset;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = input.color;
                output.uv = float3(TRANSFORM_TEX(input.texcoord.xy, _MainTex), input.texcoord.z);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half g = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv.xy).r;
                float rnd = input.uv.z;
                float beat = saturate(0.5 + 0.5 * sin(_Time.y * _TwinkleSpeed * (0.6 + rnd) + rnd * 50.0));
                float twinkle = lerp(1.0, 0.2 + 1.6 * beat * beat * beat, _Twinkle);
                half3 color = input.color.rgb * input.color.a * g * _Intensity * twinkle;
                color = MixFogColor(color, half3(0, 0, 0), input.fogFactor);   // fades out with distance
                return half4(color, saturate(max(color.r, max(color.g, color.b))));
            }
            ENDHLSL
        }
    }
}
