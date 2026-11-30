// Unlit, double-sided note bar with rounded corners. Drawn just before the passthrough cutout
// (Geometry-1) and marks its pixels in the stencil buffer; the cutout skips marked pixels. So a
// bar stays visible even where it passes behind the box around the keys, which would otherwise
// hide it and show the real room there. Fog applies, so bars fade into the distance with the
// environment. A theme's own bar material must use this shader (or the same stencil block) to get that.
//
// The default bar look: one flat colour per bar (set by the theme). The rounded shape comes from
// NoteBarShape.hlsl, which every bar shader includes. To give a song its own look (gradients,
// glow, animation), copy this file, rename the shader and change only the fragment colour.
Shader "PianoMR/NoteBar"
{
    Properties
    {
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Texture", 2D) = "white" {}
        _CornerRadius ("Corner Radius (m)", Range(0, 0.015)) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry-2" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _BaseMap_ST;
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

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                NOTEBAR_SHAPE_ATTRIBUTES
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fogFactor : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                NoteBarVertex bar = GetNoteBarVertex(input.barAnchor, input.barDir, _CornerRadius);
                output.positionCS = TransformObjectToHClip(bar.positionOS);
                output.uv = TRANSFORM_TEX(bar.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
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
