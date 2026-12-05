// Golden glows rising out of the meadow (Mrs Magic): each a soft shining circle that fades in at the ground, drifts up
// with a little sway and twinkle, and fades out, then starts again. Everything moves in the vertex shader on
// _PianoMRTime (EnvironmentClock), so a frame of a take always looks the same. Additive, faced to the camera.
// Mesh (Editor/MrsMagicAtmosphere.cs): 4 vertices a glow, all at its spawn point on the ground; uv0 = corner (-1..1),
// uv1 = (radius m, rise m), normal = (period s, sway m, 0), colour = tint (linear), colour.a = its phase (0..1).
Shader "PianoMR/Meadow Glow"
{
    Properties
    {
        _Intensity ("Intensity", Range(0, 4)) = 1.2
        _Disc ("Disc (a circle with an edge) vs soft glow", Range(0, 1)) = 0.55
        _Halo ("Halo", Range(0, 2)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        ColorMask RGB

        Pass
        {
            Name "MeadowGlow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity, _Disc, _Halo;
            CBUFFER_END
            float _PianoMRTime;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                half fog : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t = _PianoMRTime, phase = input.color.a;
                float period = max(input.normalOS.x, 0.5), sway = input.normalOS.y;
                float radius = input.uv1.x, rise = input.uv1.y;
                float life = frac(t / period + phase);
                float3 p = TransformObjectToWorld(input.positionOS.xyz);
                // up, slower towards the top, swaying a little more the higher it gets
                p.y += rise * (1.0 - (1.0 - life) * (1.0 - life));
                p.xz += sway * life * float2(sin(t * 0.7 + phase * 40.0), cos(t * 0.53 + phase * 31.0));
                half fade = smoothstep(0.0, 0.18, life) * smoothstep(1.0, 0.55, life);
                half twinkle = 0.75 + 0.25 * sin(t * (2.5 + phase * 3.0) + phase * 60.0);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                p += (right * input.uv0.x + up * input.uv0.y) * radius * (0.55 + 0.45 * fade);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = input.uv0;
                o.color = half4(input.color.rgb, fade * twinkle);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half r = length(i.uv);
                half glow = exp(-r * r * 6.0);
                half disc = (1.0 - smoothstep(0.34, 0.42, r)) * (0.75 + 0.25 * smoothstep(0.42, 0.2, r));   // a circle, brighter rim-in
                half halo = exp(-r * r * 2.2) * (1.0 - smoothstep(0.8, 1.0, r));
                half3 c = i.color.rgb * (lerp(glow, disc, _Disc) + halo * _Halo * 0.35) * i.color.a * _Intensity;
                c *= ComputeFogIntensity(i.fog);   // into the haze
                return half4(c, 0.0);
            }
            ENDHLSL
        }
    }
}
