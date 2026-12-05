// The Mrs Magic bar look: milky, frosted glass in lavender-pink with a warm peach-gold glow inside, most golden and
// brightest where the bar leaves its key, fading to soft lilac at its far end; a whiter milky rim along its edges and
// a slow shimmer drifting through the glass. A copy of NoteBar.shader with only the fragment changed (same rounded
// shape, stencil and DepthOnly pass, opaque at Geometry-2). The soft halo around it is a second material
// (PianoMR/NoteBarGlow, SongTheme.barGlowMaterial); the light it throws on the flowers is a third
// (PianoMR/NoteBarLightMap, SongTheme.barLightMapMaterial).
//
// _BaseColor is set per bar by the theme (barColor, towards velocityHighlight on hard strikes): the glass's pink.
// The other colours are on the material.
Shader "PianoMR/NoteBarMilkGlass"
{
    Properties
    {
        _BaseColor ("Glass Colour (per bar)", Color) = (0.97, 0.72, 0.86, 1)
        _FarColor ("Far End Colour", Color) = (0.74, 0.64, 0.96, 1)
        _GoldColor ("Glow at the Keys' End", Color) = (1.0, 0.76, 0.48, 1)
        _CoreColor ("Inner Glow", Color) = (1.0, 0.93, 0.82, 1)
        _MilkColor ("Milky Rim", Color) = (1.0, 0.95, 0.97, 1)
        _Brightness ("Brightness", Range(0.2, 2)) = 0.85
        _CoreStrength ("Inner Glow Strength", Range(0, 1.5)) = 0.55
        _GoldLength ("Golden Glow Length (m)", Range(0.02, 0.6)) = 0.16
        _RimWidth ("Milky Rim Width (share of the half width)", Range(0.05, 0.8)) = 0.35
        _RimStrength ("Milky Rim Strength", Range(0, 1)) = 0.35
        _Shimmer ("Shimmer", Range(0, 0.4)) = 0.1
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
            float4 _FarColor;
            float4 _GoldColor;
            float4 _CoreColor;
            float4 _MilkColor;
            float _Brightness;
            float _CoreStrength;
            float _GoldLength;
            float _RimWidth;
            float _RimStrength;
            float _Shimmer;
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
                float t = _Time.y * _AnimSpeed;
                float along = saturate(local.y / max(size.y, 1e-4));          // 0 at the keys' end, 1 at the far end
                // golden where the bar leaves the key: the first few cm of every bar, and a long bar warmer
                // all along its near half
                float gold = max(exp(-local.y / _GoldLength), 0.55 * pow(1.0 - along, 2.0));

                float3 glass = lerp(_BaseColor.rgb, _FarColor.rgb, smoothstep(0.3, 1.0, along));
                glass = lerp(glass, _GoldColor.rgb, gold);

                // across the bar: a warm glow down the middle, milky white towards the edges
                float xn = abs(local.x) / max(0.5 * size.x, 1e-4);
                float core = exp(-xn * xn / 0.22);
                float rim = smoothstep(1.0 - _RimWidth, 1.0, xn);
                // frosted glass: soft light drifting slowly along the bar (in meters, so long bars repeat it)
                float shimmer = sin(local.y * 31.0 - t * 1.3 + 1.7 * sin(local.y * 9.0 + t * 0.4))
                              * sin(local.y * 13.0 + t * 0.7);

                float3 color = glass * (0.82 + _Shimmer * shimmer);
                color += _CoreColor.rgb * core * _CoreStrength * (0.35 + 0.65 * gold);
                color = lerp(color, _MilkColor.rgb * (0.9 + 0.2 * gold), rim * _RimStrength);
                color *= _Brightness;
                color = MixFog(color, input.fogFactor);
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
