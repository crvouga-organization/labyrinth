#ifndef LABYRINTH_WIND_INCLUDED
#define LABYRINTH_WIND_INCLUDED
// One wind for grass, leaves and cloth. Gusts travel over the land with the
// air: _LabFieldTo.zw is how far it has blown, in metres.
TEXTURE2D(_LabMacro);       // slow change, four fields round one half
SAMPLER(sampler_LabMacro);

// Strength of the wind here, 0 for calm, about 1 for a fresh breeze.
float GustAt(float2 p)
{
    float2 d = normalize(_LabWind.xy + 1e-4), q = p - _LabFieldTo.zw;
    // Fronts some twenty metres deep and twice as wide, ragged at the edge.
    float2 u = float2(dot(q, d) / 62, dot(q, float2(-d.y, d.x)) / 118);
    float4 field = SAMPLE_TEXTURE2D_LOD(_LabMacro, sampler_LabMacro, u, 3);
    float gust = smoothstep(.34, .74, field.r * .76 + field.b * .24);
    return saturate(_LabWind.z * .1) * (.28 + 1.05 * gust);
}

float2 Downwind() { return normalize(_LabWind.xy + 1e-4); }
#endif
