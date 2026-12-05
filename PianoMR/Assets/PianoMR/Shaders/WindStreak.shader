// Drawn wind (Mrs Magic): thin pale strokes that draw themselves along a curling path over the meadow, the way wind is
// drawn in animation, then wipe away from their tail and rest before the next gust. Each stroke drifts along the wind
// while it draws. On _PianoMRTime (EnvironmentClock), so a frame of a take always looks the same. Alpha-blended
// ribbon, turned to face the camera round its own path.
// Mesh (Editor/MrsMagicAtmosphere.cs): 2 vertices a point along a stroke; position = the point, normal = the path's
// direction there, uv0 = (s 0..1 along, side -1/+1), uv1 = (period s, width m), colour.a = phase, colour.rgb = drift
// (the stroke's whole move along the wind over one draw, in m, in .r).
Shader "PianoMR/Wind Streak"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.96, 0.9, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.45
        _Tail ("Tail length (share of the stroke)", Range(0.05, 1)) = 0.45
        _DrawShare ("Share of the period spent drawing", Range(0.1, 1)) = 0.5
        _WindDir ("Wind direction (x, z)", Vector) = (1, 0.25, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        ColorMask RGB

        Pass
        {
            Name "WindStreak"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Opacity, _Tail, _DrawShare;
                float4 _WindDir;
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
                half2 shape : TEXCOORD0;      // x = alpha along, y = across (-1..1)
                half fog : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float t = _PianoMRTime, phase = input.color.a;
                float period = max(input.uv1.x, 0.5), width = input.uv1.y, s = input.uv0.x, sideSign = input.uv0.y;
                float life = frac(t / period + phase);
                float draw = saturate(life / _DrawShare);                      // 0..1 while drawing, then resting
                float head = lerp(-0.02, 1.0 + _Tail, draw);
                float k = saturate((s - (head - _Tail)) / _Tail);              // 0 at the tail's end .. 1 at the head
                float on = step(s, head) * step(head - _Tail, s);
                float taper = sin(3.14159 * pow(k, 0.7)) * on;                 // thin at both ends
                float3 wind = normalize(float3(_WindDir.x, 0.0, _WindDir.y));
                float3 p = TransformObjectToWorld(input.positionOS.xyz) + wind * (input.color.r * draw);
                float3 tangent = normalize(TransformObjectToWorldDir(input.normalOS));
                float3 toCam = normalize(GetCameraPositionWS() - p);
                float3 across = cross(tangent, toCam);
                across = dot(across, across) > 1e-6 ? normalize(across) : float3(0, 1, 0);
                p += across * (sideSign * 0.5 * width * taper);
                o.positionCS = TransformWorldToHClip(p);
                o.shape = half2(on * smoothstep(0.0, 0.25, k) * smoothstep(1.0, 0.85, k), sideSign);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half a = i.shape.x * (1.0 - smoothstep(0.35, 1.0, abs(i.shape.y))) * _Opacity;
                a *= ComputeFogIntensity(i.fog);
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
