// A camera lens flare from the sun (Mrs Magic): a glow and a short horizontal streak on the sun, and a row of soft
// ghosts (discs, hexagons, rings, a sharp dot) along the line from the sun through the middle of the picture. Drawn
// straight to the screen by this shader from the main light's direction, on top of everything, additive: no
// post-processing (which would disturb the take's key matte). Fades as the sun nears the frame's edge. Not for the
// headset: MeadowAtmosphere switches it off on the Quest (a lens flare belongs to a camera, not to eyes).
// Mesh (Editor/MrsMagicAtmosphere.cs): 4 vertices an element; uv0 = corner (-1..1), uv1 = (k, size): k = where on the
// line (0 = the sun, 1 = the picture's middle, 2 = the mirror point), size = half its height as a share of the
// screen's height; normal = (shape: 0 glow, 1 disc, 2 hexagon, 3 ring, 4 streak; stretch x; 0); colour = its colour.
Shader "PianoMR/Sun Flare"
{
    Properties
    {
        _Intensity ("Intensity", Range(0, 3)) = 1
        _EdgeFade ("Fade from the frame's edge (in half-screens)", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        ZTest Always
        Cull Off
        ColorMask RGB

        Pass
        {
            Name "SunFlare"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity, _EdgeFade;
            CBUFFER_END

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
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                half shape : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 toSun = GetMainLight().direction;
                float4 sunCS = mul(UNITY_MATRIX_VP, float4(GetCameraPositionWS() + toSun * 1000.0, 1.0));
                float2 sun = sunCS.xy / max(sunCS.w, 1e-4);
                float edge = max(abs(sun.x), abs(sun.y));
                half seen = (sunCS.w > 0.0 ? 1.0 : 0.0) * smoothstep(1.0 + _EdgeFade, 1.0 - _EdgeFade * 0.5, edge)
                            * smoothstep(-0.03, 0.02, toSun.y);   // none once the sun is down
                float k = input.uv1.x, size = input.uv1.y;
                float2 centre = sun * (1.0 - k);                   // from the sun through the middle (k = 1) and on
                float aspect = _ScreenParams.y / _ScreenParams.x;
                float stretch = max(input.normalOS.y, 1.0);
                float2 corner = input.uv0 * size * float2(aspect * stretch, 1.0);
                // straight to clip space (the sun's place came through the same projection, flip included)
                o.positionCS = float4(centre + corner, UNITY_NEAR_CLIP_VALUE, 1.0);
                o.uv = input.uv0;
                o.color = half4(input.color.rgb * seen * _Intensity, 1.0);
                o.shape = input.normalOS.x;
                return o;
            }

            half Hexagon(float2 p)
            {
                p = abs(p);
                return max(p.x * 0.866 + p.y * 0.5, p.y);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                half r = length(p), a = 0.0;
                if (i.shape < 0.5) a = exp(-r * r * 5.0) + 0.35 * exp(-r * r * 1.4);                   // glow
                else if (i.shape < 1.5) a = (1.0 - smoothstep(0.7, 0.95, r)) * (0.6 + 0.4 * r);        // disc, a brighter edge
                else if (i.shape < 2.5) { half h = Hexagon(p); a = (1.0 - smoothstep(0.7, 0.9, h)) * (0.55 + 0.45 * h); }
                else if (i.shape < 3.5) a = exp(-pow((r - 0.8) * 9.0, 2.0));                            // ring
                else a = exp(-p.y * p.y * 12.0) * pow(saturate(1.0 - abs(p.x)), 2.0);                  // streak
                a *= 1.0 - smoothstep(0.75, 1.0, max(abs(p.x), abs(p.y)));   // nothing reaches the quad's edge
                return half4(i.color.rgb * a, 0.0);
            }
            ENDHLSL
        }
    }
}
