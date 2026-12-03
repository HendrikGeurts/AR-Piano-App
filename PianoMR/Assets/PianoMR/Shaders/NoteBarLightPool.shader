// Fake light cast by a note bar onto the floor below it (SongTheme.lightPoolMaterial): the bar mesh
// drawn again, lying on the floor (NoteBarVisualizer puts it there), with its outline pushed out by
// _PoolPad meters and a soft falloff from the bar's footprint. No real light: one flat shape per bar.
//
// It brightens what is already drawn there (Blend DstColor One: floor * (1 + light)), like light
// on a surface: tinted by the floor's own colour, and nothing shows where there is no floor.
// The floor is only lit between _PoolStart and _PoolEnd meters behind the keys (along the bar
// stream): before _PoolStart the piano case is in the way, past _PoolEnd the floor ends.
Shader "PianoMR/NoteBarLightPool"
{
    Properties
    {
        _BaseColor ("Light Color (per bar)", Color) = (0.68, 0.65, 0.82, 1)
        _GoldColor ("Gold (keys' end)", Color) = (1.0, 0.70, 0.30, 1)
        _PoolStrength ("Strength", Range(0, 12)) = 4
        _PoolPad ("Spread (m)", Range(0.02, 1)) = 0.35
        _PoolFalloff ("Falloff (m)", Range(0.01, 0.5)) = 0.12
        _PoolStart ("Floor Lit From (m behind the keys)", Float) = 0.45
        _PoolEnd ("Floor Lit Until (m behind the keys)", Float) = 7.5
        _PoolEdgeSoftness ("Start / End Softness (m)", Range(0.01, 1)) = 0.25
        _CornerRadius ("Corner Radius (m)", Range(0, 0.015)) = 0.004
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightPool"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend DstColor One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _GoldColor;
                float _PoolStrength;
                float _PoolPad;
                float _PoolFalloff;
                float _PoolStart;
                float _PoolEnd;
                float _PoolEdgeSoftness;
                float _CornerRadius;
            CBUFFER_END

            // World -> bar stream space (x along the keys, z away from the keys' back edge), set every frame by
            // NoteBarVisualizer.
            float4x4 _NoteBarStreamWorldToLocal;

            #include "Assets/PianoMR/Shaders/NoteBarShape.hlsl"
            #include "Assets/PianoMR/Shaders/NoteBarAuroraFx.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                NOTEBAR_SHAPE_ATTRIBUTES
                float2 glowRing : TEXCOORD3;   // x: 0 on the bar's outline, 1 on the pushed-out edge
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;
                float2 size : TEXCOORD1;
                float streamZ : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float pad = input.glowRing.x * _PoolPad;
                NoteBarVertex bar = GetNoteBarVertexPadded(input.barAnchor, input.barDir, _CornerRadius, pad, pad);
                float3 positionWS = TransformObjectToWorld(bar.positionOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.local = bar.local;
                output.size = bar.size;
                output.streamZ = mul(_NoteBarStreamWorldToLocal, float4(positionWS, 1.0)).z;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float d = max(NoteBarDistance(input.local, input.size, _CornerRadius), 0.0);  // 0 under the bar
                float k = d / _PoolFalloff;
                float light = 1.0 / (1.0 + k * k);                     // soft, like light spreading from above
                float edge = saturate(1.0 - d / _PoolPad);
                light *= edge * edge;                                  // reaches 0 at the shape's edge
                float z = input.streamZ;
                light *= smoothstep(_PoolStart, _PoolStart + _PoolEdgeSoftness, z) *
                         (1.0 - smoothstep(_PoolEnd - _PoolEdgeSoftness, _PoolEnd, z));

                float gold = AuroraGold(input.local, input.size);
                half3 color = lerp(_BaseColor.rgb, _GoldColor.rgb, gold) * light * _PoolStrength;
                color = MixFogColor(color, half3(0, 0, 0), input.fogFactor);   // fades out with distance
                return half4(color, 0);
            }
            ENDHLSL
        }
    }
}
