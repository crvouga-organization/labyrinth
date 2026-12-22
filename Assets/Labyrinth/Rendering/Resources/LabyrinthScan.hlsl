#ifndef LABYRINTH_SCAN_INCLUDED
#define LABYRINTH_SCAN_INCLUDED
// Reads the corners and pages that ScanMeshes uploads.
// Input: float4 position : POSITION; float4 frame : NORMAL; float4 sway : COLOR; float2 uv : TEXCOORD0;
// sway: x wind response, y open sky, z phase, w light let through.

// Set for each draw by ScanMeshes.Describe. xyz in metres.
float4 _ScanLow;    // w: page
float4 _ScanSpan;   // w: 1 for leaves and nets
TEXTURE2D_ARRAY(_ScanColour);
SAMPLER(sampler_ScanColour);
TEXTURE2D_ARRAY(_ScanSlope);
SAMPLER(sampler_ScanSlope);

float3 ScanPosition(float4 position) { return _ScanLow.xyz + _ScanSpan.xyz * position.xyz; }

float3 ScanDirection(float2 packed)
{
    float3 n = float3(packed.x, 1 - abs(packed.x) - abs(packed.y), packed.y);
    float fold = max(-n.y, 0);
    n.x += n.x >= 0 ? -fold : fold;
    n.z += n.z >= 0 ? -fold : fold;
    return normalize(n);
}

float3 ScanNormal(float4 frame) { return ScanDirection(frame.xy); }
float3 ScanTangent(float4 frame) { return ScanDirection(frame.zw); }

// slope is a sample of _ScanSlope: x and y of the normal, roughness, open sky.
float3 ScanShadingNormal(float4 slope, float3 normal, float3 tangent)
{
    float2 d = slope.xy * 2 - 1;
    normal = normalize(normal);
    tangent = normalize(tangent - normal * dot(normal, tangent));
    return normalize(tangent * d.x + cross(normal, tangent) * d.y + normal * sqrt(saturate(1 - dot(d, d))));
}
#endif
