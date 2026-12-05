// A see-through glass note bar (Mrs Magic): mostly clear, so the piano lid and the flowers show through it tinted
// warm, with bright glowing edges, a hot golden glow where it leaves the key that fades over the first few
// decimetres, a bright golden cap at its far end, and pink fading to lilac along the rest. Drawn after the world
// (Transparent queue) on the bar mesh's third submesh by SongTheme.barOverlayMaterial; the bar material
// (PianoMR/NoteBarStencil) marks the stencil before the passthrough cutout, so the cutout never hides the bar.
//
// Premultiplied: the colour is the light the glass gives, alpha how much it dims what's behind (Blend One
// OneMinusSrcAlpha). Alpha only grows where the world is already opaque, so the bar stays opaque over passthrough
// where it should. _BaseColor is set per bar by the theme (barColor, towards velocityHighlight on hard strikes).
Shader "PianoMR/NoteBarGlass"
{
    Properties
    {
        _BaseColor ("Glass Colour (per bar)", Color) = (0.95, 0.52, 0.80, 1)
        _FarColor ("Far End Colour", Color) = (0.62, 0.50, 0.98, 1)
        _GoldColor ("Glow at the Keys' End", Color) = (1.0, 0.70, 0.38, 1)
        _CoreColor ("Hot Core", Color) = (1.0, 0.92, 0.78, 1)
        _Brightness ("Brightness", Range(0, 3)) = 1
        _Opacity ("Opacity (inside)", Range(0, 1)) = 0.12
        _Body ("Body Glow", Range(0, 2)) = 0.3
        _Rim ("Edge Glow", Range(0, 4)) = 1.6
        _RimWidth ("Edge Width (m)", Range(0.0003, 0.005)) = 0.0013
        _Hot ("Glow at the Key", Range(0, 6)) = 2.2
        _HotLength ("Glow at the Key Length (m)", Range(0.01, 0.3)) = 0.06
        _WarmLength ("Brighter Start Length (m)", Range(0.05, 1.5)) = 0.4
        _Cap ("Far End Cap", Range(0, 4)) = 1.2
        _CapLength ("Far End Cap Length (m)", Range(0.002, 0.05)) = 0.008
        _Shimmer ("Shimmer", Range(0, 0.5)) = 0.15
        _AnimSpeed ("Animation Speed", Range(0, 3)) = 1
        _CornerRadius ("Corner Radius (m)", Range(0, 0.015)) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _FarColor;
                float4 _GoldColor;
                float4 _CoreColor;
                float _Brightness;
                float _Opacity;
                float _Body;
                float _Rim;
                float _RimWidth;
                float _Hot;
                float _HotLength;
                float _WarmLength;
                float _Cap;
                float _CapLength;
                float _Shimmer;
                float _AnimSpeed;
                float _CornerRadius;
            CBUFFER_END

            #include "Assets/PianoMR/Shaders/NoteBarShape.hlsl"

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
                float along = saturate(local.y / max(size.y, 1e-4));
                float inset = max(-NoteBarDistance(local, size, _CornerRadius), 0.0);   // meters inside the outline

                float rim = exp(-inset / _RimWidth);                       // the bright edges
                float hot = exp(-local.y / _HotLength);                    // where it leaves the key
                float warm = exp(-local.y / _WarmLength);                  // brighter over the first decimetres
                float cap = exp(-max(size.y - local.y, 0.0) / _CapLength); // the far end's bright cap

                float3 tint = lerp(_BaseColor.rgb, _FarColor.rgb, smoothstep(0.3, 1.0, along));
                tint = lerp(tint, _GoldColor.rgb, saturate(0.85 * warm + hot));
                float shimmer = sin(local.y * 31.0 - t * 1.3 + 1.7 * sin(local.y * 9.0 + t * 0.4))
                              * sin(local.y * 13.0 + t * 0.7);

                float glow = _Body * (0.35 + 0.65 * warm) * (1.0 + _Shimmer * shimmer)
                           + _Rim * rim * (0.45 + 0.55 * warm)
                           + _Cap * cap * (0.6 + 0.4 * rim);
                float3 color = tint * glow + lerp(_GoldColor.rgb, _CoreColor.rgb, 0.5) * hot * _Hot;
                float alpha = saturate(_Opacity * (0.6 + 0.4 * warm) + 0.45 * rim + 0.5 * hot + 0.3 * cap);

                // far bars fade into the haze
                float vis = MixFogColor(float3(1, 1, 1), float3(0, 0, 0), input.fogFactor).r;
                return half4(color * _Brightness * vis, alpha * vis);
            }
            ENDHLSL
        }
    }
}
