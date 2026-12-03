#ifndef PIANOMR_NOTEBAR_AURORA_FX_INCLUDED
#define PIANOMR_NOTEBAR_AURORA_FX_INCLUDED

// The animated pieces of the "aurora" bar look (Bells of Moscow), shared by its body shader
// (NoteBarAurora.shader) and its additive halo (NoteBarGlow.shader), so a ribbon that leaves the
// bar carries on in the halo. Everything is measured in meters along the bar (local from
// NoteBarShape.hlsl), so a long bar repeats the pattern instead of stretching it, and moves with
// _Time. Include after NoteBarShape.hlsl.

float NoteBarHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// Three sine ribbons of light flowing along the bar. x = sharp line, y = its soft spill.
// The first one swings a little wider than the bar, so it leaves the edge into the halo now and then.
static const float AuroraLambda[3] = { 0.13, 0.21, 0.08 };  // wavelength (m)
static const float AuroraFlow[3]   = { 0.10, -0.06, 0.16 }; // how fast each wave runs along the bar (m/s)
static const float AuroraAmp[3]    = { 1.08, 0.62, 0.38 };  // swing, in half bar widths

float2 AuroraRibbons(float2 local, float halfWidth, float t)
{
    float2 acc = 0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float breathe = 0.8 + 0.2 * sin(t * (0.9 + 0.4 * i) + i * 2.1);
        float cx = AuroraAmp[i] * breathe * halfWidth * sin(6.2831853 * (local.y - AuroraFlow[i] * t) / AuroraLambda[i] + i * 2.1);
        float dx = local.x - cx;
        acc.x += exp(-dx * dx / (0.0009 * 0.0009)) * (i == 0 ? 1.0 : 0.5);
        acc.y += exp(-dx * dx / (0.0032 * 0.0032)) * (i == 0 ? 1.0 : 0.4);
    }
    return acc;
}

// Four-pointed sparkles, one per tick along the bar, each twinkling on its own beat.
float AuroraTicks(float2 local, float halfWidth, float spacing, float t)
{
    float cell = floor(local.y / spacing);
    float h = NoteBarHash(float2(cell, 7.13));
    float2 c = float2((h - 0.5) * 1.1 * halfWidth, (cell + 0.5) * spacing);
    float2 d = abs(local - c);
    float twinkle = pow(saturate(sin(t * (1.6 + 1.8 * h) + h * 40.0)), 6.0);
    float star = exp(-dot(d, d) / (0.0011 * 0.0011))
               + 0.6 * exp(-d.x / 0.00035 - d.y / 0.0045)
               + 0.6 * exp(-d.y / 0.00035 - d.x / 0.0045);
    return star * twinkle;
}

// Tiny twinkling dust drifting slowly along the halo.
float AuroraDust(float2 local, float t)
{
    const float cellSize = 0.006;
    float2 p = (local + float2(0.0, -0.03 * t)) / cellSize;
    float2 cell = floor(p);
    float h = NoteBarHash(cell);
    if (h < 0.72) return 0.0;
    float2 c = cell + 0.25 + 0.5 * float2(NoteBarHash(cell + 3.7), NoteBarHash(cell + 9.1));
    float2 d = (p - c) * cellSize;
    float twinkle = pow(saturate(sin(t * (2.0 + 3.0 * h) + h * 60.0)), 4.0);
    return exp(-dot(d, d) / (0.0006 * 0.0006)) * twinkle;
}

// 1 at the bar's near end (the keys' side), fading to 0 towards its far end: the gold part.
float AuroraGold(float2 local, float2 size)
{
    float along = saturate(local.y / max(size.y, 1e-4));
    return pow(1.0 - along, 2.2);
}

#endif
