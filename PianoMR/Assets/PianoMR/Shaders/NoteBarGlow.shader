// The soft halo around a note bar: an additive ring drawn on the bar mesh's second submesh (the
// ring from the bar's edge out to _GlowPad meters, see NoteBarVisualizer.BuildRoundedBar), by
// SongTheme.barGlowMaterial. It glows in the bar's colours (gold at the keys' end), carries the
// ribbons that swing out of the bar, and has twinkling dust. Use it with NoteBarAurora.
//
// Not part of the bar itself, so no stencil and no depth: it never hides anything, and it writes
// alpha as well as colour, so where it lies over the passthrough cutout it shows over the room
// instead of vanishing. Keep _GlowPadNear small: that side faces the real keys.
Shader "PianoMR/NoteBarGlow"
{
    Properties
    {
        _BaseColor ("Glow Color (per bar)", Color) = (0.68, 0.65, 0.82, 1)
        _GoldColor ("Gold (keys' end)", Color) = (1.0, 0.70, 0.30, 1)
        _CoreColor ("Dust / Ribbon Color", Color) = (1.0, 0.94, 0.80, 1)
        _GlowPad ("Halo Width (m)", Range(0.002, 0.03)) = 0.01
        _GlowPadNear ("Halo Width at the Keys' End (m)", Range(0, 0.01)) = 0.002
        _GlowFalloff ("Glow Falloff (m)", Range(0.001, 0.015)) = 0.0035
        _GlowStrength ("Glow Strength", Range(0, 2)) = 0.6
        _RibbonStrength ("Ribbon Strength", Range(0, 1.5)) = 0.8
        _DustStrength ("Dust Strength", Range(0, 2)) = 0.9
        _AnimSpeed ("Animation Speed", Range(0, 3)) = 1
        _CornerRadius ("Corner Radius (m)", Range(0, 0.015)) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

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

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _GoldColor;
                float4 _CoreColor;
                float _GlowPad;
                float _GlowPadNear;
                float _GlowFalloff;
                float _GlowStrength;
                float _RibbonStrength;
                float _DustStrength;
                float _AnimSpeed;
                float _CornerRadius;
            CBUFFER_END

            #include "Assets/PianoMR/Shaders/NoteBarShape.hlsl"
            #include "Assets/PianoMR/Shaders/NoteBarAuroraFx.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                NOTEBAR_SHAPE_ATTRIBUTES
                float2 glowRing : TEXCOORD3;   // x: 0 on the bar's edge, 1 on the halo's outer edge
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
                float ring = input.glowRing.x;
                NoteBarVertex bar = GetNoteBarVertexPadded(input.barAnchor, input.barDir, _CornerRadius,
                                                           ring * _GlowPad, ring * _GlowPadNear);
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
                float d = max(NoteBarDistance(local, size, _CornerRadius), 0.0);   // >= 0 in the halo
                // fades to nothing at the ring's outer edge (narrower at the keys' end)
                float pad = local.y < 0.0 ? max(_GlowPadNear, 1e-4) : _GlowPad;
                float edgeFade = saturate(1.0 - d / pad);
                edgeFade *= edgeFade;

                float gold = AuroraGold(local, size);
                float3 glowCol = lerp(_BaseColor.rgb, _GoldColor.rgb, gold);
                float halo = exp(-d / _GlowFalloff) * _GlowStrength;

                float2 rib = AuroraRibbons(local, halfW, t);
                float3 ribCol = lerp(_BaseColor.rgb, _CoreColor.rgb, 0.35 + 0.4 * gold);
                float ribbons = (rib.x * 0.4 + rib.y * 0.25) * exp(-d / 0.004) * _RibbonStrength;

                float dust = AuroraDust(local, t) * _DustStrength;

                float3 color = (glowCol * halo + ribCol * ribbons + _CoreColor.rgb * dust) * edgeFade;
                color = MixFogColor(color, half3(0, 0, 0), input.fogFactor);   // fades out with distance
                return half4(color, saturate(max(color.r, max(color.g, color.b))));
            }
            ENDHLSL
        }
    }
}
