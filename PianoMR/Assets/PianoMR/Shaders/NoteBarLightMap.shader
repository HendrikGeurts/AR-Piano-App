// The light a note bar throws on what's below it, drawn from above into a small top-down map of the bar stream
// (NoteBarLightMap.cs, SongTheme.barLightMapMaterial) instead of onto the screen. Shaders of things under the bars
// (PianoMR/Grass: the meadow's grass and flowers) read the map where they stand and add the light, weaker the
// further below the bars they are. So the petals and blades under a bar light up, which a light pool lying on the
// ground (NoteBarLightPool) can't do in a meadow: the grass hides the ground.
//
// The bar mesh's light pool version (one submesh: the bar and the ring round it) with its outline pushed out by
// _PoolPad meters and a soft falloff, added up (Blend One One) in the bar's colours, golden at the keys' end.
// Only from _PoolStart to _PoolEnd meters behind the keys (along the stream): the piano case is in the way before.
Shader "PianoMR/NoteBarLightMap"
{
    Properties
    {
        _BaseColor ("Light Colour (per bar)", Color) = (0.97, 0.72, 0.86, 1)
        _GoldColor ("Gold (keys' end)", Color) = (1.0, 0.76, 0.48, 1)
        _PoolStrength ("Strength", Range(0, 6)) = 1.5
        _PoolPad ("Spread (m)", Range(0.02, 1)) = 0.3
        _PoolFalloff ("Falloff (m)", Range(0.01, 0.5)) = 0.08
        _GoldLength ("Golden Light Length (m)", Range(0.02, 1)) = 0.3
        _PoolStart ("Lit From (m behind the keys)", Float) = 0.25
        _PoolEnd ("Lit Until (m behind the keys)", Float) = 11
        _PoolEdgeSoftness ("Start / End Softness (m)", Range(0.01, 1)) = 0.3
        _CornerRadius ("Corner Radius (m)", Range(0, 0.015)) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightMap"
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _GoldColor;
                float _PoolStrength;
                float _PoolPad;
                float _PoolFalloff;
                float _GoldLength;
                float _PoolStart;
                float _PoolEnd;
                float _PoolEdgeSoftness;
                float _CornerRadius;
            CBUFFER_END

            float4x4 _NoteBarStreamWorldToLocal;

            #include "Assets/PianoMR/Shaders/NoteBarShape.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                NOTEBAR_SHAPE_ATTRIBUTES
                float2 glowRing : TEXCOORD3;   // x: 0 on the bar's outline, 1 on the pushed-out edge
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                float2 size : TEXCOORD1;
                float streamZ : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float pad = input.glowRing.x * _PoolPad;
                NoteBarVertex bar = GetNoteBarVertexPadded(input.barAnchor, input.barDir, _CornerRadius, pad, pad);
                float3 positionWS = TransformObjectToWorld(bar.positionOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.local = bar.local;
                output.size = bar.size;
                output.streamZ = mul(_NoteBarStreamWorldToLocal, float4(positionWS, 1.0)).z;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float d = max(NoteBarDistance(input.local, input.size, _CornerRadius), 0.0);  // 0 under the bar
                float k = d / _PoolFalloff;
                float light = 1.0 / (1.0 + k * k);
                float edge = saturate(1.0 - d / _PoolPad);
                light *= edge * edge;
                float z = input.streamZ;
                light *= smoothstep(_PoolStart, _PoolStart + _PoolEdgeSoftness, z) *
                         (1.0 - smoothstep(_PoolEnd - _PoolEdgeSoftness, _PoolEnd, z));
                float gold = exp(-max(input.local.y, 0.0) / _GoldLength);
                half3 color = lerp(_BaseColor.rgb, _GoldColor.rgb, gold) * light * _PoolStrength;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
