Shader "Labyrinth/Sea"
{
    // Open water and surf. A grid that follows the eye, raised by the same
    // waves the authority floats boats on, laid over the real bed.
    Properties { [HideInInspector] _LabGrid ("Grid", Vector) = (0, 0, 0, 0) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-100" }
        HLSLINCLUDE
        #include "LabyrinthFrame.hlsl"
        #include "LabyrinthSurf.hlsl"

        struct SeaVaryings
        {
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            float2 still : TEXCOORD1;
        };

        SeaVaryings SeaVertex(float4 position : POSITION)
        {
            SeaVaryings o;
            // x and z in metres from the eye, y the size of the cell there.
            float cell = max(.01, position.y);
            float2 p = position.xz + round(_WorldSpaceCameraPos.xz / (cell * 2)) * (cell * 2);
            float4 coast = CoastAt(p);
            float seconds = _LabWind.w;
            Breaker b = SwellAt(coast, p, seconds);
            float far = saturate(1.6 - cell * .35);
            float3 chop = WindSea(p, seconds, coast.z * saturate(coast.y * .5));
            float h = b.height * lerp(saturate(1.9 - cell * .16), 1, 0) + chop.z * far;
            // A breaking crest is thrown ahead of its foot.
            float2 ahead = SwellHeading();
            float step = 3;
            float a = CoastAt(p + float2(step, 0)).x, c = CoastAt(p + float2(0, step)).x;
            float2 way = float2(a - coast.x, c - coast.x);
            ahead = dot(way, way) > 1e-6 ? normalize(way) : ahead;
            float2 moved = p + ahead * (b.steep * saturate(b.height) * .75 * far);
            o.still = p;
            o.world = float3(moved.x, _LabHaze.w + h, moved.y);
            o.clip = TransformWorldToHClip(o.world);
            return o;
        }
        ENDHLSL
        Pass
        {
            Name "Sea"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SeaVertex
            #pragma fragment SeaFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            half4 SeaFragment(SeaVaryings i) : SV_Target
            {
                float2 p = i.still;
                float3 eye = _WorldSpaceCameraPos - i.world;
                float away = length(eye);
                eye /= max(1e-3, away);
                float seconds = _LabWind.w;
                float2 dx = ddx(p), dy = ddy(p);
                float print = max(length(dx), length(dy));
                float4 coast = CoastAt(p);
                float bed = GroundAt(p);
                float deep = _LabHaze.w + (i.world.y - _LabHaze.w) - (_LabHaze.w + bed);
                float still = max(0, -bed);
                Breaker b = SwellAt(coast, p, seconds);
                // Slope of the swell, read a hand's breadth away.
                float reach = max(.35, print);
                float hx = SwellAt(CoastAt(p + float2(reach, 0)), p + float2(reach, 0), seconds).height;
                float hz = SwellAt(CoastAt(p + float2(0, reach)), p + float2(0, reach), seconds).height;
                float2 slope = float2(hx - b.height, hz - b.height) / reach;
                slope = clamp(slope, -1.6, 1.6);
                float3 chop = WindSea(p, seconds, coast.z * saturate(coast.y * .5));
                slope += chop.xy * saturate(1.4 - print * .8);
                float2 lace;
                float2 small = Ripples(p, seconds, dx, dy, lace);
                float calm = .35 + .65 * coast.z;
                slope += small * ((.16 + .040 * _LabWind.z) * calm * saturate(.25 + still * 1.4) * (1 - .55 * smoothstep(60, 600, away)));
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                if (dot(n, eye) < .02) n = normalize(n + eye * (.03 - dot(n, eye)));

                // Foam: a roller on the broken face, then lace that thins as it is left behind.
                float roll = b.broken * smoothstep(.10, .30, b.part) * (1 - smoothstep(.46, .62, b.part));
                float left = b.broken * smoothstep(.34, .50, b.part) * exp(-3.4 * max(0, b.part - .42)) ;
                float swash = smoothstep(.5, .0, coast.y) * smoothstep(.14, .02, deep) * saturate(1.2 - b.part);
                float web = lace.x * .62 + lace.y * .38;
                float froth = smoothstep(.02, .55, roll * 1.7 - .45 * web);
                froth = max(froth, smoothstep(web - .10, web + .22, left * 1.05) * .85);
                froth = max(froth, smoothstep(web - .06, web + .20, swash * .82) * .8);
                float caps = saturate((_LabWind.z - 7) * .12) * smoothstep(.10, .17, chop.z + .05 * lace.x) * smoothstep(.55, .75, lace.y);
                froth = saturate(max(froth, caps * .7)) * smoothstep(-.02, .03, deep);

                half shade = KeyShade(i.world, float3(0, 1, 0));
                float3 back = reflect(-eye, n);
                back.y = abs(back.y);
                float nv = saturate(dot(n, eye));
                float edge = 1 - nv;
                float rough = saturate(.05 + .16 * smoothstep(10, 500, away) + .10 * _LabWet.x);
                float fresnel = .02 + .98 * pow(edge, 5) / (1 + 3.5 * rough);
                half3 sky = Dome(normalize(back + float3(0, .04 + .3 * rough, 0)), 1.2 + 5 * rough);
                half3 seen = sky * fresnel;

                // The sun on ripples.
                float3 h = normalize(_LabSun.xyz + eye);
                float nh = saturate(dot(n, h)), a2 = max(2e-4, pow(rough * .8 + .02, 4) + .0009);
                float d = nh * nh * (a2 - 1) + 1;
                float f = .02 + .98 * pow(1 - saturate(dot(h, eye)), 5);
                seen += _LabKey.rgb * shade * min(90, a2 / (d * d) * .25 * f / max(.12, nv));

                // Light scattered back out of the body of the water.
                float murk = saturate(.25 - .02 * still);
                float look = max(0, deep) / max(.22, eye.y);
                half3 fall = AmbientLight(float3(0, 1, 0), 1) + _LabKey.rgb * shade * saturate(_LabSun.y) * .9;
                half3 body = lerp(half3(.0030, .0225, .0310), half3(.014, .052, .045), saturate(murk * 3.2)) * 1.5;
                float veil = 1 - exp(-look * .21);
                half3 glow = body * fall * veil;
                // A thin crest lets the sun through.
                float thin = saturate(b.height * .9) * b.steep;
                glow += half3(.05, .32, .26) * _LabKey.rgb * shade * (thin * .22 * pow(saturate(dot(-eye, normalize(_LabSun.xyz + n * .35))), 3) + thin * .035);
                seen += glow * (1 - fresnel);
                float cover = 1 - (1 - fresnel) * (1 - veil * .92);

                // Foam is many small mirrors, near enough white.
                half3 white = half3(.86, .90, .92) * (_LabKey.rgb * shade * (.35 + .65 * saturate(dot(n, _LabSun.xyz))) + AmbientLight(n, .9));
                white *= .72 + .28 * web;
                seen = lerp(seen, white, froth);
                cover = lerp(cover, 1, froth);
                seen += LampLight(i.world, i.clip, n, .06) ;

                float shore = smoothstep(-.005, .05, deep);
                half3 color = Through(seen / max(.02, cover), i.world);
                cover *= shore;
                return half4(Develop(color) * cover, cover);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
