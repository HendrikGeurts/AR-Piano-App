// Petals drifting over the meadow on the breeze (Mrs Magic): each tumbles along the wind (_WindDir, the grass's)
// through a box round the piano (_Box: its length along the wind), bobbing, shrinking away near the piano (_Clear), shrinking away at the box's ends and
// starting again upwind. All in the vertex shader on _PianoMRTime (EnvironmentClock): a frame of a take always looks
// the same. Lit like the grass's flowers: wrap diffuse, the low sun shining through, ambient.
// Mesh (Editor/MrsMagicAtmosphere.cs): a 3 x 3 grid a petal, all at its path's middle; uv0 = (across -1..1, along
// 0..1), uv1 = (length m, speed m/s), normal = (bob m, spin rad/s, curl), colour = petal colour (linear), colour.a = phase.
Shader "PianoMR/Meadow Petal"
{
    Properties
    {
        _WindDir ("Wind direction (x, z)", Vector) = (1, 0.25, 0, 0)
        _Box ("Drift length along the wind (m)", Float) = 26
        _Clear ("Keep clear (x min, z min, x max, z max)", Vector) = (-1, -1.2, 1, 1)
        _ClearTop ("Keep clear below (m)", Float) = 1.5
        _Wrap ("Wrap lighting", Range(0, 1)) = 0.5
        _Ambient ("Ambient", Range(0, 2)) = 0.7
        _Translucency ("Translucency", Range(0, 4)) = 1.4
        _TransTint ("Translucency tint", Color) = (1.0, 0.75, 0.55, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _WindDir;
        float _Box, _ClearTop;
        float4 _Clear;
        half _Wrap, _Ambient, _Translucency;
        half4 _TransTint;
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

    float3 RotX(float3 v, float a) { float s = sin(a), c = cos(a); return float3(v.x, c * v.y - s * v.z, s * v.y + c * v.z); }
    float3 RotY(float3 v, float a) { float s = sin(a), c = cos(a); return float3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z); }
    float3 RotZ(float3 v, float a) { float s = sin(a), c = cos(a); return float3(c * v.x - s * v.y, s * v.x + c * v.y, v.z); }

    // the petal's vertex (and its normal) in the world at the clock's time
    void Petal(Attributes input, out float3 positionWS, out float3 normalWS)
    {
        float t = _PianoMRTime, phase = input.color.a;
        float len = input.uv1.x, speed = input.uv1.y;
        float bob = input.normalOS.x, spin = input.normalOS.y, curl = input.normalOS.z;
        float3 wind = normalize(float3(_WindDir.x, 0.0, _WindDir.y));
        float3 side = float3(-wind.z, 0.0, wind.x);
        float f = frac(phase + t * speed / _Box);
        float3 c = TransformObjectToWorld(input.positionOS.xyz) + wind * ((f - 0.5) * _Box);
        c.y += bob * sin(t * 0.9 + phase * 20.0) + bob * 0.5 * sin(t * 2.1 + phase * 7.0);
        c += side * (0.3 * sin(t * 0.37 + phase * 13.0));
        float grow = smoothstep(0.0, 0.06, f) * smoothstep(1.0, 0.94, f);
        // none over the piano and the player: shrink away within 0.4 m of the clear box
        float2 out2 = max(_Clear.xy - c.xz, c.xz - _Clear.zw);
        grow *= max(smoothstep(0.0, 0.4, max(out2.x, out2.y)), smoothstep(_ClearTop, _ClearTop + 0.3, c.y));

        // the petal's shape: rounded, cupped across, its foot at the middle
        float x = input.uv0.x, y = input.uv0.y;
        float3 local = float3(x * 0.32, (y - 0.5), curl * x * x * 0.35) * len * grow;
        float3 nrm = normalize(float3(-curl * x * 0.7, 0.0, 1.0));
        // tumbling
        float a1 = t * spin + phase * 31.0, a2 = t * spin * 0.63 + phase * 17.0, a3 = phase * 6.2832;
        local = RotZ(RotY(RotX(local, a1), a2), a3);
        nrm = RotZ(RotY(RotX(nrm, a1), a2), a3);
        positionWS = c + local;
        normalWS = nrm;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        Pass
        {
            Name "MeadowPetal"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                half fog : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                Petal(input, o.positionWS, o.normalWS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = input.uv0;
                o.color = input.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                // a rounded petal outline, narrow at its foot
                half w = sin(3.14159 * pow(saturate(i.uv.y), 0.75));
                clip(w - abs(i.uv.x));
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 albedo = i.color.rgb * lerp(0.8, 1.0, saturate(i.uv.y * 1.5));
                half diffuse = saturate((dot(n, sun.direction) + _Wrap) / (1.0 + _Wrap));
                half through = pow(saturate(dot(v, -sun.direction)), 4.0) * _Translucency;
                half3 lit = albedo * sun.color * sun.shadowAttenuation * (diffuse + through * _TransTint.rgb);
                lit += albedo * SampleSH(n) * _Ambient;
                return half4(MixFog(lit, i.fog), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p, n;
                Petal(input, p, n);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = input.uv0;
                return o;
            }

            half frag(Varyings i) : SV_Target
            {
                half w = sin(3.14159 * pow(saturate(i.uv.y), 0.75));
                clip(w - abs(i.uv.x));
                return 0;
            }
            ENDHLSL
        }
    }
}
