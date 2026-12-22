#ifndef LABYRINTH_WIND_INCLUDED
#define LABYRINTH_WIND_INCLUDED
// One wind for grass, leaves and cloth. Gusts travel over the land with the
// air: _LabFieldTo.zw is how far it has blown, in metres. Needs Patch().

// Strength of the wind here, 0 for calm, about 1 for a fresh breeze.
float GustAt(float2 p)
{
    float2 d = normalize(_LabWind.xy + 1e-4), q = p - _LabFieldTo.zw;
    float2 u = float2(dot(q, d), dot(q, float2(-d.y, d.x)));
    // Fronts some fifteen metres deep and twice as wide, ragged at the edge.
    u.x += 9 * Patch(u * .041 + 5.2);
    float front = Patch(u * float2(.062, .026) + 11.3), ragged = Patch(u * float2(.27, .16) + 4.1);
    float gust = smoothstep(.30, .82, front * .74 + ragged * .26);
    return saturate(_LabWind.z * .1) * (.28 + 1.05 * gust);
}

float2 Downwind() { return normalize(_LabWind.xy + 1e-4); }
#endif
