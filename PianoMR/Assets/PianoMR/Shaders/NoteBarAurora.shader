// The Bells of Moscow bar look: a glowing violet bar with a bright rim, gold at the keys' end,
// a pulsing hot core, sine ribbons of light flowing along it and twinkling tick sparkles. A copy of
// NoteBar.shader with only the fragment changed (same rounded shape, stencil and DepthOnly pass,
// opaque at Geometry-2). The soft halo around it is a second material, NoteBarGlow, on the bar's
// second submesh (SongTheme.barGlowMaterial).
//
// _BaseColor is set per bar by the theme (barColor, brighter on hard strikes): it tints the rim
// and the ribbons. The other colours are on the material.
Shader "PianoMR/NoteBarAurora"
{
    Properties
    {
        _BaseColor ("Rim / Ribbon Color (per bar)", Color) = (0.68, 0.65, 0.82, 1)
        _FillColor ("Fill Color", Color) = (0.13, 0.05, 0.30, 1)
        _GoldColor ("Gold (keys' end)", Color) = (1.0, 0.70, 0.30, 1)
        _CoreColor ("Hot Core / Sparkles", Color) = (1.0, 0.94, 0.80, 1)
        _RimWidth ("Rim Width (m)", Range(0.0002, 0.004)) = 0.0012
        _CoreStrength ("Core Strength", Range(0, 1.5)) = 0.55
        _RibbonStrength ("Ribbon Strength", Range(0, 1.5)) = 0.8
        _TickSpacing ("Sparkle Spacing (m)", Range(0.03, 0.4)) = 0.09
        _SparkleStrength ("Sparkle Strength", Range(0, 2)) = 1
        _AnimSpeed ("Animation Speed", Range(0, 3)) = 1
        _CornerRadius ("Corner Radius (m)", Range(0, 0.015)) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-2" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _FillColor;
            float4 _GoldColor;
            float4 _CoreColor;
            float _RimWidth;
            float _CoreStrength;
            float _RibbonStrength;
            float _TickSpacing;
            float _SparkleStrength;
            float _AnimSpeed;
            float _CornerRadius;
        CBUFFER_END

        #include "Assets/PianoMR/Shaders/NoteBarShape.hlsl"
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual
            Stencil { Ref 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Assets/PianoMR/Shaders/NoteBarAuroraFx.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                NOTEBAR_SHAPE_ATTRIBUTES
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                float2 size : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                NoteBarVertex bar = GetNoteBarVertex(input.barAnchor, input.barDir, _CornerRadius);
                output.positionCS = TransformObjectToHClip(bar.positionOS);
                output.local = bar.local;
                output.size = bar.size;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 local = input.local;
                float2 size = input.size;
                float halfW = 0.5 * size.x;
                float t = _Time.y * _AnimSpeed;
                float d = min(NoteBarDistance(local, size, _CornerRadius), 0.0);   // <= 0 inside
                float inside = saturate(-d / max(halfW, 1e-4));                     // 0 edge .. 1 centre line
                float gold = AuroraGold(local, size);

                // translucent-looking body: deep violet, darker towards the middle, gold at the keys' end
                float3 fill = lerp(_FillColor.rgb, _GoldColor.rgb * 0.35, gold) * lerp(1.15, 0.7, inside);

                // bright rim with a softer inner glow
                float3 rimCol = lerp(_BaseColor.rgb, _GoldColor.rgb, gold);
                float rim = exp(d / _RimWidth) + 0.15 * exp(d / (3.0 * _RimWidth));

                // hot core along the centre line, with light pulses running along it
                float core = exp(-local.x * local.x / pow(0.17 * size.x, 2.0));
                core *= 0.65 + 0.35 * sin(t * 2.6 - local.y * 18.0);

                // flowing ribbons and tick sparkles, kept off the rim
                float keepOff = smoothstep(0.0, 0.0008, -d);
                float2 rib = AuroraRibbons(local, halfW, t) * keepOff;
                float3 ribCol = lerp(_BaseColor.rgb, _CoreColor.rgb, 0.35 + 0.4 * gold);
                float ticks = AuroraTicks(local, halfW, _TickSpacing, t) * keepOff;

                float3 color = fill
                             + rimCol * rim
                             + _CoreColor.rgb * core * _CoreStrength
                             + ribCol * (rib.x * 0.75 + rib.y * 0.15) * _RibbonStrength
                             + _CoreColor.rgb * ticks * _SparkleStrength;
                color = MixFog(saturate(color), input.fogFactor);
                return half4(color, 1); // alpha 1: opaque over passthrough
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask 0
            Stencil { Ref 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                NOTEBAR_SHAPE_ATTRIBUTES
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                NoteBarVertex bar = GetNoteBarVertex(input.barAnchor, input.barDir, _CornerRadius);
                output.positionCS = TransformObjectToHClip(bar.positionOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
