// ============================================================================
// Nightflow - Wire Lines
// Draws the lines WireframeMeshBuilder writes into a mesh. Every triangle
// knows its distance in meters to up to four lines of its panel (TEXCOORD1)
// and how wide each of them is (TEXCOORD2, 0 = no line).
// ============================================================================

#ifndef NIGHTFLOW_WIRE_LINES_INCLUDED
#define NIGHTFLOW_WIRE_LINES_INCLUDED

// Set by GraphicsQuality: distant lines look as thick at any render scale
float _NightflowLineScale;

// Returns how much of the pixel is line (x) and how strong the glow around the
// lines is (y).
//   thickness    width of a full line (m)
//   leastPixels  a full line never gets thinner than this, a fainter one in proportion
//   fadeSize     a line dims where one pixel covers more than this (m), so a
//                distant grid sinks into the haze instead of flickering
//   glowFalloff  how fast the glow dies off (per m)
float2 WireLines(float4 lineDistance, float4 lineWidth,
                 float thickness, float leastPixels, float fadeSize, float glowFalloff)
{
    // Meters per pixel, measured straight across each line
    float4 dx = ddx(lineDistance);
    float4 dy = ddy(lineDistance);
    float4 pixel = max(sqrt(dx * dx + dy * dy), 1e-6);

    // Multisampling can shade a pixel just outside the triangle, where the
    // distance goes negative and the glow would blow up
    float4 dist = max(lineDistance, 0.0);

    // The panels on both sides draw one half of a line each
    float lineScale = _NightflowLineScale > 0.0 ? _NightflowLineScale : 1.0;
    float4 halfWidth = 0.5 * max(thickness / pixel, leastPixels * lineScale) * lineWidth;
    float4 fade = pow(saturate(fadeSize * lineWidth / pixel), 0.8);

    float4 cover = saturate(halfWidth + 0.5 - dist / pixel) * saturate(halfWidth * 2.0) * fade;

    float4 reach = max(1.0 / glowFalloff, 1.5 * lineScale * pixel);
    float4 dark = 1.0 - saturate(exp(-dist / reach) * lineWidth * fade);

    return float2(
        max(max(cover.x, cover.y), max(cover.z, cover.w)),
        1.0 - dark.x * dark.y * dark.z * dark.w);
}

#endif
