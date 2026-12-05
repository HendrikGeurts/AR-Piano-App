// Grass blades (GrassField builds them): bent by a breeze, coloured from a dark root to a golden tip, lit with a soft
// wrap and glowing where the low sun shines through them (translucency, strongest at the thin tips: the backlit
// meadow of Mrs Magic's concept). Double-sided, opaque, no shadow casting (thousands of thin blades in a low sun
// would be costly and noisy), receives the sun's shadow (piano, flowers).
// Mesh data: uv0.x = across the blade (-1..1), uv0.y = up it (0 root .. 1 tip), uv1.x = the plant's height in
// meters, uv1.y = 1 where colour.rgb is the part's own colour (weeds' heads and leaves, linear) instead of a tint on the
// root-to-tip green (blades, stems), colour.a = a random number per plant.
// Light (Mrs Magic step 7): a golden rim where blades and petals turn edge-on to us, strongest looking into the sun,
// and fog whose colour turns towards a sun glow (_HazeSun) where we look towards the sun, so the meadow melts into the
// golden haze ahead. With _Rim and _HazeSun at 0 it lights as before.
// Wind runs on _PianoMRTime (EnvironmentClock: game time, or a Render Take's clip time), so a frame of a take
// always looks the same.
// Note bars (Mrs Magic step 9): the light the bars throw down (NoteBarLightMap: a top-down map of it, drawn every
// frame) is added where each vertex stands, weaker the further below the bars it is, so petals and blade tips under
// a bar light up in its colours. Only while a theme draws the map (_NoteBarLightOn).
Shader "PianoMR/Grass"
{
    Properties
    {
        _RootColor ("Root colour", Color) = (0.07, 0.12, 0.03, 1)
        _TipColor ("Tip colour", Color) = (0.42, 0.50, 0.16, 1)
        _RootDark ("Root darkening (ambient occlusion)", Range(0, 1)) = 0.35
        _Wrap ("Wrap lighting", Range(0, 1)) = 0.5
        _Ambient ("Ambient", Range(0, 2)) = 1.0
        _Translucency ("Translucency (sun through the blades)", Range(0, 4)) = 1.6
        _TransPower ("Translucency tightness", Range(1, 16)) = 4
        _TransTint ("Translucency tint", Color) = (1.0, 0.85, 0.4, 1)
        _TransRoot ("Translucency at the root (share of the tip's)", Range(0, 1)) = 0.3
        _Rim ("Rim light", Range(0, 4)) = 0
        _RimPower ("Rim tightness", Range(1, 8)) = 3
        _HazeSun ("Haze glow towards the sun", Range(0, 1)) = 0
        _HazeSunColor ("Haze glow colour", Color) = (1.0, 0.78, 0.5, 1)
        _HazeSunPower ("Haze glow tightness", Range(1, 32)) = 6
        _WindDir ("Wind direction (x, z)", Vector) = (1, 0.25, 0, 0)
        _Bend ("Bend", Range(0, 1.5)) = 0.35
        _WaveLength ("Wave length (m)", Float) = 6
        _WaveSpeed ("Wave speed (m/s)", Float) = 3
        _Flutter ("Flutter", Range(0, 0.5)) = 0.08
        _FlutterSpeed ("Flutter speed", Float) = 7
        _BarLight ("Note bar light", Range(0, 4)) = 1.5
        _BarLightDepth ("Note bar light reach down (m)", Range(0.05, 2)) = 0.3
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        half4 _RootColor, _TipColor, _TransTint, _HazeSunColor;
        half _RootDark, _Wrap, _Ambient, _Translucency, _TransPower, _TransRoot, _Rim, _RimPower, _HazeSun, _HazeSunPower;
        float4 _WindDir;
        float _Bend, _WaveLength, _WaveSpeed, _Flutter, _FlutterSpeed;
        half _BarLight, _BarLightDepth;
    CBUFFER_END
    float _PianoMRTime;

    struct GrassAttributes
    {
        float4 positionOS : POSITION;
        float3 normalOS : NORMAL;
        half4 color : COLOR;
        float2 uv0 : TEXCOORD0;
        float2 uv1 : TEXCOORD1;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    // The blade bent by the wind: waves rolling across the meadow along the wind, slower gusts, a little flutter
    // of each blade; the tip moves most (t squared), and drops a little so the blade keeps its length.
    float3 WindBend(float3 positionWS, float t, float height, float rnd)
    {
        float2 d = normalize(_WindDir.xy + float2(1e-5, 0));
        float k = 6.2831853 / max(_WaveLength, 0.1);
        float phase = dot(positionWS.xz, d) * k - _PianoMRTime * _WaveSpeed * k;
        float wave = sin(phase) * 0.5 + 0.5;
        float gust = sin(phase * 0.31 + 1.7) * 0.5 + 0.5;
        float flutter = sin(_PianoMRTime * _FlutterSpeed + rnd * 40.0) * _Flutter;
        float bend = _Bend * (0.2 + 0.8 * wave * (0.4 + 0.6 * gust)) + flutter;
        float reach = t * t * height;
        return float3(d.x * bend * reach, -0.5 * bend * bend * reach, d.y * bend * reach);
    }

    float3 BentPositionWS(GrassAttributes input)
    {
        float3 p = TransformObjectToWorld(input.positionOS.xyz);
        return p + WindBend(p, input.uv0.y, input.uv1.x, input.color.a);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        Pass
        {
            Name "GrassForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                float t : TEXCOORD2;
                half fog : TEXCOORD3;
                half own : TEXCOORD4;
                half3 barLight : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_NoteBarLightMap);
            SAMPLER(sampler_NoteBarLightMap);
            float4 _NoteBarLightMapRect;          // x min, z min, 1 / width, 1 / length (bar stream space)
            float _NoteBarLightOn;
            float4x4 _NoteBarStreamWorldToLocal;

            // the note bars' light where this vertex stands, less the further below the bars it is
            half3 BarLightAt(float3 positionWS)
            {
                if (_NoteBarLightOn < 0.5) return 0;
                float3 s = mul(_NoteBarStreamWorldToLocal, float4(positionWS, 1.0)).xyz;
                float2 uv = (s.xz - _NoteBarLightMapRect.xy) * _NoteBarLightMapRect.zw;
                if (any(uv < 0.0) || any(uv > 1.0)) return 0;
                half3 l = SAMPLE_TEXTURE2D_LOD(_NoteBarLightMap, sampler_NoteBarLightMap, uv, 0).rgb;
                float h = max(-s.y, 0.0) / _BarLightDepth;
                return l * (_BarLight / (1.0 + h * h));
            }

            Varyings vert(GrassAttributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = BentPositionWS(input);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.color = input.color;
                o.t = input.uv0.y;
                o.own = input.uv1.y;
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.barLight = BarLightAt(o.positionWS);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half shadow = sun.shadowAttenuation * sun.distanceAttenuation;
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);

                half3 albedo = lerp(lerp(_RootColor.rgb, _TipColor.rgb, smoothstep(0.0, 1.0, i.t)) * i.color.rgb, i.color.rgb, i.own);
                half diffuse = saturate((dot(n, sun.direction) + _Wrap) / (1.0 + _Wrap));
                half intoSun = saturate(dot(v, -sun.direction));
                half through = pow(intoSun, _TransPower) * _Translucency * lerp(_TransRoot, 1.0, i.t);
                half3 lit = albedo * sun.color * shadow * (diffuse + through * _TransTint.rgb);
                lit += albedo * SampleSH(n) * _Ambient;
                lit *= lerp(lerp(1.0 - _RootDark, 1.0, pow(i.t, 0.7)), 1.0, i.own * 0.6);
                // the golden rim: edge-on parts, towards the sun, more up the plant
                half rim = pow(1.0 - saturate(abs(dot(n, v))), _RimPower) * _Rim * (0.25 + 0.75 * intoSun * intoSun) * (0.2 + 0.8 * i.t);
                lit += rim * sun.color * shadow * lerp(_TransTint.rgb, albedo * 2.0, 0.35 + 0.4 * i.own);
                // the note bars' light from above: on the plant's own colour, and a little of the light's own
                lit += i.barLight * (albedo + 0.12);
                // the haze: the fog's colour, turning golden towards the sun
                half glow = _HazeSun * pow(saturate(dot(-v, sun.direction)), _HazeSunPower);
                half3 fogColor = lerp(unity_FogColor.rgb, _HazeSunColor.rgb, glow);
                return half4(MixFogColor(lit, fogColor, i.fog), 1.0);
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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(GrassAttributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(BentPositionWS(input));
                return o;
            }

            half frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(GrassAttributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(BentPositionWS(input));
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                return half4(n, 0.0);
            }
            ENDHLSL
        }
    }
}
