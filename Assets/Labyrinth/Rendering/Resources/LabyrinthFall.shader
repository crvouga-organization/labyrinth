Shader "Labyrinth/Fall"
{
    // What falls through the air around the eye: rain, snow, and the ash of
    // an island that burns. FallGrid.cs deals out the seeds, the frame's
    // facts say how much of each there is. A piece leaves one side of its
    // box and comes in at the other, so walking never outruns the weather.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-80" }
        Pass
        {
            Name "Fall"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FallVertex
            #pragma fragment FallFragment
            #include "LabyrinthFrame.hlsl"
            TEXTURE2D(_LabShelter);
            SAMPLER(sampler_LabShelter);

            struct FallVaryings
            {
                float4 clip : SV_POSITION;
                float3 uv : TEXCOORD0;      // -1 to 1 across and along, 1 for a streak, below 0 the shape of an ash
                float4 color : TEXCOORD1;
            };

            // From a roofed court to one beside it that lies open. The bits are those
            // that RoofOver reads.
            float2 WayOut(float3 p, float luck)
            {
                float4 w = SAMPLE_TEXTURE2D_LOD(_LabWorks, sampler_LabWorks, (floor(p.xz / 12 + .5) + 32.5) / 64, 0);
                uint roof = (uint)(w.a * 255 + .5) >> 3u & 15u;
                bool back = (roof & 4u) != 0u, on = (roof & 8u) != 0u;
                float go = back && (!on || luck < .5) ? -1 : on ? 1 : 0;
                return (roof & 2u) != 0u ? float2(0, go) : float2(go, 0);
            }

            FallVaryings FallVertex(float4 position : POSITION)
            {
                FallVaryings o;
                float corner = floor(position.z), seconds = _LabWind.w;
                float3 seed = float3(position.xy, frac(position.z));
                float rank = Hash12(seed.xy * 511.7), odd = Hash12(seed.zy * 733.1), other = Hash12(seed.xz * 377.3);
                // Rain over a frozen island comes down as thicker snow. Some ash
                // drifts over a burning one in any weather, and tells what it is.
                float flakes = _LabLand.x * _LabLand.z * (.40 + .60 * _LabWet.x), cinders = _LabLand.y * lerp(.25, .34, _LabLand.z);
                float drops = _LabWet.x * (1 - _LabLand.x);
                bool flake = rank < flakes, cinder = !flake && rank < flakes + cinders;
                bool streak = !flake && !cinder;
                // Some of the ash is still alight.
                bool ember = cinder && frac(rank * 91.7) > .93;
                float shown = streak ? step(rank, flakes + cinders + drops * (1 - flakes - cinders)) * step(.001, drops) : 1;

                float fall = streak ? 7.5 + 2 * odd : flake ? .9 + .6 * odd : .45 + .45 * odd;
                // Ash sinks out of the smoke more than it rides on the wind.
                float share = streak ? .55 : flake ? .8 : .25;
                float3 box = other < .3 ? float3(8, 6, 8) : float3(28, 15, 28);
                float3 eye = _WorldSpaceCameraPos;
                float3 cell = frac(seed + (float3(_LabFieldTo.z * share, -fall * seconds, _LabFieldTo.w * share) - eye) / box);
                float3 p = eye + (cell - .5) * box;
                if (!streak) p += .22 * float3(sin(seconds * 1.1 + odd * 40), .4 * sin(seconds * 1.7 + rank * 50), cos(seconds * .9 + rank * 30));
                // Under a roof of the maze nothing falls. Those pieces are dealt out
                // before its open ends, where whoever stands in there sees them. They
                // are larger, or nobody would from so far off.
                bool inside = Dry(RoofOver(p, float3(0, 1, 0)), p.xz) > .98 * frac(other * 29.1);
                [branch] if (inside)
                {
                    float2 way = WayOut(p, frac(other * 41.3));
                    p.xz += 12 * way;
                    shown *= dot(way, way);
                }
                // Nothing falls through a roof, and little through a crown.
                float roof = SAMPLE_TEXTURE2D_LOD(_LabShelter, sampler_LabShelter, p.xz * _LabShelterMap.xy + _LabShelterMap.zw, 0).r;
                shown *= step(roof, .62) * step(frac(other * 17.3), 1.3 - 1.3 * roof) * step(_LabHaze.w, p.y);

                float3 ray = p - eye;
                float away = length(ray);
                ray /= max(1e-3, away);
                float2 uv = float2(fmod(corner, 2) * 2 - 1, corner >= 2 ? 1 : -1);
                // As thin as they are, they would slip between the pixels.
                // Draw them wider there, and fainter by as much.
                float size = streak ? .0016 : flake ? .0035 + .0045 * odd : ember ? .0035 + .006 * odd * odd : .006 + .022 * odd * odd * odd;
                if (inside && (ember || !cinder)) size *= 1.6;
                float least = (streak ? .00055 : .0009) * away, wide = max(size, least), thin = size / wide;
                float3 along, side;
                if (streak)
                {
                    float3 path = float3(_LabWind.x * share, -fall, _LabWind.y * share);
                    along = path * .014;
                    side = SafeNormalize(cross(path, ray)) * wide;
                }
                else
                {
                    side = SafeNormalize(cross(ray, float3(0, 1, 0)));
                    along = cross(side, ray) * wide;
                    // Ash is flat, turns over and shows its edge.
                    side *= wide * (flake ? 1 : .3 + .7 * abs(sin(seconds * 2.3 + odd * 30)));
                    if (cinder)
                    {
                        float2 turn; sincos(seconds * (odd - .5) * 1.6 + rank * 60, turn.x, turn.y);
                        float3 was = side; side = was * turn.y + along * turn.x; along = along * turn.y - was * turn.x;
                    }
                }
                p += (side * uv.x + along * uv.y) * shown;

                half3 around = .5 * (AmbientLight(float3(0, 1, 0), 1) + _LabSide.rgb), key = _LabKey.rgb * (1 - roof);
                half3 color = streak ? around * 1.05 + key * .10 : (around + key * .32) * .86;
                // Ash is grey in any light, or an evening would make petals of it.
                if (cinder) color = lerp(around + key * .14, dot(around + key * .14, half3(.2126, .7152, .0722)), .6) * (.24 + .42 * frac(other * 13.7));
                float alpha = streak ? .40 * thin : (flake ? .92 : .78) * thin * thin;
                if (ember) { color = half3(2.6, .72, .12) * (.55 + .45 * sin(seconds * 5 + odd * 60)); alpha = .95 * thin; }
                float3 rim = abs(cell - .5);
                alpha *= (cinder ? smoothstep(1.2, 3, away) : smoothstep(.3, .9, away)) * (1 - smoothstep(.40, .5, max(rim.x, max(rim.y, rim.z)))) * shown;
                o.color = float4(Develop(Through(color, p)), alpha);
                o.uv = float3(uv, streak ? 1 : flake ? 0 : -.1 - rank * 300);
                o.clip = TransformWorldToHClip(p);
                return o;
            }

            half4 FallFragment(FallVaryings i) : SV_Target
            {
                float2 q = 1 - i.uv.xy * i.uv.xy;
                float from = dot(i.uv.xy, i.uv.xy);
                float a = i.color.a * lerp(smoothstep(0, .5, 1 - from), q.x * q.y, saturate(i.uv.z));
                if (i.uv.z < 0)
                {
                    // A torn scrap, no two alike, charred along its edge.
                    float2 at = i.uv.xy * 2.1 + i.uv.z;
                    float torn = sin(at.x * 2.3 + 1.7 * sin(at.y * 1.9)) * .5 + sin(at.y * 3.1 + at.x) * .3;
                    float inner = .62 + .34 * torn - from;
                    a = i.color.a * smoothstep(0, .22, inner);
                    i.color.rgb *= lerp(.35, 1, smoothstep(.15, .65, inner)) * (.9 + .25 * torn);
                }
                return half4(i.color.rgb * a, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
