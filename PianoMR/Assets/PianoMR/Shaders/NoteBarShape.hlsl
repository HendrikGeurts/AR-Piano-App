#ifndef PIANOMR_NOTEBAR_SHAPE_INCLUDED
#define PIANOMR_NOTEBAR_SHAPE_INCLUDED

// The rounded note bar shape. EVERY note bar shader includes this file, so each song's bar look
// (colour, gradients, glow, animation) only changes what the bars look like, never their shape.
// Start a new bar look by copying NoteBar.shader; keep its stencil blocks and DepthOnly pass.
//
// How it works: the bar mesh (NoteBarVisualizer.BuildRoundedBar) has a quarter circle of
// vertices at each corner. GetNoteBarVertex lays them on a circle of cornerRadius meters using
// the bar's real width and length (its scale), so the corners stay the same size however long
// the bar grows. It is real geometry: MSAA smooths the edges and the bar stays fully opaque.
//
// Use, after including URP's Core.hlsl:
//   struct Attributes { float4 positionOS : POSITION; NOTEBAR_SHAPE_ATTRIBUTES ... };
//   NoteBarVertex bar = GetNoteBarVertex(input.barAnchor, input.barDir, _CornerRadius);
//   output.positionCS = TransformObjectToHClip(bar.positionOS);
// and declare `_CornerRadius` in the shader's Properties and UnityPerMaterial cbuffer
// (NoteBarVisualizer sets it per bar from SongTheme.cornerRadius).
//
// For effects, NoteBarVertex also gives:
//   uv    0..1 across the bar (x) and from its near end to its far end (y), for textures
//   local meters from the bar's centre line (x) and from its near end, at the keys' side (y)
//   size  the bar's width (x) and length (y) in meters
// Pass them on to the fragment shader as you need. For effects that move with time use _Time.

// Mesh channels holding where each outline vertex is anchored and its corner direction.
#define NOTEBAR_SHAPE_ATTRIBUTES float2 barAnchor : TEXCOORD1; float2 barDir : TEXCOORD2;

struct NoteBarVertex
{
    float3 positionOS;
    float2 uv;
    float2 local;
    float2 size;
};

// anchor: x = side (-1, 0, 1), y = along the bar (0 near end, 1 far end, 0.5 middle);
// dir = direction from the corner circle's centre.
NoteBarVertex GetNoteBarVertex(float2 anchor, float2 dir, float cornerRadius)
{
    float width = length(UNITY_MATRIX_M._m00_m10_m20);
    float len = length(UNITY_MATRIX_M._m02_m12_m22);
    float r = clamp(cornerRadius, 0.0, 0.5 * min(width, len));
    float x = anchor.x * (0.5 * width - r) + dir.x * r;
    float z = r + anchor.y * (len - 2.0 * r) + dir.y * r;

    NoteBarVertex v;
    v.size = float2(width, len);
    v.local = float2(x, z);
    v.positionOS = float3(x / max(width, 1e-6), 0.0, z / max(len, 1e-6));
    v.uv = float2(v.positionOS.x + 0.5, v.positionOS.z);
    return v;
}

#endif
